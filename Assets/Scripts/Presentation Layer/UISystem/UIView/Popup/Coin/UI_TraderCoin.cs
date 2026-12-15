using DG.Tweening;
using PresentationLayer.DOTweenAnimationSystem;
using PresentationLayer.UISystem.CustomNumber;
using UnityEngine;

public class UI_TraderCoin : MonoBehaviour
{
    [SerializeField] private CurrencyCounterHUD currencyCounter;
    [SerializeField] private ObjectMotionPlayer omp;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private string twistTag = "Twist";
    [SerializeField] private float fadeDuration = 0.3f;

    private Tween fadeTween;

    public void Initialize()
    {
        // 세션 시작(메인 메뉴 → 마을/던전)은 항상 숨김 신호가 먼저 오고 마을에서 표시 신호로 페이드 인된다.
        // 프리팹 알파(1)로 시작하면 그 첫 숨김이 0.3초 페이드가 되어, 구름이 걷히는 사이 잠깐 보일 수 있으므로 숨긴 채로 시작한다.
        if (null != canvasGroup)
            canvasGroup.alpha = 0f;

        currencyCounter?.Initialize();
        UpdateMoneyText(0);

        omp?.Initialize();
    }

    public void UpdateMoneyText(long _newMoney)
    {
        if (null == currencyCounter)
            return;

        currencyCounter.SetNumber(_newMoney);
        PlayTwistMotion();
    }

    // UpdateMoneyText()와 달리 트위스트 연출 없이 값만 스냅으로 맞춘다. 세이브 로드/주기적 Refresh처럼
    // "실제 변화가 아니라 현재값을 다시 확인시키는" 상황에서, 값이 그대로여도 매번 재생되는
    // PlayTwistMotion()의 불필요한 연출을 피하기 위한 용도.
    public void SyncMoneyTextSilent(long _newMoney)
    {
        currencyCounter?.SetNumber(_newMoney);
    }

    public void UpdateMoneyText_Anim(long _newMoney)
    {
        if (null == currencyCounter)
            return;

        currencyCounter.SetNumberAnimated(_newMoney, true);
    }

    // 자동 입금 중: 동전 아이콘과 상점 잔액은 숨기고 "+금액"만 띄운다.
    public void SetAmountOnlyMode(bool _amountOnly)
    {
        currencyCounter?.SetAmountOnly(_amountOnly);
    }

    // 잔액은 그대로 두고 "+금액"만 띄운다(UpdateMoneyText_Anim의 증가 표시와 같은 자리).
    public void PlayDeltaAmount(long _amount)
    {
        currencyCounter?.PlayDeltaAmount(_amount, true);
    }

    private void PlayTwistMotion()
    {
        if (null == omp)
            return;

        omp.Play(twistTag, bReset: true);
    }

    // 마을 <-> 맵 전환 때 툭 꺼지거나 켜지지 않고, 현재 알파에서 목표 알파까지 일정한 속도로 바뀐다.
    public void OnHide()
    {
        FadeTo(0f);
    }

    public void OnShow()
    {
        FadeTo(1f);
    }

    private void FadeTo(float _targetAlpha)
    {
        if (null == canvasGroup)
            return;

        fadeTween?.Kill();
        fadeTween = null;

        if (canvasGroup.alpha == _targetAlpha)
            return;

        Tween _tween = canvasGroup.DOFade(_targetAlpha, fadeDuration)
            .SetEase(Ease.Linear)
            .SetLink(gameObject);
        _tween.OnKill(() =>
        {
            if (fadeTween == _tween)
                fadeTween = null;
        });
        fadeTween = _tween;
    }

    private void OnDestroy()
    {
        fadeTween?.Kill();
    }
}
