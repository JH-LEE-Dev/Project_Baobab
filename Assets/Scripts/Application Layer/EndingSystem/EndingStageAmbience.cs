using System.Collections.Generic;
using Project_Baobab.Presentation.EnvironmentSystem;
using UnityEngine;

/// <summary>
/// 엔딩 오솔길의 스테이지 분위기 연출(셰이더 전역값·색보정·안개·파티클·용암 빛 지도)과 바이옴 전환 물결의 빛을 바꾼다(렌더링 전용).
/// 본편 연출 부품은 한 번에 한 스테이지 설정만 가지므로, 본편에 지형 전환용으로 만들어 둔 StageAmbienceFade를 쓴다.
///   1. 화면 가운데가 다음 스테이지 전환 줄(전환 구간 한가운데)로 다가가는 동안 지금 연출을 서서히 끈다(SetVisibility 1 → 0).
///   2. 전환 줄에 닿으면 차 근처에서 전환 물결을 시작하고(EndingForest.StartStageWave, 앞머리가 지나간 칸이 새 스테이지로 바뀐다)
///      연출 바꾸기(StageAmbienceShaderGlobals.Apply와 본편 TileMapGenerator.ApplyStageAmbienceParticles와 같은 파티클 연출)를
///      한꺼번에 한다. 지워지는 파티클은 남은 알갱이가 사라질 때까지 둔다(StageAmbienceFade.TryRetire).
///   3. 새 연출은 물결 원(SetReveal) 안에서만 보인다. 원은 물결 앞머리보다 흔들림 폭만큼 앞서 넓어진다.
///      색보정처럼 화면에 한 값만 거는 연출은 화면 중 원이 덮은 비율만큼 켠다. 화면을 다 덮으면 원을 걷는다(ClearReveal).
///   4. 물결 빛은 3스테이지 숲의 숨결(별빛 물결)과 같은 전역값으로 그린다(StageForestBreath 넘겨받기, 새 게임+ 별빛 물결과 같은 방식).
///      나무·물·꽃 장식은 그 전역값으로 물들고, 땅이 숨결을 직접 그리지 않는 스테이지는 바닥 위에 겹쳐 그린다(새 게임+ 땅 머티리얼).
///      물결 꼬리가 화면을 다 지나가면 전역값을 돌려준다.
/// 소풍처럼 화면이 검을 때는 페이드 없이 바로 바꾼다(ApplyImmediate).
///
/// 화면에 휘날리는 파티클(1스테이지 나뭇잎 등)은 본편 EnvironmentParticleSystem을 스테이지마다 하나씩 두고 같은 설정으로 켠다.
/// 연출을 바꿀 때 이전 스테이지 것은 새로 내보내기만 멈춰 떠 있던 알갱이가 수명대로 사라지게 한다.
/// 숲의 숨결(3스테이지 별빛 물결)은 몇십 초에 한 번 오는 연출이라 짧은 스테이지 구간에서 안 나올 수 있으므로,
/// 그 스테이지로 바꾸는 전환 물결이 끝나면 대기 없이 그 스테이지의 숨결 물결 하나를 낸다(StageForestBreath.StartWaveNow).
/// </summary>
public class EndingStageAmbience
{
    // 전환 줄 앞에서 지금 연출을 끄는 데 걸리는 줄 수(화면 가운데 기준).
    private const float FadeRows = 10f;
    // 새 연출이 보이는 원 가장자리가 옅어지는 폭(땅 거리).
    private const float RevealBand = 2f;
    // 물결 빛을 겹쳐 그리는 사각형을 화면보다 넓히는 폭(월드).
    private const float OverlayMargin = 2f;
    // 새 게임+ 별빛 물결의 땅 겹쳐 그리기와 같은 정렬(타일 위, 오브젝트 아래).
    private const string OverlaySortingLayer = "Tiles";
    private const int OverlaySortingOrder = 32767;

    private readonly EndingForest forest;
    private readonly string sceneName;
    private int appliedStage = -1;
    private bool bRevealing;
    // 물결 빛(숲의 숨결 전역값)을 넘겨받아 그리는 중인지.
    private bool bWaveLight;

