using System;
using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

public class LogInBelt : MonoBehaviour
{
    public event Action BeltStopEvent;
    public event Action<LogItem, ILogItemData> LogOutEvent;

    /// <summary>
    /// 원목이 벨트 끝에 닿아 커터/평가기로 미끄러져 들어가기 시작할 때(퇴출 연출 시작). 인자는 (원목, 미끄러져 갈 지점, 연출 시간).
    /// LogOutEvent는 이 연출이 끝난 뒤에 온다. 연출 전용 통로라 벨트 동작에는 아무 영향이 없다.
    /// </summary>
    public event Action<LogItem, Vector3, float> LogExitStartedEvent;
    private LogItemData logItemData = new LogItemData();
    [SerializeField] List<BeltObj> belts;


    private struct BeltItem
    {
        public LogItem item;
        public int targetIndex;

        public BeltItem(LogItem _item, int _targetIndex)
        {
            item = _item;
            targetIndex = _targetIndex;
        }
    }

    private struct DeactivatingItem
    {
        public LogItem item;
        public float remainingTime;

        public DeactivatingItem(LogItem _item, float _time)
        {
            item = _item;
            remainingTime = _time;
        }
    }

    // 벨트 위 원목의 정렬 높이. 원목은 벨트 타일 원점보다 위(벨트 상판)에 얹혀 보이므로, 정렬 기준이 되는
    // 지면 Y를 이 값만큼 내려줘야 자기가 올라탄 벨트 타일보다 앞에 그려진다. 이 보정이 빠지면 원목이
    // 레일에 가려진다. LogIn(신규 투입)과 LoadSaveData(세이브 복원) 두 경로가 반드시 같은 값을 써야 한다.
    private const float LogOnBeltSortHeight = 0.425f;

    // 구간 안에서 원목 정렬 기준이 따라 움직이는 비율. 원목 위치를 그대로 정렬 기준으로 쓰면, 타일과 타일
    // 사이를 지나는 동안(구간의 약 22% 지점부터) 방금 지나온 타일과 옆 라인(앞줄) 타일보다 뒤로 넘어가
    // 원목 끝 단면과 아랫부분이 벨트에 잘려 보였다(라인을 증설해 벨트가 나란히 붙으면 특히 잘 보인다).
    // 그래서 정렬 기준은 구간의 앞쪽(Y가 낮은) 끝점에 고정하고, 같은 줄/옆 줄 원목끼리 앞뒤가 맞도록
    // 진행분의 일부만 더한다. 구간 Y차 0.25 x 0.15 = 0.0375라 옆 타일과의 여유(0.055) 안에 머문다.
    private const float LogOnBeltSortFollow = 0.15f;

    // 한 번에 옮기는 최대 거리(유닛)와 한 프레임 최대 분할 수. 타일 간격(약 0.56)과 원목 간격(약 0.9)보다
    // 충분히 짧게 잡아, 앞 원목이 커터에 닿아 벨트가 서기 시작하는 순간을 놓치지 않게 한다.
    private const float MaxBeltStepPerSubstep = 0.1f;
    private const int MaxBeltSubsteps = 64;

    // 원목이 지나갈 경로. 손으로 찍은 체크포인트 몇 개만 잇던 방식은 그 직선이 벨트 타일이 놓인
    // 아이소메트릭 대각선(타일 간격 0.5, 0.25 = 기울기 0.5)과 미세하게 어긋나서, 구간 중간으로
    // 갈수록 원목이 레일 밖으로 밀려 보였다. 지금은 벨트 타일 트랜스폼에서 경로를 그대로 만들어
    // 쓰므로 원목이 항상 타일 중심을 지난다.
    // - 중간 지점: belts[i] 위치 + beltSurfaceOffset (타일 상판 중심)
    // - 마지막 지점: checkPoints의 마지막 항목. 벨트를 벗어나 커터/평가기로 넘어가는 투입구라
    //   타일 중심으로 대체할 수 없어 손으로 찍은 값을 그대로 쓴다.
    // 그래서 checkPoints의 중간 항목들은(있어도) 더 이상 경로에 쓰이지 않는다.
    private struct PathPoint
    {
        public Transform anchor;
        public Vector3 offset;

        public PathPoint(Transform _anchor, Vector3 _offset)
        {
            anchor = _anchor;
            offset = _offset;
        }

        // 상점 오브젝트가 통째로 이동할 수 있으므로(DisableShopObj/EnableShopObj) 월드 좌표를
        // 캐싱하지 않고 매번 트랜스폼에서 읽는다.
        public Vector3 Position => anchor.position + offset;
    }

    private List<PathPoint> path = new List<PathPoint>(8);

    // 외부 의존성
    [SerializeField] private List<Transform> checkPoints = new List<Transform>(5);

    [Tooltip("벨트 타일 트랜스폼 원점에서 상판(원목이 실제로 얹혀 보이는 면) 중심까지의 오프셋. " +
             "벨트 스프라이트 피벗이 상판 중심보다 4px(=0.125유닛) 아래에 있어 그만큼 올려준다.")]
    [SerializeField] private Vector2 beltSurfaceOffset = new Vector2(0f, 0.12f);

    [Tooltip("배출 지점(마지막 체크포인트)의 방향을 벨트 그리드 축에 맞춰 보정한다. 손으로 찍은 " +
             "배출 지점은 축에서 40~49도로 벗어나 있어, 원목이 커터로 빨려들어갈 때 벨트와 다른 " +
             "각도로 튀어나가 어색해진다. 마지막 타일에서 떨어진 거리는 그대로 두고 방향만 맞춘다.")]
    [SerializeField] private bool snapExitToBeltAxis = true;

    [Tooltip("아이소메트릭 타일 한 칸 간격. 벨트 타일이 2장 이상이면 실제 배치 간격을 쓰고, " +
             "1장뿐이라 간격을 알아낼 수 없을 때만 이 값을 쓴다.")]
    [SerializeField] private Vector2 beltGridStep = new Vector2(0.5f, 0.25f);

    // 인스펙터에서 잡은 기본 속도. 컨베이어 특성은 이 값을 직접 건드리지 않고 speedMultiplier에만
    // 쌓이며, 실제 주행 속도는 EffectiveBeltSpeed(= beltSpeed * speedMultiplier)다.
    [SerializeField] private float beltSpeed = 0.1f;
    [SerializeField] private float acceleration = 2.5f;
    [SerializeField] private float beltAnimationSpeedMultiplier = 1f;

