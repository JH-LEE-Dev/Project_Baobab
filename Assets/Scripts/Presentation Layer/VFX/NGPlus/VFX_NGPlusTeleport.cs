using PresentationLayer.VFX;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// [새 게임+ 전용] 텔레포트 연출. 몸이 빛 한 줄로 접혀 사라졌다가, 도착점에서 그 빛이 다시 몸으로 펴진다.
///
/// 1. 출발: 몸 실루엣이 가로로 접혀(NGPlusTeleportGhost 셰이더) 가는 빛줄이 되고, 아래부터 위로 빠져나간다.
/// 2. 이동: 가는 빛줄기 하나가 포물선을 그리며 도착점 위로 건너간다.
/// 3. 도착: 빛줄이 위에서 내려와 몸으로 펴지고, 다 펴진 순간(TeleportHideDuration) 진짜 몸으로 바뀐다. 발밑에 얇은 고리 하나와 꽃잎 몇 장이 퍼진다.
///
/// 줄기와 고리는 32PPU 픽셀 격자에 매 프레임 다시 그린다(PixelPainter, 정점 알파 = 발광 세기).
/// 재생 중 힙 할당이 없고, 씬이 내려가면 함께 사라진다.
/// </summary>
[DefaultExecutionOrder(10000)] // 몸의 정렬값이 정해진 뒤에 따라간다
public class VFX_NGPlusTeleport : MonoBehaviour
{
    private const float PixelsPerUnit = 32f;

    // // 꽃잎
    private const int FramePixels = 4;
    private const int FrameCount = 4;
    private const float PetalSize = FramePixels / PixelsPerUnit;
    private const int MaxParticles = 96;
    private const int DeparturePetalCount = 5;
    private const int ArrivalPetalCount = 9;

    // // 정렬
    private const string SortingLayerName = "Objects";
    // 돌풍 꽃잎과 같은 자리(물체 맨 앞). 빛줄기는 그 바로 아래.
    private const int PetalSortingOrder = 32767;
    private const int AirSortingOrder = 32766;

    // // 접히고 펴지는 몸(초)
    private const float FoldSeconds = 0.07f;
    // 접힌 빛줄이 아래부터 위로 빠지기 시작하는 때와 다 빠진 때
    private const float LineLeaveStart = 0.06f;
    private const float LineLeaveEnd = 0.13f;
    // 도착점의 빛줄이 내려오기 시작하는 때와 다 내려온 때. 그 뒤 몸이 나타날 때까지 펴진다.
    private const float LineStart = 0.055f;
    private const float LineEnd = 0.08f;
    // 물리 틱 때문에 몸이 조금 늦게 나타나도 비지 않게, 다 펴진 채로 기다리는 여유
    private const float HoldSeconds = 0.06f;
    // 접힌 빛줄의 꼭대기 높이(픽셀). 빛줄기가 여기서 떠나 여기로 내려앉는다.
    private const float LineTopPx = 24f;
    private const float LineWidth = 3f;

    // // 빛줄기
    private const float ArcHeadStart = 0.02f;
    private const float ArcHeadEnd = 0.065f;
    private const float ArcTailStart = 0.06f;
    private const float ArcTailEnd = 0.18f;
    private const float ArcWidth = 3f;
    private const float ArcLiftMax = 24f;
    private const float ArcLiftRatio = 0.1f;
    private const float ArcSlopeLiftRatio = 0.34f;
    private const float StepPx = 0.7f;

    // // 발밑 고리
    private const float RingSeconds = 0.32f;
    private const float RingStartRadius = 7f;
    private const float RingEndRadius = 23f;
    private const float IsoSquash = 0.5f;

    private const int SlotCount = 3;
    private const float SlotSeconds = 0.55f;
    private const int QuadBudget = 800;

    private static readonly Color32[] PetalColors =
    {
        new Color32(255, 255, 255, 255),
        new Color32(226, 255, 218, 255),
        new Color32(184, 240, 166, 255),
        new Color32(255, 214, 92, 255),
    };

    // 뜨거운 흰 머리 -> 흰 -> 연두빛 흰 -> 연두. 알파는 발광 세기다.
    private readonly Color32[] tones = new Color32[4];

    private sealed class Slot
    {
        public bool bActive;
        public bool bArrived;
        public float time;
        public float ringTime;
        public Vector2 from;
        public Vector2 to;
        public float lift;
    }

