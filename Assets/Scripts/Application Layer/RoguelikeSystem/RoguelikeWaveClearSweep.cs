using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>웨이브 클리어 정리 연출 수치(기획서 3-1 "달성 즉시" 잔여 나무 정리).</summary>
[Serializable]
public sealed class RoguelikeWaveClearSweepSettings
{
    [Tooltip("바닥 빛(빛 고리·물가 빛·바다 물결) 재질(Custom/Roguelike/WaveClearSweep). 비우면 바닥 빛 없이 나무만 고리 박자에 맞춰 터진다.")]
    public Material groundMaterial;
    [Tooltip("하늘 빛(햇살 줄기·맑아짐) 재질(Custom/Roguelike/WaveClearSunbeams). 비우면 끈다.")]
    public Material sunMaterial;

    [Header("빛 고리")]
    [Tooltip("캐릭터 발밑에서 섬 끝까지 고리가 퍼지는 시간(초). 처음엔 빠르고 끝으로 갈수록 느려진다. 나무는 고리가 지나는 순간 터진다.")]
    public float ringSeconds = 0.6f;
    [Tooltip("고리가 이 진행 비율부터 식기 시작한다(0~1). 끝에 다다를수록 얇아지고 색이 한 단계씩 식는다.")]
    [Range(0f, 1f)] public float ringCoolStart = 0.6f;

    [Header("물가 빛·바다 물결 (고리가 섬 끝까지 퍼진 순간 시작)")]
    [Tooltip("물가 전체가 하얗게 빛났다가 식기까지(초).")]
    public float shoreFlashSeconds = 0.55f;
    [Tooltip("바다 물결이 물가에서 바깥으로 퍼지는 거리(바닥 평면).")]
    public float rippleDistance = 3.2f;
    [Tooltip("바다 물결이 퍼지는 시간(초).")]
    public float rippleSeconds = 0.8f;
    [Tooltip("잔상 물결이 앞 물결보다 늦게 출발하는 시간(초).")]
    public float echoDelay = 0.16f;

    [Header("햇살·맑아짐")]
    [Tooltip("햇살 줄기가 화면 위에서 아래까지 내려오는 시간(초). 고리와 함께 시작한다.")]
    public float sunRevealSeconds = 0.45f;
    [Tooltip("고리가 끝난 뒤 햇살이 그대로 머무는 시간(초).")]
    public float sunHoldSeconds = 0.15f;
    [Tooltip("햇살이 걷히는 시간(초).")]
    public float sunFadeSeconds = 0.8f;
    [Tooltip("맑아짐 세기(아래 색에 곱해 더하는 비율, 0.06 = 6% 밝게). 햇살이 걷히기 시작할 때 올라 머문 뒤 돌아온다.")]
    public float toneGain = 0.06f;
    [Tooltip("맑아짐이 오르는 시간(초).")]
    public float toneRiseSeconds = 0.3f;
    [Tooltip("맑아짐이 머무는 시간(초).")]
    public float toneHoldSeconds = 0.35f;
    [Tooltip("맑아짐이 돌아오는 시간(초).")]
    public float toneFadeSeconds = 0.9f;

    [Header("흐름")]
    [Tooltip("고리가 끝난 뒤 다음 단계(카드 선택)로 넘어가기 전까지 기다리는 시간(초). 물가 빛과 물결 앞부분이 보이도록 한다. 햇살·맑아짐은 그 뒤에도 이어진다.")]
    public float holdAfterRingSeconds = 0.55f;

    [Header("정렬")]
    [Tooltip("바닥 빛 정렬 레이어. 바닥·물 타일(Tiles) 위, 나무·캐릭터 아래.")]
    public string groundSortingLayer = "Tiles";
    public int groundSortingOrder = 20;
    [Tooltip("하늘 빛 정렬 레이어. 월드 위, 월드 HUD 글자(WorldUI)·HUD 아래.")]
    public string sunSortingLayer = "Portal";
    public int sunSortingOrder = 30000;

