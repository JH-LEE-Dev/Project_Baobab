using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 새 게임+ 엔딩의 프로펠러기(Airplane 프리팹)를 마을과 엔딩 씬에서 움직이는 껍데기. 실행 중에 프리팹을 만들고 이 컴포넌트를 붙인다.
/// 탑승·시동 연출과 소리는 프리팹의 AirplaneMotion·AirplaneEngine·VFX_Airplane이 맡고, 여기서는 자리·정렬·바퀴·높이·외곽선·번쩍임만 맡는다.
/// 기준점은 바퀴가 닿는 땅이다. 떠오르면 몸체만 올라가고 그림자와 바닥 먼지는 땅에 남는다.
/// </summary>
public sealed class NGPlusAirplane : MonoBehaviour
{
    // 본편 CustomSortable과 같은 정렬 정밀도(-y × 100)
    private const float SortPrecision = 100f;
    // 뜬 비행기가 앞줄 나무보다 앞에 그려지도록 높이 1유닛마다 앞당기는 줄 수(월드)
    private const float SortPerHeight = 3f;
    // 바퀴 한 바퀴(0.5초 클립)가 어울리는 속도. 빠를수록 애니메이션을 빨리 돌린다.
    private const float WheelBaseSpeed = 2.5f;
    private const float WheelMaxRate = 3f;
    private const float RollingThreshold = 0.05f;

    // 나타날 때의 번쩍임·뽀잉. 전리품 기둥·소풍 바구니 전환과 같은 값이다.
    private const float RevealFlashHold = 0.05f;
    private const float RevealFlashDuration = 0.3f;
    private const float RevealPopDuration = 0.6f;
    private const float RevealPopAmplitude = 0.2f;
    private const float RevealPopWidthRatio = 0.6f;
    private const float RevealPopFrequency = 3.5f;
    private const float RevealPopDamping = 6f;

    // 정렬 그룹 안에서 외곽선이 놓이는 자리(바퀴 0·뒤 이펙트 -1보다 뒤)
    private const int OutlineWriterOrder = -3;
    private const int OutlineOrder = -2;

    private static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");
    private static readonly int RollingHash = Animator.StringToHash("bRolling");

    private AirplaneEngine engine;
    private AirplaneMotion motion;
    private SortingGroup sortingGroup;
    private Transform visual;
    private Transform fxBack;
    private Transform fxFront;
    private Animator wheelAnimator;
    private SpriteRenderer baseRenderer;
    private SpriteRenderer[] bodyRenderers;
    private GameObject outlineRoot;
    private GameObject wheelOutlineRoot;
    private MaterialPropertyBlock flashBlock;
    private Coroutine revealCoroutine;
    private float height;
    private bool bRolling;

    public bool IsBoarding => null != motion && motion.IsBoarding;
    public int SortingLayerId => null != sortingGroup ? sortingGroup.sortingLayerID : 0;
    public int SortingOrder => null != sortingGroup ? sortingGroup.sortingOrder : 0;
    /// <summary>몸체 그림이 차지하는 월드 영역(그림자 제외). 앞쪽 나무가 가리는지, 화면 밖으로 나갔는지 볼 때 쓴다.</summary>
    public Bounds BodyBounds => null != baseRenderer ? baseRenderer.bounds : new Bounds(transform.position, Vector3.zero);

    public static NGPlusAirplane Create(NGPlusEndingSet _set, Transform _parent, Vector3 _ground)
    {
        if (null == _set || null == _set.airplanePrefab) return null;

        GameObject go = Instantiate(_set.airplanePrefab, _ground, Quaternion.identity, _parent);
        go.name = "NGPlusAirplane";
        NGPlusAirplane airplane = go.AddComponent<NGPlusAirplane>();
        airplane.Setup(_set);
        airplane.SetPose(_ground, 0f, 0f);
        return airplane;
    }

    private void Setup(NGPlusEndingSet _set)
    {
        engine = GetComponent<AirplaneEngine>();
        motion = GetComponent<AirplaneMotion>();
        sortingGroup = GetComponentInChildren<SortingGroup>(true);
        visual = transform.Find("Visual");
        if (null == visual) return;

        fxBack = visual.Find("FxBack");
        fxFront = visual.Find("FxFront");
        Transform body = visual.Find("JitterVisual");
        Transform wheel = visual.Find("Wheel");
        if (null != wheel) wheelAnimator = wheel.GetComponentInChildren<Animator>(true);
        Transform baseTransform = null != body ? body.Find("Base") : null;
        if (null != baseTransform) baseRenderer = baseTransform.GetComponent<SpriteRenderer>();
        bodyRenderers = visual.GetComponentsInChildren<SpriteRenderer>(true);

        BuildOutline(_set, body, wheel);
    }

    /// <summary>땅 위 자리·높이·달리는 속도. 매 프레임 불러도 된다.</summary>
    public void SetPose(Vector3 _ground, float _height, float _speed)
    {
        transform.position = _ground;
        height = Mathf.Max(0f, _height);

        if (null != visual) visual.localPosition = new Vector3(0f, height, 0f);
        Vector3 fxOffset = new Vector3(0f, -height, 0f);
        if (null != fxBack) fxBack.localPosition = fxOffset;
        if (null != fxFront) fxFront.localPosition = fxOffset;

        if (null != sortingGroup)
        {
            sortingGroup.sortingOrder = -Mathf.RoundToInt((_ground.y - height * SortPerHeight) * SortPrecision);
        }

        SetRolling(_speed);
    }

    /// <summary>기수를 드는 각도(도). 뜰 때만 쓴다.</summary>
    public void SetPitch(float _degrees)
    {
        if (null != visual) visual.localRotation = Quaternion.Euler(0f, 0f, _degrees);
    }

