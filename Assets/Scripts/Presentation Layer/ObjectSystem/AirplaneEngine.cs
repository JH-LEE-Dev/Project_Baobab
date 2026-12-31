using UnityEngine;

/// <summary>
/// 프로펠러기의 시동음·프로펠러 반복음·프로펠러 애니메이션을 재생한다.
/// 음량과 음높이는 Update 한곳에서 상태와 경과 시간으로 계산해 넣는다.
/// </summary>
public sealed class AirplaneEngine : MonoBehaviour
{
    private enum EngineState
    {
        Off,
        Running,
        Stopping
    }

    private static readonly int runningHash = Animator.StringToHash("bRunning");
    private static readonly int fastStateHash = Animator.StringToHash("Fast");

    //외부 의존성
    [SerializeField] private Animator propellerAnimator;
    [SerializeField] private AirplaneMotion motion;

    //내부 의존성 (연출 값, 단위: 초 / 음높이 배율)
    [SerializeField] private float propellerSpinDelay = 0.1f;
    [SerializeField] private float loopStartDelay = 2.65f;
    [SerializeField] private float loopFadeInDuration = 0.9f;
    [SerializeField] private float loopPitchRampDuration = 1.3f;
    [SerializeField] private float loopStartPitch = 0.68f;
    [SerializeField] private float stopDuration = 1.3f;
    [SerializeField] private float stopPitch = 0.3f;

    //상태 변수
    private EngineState state = EngineState.Off;
    private AudioHandle startupHandle = AudioHandle.Invalid;
    private AudioHandle loopHandle = AudioHandle.Invalid;
    private float elapsedTime;
    private float loopVolume;
    private float loopPitch;
    private float stopStartVolume;
    private float stopStartPitch;
    private bool isPropellerSpinning;
    private bool isLoopStarted;
    private bool isLoopRampDone;
    private Vector3 lastSoundPosition;
    private float volumeScale = 1f;

    public bool IsRunning => EngineState.Running == state;

    public void StartEngine()
    {
        if (EngineState.Running == state || false == isActiveAndEnabled)
            return;

        // 끄는 중이었다면 남은 두 소리를 바로 끊고 처음부터 다시 켠다.
        if (EngineState.Stopping == state)
            StopSounds();

        state = EngineState.Running;
        elapsedTime = 0f;
        loopVolume = 0f;
        loopPitch = loopStartPitch;
        isPropellerSpinning = false;
        isLoopStarted = false;
        isLoopRampDone = false;
        lastSoundPosition = transform.position;
        startupHandle = Sound.PlayTracked(SoundID.AirplaneStartup, lastSoundPosition, volumeScale);

        if (null != motion)
            motion.OnEngineStarted();
    }

    /// <summary>
    /// 이미 시동이 걸려 돌던 상태로 바로 켠다(시동음·콜록거림·펑 없음). 엔딩 씬처럼 날아온 비행기가 나타날 때 쓴다.
    /// </summary>
    public void StartEngineRunning()
    {
        if (EngineState.Running == state || false == isActiveAndEnabled)
            return;

        if (EngineState.Stopping == state)
            StopSounds();

        state = EngineState.Running;
        elapsedTime = loopStartDelay + Mathf.Max(loopFadeInDuration, loopPitchRampDuration);
        loopVolume = 1f;
        loopPitch = 1f;
        isLoopStarted = true;
        isLoopRampDone = true;
        lastSoundPosition = transform.position;
        loopHandle = Sound.PlayTracked(SoundID.AirplanePropellerLoop, lastSoundPosition, volumeScale, true, 1f);

        SetPropellerSpin(true);
        if (null != propellerAnimator && true == propellerAnimator.isActiveAndEnabled)
            propellerAnimator.Play(fastStateHash);

        if (null != motion)
            motion.OnEngineAlreadyRunning();
    }

