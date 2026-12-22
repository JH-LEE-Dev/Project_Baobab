using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// [새 게임+ 전용] 텔레포트 연출. 출발한 자리에서 몸이 바람개비 꽃잎으로 흩어지고, 꽃잎 줄기가 도착점으로 흘러가 모인 뒤 다시 피어난다.
/// 꽃잎 그림과 움직임은 1스테이지 돌풍 꽃잎(StageWindPetals)과 같은 결이고, 색만 바람개비 꽃(연두빛 흰 꽃잎, 노란 꽃술)이다.
/// 출발 자리의 모습은 본편 대시 잔상(DashAfterimage)을 그대로 쓴다. 파티클 시스템 하나와 잔상 두 장을 돌려 쓰고, 씬이 내려가면 함께 사라진다.
/// </summary>
public class VFX_NGPlusTeleport : MonoBehaviour
{
    private const float PixelsPerUnit = 32f;
    private const int FramePixels = 4;
    private const int FrameCount = 4;
    private const float PetalSize = FramePixels / PixelsPerUnit;
    private const int MaxParticles = 320;
    // 발밑에서 몸 가운데까지의 높이(월드)
    private const float BodyHeight = 0.3f;
    private const string SortingLayerName = "Objects";
    // 돌풍 꽃잎과 같은 자리(물체 맨 앞)
    private const int SortingOrder = 32767;

    private const int BurstCount = 16;
    private const int GatherCount = 14;
    private const int StreamCount = 16;
    private const float TrailCountPerUnit = 9f;
    private const int ArrivalCount = 18;

    private const float GhostStartAlpha = 0.65f;
    private const float GhostFadeDuration = 0.28f;
    private static readonly Color GhostColor = new Color(0.82f, 1f, 0.78f, 1f);

    private static readonly Color32[] PetalColors =
    {
        new Color32(255, 255, 255, 255),
        new Color32(226, 255, 218, 255),
        new Color32(184, 240, 166, 255),
        new Color32(255, 214, 92, 255),
    };

    private readonly System.Collections.Generic.List<SpriteRenderer> sources = new System.Collections.Generic.List<SpriteRenderer>(8);
    private SpriteRenderer[] sourceArray;
    private readonly DashAfterimage[] ghosts = new DashAfterimage[2];
    private int nextGhost;
    private Material ghostMaterial;

    private ParticleSystem petals;
    private Material petalMaterial;
    private Texture2D petalTexture;
    private uint rng = 0x6C8E9CF5u;

    /// <summary>몸이 숨은 동안 LateUpdate마다 부를 일(NGPlusTeleportState가 숨길 때 넣고 나타날 때 비운다).</summary>
    public System.Action LateTick { get; set; }

    /// <summary>그림·재질이 없으면(체험판 등) null. 이때도 텔레포트 자체는 그대로 된다.</summary>
    public static VFX_NGPlusTeleport Create(NGPlusVfxSet _vfxSet)
    {
        if (null == _vfxSet || null == _vfxSet.teleportPetalMaterial) return null;

        VFX_NGPlusTeleport effect = new GameObject("[NGPlus] Teleport").AddComponent<VFX_NGPlusTeleport>();
        effect.Setup(_vfxSet);
        return effect;
    }

    public void PlayDeparture(Character _character, Vector3 _from, Vector3 _to, float _travelTime)
    {
        ShowGhost(_character);

        Vector2 start = new Vector2(_from.x, _from.y + BodyHeight);
        Vector2 end = new Vector2(_to.x, _to.y + BodyHeight);
        Vector2 path = end - start;
        float distance = path.magnitude;
        Vector2 direction = (0.0001f < distance) ? path / distance : Vector2.right;
        Vector2 side = new Vector2(-direction.y, direction.x);

        // 몸이 꽃잎으로 흩어진다.
        for (int i = 0; i < BurstCount; i++)
        {
            Vector2 offset = new Vector2(Range(-0.2f, 0.2f), Range(-0.28f, 0.3f));
            Vector2 velocity = offset * Range(2f, 4f) + direction * Range(0.3f, 1.4f) + Vector2.up * Range(0.2f, 0.8f);
            Emit(start + offset, velocity, Range(0.35f, 0.65f));
        }

        // 도착점까지 단숨에 흘러가는 꽃잎 줄기. 몸이 나타날 즈음 닿는다.
        for (int i = 0; i < StreamCount; i++)
        {
            float time = _travelTime * Range(0.75f, 1.5f);
            Vector2 offset = side * Range(-0.16f, 0.16f) + direction * Range(0f, 0.2f);
            Emit(start + offset, (path - offset) / time, time);
        }

        // 지나간 길에 잠깐 남아 바람을 따라가는 꽃잎. 뒤쪽부터 먼저 사라져 도착점으로 빨려 가는 것처럼 보인다.
        int trailCount = Mathf.CeilToInt(distance * TrailCountPerUnit);
        for (int i = 0; i < trailCount; i++)
        {
            float t = (i + NextRandom01()) / trailCount;
            Vector2 position = start + path * t + side * Range(-0.14f, 0.14f);
            Emit(position, direction * Range(0.8f, 2.2f) + side * Range(-0.25f, 0.25f), Mathf.Lerp(0.2f, 0.5f, t) * Range(0.85f, 1.15f));
        }

        // 도착점 둘레의 꽃잎이 안쪽으로 모여든다.
        for (int i = 0; i < GatherCount; i++)
        {
            float angle = (i + NextRandom01()) / GatherCount * Mathf.PI * 2f;
            Vector2 offset = new Vector2(Mathf.Cos(angle) * 0.62f, Mathf.Sin(angle) * 0.42f) * Range(0.8f, 1.15f);
            float time = _travelTime * Range(1f, 1.3f);
            Emit(end + offset, -offset / time, time);
        }
    }

