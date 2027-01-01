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
        public SpriteRenderer debris; // 바닥 고리·흙덩이·불티 층(재질이 없으면 null)
        public float startTime;
        public int shownFrame;
        public float seed;
    }

    private const float FrameRate = 24f;
    private const float PlaybackSpeed = 1.5f;
    private const int SortingPrecision = 100;
    private const int SortingOffset = 100; // 포자 폭발과 같은 값 - 같은 줄의 나무보다 앞에 그린다
    private const float FlashDuration = 0.05f; // 처음 이 시간 동안 흰 섬광에서 충격파 색으로 풀린다
    private const int MaxActiveFx = 128; // 넘치면 연출만 건너뛴다(피해는 그대로)
    private const float MinSoundInterval = 0.02f;
    private const float MaxSoundInterval = 0.04f;
    private const float MinPitch = 0.9f;
    private const float MaxPitch = 1.15f;
    private const string SortingLayerName = "Objects";
    private const float DebrisDuration = 0.46f; // 바닥 효과 층 길이(셰이더 _Duration과 같게, 폭발 시트 11프레임 / 24fps와 비슷하게)
    private const float DebrisSize = 56f / 32f; // 흙덩이 가장자리까지 포함. NGPlusBlastDebris의 기준 폭과 동일
    private const float PixelsPerUnit = 32f;

    private const string MainMenuSceneName = "MainMenuScene";

    private static ShockWavePlusExplosionSystem instance;

    private NGPlusVfxSet vfx;
    private int sortingLayerId;
    private readonly List<Pending> pending = new List<Pending>(256);
    private readonly List<ActiveFx> activeFx = new List<ActiveFx>(64);
    private readonly Stack<SpriteRenderer> freeRenderers = new Stack<SpriteRenderer>(64);
    private readonly Stack<SpriteRenderer> freeDebris = new Stack<SpriteRenderer>(64);
    private readonly List<IStaticCollidable> query = new List<IStaticCollidable>(32);
    private readonly TreeObj[] nearest = new TreeObj[NGPlusTuning.ExplosionMaxTrees];
    private readonly float[] nearestDistSq = new float[NGPlusTuning.ExplosionMaxTrees];
    private uint rng = 0x9E3779B9u;
    private float nextSoundTime = float.NegativeInfinity;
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
        pending.Add(new Pending { position = _position, dueTime = Time.time + _delay, hit = _hit });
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
        nextSoundTime = float.NegativeInfinity;
        for (int i = activeFx.Count - 1; i >= 0; i--) ReleaseFx(i);

        // 메인 메뉴로 나가면 지운다. 남겨 두면 이어서 시작한 본편에서도 앱을 끌 때까지 매 프레임 돈다. 다시 필요하면 GetOrCreate가 만든다.
        if (MainMenuSceneName == _to.name) Destroy(gameObject);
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

    private void Detonate(Pending _p)
    {
        SpawnFx(_p.position, _p.hit.bOverheat);

        float now = Time.time;
        if (now >= nextSoundTime)
        {
            nextSoundTime = now + Mathf.Lerp(MinSoundInterval, MaxSoundInterval, NextRandom01());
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
        Vector2 pixelPosition = new Vector2(Mathf.Round(_position.x * PixelsPerUnit), Mathf.Round(_position.y * PixelsPerUnit)) / PixelsPerUnit;
        tr.position = pixelPosition;
        // 기존 난수 한 번을 각도·반전·크기로 나눠 다음 폭발 위치와 지연 난수 순서를 유지한다.
        uint r = (uint)(NextRandom01() * 16777216f);
        float angle = (r & 0x7fff) * (360f / 32768f);
        float scale = Mathf.Lerp(NGPlusTuning.ExplosionScaleMin, NGPlusTuning.ExplosionScaleMax, (r >> 16) / 255f);
        tr.localRotation = Quaternion.Euler(0f, 0f, angle);
        sr.flipX = (r & 0x8000) != 0;
        // 회전한 메시 경계에서 월드 픽셀 일부가 잘리지 않도록 사방 1칸 여백. 셰이더에서 여백을 제외한다.
        float paddedScale = scale * (18f / 16f);
        tr.localScale = new Vector3(paddedScale, paddedScale, 1f);

        sr.sprite = frames[0];
        sr.color = new Color(0f, 0f, 1f, 1f); // r = 0 → 흰 섬광으로 시작, g = 나이 0
        sr.sortingOrder = -Mathf.RoundToInt(_position.y * SortingPrecision) + SortingOffset;
        sr.enabled = true;

        float seed = NextRandom01();
        SpriteRenderer debris = SpawnDebris(pixelPosition, _bOverheat, sr.sortingOrder + 1, seed, scale);

        activeFx.Add(new ActiveFx { renderer = sr, debris = debris, startTime = Time.time, shownFrame = 0, seed = seed });
    }

    // 폭발 그림 위에 겹치는 바닥 고리·흙덩이·불티 층. 셰이더가 월드 픽셀 격자에 찍도록 중심을 1/32 격자에 둔다.
    private SpriteRenderer SpawnDebris(Vector2 _pixelPosition, bool _bOverheat, int _sortingOrder, float _seed, float _scale)
    {
        Material mat = _bOverheat && null != vfx.debrisOverheatMaterial ? vfx.debrisOverheatMaterial : vfx.debrisMaterial;
        if (null == mat || null == vfx.quadSprite) return null;

        SpriteRenderer sr = freeDebris.Count > 0 ? freeDebris.Pop() : CreateRenderer();
        if (sr.sharedMaterial != mat) sr.sharedMaterial = mat;
        sr.sprite = vfx.quadSprite;
        Vector2 size = vfx.quadSprite.bounds.size;
        Transform tr = sr.transform;
        tr.position = _pixelPosition;
        tr.localRotation = Quaternion.identity;
        float extent = DebrisSize * _scale;
        tr.localScale = new Vector3(extent / Mathf.Max(size.x, 0.0001f), extent / Mathf.Max(size.y, 0.0001f), 1f);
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
            float t = (_now - fx.startTime) * PlaybackSpeed;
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
