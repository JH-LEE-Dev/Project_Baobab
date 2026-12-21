using UnityEngine;

/// <summary>
/// 강아지/밥그릇을 상호작용했을 때의 "흰색 + 뽀잉" 연출과, 짖을 때의 "콩" 연출.
/// 이 컴포넌트가 붙은 Transform(발밑 기준점)을 세로로 눌렀다 튀게 하고, 등록된 렌더러를 하얗게 번쩍인다.
/// 곡선은 전리품 기둥의 성장 연출(LootDisplayObject.StartGrowthPop)과 같은 방식이다.
/// 번쩍임은 Custom-Sprite-Default 재질의 _FlashAmount를 MaterialPropertyBlock으로 올린다.
///
/// 픽셀 그림을 소수 배율로 누르면 셰이더의 픽셀 스냅이 있어도 텍셀 줄이 빠지거나 겹쳐 눈·무늬가 깨진다.
/// 그래서 눌림·늘임은 완전히 하얀 동안(flashHold)에만 보여 주고(실루엣만 보임), 색이 돌아오기 시작할 때는 크기를 정확히 1로 되돌린다.
/// 하얀 동안에도 월드 칸 중심이 텍셀 경계에 거의 정확히 걸리면 같은 칸 안의 화면 픽셀이 부동소수점 오차로 서로 다른 텍셀을 읽어
/// 칸이 1화면픽셀 두께로 갈라진다(외곽선 위 가는 줄). 눌리는 동안에는 기준점을 크기 1에서와 같은 그림이 나오는 칸 자리로 맞추고,
/// 크기를 칸 중심이 텍셀 경계에서 충분히 떨어지는 값으로 아주 조금(최대 ±maxScaleNudge) 비켜 이를 막는다.
/// 짖을 때의 콩 연출은 크기를 바꾸지 않고 텍셀(1/32) 단위로만 튄다.
/// </summary>
public class PuppyPopEffect : MonoBehaviour
{
    private static readonly int FlashAmountID = Shader.PropertyToID("_FlashAmount");

    // 월드 픽셀 칸 크기(셰이더의 ppu = 32와 같다).
    private const float PixelsPerUnit = 32f;
    // 셰이더가 칸 안에서 텍셀을 읽는 자리(칸 단위). 칸 중심(0.5)에서 1/300칸 비켜 읽는다.
    // 칸 맞춤 셰이더들의 worldDelta 보정값(1 / 300)과 같아야 한다(근거는 Custom-Sprite-Default.shader).
    private const float CellSampleOffset = 0.5f + 1f / 300f;
    // 칸 중심이 텍셀 경계에서 이만큼(텍셀 단위) 떨어져 있어야 안전한 크기로 본다.
    // 셰이더 UV 계산의 부동소수점 오차(마을 좌표에서 약 1e-5텍셀)보다 충분히 크고, 검사하는 칸이 많아도 가까운 크기를 찾을 수 있을 만큼 작게 잡는다.
    private const float SafeTexelMargin = 0.002f;
    // 안전한 크기를 찾을 때 한 번에 옮기는 폭.
    private const float ScaleNudgeStep = 0.0005f;
    // 칸 중심을 검사할 범위(기준점에서 칸 수). 스프라이트 한 장(32텍셀)과 외곽선을 넉넉히 덮는다.
    private const int CellCheckRange = 80;

    [SerializeField, Tooltip("완전히 흰색으로 유지하는 시간(초). 눌림·늘임은 이 동안에만 보이고, 이후 크기 1에서 flashDuration까지 원래 색으로 풀린다.")]
    private float flashHold = 0.1f;
    [SerializeField, Tooltip("흰색으로 번쩍였다가 원래 색으로 돌아오기까지의 시간(초).")]
    private float flashDuration = 0.3f;
    [SerializeField, Tooltip("뽀잉 출렁임 곡선의 길이(초). 감쇠가 이 시간에 0이 되도록 맞춘다. 실제로 보이는 것은 flashHold까지다.")]
    private float popDuration = 0.265f;
    [SerializeField, Range(0f, 0.5f), Tooltip("처음 눌리는 세로 비율. 0.25면 세로가 75%까지 눌렸다가 튄다.")]
    private float popAmplitude = 0.25f;
    [SerializeField, Range(0f, 1f), Tooltip("세로 변화에 맞춰 가로가 반대로 변하는 비율(부피감).")]
    private float popWidthRatio = 0.6f;
    [SerializeField, Tooltip("초당 출렁임 횟수.")]
    private float popFrequency = 6.8f;
    [SerializeField, Tooltip("출렁임이 잦아드는 빠르기. 클수록 빨리 멈춘다.")]
    private float popDamping = 10.2f;
    [SerializeField, Range(0f, 0.05f), Tooltip("칸 갈라짐을 피하려고 크기를 비킬 수 있는 최대 폭.")]
    private float maxScaleNudge = 0.02f;

