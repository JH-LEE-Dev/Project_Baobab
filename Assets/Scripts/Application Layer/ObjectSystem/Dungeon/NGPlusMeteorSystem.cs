using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 4스테이지 전리품(용암 씨앗+/나무+) 효과인 "운석". 불씨로 게이지가 차면 커다란 운석이 불타며 떨어져 크게 폭발하고, 그 자리를 진원으로 지진이 퍼진다.
/// 게이지·쿨타임·발동 조건은 본편 지진 자리(InDungeonObjectManager.ChargeQuake)를 그대로 쓰고, 지진 대신 Begin이 불린다.
/// 앞서 이 자리에 있던 도끼군무(NGPlusAxeDanceSystem)는 코드와 리소스를 그대로 두고 부르지만 않는다.
///
///  - 자리: 블랙홀과 같은 방법(NGPlusDenseSpot)으로 캐릭터에게 가장 가까운 밀집한 나무들을 찾고, 그 가운데 피해 범위에 나무가 가장 많이 들어오는 나무 위.
///  - 폭발: 부딪치는 순간 떨어진 칸 둘레(씨앗+ 3x3칸, 나무+ 5x5칸)의 나무가 포자막·별 장막이 깨지고 최대 체력 비율 피해를 받는다. 보이는 폭발은 그보다 크다.
///  - 지진: 본편 바닥 물결을 부딪치기 조금 전에 시작해, 물결의 전조(땅 떨림·어두워짐)가 낙하와 겹치고 퍼지기 시작하는 때가 충돌과 맞는다.
///    연출뿐이고 피해는 없다. 앞머리가 닿는 나무가 차례로 튀어 보인다. 씨앗+는 둘레만, 나무+는 기준 화면 전체(본편 지진과 같은 범위 규칙).
///
/// 숲에 들어올 때 새 게임+이고 전리품이 있을 때만 만들어지고(Prepare), 씬이 내려가면 함께 사라진다. 할 일이 없으면 Update가 바로 끝난다. 그림이 없어도 판정은 그대로 돈다.
/// </summary>
public sealed class NGPlusMeteorSystem : MonoBehaviour
{
    // 지진 전조(QuakeTileRippleSettings.buildUpSeconds)와, 그 앞에 바닥을 옮겨 쓰는 데 드는 프레임 수. 충돌보다 이만큼 먼저 지진을 시작한다.
    private const float QuakeBuildUp = 0.35f;
    private const int QuakeCopyFrames = 5;
    // 지진이 이보다 늦으면 기다리지 않고 부딪친다(초)
    private const float QuakeWaitMax = 0.25f;

    // 지진의 카메라 흔들림(부딪친 다음 프레임에 걸린다)을 이어받아 더 세게 찍는 때(부딪친 뒤 초)
    private const float CameraKickDelay = 0.03f;

    private enum Phase
    {
        Idle,
        Falling,
        Quake, // 부딪친 뒤 지진이 퍼지는 중
        Fading,
    }

    private static NGPlusMeteorSystem instance;

    private InDungeonObjectManager manager;
    private Character character;
    private VFX_NGPlusMeteor vfx;
    private System.Random random;

    private Phase phase;
    private int tier;
    private float clock;      // 떨어지기 시작한 뒤(게임 시간)
    private float blastClock; // 부딪친 뒤
    private float quakeClock; // 지진 앞머리가 퍼지기 시작한 뒤
    private Vector3 center;
    private bool bQuakeStarted;
    private bool bCameraKicked;
    private bool bQuakeShown; // 바닥 물결이 실제로 시작됐는지
    private float fallSide;   // 떨어지던 가로 방향(-1 왼쪽, 1 오른쪽)
    private float lightScale = 1f; // 이번 숲에서 둘레를 비추는 불빛의 배율
    private Rect strikeRect;
    private float range;
    private float reached;    // 앞머리가 이미 지나간 거리
    private readonly List<TreeObj> targets = new List<TreeObj>(25);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    /// <summary>숲에 들어올 때 메쉬와 재질 사본을 미리 만들어 둔다.</summary>
    public static void Prepare(InDungeonObjectManager _manager, NGPlusVfxSet _vfx, MapType _mapType)
    {
        if (null == instance)
        {
            instance = new GameObject("[NGPlus] MeteorSystem").AddComponent<NGPlusMeteorSystem>();
            instance.random = new System.Random();
            instance.vfx = new VFX_NGPlusMeteor(_vfx, instance.transform);
        }
        instance.Clear();
        instance.manager = _manager;
        instance.lightScale = NGPlusTuning.MeteorLightScale(_mapType);
    }

    /// <summary>게이지가 가득 찼을 때 운석을 떨어뜨린다. 피해는 벌목·줍기 처리 밖(다음 Update부터)에서 들어간다.</summary>
    public static void Begin(int _tier, Character _character)
    {
        if (null != instance && null != _character) instance.Drop(_tier, _character);
    }

