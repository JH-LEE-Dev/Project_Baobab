using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using DG.Tweening;

/// <summary>
/// 같은 GameObject의 Volume에 옵션 슬라이더(색수차·명도·채도·블룸) 값을 반영합니다.
///
/// 카메라는 씬마다 파괴·재생성되므로, 프로필 원본(sharedProfile)을 직접 고치면 에디터에서
/// 값이 영구히 남을 위험이 있다. 그래서 Volume.profile(최초 접근 시 컴포넌트 단위로 복제본을
/// 만들어주는 프로퍼티)을 통해서만 건드린다.
///
/// 주의: VolumeProfile은 ScriptableObject라 Instantiate(sharedProfile)로 직접 복제하면
/// 프로필 오브젝트만 새로 생기고 그 안의 ColorAdjustments 등 컴포넌트는 원본과 같은 참조를
/// 그대로 공유한다(Unity가 하위 컴포넌트까지 깊은 복사를 해주지 않음). 그 상태로 값을 바꾸면
/// 에디터에서는 Play 모드를 꺼도 되돌아가지 않아 원본 프로필 에셋이 영구히 오염된다.
/// Volume.profile 게터는 각 컴포넌트를 개별적으로 Instantiate해 진짜 복제본을 만들어주므로
/// 반드시 이쪽을 써야 한다.
///
/// 명도·채도 슬라이더는 100%가 "원래 아트 설정 그대로"이고 0%로 갈수록 효과가 옅어지도록
/// 상시 적용된다(SettingsData.CreateDefault의 기본값이 전부 SLIDER_MAX인 것과 같은 맥락).
/// 프로필에 이미 아트 디렉팅된 기준값(ColorAdjustments)이 있으므로, 그 값을 Awake 시점에
/// 읽어 100% 지점으로 삼고 0%는 각각 최소 노출/무채색 쪽으로 보간한다.
///
/// 색수차는 성격이 달라서 상시 적용하지 않는다. 화면에 항상 걸려있는 효과가 아니라
/// 피로도(스태미나) 경고 연출 전용이며 두 부분으로 나뉜다:
///   1) UpdateLowStaminaChromaticAberration(비율) - 피로도가 임계 비율(기본 20%) 밑으로 내려간
///      만큼 세기가 연속적으로(비율의 함수로) 올라간다. 매 프레임 현재 비율을 그대로 넘기면 되며,
///      임계 비율 경계에서 값이 튀지 않도록 설계되어 있다(그 경계에서 목표값 자체가 정확히 0).
///   2) PlayDeathChromaticAberrationPulse() - 사망 순간 목표값과 무관하게 한 번 강하게 튀었다가
///      다시 0으로 원복하는 별도 연출이며, 재생 중에는 1)의 매 프레임 갱신을 무시한다.
///   3) PlayQuakeChromaticAberrationPulse() - 지진이 시작되는 순간 짧게 튀는 연출. 1)의 세기 위에 더해지고
///      (1)은 자기 몫만 따로 따라간다), 사망 펄스가 시작되면 바로 끝난다.
/// 슬라이더 값은 두 경우 모두 "세기"만 조절한다(0%면 아무것도 보이지 않는다).
///
/// 블룸 슬라이더는 명도·채도처럼 상시 적용된다. 프로필에 설정된 블룸 세기를 Awake에서 읽어 100%로 삼고,
/// 0%는 그 세기의 minBloomScale배(기본 0.5 = 50% 감소)이고 그 사이는 직선으로 잇는다. 0%여도 블룸이 꺼지지는 않는다.
/// 이펙트들은 각자 HDR 색으로 빛나고 이 블룸 하나가 그 빛을 번지게 하므로, 이 세기 하나로 모든 이펙트의 빛 번짐이 함께 조절된다.
/// </summary>
[RequireComponent(typeof(Volume))]
public class PostProcessSettingsApplier : MonoBehaviour
{
    /// <summary>
    /// 씬에 하나만 존재하는 카메라(Global Post Process Volume)에 붙어 씬마다 새로 만들어지므로,
    /// CameraMoveController와 같은 방식으로 Character 등 외부에서
    /// Instance?.UpdateLowStaminaChromaticAberration(...) 형태로 접근한다.
    /// </summary>
    public static PostProcessSettingsApplier Instance { get; private set; }