    [Header("Hop (짖을 때 콩 튀어오름, 번쩍임 없음)")]
    [SerializeField, Tooltip("튀어올랐다 내려오는 전체 시간(초).")]
    private float hopDuration = 0.22f;
    [SerializeField, Min(0), Tooltip("튀어오르는 높이(텍셀 수).")]
    private int hopPixels = 3;

    private SpriteRenderer[] flashRenderers;
    private MaterialPropertyBlock mpb;

    private Vector3 baseLocalScale = Vector3.one;
    private Vector3 baseLocalPosition = Vector3.zero;
    private float elapsed = 0f;
    private bool bPlaying = false;
    private bool bHop = false;

    public void Initialize(SpriteRenderer[] _flashRenderers)
    {
        flashRenderers = _flashRenderers;
        baseLocalScale = transform.localScale;
        baseLocalPosition = transform.localPosition;
        mpb = new MaterialPropertyBlock();
    }

    /// <summary>상호작용 연출: 흰색으로 번쩍이며 눌렸다 튄다.</summary>
    public void Play()
    {
        Restart(false);
    }

    /// <summary>짖을 때의 연출: 번쩍임 없이 콩 튀어오른다.</summary>
    public void PlayHop()
    {
        Restart(true);
    }

    private void Restart(bool _bHop)
    {
        if (true == bPlaying)
        {
            ResetTransform();
            SetFlash(0f);
        }

        bHop = _bHop;
        elapsed = 0f;
        bPlaying = true;
    }

    public void Stop()
    {
        if (false == bPlaying) return;

        bPlaying = false;
        ResetTransform();
        SetFlash(0f);
    }

    private void ResetTransform()
    {
        transform.localScale = baseLocalScale;
        transform.localPosition = baseLocalPosition;
    }

    private void SetFlash(float _amount)
    {
        if (null == flashRenderers || null == mpb) return;

        for (int i = 0; i < flashRenderers.Length; i++)
        {
            SpriteRenderer _renderer = flashRenderers[i];
            if (null == _renderer) continue;

            _renderer.GetPropertyBlock(mpb);
            mpb.SetFloat(FlashAmountID, _amount);
            _renderer.SetPropertyBlock(mpb);
        }
    }

    private void LateUpdate()
    {
        if (false == bPlaying) return;

        if (true == bHop)
        {
            UpdateHop();
            return;
        }

        float _t = elapsed;
        if (flashDuration <= _t)
        {
            Stop();
            return;
        }

        float _flash = _t < flashHold ? 1f : 1f - Mathf.Clamp01((_t - flashHold) / Mathf.Max(0.0001f, flashDuration - flashHold));
        SetFlash(_flash * _flash);

        if (_t < flashHold)
        {
            // 세로로 눌린 채 시작해 감쇠 진동하며 1로 돌아온다. 끝에서 정확히 1이 되도록 남은 시간 비율을 곱한다.
            float _a = 0f;
            if (_t < popDuration)
            {
                float _remain = 1f - _t / popDuration;
                _a = -popAmplitude * Mathf.Exp(-popDamping * _t) * Mathf.Cos(2f * Mathf.PI * popFrequency * _t) * _remain;
            }

            ApplySquash(1f - _a * popWidthRatio, 1f + _a);
        }
        else
        {
            // 색이 돌아오는 동안은 그림이 깨지지 않도록 크기 1, 원래 자리.
            ResetTransform();
        }

        elapsed += Time.deltaTime;
    }