    private readonly System.Collections.Generic.List<SpriteRenderer> sources = new System.Collections.Generic.List<SpriteRenderer>(8);
    private SpriteRenderer[] sourceArray;
    // 짝수 칸은 접히는 출발 실루엣, 홀수 칸은 펴지는 도착 실루엣
    private const int GhostCount = 4;
    private readonly DashAfterimage[] ghosts = new DashAfterimage[GhostCount];
    private readonly SortingGroup[] ghostGroups = new SortingGroup[GhostCount];
    private readonly Material[] ghostMaterials = new Material[GhostCount];
    private int currentPair;
    private Material ghostMaterial;
    private static readonly int BodyID = Shader.PropertyToID("_Body");
    private static readonly int TimingID = Shader.PropertyToID("_Timing");
    private SortingGroup bodyGroup;

    private readonly Slot[] slots = new Slot[SlotCount];
    private int currentSlot;
    private bool bDrawing;

    private const int LayerGround = 0;
    private const int LayerAir = 1;
    private const int LayerCount = 2;
    private readonly PixelQuadBuffer[] buffers = new PixelQuadBuffer[LayerCount];
    private readonly PixelPainter[] painters = new PixelPainter[LayerCount];
    private readonly Mesh[] meshes = new Mesh[LayerCount];
    private readonly MeshRenderer[] meshRenderers = new MeshRenderer[LayerCount];
    private readonly ulong[] hashes = new ulong[LayerCount];
    private readonly int[] vertexCounts = { -1, -1 };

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
        if (null == bodyGroup) bodyGroup = _character.GetComponentInChildren<SortingGroup>(true);

        currentSlot = (currentSlot + 1) % SlotCount;
        Slot slot = slots[currentSlot];
        slot.bActive = true;
        slot.bArrived = false;
        slot.time = 0f;
        slot.ringTime = 0f;
        slot.from = (Vector2)_from * PixelsPerUnit;
        slot.to = (Vector2)_to * PixelsPerUnit;
        // 비스듬히 오르내릴 때는 더 솟게 해, 어느 방향이든 위로 떠났다가 아래로 내려앉는 곡선이 된다(곧은 세로 방향은 그대로 둔다).
        Vector2 path = slot.to - slot.from;
        float distance = Mathf.Max(1f, path.magnitude);
        slot.lift = Mathf.Min(ArcLiftMax, distance * ArcLiftRatio + Mathf.Abs(path.y) * ArcSlopeLiftRatio * Mathf.Abs(path.x) / distance);
        bDrawing = true;

        ShowBodies(_from, _to, _travelTime);

