using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 엔딩 크레딧 동안 오솔길을 달리는 오프로드 차량. 본편 차량의 차체·내부·바퀴·그림자 그림과 바퀴 애니메이터를 쓰고,
/// 소풍 바구니를 실은 짐칸 그림을 더했다.
///
/// 위치와 속도는 EndingDirector가 정하고, 이 컴포넌트는 차체의 손맛만 맡는다.
///   주행: 본편 TravelSequence처럼 차체에 매 프레임 잔떨림(shakeIntensity)을 주고, 바퀴가 속도에 맞춰 돈다.
///         (늘 있는 위아래 출렁임·스쿼시는 차가 떠 보이고 시동 임팩트처럼 보여 넣지 않는다.)
///   덜컹: 불규칙한 간격으로 가끔 길의 턱을 밟는다. 바퀴째 1픽셀 튀었다 내려앉고(덜컹), 그 뒤 차체만 바퀴 위에서
///         눌렸다 되튀며 잦아든다(쇼바). 짐칸 바구니는 차체보다 조금 늦게 따라 출렁인다. 가끔 앞뒤 바퀴가 차례로 밟는다.
///         움직임은 픽셀 단위로 끊어 그림이 번지지 않게 한다. 그림자는 그대로라 차가 떠 보이지 않는다.
///         뒷바퀴 쪽에서 작은 흙먼지(본편 발걸음 먼지 Dust)가 퐁퐁 나온다.
///   출발(Launch): 크레딧이 끝나고 화면 밖으로 가속할 때. 앞으로 늘어났다 돌아오며 본편 시동 이펙트(StartUp)가 터지고,
///         그 뒤로는 본편 주행처럼 출발 이펙트(Go)가 일정 간격으로 계속 난다.
///         이미 달리던 차라 크랭킹이 든 본편 시동 소리(OffroadNonEdit) 대신 공회전 루프를 틀고 본편 주행 피치까지 올린다.
///   주차(Park): 소풍 장면. 바퀴와 흔들림이 멈춘다.
///   스테이지 모습(SetStageLook): 본편 OffroadVehicleObj.ChangeSprite처럼 3·4스테이지에서는 그 스테이지 차체·바퀴 그림으로 바꾼다.
///         바퀴는 그 스테이지 바퀴 시트로 만든 클립(Wheel_Loop와 같은 박자)으로 바꿔 끼워 원래처럼 돌게 한다.
///         달리는 중 바뀔 때(BeginStageLook)는 새 나무처럼 물결 빛 색으로 은은하게 빛나고, 가장 밝을 때 그림을 바꾸며 한 번 덜컹한다.
/// 움직임은 차체(Flip)에만 주고 그림자는 그대로 두어 차가 땅에 붙어 보이게 한다.
/// 정렬은 본편 CustomSortable과 같은 규칙(-y × 100)으로 매 프레임 맞춘다.
/// </summary>
public class EndingOffroadVisual : MonoBehaviour
{
    [SerializeField] private Transform flipRoot;
    [SerializeField] private Animator wheelAnimator;
    [SerializeField] private SortingGroup sortingGroup;
    [SerializeField] private VFXComponent vfxComponent;
    [Tooltip("바퀴 애니메이션 속도 = 차량 속도 × 이 값(본편은 0.2).")]
    [SerializeField] private float wheelSpeedPerUnit = 0.2f;
    [Tooltip("오솔길을 달리는 동안(퇴장 가속 전)만 바퀴 회전에 곱하는 값. 퇴장 가속 때는 곱하지 않는다.")]
    [SerializeField] private float pathWheelSpeedMultiplier = 1.4f;

    [Header("소풍 바구니 (비어 있으면 본편 상자 그림)")]
    [SerializeField] private SpriteRenderer carriedContainerRenderer;
    [SerializeField] private Sprite picnicBasketCarriedSprite;
    [Tooltip("바구니를 내려놓은 뒤 보이는 빈 짐칸(본편 BoxUnCarry). 없으면 짐칸 그림만 숨긴다.")]
    [SerializeField] private SpriteRenderer emptyRackRenderer;