    [Header("Loop Sound")]
    [Tooltip("벨트가 완전히 멈췄을 때의 피치(반음/세미톤 단위, 음수). 실제 재생 피치 = 2^(세미톤/12).")]
    [SerializeField] private float loopStopPitchSemitones = -5f;
    [Tooltip("벨트가 기본 속도로 돌 때 도달하는 목표 볼륨 배율(0~1). AudioDatabase의 ConvayerLoop " +
             "defaultVolume에 곱해진다. 아주 작게 잡아둔 기본값이며 추후 직접 튜닝 예정.")]
    [SerializeField] private float loopIntendedVolume = 0.4f;
    [Tooltip("컨베이어 가속 특성으로 beltSpeed가 최초 속도 대비 이 배율까지 올라갔을 때 피치가 loopMaxSpeedPitch에 도달한다.")]
    [SerializeField] private float loopMaxSpeedMultiplier = 2f;
    [Tooltip("최고 속도에서 도달하는 최대 피치")]
    [SerializeField] private float loopMaxSpeedPitch = 1.6f;

    private AudioHandle loopSoundHandle = AudioHandle.Invalid;

    // 컨베이어 특성(ConveyorSpeed) 누적 배율. 예전엔 beltSpeed에 레벨마다 (1 + p)를 곱해 쌓아서
    // 5레벨(+10% x 5)이 1.61배가 됐고, 스킬 UI가 보여주는 누적치(+50%)나 커터의 가산 방식과
    // 어긋났다. 커터와 같은 PercentAccumulator로 가산 누적해 +50%면 정확히 1.5배가 되게 한다.
    // 이 배율은 원목 주행 속도뿐 아니라 LogProcessingManager의 라인별 출고 주기에도 쓰인다
    // (SpeedMultiplier 참고).
    private float speedMultiplier = 1f;
    private PercentAccumulator speedAccum;

    /// <summary>컨베이어 특성으로 기본 속도 대비 몇 배 빨라졌는지(1 = 기본).</summary>
    public float SpeedMultiplier => speedMultiplier;

    /// <summary>특성이 반영된 실제 주행 속도.</summary>
    private float EffectiveBeltSpeed => beltSpeed * speedMultiplier;

    // 특성이 반영된 실제 가감속. 가속도를 고정해 두면 컨베이어 특성으로 속도만 오를 때 멈추며 미끄러지는
    // 거리가 배율의 제곱으로 늘어(풀강 10.5배에서 기본 0.07 -> 7.35유닛) 벨트 길이보다 길어졌다. 그래서 첫 원목이
    // 벨트 끝까지 가속해 커터에 닿아 벨트가 설 때, 뒤 원목들이 원목 간격(약 1.0)보다 훨씬 더 미끄러져 투입구에
    // 붙잡히며(MoveItems의 안전장치) 커터 앞에 겹쳐 쌓였다. 속도와 같은 배율을 곱하면 미끄러지는 거리는 배율에
    // 비례(10.5배에서 0.7)해 간격 안에 머문다. 배율 1(특성 없음)에서는 예전과 같다.
    private float EffectiveAcceleration => acceleration * speedMultiplier;

    // 내부 상태
    private List<BeltItem> activeItems = new List<BeltItem>(10);
    private List<DeactivatingItem> deactivatingItems = new List<DeactivatingItem>(10);
    /// <summary>벨트 위 원목 수(주행 중 + 끝에서 빠져나가는 중).</summary>
    public int ItemCount => activeItems.Count + deactivatingItems.Count;

    private bool isMoving = false;
    private float currentSpeed = 0f;
    private float slideSpeed = 1f;
    private float globalSpeedMultiplier = 1f;

    // 커터 투입용 벨트(inBelt)는 커터가 한 번에 하나만 받을 수 있어 아이템 배출 시 벨트를 멈춰야 하지만,
    // 평가기로 향하는 벨트(outBelt)는 평가기가 용량 제약 없이 즉시 아이템을 받으므로 멈출 필요가 없다.
    // activeItems가 비면 Update()의 속도 계산에서 자연히 멈추므로 별도 강제 정지가 없어도 된다.
    private bool stopsOnLogOut = true;
    private MapType mapType;

    // 커터 투입 벨트가 원목을 커터에 넘기며 멈춘 상태(LogOut ~ 다음 StartBelt). 라인의 isBusy와 같은 구간이다.
    // 이 동안 새 원목이 올라와도 벨트를 다시 돌리지 않는다(커터는 한 번에 하나만 받는다).
    private bool heldByCutter = false;

    // 라인 출고 타이머에 넘겨줄 진행량(라인 시간 단위, 소비하면 0). 출고 타이머가 시간만 세면, 벨트가 커터 때문에
    // 설 때 감속으로 더 미끄러지는 거리(타이머는 멈춤)와 다시 출발할 때 가속으로 덜 가는 거리(타이머는 돎)가
    // 원목 간격에 그대로 남아, 컨베이어 특성으로 빨라질수록 간격이 크게 들쭉날쭉했다(2.5배에서 정상 간격의
    // 0.6~1.24배). 그래서 원목이 있으면 벨트가 실제로 움직인 거리를 등속 시간으로 바꿔 넘기고, 원목이 없거나
    // 벨트가 서 있는데 커터를 기다리는 게 아니면(빈 벨트 등) 예전처럼 흐른 시간을 넘긴다.
    private float supplyProgress = 0f;

    /// <summary>
    /// 지난 호출 이후 출고 타이머가 진행할 양(라인 시간)을 돌려주고 비운다. 벨트가 등속으로 돌면 흐른 라인 시간과 같고,
    /// 가감속 중이면 실제 이동 거리만큼, 커터를 기다리며 서 있으면 0이다.
    /// </summary>
    public float ConsumeSupplyProgress()
    {
        float progress = supplyProgress;
        supplyProgress = 0f;
        return progress;
    }

    /// <summary>세이브 로드 때 라인이 바쁜 상태(커터 가공·투입 대기)면 벨트도 커터를 기다리는 상태로 맞춘다.</summary>
    public void SetHeldByCutter(bool _held)
    {
        heldByCutter = _held;
    }

    // 가공 콤보 스택에 따라 루프 사운드 피치에 곱하는 값(1 = 콤보 없음). 소리 높이만 바꾸고 동작에는 관여하지 않는다.
    private float comboPitchMultiplier = 1f;
    private const float MaxLoopPitch = 2f;

    public void SetComboPitchMultiplier(float _multiplier)
    {
        comboPitchMultiplier = Mathf.Max(1f, _multiplier);
    }

    public void SetGlobalSpeedMultiplier(float _mul)
    {
        globalSpeedMultiplier = _mul;

        // 벨트 애니메이션 속도에도 이 배수가 곱해지므로 즉시 다시 밀어준다. Update()의 가감속
        // 블록은 currentSpeed가 변할 때만 도는 탓에, 등속 주행 중 배수만 바뀌면 원목 속도만
        // 바뀌고 벨트 애니메이션은 예전 속도로 남는다.
        SetBeltsAnimationSpeed(currentSpeed);
    }

    // LogCutter.GetSoundVolume()과 동일한 규칙: 마을이 아니면(=던전에 있는 동안 배경에서 계속 도는
    // 상태) 벨트 사운드도 재생하지 않는다. ratio 기반 볼륨이 매 프레임 다시 계산되므로(UpdateLoopSound),
    // Cutter처럼 맵 전환 시 별도로 사운드를 끊었다 재시작할 필요 없이 다음 프레임에 자동으로 반영된다.
    public void SetMapType(MapType _mapType)
    {
        mapType = _mapType;
    }