    /// <summary>떨어지던 운석과 남은 지진을 모두 거둔다(던전 정리).</summary>
    public static void StopAll()
    {
        if (null != instance) instance.Clear();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (null != vfx) vfx.Dispose();
    }

    private void Clear()
    {
        phase = Phase.Idle;
        character = null;
        vfx.Hide();
    }

    private void Drop(int _tier, Character _character)
    {
        Clear();
        tier = _tier;
        character = _character;
        center = NGPlusDenseSpot.FindTree(manager, _character.transform.position, manager.EnvironmentProvider.tilemapDataProvider, NGPlusTuning.MeteorTileReach(tier));
        center.z = 0f;
        clock = 0f;
        blastClock = -1f;
        quakeClock = 0f;
        bQuakeStarted = false;
        bQuakeShown = false;
        bCameraKicked = false;
        phase = Phase.Falling;

        // 떨어지는 길이 화면에 길게 보이도록 화면 가운데 쪽에서 온다. 거의 가운데면 아무 쪽이나 고른다.
        float side = center.x - ViewCenter().x;
        bool bFromRight = Mathf.Abs(side) < 1.5f ? 0 == random.Next(2) : side < 0f;
        fallSide = true == bFromRight ? -1f : 1f;
        vfx.Begin(center, bFromRight, NGPlusTuning.MeteorBlastRadius(tier), NGPlusTuning.MeteorRockRadius(tier), random.Next(), lightScale);
        Sound.Play(SoundID.FireWoosh2, center);
    }

    private void Update()
    {
        if (Phase.Idle == phase) return;

        float dt = Time.deltaTime;
        clock += dt;

        if (Phase.Falling == phase)
        {
            if (false == bQuakeStarted && VFX_NGPlusMeteor.FallTime - QuakeBuildUp - QuakeCopyFrames * dt <= clock) StartQuake();
            if (true == HasLanded()) Land();
        }
        else
        {
            blastClock += dt;
            if (false == bCameraKicked && CameraKickDelay <= blastClock) KickCamera();
        }

        if (Phase.Quake == phase) TickQuake(dt);
        if (Phase.Idle == phase) return; // 피해를 주는 도중 던전이 정리되면 멈춘다

        vfx.Draw(clock, blastClock);
        if (Phase.Fading == phase && false == vfx.IsPlaying) phase = Phase.Idle;
    }

    // 지진이 퍼지기 시작하는 프레임에 맞춰 부딪친다. 몇 프레임 이르거나 늦는 것은 운석이 워낙 빨라 보이지 않는다.
    private bool HasLanded()
    {
        if (false == bQuakeStarted) return false;
        if (true == bQuakeShown && true == manager.EnvironmentProvider.IsQuakeRipplePreparing) return VFX_NGPlusMeteor.FallTime + QuakeWaitMax <= clock;
        return true == bQuakeShown || VFX_NGPlusMeteor.FallTime <= clock;
    }

    private void StartQuake()
    {
        bQuakeStarted = true;
        bool bScreenWide = 3 == tier;
        if (true == bScreenWide)
        {
            // 앞머리가 기준 화면 전체를 쓸고 지나가는 거리 = 진원에서 가장 먼 모서리까지의 바닥 평면 거리(본편 지진과 같다)
            Vector2 viewHalf = CameraBoundsUtil.GetReferenceViewHalfExtents();
            strikeRect = new Rect(ViewCenter() - viewHalf, viewHalf * 2f);
            float farX = Mathf.Max(Mathf.Abs(strikeRect.xMin - center.x), Mathf.Abs(strikeRect.xMax - center.x));
            float farY = Mathf.Max(Mathf.Abs(strikeRect.yMin - center.y), Mathf.Abs(strikeRect.yMax - center.y)) * 2f;
            range = Mathf.Sqrt(farX * farX + farY * farY);
        }
        else
        {
            range = NGPlusTuning.MeteorQuakeRadius;
            strikeRect = EllipseRect(range);
        }

        // 틈에서 솟는 불길은 나무+만 낸다. 씨앗+는 틈 빛만 있다(미리 준비하는 쪽 HasQuakeCrackFlame과 같은 기준).
        bQuakeShown = manager.EnvironmentProvider.PlayQuakeRipple(center, range, false == bScreenWide, bScreenWide, NGPlusTuning.MeteorQuakeFlash(tier), bScreenWide);
    }

    private void Land()
    {
        phase = Phase.Quake;
        blastClock = 0f;
        quakeClock = 0f;
        float blastRadius = NGPlusTuning.MeteorBlastRadius(tier);
        reached = blastRadius;
        Sound.Play(SoundID.FireImpact, center);
        Sound.Play(SoundID.FireImpact2, center);
        Sound.Play(SoundID.TreeFireExplosion, center);

        PopTrees(-1f, blastRadius);
        StrikeTiles(blastRadius);
    }