    [Tooltip("피로도 비율이 이 값 이하로 내려가면 색수차가 나타나기 시작한다(0.2 = 20%). 이 값 자체에서는 세기가 정확히 0이라 경계에서 값이 튀지 않는다")]
    [SerializeField, Range(0.01f, 1f)] private float lowStaminaThresholdRatio = 0.2f;

    [Tooltip("피로도가 0%(완전 고갈)일 때의 색수차 세기(강조 세기 100% 기준). 임계 비율에서 0, 0%에서 이 값까지 비율에 비례해 연속적으로 올라간다")]
    [SerializeField] private float lowStaminaMaxIntensity = 0.3f;

    [Tooltip("색수차 세기가 목표치를 따라가는 속도(초당 intensity 변화량). 클수록 즉각적이고 작을수록 느긋하게 뒤따라간다 - 스태미나가 한 프레임에 크게 깎이는 경우(피격 등) 값이 순간 점프하지 않도록 완충하는 용도")]
    [SerializeField] private float lowStaminaSmoothSpeed = 1.5f;

    [Tooltip("사망 순간 재생되는 펄스의 최고조 intensity(강조 세기 100% 기준). 저피로도 최대 세기보다 확실히 강하게 잡아야 '꽤 강한' 임팩트가 산다")]
    [SerializeField] private float deathPulsePeakIntensity = 0.7f;

    [Tooltip("사망 펄스가 최고조까지 올라가는 시간(초) - 짧고 강하게")]
    [SerializeField] private float deathPulseFadeInDuration = 0.12f;

    [Tooltip("사망 펄스가 최고조에서 0으로 원복되는 시간(초)")]
    [SerializeField] private float deathPulseFadeOutDuration = 0.5f;

    [Tooltip("지진 시작 펄스의 최고조 intensity(강조 세기 100% 기준). 저피로도 세기 위에 더해진다")]
    [SerializeField] private float quakePulsePeakIntensity = 0.5f;

    [Tooltip("지진 펄스가 최고조까지 올라가는 시간(초)")]
    [SerializeField] private float quakePulseFadeInDuration = 0.06f;

    [Tooltip("지진 펄스가 최고조에서 0으로 원복되는 시간(초)")]
    [SerializeField] private float quakePulseFadeOutDuration = 0.45f;

    [Tooltip("명도 슬라이더 0%일 때의 노출(EV). 100%는 프로필에 설정된 원래 노출값을 그대로 쓴다")]
    [SerializeField] private float minPostExposure = -2f;

    [Tooltip("채도 슬라이더 0%일 때의 saturation 값. 100%는 프로필에 설정된 원래 채도값을 그대로 쓴다")]
    [SerializeField] private float minSaturation = -100f;

    [Tooltip("블룸 슬라이더 0%일 때 프로필 블룸 세기에 곱하는 배율(0.5 = 50% 감소). 100%는 프로필에 설정된 원래 세기를 그대로 쓰고, 그 사이는 직선으로 이어진다")]
    [SerializeField, Range(0f, 1f)] private float minBloomScale = 0.5f;

    private Volume volume;
    private ChromaticAberration chromaticAberration;
    private ColorAdjustments colorAdjustments;
    private Bloom bloom;

    private float baseExposure;
    private float baseSaturation;
    // 프로필에 설정된 블룸 세기(블룸 슬라이더 100% 지점).
    private float baseBloomIntensity;

    // 색수차 옵션 슬라이더 값(0~1). 최고조 세기를 스케일하는 용도로만 쓰인다.
    private float chromaticAberrationStrength;