    private float GetSoundVolume()
    {
        return mapType == MapType.Town ? 1f : 0f;
    }

    public void SetStopsOnLogOut(bool _value)
    {
        stopsOnLogOut = _value;
    }

    public void Initialize()
    {
        activeItems.Clear();
        deactivatingItems.Clear();
        isMoving = false;
        currentSpeed = 0f;
        heldByCutter = false;
        supplyProgress = 0f;
        bSleepAnimators = bSleepStoppedBeltAnimators;
        // 아래 BeltObj.Initialize가 애니메이터를 다시 켠다.
        bBeltAnimatorsAsleep = false;

        // speedMultiplier는 여기서 리셋하지 않는다. 컨베이어 특성은 아직 비활성인 라인에도 미리
        // 뿌려지므로(LogProcessingManager가 allLines 전체에 브로드캐스트) 이 Initialize()보다
        // 먼저 IncreaseSpeed()가 와 있을 수 있고, 그 값은 유지돼야 한다.

        for (int i = 0; i < belts.Count; ++i)
        {
            belts[i].Initialize();
        }
        // 애니메이터를 새로 잡아왔으므로(기본 speed 1) 캐시를 무효화해서 정지 속도가 반드시 적용되게 한다.
        appliedAnimationSpeed = float.NaN;
        SetBeltsAnimationSpeed(0f);

        BuildPath();
    }

    private void BuildPath()
    {
        path.Clear();

        Vector3 surfaceOffset = new Vector3(beltSurfaceOffset.x, beltSurfaceOffset.y, 0f);
        for (int i = 0; i < belts.Count; ++i)
        {
            if (belts[i] == null) continue;
            path.Add(new PathPoint(belts[i].transform, surfaceOffset));
        }

        if (path.Count > 0)
        {
            // 벨트 밖 투입구(커터/평가기)로 넘어가는 마지막 한 지점만 체크포인트에서 가져온다.
            if (checkPoints.Count > 0 && checkPoints[checkPoints.Count - 1] != null)
                path.Add(BuildExitPoint(checkPoints[checkPoints.Count - 1], path[path.Count - 1]));

            return;
        }

        // 벨트 타일이 하나도 배선되지 않은 예외 상황에서는 기존처럼 체크포인트만으로 움직인다.
        for (int i = 0; i < checkPoints.Count; ++i)
        {
            if (checkPoints[i] == null) continue;
            path.Add(new PathPoint(checkPoints[i], Vector3.zero));
        }
    }

    // 배출 지점. 원목은 여기 도달한 뒤 같은 방향으로 한 번 더 미끄러지며(PlayBeltExitAnimation)
    // 커터/평가기로 빨려들어가므로, 이 마지막 구간의 방향이 곧 "빨려들어가는 방향"이 된다.
    // 손으로 찍은 체크포인트는 벨트 축(26.57도)에서 40~49도로 벗어나 있어 원목이 벨트와 다른
    // 각도로 튀어나갔다. 마지막 타일에서 떨어진 거리는 그대로 두고 방향만 축에 맞춘다.
    // 마지막 벨트 타일을 기준(anchor)으로 삼기 때문에 상점이 통째로 움직여도 축이 유지된다.
    private PathPoint BuildExitPoint(Transform _exitCheckPoint, PathPoint _lastBelt)
    {
        if (!snapExitToBeltAxis)
            return new PathPoint(_exitCheckPoint, Vector3.zero);

        Vector3 raw = _exitCheckPoint.position - _lastBelt.Position;
        raw.z = 0f;

        if (raw.sqrMagnitude <= Mathf.Epsilon)
            return new PathPoint(_exitCheckPoint, Vector3.zero);

        Vector3 axis = SnapToBeltAxis(raw);
        return new PathPoint(_lastBelt.anchor, _lastBelt.offset + axis * raw.magnitude);
    }