    [Header("스테이지별 차 그림 (본편 OffroadVehicleObj.ChangeSprite)")]
    [SerializeField] private SpriteRenderer baseRenderer;
    [Tooltip("스테이지 순서(0부터)별 차체 그림. 비어 있으면 원래 그림(본편도 1·2스테이지는 원래 그림).")]
    [SerializeField] private Sprite[] stageBaseSprites;
    [Tooltip("스테이지 순서(0부터)별 바퀴 애니메이션 클립. 비어 있으면 원래 바퀴 애니메이션(Wheel_Loop).")]
    [SerializeField] private AnimationClip[] stageWheelClips;
    [Tooltip("스테이지가 바뀔 때 빛나는 세기 최대값(새 나무 빛과 같은 결).")]
    [SerializeField, Range(0f, 1f)] private float stageGlowPeak = 0.55f;
    [Tooltip("빛났다 사그라드는 시간(초). 가장 밝은 때(앞 12%)에 그림을 바꾼다.")]
    [SerializeField] private float stageGlowSeconds = 0.7f;

    [Header("주행 떨림")]
    [Tooltip("달리는 동안 매 프레임 잔떨림(월드). 본편 OffRoadVehicle.prefab의 shakeIntensity와 같은 값.")]
    [SerializeField] private float driveShake = 0.008f;

    [Header("덜컹·쇼바 (불규칙, 가끔)")]
    [Tooltip("바퀴 위에서 출렁이는 차체 그림(차체·내부). 바퀴는 넣지 않는다.")]
    [SerializeField] private Transform[] suspensionBodyParts;
    [Tooltip("차체보다 조금 늦게 출렁이는 짐(바구니).")]
    [SerializeField] private Transform suspensionCargo;
    [SerializeField] private float bumpIntervalMin = 1.4f;
    [SerializeField] private float bumpIntervalMax = 4.2f;
    [Tooltip("한 번 밟을 때 뒷바퀴도 이어서 밟을 확률과 간격(초).")]
    [SerializeField, Range(0f, 1f)] private float doubleBumpChance = 0.4f;
    [SerializeField] private float doubleBumpGap = 0.17f;
    [Tooltip("바퀴째 튀는 높이(픽셀)와 시간.")]
    [SerializeField] private float bumpHopPixels = 1f;
    [SerializeField] private float bumpHopSeconds = 0.08f;
    [Tooltip("차체가 눌리는 깊이(픽셀) 범위. 밟을 때마다 이 안에서 고른다.")]
    [SerializeField] private Vector2 bumpSquashPixels = new Vector2(1.5f, 2.6f);
    [Tooltip("쇼바 출렁임 한 번(눌림→되튐)의 길이(초)와 잦아드는 시간(초).")]
    [SerializeField] private float suspensionPeriod = 0.26f;
    [SerializeField] private float suspensionDecay = 0.2f;
    [SerializeField] private float suspensionSeconds = 0.6f;
    [SerializeField] private float cargoLagSeconds = 0.05f;
    [SerializeField] private float cargoAmplitudeScale = 1.35f;

    [Header("흙먼지 (본편 발걸음 먼지)")]
    [SerializeField] private string dustTag = "Dust";
    [SerializeField] private Transform[] dustPoints;
    [SerializeField] private float dustIntervalMin = 0.18f;
    [SerializeField] private float dustIntervalMax = 0.42f;

    [Header("출발")]
    [SerializeField] private Transform startUpEffectPoint;
    [SerializeField] private Transform goEffectPoint;
    [Tooltip("출발 뒤 Go 이펙트를 다시 내는 간격(초). 본편 OffroadVehicleObj.goEffectInterval과 같은 값.")]
    [SerializeField] private float goEffectInterval = 0.2f;
    [SerializeField] private float launchStretch = 0.22f;
    [SerializeField] private float launchStretchSeconds = 0.2f;
    [Tooltip("출발 엔진 소리를 이 피치까지 올린다(본편 OffroadVehicleObj.engineRunPitchTarget과 같은 값).")]
    [SerializeField] private float launchEnginePitch = 1.4f;
    [SerializeField] private float launchEngineRampSeconds = 1f;
    [Tooltip("공회전 루프의 기본 볼륨(0.06)이 본편 시동 소리(0.09)보다 작아 그만큼 키운다.")]
    [SerializeField] private float launchEngineVolume = 1.5f;

    private enum EState
    {
        Drive,
        Park,
    }

    private EState state = EState.Drive;
    private Vector3 basePosition;
    private float speed;
    private float launchTime = -100f;
    private bool bLaunched;
    private float nextGoEffectTime;
    private AudioHandle engineHandle = AudioHandle.Invalid;
    private float nextDustTime;
    private int dustIndex;
    private ParticleSystem.MinMaxGradient effectColor = new ParticleSystem.MinMaxGradient(Color.white);
    private SpriteRenderer[] bodyRenderers;