    // 사망 펄스 재생 중에는 매 프레임 저피로도 갱신이 그 연출을 덮어쓰지 않도록 막는다.
    private bool isDeathPulsePlaying;
    private Tween chromaticAberrationTween;

    // 저피로도 몫(1)과 지진 펄스 몫(3). 실제 세기는 둘의 합이다. 지진 펄스가 없으면(0) 실제 세기 = 저피로도 몫이라 예전과 같다.
    // 지진 펄스는 옵션 비율을 곱하기 전 값으로 두고 쓸 때 곱한다(QuakePulseValue) - 펄스 도중 옵션을 바꿔도(0%면 사라진다) 바로 따른다.
    private float lowStaminaIntensity;
    private float quakePulseIntensity;
    private Tween quakePulseTween;

    // 지진 "쾅" 섬광(PlayQuakeFlash). 명도 슬라이더가 정한 노출(sliderExposure) 위에 섬광 몫을 더하고, 색 필터를 잠깐 주황으로 물들인다.
    // 섬광이 없으면(quakeFlashT = 0) 노출 = 슬라이더 값, 색 필터 = 프로필 원래 값이라 예전과 같다.
    private float sliderExposure;
    private Color baseColorFilter = Color.white;
    private bool bBaseColorFilterOverride;
    private float quakeFlashT;
    private float quakeFlashExposure;
    private Color quakeFlashTint = Color.white;
    private Tween quakeFlashTween;
    // 지진 전조 어두워짐(PlayQuakeDarken). 노출에서 quakeDarkExposure × quakeDarkT를 뺀다. 섬광이 시작되면 바로 0으로 돌린다.
    private float quakeDarkT;
    private float quakeDarkExposure;
    private Tween quakeDarkTween;

    // 명도 슬라이더 노출 + 지진 섬광 몫 - 지진 전조 몫.
    private float QuakeExposure => sliderExposure + quakeFlashExposure * quakeFlashT - quakeDarkExposure * quakeDarkT;

    private void Awake()
    {
        Instance = this;

        volume = GetComponent<Volume>();

        // volume.profile은 최초 접근 시 sharedProfile의 각 컴포넌트를 개별 복제해 진짜 런타임
        // 전용 인스턴스를 만들어준다(위 클래스 주석 참고). Instantiate(volume.sharedProfile)을
        // 직접 쓰면 안 된다.
        VolumeProfile _runtimeProfile = volume.profile;

        // 프로필에 색수차 컴포넌트가 아직 없을 수 있으므로(아트 기본 프로필에는 미포함) 없으면 추가한다.
        if (false == _runtimeProfile.TryGet(out chromaticAberration))
        {
            chromaticAberration = _runtimeProfile.Add<ChromaticAberration>(true);
        }

        lowStaminaIntensity = chromaticAberration.intensity.value;

        _runtimeProfile.TryGet(out colorAdjustments);

        baseExposure = (null != colorAdjustments) ? colorAdjustments.postExposure.value : 0f;
        baseSaturation = (null != colorAdjustments) ? colorAdjustments.saturation.value : 0f;
        sliderExposure = baseExposure;
        if (null != colorAdjustments)
        {
            baseColorFilter = colorAdjustments.colorFilter.value;
            bBaseColorFilterOverride = colorAdjustments.colorFilter.overrideState;
        }

        // 블룸은 프로필에 있을 때만 조절한다. 없거나 세기를 덮어쓰지 않는 프로필이면 원래 블룸이 없는 것이므로 새로 켜지 않는다.
        if (_runtimeProfile.TryGet(out bloom) && false == bloom.intensity.overrideState)
        {
            bloom = null;
        }
        baseBloomIntensity = (null != bloom) ? bloom.intensity.value : 0f;
    }

    private void OnEnable()
    {
        // SettingsManager는 최초 접근 시 자동 생성되는 싱글턴이라 null 체크가 필요 없다.
        SettingsManager.Instance.OnGraphicsSettingsAppliedEvent -= Apply;
        SettingsManager.Instance.OnGraphicsSettingsAppliedEvent += Apply;

        // 이벤트는 옵션 창을 닫을 때만 발행되므로, 씬 진입 시점에는 저장된 값을 직접 한 번 반영한다.
        Apply(SettingsManager.Instance.Current);
    }