    // 벨트 타일 간격이 곧 아이소메트릭 축이다. 간격 (dx, dy)의 부호를 뒤집어 만든 네 방향 중
    // 원래 배출 방향과 가장 가까운 축을 고른다.
    private Vector3 SnapToBeltAxis(Vector3 _rawDir)
    {
        Vector3 step = GetBeltGridStep();
        float ax = Mathf.Abs(step.x);
        float ay = Mathf.Abs(step.y);

        if (Mathf.Approximately(ax, 0f) && Mathf.Approximately(ay, 0f))
            return _rawDir.normalized;

        Vector3 rawDir = _rawDir.normalized;
        Vector3 best = rawDir;
        float bestDot = float.MinValue;

        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sy = -1; sy <= 1; sy += 2)
            {
                Vector3 axis = new Vector3(ax * sx, ay * sy, 0f).normalized;
                float dot = Vector3.Dot(rawDir, axis);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = axis;
                }
            }
        }

        return best;
    }

    private Vector3 GetBeltGridStep()
    {
        // 타일이 2장 이상이면 실제 배치 간격을 그대로 쓴다(그리드가 바뀌어도 따라간다).
        if (belts != null && belts.Count >= 2 && belts[0] != null && belts[1] != null)
        {
            Vector3 step = belts[1].transform.position - belts[0].transform.position;
            step.z = 0f;
            if (step.sqrMagnitude > 0.0001f) return step;
        }

        return new Vector3(beltGridStep.x, beltGridStep.y, 0f);
    }

    // Initialize()를 거치지 않은 경로(에디터에서 라인만 켜 두고 테스트하는 경우 등)에서도
    // 경로가 비어 있으면 그때 만들어 둔다.
    private void EnsurePath()
    {
        if (path.Count == 0) BuildPath();
    }

    // 저장된 위치에서 다음 목표 지점을 다시 계산한다. 경로가 체크포인트 2~3개에서 벨트 타일 수만큼으로
    // 늘어났기 때문에, 예전 세이브의 targetIndex를 그대로 쓰면 엉뚱한 지점을 향해 되돌아간다.
    // 경로는 한 방향으로만 뻗어 자기교차가 없으므로, 위치에서 가장 가까운 구간의 끝점이 곧 다음 목표다.
    private int ResolveTargetIndex(Vector3 _position)
    {
        if (path.Count <= 1) return 0;

        int best = 1;
        float bestSqrDist = float.MaxValue;

        for (int i = 1; i < path.Count; ++i)
        {
            Vector3 from = path[i - 1].Position;
            Vector3 to = path[i].Position;
            Vector3 seg = to - from;

            float sqrLen = seg.sqrMagnitude;
            float t = sqrLen > 0f ? Mathf.Clamp01(Vector3.Dot(_position - from, seg) / sqrLen) : 0f;

            float sqrDist = (_position - (from + seg * t)).sqrMagnitude;
            if (sqrDist < bestSqrDist)
            {
                bestSqrDist = sqrDist;
                best = i;
            }
        }

        return best;
    }

    // 원목이 path[_targetIndex - 1] -> path[_targetIndex] 구간에 있을 때의 정렬 높이를 넣는다.
    // 정렬 기준 지면 Y = (구간 앞쪽 끝점 Y - LogOnBeltSortHeight) + 진행분 x LogOnBeltSortFollow.
    // 타일 중심(구간 시작점)에서는 예전과 같은 LogOnBeltSortHeight가 된다.
    // 배출 연출 중(구간을 벗어나 더 미끄러지는 중)에는 진행분을 구간 길이로 묶어 마지막 값에 멈춘다.
    private void ApplyBeltSortHeight(LogItem _item, int _targetIndex)
    {
        if (_item == null) return;

        if (_targetIndex <= 0 || _targetIndex >= path.Count)
        {
            _item.SetHeight(LogOnBeltSortHeight);
            return;
        }

        float fromY = path[_targetIndex - 1].Position.y;
        float toY = path[_targetIndex].Position.y;
        float frontY = Mathf.Min(fromY, toY);
        float rise = Mathf.Clamp(_item.transform.position.y - frontY, 0f, Mathf.Abs(toY - fromY));

        // CustomSortable은 (위치 Y - 높이)를 지면으로 쓰므로, 원하는 지면이 나오도록 높이를 거꾸로 맞춘다.
        float groundY = frontY - LogOnBeltSortHeight + rise * LogOnBeltSortFollow;
        _item.SetHeight(_item.transform.position.y - groundY);
    }

    // 배출 연출 중인 원목은 마지막 구간(마지막 타일 -> 배출 지점)을 기준으로 한다.
    private void ApplyExitSortHeight(LogItem _item)
    {
        ApplyBeltSortHeight(_item, path.Count - 1);
    }

    // 마지막으로 애니메이터에 실제로 넣은 속도. 값이 그대로인데 매 프레임 Animator.speed를
    // 건드리지 않기 위한 캐시다. NaN은 "아직 적용한 적 없음"이라 무조건 한 번 적용된다.
    private float appliedAnimationSpeed = float.NaN;

    private void SetBeltsAnimationSpeed(float _speed)
    {
        float finalSpeed = _speed * beltAnimationSpeedMultiplier * globalSpeedMultiplier;
        if (Mathf.Approximately(finalSpeed, appliedAnimationSpeed)) return;
        appliedAnimationSpeed = finalSpeed;

        // 다시 도는 속도를 넣기 전에 먼저 켠다. 0을 넣은 프레임은 적어 두고, 끄는 것은 Update에서 뒤에 한다.
        if (0f != finalSpeed)
            WakeBeltAnimators();
        else
            beltAnimatorZeroFrame = Time.frameCount;

        for (int i = 0; i < belts.Count; i++)
        {
            if (belts[i].animator != null)
            {
                belts[i].animator.speed = finalSpeed;
            }
        }
    }

    // 멈춘 벨트의 애니메이터 끄기. 속도 0인 애니메이터도 도는 것과 같은 비용으로 매 프레임 계산되므로
    // (벨트 22개 약 0.07~0.18ms) 멈춰 있는 동안에는 컴포넌트를 꺼 둔다. 컴포넌트만 끄면 상태·재생 위치·그림이
    // 그대로 남아, 다시 켜고 속도를 넣으면 늘 켜 둔 것과 같은 프레임에 같은 그림이 나온다.
    // 조건: 속도 0을 넣은(또는 초기화한) 뒤 한 번은 계산돼야 한다 - 초기화 직후의 방향 전환이 그 계산에서
    // 반영되기 때문이다(같은 프레임에 바로 끄면 기본 그림에 머문다). 프레임 어느 시점에 0이 들어왔든
    // 한 번은 계산되도록 두 프레임 뒤에 끈다.
    // 대조용 스위치. Initialize 때 읽는다(끄면 예전처럼 늘 켜 둔다).
    public static bool bSleepStoppedBeltAnimators = true;
    private const int BeltAnimatorSleepDelayFrames = 2;
    private bool bSleepAnimators;
    private bool bBeltAnimatorsAsleep;
    private int beltAnimatorZeroFrame;

    private void SleepBeltAnimatorsIfStopped()
    {
        if (false == bSleepAnimators || true == bBeltAnimatorsAsleep || 0f != appliedAnimationSpeed)
            return;

        if (Time.frameCount - beltAnimatorZeroFrame < BeltAnimatorSleepDelayFrames)
            return;

        bBeltAnimatorsAsleep = true;

        for (int i = 0; i < belts.Count; i++)
        {
            if (belts[i].animator != null)
                belts[i].animator.enabled = false;
        }
    }

    private void WakeBeltAnimators()
    {
        if (false == bBeltAnimatorsAsleep)
            return;

        bBeltAnimatorsAsleep = false;

        for (int i = 0; i < belts.Count; i++)
        {
            if (belts[i].animator != null)
                belts[i].animator.enabled = true;
        }
    }

    // 꺼졌다 켜진 오브젝트의 애니메이터는 처음 상태로 돌아가 있으므로, 켜진 뒤에도 한 번은 계산되게 기다린다.
    private void OnEnable()
    {
        beltAnimatorZeroFrame = Time.frameCount;
    }

    public void IncreaseSpeed(float _percentage)
    {
        // _percentage는 퍼센트(10 = +10%). 순서/분할과 무관하게 같은 합은 같은 배율이 되고,
        // +x 뒤 -x(Undo)도 정확히 1로 돌아온다.
        speedMultiplier = speedAccum.Add(speedMultiplier, _percentage);
    }

    public void LogIn(LogItem _item)
    {
        if (null == _item) return;

        EnsurePath();
        if (0 == path.Count) return;

        Vector3 entryPos = path[0].Position;

        Sound.Play(SoundID.ConvayerPut, entryPos, GetSoundVolume());

        // 아이템을 첫 번째 벨트 타일 중심으로 즉시 이동
        _item.transform.position = entryPos;

        // 진입 연출 (스프링 댐퍼 효과)
        _item.PlayBeltEnterAnimation();

        // 다음 목표 인덱스 설정 (경로 지점이 1개보다 많으면 1번부터, 아니면 0번 도달 처리 대기)
        int nextTarget = path.Count > 1 ? 1 : 0;
        ApplyBeltSortHeight(_item, nextTarget);
        activeItems.Add(new BeltItem(_item, nextTarget));

        // 보석 등급이면 벨트 위에서도 반짝임을 붙인다(제재목 포함).
        _item.PlayGemShiny();

        // 커터를 기다리며 선 벨트(감속 중 포함)에 올라온 원목은 벨트와 함께 서 있다가 가공이 끝나면 같이 출발한다.
        if (!heldByCutter) StartBelt();
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;

        // 비활성화 예정 아이템 업데이트 (람다 대신 수동 관리)
        UpdateDeactivatingItems(deltaTime);

        // 가공 콤보 배속(globalSpeedMultiplier)은 벨트의 시간 자체를 빠르게 돌리는 배율이다. 이동량뿐 아니라
        // 가감속에도 똑같이 걸어야 한다. 예전엔 이동량에만 곱해서, 원목이 커터에 닿아 벨트를 세울 때 배율만큼
        // 더 미끄러져 뒤 원목까지 커터 앞에 도착해 버려졌고(커터는 한 번에 하나만 받는다), 다시 출발할 때는
        // 느린 가속 동안 배율이 걸린 출고 타이머가 원목을 촘촘히 올려 벨트 위에서 겹쳤다.
        // 배율 1(콤보 미적용)에서는 예전과 똑같다.
        float beltDeltaTime = deltaTime * globalSpeedMultiplier;

        // 한 프레임 이동이 길면(높은 배속 + 낮은 프레임) 잘게 나눠 돈다. 한 번에 몰아 움직이면 앞 원목이 커터에
        // 닿아 벨트를 세우는 순간을 프레임 단위로만 잡아, 그 프레임의 남은 이동으로 뒤 원목들이 투입구 앞까지
        // 밀려와 겹친다. 기본 속도·보통 프레임에서는 한 번(예전과 같음)만 돈다.
        float maxSpeed = Mathf.Max(currentSpeed, EffectiveBeltSpeed);
        int substeps = 1;
        if (maxSpeed * beltDeltaTime > MaxBeltStepPerSubstep)
            substeps = Mathf.Min(MaxBeltSubsteps, Mathf.CeilToInt(maxSpeed * beltDeltaTime / MaxBeltStepPerSubstep));
        float subDeltaTime = beltDeltaTime / substeps;

        for (int s = 0; s < substeps; s++)
        {
            // 1. 목표 속도 결정 (움직임 명령이 있고 아이템이 있는 경우에만 목표 속도 유지)
            float targetSpeedValue = (isMoving && activeItems.Count > 0) ? EffectiveBeltSpeed : 0f;

            // 2. 현재 속도를 목표 속도로 부드럽게 이동
            if (!Mathf.Approximately(currentSpeed, targetSpeedValue))
            {
                currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeedValue, EffectiveAcceleration * subDeltaTime);
            }

            // 3. 실행 조건 확인 (속도가 0이고 목표 속도도 0이면 중단)
            if (currentSpeed <= 0f && targetSpeedValue <= 0f)
            {
                AddIdleSupplyProgress(subDeltaTime * (substeps - s));
                break;
            }

            // 4. 아이템 이동 처리. 옮길 원목이 없으면 이번 프레임의 남은 시간만큼 감속만 마저 하고 끝낸다.
            if (activeItems.Count == 0 || path.Count == 0)
            {
                currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeedValue, EffectiveAcceleration * subDeltaTime * (substeps - s - 1));
                AddIdleSupplyProgress(subDeltaTime * (substeps - s));
                break;
            }

            float beltStep = currentSpeed * subDeltaTime;
            if (stopsOnLogOut && EffectiveBeltSpeed > 0f) supplyProgress += beltStep / EffectiveBeltSpeed;
            MoveItems(beltStep);
        }

        // 애니메이션 속도는 가감속 여부와 무관하게 매 프레임 동기화한다. 예전처럼 가감속 블록 안에서만
        // 적용하면, currentSpeed가 이미 목표 속도와 같은 상태로 시작한 경우(세이브 로드 직후)
        // 이 호출이 한 번도 일어나지 않아 원목만 흘러가고 벨트는 멈춰 보였다. 값이 실제로 바뀔 때만
        // 애니메이터를 건드리므로 비용은 이전과 같다.
        SetBeltsAnimationSpeed(currentSpeed);
        SleepBeltAnimatorsIfStopped();

        UpdateLoopSound();
    }

    // 벨트가 움직이지 않은(또는 옮길 원목이 없는) 시간. 커터를 기다리며 선 동안은 출고 타이머도 멈춰야 하므로
    // 넘기지 않는다(예전에 라인이 바쁜 동안 타이머를 세우던 것과 같다).
    private void AddIdleSupplyProgress(float _lineTime)
    {
        if (!stopsOnLogOut || heldByCutter) return;
        supplyProgress += _lineTime;
    }

    // 벨트 위 원목을 모두 _step만큼 경로를 따라 옮긴다.
    private void MoveItems(float _step)
    {
        float step = _step;
        for (int i = activeItems.Count - 1; i >= 0; i--)
        {
            BeltItem beltItem = activeItems[i];

            if (beltItem.item == null)
            {
                activeItems.RemoveAt(i);
                continue;
            }

            Vector3 position = beltItem.item.transform.position;
            float remainingStep = step;
            bool bLeftBelt = false;

            // 한 프레임 이동량이 경로 지점을 넘어서면 남은 만큼 다음 구간으로 이어서 간다. 예전처럼 지점에서
            // 남은 이동량을 버리면, 콤보 배속으로 한 프레임에 타일 간격만큼 움직일 때 원목마다 버리는 양이
            // 달라 간격이 좁아졌다. 모든 원목이 정확히 같은 거리를 가므로 벨트 위 간격이 그대로 유지된다.
            while (true)
            {
                Vector3 targetPos = path[beltItem.targetIndex].Position;
                float distance = Vector3.Distance(position, targetPos);

                if (distance > remainingStep)
                {
                    position = Vector3.MoveTowards(position, targetPos, remainingStep);
                    remainingStep = 0f;
                }
                else
                {
                    position = targetPos;
                    remainingStep -= distance;
                }

                // 도달 확인
                if (Vector3.Distance(position, targetPos) >= 0.01f) break;

                // 커터 투입 벨트가 앞 원목 때문에 이미 서는 중이면(isMoving == false), 뒤따라 끝에 닿은 원목은
                // 내보내지 않고 투입구에 붙잡아 둔다. 커터는 한 번에 하나만 받으므로 이때 내보내면
                // LogCutter.StartCutting에서 거절되어 원목이 사라진다. 벨트가 다시 돌면(CuttingDone ->
                // StartBelt) 다음 프레임에 순서대로 나간다. 정상 간격에서는 걸리지 않는 안전장치다.
                if (beltItem.targetIndex + 1 >= path.Count && stopsOnLogOut && !isMoving) break;

                beltItem.targetIndex++;

                // 모든 경로 지점을 통과했는지 확인
                if (beltItem.targetIndex >= path.Count)
                {
                    bLeftBelt = true;
                    break;
                }

                if (remainingStep <= 0f) break;
            }

            beltItem.item.transform.position = position;

            if (bLeftBelt)
            {
                LogOut(beltItem.item);
                activeItems.RemoveAt(i);
                continue;
            }

            ApplyBeltSortHeight(beltItem.item, beltItem.targetIndex);
            beltItem.item.UpdateSortingOrder();

            // 인덱스 갱신 후 리스트에 다시 저장 (구조체 복사)
            activeItems[i] = beltItem;
        }
    }

    // ConvayerLoop는 Start/End 구간이 따로 없는 순수 루프 클립이라, 코드에서 currentSpeed(가감속 곡선)를
    // 그대로 따라가는 볼륨/피치로 매 프레임 직접 밀어준다. 별도의 페이드 타이머 없이 이 방식만으로
    // 벨트가 멈춰있을 때(볼륨 0, 피치 -5세미톤) -> 가속(정상 볼륨/피치로 상승) -> 감속(다시 0/-5세미톤으로
    // 하강)이 실제 컨베이어 속도와 항상 정확히 연동된다.
    private void UpdateLoopSound()
    {
        // 던전에 있는 동안(볼륨 0)에는 루프를 아예 재생하지 않는다. 예전엔 볼륨 0으로 계속 재생해 벨트 6개가
        // AudioManager 풀 슬롯을 상시 점유했고, 과열 충격파로 풀이 꽉 차는 순간 강탈과 재획득이 반복되며 던전의
        // 루프 사운드가 잘려나갔다. 마을로 돌아오면 아래 재생 조건(핸들 무효)에 걸려 다음 프레임에 다시 시작하고,
        // 볼륨은 매 프레임 ratio로 다시 계산되므로 들리는 결과는 전과 같다.
        if (GetSoundVolume() <= 0f)
        {
            if (loopSoundHandle.IsValid)
            {
                Sound.StopTracked(loopSoundHandle);
                loopSoundHandle = AudioHandle.Invalid;
            }
            return;
        }

        // IsValid만으로는 부족하다 - 씬 전환 시 AudioManager.StopAll3DSounds()가 핸들은 그대로 둔 채
        // AudioSource만 직접 Stop()시키는 경로가 있어서, 핸들은 여전히 "유효"하지만 실제로는 재생이
        // 멈춰있는 상태가 될 수 있다(예: 던전에서 마을로 돌아온 직후). 그 경우도 걸러서 다시 재생한다.
        if (!loopSoundHandle.IsValid || !Sound.IsTrackedPlaying(loopSoundHandle))
        {
            loopSoundHandle = Sound.PlayTracked(SoundID.ConvayerLoop, transform.position, 0f);
        }

        float effectiveSpeed = EffectiveBeltSpeed;
        float ratio = effectiveSpeed > 0f ? Mathf.Clamp01(currentSpeed / effectiveSpeed) : 0f;

        // 가속 특성으로 기본 속도 대비 올라간 만큼(speedMultiplier), 정상 주행 시 도달하는 피치도
        // 1.0에서 loopMaxSpeedPitch(기본 1.6)까지 함께 올라간다.
        float runningPitch = loopMaxSpeedMultiplier > 1f
            ? Mathf.Lerp(1f, loopMaxSpeedPitch, Mathf.InverseLerp(1f, loopMaxSpeedMultiplier, speedMultiplier))
            : 1f;

        // 가공 콤보가 쌓인 만큼 같은 루프를 더 높게 돌린다(새 소리 없이 피치만). 상한을 둬서 귀가 아프지 않게 한다.
        runningPitch = Mathf.Min(MaxLoopPitch, runningPitch * comboPitchMultiplier);

        float stopPitch = Mathf.Pow(2f, loopStopPitchSemitones / 12f);

        Sound.SetTrackedVolume(loopSoundHandle, Mathf.Lerp(0f, loopIntendedVolume, ratio) * GetSoundVolume());
        Sound.SetTrackedPitch(loopSoundHandle, Mathf.Lerp(stopPitch, runningPitch, ratio));
        Sound.UpdateTrackedPosition(loopSoundHandle, transform.position);
    }

    // 루프 사운드는 AudioManager의 소스 풀이 소유하므로, 이 오브젝트가 꺼져도(제재소 라인 축소,
    // 세이브 로드로 라인 수가 줄어드는 경우 등) 저절로 멈추지 않는다. Update()가 돌지 않아
    // 볼륨 갱신도 끊기므로, 마지막 볼륨 그대로 영영 남는다. 여기서 확실히 끊는다.
    private void OnDisable()
    {
        // 꺼 둔 애니메이터는 켠 상태로 되돌려 둔다. 오브젝트가 꺼졌다 켜질 때 늘 켜 둔 것과 같게 처음부터 시작한다.
        WakeBeltAnimators();

        Sound.StopTracked(loopSoundHandle);
        loopSoundHandle = AudioHandle.Invalid;
    }

    private void UpdateDeactivatingItems(float _deltaTime)
    {
        for (int i = deactivatingItems.Count - 1; i >= 0; i--)
        {
            DeactivatingItem dItem = deactivatingItems[i];
            dItem.remainingTime -= _deltaTime;

            if (dItem.item != null)
            {
                ApplyExitSortHeight(dItem.item);
                dItem.item.UpdateSortingOrder();
            }

            if (dItem.remainingTime <= 0f)
            {
                if (dItem.item != null)
                {
                    // 데이터 동기화 및 이벤트 호출 (연출 종료 시점)
                    logItemData.itemType = dItem.item.itemType;
                    logItemData.sprite = dItem.item.sprite;
                    logItemData.color = dItem.item.color;
                    logItemData.logState = dItem.item.logState;
                    logItemData.treeType = dItem.item.treeType;

                    LogOutEvent?.Invoke(dItem.item, logItemData);

                    // 파티클이 자식으로 붙은 채 꺼지면 파티클의 activeSelf는 true로 남아
                    // VFX 풀이 "사용 중"으로 오인하고, 그 인스턴스는 영영 재사용되지 못한다.
                    dItem.item.StopGemShiny();
                    dItem.item.gameObject.SetActive(false);
                }
                deactivatingItems.RemoveAt(i);
            }
            else
            {
                deactivatingItems[i] = dItem;
            }
        }
    }

    private void LogOut(LogItem _item)
    {
        // _item.gameObject.SetActive(false); // 지연 비활성화를 위해 제거

        if (true == stopsOnLogOut)
        {
            // 커터는 한 번에 하나만 가공하므로, 아이템이 하나 나갈 때마다(뒤에 남은 아이템이 있어도)
            // 무조건 벨트를 멈춘다. 그렇지 않으면 뒤따르는 아이템이 커터가 비기 전에 끝까지 도달해
            // LogCutter.StartCutting의 bIsCutting 가드에 막혀 조용히 유실된다.
            // 벨트는 CuttingDone -> LogProcessLine.CuttingDone()의 inBelt.StartBelt() 호출로 재개된다.
            isMoving = false;
            heldByCutter = true;
            BeltStopEvent?.Invoke();
        }

        Vector3 moveDir = Vector3.right; // 기본값
        if (2 <= path.Count)
        {
            // 마지막 이동 방향 계산 (마지막 경로 지점 - 이전 경로 지점)
            moveDir = (path[path.Count - 1].Position - path[path.Count - 2].Position).normalized;
        }

        float duration = 0.1f;
        // 현재 벨트 속도를 반영하여 미끄러지는 거리 산출
        float moveDist = slideSpeed * duration * 3f;
        Vector3 targetPos = _item.transform.position + (moveDir * moveDist);

        _item.PlayBeltExitAnimation(targetPos, duration);

        // 람다 대신 비활성화 대기 리스트에 추가
        deactivatingItems.Add(new DeactivatingItem(_item, duration));

        LogExitStartedEvent?.Invoke(_item, targetPos, duration);
    }

    /// <summary>
    /// 투입 지점(첫 경로 지점)에서 _minDistance 안에 벨트 위 원목이 없으면 true. 새 원목을 올려도 겹치지 않는지 본다.
    /// </summary>
    public bool IsEntryClear(float _minDistance)
    {
        EnsurePath();
        if (path.Count == 0) return true;

        Vector3 entryPos = path[0].Position;
        float minSqr = _minDistance * _minDistance;
        for (int i = 0; i < activeItems.Count; i++)
        {
            LogItem item = activeItems[i].item;
            if (item == null) continue;
            if ((item.transform.position - entryPos).sqrMagnitude < minSqr) return false;
        }
        return true;
    }

    // ---- 연출용 읽기 전용 조회 (특등품 쌍둥이 원목). 벨트 상태는 바꾸지 않는다. ----

    /// <summary>벨트 위를 달리는 중인 원목(퇴출 연출 중인 것은 제외)을 _into에 담는다(비우고 담는다).</summary>
    public void CollectActiveItems(List<LogItem> _into)
    {
        _into.Clear();
        for (int i = 0; i < activeItems.Count; i++)
        {
            if (activeItems[i].item != null) _into.Add(activeItems[i].item);
        }
    }

    /// <summary>
    /// 다음에 벨트 끝으로 나갈 원목. 끝에서 빠져나가는 중인 원목이 있으면 그것, 없으면 벨트 위 맨 앞 원목.
    /// 원목은 들어온 순서대로 같은 속도로 가므로 리스트 맨 앞이 가장 앞선 원목이다. 없으면 null.
    /// </summary>
    public LogItem PeekNextItem()
    {
        for (int i = 0; i < deactivatingItems.Count; i++)
        {
            if (deactivatingItems[i].item != null) return deactivatingItems[i].item;
        }
        for (int i = 0; i < activeItems.Count; i++)
        {
            if (activeItems[i].item != null) return activeItems[i].item;
        }
        return null;
    }

    /// <summary>
    /// 이 원목이 지금 속도대로 가면 벨트 끝(퇴출 시작)까지 몇 초 남았는지 어림한다. 가속 중이면 가속 구간까지 셈한다.
    /// 벨트 위에 없거나 벨트가 서 있으면(멈출 예정이면) false. 연출 시간을 벨트 길이·속도에 맞추는 데만 쓴다.
    /// </summary>
    public bool TryEstimateSecondsToExit(LogItem _item, out float _seconds)
    {
        _seconds = 0f;
        if (_item == null || path.Count == 0) return false;

        int index = -1;
        for (int i = 0; i < activeItems.Count; i++)
        {
            if (activeItems[i].item == _item) { index = i; break; }
        }
        if (index < 0) return false;

        // 남은 거리: 지금 위치 -> 다음 목표 -> ... -> 마지막 지점
        int target = Mathf.Clamp(activeItems[index].targetIndex, 0, path.Count - 1);
        Vector3 pos = _item.transform.position;
        float distance = Vector3.Distance(pos, path[target].Position);
        for (int i = target + 1; i < path.Count; i++)
        {
            distance += Vector3.Distance(path[i - 1].Position, path[i].Position);
        }

        // Update()와 같은 식: 벨트 시간이 globalSpeedMultiplier배로 흐른다. 실제 이동 = currentSpeed * mul,
        // currentSpeed는 초당 EffectiveAcceleration * mul만큼 목표에 다가가므로 실제 가속도는 EffectiveAcceleration * mul^2이다.
        float targetSpeed = isMoving ? EffectiveBeltSpeed : 0f;
        float mul = Mathf.Max(0.0001f, globalSpeedMultiplier);
        float v0 = currentSpeed * mul;
        float v1 = targetSpeed * mul;
        float a = Mathf.Max(0.0001f, EffectiveAcceleration * mul * mul);

        if (v1 <= 0.0001f) return false;

        if (v0 >= v1)
        {
            _seconds = distance / v1;
            return true;
        }

        float accelTime = (v1 - v0) / a;
        float accelDistance = (v0 + v1) * 0.5f * accelTime;
        if (distance <= accelDistance)
        {
            // d = v0 t + a t^2 / 2 를 t에 대해 푼다
            float disc = v0 * v0 + 2f * a * distance;
            _seconds = (-v0 + Mathf.Sqrt(Mathf.Max(0f, disc))) / a;
        }
        else
        {
            _seconds = accelTime + (distance - accelDistance) / v1;
        }

        return true;
    }

    public void StartBelt()
    {
        // 가공이 끝나 다시 출발하라는 신호(CuttingDone)는 벨트가 비어 있어도 커터 대기를 푼다.
        heldByCutter = false;

        if (activeItems.Count == 0)
            return;

        isMoving = true;
    }

    public void ShiftItems(Vector3 _offset)
    {
        for (int i = 0; i < activeItems.Count; i++)
        {
            if (activeItems[i].item != null)
            {
                activeItems[i].item.transform.position += _offset;
            }
        }

        if (deactivatingItems.Count > 0)
        {
            for (int i = 0; i < deactivatingItems.Count; i++)
            {
                DeactivatingItem dItem = deactivatingItems[i];
                if (dItem.item != null)
                {
                    dItem.item.transform.DOKill();

                    logItemData.itemType = dItem.item.itemType;
                    logItemData.sprite = dItem.item.sprite;
                    logItemData.color = dItem.item.color;
                    logItemData.logState = dItem.item.logState;
                    logItemData.treeType = dItem.item.treeType;

                    LogOutEvent?.Invoke(dItem.item, logItemData);

                    dItem.item.StopGemShiny();
                    dItem.item.gameObject.SetActive(false);
                }
            }
            deactivatingItems.Clear();
        }
    }

    public void PopulateSaveData(ref BeltSaveData _saveData)
    {
        _saveData.isMoving = isMoving;
        _saveData.activeItems.Clear();

        for (int i = 0; i < activeItems.Count; i++)
        {
            BeltItem item = activeItems[i];
            if (item.item == null) continue;

            BeltItemSaveData itemSaveData = new BeltItemSaveData();
            itemSaveData.targetIndex = item.targetIndex;
            itemSaveData.position = item.item.transform.position;

            itemSaveData.itemData = new ItemSaveData
            {
                itemType = item.item.itemType,
                treeType = item.item.treeType,
                logState = item.item.logState,
                durability = item.item.durability,
                color = item.item.color, // 컬러 저장
                bIsTimber = item.item.BIsTimber, // 가공 여부 저장
                processBundleCount = ItemSaveData.ToSavedBundleCount(item.item.ProcessBundleCount) // 동시 가공 묶음 수
            };

            _saveData.activeItems.Add(itemSaveData);
        }

        // 퇴출 연출 대기 중인 아이템도 저장 (이 구간에 걸린 아이템 유실 방지)
        if (_saveData.deactivatingItems == null)
            _saveData.deactivatingItems = new List<DeactivatingItemSaveData>(deactivatingItems.Count);
        else
            _saveData.deactivatingItems.Clear();

        for (int i = 0; i < deactivatingItems.Count; i++)
        {
            DeactivatingItem dItem = deactivatingItems[i];
            if (dItem.item == null) continue;

            DeactivatingItemSaveData dSaveData = new DeactivatingItemSaveData();
            dSaveData.position = dItem.item.transform.position;
            dSaveData.remainingTime = dItem.remainingTime;
            dSaveData.itemData = new ItemSaveData
            {
                itemType = dItem.item.itemType,
                treeType = dItem.item.treeType,
                logState = dItem.item.logState,
                durability = dItem.item.durability,
                color = dItem.item.color,
                bIsTimber = dItem.item.BIsTimber, // 가공 여부 저장
                processBundleCount = ItemSaveData.ToSavedBundleCount(dItem.item.ProcessBundleCount) // 동시 가공 묶음 수
            };

            _saveData.deactivatingItems.Add(dSaveData);
        }
    }

    public void LoadSaveData(BeltSaveData _data, LogItemPoolingManager _poolingManager)
    {
        activeItems.Clear();
        deactivatingItems.Clear();
        isMoving = _data.isMoving;
        heldByCutter = false; // 커터 투입 벨트는 LogProcessLine.LoadSaveData가 라인 바쁨 상태로 다시 맞춘다.
        supplyProgress = 0f;

        EnsurePath();

        if (_data.activeItems != null)
        {
            foreach (var itemData in _data.activeItems)
            {
                LogItemData data = new LogItemData
                {
                    itemType = itemData.itemData.itemType,
                    treeType = itemData.itemData.treeType,
                    logState = itemData.itemData.logState,
                    color = itemData.itemData.color // 컬러 복구
                };

                LogItem newItem = _poolingManager.GetLogItem(data);
                if (newItem != null)
                {
                    newItem.transform.position = itemData.position;
                    newItem.durability = itemData.itemData.durability;
                    if (itemData.itemData.ProcessBundleCount > 1) newItem.SetProcessBundleCount(itemData.itemData.ProcessBundleCount);
                    // targetIndex는 저장 당시 경로 기준이라 그대로 믿을 수 없다(경로 지점 수가 바뀐
                    // 세이브 호환). 저장된 위치에서 다음 목표를 다시 찾는다.
                    int targetIndex = ResolveTargetIndex(itemData.position);
                    ApplyBeltSortHeight(newItem, targetIndex);
                    newItem.UpdateSortingOrder();
                    activeItems.Add(new BeltItem(newItem, targetIndex));

                    // 가공이 끝난 제재목이면 외형을 되돌린다(스프라이트만 바뀌므로 별도 복원이 필요하다).
                    if (itemData.itemData.bIsTimber) newItem.SetTimberSprite();

                    newItem.PlayGemShiny();
                }
            }
        }

        // 퇴출 연출 대기 아이템 복원 - 남은 시간이 지나면 저장 당시와 동일하게 LogOutEvent를 발생시켜
        // 다음 단계(커터 투입 / 평가)로 이어진다.
        if (_data.deactivatingItems != null)
        {
            foreach (var dItemData in _data.deactivatingItems)
            {
                LogItemData data = new LogItemData
                {
                    itemType = dItemData.itemData.itemType,
                    treeType = dItemData.itemData.treeType,
                    logState = dItemData.itemData.logState,
                    color = dItemData.itemData.color
                };

                LogItem newItem = _poolingManager.GetLogItem(data);
                if (newItem != null)
                {
                    newItem.transform.position = dItemData.position;
                    newItem.durability = dItemData.itemData.durability;
                    if (dItemData.itemData.ProcessBundleCount > 1) newItem.SetProcessBundleCount(dItemData.itemData.ProcessBundleCount);
                    ApplyExitSortHeight(newItem);
                    newItem.UpdateSortingOrder();
                    deactivatingItems.Add(new DeactivatingItem(newItem, dItemData.remainingTime));

                    if (dItemData.itemData.bIsTimber) newItem.SetTimberSprite();

                    newItem.PlayGemShiny();
                }
            }
        }

        if (isMoving)
        {
            StartBelt();
            currentSpeed = EffectiveBeltSpeed;
        }
        else
        {
            currentSpeed = 0f;
        }

        // 복원한 속도를 벨트 애니메이터에 즉시 반영한다. 이게 빠지면 Initialize()에서 설정한
        // 정지(0) 상태가 그대로 남아, 원목은 저장된 속도로 움직이는데 벨트만 멈춰 있는 상태가 된다.
        SetBeltsAnimationSpeed(currentSpeed);
    }

