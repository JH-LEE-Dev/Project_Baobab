using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 새 게임+ "충격파+ 소형 폭발". 충격파가 지나온 자리에 남긴 작은 폭발들을 예약해 두었다가 시간이 되면 터뜨린다.
///
/// [규칙] (기획 시트 ★ NewGame+)
/// - 폭발 하나는 등각 반지름 NGPlusTuning.ExplosionIsoRadius 안의 나무 중 가까운 순서로 최대 ExplosionMaxTrees그루를 친다.
/// - 피해는 그 충격파의 기본 피해(치명타는 충격파가 굴린 결과를 그대로 따름, 파동 강화 1.5배는 제외).
/// - 루미는 따라 치지 않는다. 타격음·진동 없이 피해만 주고(TreeObj.TakeNGPlusSplashDamage), 소리는 폭발마다 전용 소형 폭발음(ShockWaveSmallExplosion_00/01을 번갈아)을 조금 작게.
/// - 과열 충격파면 폭발도 화상을 건다(과열 피해 배율은 모든 공격 공통으로 나무가 받을 때 곱한다).
///
/// [성능] 앱 수명 동안 하나만 둔다(DontDestroyOnLoad). 예약 목록·연출 렌더러는 미리 잡아 둔 목록과 풀을 돌려 써서
/// 매 프레임 할당이 없다. 연출은 폭발마다 MonoBehaviour를 두지 않고 이 한 곳의 Update가 전부 돌린다.
/// 연출 재질은 렌더러 색으로 섬광·나이 값을 받아 SRP Batcher 묶음을 깨지 않는다.
/// 일반 모드에서는 이 오브젝트가 아예 만들어지지 않는다(AxeExtraAttackCreator가 새 게임+ + 특성일 때만 GetOrCreate).
/// </summary>
public class ShockWavePlusExplosionSystem : MonoBehaviour
{
    /// <summary>폭발 하나가 나무에 줄 타격 값. 충격파가 만들어질 때 한 번 정해져 그 충격파의 모든 폭발이 같이 쓴다.</summary>
    public struct HitParams
    {
        public float damage;
        public bool bCritical;
        public float finalAttackHealthRatio;
        public float finalAttackDamageMul;
        public bool bOverheat;
        public float burnRatio;
        public int burnTickCount;
        public float burnTickInterval;
        public int treeLayerMask;
    }

    private struct Pending
    {
        public Vector2 position;
        public float dueTime;
        public HitParams hit;
    }

    private struct ActiveFx
    {
        public SpriteRenderer renderer;
        public Transform transform;
        public SpriteRenderer debris; // 바닥 고리·흙덩이·불티 층(재질이 없으면 null)
        public float startTime;
        public float scale;
        public int shownFrame;
        public float seed;
    }

    private const float FrameRate = 24f;
    private const int SortingPrecision = 100;
    private const int SortingOffset = 100; // 포자 폭발과 같은 값 - 같은 줄의 나무보다 앞에 그린다
    private const float FlashDuration = 0.05f; // 처음 이 시간 동안 흰 섬광에서 충격파 색으로 풀린다
    private const float PopDuration = 0.1f; // 처음에 크게 튀어나왔다가 제 크기로 돌아오는 시간
    private const float PopScale = 0.45f;
    // ShockWaveExplosion 시트는 16픽셀(PPU 32 = 0.5유닛)로 그려져 있다. 픽셀 격자가 다른 그림과 맞도록 원래 크기(1배)로 그린다.
    // (튀어나오는 처음 0.1초만 잠깐 커진다)
    private const float FxScale = 1f;
    private const int MaxPending = 256;
    private const int MaxActiveFx = 128; // 넘치면 연출만 건너뛴다(피해는 그대로)
    private const float MinSoundInterval = 0.03f; // 한꺼번에 터질 때 같은 소리가 한 프레임에 겹쳐 쌓이지 않게
    private const float MinPitch = 0.9f;
    private const float MaxPitch = 1.15f;
    private const string SortingLayerName = "Objects";
    private const float DebrisDuration = 0.46f; // 바닥 효과 층 길이(셰이더 _Duration과 같게, 폭발 시트 11프레임 / 24fps와 비슷하게)
    private const float DebrisSize = 1.5f;      // 바닥 효과 층 쿼드 한 변(48픽셀 - 가장 멀리 튀는 불티·흙덩이까지)
    private const float PixelsPerUnit = 32f;

    private static ShockWavePlusExplosionSystem instance;