    private const float PixelUnit = 1f / 32f;
    private const int MaxBumps = 2;
    private readonly float[] bumpStartTimes = { -100f, -100f };
    private readonly float[] bumpAmplitudes = new float[MaxBumps];
    private float nextBumpTime;
    private Vector3[] suspensionBaseLocals;
    private Vector3 cargoBaseLocal;
    private Sprite originalBaseSprite;
    private int stageLook;
    private AnimatorOverrideController wheelOverride;
    private AnimationClip baseWheelClip;
    private const float StageGlowPeakTime = 0.12f;
    private static readonly int FlashAmountID = Shader.PropertyToID("_FlashAmount");
    private static readonly int FlashColorID = Shader.PropertyToID("_FlashColor");
    private MaterialPropertyBlock glowBlock;
    private AnimationCurve stageGlowCurve;
    private int pendingStage = -1;
    private float stageChangeStart;
    private Color stageGlowColor = Color.white;
    private bool bStageSwapped;

    /// <summary>차체 그림(그림자 제외)이 차지하는 월드 영역. 앞쪽 나무가 차를 가리는지 볼 때 쓴다.</summary>
    public Bounds BodyBounds
    {
        get
        {
            Bounds bounds = new Bounds(transform.position, Vector3.zero);
            bool bAny = false;
            if (null == bodyRenderers) return bounds;

            for (int i = 0; i < bodyRenderers.Length; i++)
            {
                SpriteRenderer sr = bodyRenderers[i];
                if (null == sr || false == sr.enabled || null == sr.sprite || false == sr.gameObject.activeInHierarchy) continue;

                if (bAny) bounds.Encapsulate(sr.bounds);
                else bounds = sr.bounds;
                bAny = true;
            }

            return bounds;
        }
    }

    private void Awake()
    {
        if (null != flipRoot) bodyRenderers = flipRoot.GetComponentsInChildren<SpriteRenderer>(true);

        if (null != carriedContainerRenderer && null != picnicBasketCarriedSprite)
        {
            carriedContainerRenderer.sprite = picnicBasketCarriedSprite;
        }

        basePosition = transform.position;
        nextDustTime = Time.time + Random.Range(dustIntervalMin, dustIntervalMax);
        nextBumpTime = Time.time + Random.Range(bumpIntervalMin, bumpIntervalMax);

        if (null != suspensionBodyParts)
        {
            suspensionBaseLocals = new Vector3[suspensionBodyParts.Length];
            for (int i = 0; i < suspensionBodyParts.Length; i++)
            {
                if (null != suspensionBodyParts[i]) suspensionBaseLocals[i] = suspensionBodyParts[i].localPosition;
            }
        }
        if (null != suspensionCargo) cargoBaseLocal = suspensionCargo.localPosition;
        if (null != baseRenderer) originalBaseSprite = baseRenderer.sprite;
    }

    /// <summary>
    /// _stage 스테이지(0부터) 차 모습으로 바꾼다. 그 스테이지 그림이 없으면 원래 그림으로 돌아간다.
    /// EndingDirector가 차 자리를 지난 전환 물결에 맞춰 부른다.
    /// </summary>
    public void SetStageLook(int _stage)
    {
        // 연출 없이 바로 바꿀 때(시작·소풍)는 진행 중인 바뀜 연출을 끝낸다.
        if (pendingStage >= 0)
        {
            pendingStage = -1;
            SetGlow(0f);
        }
        ApplyStageLook(_stage);
    }

    /// <summary>
    /// 달리는 중 _stage 스테이지 모습으로 바뀐다: 물결 빛 색(_glow)으로 은은하게 빛나고, 가장 밝을 때 그림을 바꾸며 한 번 덜컹한다.
    /// 이미 그 모습이거나 그 모습으로 바뀌는 중이면 아무것도 하지 않는다.
    /// </summary>
    public void BeginStageLook(int _stage, Color _glow)
    {
        if (pendingStage >= 0 ? _stage == pendingStage : _stage == stageLook) return;

        if (stageGlowSeconds <= 0f)
        {
            SetStageLook(_stage);
            return;
        }

        if (null == stageGlowCurve)
        {
            stageGlowCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(StageGlowPeakTime, 1f), new Keyframe(1f, 0f));
        }