    // 눌림·늘임을 적용한다. 기준점을 칸에 맞추고 크기를 안전한 값으로 비켜 칸 갈라짐을 막는다.
    private void ApplySquash(float _scaleX, float _scaleY)
    {
        Transform _parent = transform.parent;
        SpriteRenderer _reference = null != flashRenderers && 0 < flashRenderers.Length ? flashRenderers[0] : null;
        Sprite _sprite = null != _reference ? _reference.sprite : null;

        // 기준 렌더러가 바로 아래 자식이 아니거나 칸 크기가 다른 그림이면 맞추지 않고 그대로 누른다.
        if (null == _sprite || _reference.transform.parent != transform || Mathf.Abs(_sprite.pixelsPerUnit - PixelsPerUnit) > 0.001f
            || baseLocalScale != Vector3.one || (null != _parent && _parent.lossyScale != Vector3.one))
        {
            transform.localPosition = baseLocalPosition;
            transform.localScale = Vector3.Scale(baseLocalScale, new Vector3(_scaleX, _scaleY, 1f));
            return;
        }

        Vector3 _baseWorld = null != _parent ? _parent.TransformPoint(baseLocalPosition) : baseLocalPosition;

        // 크기 1일 때 텍셀 0번 경계가 기준점에서 떨어진 거리(월드). 좌우 반전은 몸통 Transform 가로 스케일로 한다.
        Transform _body = _reference.transform;
        float _flipX = _body.localScale.x < 0f ? -1f : 1f;
        float _edgeX = _body.localPosition.x - _flipX * _sprite.pivot.x / PixelsPerUnit;
        float _edgeY = _body.localPosition.y - _sprite.pivot.y / PixelsPerUnit;

        float _anchorX = AlignAnchor(_baseWorld.x, _edgeX);
        float _anchorY = AlignAnchor(_baseWorld.y, _edgeY);
        float _safeX = PickSafeScale(_scaleX, _edgeX * PixelsPerUnit);
        float _safeY = PickSafeScale(_scaleY, _edgeY * PixelsPerUnit);

        Vector3 _alignedWorld = new Vector3(_anchorX, _anchorY, _baseWorld.z);
        transform.localPosition = null != _parent ? _parent.InverseTransformPoint(_alignedWorld) : _alignedWorld;
        transform.localScale = new Vector3(_safeX, _safeY, 1f);
    }

    // 크기 1에서 그림이 그대로이면서 칸 중심이 텍셀 중심에 오도록 기준점을 반 칸 안에서 옮긴다.
    // 셰이더는 칸 m의 (m + c) / 32(c = CellSampleOffset)에서 텍셀을 읽는다. 텍셀 경계가 기준점 + _edge + k / 32이면
    // 읽는 텍셀은 floor(m + c - a)(a = (기준점 + _edge) * 32)라서, a를 n = -floor(c - a)로 바꿔도 결과가 같다.
    private static float AlignAnchor(float _anchor, float _edge)
    {
        float _a = (_anchor + _edge) * PixelsPerUnit;
        float _n = -Mathf.Floor(CellSampleOffset - _a);
        return _n / PixelsPerUnit - _edge;
    }

    // _scale에서 가장 가까운, 모든 칸 중심이 텍셀 경계에서 SafeTexelMargin 이상 떨어지는 크기를 고른다.
    private float PickSafeScale(float _scale, float _edgeTexels)
    {
        if (Mathf.Approximately(_scale, 1f)) return 1f;

        int _steps = Mathf.CeilToInt(maxScaleNudge / ScaleNudgeStep);
        for (int i = 0; i <= _steps * 2; i++)
        {
            int _k = (i + 1) / 2;
            float _candidate = _scale + (0 == (i & 1) ? -_k : _k) * ScaleNudgeStep;
            if (_candidate <= 0f) continue;
            if (SafeTexelMargin <= GetTexelMargin(_candidate, _edgeTexels)) return _candidate;
        }

        return _scale;
    }

    // 기준점이 칸에 맞춰졌을 때, 크기 _scale에서 셰이더가 읽는 자리가 텍셀 경계에 가장 가까이 가는 거리(텍셀 단위).
    // 기준점 정렬 뒤 칸 j(기준점 기준)에서 읽는 텍셀 좌표는 (j + c + e) / s - e이다(c = CellSampleOffset, e = _edgeTexels).
    // 텍셀 0번 경계에서 그림은 반전이 없으면 + 쪽, 좌우 반전이면 - 쪽으로 32텍셀 펼쳐지므로 양쪽을 다 본다(외곽선 1칸 포함).
    private static float GetTexelMargin(float _scale, float _edgeTexels)
    {
        float _margin = 0.5f;
        for (int j = -CellCheckRange; j <= CellCheckRange; j++)
        {
            float _q = (j + CellSampleOffset + _edgeTexels) / _scale - _edgeTexels;
            if (_q < -34f || _q > 34f) continue;

            float _distance = Mathf.Abs(_q - Mathf.Round(_q));
            if (_distance < _margin) _margin = _distance;
        }

        return _margin;
    }

    // 0 → 위 → 0으로 한 번 튀는 높이를 텍셀 단위로 맞춰 돌려준다.
    private static float GetHopOffset(float _t, float _duration, int _pixels)
    {
        if (_duration <= 0f || _t >= _duration) return 0f;

        float _wave = Mathf.Sin(Mathf.PI * _t / _duration);
        return Mathf.Round(_pixels * _wave) / PixelsPerUnit;
    }

    private void UpdateHop()
    {
        if (elapsed >= hopDuration)
        {
            Stop();
            return;
        }

        transform.localPosition = baseLocalPosition + new Vector3(0f, GetHopOffset(elapsed, hopDuration, hopPixels), 0f);

        elapsed += Time.deltaTime;
    }

    private void OnDisable()
    {
        Stop();
    }
}