#if UNITY_EDITOR
    // 원목이 실제로 지나갈 경로를 씬 뷰에 그려서, beltSurfaceOffset이 벨트 상판 중심과 맞는지
    // 눈으로 바로 확인할 수 있게 한다.
    private void OnDrawGizmosSelected()
    {
        if (belts == null || checkPoints == null) return;

        Vector3 surfaceOffset = new Vector3(beltSurfaceOffset.x, beltSurfaceOffset.y, 0f);

        Vector3 prev = Vector3.zero;
        bool hasPrev = false;

        Gizmos.color = Color.cyan;
        for (int i = 0; i < belts.Count; ++i)
        {
            if (belts[i] == null) continue;

            Vector3 p = belts[i].transform.position + surfaceOffset;
            Gizmos.DrawWireSphere(p, 0.04f);
            if (hasPrev) Gizmos.DrawLine(prev, p);
            prev = p;
            hasPrev = true;
        }

        if (hasPrev && checkPoints.Count > 0 && checkPoints[checkPoints.Count - 1] != null)
        {
            Transform exitCheckPoint = checkPoints[checkPoints.Count - 1];
            Vector3 exit = exitCheckPoint.position;

            if (snapExitToBeltAxis)
            {
                Vector3 raw = exit - prev;
                raw.z = 0f;
                if (raw.sqrMagnitude > Mathf.Epsilon) exit = prev + SnapToBeltAxis(raw) * raw.magnitude;

                // 보정 전 위치도 같이 보여줘야 얼마나 틀어져 있었는지 바로 보인다.
                Gizmos.color = Color.gray;
                Gizmos.DrawLine(exitCheckPoint.position, exit);
            }

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(exit, 0.04f);
            Gizmos.DrawLine(prev, exit);

            // 커터/평가기로 빨려들어가는 방향 (LogOut의 슬라이드 연출과 같은 방향)
            Vector3 slideDir = (exit - prev).normalized;
            Gizmos.DrawLine(exit, exit + slideDir * 0.3f);
        }
    }
#endif
}