    private void OnDisable()
    {
        if (false == SettingsManager.HasInstance) return;
        SettingsManager.Instance.OnGraphicsSettingsAppliedEvent -= Apply;
    }

    private void OnDestroy()
    {
        chromaticAberrationTween?.Kill();
        quakePulseTween?.Kill();
        quakeFlashTween?.Kill();
        quakeDarkTween?.Kill();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// 피로도 비율(0~1)에 맞춰 색수차 세기를 매 프레임 갱신합니다. 임계 비율(기본 20%) 이상이면
    /// 목표 세기가 정확히 0이고, 그 아래로 내려갈수록 0%(완전 고갈)까지 비율에 비례해 연속적으로
    /// 올라갑니다 - 경계 자체에서 목표값이 0이므로 문턱을 넘나들어도 값이 튀지 않습니다.
    /// 실제 값은 목표치를 향해 lowStaminaSmoothSpeed로 부드럽게 뒤따라가며(순간적인 스태미나
    /// 급감에도 점프하지 않도록), 사망 펄스가 재생 중일 때는 그 연출을 방해하지 않도록 아무것도
    /// 하지 않습니다.
    /// </summary>
    public void UpdateLowStaminaChromaticAberration(float _staminaRatio)
    {
        if (null == chromaticAberration || isDeathPulsePlaying) return;

        float _t = Mathf.Clamp01((lowStaminaThresholdRatio - _staminaRatio) / lowStaminaThresholdRatio);
        float _target = lowStaminaMaxIntensity * chromaticAberrationStrength * _t;

        lowStaminaIntensity = Mathf.MoveTowards(lowStaminaIntensity, _target, lowStaminaSmoothSpeed * Time.deltaTime);
        chromaticAberration.intensity.overrideState = true;
        chromaticAberration.intensity.value = lowStaminaIntensity + QuakePulseValue;
    }

    /// <summary>
    /// 저피로도 색수차를 즉시 0으로 끕니다. UpdateLowStaminaChromaticAberration(1f)은 한 번 호출로는
    /// 세기가 lowStaminaSmoothSpeed * deltaTime 만큼만 줄어들 뿐이라(매 프레임 호출을 전제로 한 완충),
    /// 호출 직후 Character가 비활성화되어 매 프레임 갱신이 끊기는 경우(차량 탑승 등)에는 그 순간의
    /// 세기가 그대로 남습니다. 그런 "이후 갱신이 없을" 지점에서는 이 메서드로 즉시 원복해야 합니다.
    /// 사망 펄스가 재생 중이면 건드리지 않습니다 - 펄스는 스스로 0으로 원복하며 끝나기 때문입니다.
    /// </summary>
    public void ClearLowStaminaChromaticAberration()
    {
        if (null == chromaticAberration || isDeathPulsePlaying) return;

        lowStaminaIntensity = 0f;
        chromaticAberration.intensity.overrideState = true;
        chromaticAberration.intensity.value = QuakePulseValue;
    }

    /// <summary>
    /// 사망 순간 색수차를 짧고 강하게 튀웠다가(0→최고조) 다시 0으로 원복하는 연출입니다.
    /// 재생 중에는 UpdateLowStaminaChromaticAberration의 매 프레임 갱신을 무시시켜 서로
    /// 충돌하지 않게 합니다. 색수차 옵션이 0%면(효과를 원치 않는 유저) 재생하지 않습니다.
    /// </summary>
    public void PlayDeathChromaticAberrationPulse()
    {
        if (null == chromaticAberration || chromaticAberrationStrength <= 0f) return;

        isDeathPulsePlaying = true;
        float _peak = deathPulsePeakIntensity * chromaticAberrationStrength;

        // 지진 펄스는 여기서 끝낸다. 사망 펄스는 지금 실제 세기에서 시작해 0으로 끝나고, 그 뒤 저피로도 몫도 0에서 다시 따라간다.
        StopQuakePulse();
        lowStaminaIntensity = 0f;

        chromaticAberrationTween?.Kill();
        chromaticAberration.intensity.overrideState = true;

        chromaticAberrationTween = DOTween.Sequence()
            .Append(DOTween.To(() => chromaticAberration.intensity.value, _v => chromaticAberration.intensity.value = _v, _peak, deathPulseFadeInDuration).SetEase(Ease.OutQuad))
            .Append(DOTween.To(() => chromaticAberration.intensity.value, _v => chromaticAberration.intensity.value = _v, 0f, deathPulseFadeOutDuration).SetEase(Ease.InQuad))
            .OnComplete(() => isDeathPulsePlaying = false);
    }

    /// <summary>
    /// 지진이 시작되는 순간 색수차를 짧게 튀웠다가(0→최고조→0) 원복합니다. 저피로도 세기 위에 더해지므로 둘이 서로 덮어쓰지 않습니다.
    /// 사망 펄스가 재생 중이면 재생하지 않고, 색수차 옵션이 0%면 재생하지 않습니다.
    /// </summary>
    public void PlayQuakeChromaticAberrationPulse()
    {
        if (null == chromaticAberration || chromaticAberrationStrength <= 0f || isDeathPulsePlaying) return;

        quakePulseTween?.Kill();
        chromaticAberration.intensity.overrideState = true;

        quakePulseTween = DOTween.Sequence()
            .Append(DOTween.To(() => quakePulseIntensity, SetQuakePulse, quakePulsePeakIntensity, quakePulseFadeInDuration).SetEase(Ease.OutQuad))
            .Append(DOTween.To(() => quakePulseIntensity, SetQuakePulse, 0f, quakePulseFadeOutDuration).SetEase(Ease.InQuad));
    }

    // 지진 펄스 몫의 실제 세기(옵션 비율을 곱한다).
    private float QuakePulseValue => quakePulseIntensity * chromaticAberrationStrength;

    private void SetQuakePulse(float _value)
    {
        quakePulseIntensity = _value;
        if (isDeathPulsePlaying) return;
        chromaticAberration.intensity.value = lowStaminaIntensity + QuakePulseValue;
    }

    private void StopQuakePulse()
    {
        quakePulseTween?.Kill();
        quakePulseTween = null;
        quakePulseIntensity = 0f;
    }

    /// <summary>
    /// 지진 "쾅" 순간 화면을 _inSeconds 동안 확 밝히고(노출 +_exposure, 색 필터 ×_tint) _outSeconds에 걸쳐 원래대로 되돌린다.
    /// 히트스톱(시간 느리게) 중에도 제 속도로 보이도록 실제 시간으로 진행한다. 명도 슬라이더 값 위에 더해지므로 슬라이더를 덮어쓰지 않는다.
    /// </summary>
    public void PlayQuakeFlash(float _exposure, Color _tint, float _inSeconds, float _outSeconds)
    {
        // 전조 어두워짐은 섬광이 덮는다(섬광을 안 내도 터지는 순간 원래 밝기로 돌아간다).
        StopQuakeDarken();
        if (null == colorAdjustments || (_exposure <= 0f && _tint == Color.white)) return;

        quakeFlashTween?.Kill();
        quakeFlashExposure = _exposure;
        quakeFlashTint = _tint;

        quakeFlashTween = DOTween.Sequence()
            .Append(DOTween.To(() => quakeFlashT, SetQuakeFlash, 1f, Mathf.Max(0.001f, _inSeconds)).SetEase(Ease.OutQuad))
            .Append(DOTween.To(() => quakeFlashT, SetQuakeFlash, 0f, Mathf.Max(0.001f, _outSeconds)).SetEase(Ease.InQuad))
            .SetUpdate(true);
    }

    private void SetQuakeFlash(float _t)
    {
        quakeFlashT = _t;
        ApplyQuakeFlash();
    }

    /// <summary>
    /// 지진이 터지기 직전(전조) 화면을 _seconds(게임 시간) 동안 노출 -_exposure까지 서서히 어둡게 한다. 터지는 순간 PlayQuakeFlash가 원래 밝기로 돌리며 섬광을 낸다.
    /// 지진이 터지지 않고 끊기면 StopQuakeDarken으로 바로 되돌린다. 명도 슬라이더 값에서 빼므로 슬라이더를 덮어쓰지 않는다.
    /// </summary>
    public void PlayQuakeDarken(float _exposure, float _seconds)
    {
        quakeDarkTween?.Kill();
        if (null == colorAdjustments || _exposure <= 0f) return;

        quakeDarkExposure = _exposure;
        quakeDarkTween = DOTween.To(() => quakeDarkT, SetQuakeDark, 1f, Mathf.Max(0.001f, _seconds)).SetEase(Ease.InQuad);
    }

    /// <summary>지진 전조 어두워짐을 바로 끝낸다(원래 밝기).</summary>
    public void StopQuakeDarken()
    {
        quakeDarkTween?.Kill();
        quakeDarkTween = null;
        if (quakeDarkT <= 0f) return;

        quakeDarkT = 0f;
        ApplyQuakeFlash();
    }

    private void SetQuakeDark(float _t)
    {
        quakeDarkT = _t;
        ApplyQuakeFlash();
    }

    // 노출·색 필터 = 슬라이더(프로필) 값 + 섬광 몫. 섬광이 끝나면(0) 색 필터의 원래 덮어쓰기 상태도 되돌린다.
    private void ApplyQuakeFlash()
    {
        if (null == colorAdjustments) return;

        colorAdjustments.postExposure.overrideState = true;
        colorAdjustments.postExposure.value = QuakeExposure;

        if (quakeFlashT > 0f)
        {
            colorAdjustments.colorFilter.overrideState = true;
            colorAdjustments.colorFilter.value = Color.LerpUnclamped(baseColorFilter, baseColorFilter * quakeFlashTint, quakeFlashT);
        }
        else
        {
            colorAdjustments.colorFilter.value = baseColorFilter;
            colorAdjustments.colorFilter.overrideState = bBaseColorFilterOverride;
        }
    }

    private void Apply(SettingsData _data)
    {
        chromaticAberrationStrength = Mathf.Clamp01(_data.chromaticAberration / SettingsData.SLIDER_MAX);

        // 지진 펄스 도중(일시정지로 멈춰 있을 때 포함) 옵션을 바꾸면 펄스 몫이 바로 새 비율을 따른다.
        if (null != chromaticAberration && false == isDeathPulsePlaying && quakePulseIntensity > 0f)
        {
            chromaticAberration.intensity.value = lowStaminaIntensity + QuakePulseValue;
        }

        float _brightnessT = Mathf.Clamp01(_data.brightness / SettingsData.SLIDER_MAX);
        float _saturationT = Mathf.Clamp01(_data.saturation / SettingsData.SLIDER_MAX);

        if (null != colorAdjustments)
        {
            colorAdjustments.postExposure.overrideState = true;
            sliderExposure = Mathf.Lerp(minPostExposure, baseExposure, _brightnessT);
            colorAdjustments.postExposure.value = QuakeExposure;

            colorAdjustments.saturation.overrideState = true;
            colorAdjustments.saturation.value = Mathf.Lerp(minSaturation, baseSaturation, _saturationT);
        }

        if (null != bloom)
        {
            // 100%는 프로필 값을 그대로 넣는다(곱셈을 거치지 않아 원래 값과 비트까지 같다).
            float _bloomT = Mathf.Clamp01(_data.bloom / SettingsData.SLIDER_MAX);
            bloom.intensity.value = (_bloomT >= 1f) ? baseBloomIntensity : baseBloomIntensity * Mathf.Lerp(minBloomScale, 1f, _bloomT);
        }
    }
}
