using UnityEngine;

/// <summary>
/// 로그라이크 인게임 툴팁(카드 선택 화면의 설명 패널)의 등장 · 퇴장 · 클릭 · 대기 연출. 본편 특성 툴팁(TentUI ToolTip 프리팹의 OMB_UIToolTipShow ·
/// OMB_UIToolTipHide · OMB_UIToolTipClick, AbilityToolTip의 대기 흔들림)과 같은 수치 · 곡선을 그대로 옮겼다.
///   등장  0.45초. 12px 아래에서 제자리로(OutQuad), 알파 0 → 1(OutQuad), 기울기 -5.5° → +1.65° → -0.495° → 0°(각 1/4 구간, OutSine).
///   대기  등장이 끝나면 0.2초마다 +1px → 0 → -1px → 0을 되풀이한다(정수 픽셀).
///   퇴장  0.1초 동안 6px 아래로 내려가며 알파 0(Linear). 끝나면 숨긴 상태(알파 0)로 남는다.
///   클릭  0.25초 배율 (1.2, 0.8)(OutQuad) → (0.9, 1.1)(OutQuad) → 1(OutBack). 시간 비율 0.15 : 0.2 : 0.4.
///
/// 본편은 DOTween 시퀀스로 돌리지만, 로그라이크 카드 선택 화면은 보유 카드 창 · ESC 메뉴가 timeScale을 0으로 만들어도 멈추지 않아야 하고
/// 호출당 힙 할당이 없어야 해서(기획서 10장 · 이 화면의 다른 연출과 같은 규칙) 이 컴포넌트가 unscaled 시간으로 직접 계산한다.
///
/// 위치는 바깥(화면)이 SetBasePosition으로 정한 기준 자리에 연출 오프셋(정수 픽셀)을 더해 넣는다. 아래로 내려가는 오프셋(등장 시작 · 퇴장 · 대기 -1px)은
/// SetMaxDrop으로 받은 여유(툴팁 아래끝 ~ 화면 아래끝)까지만 내려가 화면 밖으로 나가지 않는다(여유가 충분하면 본편 수치 그대로). 보임 · 숨김은 CanvasGroup 알파로만 한다
/// (설명 패널은 측정 때문에 오브젝트를 켜 둔 채로 글자를 바꾸므로 SetActive로 숨기지 않는다).
/// </summary>
public class UI_RoguelikeTooltipMotion : MonoBehaviour
{
    private enum EState
    {
        Hidden,
        Show,
        Idle,
        Hide,
    }

    // 본편 ToolTip 프리팹 값(OMB_UIToolTipShow)
    private const float ShowSeconds = 0.45f;
    /// <summary>등장 연출이 시작하는 아래쪽 거리(px). 화면이 툴팁 세로 자리를 잡을 때 이만큼 아래 여유를 둔다.</summary>
    public const float ShowDropPixels = 12f;
    private const float ShowStartOffsetY = -ShowDropPixels;
    private const float ShowStartAngle = 5.5f;
    private const float ShowAngleDamping = 0.3f;
    private const int ShowSwingCount = 3;
    // 본편 ToolTip 프리팹 값(OMB_UIToolTipHide)
    private const float HideSeconds = 0.1f;
    private const float HideEndOffsetY = -6f;
    // 본편 ToolTip 프리팹 값(OMB_UIToolTipClick)
    private const float ClickSeconds = 0.25f;
    private static readonly Vector2 ClickSquashScale = new Vector2(1.2f, 0.8f);
    private static readonly Vector2 ClickRecoilScale = new Vector2(0.9f, 1.1f);
    private const float ClickSquashRatio = 0.15f;
    private const float ClickRecoilRatio = 0.2f;
    private const float ClickRestoreRatio = 0.4f;
    // 본편 AbilityToolTip 대기 흔들림(idleStepDuration · idleOffsetY)
    private const float IdleStepSeconds = 0.2f;
    private const float IdleOffsetY = 1f;
    private static readonly float[] IdlePattern = { 1f, 0f, -1f, 0f };
    // DOTween OutBack 기본 overshoot
    private const float BackOvershoot = 1.70158f;

