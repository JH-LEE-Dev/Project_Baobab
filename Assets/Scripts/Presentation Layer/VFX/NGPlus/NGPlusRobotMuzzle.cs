using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 새 게임+ 벌목 로봇+ 드론의 포구 연출(본편 레이저용 충전 소용돌이 대신 나온다). RobotPierceSystem이 하나를 들고 모든 드론이 같이 쓴다.
/// - 장전: 타격까지 남은 시간에 맞춰 포구가 달아오른다. 헛스윙이면 그 자리에서 식는다.
/// - 발사 뒤: 포구가 식고 가는 연기가 풀린다. 다음 장전이 바로 시작돼도 끝까지 나온다.
/// 귀환 경고창으로 드론이 멈춘 동안에는 장전 빛을 그대로 두었다가 이어서 채운다. 그 밖에 드론이 Drive를 부르지 않게 되면
/// (모드 해제) 저절로 식어 사라지고, 드론이 꺼지면 바로 치운다. 시각 전용이다.
/// </summary>
public sealed class NGPlusRobotMuzzle
{
    private sealed class Slot
    {
        public Drone drone;
        public SpriteRenderer renderer;
        public float charge;
        public float after;     // 발사 뒤 진행(0 = 없음)
        public float seed;
        public int drivenFrame;
        public bool bCharging;
        public Vector3 dronePosition; // 마지막으로 불렸을 때의 드론 자리
    }

    private const float QuadSize = 2.5f;        // 월드 - 빨려 드는 불씨(21픽셀)와 연기 줄기를 덮는다
    private const float CoolDuration = 0.55f;   // 셰이더 _CoolTime과 같게
    private const float CancelDuration = 0.12f; // 장전을 멈췄을 때 식는 시간
    private const float PixelsPerUnit = 32f;

    private readonly NGPlusVfxSet vfx;
    private readonly Transform root;
    private readonly List<Slot> slots = new List<Slot>(4);
    private readonly Stack<Slot> free = new Stack<Slot>(4);

    public NGPlusRobotMuzzle(NGPlusVfxSet _vfx, Transform _root)
    {
        vfx = _vfx;
        root = _root;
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
        Cool(slot, dt);

        Material mat = _bBlue && null != vfx.muzzleOverheatMaterial ? vfx.muzzleOverheatMaterial : vfx.muzzleMaterial;
        if (slot.renderer.sharedMaterial != mat) slot.renderer.sharedMaterial = mat;

        // 보는 방향이 화면 안쪽(우상·상·좌상)이면 본체 뒤, 아니면 앞에 그린다(본편 충전 이펙트와 같은 규칙).
        bool bFacingUp = _dirIndex >= 1 && _dirIndex <= 3;
        if (null != _sortable) slot.renderer.sortingOrder = _sortable.ComputeSortingOrder(_drone.transform.position.y) + (bFacingUp ? -1 : 1);

        Transform tr = slot.renderer.transform;
        tr.position = new Vector3(Mathf.Round(_muzzle.x * PixelsPerUnit) / PixelsPerUnit, Mathf.Round(_muzzle.y * PixelsPerUnit) / PixelsPerUnit, 0f);
        tr.rotation = Quaternion.Euler(0f, 0f, _dirIndex * 45f);
        Apply(slot);
    }

    /// <summary>쏘는 순간 부른다.</summary>
    public void Fired(Drone _drone)
    {
        Slot slot = Find(_drone);
        if (null == slot) return;
        slot.charge = 0f;
        slot.bCharging = false;
        slot.after = 0.0001f;
        Apply(slot);
    }

    /// <summary>드론이 부르지 않은 포구를 식히고, 꺼진 드론의 것은 치운다. RobotPierceSystem이 매 프레임 부른다.</summary>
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

            // 멈춘 드론은 제자리에 그대로 있다. 장전 중이었으면 빛을 유지한다(다시 소환된 드론은 자리가 바뀌므로 식는다).
            if (!slot.bCharging || !slot.drone.transform.position.Equals(slot.dronePosition))
            {
                slot.bCharging = false;
                slot.charge = Mathf.Max(slot.charge - Time.deltaTime / CancelDuration, 0f);
            }
            Cool(slot, Time.deltaTime);
            Apply(slot);
        }
    }

    public void Clear()
    {
        for (int i = slots.Count - 1; i >= 0; i--) Release(i);
    }

    private static void Cool(Slot _slot, float _dt)
    {
        if (_slot.after <= 0f) return;
        _slot.after += _dt / CoolDuration;
        if (_slot.after >= 1f) _slot.after = 0f;
    }

    private static void Apply(Slot _slot)
    {
        bool bShown = _slot.charge > 0f || _slot.after > 0f;
        if (_slot.renderer.enabled != bShown) _slot.renderer.enabled = bShown;
        if (bShown) _slot.renderer.color = new Color(_slot.charge, _slot.after, _slot.seed, 1f);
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
        if (null == vfx || null == vfx.quadSprite || null == vfx.muzzleMaterial) return null;

        Slot slot = free.Count > 0 ? free.Pop() : Create();
        slot.drone = _drone;
        slot.charge = 0f;
        slot.after = 0f;
        slot.bCharging = false;
        slots.Add(slot);
        return slot;
    }

    private Slot Create()
    {
        GameObject go = new GameObject("Muzzle");
        go.transform.SetParent(root, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = vfx.quadSprite;
        sr.sortingLayerName = "Objects"; // 드론 본체와 같은 층
        sr.enabled = false;
        Vector2 size = vfx.quadSprite.bounds.size;
        go.transform.localScale = new Vector3(QuadSize / Mathf.Max(size.x, 0.0001f), QuadSize / Mathf.Max(size.y, 0.0001f), 1f);
        return new Slot { renderer = sr, seed = ((slots.Count + free.Count) * 0.381966f + 0.13f) % 1f };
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
        free.Push(slot);
    }
}