    private NGPlusVfxSet vfx;
    private int sortingLayerId;
    private readonly List<Pending> pending = new List<Pending>(64);
    private readonly List<ActiveFx> activeFx = new List<ActiveFx>(64);
    private readonly Stack<SpriteRenderer> freeRenderers = new Stack<SpriteRenderer>(64);
    private readonly Stack<SpriteRenderer> freeDebris = new Stack<SpriteRenderer>(64);
    private readonly List<IStaticCollidable> query = new List<IStaticCollidable>(32);
    private readonly TreeObj[] nearest = new TreeObj[NGPlusTuning.ExplosionMaxTrees];
    private readonly float[] nearestDistSq = new float[NGPlusTuning.ExplosionMaxTrees];
    private uint rng = 0x9E3779B9u;
    private float lastSoundTime = float.NegativeInfinity;
    private int soundVariant; // 소형 폭발음 두 개를 번갈아 낸다(전역 Random을 건드리지 않게 난수 없이)

    /// <summary>새 게임+에서 충격파+ 소형 폭발이 켜진 충격파가 처음 나갈 때 만든다. 그림이 없으면(체험판 등) null.</summary>
    public static ShockWavePlusExplosionSystem GetOrCreate(NGPlusVfxSet _vfx)
    {
        if (null != instance) return instance;
        if (null == _vfx || null == _vfx.explosionFrames || 0 == _vfx.explosionFrames.Length) return null;

        GameObject go = new GameObject("[NGPlus] ShockWavePlusExplosions");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<ShockWavePlusExplosionSystem>();
        instance.vfx = _vfx;
        instance.sortingLayerId = SortingLayer.NameToID(SortingLayerName);
        return instance;
    }