        pendingStage = _stage;
        stageChangeStart = Time.time;
        stageGlowColor = _glow;
        bStageSwapped = false;
    }

    private void UpdateStageChange()
    {
        if (pendingStage < 0) return;

        float t = (Time.time - stageChangeStart) / Mathf.Max(0.01f, stageGlowSeconds);
        if (false == bStageSwapped && t >= StageGlowPeakTime)
        {
            bStageSwapped = true;
            ApplyStageLook(pendingStage);
            if (EState.Drive == state && speed > 0.01f) StartBump(0, Time.time);
        }

        if (t >= 1f)
        {
            pendingStage = -1;
            SetGlow(0f);
            return;
        }

        SetGlow(Mathf.Clamp01(stageGlowCurve.Evaluate(t)) * Mathf.Clamp01(stageGlowPeak));
    }

    // 차체 그림(빛남 속성이 있는 재질만, 그림자 제외)에 빛남 세기를 넣는다. 다른 속성은 그대로 두려고 읽어서 고쳐 넣는다.
    private void SetGlow(float _amount)
    {
        if (null == bodyRenderers) return;
        if (null == glowBlock) glowBlock = new MaterialPropertyBlock();

        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            SpriteRenderer sr = bodyRenderers[i];
            if (null == sr || null == sr.sharedMaterial || false == sr.sharedMaterial.HasProperty(FlashAmountID)) continue;

            sr.GetPropertyBlock(glowBlock);
            glowBlock.SetFloat(FlashAmountID, _amount);
            glowBlock.SetColor(FlashColorID, stageGlowColor);
            sr.SetPropertyBlock(glowBlock);
        }
    }

    private void ApplyStageLook(int _stage)
    {
        if (_stage == stageLook) return;
        stageLook = _stage;

        Sprite stageBase = GetStageItem(stageBaseSprites, _stage);
        if (null != baseRenderer) baseRenderer.sprite = null != stageBase ? stageBase : originalBaseSprite;

        SetWheelClip(GetStageItem(stageWheelClips, _stage));
    }

    // 바퀴 컨트롤러의 하나뿐인 클립(Wheel_Loop)을 _clip으로 바꿔 끼운다(null이면 원래 클립).
    // 도는 위치(정규화 시간)는 이어 가고, 바로 평가해 이번 프레임부터 새 바퀴 그림이 나오게 한다.
    private void SetWheelClip(AnimationClip _clip)
    {
        if (null == wheelAnimator) return;

        if (null == wheelOverride)
        {
            if (null == _clip) return;

            RuntimeAnimatorController controller = wheelAnimator.runtimeAnimatorController;
            if (null == controller || 0 == controller.animationClips.Length) return;

            baseWheelClip = controller.animationClips[0];
            wheelOverride = new AnimatorOverrideController(controller);
        }

        AnimationClip target = null != _clip ? _clip : baseWheelClip;
        if (wheelAnimator.runtimeAnimatorController == wheelOverride && wheelOverride[baseWheelClip] == target) return;

        bool bActive = wheelAnimator.isActiveAndEnabled && wheelAnimator.isInitialized;
        AnimatorStateInfo stateInfo = bActive ? wheelAnimator.GetCurrentAnimatorStateInfo(0) : default;

        wheelOverride[baseWheelClip] = target;
        if (wheelAnimator.runtimeAnimatorController != wheelOverride) wheelAnimator.runtimeAnimatorController = wheelOverride;

        if (bActive)
        {
            wheelAnimator.Play(stateInfo.fullPathHash, 0, Mathf.Repeat(stateInfo.normalizedTime, 1f));
            wheelAnimator.Update(0f);
        }
    }

    private static T GetStageItem<T>(T[] _items, int _stage) where T : UnityEngine.Object
    {
        return null != _items && _stage >= 0 && _stage < _items.Length ? _items[_stage] : null;
    }

    /// <summary>EndingDirector가 정한 이번 프레임의 위치(차체 기준점)와 속도. 손맛 오프셋은 이 위치 위에 얹는다.</summary>
    public void SetPose(Vector3 _position, float _speed)
    {
        basePosition = _position;
        speed = Mathf.Max(0f, _speed);
        state = EState.Drive;
        ApplyPose();
    }

    /// <summary>화면 밖으로 가속하기 시작한다. 본편 출발과 같은 시동·출발 이펙트가 난다.</summary>
    public void Launch()
    {
        launchTime = Time.time;
        bLaunched = true;
        nextGoEffectTime = Time.time + goEffectInterval;
        PlayEffect("StartUp", startUpEffectPoint);
        PlayEffect("Go", goEffectPoint);

        StopEngine(0f);
        engineHandle = Sound.PlayTracked(SoundID.OffroadNonEditLoop, basePosition, launchEngineVolume);
        Sound.RampTrackedPitch(engineHandle, launchEnginePitch, launchEngineRampSeconds);
    }

    /// <summary>출발 엔진 소리를 끈다. 화면이 검게 덮이는 시간에 맞춰 줄인다.</summary>
    public void StopEngine(float _fadeSeconds)
    {
        if (false == engineHandle.IsValid) return;

        if (_fadeSeconds > 0f) Sound.StopTrackedWithFadeOut(engineHandle, _fadeSeconds);
        else Sound.StopTracked(engineHandle);
        engineHandle = AudioHandle.Invalid;
    }

    /// <summary>짐칸에 바구니를 실었는지. 소풍 장면에서는 바구니를 돗자리 옆에 내려놓는다.</summary>
    public void SetCarrying(bool _bCarrying)
    {
        if (null != carriedContainerRenderer) carriedContainerRenderer.enabled = _bCarrying;
        if (null != emptyRackRenderer) emptyRackRenderer.enabled = false == _bCarrying;
    }

    /// <summary>소풍 장면에 세워 둔다. 바퀴·흔들림·먼지가 멈춘다.</summary>
    public void Park(Vector3 _position)
    {
        state = EState.Park;
        bLaunched = false;
        StopEngine(0f);
        basePosition = _position;
        speed = 0f;
        ApplyPose();
    }

    private void Update()
    {
        if (engineHandle.IsValid) Sound.UpdateTrackedPosition(engineHandle, basePosition);

        if (EState.Drive != state || speed <= 0.01f) return;

        float now = Time.time;
        if (now >= nextDustTime)
        {
            nextDustTime = now + Random.Range(dustIntervalMin, dustIntervalMax);
            SpawnDust();
        }

        if (now >= nextBumpTime)
        {
            nextBumpTime = now + Random.Range(bumpIntervalMin, bumpIntervalMax);
            StartBump(0, now);
            if (Random.value < doubleBumpChance) StartBump(1, now + doubleBumpGap);
        }

        // 본편 TravelSequence처럼 달리는 동안 Go 이펙트를 일정 간격으로 낸다.
        if (bLaunched && now >= nextGoEffectTime)
        {
            nextGoEffectTime = now + Mathf.Max(0.02f, goEffectInterval);
            PlayEffect("Go", goEffectPoint);
        }
    }

    private void LateUpdate()
    {
        UpdateStageChange();
        ApplyPose();
    }

    private void ApplyPose()
    {
        float now = Time.time;
        Vector2 scale = Vector2.one;
        Vector3 bodyOffset = Vector3.zero;
        float suspension = 0f;
        float cargo = 0f;

        if (EState.Drive == state)
        {
            // 본편 TravelSequence의 ApplyShake와 같은 매 프레임 잔떨림. 달리지 않으면(속도 0) 떨지 않는다.
            if (speed > 0.01f)
            {
                bodyOffset += new Vector3(Random.Range(-driveShake, driveShake), Random.Range(-driveShake, driveShake), 0f);
            }

            // 덜컹: 바퀴째 짧게 튀고, 차체·짐은 바퀴 위에서 눌렸다 되튄다.
            if (speed > 0.01f)
            {
                bodyOffset.y += SnapPixel(GetBumpHop(now));
                suspension = SnapPixel(GetSuspension(now, 0f, 1f));
                cargo = SnapPixel(GetSuspension(now, cargoLagSeconds, cargoAmplitudeScale));
            }

            // 출발: 앞으로 늘어났다가 스프링처럼 돌아온다.
            float launch = Mathf.Clamp01((now - launchTime) / Mathf.Max(0.01f, launchStretchSeconds));
            if (launch < 1f)
            {
                float k = Mathf.Sin(launch * Mathf.PI) * (1f - launch * 0.5f);
                scale += new Vector2(launchStretch, -launchStretch * 0.6f) * k;
            }
        }

        if (null != wheelAnimator)
        {
            float wheelScale = bLaunched ? 1f : pathWheelSpeedMultiplier;
            wheelAnimator.speed = speed * wheelSpeedPerUnit * wheelScale;
        }

        transform.position = basePosition;

        if (null != flipRoot)
        {
            flipRoot.localScale = new Vector3(Mathf.Max(0.1f, scale.x), Mathf.Max(0.1f, scale.y), 1f);
            flipRoot.localPosition = bodyOffset;
        }

        ApplySuspension(suspension, cargo);

        if (null != sortingGroup) sortingGroup.sortingOrder = -Mathf.RoundToInt(basePosition.y * 100f);
    }

    private void StartBump(int _index, float _startTime)
    {
        bumpStartTimes[_index] = _startTime;
        float squash = Random.Range(bumpSquashPixels.x, bumpSquashPixels.y);
        // 뒷바퀴는 앞바퀴보다 조금 약하게 밟는다.
        bumpAmplitudes[_index] = (0 == _index ? squash : squash * 0.7f) * PixelUnit;
    }

    // 바퀴째 튀는 높이: 짧은 삼각 펄스(위로 bumpHopPixels까지 올라갔다 내려온다).
    private float GetBumpHop(float _now)
    {
        float hop = 0f;
        for (int i = 0; i < MaxBumps; i++)
        {
            float t = _now - bumpStartTimes[i];
            if (t < 0f || t >= bumpHopSeconds) continue;

            float k = 1f - Mathf.Abs(t / Mathf.Max(0.001f, bumpHopSeconds) * 2f - 1f);
            hop = Mathf.Max(hop, k * bumpHopPixels * PixelUnit * (0 == i ? 1f : 0.7f));
        }
        return hop;
    }

    // 쇼바: 바퀴가 튄 직후부터 차체가 아래로 눌렸다가 위로 되튀며 잦아든다(감쇠 사인, 처음은 아래로).
    private float GetSuspension(float _now, float _lag, float _scale)
    {
        float y = 0f;
        float omega = Mathf.PI * 2f / Mathf.Max(0.01f, suspensionPeriod);
        for (int i = 0; i < MaxBumps; i++)
        {
            float t = _now - bumpStartTimes[i] - bumpHopSeconds * 0.5f - _lag;
            if (t < 0f || t >= suspensionSeconds) continue;

            y += -Mathf.Sin(omega * t) * Mathf.Exp(-t / Mathf.Max(0.01f, suspensionDecay)) * bumpAmplitudes[i] * _scale;
        }
        return y;
    }

    private static float SnapPixel(float _value)
    {
        return Mathf.Round(_value / PixelUnit) * PixelUnit;
    }

    private void ApplySuspension(float _body, float _cargo)
    {
        if (null != suspensionBodyParts && null != suspensionBaseLocals)
        {
            for (int i = 0; i < suspensionBodyParts.Length; i++)
            {
                if (null == suspensionBodyParts[i]) continue;
                suspensionBodyParts[i].localPosition = suspensionBaseLocals[i] + new Vector3(0f, _body, 0f);
            }
        }

        if (null != suspensionCargo) suspensionCargo.localPosition = cargoBaseLocal + new Vector3(0f, _cargo, 0f);
    }

    private void SpawnDust()
    {
        if (null == dustPoints || 0 == dustPoints.Length) return;

        dustIndex = (dustIndex + 1) % dustPoints.Length;
        PlayEffect(dustTag, dustPoints[dustIndex]);
    }

    // 본편 OffroadPlayEffect와 같은 설정(흰색 시작색, Objects 레이어, 차체 정렬 순서).
    private void PlayEffect(string _tag, Transform _point)
    {
        if (null == vfxComponent || null == _point) return;

        VFXPlaySettings settings = new VFXPlaySettings(_tag, _point.position, _point.rotation, effectColor);
        settings.OverrideSorting = true;
        settings.SortingLayerName = "Objects";
        settings.SortingOrder = -Mathf.RoundToInt(_point.position.y * 100f);
        vfxComponent.Play(settings);
    }

    private void OnDestroy()
    {
        StopEngine(0f);

        // 실행 중에 만든 바퀴 오버라이드 컨트롤러는 씬과 함께 지워지지 않으니 직접 지운다.
        if (null != wheelOverride)
        {
            Destroy(wheelOverride);
            wheelOverride = null;
        }
    }
}