    [Header("색 (rgb, a = 세기)")]
    public Color ringWhite = new Color(1f, 1f, 1f, 1f);
    public Color ringLight = new Color(1f, 0.95f, 0.8f, 0.6f);
    public Color ringMid = new Color(1f, 0.86f, 0.58f, 0.34f);
    public Color ringDark = new Color(0.92f, 0.72f, 0.44f, 0.2f);
    [Tooltip("물 티어의 물가 빛·물결 색.")]
    public Color waterWhite = new Color(1f, 1f, 1f, 1f);
    public Color waterLight = new Color(0.82f, 0.96f, 1f, 0.6f);
    public Color waterMid = new Color(0.56f, 0.86f, 1f, 0.36f);
    public Color waterDark = new Color(0.38f, 0.64f, 0.92f, 0.22f);
    [Tooltip("용암 티어의 물가 빛·물결 색(용암 표면이 달아올랐다가 식는다).")]
    public Color lavaWhite = new Color(1f, 0.96f, 0.78f, 1f);
    public Color lavaLight = new Color(1f, 0.8f, 0.38f, 0.65f);
    public Color lavaMid = new Color(1f, 0.52f, 0.16f, 0.42f);
    public Color lavaDark = new Color(0.82f, 0.26f, 0.08f, 0.26f);

    [Header("소리")]
    [Tooltip("고리가 퍼지기 시작할 때 섬 중앙에서 한 번.")]
    public SoundID startSound = SoundID.SFXLevelUpChime;
    [Tooltip("물가가 빛나는 순간 섬 중앙에서 한 번. None이면 끈다.")]
    public SoundID shoreSound = SoundID.None;
    [Tooltip("나무가 터지는 소리. 수십 그루가 겹치지 않게 burstSoundInterval마다 하나만 낸다.")]
    public SoundID burstSound = SoundID.TreeDead;
    public float burstSoundInterval = 0.06f;
}

/// <summary>
/// [로그라이크] 웨이브 클리어 정리 연출. 목표 달성 순간 캐릭터 발밑에서 빛 고리가 섬 전체로 퍼지고, 고리가 지나는 나무가 쓰러질 때와 같은
/// 이펙트로 터지며 사라진다. 고리가 섬 끝까지 퍼지면 섬 둘레 물가 전체가 하얗게 빛나고 바다 쪽으로 빛 물결이 퍼진다(용암 티어는 용암 표면이
/// 달아올랐다 식는다). 그동안 화면 위에서 비스듬한 햇살 줄기가 섬으로 내려왔다가 걷히며 화면이 한 톤 맑아졌다 돌아온다.
///
/// 연출만 한다 - 벌목 수·드랍·도전과제·사망 이벤트는 건드리지 않는다. 나무는 시작 순간 피해를 막아 두고(FreezeAllTreesForRun),
/// 터진 나무는 감춰 둘 뿐이다. 회수는 흐름(WaveClearRoutine)이 IsTreeSweepDone 이후에 한다. 본편에서는 쓰지 않는다.
/// 시간은 스케일 시간이라 ESC 일시정지 동안 같이 멈춘다.
/// </summary>
public sealed class RoguelikeWaveClearSweep
{
    private struct PendingTree
    {
        public TreeObj tree;
        public float distance;
        public int resetCount;
    }

    private static readonly int FieldTexId = Shader.PropertyToID("_FieldTex");
    private static readonly int FieldMapId = Shader.PropertyToID("_FieldMap");
    private static readonly int CellOriginId = Shader.PropertyToID("_CellOrigin");
    private static readonly int CellInvId = Shader.PropertyToID("_CellInv");
    private static readonly int RingId = Shader.PropertyToID("_Ring");
    private static readonly int ShoreId = Shader.PropertyToID("_Shore");
    private static readonly int EchoId = Shader.PropertyToID("_Echo");
    private static readonly int RingWhiteId = Shader.PropertyToID("_RingWhite");
    private static readonly int RingLightId = Shader.PropertyToID("_RingLight");
    private static readonly int RingMidId = Shader.PropertyToID("_RingMid");
    private static readonly int RingDarkId = Shader.PropertyToID("_RingDark");
    private static readonly int ShoreWhiteId = Shader.PropertyToID("_ShoreWhite");
    private static readonly int ShoreLightId = Shader.PropertyToID("_ShoreLight");
    private static readonly int ShoreMidId = Shader.PropertyToID("_ShoreMid");
    private static readonly int ShoreDarkId = Shader.PropertyToID("_ShoreDark");
    private static readonly int ViewId = Shader.PropertyToID("_View");
    private static readonly int SunId = Shader.PropertyToID("_Sun");