    /// <summary>
    /// 시동음·반복음에 곱하는 음량(기본 1). 재생 중이면 바로 반영한다.
    /// </summary>
    public void SetVolumeScale(float _volumeScale)
    {
        volumeScale = Mathf.Max(0f, _volumeScale);
        if (EngineState.Running != state)
            return;

        Sound.SetTrackedVolume(startupHandle, volumeScale);
        Sound.SetTrackedVolume(loopHandle, loopVolume * volumeScale);
    }

    public void StopEngine()
    {
        if (EngineState.Running != state)
            return;

        state = EngineState.Stopping;
        elapsedTime = 0f;
        stopStartVolume = loopVolume;
        stopStartPitch = loopPitch;
        SetPropellerSpin(false);

        if (null != motion)
            motion.OnEngineStopped();
    }

    private void UpdateRunning()
    {
        if (false == isPropellerSpinning && propellerSpinDelay <= elapsedTime)
            SetPropellerSpin(true);

        if (false == isLoopStarted)
        {
            if (loopStartDelay > elapsedTime)
                return;

            isLoopStarted = true;
            loopHandle = Sound.PlayTracked(SoundID.AirplanePropellerLoop, transform.position, 0f, true, loopStartPitch);
        }

        if (true == isLoopRampDone)
            return;

        float rampTime = elapsedTime - loopStartDelay;
        float volumeRatio = GetRatio(rampTime, loopFadeInDuration);
        float pitchRatio = GetRatio(rampTime, loopPitchRampDuration);

        loopVolume = volumeRatio;
        loopPitch = Mathf.Lerp(loopStartPitch, 1f, pitchRatio);
        Sound.SetTrackedVolume(loopHandle, loopVolume * volumeScale);
        Sound.SetTrackedPitch(loopHandle, loopPitch);

        isLoopRampDone = 1f <= volumeRatio && 1f <= pitchRatio;
    }

    private void UpdateStopping()
    {
        float ratio = GetRatio(elapsedTime, stopDuration);
        if (1f <= ratio)
        {
            StopSounds();
            state = EngineState.Off;
            return;
        }

        Sound.SetTrackedVolume(startupHandle, (1f - ratio) * volumeScale);
        Sound.SetTrackedVolume(loopHandle, Mathf.Lerp(stopStartVolume, 0f, ratio) * volumeScale);
        Sound.SetTrackedPitch(loopHandle, Mathf.Lerp(stopStartPitch, stopPitch, ratio));
    }

    private void UpdateSoundPosition()
    {
        Vector3 position = transform.position;
        if (lastSoundPosition == position)
            return;

        lastSoundPosition = position;
        Sound.UpdateTrackedPosition(startupHandle, position);
        Sound.UpdateTrackedPosition(loopHandle, position);
    }

    private void StopSounds()
    {
        Sound.StopTracked(startupHandle);
        Sound.StopTracked(loopHandle);
        startupHandle = AudioHandle.Invalid;
        loopHandle = AudioHandle.Invalid;
    }

    private void SetPropellerSpin(bool _isSpinning)
    {
        isPropellerSpinning = _isSpinning;

        // 오브젝트가 비활성화·파괴되는 중에는 Animator에 값을 넣지 않는다.
        if (null != propellerAnimator && true == propellerAnimator.isActiveAndEnabled)
            propellerAnimator.SetBool(runningHash, _isSpinning);
    }

    private static float GetRatio(float _time, float _duration)
    {
        return 0f < _duration ? Mathf.Clamp01(_time / _duration) : 1f;
    }

    private void Update()
    {
        if (EngineState.Off == state)
            return;

        elapsedTime += Time.deltaTime;
        UpdateSoundPosition();

        if (EngineState.Running == state)
            UpdateRunning();
        else
            UpdateStopping();
    }

    private void OnDisable()
    {
        if (EngineState.Off == state)
            return;

        StopSounds();
        state = EngineState.Off;
        SetPropellerSpin(false);

        if (null != motion)
            motion.OnEngineStopped();
    }
}