    public void PlayArrival(Vector3 _position)
    {
        Vector2 center = new Vector2(_position.x, _position.y + BodyHeight);
        for (int i = 0; i < ArrivalCount; i++)
        {
            float angle = (i + NextRandom01()) / ArrivalCount * Mathf.PI * 2f;
            // 아이소메트릭 바닥에 맞춰 세로를 눌러 퍼뜨린다.
            Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.55f);
            Emit(center + offset * 0.15f, offset * Range(0.9f, 1.9f) + Vector2.up * Range(0.1f, 0.6f), Range(0.4f, 0.75f));
        }
    }

    private void LateUpdate()
    {
        if (null != LateTick) LateTick();
    }

    private void Setup(NGPlusVfxSet _vfxSet)
    {
        ghostMaterial = _vfxSet.teleportGhostMaterial;
        petalTexture = CreatePetalTexture();
        petalMaterial = new Material(_vfxSet.teleportPetalMaterial);
        petalMaterial.mainTexture = petalTexture;

        petals = gameObject.AddComponent<ParticleSystem>();
        petals.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = petals.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 10f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = MaxParticles;
        main.gravityModifier = 0.25f / Mathf.Max(0.0001f, Physics.gravity.magnitude);
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

        ParticleSystem.EmissionModule emission = petals.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = petals.shape;
        shape.enabled = false;

        // 뒤집히듯 그림 4장을 돌린다.
        ParticleSystem.TextureSheetAnimationModule sheet = petals.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = FrameCount;
        sheet.numTilesY = 1;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        sheet.cycleCount = 2;

        ParticleSystem.ColorOverLifetimeModule colorOverLifetime = petals.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);

        ParticleSystemRenderer particleRenderer = GetComponent<ParticleSystemRenderer>();
        particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        particleRenderer.alignment = ParticleSystemRenderSpace.View;
        particleRenderer.sharedMaterial = petalMaterial;
        particleRenderer.sortingLayerName = SortingLayerName;
        particleRenderer.sortingOrder = SortingOrder;
        particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
        particleRenderer.receiveShadows = false;
        particleRenderer.minParticleSize = 0f;
        particleRenderer.maxParticleSize = 1f;

        petals.Play();
    }

    // 출발한 자리에 지금 모습 그대로의 옅은 실루엣을 한 장 남긴다.
    private void ShowGhost(Character _character)
    {
        SortingGroup bodyGroup = _character.GetComponentInChildren<SortingGroup>(true);
        if (null == ghostMaterial || null == bodyGroup) return;

        bodyGroup.GetComponentsInChildren(true, sources);
        if (null == sourceArray || sourceArray.Length != sources.Count) sourceArray = new SpriteRenderer[sources.Count];
        for (int i = 0; i < sourceArray.Length; i++) sourceArray[i] = sources[i];
        sources.Clear();

        if (null == ghosts[nextGhost])
        {
            ghosts[nextGhost] = DashAfterimage.Create(sourceArray.Length, ghostMaterial);
        }
        ghosts[nextGhost].Show(sourceArray, Vector3.zero, bodyGroup.sortingLayerID, bodyGroup.sortingOrder - 1, GhostColor, GhostStartAlpha, GhostFadeDuration);
        nextGhost = (nextGhost + 1) % ghosts.Length;
    }

    private void Emit(Vector2 _position, Vector2 _velocity, float _lifetime)
    {
        ParticleSystem.EmitParams emitParams = new ParticleSystem.EmitParams();
        emitParams.position = new Vector3(_position.x, _position.y, 0f);
        emitParams.velocity = _velocity;
        emitParams.startLifetime = _lifetime;
        emitParams.startSize = PetalSize;
        emitParams.startColor = PetalColors[(int)(NextRandom01() * PetalColors.Length)];
        petals.Emit(emitParams, 1);
    }

    private float Range(float _min, float _max)
    {
        return _min + (_max - _min) * NextRandom01();
    }

    // 0 이상 1 미만 난수. 전역 Random을 건드리지 않으려고 자체 xorshift를 쓴다.
    private float NextRandom01()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 16777216f;
    }

    // StageWindPetals의 꽃잎 그림 4장과 같은 모양이다.
    private static Texture2D CreatePetalTexture()
    {
        int width = FramePixels * FrameCount;
        Texture2D texture = new Texture2D(width, FramePixels, TextureFormat.RGBA32, false, false);
        texture.name = "NGPlusTeleportPetals";
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.hideFlags = HideFlags.DontSave;

        Color32[] pixels = new Color32[width * FramePixels];
        int[][] frames =
        {
            new[] { 1, 2, 2, 2, 0, 1, 1, 1 },
            new[] { 0, 2, 1, 2, 2, 1 },
            new[] { 1, 2, 1, 1, 2, 1, 2, 0 },
            new[] { 2, 2, 1, 1 },
        };
        for (int f = 0; f < FrameCount; f++)
        {
            int[] p = frames[f];
            for (int k = 0; k + 1 < p.Length; k += 2)
            {
                pixels[(f * FramePixels + p[k]) + p[k + 1] * width] = new Color32(255, 255, 255, 255);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void OnDestroy()
    {
        for (int i = 0; i < ghosts.Length; i++)
        {
            if (null != ghosts[i]) Destroy(ghosts[i].gameObject);
        }
        if (null != petalMaterial) Destroy(petalMaterial);
        if (null != petalTexture) Destroy(petalTexture);
    }
}