    // 바닥 평면(세로 2배) 기준, 변으로 맞닿은 이웃 칸 중심 거리(0.707)의 절반. 육지·물 칸 사이 경계가 물가 거리 0이 되게 칸 값에서 뺀다.
    private const float HalfCellEdge = 0.35355f;
    private const float MaxShoreDistance = 8f;

    private RoguelikeWaveClearSweepSettings settings;
    private ITilemapDataProvider tiles;
    private InDungeonObjectManager objectManager;
    private Transform root;

    private GameObject groundObject;
    private MeshRenderer groundRenderer;
    private Mesh groundMesh;
    private Material groundMaterial;
    private GameObject sunObject;
    private MeshRenderer sunRenderer;
    private Mesh sunMesh;
    private Material sunMaterial;
    private Texture2D fieldTexture;

    // 칸 지도(필드가 바뀔 때만 다시 만든다).
    private bool bFieldDirty = true;
    private int mapMinA, mapMinB, mapWidth, mapHeight;
    private bool[] landCells = Array.Empty<bool>();
    private readonly List<Vector2> landCenters = new List<Vector2>(512);
    private Vector2 cellOrigin;
    private Vector4 cellInv;
    private Vector2 cellAxisA, cellAxisB;

    private readonly List<PendingTree> pending = new List<PendingTree>(128);
    private int nextPending;

    private bool bPlaying;
    private float elapsed;
    private Vector2 ringCenter;
    private float ringReach;
    private bool bShoreSoundPlayed;
    private float nextBurstSoundTime;
    private Vector3 soundAnchor;

    /// <summary>연출이 돌고 있는지(햇살·맑아짐 꼬리 포함).</summary>
    public bool IsPlaying => bPlaying;

    /// <summary>모든 나무가 터지고 물가 빛까지 보여 준 뒤인지. 흐름은 이 뒤에 나무를 회수하고 다음 단계로 넘어간다.</summary>
    public bool IsTreeSweepDone => false == bPlaying || elapsed >= RingSeconds + Mathf.Max(0f, settings.holdAfterRingSeconds);

    private float RingSeconds => Mathf.Max(0.05f, settings.ringSeconds);

    public void Initialize(EnvironmentSystem _environmentSystem, InDungeonObjectManager _objectManager, RoguelikeWaveClearSweepSettings _settings, Transform _root)
    {
        settings = _settings ?? new RoguelikeWaveClearSweepSettings();
        tiles = null != _environmentSystem ? _environmentSystem.tilemapDataProvider : null;
        objectManager = _objectManager;
        root = _root;
    }

    /// <summary>필드(지형)를 새로 깔았다. 다음 연출에서 칸 지도를 다시 만든다.</summary>
    public void InvalidateField()
    {
        bFieldDirty = true;
    }

    /// <summary>
    /// 연출을 시작한다. 필드의 나무는 호출 전에 피해를 막아 두어야 한다(FreezeAllTreesForRun). _origin은 고리 중심(캐릭터 발밑),
    /// _view는 섬이 보이는 화면 사각형(월드), _bLava면 물이 용암인 티어다.
    /// </summary>
    public void Play(Vector3 _origin, Rect _view, bool _bLava, Vector3 _soundAnchor)
    {
        Stop();

        bPlaying = true;
        elapsed = 0f;
        ringCenter = _origin;
        soundAnchor = _soundAnchor;
        bShoreSoundPlayed = false;
        nextBurstSoundTime = 0f;

        if (bFieldDirty) BuildField(_view);

        // 고리가 닿는 가장 먼 육지(칸 끝까지)를 고리 끝으로 잡는다.
        ringReach = 0.5f;
        for (int i = 0; i < landCenters.Count; i++)
        {
            float d = GroundDistance(landCenters[i], ringCenter) + 0.5f;
            if (d > ringReach) ringReach = d;
        }

        CollectTrees();
        SetupRenderers(_view, _bLava);
        ApplyFrame();

        if (SoundID.None != settings.startSound) Sound.Play(settings.startSound, soundAnchor);
    }

