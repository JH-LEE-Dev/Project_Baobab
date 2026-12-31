using System;
using PresentationLayer.VFX;
using UnityEngine;

/// <summary>
/// 프로펠러기의 탑승 연출(문이 닫히며 출렁, 점멸, 문소리)과 시동 연출(콜록거리다 펑, 잔떨림)의 움직임을 맡는다.
/// 탑승 시계와 시동 시계를 따로 들고 VFX_Airplane에 시각을 넘긴다. 두 연출은 겹칠 수 있다.
///
/// 수치와 식은 Docs/Roguelike/_Work/AirplaneFx/sim.js의 draw와 같다. 그림 좌표(x, y 아래가 +)는
/// 게임 칸(x = 그림 x - 72, y = 84 - 그림 y, 32칸 = 1유닛)으로 옮기고 회전 부호는 반대로 넣는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class AirplaneMotion : MonoBehaviour
{
    // 연출 중인 값(시안 그림 칸, 기울기는 라디안)
    private struct Pose
    {
        public double scaleX;
        public double scaleY;
        public double tilt;
        public double shiftX;
        public double shiftY;
        public double shake;
    }

    private const double BoardDuration = VFX_Airplane.BoardShutTime + 0.55;
    // 탑승 먼지는 탑승 동작보다 조금 늦게(0.78초) 사라진다.
    private const double BoardEffectDuration = 0.8;
    private const double DoorNarrowTime = 0.11;
    private const double DoorSoundTime = 0.14;
    private const double FlashDuration = 0.15;
    private const double EngineMotionStart = 0.08;
    private const double StopFadeDuration = 1.3;
    // 끈 뒤 가장 오래 남는 입자(배기 연기, 최대 1.9초)가 사라지는 시간
    private const double StopTailDuration = 2.0;
    // 이미 돌던 상태로 켤 때의 시동 시각. 콜록·펑의 연기와 기수 쏠림이 모두 끝난 뒤다.
    private const double RunningStartTime = 8.0;
    private const float PixelsPerUnit = 32.0f;
    // 몸체 회전·크기의 중심(그림 75, 88)과 바퀴를 누르는 기준(그림 75, 93)
    private static readonly Vector3 bodyPivot = new Vector3(3f / PixelsPerUnit, -4f / PixelsPerUnit, 0f);
    private static readonly Vector3 wheelPivot = new Vector3(3f / PixelsPerUnit, -9f / PixelsPerUnit, 0f);
    private static readonly int flashAmountId = Shader.PropertyToID("_FlashAmount");

    //외부 의존성
    [SerializeField] private Transform jitterVisual;
    [SerializeField] private Transform wheel;
    [SerializeField] private SpriteRenderer baseRenderer;
    [SerializeField] private SpriteRenderer wheelRenderer;
    [SerializeField] private SpriteRenderer propellerRenderer;
    [SerializeField] private SpriteRenderer doorRenderer;
    [SerializeField] private Sprite[] doorSprites;
    [SerializeField] private VFX_Airplane airplaneFx;

    //내부 의존성 (원래 값)
    private MaterialPropertyBlock flashBlock;
    private Vector3 jitterBasePosition;
    private Quaternion jitterBaseRotation;
    private Vector3 jitterBaseScale;
    private Vector3 wheelBasePosition;
    private Vector3 wheelBaseScale;

    //상태 변수
    private bool isBoardPlaying;
    private bool isEnginePlaying;
    private bool isDoorSoundPlayed;
    private double boardTime;
    private double engineTime;
    private double engineStopTime = -1.0;
    private int boardStartFrame;
    private int engineStartFrame;
    private float appliedFlash;
    private int appliedDoorFrame = -1;

    /// <summary>
    /// 탑승 연출(0.71초) 중이면 true.
    /// </summary>
    public bool IsBoarding => true == isBoardPlaying && BoardDuration > boardTime;

    /// <summary>
    /// 탑승 연출을 처음부터 재생한다. 캐릭터를 숨긴 뒤 부른다.
    /// </summary>
    public void PlayBoarding()
    {
        if (false == isActiveAndEnabled)
            return;

        isBoardPlaying = true;
        isDoorSoundPlayed = false;
        boardTime = 0.0;
        boardStartFrame = Time.frameCount;

        if (null != airplaneFx)
            airplaneFx.BeginBoarding();

        Refresh();
    }

    /// <summary>
    /// 시동 연출을 처음부터 재생한다. AirplaneEngine이 부른다.
    /// </summary>
    public void OnEngineStarted()
    {
        if (false == isActiveAndEnabled)
            return;

        isEnginePlaying = true;
        engineTime = 0.0;
        engineStopTime = -1.0;
        engineStartFrame = Time.frameCount;

        if (null != airplaneFx)
            airplaneFx.BeginEngine();

        Refresh();
    }

    /// <summary>
    /// 시동 과정 없이 이미 돌던 상태(잔떨림·바닥 먼지만)로 시작한다. AirplaneEngine이 부른다.
    /// </summary>
    public void OnEngineAlreadyRunning()
    {
        OnEngineStarted();
        if (false == isEnginePlaying)
            return;

        engineTime = RunningStartTime;
        Refresh();
    }

    /// <summary>
    /// 프로펠러 바람에 이는 바닥 먼지를 그만 낸다(이미 난 먼지는 제 시간에 사라진다). 땅에서 떨어질 때 부른다.
    /// </summary>
    public void StopWash()
    {
        if (true == isEnginePlaying && null != airplaneFx)
            airplaneFx.StopWash(engineTime);
    }

    /// <summary>
    /// 새 입자를 멈추고 떨림을 1.3초에 걸쳐 줄인다. AirplaneEngine이 부른다.
    /// </summary>
    public void OnEngineStopped()
    {
        if (false == isEnginePlaying || 0.0 <= engineStopTime)
            return;

        engineStopTime = engineTime;
    }

    private void Refresh()
    {
        if (false == isBoardPlaying && false == isEnginePlaying)
        {
            ResetVisual();
            return;
        }

        double board = true == isBoardPlaying ? boardTime : -1.0;
        double engine = true == isEnginePlaying ? engineTime : -1.0;

        ApplyPose(board, engine);
        SetFlash(GetFlash(board));
        SetDoor(GetDoorFrame(board));
        PlayDoorSound(board);

        if (null != airplaneFx)
            airplaneFx.Render(board, engine, engineStopTime);
    }

    private void ApplyPose(double _boardTime, double _engineTime)
    {
        Pose pose = default;

        if (0.0 <= _boardTime)
        {
            double spring = VFX_Airplane.Spring(_boardTime - VFX_Airplane.BoardShutTime, 0.55, 20.0, 5.0);
            pose.scaleX += spring * 0.040;
            pose.scaleY -= spring * 0.065;
            pose.tilt += spring * 0.010;
        }

        if (EngineMotionStart < _engineTime)
            AddEngineMotion(_engineTime, ref pose);

        double jitterX = 0.0;
        double jitterY = 0.0;
        if (0.0 < pose.shake)
        {
            int step = (int)Math.Floor((_engineTime + VFX_Airplane.EngineSeedTimeOffset) * 60.0);
            jitterX = (VFX_Airplane.Rnd(step, 1) - 0.5) * 2.0 * pose.shake * 0.55;
            jitterY = (VFX_Airplane.Rnd(step, 2) - 0.5) * 2.0 * pose.shake * 0.55;
        }

        ApplyBody(in pose, jitterX, jitterY);
        ApplyWheel(in pose, jitterX);
    }

    private void AddEngineMotion(double _time, ref Pose _pose)
    {
        bool bStopping = 0.0 <= engineStopTime;
        // 끈 뒤에는 새 콜록·펑이 없고, 점점 커지는 값은 끈 순간에서 멈춘 채 줄어든다.
        double limit = true == bStopping ? engineStopTime : double.PositiveInfinity;
        double live = Math.Min(_time, limit);
        double fade = true == bStopping ? 1.0 - VFX_Airplane.Clamp01((_time - engineStopTime) / StopFadeDuration) : 1.0;
        double shake = 0.0;

        for (int i = 0; i < VFX_Airplane.CoughTimes.Length; i++)
        {
            double start = VFX_Airplane.CoughTimes[i];
            if (start > limit)
                continue;

            double power = VFX_Airplane.CoughPowers[i];
            double spring = VFX_Airplane.Spring(_time - start, 0.34, 24.0, 5.0) * power;
            _pose.scaleX += spring * 0.016;
            _pose.scaleY -= spring * 0.022;
            _pose.tilt -= spring * 0.008;

            if (start < _time)
                shake += power * 0.7 * Math.Exp(-9.0 * (_time - start));
        }

        shake += 0.16 * Smooth((live - 0.1) / 0.4) + 0.22 * Smooth((live - VFX_Airplane.SpinTime) / 0.4);

        if (VFX_Airplane.CatchTime <= limit)
        {
            double elapsed = _time - VFX_Airplane.CatchTime;
            double spring = VFX_Airplane.Spring(elapsed, 0.8, 36.0, 6.0);
            _pose.scaleX += spring * 0.055;
            _pose.scaleY -= spring * 0.045;
            _pose.tilt += VFX_Airplane.Spring(elapsed, 0.7, 15.0, 4.5) * 0.028;

            if (0.0 < elapsed)
                shake += 1.0 * Math.Exp(-6.0 * elapsed);
        }

        // 3.0~3.6초: 앞으로 쏠렸던 기수가 돌아오고 시동 중의 떨림이 잔떨림으로 넘어간다.
        double settle = Smooth((live - 3.0) / 0.6);
        _pose.tilt += 0.010 * Smooth((live - VFX_Airplane.CatchTime + 0.1) / 0.3) * (1.0 - settle) * fade;
        _pose.shake = shake * (1.0 - settle) * fade;

        // 잔떨림: 오프로드 공회전과 같은 크기(0.008유닛 = 0.26칸)
        int step = (int)Math.Floor(_time * 60.0);
        _pose.shiftX += (VFX_Airplane.Rnd(step, 211) - 0.5) * 2.0 * 0.26 * settle * fade;
        _pose.shiftY += (VFX_Airplane.Rnd(step, 212) - 0.5) * 2.0 * 0.26 * settle * fade;
    }

    // 몸체: 중심(그림 75, 88)을 기준으로 늘리고 돌린 뒤 떨림만큼 옮긴다.
    private void ApplyBody(in Pose _pose, double _jitterX, double _jitterY)
    {
        if (null == jitterVisual)
            return;

        Vector3 scale = new Vector3((float)(1.0 + _pose.scaleX), (float)(1.0 + _pose.scaleY), 1f);
        Quaternion rotation = Quaternion.Euler(0f, 0f, (float)(-_pose.tilt * (180.0 / Math.PI)));
        Vector3 jitter = new Vector3((float)(_jitterX + _pose.shiftX) / PixelsPerUnit, -(float)(_jitterY + _pose.shiftY) / PixelsPerUnit, 0f);
        Vector3 offset = bodyPivot + jitter - rotation * Vector3.Scale(scale, bodyPivot);

        jitterVisual.localPosition = jitterBasePosition + offset;
        jitterVisual.localRotation = jitterBaseRotation * rotation;
        jitterVisual.localScale = Vector3.Scale(jitterBaseScale, scale);
    }

    // 바퀴: 땅에 붙은 채 눌리기만 하고 잔떨림은 넣지 않는다.
    private void ApplyWheel(in Pose _pose, double _jitterX)
    {
        if (null == wheel)
            return;

        double squash = -_pose.scaleY;
        Vector3 scale = new Vector3((float)(1.0 + squash * 0.5), (float)(1.0 - Math.Max(-0.05, squash) * 0.8), 1f);
        Vector3 offset = wheelPivot - Vector3.Scale(scale, wheelPivot);
        offset.x += (float)(_jitterX * 0.3) / PixelsPerUnit;

        wheel.localPosition = wheelBasePosition + offset;
        wheel.localScale = Vector3.Scale(wheelBaseScale, scale);
    }

    private static double Smooth(double _ratio)
    {
        double t = VFX_Airplane.Clamp01(_ratio);
        return t * t * (3.0 - 2.0 * t);
    }

    private static float GetFlash(double _boardTime)
    {
        double elapsed = _boardTime - VFX_Airplane.BoardShutTime;
        if (0.0 > _boardTime || 0.0 > elapsed || FlashDuration <= elapsed)
            return 0f;

        return (float)(1.0 - elapsed / FlashDuration);
    }

    // 몸체·바퀴·프로펠러에 같은 순간 같은 세기의 흰 점멸을 넣는다.
    private void SetFlash(float _amount)
    {
        if (appliedFlash == _amount)
            return;

        appliedFlash = _amount;
        flashBlock.SetFloat(flashAmountId, _amount);

        if (null != baseRenderer)
            baseRenderer.SetPropertyBlock(flashBlock);

        if (null != wheelRenderer)
            wheelRenderer.SetPropertyBlock(flashBlock);

        if (null != propellerRenderer)
            propellerRenderer.SetPropertyBlock(flashBlock);
    }

    // 0: 7칸 폭, 1: 4칸 폭, -1: 닫힘
    private static int GetDoorFrame(double _boardTime)
    {
        if (0.0 > _boardTime || VFX_Airplane.BoardShutTime <= _boardTime)
            return -1;

        return DoorNarrowTime > _boardTime ? 0 : 1;
    }

    private void SetDoor(int _frame)
    {
        if (appliedDoorFrame == _frame || null == doorRenderer)
            return;

        appliedDoorFrame = _frame;
        if (0 <= _frame && null != doorSprites && _frame < doorSprites.Length)
        {
            doorRenderer.sprite = doorSprites[_frame];
            doorRenderer.enabled = true;
            return;
        }

        doorRenderer.enabled = false;
    }

    private void PlayDoorSound(double _boardTime)
    {
        if (true == isDoorSoundPlayed || DoorSoundTime > _boardTime)
            return;

        isDoorSoundPlayed = true;
        Sound.Play(SoundID.OffroadClose, transform.position);
    }

    private void ResetVisual()
    {
        if (null != jitterVisual)
        {
            jitterVisual.localPosition = jitterBasePosition;
            jitterVisual.localRotation = jitterBaseRotation;
            jitterVisual.localScale = jitterBaseScale;
        }

        if (null != wheel)
        {
            wheel.localPosition = wheelBasePosition;
            wheel.localScale = wheelBaseScale;
        }

        SetFlash(0f);
        SetDoor(-1);

        if (null != airplaneFx)
            airplaneFx.Clear();
    }

    private void Awake()
    {
        flashBlock = new MaterialPropertyBlock();

        if (null != jitterVisual)
        {
            jitterBasePosition = jitterVisual.localPosition;
            jitterBaseRotation = jitterVisual.localRotation;
            jitterBaseScale = jitterVisual.localScale;
        }

        if (null != wheel)
        {
            wheelBasePosition = wheel.localPosition;
            wheelBaseScale = wheel.localScale;
        }
    }

    private void LateUpdate()
    {
        if (false == isBoardPlaying && false == isEnginePlaying)
            return;

        int frame = Time.frameCount;

        // 시작한 프레임은 0초 그림을 그대로 둔다.
        if (true == isBoardPlaying && boardStartFrame != frame)
        {
            boardTime += Time.deltaTime;
            isBoardPlaying = BoardEffectDuration > boardTime;
        }

        if (true == isEnginePlaying && engineStartFrame != frame)
        {
            engineTime += Time.deltaTime;
            isEnginePlaying = 0.0 > engineStopTime || engineStopTime + StopTailDuration > engineTime;
        }

        Refresh();
    }

    private void OnDisable()
    {
        isBoardPlaying = false;
        isEnginePlaying = false;
        engineStopTime = -1.0;
        ResetVisual();
    }
}