    //외부 의존성 (프리팹에서 연결)
    [SerializeField] private RectTransform target;
    [SerializeField] private CanvasGroup canvasGroup;

    //상태 변수
    private EState state = EState.Hidden;
    private float time;
    private float clickTime = -1f;
    private Vector2 basePosition;
    private float hideStartOffsetY;
    private float maxDrop = float.MaxValue;

    /// <summary>보이는 중이거나 나타나는 중인가(퇴장 · 숨김이 아니다).</summary>
    public bool IsShown => EState.Show == state || EState.Idle == state;

    /// <summary>연출이 오프셋을 더할 기준 자리(정수 픽셀). 연출 중에 바뀌어도 그 자리를 기준으로 이어 간다.</summary>
    public void SetBasePosition(Vector2 _position)
    {
        basePosition = new Vector2(Mathf.Round(_position.x), Mathf.Round(_position.y));
        Apply(CurrentOffsetY(), CurrentAngle(), CurrentScale());
    }

    /// <summary>연출이 기준 자리보다 아래로 내려갈 수 있는 최대 거리(px, 0 이상). 툴팁 아래끝에서 화면 아래끝까지의 여유를 넘긴다.</summary>
    public void SetMaxDrop(float _pixels)
    {
        maxDrop = Mathf.Max(0f, Mathf.Floor(_pixels));
        Apply(CurrentOffsetY(), CurrentAngle(), CurrentScale());
    }

    /// <summary>처음부터 등장 연출을 한다(이미 보이는 중이어도 다시 - 본편은 툴팁 대상이 바뀌면 등장을 다시 한다).</summary>
    public void PlayShow()
    {
        state = EState.Show;
        time = 0f;
        clickTime = -1f;
        Evaluate();
    }

    /// <summary>보이는 중이면 퇴장 연출을 한다. 이미 숨었거나 퇴장 중이면 아무 일도 없다.</summary>
    public void PlayHide()
    {
        if (EState.Hidden == state || EState.Hide == state) return;

        hideStartOffsetY = CurrentOffsetY();
        state = EState.Hide;
        time = 0f;
        clickTime = -1f;
        Evaluate();
    }

    /// <summary>보이는 중이면 클릭 찌그러짐을 한다(내용이 바뀌었을 때 - 본편 특성 노드 클릭과 같은 반응).</summary>
    public void PlayClick()
    {
        if (false == IsShown) return;

        clickTime = 0f;
        Evaluate();
    }

    /// <summary>연출 없이 바로 보인다(대기 상태, 흔들림 0). 에디터 화면 검수(현지화 QA 렌더)처럼 시간이 흐르지 않는 곳에서 쓴다.</summary>
    public void ShowImmediately()
    {
        state = EState.Idle;
        time = IdleStepSeconds;
        clickTime = -1f;
        Evaluate();
    }

    /// <summary>연출 없이 바로 숨긴다(화면이 열리고 닫힐 때 · 소환 중).</summary>
    public void HideImmediately()
    {
        state = EState.Hidden;
        time = 0f;
        clickTime = -1f;
        Evaluate();
    }

    private void Update()
    {
        if (EState.Hidden == state) return;

        float dt = Time.unscaledDeltaTime;
        time += dt;
        if (0f <= clickTime) clickTime += dt;
        Evaluate();
    }

    private void Evaluate()
    {
        if (EState.Show == state && ShowSeconds <= time)
        {
            state = EState.Idle;
            time = 0f;
        }
        else if (EState.Hide == state && HideSeconds <= time)
        {
            state = EState.Hidden;
            time = 0f;
        }

        if (0f <= clickTime && ClickSeconds <= clickTime) clickTime = -1f;

        if (null != canvasGroup) canvasGroup.alpha = CurrentAlpha();
        Apply(CurrentOffsetY(), CurrentAngle(), CurrentScale());
    }