    /// <summary>연출을 멈추고 화면에서 걷는다(런이 끊길 때). 감춰 둔 나무는 회수 때 크기가 되돌아간다.</summary>
    public void Stop()
    {
        bPlaying = false;
        pending.Clear();
        nextPending = 0;
        if (null != groundObject) groundObject.SetActive(false);
        if (null != sunObject) sunObject.SetActive(false);
    }

    /// <summary>남은 나무를 모두 바로 터뜨린다(고리를 기다리지 않고 회수해야 할 때).</summary>
    public void BurstRemaining()
    {
        BurstUpTo(float.MaxValue);
    }

    public void Tick(float _deltaTime)
    {
        if (false == bPlaying) return;

        elapsed += Mathf.Max(0f, _deltaTime);
        ApplyFrame();

        if (elapsed >= TotalSeconds()) Stop();
    }

    public void Release()
    {
        Stop();
        DestroyObject(ref groundMaterial);
        DestroyObject(ref sunMaterial);
        DestroyObject(ref groundMesh);
        DestroyObject(ref sunMesh);
        DestroyObject(ref fieldTexture);
        if (null != groundObject) UnityEngine.Object.Destroy(groundObject);
        if (null != sunObject) UnityEngine.Object.Destroy(sunObject);
        groundObject = null;
        sunObject = null;
        groundRenderer = null;
        sunRenderer = null;
        bFieldDirty = true;
    }

    // // 한 프레임

    private void ApplyFrame()
    {
        float ringSeconds = RingSeconds;
        float ringT = Mathf.Clamp01(elapsed / ringSeconds);
        // 처음엔 빠르고 끝으로 갈수록 느려진다(OutQuad).
        float ringEase = 1f - (1f - ringT) * (1f - ringT);
        float radius = ringReach * ringEase;

        BurstUpTo(radius);
        if (ringT >= 1f) BurstRemaining();

        float coolStart = Mathf.Clamp01(settings.ringCoolStart);
        float ringCool = ringT <= coolStart ? 0f : (ringT - coolStart) / Mathf.Max(0.001f, 1f - coolStart);
        bool bRingVisible = ringT < 1f;

        // 물가 빛·바다 물결: 고리가 섬 끝까지 퍼진 순간 시작한다.
        float afterRing = elapsed - ringSeconds;
        float shoreFlash = 0f, rippleDist = 0f, rippleStrength = 0f, echoDist = 0f, echoStrength = 0f;
        if (afterRing >= 0f)
        {
            if (false == bShoreSoundPlayed)
            {
                bShoreSoundPlayed = true;
                if (SoundID.None != settings.shoreSound) Sound.Play(settings.shoreSound, soundAnchor);
            }

            float flashT = afterRing / Mathf.Max(0.01f, settings.shoreFlashSeconds);
            shoreFlash = flashT < 1f ? 1f - Mathf.SmoothStep(0f, 1f, flashT) : 0f;

            Ripple(afterRing, out rippleDist, out rippleStrength);
            Ripple(afterRing - Mathf.Max(0f, settings.echoDelay), out echoDist, out echoStrength);
            echoStrength *= 0.6f;
        }

        if (null != groundMaterial && null != groundObject)
        {
            bool bVisible = bRingVisible || shoreFlash > 0f || rippleStrength > 0f || echoStrength > 0f;
            if (groundObject.activeSelf != bVisible) groundObject.SetActive(bVisible);
            groundMaterial.SetVector(RingId, new Vector4(ringCenter.x, ringCenter.y, bRingVisible ? radius : 0f, ringCool));
            groundMaterial.SetVector(ShoreId, new Vector4(shoreFlash, rippleDist, rippleStrength, 0f));
            groundMaterial.SetVector(EchoId, new Vector4(echoDist, echoStrength, 0f, 0f));
        }

        if (null != sunMaterial && null != sunObject)
        {
            SunValues(out float reveal, out float beam, out float tone, out float scatter);
            bool bVisible = beam > 0f || tone > 0f;
            if (sunObject.activeSelf != bVisible) sunObject.SetActive(bVisible);
            sunMaterial.SetVector(SunId, new Vector4(reveal, beam, tone, scatter));
        }
    }