    private void SetRolling(float _speed)
    {
        if (null == wheelAnimator || false == wheelAnimator.isActiveAndEnabled) return;

        bool bRoll = _speed > RollingThreshold;
        if (bRoll != bRolling)
        {
            bRolling = bRoll;
            wheelAnimator.SetBool(RollingHash, bRoll);
        }

        wheelAnimator.speed = bRoll ? Mathf.Clamp(_speed / WheelBaseSpeed, 0.4f, WheelMaxRate) : 1f;
    }

    public void PlayBoarding()
    {
        if (null != motion) motion.PlayBoarding();
    }

    public void StartEngine()
    {
        if (null != engine) engine.StartEngine();
    }

    /// <summary>이미 시동이 걸려 달리던 상태로 켠다(시동음·콜록거림 없음).</summary>
    public void StartEngineRunning(float _volume)
    {
        if (null == engine) return;

        engine.SetVolumeScale(_volume);
        engine.StartEngineRunning();
    }

    public void SetEngineVolume(float _volume)
    {
        if (null != engine) engine.SetVolumeScale(_volume);
    }

    /// <summary>바닥 먼지를 그만 일으킨다(이미 난 먼지는 제 시간에 사라진다). 땅에서 떨어질 때 부른다.</summary>
    public void StopGroundDust()
    {
        if (null != motion) motion.StopWash();
    }

    #region Outline

    // 본편 차와 같은 상호작용 외곽선(스텐실 쓰기 + 외곽선). 시동 전 멈춘 그림에만 쓴다.
    private void BuildOutline(NGPlusEndingSet _set, Transform _body, Transform _wheel)
    {
        if (null == _set.outlineWriterMaterial || null == _set.outlineMaterial) return;

        outlineRoot = BuildOutlineOf(_set, _body);
        wheelOutlineRoot = BuildOutlineOf(_set, _wheel);
        SetOutline(false);
    }

    private static GameObject BuildOutlineOf(NGPlusEndingSet _set, Transform _source)
    {
        if (null == _source) return null;

        SpriteRenderer[] sources = _source.GetComponentsInChildren<SpriteRenderer>(true);
        GameObject root = new GameObject("NGPlusOutline");
        root.transform.SetParent(_source, false);
        for (int i = 0; i < sources.Length; i++)
        {
            SpriteRenderer source = sources[i];
            if (false == source.enabled || null == source.sprite) continue; // 문은 탈 때만 보인다

            AddOutlineLayer(root.transform, source, _set.outlineWriterMaterial, OutlineWriterOrder);
            AddOutlineLayer(root.transform, source, _set.outlineMaterial, OutlineOrder);
        }

        return root;
    }

    private static void AddOutlineLayer(Transform _root, SpriteRenderer _source, Material _material, int _order)
    {
        GameObject go = new GameObject(_source.name);
        go.layer = _source.gameObject.layer;
        go.transform.SetParent(_root, false);
        go.transform.SetPositionAndRotation(_source.transform.position, _source.transform.rotation);

        SpriteRenderer copy = go.AddComponent<SpriteRenderer>();
        copy.sprite = _source.sprite;
        copy.sharedMaterial = _material;
        copy.sortingLayerID = _source.sortingLayerID;
        copy.sortingOrder = _order;
    }

    public void SetOutline(bool _bActive)
    {
        if (null != outlineRoot && outlineRoot.activeSelf != _bActive) outlineRoot.SetActive(_bActive);
        if (null != wheelOutlineRoot && wheelOutlineRoot.activeSelf != _bActive) wheelOutlineRoot.SetActive(_bActive);
    }

    #endregion

    #region Reveal

    /// <summary>방금 바뀌어 나타났을 때: 하얗게 번쩍이며 뽀잉 튄다.</summary>
    public void PlayRevealPop()
    {
        StopRevealPop();
        revealCoroutine = StartCoroutine(RevealPopRoutine());
    }

    private IEnumerator RevealPopRoutine()
    {
        float time = 0f;
        while (time < RevealPopDuration)
        {
            float flash = time <= RevealFlashHold ? 1f : 1f - Mathf.Clamp01((time - RevealFlashHold) / (RevealFlashDuration - RevealFlashHold));
            SetFlash(flash * flash);

            float remain = 1f - time / RevealPopDuration;
            float stretch = -RevealPopAmplitude * Mathf.Exp(-RevealPopDamping * time) * Mathf.Cos(2f * Mathf.PI * RevealPopFrequency * time) * remain;
            if (null != visual) visual.localScale = new Vector3(1f - stretch * RevealPopWidthRatio, 1f + stretch, 1f);

            yield return null;
            time += Time.deltaTime;
        }

        revealCoroutine = null;
        ResetReveal();
    }

    /// <summary>번쩍임·뽀잉을 멈추고 제 모습으로 돌린다(탑승 연출이 같은 그림을 쓰므로 타기 전에 부른다).</summary>
    public void StopRevealPop()
    {
        if (null == revealCoroutine) return;

        StopCoroutine(revealCoroutine);
        revealCoroutine = null;
        ResetReveal();
    }

    private void ResetReveal()
    {
        SetFlash(0f);
        if (null != visual) visual.localScale = Vector3.one;
    }

    private void SetFlash(float _amount)
    {
        if (null == bodyRenderers) return;
        if (null == flashBlock) flashBlock = new MaterialPropertyBlock();

        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            if (null == bodyRenderers[i]) continue;
            bodyRenderers[i].GetPropertyBlock(flashBlock);
            flashBlock.SetFloat(FlashAmountId, _amount);
            bodyRenderers[i].SetPropertyBlock(flashBlock);
        }
    }

    private void OnDisable()
    {
        StopRevealPop();
    }

    #endregion
}