    /// <summary>0 이상 1 미만 난수. 전역 Random을 건드리지 않으려고 자체 xorshift를 쓴다.</summary>
    public float NextRandom01()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 16777216f;
    }

    public void Enqueue(Vector2 _position, float _delay, in HitParams _hit)
    {
        Pending p = new Pending { position = _position, dueTime = Time.time + _delay, hit = _hit };
        if (pending.Count >= MaxPending)
        {
            // 넘치면 기다리지 않고 바로 터뜨린다(피해가 사라지지 않게).
            DetonateBatch(p);
            return;
        }
        pending.Add(p);
    }

    private void OnEnable()
    {
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnActiveSceneChanged;
    }

    private void OnDisable()
    {
        UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnActiveSceneChanged;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // 던전을 떠나면 예약된 폭발과 재생 중인 연출을 버린다(다른 씬의 같은 자리에서 터지지 않게).
    private void OnActiveSceneChanged(Scene _from, Scene _to)
    {
        pending.Clear();
        for (int i = activeFx.Count - 1; i >= 0; i--) ReleaseFx(i);
    }

    private void Update()
    {
        float now = Time.time;

        if (pending.Count > 0)
        {
            bool bAnyDue = false;
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].dueTime <= now) { bAnyDue = true; break; }
            }

            if (bAnyDue)
            {
                // 이번 프레임에 터지는 폭발로 쓰러지는 나무의 타일맵 쓰기를 한 번에 반영하고(TreeTileWriteBatch),
                // 플레이어 공격으로 벌목된 것으로 센다(PlayerAttackDamageScope) - 충격파와 같다.
                TreeTileWriteBatch.Begin();
                try
                {
                    using var _playerAttackScope = PlayerAttackDamageScope.Enter();
                    for (int i = pending.Count - 1; i >= 0; i--)
                    {
                        Pending p = pending[i];
                        if (p.dueTime > now) continue;
                        int last = pending.Count - 1;
                        pending[i] = pending[last];
                        pending.RemoveAt(last);
                        Detonate(p);
                    }
                }
                finally
                {
                    TreeTileWriteBatch.End();
                }
            }
        }

        UpdateFx(now);
    }

    private void DetonateBatch(Pending _p)
    {
        TreeTileWriteBatch.Begin();
        try
        {
            using var _playerAttackScope = PlayerAttackDamageScope.Enter();
            Detonate(_p);
        }
        finally
        {
            TreeTileWriteBatch.End();
        }
    }

    private void Detonate(Pending _p)
    {
        SpawnFx(_p.position, _p.hit.bOverheat);

        float now = Time.time;
        if (now - lastSoundTime >= MinSoundInterval)
        {
            lastSoundTime = now;
            Sound.Play(0 == soundVariant ? SoundID.ShockWaveSmallExplosion00 : SoundID.ShockWaveSmallExplosion01, _p.position, NGPlusTuning.ExplosionSoundVolume, true,
                Mathf.Lerp(MinPitch, MaxPitch, NextRandom01()));
            soundVariant ^= 1;
        }

        DamageTrees(_p);
    }

    private void DamageTrees(Pending _p)
    {
        CollisionSystem collision = CollisionSystem.Instance;
        if (null == collision) return;

        float radius = NGPlusTuning.ExplosionIsoRadius;
        float radiusSq = radius * radius;
        collision.GetCollidablesInRadius(_p.position, radius, _p.hit.treeLayerMask, query);

        // 등각 거리로 가까운 나무 최대 N그루(삽입 정렬, N이 작아 이게 가장 싸다).
        int count = 0;
        int maxTrees = nearest.Length;
        for (int i = 0; i < query.Count; i++)
        {
            if (!(query[i] is TreeObj tree)) continue;
            if (!tree.bCanApplyDamage || tree.IsPooled) continue;

            Vector2 tp = tree.Position + tree.Offset;
            float dx = tp.x - _p.position.x;
            float dy = (tp.y - _p.position.y) * 2f;
            float dSq = dx * dx + dy * dy;
            if (dSq > radiusSq) continue;
            if (count == maxTrees && dSq >= nearestDistSq[count - 1]) continue;
            if (!tree.gameObject.activeInHierarchy) continue;

            int slot = count < maxTrees ? count++ : count - 1;
            while (slot > 0 && nearestDistSq[slot - 1] > dSq)
            {
                nearest[slot] = nearest[slot - 1];
                nearestDistSq[slot] = nearestDistSq[slot - 1];
                slot--;
            }
            nearest[slot] = tree;
            nearestDistSq[slot] = dSq;
        }
        query.Clear();

        for (int k = 0; k < count; k++)
        {
            TreeObj tree = nearest[k];
            nearest[k] = null;

            float damage = FinalAttackRule.ApplyToSkillDamage(tree, _p.hit.damage, _p.hit.finalAttackHealthRatio, _p.hit.finalAttackDamageMul);
            tree.TakeNGPlusSplashDamage(damage, _p.hit.bCritical);

            if (_p.hit.bOverheat)
            {
                tree.ApplyOverheatBurn(_p.hit.burnRatio, _p.hit.burnTickCount, _p.hit.burnTickInterval, false);
            }
        }
    }

    // ── 연출 ──

    private void SpawnFx(Vector2 _position, bool _bOverheat)
    {
        if (activeFx.Count >= MaxActiveFx || null == vfx) return;
        Sprite[] frames = vfx.explosionFrames;
        if (null == frames || 0 == frames.Length) return;

        SpriteRenderer sr = freeRenderers.Count > 0 ? freeRenderers.Pop() : CreateRenderer();
        Material mat = _bOverheat && null != vfx.explosionOverheatMaterial ? vfx.explosionOverheatMaterial : vfx.explosionMaterial;
        if (sr.sharedMaterial != mat) sr.sharedMaterial = mat;

        Transform tr = sr.transform;
        tr.position = new Vector3(_position.x, _position.y, 0f);
        // 픽셀이 깨지지 않게 90도 단위 회전 + 뒤집기로만 모양을 섞는다.
        uint r = (uint)(NextRandom01() * 8f);
        tr.localRotation = Quaternion.Euler(0f, 0f, 90f * (r & 3));
        sr.flipX = (r & 4) != 0;
        float scale = FxScale;
        tr.localScale = new Vector3(scale * (1f + PopScale), scale * (1f + PopScale), 1f);

        sr.sprite = frames[0];
        sr.color = new Color(0f, 0f, 1f, 1f); // r = 0 → 흰 섬광으로 시작, g = 나이 0
        sr.sortingOrder = -Mathf.RoundToInt(_position.y * SortingPrecision) + SortingOffset;
        sr.enabled = true;

        float seed = NextRandom01();
        SpriteRenderer debris = SpawnDebris(_position, _bOverheat, sr.sortingOrder + 1, seed);

        activeFx.Add(new ActiveFx { renderer = sr, transform = tr, debris = debris, startTime = Time.time, scale = scale, shownFrame = 0, seed = seed });
    }

    // 폭발 그림 위에 겹치는 바닥 고리·흙덩이·불티 층. 셰이더가 월드 픽셀 격자에 찍도록 중심을 1/32 격자에 둔다.
    private SpriteRenderer SpawnDebris(Vector2 _position, bool _bOverheat, int _sortingOrder, float _seed)
    {
        Material mat = _bOverheat && null != vfx.debrisOverheatMaterial ? vfx.debrisOverheatMaterial : vfx.debrisMaterial;
        if (null == mat || null == vfx.quadSprite) return null;

        SpriteRenderer sr = freeDebris.Count > 0 ? freeDebris.Pop() : CreateRenderer();
        if (sr.sharedMaterial != mat) sr.sharedMaterial = mat;
        sr.sprite = vfx.quadSprite;
        Vector2 size = vfx.quadSprite.bounds.size;
        Transform tr = sr.transform;
        tr.position = new Vector3(Mathf.Round(_position.x * PixelsPerUnit) / PixelsPerUnit, Mathf.Round(_position.y * PixelsPerUnit) / PixelsPerUnit, 0f);
        tr.localRotation = Quaternion.identity;
        tr.localScale = new Vector3(DebrisSize / Mathf.Max(size.x, 0.0001f), DebrisSize / Mathf.Max(size.y, 0.0001f), 1f);
        sr.flipX = false;
        sr.color = new Color(0f, _seed, 0f, 1f);
        sr.sortingOrder = _sortingOrder;
        sr.enabled = true;
        return sr;
    }

    private SpriteRenderer CreateRenderer()
    {
        GameObject go = new GameObject("Explosion");
        go.transform.SetParent(transform, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sortingLayerID = sortingLayerId;
        sr.enabled = false;
        return sr;
    }

    private void UpdateFx(float _now)
    {
        if (0 == activeFx.Count) return;
        Sprite[] frames = null != vfx ? vfx.explosionFrames : null;
        int frameCount = null != frames ? frames.Length : 0;
        float ageStep = frameCount > 1 ? 1f / (frameCount - 1) : 0f;

        for (int i = activeFx.Count - 1; i >= 0; i--)
        {
            ActiveFx fx = activeFx[i];
            float t = _now - fx.startTime;
            int frame = (int)(t * FrameRate);
            if (null != fx.debris)
            {
                if (t >= DebrisDuration)
                {
                    ReleaseDebris(fx.debris);
                    fx.debris = null;
                }
                else
                {
                    fx.debris.color = new Color(t / DebrisDuration, fx.seed, 0f, 1f);
                }
            }
            if (frame >= frameCount)
            {
                // 그림이 끝나도 바닥 효과 층이 남아 있으면 그림만 끄고 기다린다.
                if (null != fx.debris)
                {
                    if (fx.renderer.enabled) fx.renderer.enabled = false;
                    activeFx[i] = fx;
                    continue;
                }
                ReleaseFx(i);
                continue;
            }

            bool bFrameChanged = frame != fx.shownFrame;
            if (bFrameChanged)
            {
                fx.renderer.sprite = frames[frame];
                fx.shownFrame = frame;
            }

            if (t < PopDuration)
            {
                float k = 1f - t / PopDuration;
                float s = fx.scale * (1f + PopScale * k * k);
                fx.transform.localScale = new Vector3(s, s, 1f);
            }
            else if (fx.transform.localScale.x != fx.scale)
            {
                fx.transform.localScale = new Vector3(fx.scale, fx.scale, 1f);
            }

            // 렌더러 색: r = 섬광이 풀리는 정도, g = 나이(프레임 단위로 식어 간다). 바뀔 때만 넣는다.
            bool bFlashing = t < FlashDuration * 2f;
            if (bFlashing || bFrameChanged)
            {
                fx.renderer.color = new Color(bFlashing ? Mathf.Clamp01(t / FlashDuration) : 1f, frame * ageStep, 1f, 1f);
            }

            activeFx[i] = fx;
        }
    }

    private void ReleaseFx(int _index)
    {
        ActiveFx fx = activeFx[_index];
        int last = activeFx.Count - 1;
        activeFx[_index] = activeFx[last];
        activeFx.RemoveAt(last);
        if (null != fx.debris) ReleaseDebris(fx.debris);
        if (null == fx.renderer) return;
        fx.renderer.enabled = false;
        freeRenderers.Push(fx.renderer);
    }

    private void ReleaseDebris(SpriteRenderer _debris)
    {
        if (null == _debris) return;
        _debris.enabled = false;
        freeDebris.Push(_debris);
    }
}
