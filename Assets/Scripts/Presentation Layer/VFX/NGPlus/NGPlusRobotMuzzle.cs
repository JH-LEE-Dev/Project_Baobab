using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 새 게임+ 벌목 로봇+ 드론의 포구 연출(본편 레이저용 충전 소용돌이 대신 나온다). RobotPierceSystem이 하나를 들고 모든 드론이 같이 쓴다.
/// - 장전: 타격까지 남은 시간에 맞춰 1칸 입자가 포구로 모이고 빛 덩어리가 커진다. 헛스윙이면 그 자리에서 잦아든다.
/// - 쏘는 순간 사라진다(발사 뒤 그림은 VFX_NGPlusRobotRail이 그린다).
/// 귀환 경고창으로 드론이 멈춘 동안에는 장전 빛을 그대로 두었다가 이어서 채운다. 그 밖에 드론이 Drive를 부르지 않게 되면
/// (모드 해제) 저절로 잦아들고, 드론이 꺼지면 바로 치운다. 시각 전용이다.
/// </summary>
public sealed class NGPlusRobotMuzzle
{
    private sealed class Slot
    {
        public Drone drone;
        public MeshRenderer renderer;  // 모여드는 입자와 빛 덩어리
        public SpriteRenderer orb;     // 다 차 갈 때의 빛 덩어리(시트)
        public float charge;
        public int seed;
        public int drivenFrame;
        public bool bCharging;
        public bool bBlue;
        public Vector2 center;         // 빛이 모이는 칸(y 아래)
        public Vector2 direction;      // 칸 방향(y 아래)
        public Vector3 dronePosition;  // 마지막으로 불렸을 때의 드론 자리
    }

    private const float CancelDuration = 0.12f; // 장전을 멈췄을 때 잦아드는 시간
    private const float PixelsPerUnit = 32f;
    private const int MoteCount = 34;            // 셰이더의 입자 수와 같다. 뒤에 빛 덩어리 사각형 하나
    private const int OrbColumns = 6;

    private static readonly int ChargeId = Shader.PropertyToID("_Charge");
    private static readonly int MuzzleId = Shader.PropertyToID("_Muzzle");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int AnimId = Shader.PropertyToID("_Anim");

    private readonly NGPlusVfxSet vfx;
    private readonly Transform root;
    private readonly List<Slot> slots = new List<Slot>(4);
    private readonly Stack<Slot> free = new Stack<Slot>(4);
    private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
    private readonly Material chargeNormal, chargeOverheat, orbNormal, orbOverheat;
    private readonly Mesh mesh;

    public NGPlusRobotMuzzle(NGPlusVfxSet _vfx, Transform _root)
    {
        vfx = _vfx;
        root = _root;
        if (null == _vfx || null == _vfx.railMaterial) return;

        Material overheat = null != _vfx.railOverheatMaterial ? _vfx.railOverheatMaterial : _vfx.railMaterial;
        chargeNormal = VFX_NGPlusRobotRail.NewMaterial(_vfx.railMaterial, "NG_RAIL_CHARGE");
        chargeOverheat = VFX_NGPlusRobotRail.NewMaterial(overheat, "NG_RAIL_CHARGE");
        orbNormal = VFX_NGPlusRobotRail.NewMaterial(_vfx.railMaterial, "NG_RAIL_SPRITE");
        orbOverheat = VFX_NGPlusRobotRail.NewMaterial(overheat, "NG_RAIL_SPRITE");
        mesh = CreateMesh();
    }