    private void Ripple(float _time, out float _distance, out float _strength)
    {
        _distance = 0f;
        _strength = 0f;
        if (_time < 0f) return;

        float t = _time / Mathf.Max(0.01f, settings.rippleSeconds);
        if (t >= 1f) return;

        float ease = 1f - (1f - t) * (1f - t);
        _distance = Mathf.Max(0f, settings.rippleDistance) * ease;
        _strength = 1f - t;
    }

    private void SunValues(out float _reveal, out float _beam, out float _tone, out float _scatter)
    {
        float ringSeconds = RingSeconds;
        _reveal = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, settings.sunRevealSeconds));
        // 드러나는 동안 점점 밝아진다.
        _beam = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / Mathf.Max(0.01f, settings.sunRevealSeconds * 0.6f)));
        _scatter = 0f;

        float fadeStart = ringSeconds + Mathf.Max(0f, settings.sunHoldSeconds);
        if (elapsed > fadeStart)
        {
            float f = Mathf.Clamp01((elapsed - fadeStart) / Mathf.Max(0.01f, settings.sunFadeSeconds));
            // 걷힐 때는 옅어지면서 점이 성기게 흩어진다.
            _scatter = f;
            _beam *= 1f - f * f;
        }

        _tone = 0f;
        float gain = Mathf.Max(0f, settings.toneGain);
        float toneStart = fadeStart;
        float rise = Mathf.Max(0.01f, settings.toneRiseSeconds);
        float hold = Mathf.Max(0f, settings.toneHoldSeconds);
        float fall = Mathf.Max(0.01f, settings.toneFadeSeconds);
        float tt = elapsed - toneStart;
        if (tt > 0f)
        {
            if (tt < rise) _tone = gain * Mathf.SmoothStep(0f, 1f, tt / rise);
            else if (tt < rise + hold) _tone = gain;
            else _tone = gain * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((tt - rise - hold) / fall)));
        }
    }

    private float TotalSeconds()
    {
        float ringSeconds = RingSeconds;
        float shoreEnd = ringSeconds + Mathf.Max(settings.shoreFlashSeconds, Mathf.Max(0f, settings.echoDelay) + settings.rippleSeconds);
        float sunEnd = ringSeconds + Mathf.Max(0f, settings.sunHoldSeconds)
            + Mathf.Max(settings.sunFadeSeconds, settings.toneRiseSeconds + settings.toneHoldSeconds + settings.toneFadeSeconds);
        float holdEnd = ringSeconds + Mathf.Max(0f, settings.holdAfterRingSeconds);
        return Mathf.Max(shoreEnd, Mathf.Max(sunEnd, holdEnd)) + 0.05f;
    }

    // // 나무

    private void CollectTrees()
    {
        pending.Clear();
        nextPending = 0;
        if (null == objectManager) return;

        IReadOnlyList<TreeObj> trees = objectManager.ActiveTrees;
        for (int i = 0; i < trees.Count; i++)
        {
            TreeObj tree = trees[i];
            if (null == tree || tree.IsPooled || tree.bDead) continue;

            pending.Add(new PendingTree
            {
                tree = tree,
                distance = GroundDistance(tree.transform.position, ringCenter),
                resetCount = tree.ReuseCount,
            });
        }

        pending.Sort((_a, _b) => _a.distance.CompareTo(_b.distance));
    }

    private void BurstUpTo(float _radius)
    {
        while (nextPending < pending.Count && pending[nextPending].distance <= _radius)
        {
            PendingTree entry = pending[nextPending++];
            // 연출 도중 회수되어 다른 자리에 다시 쓰인 나무는 건드리지 않는다.
            if (null == entry.tree || entry.tree.ReuseCount != entry.resetCount) continue;
            if (false == objectManager.BurstTreeForRun(entry.tree)) continue;

            if (SoundID.None != settings.burstSound && elapsed >= nextBurstSoundTime)
            {
                nextBurstSoundTime = elapsed + Mathf.Max(0f, settings.burstSoundInterval);
                Sound.Play(settings.burstSound, entry.tree.transform.position);
            }
        }
    }

    private static float GroundDistance(Vector2 _a, Vector2 _b)
    {
        float dx = _a.x - _b.x;
        float dy = (_a.y - _b.y) * 2f;
        return Mathf.Sqrt(dx * dx + dy * dy);
    }

    // // 칸 지도

    /// <summary>
    /// 화면 안 칸마다 육지인지와 물가까지의 바닥 평면 거리를 담는다. 육지·물은 실제 깔린 타일(IsWaterTile)로 정하므로
    /// 섬 모양(타원·마름모)과 상관없이 해안선과 맞는다. 거리는 물가 육지 칸에서 퍼져 나가며 가장 가까운 칸을 이어받는다.
    /// </summary>
    private void BuildField(Rect _view)
    {
        bFieldDirty = false;
        landCenters.Clear();
        if (null == tiles) return;

        Vector2 c00 = tiles.CellToWorld(Vector3Int.zero);
        cellAxisA = (Vector2)tiles.CellToWorld(new Vector3Int(1, 0, 0)) - c00;
        cellAxisB = (Vector2)tiles.CellToWorld(new Vector3Int(0, 1, 0)) - c00;
        float det = cellAxisA.x * cellAxisB.y - cellAxisB.x * cellAxisA.y;
        if (Mathf.Abs(det) < 1e-6f) return;

        cellOrigin = c00;
        cellInv = new Vector4(cellAxisB.y / det, -cellAxisB.x / det, -cellAxisA.y / det, cellAxisA.x / det);

        // 화면 네 귀퉁이를 칸 좌표로 옮겨 덮는 범위를 잡는다.
        float minA = float.MaxValue, maxA = float.MinValue, minB = float.MaxValue, maxB = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = new Vector2(0 == (i & 1) ? _view.xMin : _view.xMax, 0 == (i & 2) ? _view.yMin : _view.yMax);
            Vector2 ab = WorldToCellCoord(corner);
            minA = Mathf.Min(minA, ab.x);
            maxA = Mathf.Max(maxA, ab.x);
            minB = Mathf.Min(minB, ab.y);
            maxB = Mathf.Max(maxB, ab.y);
        }

        mapMinA = Mathf.FloorToInt(minA) - 1;
        mapMinB = Mathf.FloorToInt(minB) - 1;
        mapWidth = Mathf.Clamp(Mathf.CeilToInt(maxA) + 1 - mapMinA + 1, 1, 512);
        mapHeight = Mathf.Clamp(Mathf.CeilToInt(maxB) + 1 - mapMinB + 1, 1, 512);
        int count = mapWidth * mapHeight;

        if (landCells.Length != count) landCells = new bool[count];
        for (int y = 0; y < mapHeight; y++)
        {
            for (int x = 0; x < mapWidth; x++)
            {
                landCells[x + y * mapWidth] = false == tiles.IsWaterTile(new Vector3Int(mapMinA + x, mapMinB + y, 0));
            }
        }

        // 물가 거리: 물에 맞닿은 육지 칸에서 출발해, 이웃 칸으로 "가장 가까운 출발 칸"을 넘겨 가며 퍼뜨린다(바닥 평면 거리).
        float[] dist2 = new float[count];
        int[] source = new int[count];
        Queue<int> queue = new Queue<int>(count);
        for (int i = 0; i < count; i++)
        {
            dist2[i] = float.MaxValue;
            source[i] = -1;
        }

        for (int y = 0; y < mapHeight; y++)
        {
            for (int x = 0; x < mapWidth; x++)
            {
                int i = x + y * mapWidth;
                if (false == landCells[i]) continue;

                landCenters.Add(CellCenter(x, y));
                if (false == HasWaterNeighbor(x, y)) continue;

                dist2[i] = 0f;
                source[i] = i;
                queue.Enqueue(i);
            }
        }

        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int x = i % mapWidth;
            int y = i / mapWidth;
            int src = source[i];
            Vector2 srcCenter = CellCenter(src % mapWidth, src / mapWidth);

            for (int ny = y - 1; ny <= y + 1; ny++)
            {
                if (ny < 0 || ny >= mapHeight) continue;
                for (int nx = x - 1; nx <= x + 1; nx++)
                {
                    if (nx < 0 || nx >= mapWidth || (nx == x && ny == y)) continue;
                    int n = nx + ny * mapWidth;
                    if (landCells[n]) continue;

                    Vector2 c = CellCenter(nx, ny);
                    float dx = c.x - srcCenter.x;
                    float dy = (c.y - srcCenter.y) * 2f;
                    float d2 = dx * dx + dy * dy;
                    if (d2 >= dist2[n]) continue;
                    if (Mathf.Sqrt(d2) - HalfCellEdge > MaxShoreDistance + 1f) continue;

                    dist2[n] = d2;
                    source[n] = src;
                    queue.Enqueue(n);
                }
            }
        }

        if (null == fieldTexture || fieldTexture.width != mapWidth || fieldTexture.height != mapHeight)
        {
            DestroyObject(ref fieldTexture);
            fieldTexture = new Texture2D(mapWidth, mapHeight, TextureFormat.RGHalf, false, true)
            {
                name = "RoguelikeWaveClearField",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
        }

        ushort[] data = new ushort[count * 2];
        ushort landOne = Mathf.FloatToHalf(1f);
        ushort landZero = Mathf.FloatToHalf(0f);
        ushort landDist = Mathf.FloatToHalf(-HalfCellEdge);
        for (int i = 0; i < count; i++)
        {
            if (landCells[i])
            {
                data[i * 2] = landOne;
                data[i * 2 + 1] = landDist;
                continue;
            }

            float d = float.MaxValue == dist2[i] ? MaxShoreDistance : Mathf.Min(MaxShoreDistance, Mathf.Sqrt(dist2[i]) - HalfCellEdge);
            data[i * 2] = landZero;
            data[i * 2 + 1] = Mathf.FloatToHalf(Mathf.Max(0f, d));
        }

        fieldTexture.SetPixelData(data, 0);
        fieldTexture.Apply(false, false);
    }

    private bool HasWaterNeighbor(int _x, int _y)
    {
        for (int ny = _y - 1; ny <= _y + 1; ny++)
        {
            for (int nx = _x - 1; nx <= _x + 1; nx++)
            {
                if (nx == _x && ny == _y) continue;
                // 지도 밖은 물로 친다(TileMapGenerator도 맵 밖을 물로 본다).
                if (nx < 0 || ny < 0 || nx >= mapWidth || ny >= mapHeight) return true;
                if (false == landCells[nx + ny * mapWidth]) return true;
            }
        }

        return false;
    }

    private Vector2 CellCenter(int _x, int _y)
    {
        return cellOrigin + cellAxisA * (mapMinA + _x) + cellAxisB * (mapMinB + _y);
    }

    private Vector2 WorldToCellCoord(Vector2 _world)
    {
        Vector2 d = _world - cellOrigin;
        return new Vector2(cellInv.x * d.x + cellInv.y * d.y, cellInv.z * d.x + cellInv.w * d.y);
    }

    // // 그리기

    private void SetupRenderers(Rect _view, bool _bLava)
    {
        if (null != settings.groundMaterial && null != fieldTexture)
        {
            EnsureQuad(ref groundObject, ref groundRenderer, ref groundMesh, "RoguelikeWaveClearGround", settings.groundSortingLayer, settings.groundSortingOrder);
            if (null == groundMaterial || groundMaterial.shader != settings.groundMaterial.shader)
            {
                DestroyObject(ref groundMaterial);
                groundMaterial = new Material(settings.groundMaterial) { name = settings.groundMaterial.name + " (Run)", hideFlags = HideFlags.DontSave };
            }

            groundRenderer.sharedMaterial = groundMaterial;
            SetQuad(groundMesh, _view);
            groundMaterial.SetTexture(FieldTexId, fieldTexture);
            groundMaterial.SetVector(FieldMapId, new Vector4(mapMinA, mapMinB, 1f / mapWidth, 1f / mapHeight));
            groundMaterial.SetVector(CellOriginId, new Vector4(cellOrigin.x, cellOrigin.y, 0f, 0f));
            groundMaterial.SetVector(CellInvId, cellInv);
            groundMaterial.SetVector(RingWhiteId, settings.ringWhite);
            groundMaterial.SetVector(RingLightId, settings.ringLight);
            groundMaterial.SetVector(RingMidId, settings.ringMid);
            groundMaterial.SetVector(RingDarkId, settings.ringDark);
            groundMaterial.SetVector(ShoreWhiteId, _bLava ? settings.lavaWhite : settings.waterWhite);
            groundMaterial.SetVector(ShoreLightId, _bLava ? settings.lavaLight : settings.waterLight);
            groundMaterial.SetVector(ShoreMidId, _bLava ? settings.lavaMid : settings.waterMid);
            groundMaterial.SetVector(ShoreDarkId, _bLava ? settings.lavaDark : settings.waterDark);
            groundObject.SetActive(true);
        }

        if (null != settings.sunMaterial)
        {
            EnsureQuad(ref sunObject, ref sunRenderer, ref sunMesh, "RoguelikeWaveClearSun", settings.sunSortingLayer, settings.sunSortingOrder);
            if (null == sunMaterial || sunMaterial.shader != settings.sunMaterial.shader)
            {
                DestroyObject(ref sunMaterial);
                sunMaterial = new Material(settings.sunMaterial) { name = settings.sunMaterial.name + " (Run)", hideFlags = HideFlags.DontSave };
            }

            sunRenderer.sharedMaterial = sunMaterial;
            SetQuad(sunMesh, _view);
            sunMaterial.SetVector(ViewId, new Vector4(_view.xMin, _view.yMin, _view.width, _view.height));
            sunObject.SetActive(true);
        }
    }

    private void EnsureQuad(ref GameObject _object, ref MeshRenderer _renderer, ref Mesh _mesh, string _name, string _layer, int _order)
    {
        if (null == _object)
        {
            _object = new GameObject(_name);
            if (null != root) _object.transform.SetParent(root, false);
            _object.AddComponent<MeshFilter>();
            _renderer = _object.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        // 부모가 옮겨져 있어도 월드 좌표 그대로 그리도록 자리를 원점에 둔다.
        _object.transform.position = Vector3.zero;
        _object.transform.rotation = Quaternion.identity;
        _object.transform.localScale = Vector3.one;

        if (null == _mesh)
        {
            _mesh = new Mesh { name = _name, hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
        }

        _object.GetComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer.sortingLayerName = _layer;
        _renderer.sortingOrder = _order;
    }

    private static readonly int[] QuadTriangles = { 0, 1, 2, 0, 2, 3 };
    private readonly Vector3[] quadVertices = new Vector3[4];

    private void SetQuad(Mesh _mesh, Rect _rect)
    {
        quadVertices[0] = new Vector3(_rect.xMin, _rect.yMin, 0f);
        quadVertices[1] = new Vector3(_rect.xMin, _rect.yMax, 0f);
        quadVertices[2] = new Vector3(_rect.xMax, _rect.yMax, 0f);
        quadVertices[3] = new Vector3(_rect.xMax, _rect.yMin, 0f);
        _mesh.Clear();
        _mesh.vertices = quadVertices;
        _mesh.triangles = QuadTriangles;
        _mesh.bounds = new Bounds(new Vector3(_rect.center.x, _rect.center.y, 0f), new Vector3(_rect.width, _rect.height, 1f));
    }

    private static void DestroyObject<T>(ref T _object) where T : UnityEngine.Object
    {
        if (null != _object) UnityEngine.Object.Destroy(_object);
        _object = null;
    }
}