    private MeshRenderer overlayRenderer;
    private Mesh overlayMesh;
    private readonly Vector3[] overlayVertices = new Vector3[4];
    private static readonly int[] OverlayTriangles = { 0, 1, 2, 0, 2, 3 };

    private Transform screenParticleRoot;
    private readonly List<EnvironmentParticleSystem> screenParticles = new List<EnvironmentParticleSystem>();
    private int screenParticleStage = -1;

    public int AppliedStage => appliedStage;

    public EndingStageAmbience(EndingForest _forest, string _sceneName)
    {
        forest = _forest;
        sceneName = _sceneName;
    }

    /// <summary>페이드 없이 _stage 연출로 바로 바꾼다(엔딩 시작·소풍 장면).</summary>
    public void ApplyImmediate(int _stage)
    {
        EndWaveLight(false);
        StageAmbienceFade.Discard();
        bRevealing = false;
        ApplyStage(_stage);
        ApplyScreenParticles(_stage, true);
    }

    /// <summary>화면 가운데가 _viewRow번째 줄일 때의 연출 세기와 전환을 정한다.</summary>
    public void Update(float _viewRow)
    {
        if (null == forest || appliedStage < 0) return;

        int next = appliedStage + 1;
        if (next < forest.StageCount && _viewRow >= GetBandMiddle(next))
        {
            // 물결은 차 근처 길 위에서 퍼진다.
            forest.StartStageWave(next, forest.GetRoadPoint(_viewRow));
            Swap(next);
        }

        // 바꾼 뒤에는 새 연출을 물결 원으로만 가린다(원 밖은 아직 이전 스테이지 땅이다).
        float visibility = 1f;
        next = appliedStage + 1;
        if (next < forest.StageCount)
        {
            float middle = GetBandMiddle(next);
            if (middle < float.MaxValue)
            {
                visibility = Mathf.Min(visibility, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(middle - FadeRows, middle, _viewRow)));
            }
        }

        if (visibility != StageAmbienceFade.Visibility) StageAmbienceFade.SetVisibility(visibility);

