using UnityEngine;
using UnityEngine.InputSystem;
using System;

/// <summary>
/// 메인 메뉴의 배경 화면(Parallax 및 부유 효과)을 담당하는 스크립트입니다.
/// </summary>
public class UI_MainMenuBackground : MonoBehaviour
{
    [Serializable]
    public struct BackgroundLayer
    {
        [Tooltip("움직임을 적용할 대상 (예: 구름, 산, 배경 이미지)")]
        public RectTransform layerTransform;
        
        [Header("Parallax Settings")]
        [Tooltip("마우스 움직임에 따른 반응 강도 (값이 클수록 더 많이 움직임)")]
        public Vector2 parallaxMultiplier;
        
        [Header("Floating Settings")]
        [Tooltip("둥둥 떠다니는 애니메이션 활성화 여부")]
        public bool enableFloating;
        [Tooltip("자식 오브젝트들이 각각 따로 부유하게 할 것인지 여부 (구름 레이어 등에 유용)")]
        public bool independentChildrenFloating;
        [Tooltip("부유 속도")]
        public float floatingSpeed;
        [Tooltip("부유 진폭 (위아래, 좌우로 얼마나 움직일지)")]
        public Vector2 floatingAmplitude;

        // 내부 캐싱 데이터
        [HideInInspector] public Vector2 initialPosition;
        [HideInInspector] public float randomOffset; // 각 구름이 동일하게 움직이지 않도록 하는 랜덤 오프셋
        [HideInInspector] public FloatingChild[] childrenData; // 자식들 개별 이동용 캐시
    }

    public struct FloatingChild
    {
        public RectTransform transform;
        public Vector2 initialPosition;
        public float randomOffset;
    }

    [Header("Settings")]
    [SerializeField, Tooltip("배경 레이어 배열 (0번이 가장 뒤, 마지막이 가장 앞)")] 
    private BackgroundLayer[] backgroundLayers;
    
    [SerializeField, Tooltip("패럴랙스 보간 속도 (부드러운 카메라 무빙 느낌)")] 
    private float parallaxLerpSpeed = 5f;

    [SerializeField, Tooltip("화면을 끝까지 덮어야 하는 바탕 그림(섬 지도). 기준보다 세로로 긴 화면(1600×900 등)에서 위가 비면 모자란 만큼만 위로 올린다.")]
    private RectTransform coverImage;

    // 바탕 그림 덮기 상태. 위·아래 끝은 이 오브젝트(배경 루트) 로컬 좌표, 패럴랙스가 없는 쉬는 자리 기준이다.
    private RectTransform rootRect;
    private float coverBaseY;
    private float coverTopAtRest;
    private float coverBottomAtRest;
    private float coverMoveMargin;   // 바탕 그림을 함께 움직이는 레이어의 최대 세로 이동량(패럴랙스 + 부유)
    private float coverUnitScale = 1f; // 배경 루트 단위 → 바탕 그림 부모 단위
    private float appliedCoverLift;

    // 내부 상태 및 의존성
    private Vector2 currentMousePos;
    private Vector2 targetParallaxOffset;
    private Vector2 currentParallaxOffset;
    private Vector2 screenSize;
    private InputManager inputManager;
    
    private bool isInitialized = false;

    public void Initialize(InputManager _inputManager = null)
    {
        if (true == isInitialized) return;
        inputManager = _inputManager;

        // UpdateMousePosition이 매 프레임 갱신하지만, 초기 1프레임을 위해 같은 기준으로 맞춰둔다.
        screenSize = GlobalUI.GetViewRect().size;

        // 각 레이어의 초기 위치를 캐싱하고 부유 효과를 위한 랜덤 오프셋 부여
        for (int i = 0; i < backgroundLayers.Length; i++)
        {
            if (null != backgroundLayers[i].layerTransform)
            {
                backgroundLayers[i].initialPosition = backgroundLayers[i].layerTransform.anchoredPosition;
                backgroundLayers[i].randomOffset = UnityEngine.Random.Range(0f, 100f);

                if (backgroundLayers[i].enableFloating && backgroundLayers[i].independentChildrenFloating)
                {
                    int _childCount = backgroundLayers[i].layerTransform.childCount;
                    backgroundLayers[i].childrenData = new FloatingChild[_childCount];
                    for (int j = 0; j < _childCount; j++)
                    {
                        RectTransform _childRt = backgroundLayers[i].layerTransform.GetChild(j) as RectTransform;
                        if (null != _childRt)
                        {
                            backgroundLayers[i].childrenData[j] = new FloatingChild
                            {
                                transform = _childRt,
                                initialPosition = _childRt.anchoredPosition,
                                randomOffset = UnityEngine.Random.Range(0f, 100f)
                            };
                        }
                    }
                }
            }
        }

        InitializeCover();

        isInitialized = true;
    }