    private void Apply(float _offsetY, float _angle, Vector2 _scale)
    {
        if (null == target) return;

        target.anchoredPosition = new Vector2(basePosition.x, basePosition.y + Mathf.Max(Mathf.Round(_offsetY), -maxDrop));
        target.localEulerAngles = new Vector3(0f, 0f, _angle);
        target.localScale = new Vector3(_scale.x, _scale.y, 1f);
    }

    private float CurrentAlpha()
    {
        switch (state)
        {
            case EState.Show: return EaseOutQuad(Mathf.Clamp01(time / ShowSeconds));
            case EState.Idle: return 1f;
            case EState.Hide: return 1f - Mathf.Clamp01(time / HideSeconds);
            default: return 0f;
        }
    }

    private float CurrentOffsetY()
    {
        switch (state)
        {
            case EState.Show: return Mathf.LerpUnclamped(ShowStartOffsetY, 0f, EaseOutQuad(Mathf.Clamp01(time / ShowSeconds)));
            case EState.Idle: return IdleOffsetY * IdlePattern[(int)(time / IdleStepSeconds) % IdlePattern.Length];
            case EState.Hide: return Mathf.Lerp(hideStartOffsetY, HideEndOffsetY, Mathf.Clamp01(time / HideSeconds));
            default: return 0f;
        }
    }

    /// <summary>등장 흔들림: 스윙 ShowSwingCount번 + 제자리 복귀 1번이 등장 시간을 같은 몫으로 나눈다. 스윙 i의 목표는 (-1)^(i+1) × 5.5° × 0.3^i.</summary>
    private float CurrentAngle()
    {
        if (EState.Show != state) return 0f;

        float segment = ShowSeconds / (ShowSwingCount + 1);
        int index = Mathf.Min((int)(time / segment), ShowSwingCount);
        float u = Mathf.Clamp01((time - index * segment) / segment);
        float from = 0 == index ? 0f : SwingTarget(index - 1);
        float to = index < ShowSwingCount ? SwingTarget(index) : 0f;
        return Mathf.LerpUnclamped(from, to, EaseOutSine(u));
    }

    private static float SwingTarget(int _index)
    {
        float direction = 0 == _index % 2 ? -1f : 1f;
        return direction * ShowStartAngle * Mathf.Pow(ShowAngleDamping, _index);
    }

    private Vector2 CurrentScale()
    {
        if (0f > clickTime) return Vector2.one;

        float total = ClickSquashRatio + ClickRecoilRatio + ClickRestoreRatio;
        float squashEnd = ClickSeconds * ClickSquashRatio / total;
        float recoilEnd = squashEnd + ClickSeconds * ClickRecoilRatio / total;

        if (clickTime < squashEnd) return Vector2.LerpUnclamped(Vector2.one, ClickSquashScale, EaseOutQuad(clickTime / squashEnd));
        if (clickTime < recoilEnd) return Vector2.LerpUnclamped(ClickSquashScale, ClickRecoilScale, EaseOutQuad((clickTime - squashEnd) / (recoilEnd - squashEnd)));
        return Vector2.LerpUnclamped(ClickRecoilScale, Vector2.one, EaseOutBack(Mathf.Clamp01((clickTime - recoilEnd) / (ClickSeconds - recoilEnd))));
    }

    private static float EaseOutQuad(float _t) => 1f - (1f - _t) * (1f - _t);

    private static float EaseOutSine(float _t) => Mathf.Sin(_t * Mathf.PI * 0.5f);

    private static float EaseOutBack(float _t)
    {
        float t = _t - 1f;
        return t * t * ((BackOvershoot + 1f) * t + BackOvershoot) + 1f;
    }

    private void OnDisable()
    {
        HideImmediately();
    }
}
