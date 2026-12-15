using DG.Tweening;
using UnityEngine;

namespace PresentationLayer.DOTweenAnimationSystem
{
    /// <summary>
    /// 30fps 키프레임 배율 모션. 한 틱(1/30초)마다 다음 배율 [x, y]를 그대로 적용하고(보간 없음), 끝나면 원래 배율로 복원한다.
    /// 시작 시 대상의 원래 배율을 stateCache에 저장하고 키프레임은 그 값에 곱해 적용하므로, 끝나거나 끊겨도 배율이 누적되지 않는다.
    /// 마스터 큰 뽀잉: 흰 원 1틱 유지 + 큰 젤리 7틱(흡입 · 움츠림은 2026-12-15에 뺐다)
    /// 시안(TraitClickMaster)의 REACT / antic 값을 옮겼다.
    /// </summary>
    public class OMB_UIScaleKeyframes : ObjectMotionBase
    {
        private const float TickLength = 1.0f / 30.0f;

        private static readonly Vector2[] Frames =
        {
            new Vector2(1.0f, 1.0f),
            new Vector2(1.32f, 0.72f), new Vector2(1.22f, 0.82f), new Vector2(0.86f, 1.20f),
            new Vector2(0.92f, 1.12f), new Vector2(1.07f, 0.94f), new Vector2(1.03f, 0.98f),
            new Vector2(0.99f, 1.02f)
        };

        protected override void OnRectTransform(Sequence _seq, RectTransform _rect, Ease _currPublicEase)
        {
            if (null == _seq || null == _rect)
                return;

            TargetInitialState _state = new TargetInitialState
            {
                rectTransform = _rect,
                anchoredPosition = _rect.anchoredPosition,
                localRotation = _rect.localEulerAngles,
                localScale = _rect.localScale
            };

            stateCache.Add(_state);
            _seq.Join(BuildScaleTween(_rect, _state.localScale));
        }

        protected override void OnTransform(Sequence _seq, Transform _trans, Ease _currPublicEase)
        {
            if (null == _seq || null == _trans)
                return;

            TargetInitialState _state = new TargetInitialState
            {
                transform = _trans,
                localPosition = _trans.localPosition,
                localRotation = _trans.localEulerAngles,
                localScale = _trans.localScale
            };

            stateCache.Add(_state);
            _seq.Join(BuildScaleTween(_trans, _state.localScale));
        }

        protected override void ApplyTweenSettings(Tween _tween)
        {
            base.ApplyTweenSettings(_tween);

            if (null != currentTween)
                currentTween.OnKill(RestoreMotionState);
        }

        protected override void InternalOnComplete()
        {
            RestoreMotionState();
            base.InternalOnComplete();
        }

        private void RestoreMotionState()
        {
            RestoreCachedState(false);
        }

        protected override void RestoreAfterValidate()
        {
            RestoreMotionState();
        }

        // 틱마다 배율을 곧바로 바꾸고(0초 트윈) 한 틱을 기다린다. 마지막 칸 뒤에는 원래 배율로 되돌린다.
        private Tween BuildScaleTween(Transform _target, Vector3 _initialScale)
        {
            Sequence sequence = DOTween.Sequence();
            for (int i = 0; i < Frames.Length; i++)
            {
                Vector3 scale = new Vector3(_initialScale.x * Frames[i].x, _initialScale.y * Frames[i].y, _initialScale.z);
                sequence.Append(_target.DOScale(scale, 0.0f));
                sequence.AppendInterval(TickLength);
            }

            sequence.Append(_target.DOScale(_initialScale, 0.0f));
            return sequence;
        }

        // 유니티 라이프사이클 이벤트 함수

        private void Reset()
        {
            forwardDuration = TickLength * Frames.Length;
            forwardDelay = 0f;
            forwardEase = Ease.Unset;
            backwardDuration = 0.5f;
            backwardDelay = 0f;
            backwardEase = Ease.Unset;
            resetOnValidateInPlayMode = true;
        }
    }
}