    /// <summary>
    /// 바탕 그림이 쉬는 자리에서 차지하는 위·아래 끝과, 그림을 함께 움직이는 레이어의 최대 이동량을 기록한다.
    /// Initialize 시점은 패럴랙스·부유가 아직 적용되기 전이라 지금 자리가 곧 쉬는 자리다.
    /// </summary>
    private void InitializeCover()
    {
        rootRect = transform as RectTransform;
        if (null == coverImage || null == rootRect) return;

        coverBaseY = coverImage.anchoredPosition.y;
        appliedCoverLift = 0f;

        Vector3[] _corners = new Vector3[4];
        coverImage.GetWorldCorners(_corners);
        coverBottomAtRest = rootRect.InverseTransformPoint(_corners[0]).y;
        coverTopAtRest = rootRect.InverseTransformPoint(_corners[1]).y;

        coverMoveMargin = 0f;
        for (int i = 0; i < backgroundLayers.Length; i++)
        {
            RectTransform _layer = backgroundLayers[i].layerTransform;
            if (null == _layer || false == coverImage.IsChildOf(_layer)) continue;
            coverMoveMargin += Mathf.Abs(backgroundLayers[i].parallaxMultiplier.y);
            if (backgroundLayers[i].enableFloating)
                coverMoveMargin += Mathf.Abs(backgroundLayers[i].floatingAmplitude.y);
        }

        float _parentScale = (null != coverImage.parent) ? coverImage.parent.lossyScale.y : 1f;
        coverUnitScale = (0f != _parentScale) ? rootRect.lossyScale.y / _parentScale : 1f;
    }

    /// <summary>
    /// 배경 루트는 화면 전체로 늘어나 있으므로 그 높이가 곧 보이는 화면 높이다. 바탕 그림 위 끝이
    /// (화면 위 끝 + 최대 이동량)에 못 미치면 모자란 만큼 올리되, 아래 끝도 덮은 채로 남는 만큼까지만 올린다.
    /// 기준(640×360)과 16:10(640×400)은 원래 자리로 충분해 0이며, 이때는 아무것도 쓰지 않는다.
    /// </summary>
    private void UpdateCoverLift()
    {
        if (null == coverImage || null == rootRect) return;

        Rect _view = rootRect.rect;
        float _need = Mathf.Ceil(_view.yMax + coverMoveMargin - coverTopAtRest);
        float _room = Mathf.Floor((_view.yMin - coverMoveMargin) - coverBottomAtRest);
        float _lift = Mathf.Max(0f, Mathf.Min(_need, _room));

        if (_lift == appliedCoverLift) return;
        appliedCoverLift = _lift;
        coverImage.anchoredPosition = new Vector2(coverImage.anchoredPosition.x, coverBaseY + _lift * coverUnitScale);
    }

    private void Update()
    {
        if (false == isInitialized) return;

        UpdateCoverLift();
        UpdateMousePosition();
        CalculateParallaxOffset();
        ApplyLayerMovements();
    }