    // 떨어진 칸 둘레 정사각형 안의 나무를 때린다. 나무마다 그 자리만 감싸는 사각형으로 본편 지진 피해를 불러,
    // 쓰러지는 나무가 튀어 오르는 연출까지 같게 한다.
    private void StrikeTiles(float _blastRadius)
    {
        targets.Clear();
        ITilemapDataProvider map = manager.EnvironmentProvider.tilemapDataProvider;
        Vector3Int centerCell = map.WorldToCell(center);
        int reach = NGPlusTuning.MeteorTileReach(tier);
        IReadOnlyList<TreeObj> trees = manager.ActiveTrees;
        for (int i = 0; i < trees.Count; i++)
        {
            TreeObj tree = trees[i];
            if (null == tree || false == tree.bCanApplyDamage) continue;
            if (true == NGPlusDenseSpot.IsInTiles(map.WorldToCell(tree.transform.position), centerCell, reach)) targets.Add(tree);
        }

        const float Half = 0.05f;
        float ratio = NGPlusTuning.MeteorDamageRatio(tier);
        TreeTileWriteBatch.Begin();
        try
        {
            for (int i = 0; i < targets.Count; i++)
            {
                if (false == CanDamage()) break; // 피해를 주는 도중 던전이 정리될 수 있다
                if (true == targets[i].bDead || true == targets[i].IsPooled) continue; // 앞 나무의 연쇄 폭발에 이미 쓰러졌다

                // 막을 먼저 걷어, 이어지는 피해가 막에 막히지 않고 체력에 들어가게 한다(본편 유성우와 같은 순서). 막이 없으면 아무 일도 없다.
                targets[i].BreakSporeShield();
                targets[i].BreakBarrier(center);

                Vector2 at = targets[i].transform.position;
                manager.ApplyQuakeDamage(center, -1f, _blastRadius, ratio, _blastRadius, new Rect(at.x - Half, at.y - Half, Half * 2f, Half * 2f), false);
            }
        }
        finally
        {
            TreeTileWriteBatch.End();
            targets.Clear();
        }
    }

    // 지진 앞머리가 막 지나간 띠(_inner 초과 ~ _outer 이하, 바닥 평면 거리)의 나무를 한 번 튀어 보이게 한다. 피해는 없다.
    private void PopTrees(float _inner, float _outer)
    {
        if (false == CanDamage()) return;

        float innerSq = _inner < 0f ? -1f : _inner * _inner;
        IReadOnlyList<TreeObj> trees = manager.ActiveTrees;
        for (int i = 0; i < trees.Count; i++)
        {
            TreeObj tree = trees[i];
            if (null == tree || false == tree.bCanApplyDamage) continue;

            Vector2 at = tree.transform.position;
            float dx = at.x - center.x;
            float dy = (at.y - center.y) * 2f;
            float distanceSq = dx * dx + dy * dy;
            if (distanceSq <= innerSq || _outer * _outer < distanceSq || false == strikeRect.Contains(at)) continue;

            manager.EnvironmentProvider.NotifyQuakeStruck(tree.transform);
        }
    }

    // 떨어지던 방향으로 화면을 세게 찍는다. 흔들림은 지진 앞머리가 끝까지 퍼질 때까지 잦아든다(카메라 흔들림 옵션 비율은 컨트롤러가 곱한다).
    private void KickCamera()
    {
        bCameraKicked = true;
        CameraMoveController.Instance?.ShakeCameraKick(new Vector3(fallSide * 0.45f, -1f, 0f), NGPlusTuning.MeteorKickDistance(tier), 0.4f,
            NGPlusTuning.MeteorShake(tier), range / manager.EnvironmentProvider.QuakeRippleFrontSpeed);
    }

    // 앞머리가 지나가는 순서대로 나무가 튄다
    private void TickQuake(float _dt)
    {
        quakeClock += _dt;
        float front = Mathf.Min(range, quakeClock * manager.EnvironmentProvider.QuakeRippleFrontSpeed);
        if (reached < front)
        {
            PopTrees(reached, front);
            reached = front;
        }
        if (Phase.Quake == phase && range <= front) phase = Phase.Fading;
    }

    // 귀환 절차 중(경고창·탑승 연출)이나 쓰러진 뒤에는 피해를 주지 않는다. 그림은 그대로 이어진다(본편 지진과 같은 규칙).
    private bool CanDamage()
    {
        return Phase.Idle != phase && null != manager && false == manager.bStarGazeSuspendedByGameEnd && null != character && false == character.bDead;
    }

    // 등각 타원(가로 반지름 _radius)을 넉넉히 덮는 사각형. 실제 판정은 바닥 평면 거리로만 갈린다.
    private Rect EllipseRect(float _radius)
    {
        const float Margin = 1f;
        return new Rect(center.x - _radius - Margin, center.y - _radius * 0.5f - Margin, (_radius + Margin) * 2f, (_radius * 0.5f + Margin) * 2f);
    }

    private Vector2 ViewCenter()
    {
        Camera camera = Camera.main;
        return null != camera ? (Vector2)camera.transform.position : (Vector2)center;
    }
}