    /// <summary>드론이 매 프레임 부른다. _bCharging = 이번 스윙이 아직 쏘기 전, _timeUntilImpact = 쏘기까지 남은 시간(초).</summary>
    public void Drive(Drone _drone, CustomSortable _sortable, Vector3 _muzzle, int _dirIndex, bool _bCharging, float _timeUntilImpact, bool _bBlue)
    {
        Slot slot = Find(_drone);
        if (null == slot)
        {
            if (!_bCharging) return;
            slot = Take(_drone);
            if (null == slot) return;
        }

        float dt = Time.deltaTime;
        slot.drivenFrame = Time.frameCount;
        slot.dronePosition = _drone.transform.position;
        if (_bCharging)
        {
            if (!slot.bCharging) slot.charge = 0f;
            // 남은 시간으로 나눠 올리므로 공격 속도가 도중에 바뀌어도 쏘는 순간 꽉 찬다.
            slot.charge = Mathf.Lerp(slot.charge, 1f, dt / Mathf.Max(_timeUntilImpact + dt, 0.0001f));
        }
        else
        {
            slot.charge = Mathf.Max(slot.charge - dt / CancelDuration, 0f);
        }
        slot.bCharging = _bCharging;
        slot.bBlue = _bBlue;

        float angle = _dirIndex * 45f * Mathf.Deg2Rad;
        slot.direction = new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle));
        slot.center = new Vector2(Mathf.Floor(_muzzle.x * PixelsPerUnit + 0.5f), -Mathf.Floor(_muzzle.y * PixelsPerUnit + 0.5f));

        // 보는 방향이 화면 안쪽(우상·상·좌상)이면 본체 뒤, 아니면 앞에 그린다(본편 충전 이펙트와 같은 규칙).
        bool bFacingUp = _dirIndex >= 1 && _dirIndex <= 3;
        if (null != _sortable)
        {
            int order = _sortable.ComputeSortingOrder(_drone.transform.position.y) + (bFacingUp ? -1 : 1);
            slot.renderer.sortingOrder = order;
            slot.orb.sortingOrder = order;
        }
        Apply(slot);
    }

    /// <summary>쏘는 순간 부른다.</summary>
    public void Fired(Drone _drone)
    {
        Slot slot = Find(_drone);
        if (null == slot) return;
        slot.charge = 0f;
        slot.bCharging = false;
        Apply(slot);
    }

    /// <summary>드론이 부르지 않은 포구를 잦아들게 하고, 꺼진 드론의 것은 치운다. RobotPierceSystem이 매 프레임 부른다.</summary>
    public void Tick()
    {
        for (int i = slots.Count - 1; i >= 0; i--)
        {
            Slot slot = slots[i];
            if (null == slot.drone || !slot.drone.gameObject.activeInHierarchy)
            {
                Release(i);
                continue;
            }
            // 드론과 이 시스템 중 누가 먼저 도는지는 정해져 있지 않으므로, 직전 프레임에 불렸으면 살아 있는 것으로 본다.
            if (Time.frameCount - slot.drivenFrame <= 1) continue;

            // 멈춘 드론은 제자리에 그대로 있다. 장전 중이었으면 빛을 유지한다(다시 소환된 드론은 자리가 바뀌므로 잦아든다).
            if (!slot.bCharging || !slot.drone.transform.position.Equals(slot.dronePosition))
            {
                slot.bCharging = false;
                slot.charge = Mathf.Max(slot.charge - Time.deltaTime / CancelDuration, 0f);
            }
            Apply(slot);
        }
    }

    public void Clear()
    {
        for (int i = slots.Count - 1; i >= 0; i--) Release(i);
    }

    public void Dispose()
    {
        if (null == mesh) return;
        Object.Destroy(mesh);
        Object.Destroy(chargeNormal);
        Object.Destroy(chargeOverheat);
        Object.Destroy(orbNormal);
        Object.Destroy(orbOverheat);
    }

    private void Apply(Slot _slot)
    {
        bool bShown = _slot.charge > 0f;
        if (_slot.renderer.enabled != bShown) _slot.renderer.enabled = bShown;

        float u = _slot.charge;
        Sprite[] frames = vfx.railOrbFrames;
        bool bOrb = u > 0.62f && null != frames && frames.Length >= OrbColumns * 2;
        if (_slot.orb.enabled != bOrb) _slot.orb.enabled = bOrb;
        if (!bShown) return;

        float anim = Time.time % 1000f;
        Material chargeMaterial = _slot.bBlue ? chargeOverheat : chargeNormal;
        if (_slot.renderer.sharedMaterial != chargeMaterial) _slot.renderer.sharedMaterial = chargeMaterial;
        Vector2 center = _slot.center + _slot.direction * 2f;
        block.SetFloat(ChargeId, u);
        block.SetVector(MuzzleId, new Vector4(center.x, center.y, 0f, 0f));
        block.SetFloat(SeedId, _slot.seed);
        block.SetFloat(AnimId, anim);
        _slot.renderer.SetPropertyBlock(block);

        if (!bOrb) return;
        Material orbMaterial = _slot.bBlue ? orbOverheat : orbNormal;
        if (_slot.orb.sharedMaterial != orbMaterial) _slot.orb.sharedMaterial = orbMaterial;
        bool bFull = u > 0.84f;
        Sprite sprite = frames[(bFull ? 0 : 1) * OrbColumns + Mathf.FloorToInt(anim * 24f) % OrbColumns];
        if (_slot.orb.sprite != sprite) _slot.orb.sprite = sprite;
        Vector2 at = center + _slot.direction * (bFull ? 4f : 0f);
        _slot.orb.transform.position = new Vector3(Mathf.Floor(at.x + 0.5f) / PixelsPerUnit, -Mathf.Floor(at.y + 0.5f) / PixelsPerUnit, 0f);
    }

    private Slot Find(Drone _drone)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (ReferenceEquals(slots[i].drone, _drone)) return slots[i];
        }
        return null;
    }

    private Slot Take(Drone _drone)
    {
        if (null == mesh) return null;

        Slot slot = free.Count > 0 ? free.Pop() : Create();
        slot.drone = _drone;
        slot.charge = 0f;
        slot.bCharging = false;
        slots.Add(slot);
        return slot;
    }

    private Slot Create()
    {
        GameObject go = new GameObject("Muzzle");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = chargeNormal;
        renderer.sortingLayerName = "Objects"; // 드론 본체와 같은 층
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.enabled = false;

        GameObject orbObject = new GameObject("MuzzleOrb");
        orbObject.transform.SetParent(root, false);
        SpriteRenderer orb = orbObject.AddComponent<SpriteRenderer>();
        orb.sharedMaterial = orbNormal;
        orb.sortingLayerName = "Objects";
        orb.enabled = false;

        return new Slot { renderer = renderer, orb = orb, seed = slots.Count + free.Count };
    }

    private void Release(int _index)
    {
        Slot slot = slots[_index];
        int last = slots.Count - 1;
        slots[_index] = slots[last];
        slots.RemoveAt(last);
        slot.drone = null;
        if (null == slot.renderer) return;
        slot.renderer.enabled = false;
        slot.orb.enabled = false;
        free.Push(slot);
    }

    // 사각형 번호만 담은 고정 메쉬. 자리는 셰이더가 정한다.
    private static Mesh CreateMesh()
    {
        const int quads = MoteCount + 1;
        Vector3[] vertices = new Vector3[quads * 4];
        Vector2[] ids = new Vector2[quads * 4];
        int[] triangles = new int[quads * 6];
        for (int i = 0; i < quads; i++)
        {
            int v = i * 4, k = i * 6;
            for (int c = 0; c < 4; c++) ids[v + c] = new Vector2(i, 0f);
            triangles[k] = v;
            triangles[k + 1] = v + 1;
            triangles[k + 2] = v + 2;
            triangles[k + 3] = v;
            triangles[k + 4] = v + 2;
            triangles[k + 5] = v + 3;
        }
        Mesh result = new Mesh { name = "RailCharge", vertices = vertices, uv = ids, triangles = triangles };
        result.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 4000f, 10f));
        return result;
    }
}