        if (bRevealing || bWaveLight) UpdateWave();
    }

    private float GetBandMiddle(int _stage)
    {
        int start = forest.GetStageStartRow(_stage);
        if (int.MaxValue == start) return float.MaxValue;
        return start + forest.StageBandRows * 0.5f;
    }

    // 본편 지형 전환 순서대로: 모아 두었다가(BeginCapture·TryDefer) 한꺼번에 바꾼다(RunPendingSwap). 바꾸는 동안 지워지는 파티클은 남은 알갱이를 둔다.
    private void Swap(int _stage)
    {
        StageAmbienceFade.SetVisibility(0f);
        StageAmbienceFade.BeginCapture();
        if (false == StageAmbienceFade.TryDefer(() => ApplyStage(_stage))) ApplyStage(_stage);
        StageAmbienceFade.EndCapture();
        StageAmbienceFade.RunPendingSwap();
        ApplyScreenParticles(_stage, false);
        StageAmbienceFade.SetVisibility(1f);

        bRevealing = true;
        BeginWaveLight();
        UpdateWave();
    }

    private void ApplyStage(int _stage)
    {
        EndingBiomeLayer layer = forest.GetLayer(_stage);
        if (null == layer || null == layer.Data) return;

        StageTileDataSO data = layer.Data;
        appliedStage = _stage;

        // 셰이더 전역값·색보정·안개·숲의 숨결·꽃잎·구름 그림자(본편 TileMapGenerator.ApplyStageAmbienceForStage).
        StageAmbienceShaderGlobals.Apply(data, sceneName);

        // 파티클 연출(본편 TileMapGenerator.ApplyStageAmbienceParticles와 같은 대상). 꺼진 스테이지는 이전 것을 지우고 아무것도 만들지 않는다.
        StageMushroomSpores.Apply(data.MushroomSpores, layer.Generator, sceneName);
        StageDecoBreath.Apply(data.DecoBreath, layer.Generator, sceneName);
        StageLavaEmbers.Apply(data.LavaEmbers, layer.Water, sceneName);
        StageLavaSpouts.Apply(data.LavaSpouts, layer.Water, sceneName);
        StageDecoSteam.Apply(data.DecoSteam, layer.BloomDeco, sceneName);
        StageFireflies.Apply(data.Fireflies, layer.Deco, sceneName);

        // 물·용암 칸 지도(본편 TileMapGenerator.ApplyStageAmbienceMaps: 용암 빛·용암 바다·물가). 쓰는 연출이 없는 스테이지는 지운다.
        forest.SetWaterMapStage(_stage);
    }

    // 화면 파티클을 _stage 것으로 바꾼다. _bClear면 이전 것을 바로 지운다(화면이 검을 때), 아니면 내보내기만 멈춘다.
    private void ApplyScreenParticles(int _stage, bool _bClear)
    {
        if (_stage == screenParticleStage) return;

        if (screenParticleStage >= 0 && screenParticleStage < screenParticles.Count)
        {
            SetScreenParticlesPlaying(screenParticles[screenParticleStage], false, _bClear);
        }
        screenParticleStage = _stage;

        MapParticleMapping mapping = forest.GetScreenParticleMapping(_stage);
        if (null == mapping || null == mapping.particlePrefab) return;

        while (screenParticles.Count <= _stage) screenParticles.Add(null);
        EnvironmentParticleSystem system = screenParticles[_stage];
        if (null != system)
        {
            SetScreenParticlesPlaying(system, true, false);
            return;
        }

        if (null == screenParticleRoot)
        {
            GameObject root = new GameObject("EndingScreenParticles");
            root.transform.SetParent(forest.transform, false);
            screenParticleRoot = root.transform;
        }

        // 본편 EnvironmentSystem처럼 맵 하나를 켠다(층 만들기·크기·HDR·방출량·시차는 EnvironmentParticleSystem이 같은 설정으로 한다).
        GameObject host = new GameObject("ScreenParticles_" + mapping.mapType);
        host.transform.SetParent(screenParticleRoot, false);
        system = host.AddComponent<EnvironmentParticleSystem>();
        system.mapParticleMappings = new List<MapParticleMapping> { mapping };
        system.ChangeMap(mapping.mapType);
        screenParticles[_stage] = system;
    }

    // 맵 하나의 층들(EnvironmentParticleSystem이 자식으로 만든 파티클)을 켜거나 끈다.
    private static void SetScreenParticlesPlaying(EnvironmentParticleSystem _system, bool _bPlay, bool _bClear)
    {
        if (null == _system) return;

        Transform root = _system.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            if (false == root.GetChild(i).TryGetComponent(out ParticleSystem particle)) continue;

            if (_bPlay) particle.Play(true);
            else particle.Stop(true, _bClear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
        }
    }

    // 물결 빛: 숲의 숨결 전역값을 넘겨받는다(연출 바꾸기가 숨결을 새로 만들며 넘겨받기를 풀므로 바꾼 뒤에 부른다).
    private void BeginWaveLight()
    {
        EndWaveLight(false);

        ForestBreathSettings look = forest.WaveLook;
        if (null == look) return;

        StageForestBreath.BeginOverride(look);
        bWaveLight = true;

        Material ground = forest.TransitionWaveGroundMaterial;
        if (null != ground && false == StageForestBreath.HasGroundBreath) ShowOverlay(ground);
    }

    // 물결 빛을 끝내고 숨결 전역값을 돌려준다. _bStageBreath면 이 스테이지의 숨결 물결(3스테이지)을 바로 하나 낸다.
    private void EndWaveLight(bool _bStageBreath)
    {
        if (null != overlayRenderer && overlayRenderer.enabled) overlayRenderer.enabled = false;
        if (false == bWaveLight) return;

        bWaveLight = false;
        StageForestBreath.EndOverride();
        if (_bStageBreath) StageForestBreath.StartWaveNow();
    }

    // 물결 원·빛을 지금 물결 반지름에 맞춘다.
    private void UpdateWave()
    {
        if (false == forest.TryGetStageWave(appliedStage, out Vector2 origin, out float radius))
        {
            if (bRevealing)
            {
                StageAmbienceFade.ClearReveal();
                bRevealing = false;
            }
            EndWaveLight(false);
            return;
        }

        ForestBreathSettings look = forest.WaveLook;
        float wobble = null != look ? Mathf.Max(0f, look.frontWobble) : 0f;
        float reach = GetViewReach(origin);

        if (bRevealing)
        {
            // 원 안쪽이 물결 빛이 닿는 자리(앞머리 + 흔들림)까지 다 덮도록 앞세운다.
            float revealRadius = radius + wobble + RevealBand;
            if (revealRadius - RevealBand > reach)
            {
                StageAmbienceFade.ClearReveal();
                bRevealing = false;
            }
            else
            {
                StageAmbienceFade.SetReveal(origin, revealRadius, RevealBand, reach);
            }
        }

        if (bWaveLight)
        {
            float tail = null != look ? Mathf.Max(0.05f, look.riseWidth) + Mathf.Max(0.05f, look.fallWidth) : 0f;
            if (radius - tail - wobble > reach)
            {
                EndWaveLight(IsBreathStage(appliedStage));
            }
            else
            {
                StageForestBreath.SetOverrideWave(origin, radius, 1f);
                if (null != overlayRenderer && overlayRenderer.enabled) PlaceOverlay();
            }
        }
    }

    private bool IsBreathStage(int _stage)
    {
        EndingBiomeLayer layer = forest.GetLayer(_stage);
        return null != layer && null != layer.Data && null != layer.Data.ForestBreath && layer.Data.ForestBreath.enabled;
    }

    // 화면 네 귀퉁이 중 _origin에서 가장 먼 곳까지의 땅 거리(세로 두 배).
    private float GetViewReach(Vector2 _origin)
    {
        Camera cam = Camera.main;
        if (null == cam) return 50f;

        float reach = 0f;
        for (int i = 0; i < 4; i++)
        {
            Vector3 corner = cam.ViewportToWorldPoint(new Vector3((i & 1), (i >> 1), 0f));
            Vector2 d = (Vector2)corner - _origin;
            d.y *= 2f;
            reach = Mathf.Max(reach, d.magnitude);
        }

        return reach;
    }

    // 새 게임+ 별빛 물결(NGPlusStarWave)과 같이 화면을 덮는 사각형 하나에 땅 물결 머티리얼을 씌운다.
    private void ShowOverlay(Material _material)
    {
        if (null == overlayRenderer)
        {
            // 월드 좌표 사각형이라 부모 없이 엔딩 씬에 둔다.
            GameObject go = new GameObject("EndingWaveGround");
            if (go.scene != forest.gameObject.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, forest.gameObject.scene);
            overlayMesh = new Mesh { name = "EndingWaveGround" };
            overlayMesh.vertices = overlayVertices;
            overlayMesh.triangles = OverlayTriangles;
            go.AddComponent<MeshFilter>().sharedMesh = overlayMesh;
            overlayRenderer = go.AddComponent<MeshRenderer>();
            overlayRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlayRenderer.receiveShadows = false;
            overlayRenderer.sortingLayerName = OverlaySortingLayer;
            overlayRenderer.sortingOrder = OverlaySortingOrder;
        }

        if (overlayRenderer.sharedMaterial != _material) overlayRenderer.sharedMaterial = _material;
        overlayRenderer.enabled = true;
        PlaceOverlay();
    }

    private void PlaceOverlay()
    {
        Camera cam = Camera.main;
        if (null == cam || null == overlayMesh) return;

        float halfHeight = cam.orthographicSize + OverlayMargin;
        float halfWidth = cam.orthographicSize * cam.aspect + OverlayMargin;
        Vector3 center = cam.transform.position;
        overlayVertices[0] = new Vector3(center.x - halfWidth, center.y - halfHeight, 0f);
        overlayVertices[1] = new Vector3(center.x - halfWidth, center.y + halfHeight, 0f);
        overlayVertices[2] = new Vector3(center.x + halfWidth, center.y + halfHeight, 0f);
        overlayVertices[3] = new Vector3(center.x + halfWidth, center.y - halfHeight, 0f);
        overlayMesh.vertices = overlayVertices;
        overlayMesh.RecalculateBounds();
    }
}
