using System.Collections.Generic;
using PresentationLayer.DOTweenAnimationSystem;
using UnityEngine;

/// <summary>Plays the TentUI tooltip's motion presets on the roguelike description panel.</summary>
public class UI_RoguelikeTooltipMotion : MonoBehaviour
{
    private enum EState
    {
        Hidden,
        Show,
        Idle,
        Hide,
    }

    private static readonly float[] IdlePattern = { 1f, 0f, -1f, 0f };

    [SerializeField] private RectTransform target;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private AbilityToolTip tentTooltipPrefab;

    private readonly List<MotionTarget> motionTargets = new List<MotionTarget>(1);
    private ObjectMotionBase showMotion;
    private ObjectMotionBase hideMotion;
    private EState state;
    private float idleTime;
    private Vector2 basePosition;

    public float ShowDropPixels => Mathf.Abs(tentTooltipPrefab?.ShowMotionPrefab?.StartOffsetY ?? 0f);

    public void SetBasePosition(Vector2 _topPosition)
    {
        basePosition = new Vector2(_topPosition.x, Mathf.Round(_topPosition.y) - target.rect.height * 0.5f);
        if (EState.Hidden == state) SetRestPose(0f);
        if (EState.Idle == state) ApplyIdlePosition();
    }

    public void PlayShow()
    {
        if (false == Application.isPlaying || false == EnsureMotions())
        {
            ShowImmediately();
            return;
        }

        StopMotions();
        SetRestPose(0f);
        state = EState.Show;
        showMotion.Play(motionTargets, null, BeginIdle, bReset: false);
    }

    public void PlayHide()
    {
        if (EState.Hidden == state || EState.Hide == state) return;
        if (false == Application.isPlaying || false == EnsureMotions())
        {
            HideImmediately();
            return;
        }

        StopMotions();
        // Fade from the visible alpha when the pointer leaves partway through Show.
        SetRestPose(canvasGroup.alpha);
        state = EState.Hide;
        hideMotion.Play(motionTargets, null, SetHidden, bReset: false);
    }

    public void ShowImmediately()
    {
        StopMotions();
        state = EState.Idle;
        idleTime = tentTooltipPrefab?.IdleStepDuration ?? 0f;
        SetRestPose(1f);
    }

    public void HideImmediately()
    {
        StopMotions();
        SetHidden();
    }

    private bool EnsureMotions()
    {
        if (null != showMotion && null != hideMotion) return true;
        if (null == tentTooltipPrefab || null == tentTooltipPrefab.ShowMotionPrefab || null == tentTooltipPrefab.HideMotionPrefab) return false;

        showMotion = Instantiate(tentTooltipPrefab.ShowMotionPrefab, transform);
        hideMotion = Instantiate(tentTooltipPrefab.HideMotionPrefab, transform);
        showMotion.SetIndependentUpdate(true);
        hideMotion.SetIndependentUpdate(true);
        motionTargets.Clear();
        motionTargets.Add(new MotionTarget { rectTransform = target, canvasGroup = canvasGroup });
        return true;
    }

    private void BeginIdle()
    {
        state = EState.Idle;
        idleTime = 0f;
        SetRestPose(1f);
    }

    private void SetHidden()
    {
        state = EState.Hidden;
        SetRestPose(0f);
    }

    private void SetRestPose(float _alpha)
    {
        if (null != canvasGroup) canvasGroup.alpha = _alpha;
        if (null == target) return;

        target.anchoredPosition = basePosition;
        target.localRotation = Quaternion.identity;
    }

    private void StopMotions()
    {
        if (null != showMotion) showMotion.Stop();
        if (null != hideMotion) hideMotion.Stop();
    }

    private void Update()
    {
        if (EState.Idle != state || null == tentTooltipPrefab) return;

        float step = tentTooltipPrefab.IdleStepDuration;
        idleTime = Mathf.Repeat(idleTime + Time.unscaledDeltaTime, step * IdlePattern.Length);
        ApplyIdlePosition();
    }

    private void ApplyIdlePosition()
    {
        float offset = null == tentTooltipPrefab ? 0f
            : IdlePattern[(int)(idleTime / tentTooltipPrefab.IdleStepDuration) % IdlePattern.Length] * tentTooltipPrefab.IdleOffsetY;
        target.anchoredPosition = basePosition + Vector2.up * offset;
    }

    private void OnDisable()
    {
        HideImmediately();
    }
}