        // 접힌 자리에서 꽃잎 몇 장이 빛을 따라 떠오른다.
        Vector2 direction = ((Vector2)(_to - _from)).normalized;
        for (int i = 0; i < DeparturePetalCount; i++)
        {
            Vector2 position = (Vector2)_from + new Vector2(Range(-0.2f, 0.2f), Range(0.1f, 0.85f));
            Emit(position, direction * Range(0.4f, 1.8f) + Vector2.up * Range(0.6f, 2f), Range(0.35f, 0.8f));
        }
    }

    public void PlayArrival(Vector3 _position)
    {
        slots[currentSlot].bArrived = true;
        // 펴진 실루엣이 있던 자리에 진짜 몸이 나타난다.
        DashAfterimage opened = ghosts[currentPair * 2 + 1];
        if (null != opened) opened.Hide();

        float start = Range(0f, Mathf.PI * 2f);
        for (int i = 0; i < ArrivalPetalCount; i++)
        {
            float angle = start + (i + Range(-0.35f, 0.35f)) / ArrivalPetalCount * Mathf.PI * 2f;
            Vector2 radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * IsoSquash);
            Emit((Vector2)_position + radial * 0.25f + Vector2.up * Range(0.05f, 0.5f), radial * Range(1.6f, 3.4f) + Vector2.up * Range(0.3f, 1.3f), Range(0.45f, 0.95f));
        }
    }

    private void LateUpdate()
    {
        if (null != LateTick) LateTick();
        if (false == bDrawing) return;

        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f) return;

        bDrawing = false;
        for (int i = 0; i < LayerCount; i++) painters[i].Begin(buffers[i], Matrix4x4.identity, 0f);
        for (int i = 0; i < SlotCount; i++)
        {
            Slot slot = slots[i];
            if (false == slot.bActive) continue;

            slot.time += deltaTime;
            if (true == slot.bArrived) slot.ringTime += deltaTime;
            if (SlotSeconds <= slot.time)
            {
                slot.bActive = false;
                continue;
            }

            bDrawing = true;
            if (true == slot.bArrived) DrawRing(slot);
            DrawArc(slot);
            DrawLines(slot);
        }

        if (null != bodyGroup)
        {
            MeshRenderer ground = meshRenderers[LayerGround];
            if (ground.sortingLayerID != bodyGroup.sortingLayerID) ground.sortingLayerID = bodyGroup.sortingLayerID;
            if (ground.sortingOrder != bodyGroup.sortingOrder - 1) ground.sortingOrder = bodyGroup.sortingOrder - 1;
            // 펴지는 실루엣은 도착점의 몸과 같은 깊이에 있어야 한다(찍을 때는 아직 출발점의 값이었다).
            SortingGroup opened = ghostGroups[currentPair * 2 + 1];
            if (null != opened && opened.sortingOrder != bodyGroup.sortingOrder) opened.sortingOrder = bodyGroup.sortingOrder;
        }
        for (int i = 0; i < LayerCount; i++) painters[i].Commit(meshes[i], meshRenderers[i], ref hashes[i], ref vertexCounts[i]);
    }

    private void Emit(Vector2 _position, Vector2 _velocity, float _lifetime)
    {
        ParticleSystem.EmitParams emitParams = new ParticleSystem.EmitParams();
        emitParams.position = new Vector3(_position.x, _position.y, 0f);
        emitParams.velocity = _velocity;
        emitParams.startLifetime = _lifetime;
        emitParams.startSize = PetalSize;
        // 노란 꽃술은 드물게 섞는다.
        float pick = NextRandom01();
        emitParams.startColor = PetalColors[(pick < 0.42f) ? 0 : (pick < 0.7f) ? 1 : (pick < 0.88f) ? 2 : 3];
        petals.Emit(emitParams, 1);
    }

    // // 그리기

    // 출발한 빛줄의 꼭대기에서 도착할 빛줄의 꼭대기로 건너가는 줄기 하나. 꼬리는 늦게 떠나 천천히 머리를 따라잡는다.
    private void DrawArc(Slot _slot)
    {
        float headTime = Mathf.Clamp01((_slot.time - ArcHeadStart) / (ArcHeadEnd - ArcHeadStart));
        float tailTime = Mathf.Clamp01((_slot.time - ArcTailStart) / (ArcTailEnd - ArcTailStart));
        float head = headTime;
        float tail = 1f - (1f - tailTime) * (1f - tailTime);
        float length = (head - tail) * (Vector2.Distance(_slot.from, _slot.to) + _slot.lift);
        if (length < 1f) return;

        PixelPainter painter = painters[LayerAir];
        int count = Mathf.CeilToInt(length / StepPx);
        float width = ArcWidth * (1f - 0.6f * tailTime);
        int lastX = int.MinValue;
        int lastY = int.MinValue;
        for (int i = 0; i <= count; i++)
        {
            float u = (float)i / count;
            float ratio = Mathf.Lerp(tail, head, u);
            Vector2 point = ArcPoint(_slot, ratio);
            int x = Mathf.FloorToInt(point.x);
            int y = Mathf.FloorToInt(point.y);
            if (x == lastX && y == lastY) continue;
            lastX = x;
            lastY = y;

            // 가운데보다 머리 쪽이 굵고 두 끝은 1픽셀로 뾰족하다.
            int size = Mathf.Max(1, Mathf.RoundToInt(width * Mathf.Sin(Mathf.Pow(u, 1.7f) * Mathf.PI)));
            float heat = u - tailTime * 0.7f;
            Color32 color = tones[(0.55f < heat) ? 0 : (0.25f < heat) ? 1 : (0f < heat) ? 2 : 3];
            Vector2 slope = ArcPoint(_slot, ratio + 0.01f) - ArcPoint(_slot, ratio - 0.01f);
            if (Mathf.Abs(slope.y) <= Mathf.Abs(slope.x)) painter.Rect(x, y - size / 2, x + 1, y - size / 2 + size, color);
            else painter.Rect(x - size / 2, y, x - size / 2 + size, y + 1, color);
        }
    }

    private static Vector2 ArcPoint(Slot _slot, float _ratio)
    {
        Vector2 point = Vector2.LerpUnclamped(_slot.from, _slot.to, _ratio);
        point.y += LineTopPx + _slot.lift * 4f * _ratio * (1f - _ratio);
        return point;
    }

    // 접힌 몸의 빛줄. 출발점에서는 아래부터 위로 빠지고, 도착점에서는 위에서 아래로 내려온 뒤 펴지는 몸에 묻힌다.
    private void DrawLines(Slot _slot)
    {
        float leave = Mathf.Clamp01((_slot.time - LineLeaveStart) / (LineLeaveEnd - LineLeaveStart));
        if (FoldSeconds * 0.6f < _slot.time && leave < 1f) DrawLine(_slot.from, LineTopPx * leave * leave, LineTopPx);

        float drop = Mathf.Clamp01((_slot.time - LineStart) / (LineEnd - LineStart));
        if (0f < drop && _slot.time < LineEnd + 0.012f) DrawLine(_slot.to, LineTopPx * (1f - drop), LineTopPx);
    }

    // _bottom ~ _top(발에서 잰 픽셀 높이)의 세로줄. 가운데는 도톰하고 양 끝 몇 픽셀은 한 줄로 뾰족하다.
    private void DrawLine(Vector2 _feet, float _bottom, float _top)
    {
        int x = Mathf.FloorToInt(_feet.x);
        int bottom = Mathf.FloorToInt(_feet.y + _bottom);
        int top = Mathf.FloorToInt(_feet.y + _top);
        if (top <= bottom) return;

        PixelPainter painter = painters[LayerAir];
        painter.Rect(x, bottom, x + 1, top, tones[0]);
        int half = (int)LineWidth / 2;
        int inset = Mathf.Min(4, (top - bottom) / 3);
        painter.Rect(x - half, bottom + inset, x - half + (int)LineWidth, top - inset, tones[0]);
    }

    // 발밑에서 한 번 퍼지는 얇은 고리. 느려지면서 식고, 마지막에는 토막으로 끊어지며 사라진다.
    private void DrawRing(Slot _slot)
    {
        float t = _slot.ringTime / RingSeconds;
        if (1f <= t) return;

        float grow = 1f - (1f - t) * (1f - t) * (1f - t);
        int radiusX = Mathf.RoundToInt(Mathf.Lerp(RingStartRadius, RingEndRadius, grow));
        int radiusY = Mathf.RoundToInt(radiusX * IsoSquash);
        int x = Mathf.FloorToInt(_slot.to.x);
        int y = Mathf.FloorToInt(_slot.to.y) + 1;
        Color32 color = tones[(t < 0.18f) ? 0 : (t < 0.45f) ? 1 : (t < 0.75f) ? 2 : 3];
        PixelPainter painter = painters[LayerGround];
        int gap = (t < 0.5f) ? 0 : Mathf.CeilToInt((t - 0.5f) * 2f * 9f);
        painter.RingArc(x, y, radiusX, radiusY, 0 == gap ? 1 : 11 - gap, gap, 0f, color);
        // 처음에는 두 겹으로 도톰하게
        if (t < 0.3f) painter.RingArc(x, y, radiusX - 1, radiusY - 1, 1, 0, 0f, color);
    }

    // // 접히고 펴지는 몸

    // 지금 모습 그대로의 실루엣을 출발점과 도착점에 하나씩 찍는다. 셰이더가 알파를 남은 시간으로 읽어 접고 편다.
    private void ShowBodies(Vector3 _from, Vector3 _to, float _travelTime)
    {
        if (null == ghostMaterial || null == bodyGroup) return;

        bodyGroup.GetComponentsInChildren(true, sources);
        if (null == sourceArray || sourceArray.Length != sources.Count) sourceArray = new SpriteRenderer[sources.Count];
        for (int i = 0; i < sourceArray.Length; i++) sourceArray[i] = sources[i];
        sources.Clear();

        currentPair = (currentPair + 1) % (GhostCount / 2);
        float openSeconds = _travelTime + HoldSeconds;
        ShowBody(currentPair * 2, _from, Vector3.zero, FoldSeconds, new Vector4(0f, 0f, 1f, 0f));
        ShowBody(currentPair * 2 + 1, _to, _to - _from, openSeconds, new Vector4(1f, LineEnd / openSeconds, _travelTime / openSeconds, 0f));
    }

    private void ShowBody(int _index, Vector3 _feet, Vector3 _offset, float _duration, Vector4 _timing)
    {
        if (null == ghosts[_index])
        {
            ghostMaterials[_index] = new Material(ghostMaterial);
            ghosts[_index] = DashAfterimage.Create(sourceArray.Length, ghostMaterials[_index]);
            ghostGroups[_index] = ghosts[_index].GetComponent<SortingGroup>();
        }
        ghostMaterials[_index].SetVector(BodyID, new Vector4(_feet.x, _feet.y, 0f, 0f));
        ghostMaterials[_index].SetVector(TimingID, _timing);
        ghosts[_index].Show(sourceArray, _offset, bodyGroup.sortingLayerID, bodyGroup.sortingOrder, Color.white, 1f, _duration);
    }

    // // 준비

    private void Setup(NGPlusVfxSet _vfxSet)
    {
        ghostMaterial = _vfxSet.teleportGhostMaterial;
        for (int i = 0; i < SlotCount; i++) slots[i] = new Slot();

        SetTone(0, 255, 255, 255, 0.55f);
        SetTone(1, 250, 255, 246, 0.1f);
        SetTone(2, 226, 255, 218, 0f);
        SetTone(3, 184, 240, 166, 0f);

        for (int i = 0; i < LayerCount; i++)
        {
            buffers[i] = new PixelQuadBuffer(QuadBudget);
            painters[i] = new PixelPainter();
            CreateLayer(i, _vfxSet.teleportLightMaterial);
        }

        SetupPetals(_vfxSet);
    }

    private void SetTone(int _index, byte _r, byte _g, byte _b, float _glow)
    {
        Color color = new Color(_r / 255f, _g / 255f, _b / 255f, 1f);
        // 정점 색은 셰이더가 그대로 내보내므로 선형 색 공간이면 선형으로 바꿔 넣는다.
        if (ColorSpace.Linear == QualitySettings.activeColorSpace) color = color.linear;
        color.a = _glow;
        tones[_index] = color;
    }

    private void CreateLayer(int _index, Material _material)
    {
        GameObject layer = new GameObject((LayerGround == _index) ? "Ring" : "Arc");
        layer.transform.SetParent(transform, false);
        MeshFilter filter = layer.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = layer.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = _material;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.sortingLayerName = SortingLayerName;
        meshRenderer.sortingOrder = AirSortingOrder;
        meshRenderer.enabled = false;

        Mesh mesh = new Mesh { name = "NGPlusTeleportLight" };
        mesh.MarkDynamic();
        filter.sharedMesh = mesh;
        PixelQuadBuffer.ReserveMesh(mesh, QuadBudget);
        meshes[_index] = mesh;
        meshRenderers[_index] = meshRenderer;
    }

    private void SetupPetals(NGPlusVfxSet _vfxSet)
    {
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
        main.gravityModifier = 0.5f / Mathf.Max(0.0001f, Physics.gravity.magnitude);
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

        ParticleSystem.EmissionModule emission = petals.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = petals.shape;
        shape.enabled = false;

        // 바람에 떠밀렸다가 금세 느려져 하늘거린다.
        ParticleSystem.LimitVelocityOverLifetimeModule drag = petals.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.limit = 100f;
        drag.dampen = 0f;
        drag.drag = 5f;
        drag.multiplyDragByParticleSize = false;
        drag.multiplyDragByParticleVelocity = false;

        ParticleSystem.NoiseModule noise = petals.noise;
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 1.3f;
        noise.scrollSpeed = 0.6f;
        noise.quality = ParticleSystemNoiseQuality.Low;

        // 뒤집히듯 그림 4장을 돌린다. 저마다 다른 장에서 시작한다.
        ParticleSystem.TextureSheetAnimationModule sheet = petals.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = FrameCount;
        sheet.numTilesY = 1;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.99f);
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
        particleRenderer.sortingOrder = PetalSortingOrder;
        particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
        particleRenderer.receiveShadows = false;
        particleRenderer.minParticleSize = 0f;
        particleRenderer.maxParticleSize = 1f;

        petals.Play();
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
            if (null != ghostMaterials[i]) Destroy(ghostMaterials[i]);
        }
        for (int i = 0; i < meshes.Length; i++)
        {
            if (null != meshes[i]) Destroy(meshes[i]);
        }
        if (null != petalMaterial) Destroy(petalMaterial);
        if (null != petalTexture) Destroy(petalTexture);
    }
}