    private void UpdateMousePosition()
    {
        // 화면 크기 변경 대비 (에디터 환경 등)
        // 카메라가 실제로 그리는 영역을 기준으로 삼는다. 크롭(Pillarbox)이 켜진 해상도에서
        // Screen 크기로 정규화하면 마우스가 화면 중앙에 있어도 패럴랙스가 중앙이 아니게 된다.
        // 크롭이 없으면 원점 (0,0), 크기 = 화면 크기라 기존 계산과 결과가 같다.
        Rect _viewRect = GlobalUI.GetViewRect();
        screenSize.x = _viewRect.width;
        screenSize.y = _viewRect.height;

        // 패드 모드이거나 마우스가 없으면 화면 중앙으로 취급 (패럴랙스 중앙 정렬)
        if (null != inputManager && true == inputManager.IsGamepadMode)
        {
            currentMousePos = screenSize * 0.5f;
        }
        // New Input System을 활용한 마우스 위치 획득 (렌더 영역 기준 좌표로 변환)
        else if (null != Mouse.current)
        {
            currentMousePos = (Vector2)Mouse.current.position.ReadValue() - _viewRect.min;
        }
        else
        {
            currentMousePos = screenSize * 0.5f; // 마우스가 없으면 중앙으로 취급
        }
    }

    private void CalculateParallaxOffset()
    {
        // 화면 중앙을 0,0으로 맞추고 해상도에 구애받지 않도록 정규화 (-1.0 ~ 1.0)
        float _normalizedX = (currentMousePos.x / screenSize.x) * 2f - 1f;
        float _normalizedY = (currentMousePos.y / screenSize.y) * 2f - 1f;

        // 마우스가 화면 밖으로 나갔을 때를 대비해 Clamp
        _normalizedX = Mathf.Clamp(_normalizedX, -1f, 1f);
        _normalizedY = Mathf.Clamp(_normalizedY, -1f, 1f);

        // 부호 반전: 마우스가 우측으로 가면 카메라도 우측으로 도는 느낌이므로, 배경은 좌측으로 이동해야 함
        targetParallaxOffset = new Vector2(-_normalizedX, -_normalizedY);

        // 부드러운 움직임을 위한 Lerp 처리
        currentParallaxOffset = Vector2.Lerp(currentParallaxOffset, targetParallaxOffset, Time.deltaTime * parallaxLerpSpeed);
    }

    private void ApplyLayerMovements()
    {
        float _currentTime = Time.time;

        for (int i = 0; i < backgroundLayers.Length; i++)
        {
            if (null == backgroundLayers[i].layerTransform)
            {
                continue;
            }

            Vector2 _layerParallax = new Vector2(
                currentParallaxOffset.x * backgroundLayers[i].parallaxMultiplier.x,
                currentParallaxOffset.y * backgroundLayers[i].parallaxMultiplier.y
            );

            if (backgroundLayers[i].enableFloating)
            {
                ApplyFloatingMovement(backgroundLayers[i], _layerParallax, _currentTime);
            }
            else
            {
                backgroundLayers[i].layerTransform.anchoredPosition = backgroundLayers[i].initialPosition + _layerParallax;
            }
        }
    }

    private void ApplyFloatingMovement(in BackgroundLayer _layer, Vector2 _layerParallax, float _currentTime)
    {
        if (_layer.independentChildrenFloating && null != _layer.childrenData)
        {
            _layer.layerTransform.anchoredPosition = _layer.initialPosition + _layerParallax;
            
            for (int j = 0; j < _layer.childrenData.Length; j++)
            {
                var _child = _layer.childrenData[j];
                if (null == _child.transform)
                {
                    continue;
                }

                float _timeWithOffset = _currentTime * _layer.floatingSpeed + _child.randomOffset;
                Vector2 _childFloating = new Vector2(
                    Mathf.Sin(_timeWithOffset) * _layer.floatingAmplitude.x,
                    Mathf.Cos(_timeWithOffset * 0.8f) * _layer.floatingAmplitude.y
                );

                _child.transform.anchoredPosition = _child.initialPosition + _childFloating;
            }
        }
        else
        {
            float _timeWithOffset = _currentTime * _layer.floatingSpeed + _layer.randomOffset;
            Vector2 _layerFloating = new Vector2(
                Mathf.Sin(_timeWithOffset) * _layer.floatingAmplitude.x,
                Mathf.Cos(_timeWithOffset * 0.8f) * _layer.floatingAmplitude.y
            );
            _layer.layerTransform.anchoredPosition = _layer.initialPosition + _layerParallax + _layerFloating;
        }
    }
}
