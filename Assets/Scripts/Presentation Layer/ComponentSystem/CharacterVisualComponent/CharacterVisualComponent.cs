using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

public class CharacterVisualComponent : MonoBehaviour
{
    // 외부 의존성
    private IEnvironmentProvider environmentProvider;

    // 내부 의존성 (컴포넌트 및 오브젝트)
    private SpriteRenderer sr;
    private SpriteRenderer onWaterSR;
    private SpriteRenderer shadowSR;
    private Shadow shadowObject;
    private VFXComponent vfxComponent;

    [SerializeField] private GameObject faceObject;
    [SerializeField] private GameObject faceObjectBlink;
    [SerializeField] private GameObject onWaterFaceObject;
    [SerializeField] private GameObject onWaterFaceObjectBlink;

    // 내부 의존성 (Face)
    private SpriteRenderer faceSR;
    private SpriteRenderer faceBlinkSR;
    private SpriteRenderer onWaterFaceSR;
    private SpriteRenderer onWaterFaceBlinkSR;

    // 상태 및 데이터
    private bool bIsUnderShadow = false;
    private float shadowLerp = 0f;
    // UpdateCharacterColor가 마지막으로 적용한 색/얼굴 레이어 상태. 같으면 렌더러 세터를 건너뛴다(색은 이 메서드만, 얼굴 레이어는 이 컴포넌트만 쓴다).
    private Color appliedShadowColor = new Color(float.NaN, float.NaN, float.NaN, float.NaN);
    private int appliedFaceLayerState = -1;
    private float currentFadeDuration = 0.3f;
    private Color normalColor = Color.white;
    private Color shadowTint = new Color(0.6f, 0.6f, 0.7f, 1f);
    private float currentFacingAngle = 0f;
    private bool bInHub = true;

    // Sorting Layer 관련 데이터
    private int originalFaceSortingLayer;
    private int originalFaceBlinkSortingLayer;
    private int originalOnWaterFaceSortingLayer;
    private int originalOnWaterFaceBlinkSortingLayer;
    private int defaultSortingLayerId;

    // 눈 깜빡임 타이머 데이터
    private float blinkTimer = 0f;
    private float nextBlinkInterval = 3f;
    private const float blinkDuration = 0.15f;
    private bool isBlinking = false;
    private int currentBlinkCountInSequence = 1;
    private const float blinkGapDuration = 0.05f;

    private CustomSortable customSortable;

    [SerializeField] private GameObject characterVisualComponent;

    // Base Visuals(몸통/팔 등)와 OnWater Visuals(수면 반사)를 함께 감싸는 최상위 "Visuals" 루트.
    // 아이템 획득 뽀잉 연출은 이 오브젝트 전체를 스케일링해서 적용한다(Character.characterVisualObjects와 동일한 대상).
    [SerializeField] private GameObject visualsRoot;
    private Vector3 visualsRootOriginalScale = Vector3.one;
    private float itemAcquireBounceTime = 1f;
    private const float ITEM_ACQUIRE_BOUNCE_DURATION = 0.2f;

    private CharacterAnimator characterAnimator;
    private bool bIsInitialized = false;

    // 하얀 플래시 연출 (TreeVisualComponent.PlayHitFlash와 동일한 방식: _FlashAmount를
    // MaterialPropertyBlock으로 조작해 SRP 배칭을 깨지 않는다). 사망/아이템 획득 등 상황별로
    // 지속시간·커브만 다르게 재생 - 한 번에 하나만 재생되면 되므로 코루틴 핸들을 공유한다.
    [SerializeField] private float deathFlashDuration = 0.3f;
    [SerializeField] private AnimationCurve deathFlashCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
    [SerializeField] private float itemAcquireFlashDuration = 0.12f;
    [SerializeField] private AnimationCurve itemAcquireFlashCurve = AnimationCurve.EaseInOut(0f, 0.6f, 1f, 0f);
    private static readonly int FlashAmountID = Shader.PropertyToID("_FlashAmount");
    private static readonly int FlashColorID = Shader.PropertyToID("_FlashColor");
    // 용암 빛을 받는 렌더러 표시(Custom-Sprite-Default-NoSnap). x = 켜짐, y = 렌더러 기준점에서 발밑까지 높이.
    // 용암 빛이 꺼진 스테이지에서는 셰이더가 아무것도 칠하지 않으므로 항상 켜 둔다.
    private static readonly int LavaGlowReceiverID = Shader.PropertyToID("_LavaGlowReceiver");
    private MaterialPropertyBlock flashMPB;
    // 지금 재생 중인 플래시 색. 평소(사망·획득)는 하양, 열기에 맞았을 때만 그을린 색이다.
    private Color currentFlashColor = Color.white;
    [SerializeField] private float scorchFlashDuration = 0.3f;
    [SerializeField] private AnimationCurve scorchFlashCurve = AnimationCurve.EaseInOut(0f, 0.75f, 1f, 0f);
    [SerializeField] private Color scorchFlashColor = new Color(0.32f, 0.1f, 0.04f, 1f);
    private Coroutine flashCoroutine;
    private SpriteRenderer currentExtraRenderer;

    // 무적 깜빡임(나무 열기에 맞은 뒤 무적 시간 동안). 몸통·얼굴·수면 반사·무기를 이 간격(초)마다 반투명(InvulnerableBlinkAlpha)과
    // 원래 모습으로 번갈아 바꾼다. 셰이더 _Color 알파를 MaterialPropertyBlock으로 내린다 - 렌더러 enabled(수면 전환·눈 깜빡임이 씀),
    // SpriteRenderer.color(그늘 색), forceRenderingOff(화면을 덮는 UI가 씀)와 겹치지 않는다. 그림자는 그대로 둔다.
    private const float InvulnerableBlinkInterval = 0.1f;
    private const float InvulnerableBlinkAlpha = 0.35f;
    private static readonly int ColorID = Shader.PropertyToID("_Color");
    private bool bInvulnerableBlinking;
    private bool bInvulnerableHidden;
    private float invulnerableBlinkElapsed;
    private SpriteRenderer invulnerableBlinkExtraRenderer;

    // Character.cs 컴파일 호환성 유지용 (혹시 외부에서 사용되는 경우 대비)
    public Animator Anim => null;

    // 대시 잔상. 대시하는 동안 일정 간격마다 Base Visuals(몸통·팔·얼굴)의 지금 모습을 고스트 색으로 한 장씩 남긴다.
    // 잔상은 처음 대시할 때 링 버퍼로 만들어 두고 돌려 쓴다(DashAfterimage 참고).
    // 찍기는 LateUpdate에서 한다 - 몸통 스프라이트(Character.Update → UpdateVisuals)와 팔 회전(ArmComponent.Update)이
    // 이번 프레임 값으로 바뀐 뒤에 찍어야 몸통과 팔이 어긋나지 않는다.
    private DashAfterimage[] dashAfterimages;
    private int nextDashAfterimageIndex;
    private SpriteRenderer[] dashAfterimageSources;
    // 링 버퍼를 늘릴 때 기존 잔상과 같은 머티리얼로 만들기 위해 처음 만들 때의 머티리얼을 기억한다
    private Material dashAfterimageMaterial;
    private SortingGroup dashAfterimageSortingGroup;
    private bool bDashAfterimageEmitting = false;
    // 대시 시작 자리의 첫 장. 대시는 물리 틱에서 시작해 몸통 스프라이트가 아직 바뀌기 전이므로, 다음 LateUpdate에서
    // 바뀐 모습을 찍고 시작 자리로 옮겨 남긴다. 대시가 그 전에 끝나도(시작하자마자 벽) 한 장은 남긴다.
    private bool bDashAfterimageFirstPending = false;
    private Vector3 dashAfterimageStartPosition;
    private float dashAfterimageTimer;
    private float dashAfterimageInterval;
    private float dashAfterimageFadeDuration;
    private float dashAfterimageStartAlpha;
    private Color dashAfterimageColor;

    #region Public Methods (Initialization & Control)

    public void Initialize(IEnvironmentProvider _environmentProvider, GameObject _onWaterAnimatorObject, Shadow _shadowObject,
        CustomSortable _customSortable)
    {
        vfxComponent = GetComponent<VFXComponent>();
        characterAnimator = GetComponent<CharacterAnimator>();

        vfxComponent.Initialize();

        environmentProvider = _environmentProvider;

        if (characterAnimator != null)
        {
            characterAnimator.Initialize(vfxComponent, environmentProvider?.tilemapDataProvider);
        }

        shadowObject = _shadowObject;
        customSortable = _customSortable;
        defaultSortingLayerId = SortingLayer.NameToID("Default");

        sr = GetComponent<SpriteRenderer>();

        if (!bIsInitialized)
        {
            if (faceObject != null)
            {
                faceSR = faceObject.GetComponent<SpriteRenderer>();
                if (faceSR != null)
                {
                    originalFaceSortingLayer = faceSR.sortingLayerID;
                }
            }

            if (faceObjectBlink != null)
            {
                faceBlinkSR = faceObjectBlink.GetComponent<SpriteRenderer>();
                if (faceBlinkSR != null)
                {
                    originalFaceBlinkSortingLayer = faceBlinkSR.sortingLayerID;
                }
            }

            if (onWaterFaceObject != null)
            {
                onWaterFaceSR = onWaterFaceObject.GetComponent<SpriteRenderer>();
                if (onWaterFaceSR != null)
                {
                    onWaterFaceSR.material.SetFloat("_DistortionAmount", 0.5f);
                    originalOnWaterFaceSortingLayer = onWaterFaceSR.sortingLayerID;
                }
            }

            if (onWaterFaceObjectBlink != null)
            {
                onWaterFaceBlinkSR = onWaterFaceObjectBlink.GetComponent<SpriteRenderer>();
                if (onWaterFaceBlinkSR != null)
                {
                    onWaterFaceBlinkSR.material.SetFloat("_DistortionAmount", 0.5f);
                    originalOnWaterFaceBlinkSortingLayer = onWaterFaceBlinkSR.sortingLayerID;
                }
            }
            bIsInitialized = true;
        }

        // 몸통·얼굴은 용암 빛을 받는다(용암 빛이 켜진 스테이지에서만 실제로 물든다).
        SetLavaGlowReceiver(sr);
        SetLavaGlowReceiver(faceSR);
        SetLavaGlowReceiver(faceBlinkSR);

        if (_onWaterAnimatorObject != null)
        {
            onWaterSR = _onWaterAnimatorObject.GetComponent<SpriteRenderer>();
            if (onWaterSR != null)
            {
                onWaterSR.material.SetFloat("_DistortionAmount", 0.5f);
            }
        }

        if (shadowObject != null)
        {
            shadowSR = shadowObject.GetComponent<SpriteRenderer>();
            shadowObject.Initialize();
        }

        if (customSortable != null)
        {
            customSortable.SetSortingGroup(characterVisualComponent.GetComponent<SortingGroup>());
        }

        if (visualsRoot != null)
        {
            // 오브젝트 풀 재사용 시(럼버잭/포터 NPC는 던전 재입장마다 Initialize()가 다시 호출됨) 이전
            // 생애에 뽀잉 연출이 채 끝나기 전에 비활성화됐다면 스케일이 일그러진 채로 멈춰있을 수 있다.
            // 그 상태를 그대로 "원래 스케일"로 새로 캐싱해버리면 왜곡이 영구적으로 고착되므로, 재확인 전에
            // 먼저 이전에 캐싱해둔 원래 스케일로 강제 복구한다(최초 1회 호출 시에는 진행 중인 연출이 없어 아무 효과 없음).
            if (itemAcquireBounceTime < ITEM_ACQUIRE_BOUNCE_DURATION)
            {
                visualsRoot.transform.localScale = visualsRootOriginalScale;
            }
            itemAcquireBounceTime = 1f;
            visualsRootOriginalScale = visualsRoot.transform.localScale;
        }
    }

    public void UpdateVisuals(bool _isMoving, bool _bInHub, bool _isDead = false)
    {
        bInHub = _bInHub;

        UpdateCharacterColor();
        
        if (!_isDead)
        {
            UpdateBlink();
        }

        // 방향 정보 추출을 위해 정밀 계산
        float shadowAngle = 0f;
        if (environmentProvider != null && environmentProvider.shadowDataProvider != null)
        {
            shadowAngle = environmentProvider.shadowDataProvider.CurrentShadowAngle;
        }

        // Animator를 쓰지 않고 CharacterAnimator로 애니메이션 업데이트 수행
        if (characterAnimator != null)
        {
            characterAnimator.UpdateAnimation(
                Time.deltaTime,
                _isMoving,
                _bInHub,
                currentFacingAngle,
                shadowAngle,
                isBlinking,
                _isDead
            );
        }

        // 수면 반사/얼굴 정렬 제어
        int dirIndex = Mathf.RoundToInt(currentFacingAngle / 45f) % 8;
        bool isFaceActive = !_isDead && (dirIndex == 0 || dirIndex == 4 || dirIndex == 5 || dirIndex == 6 || dirIndex == 7);
        // 소팅 레이어는 isFaceActive가 바뀐 프레임에만 다시 쓴다. enabled=false는 애니메이터가 매 프레임 enabled를 되돌릴 수 있으므로 그대로 매 프레임 유지한다.
        int faceLayerState = isFaceActive ? 1 : 0;
        bool bFaceLayerChanged = faceLayerState != appliedFaceLayerState;
        appliedFaceLayerState = faceLayerState;

        if (faceSR != null)
        {
            if (bFaceLayerChanged) faceSR.sortingLayerID = isFaceActive ? originalFaceSortingLayer : defaultSortingLayerId;
            if (!isFaceActive)
            {
                faceSR.enabled = false;
            }
        }
        if (faceBlinkSR != null)
        {
            if (bFaceLayerChanged) faceBlinkSR.sortingLayerID = isFaceActive ? originalFaceBlinkSortingLayer : defaultSortingLayerId;
            if (!isFaceActive)
            {
                faceBlinkSR.enabled = false;
            }
        }
        if (onWaterFaceSR != null)
        {
            if (bFaceLayerChanged) onWaterFaceSR.sortingLayerID = isFaceActive ? originalOnWaterFaceSortingLayer : defaultSortingLayerId;
            if (!isFaceActive)
            {
                onWaterFaceSR.enabled = false;
            }
        }
        if (onWaterFaceBlinkSR != null)
        {
            if (bFaceLayerChanged) onWaterFaceBlinkSR.sortingLayerID = isFaceActive ? originalOnWaterFaceBlinkSortingLayer : defaultSortingLayerId;
            if (!isFaceActive)
            {
                onWaterFaceBlinkSR.enabled = false;
            }
        }

        if (shadowObject != null)
        {
            shadowObject.ManualUpdate(
                environmentProvider.shadowDataProvider.CurrentShadowAngle,
                environmentProvider.shadowDataProvider.CurrentShadowScaleY,
                environmentProvider.shadowDataProvider.IsShadowActive && !_isDead);
        }
    }

    // 대시 박차기 먼지(CharacterAnimator가 걷기 먼지와 같은 VFX 풀로 재생한다).
    public void PlayDashKickoff(Vector2 _direction, float _distance, float _duration)
    {
        if (null != characterAnimator) characterAnimator.PlayDashKickoff(_direction, _distance, _duration);
    }

    public void FinishDashKickoff()
    {
        if (null != characterAnimator) characterAnimator.FinishDashKickoff();
    }

    // 헤이스트(이동속도 버프) 연출(CharacterAnimator가 같은 VFX 풀로 재생한다).
    public void PlayHaste()
    {
        if (null != characterAnimator) characterAnimator.PlayHaste();
    }

    public void StopHaste(bool _bImmediate = false)
    {
        if (null != characterAnimator) characterAnimator.StopHaste(_bImmediate);
    }

    public void SetFacingDirection(Vector2 _input)
    {
        if (_input.sqrMagnitude < 0.01f) return;

        float angle = Mathf.Atan2(_input.y, _input.x) * Mathf.Rad2Deg;
        if (angle < 0) angle += 360;

        currentFacingAngle = angle;
    }

    public float CurrentFacingAngle => currentFacingAngle;

    // 회전 베기처럼 방향 벡터가 아닌 각도로 직접 스프라이트 방향을 돌려야 할 때 사용 (0~360으로 정규화)
    public void SetFacingAngle(float _angle)
    {
        currentFacingAngle = Mathf.Repeat(_angle, 360f);
    }

    public void SetInShadow(bool _isInShadow, float _duration)
    {
        bIsUnderShadow = _isInShadow;
        currentFadeDuration = _duration;
    }

    public void SetOnWaterSROrder(Vector2 _position)
    {
        int order = (int)(_position.y * 100);
        if (onWaterSR != null) onWaterSR.sortingOrder = order;
        if (onWaterFaceSR != null) onWaterFaceSR.sortingOrder = order;
        if (onWaterFaceBlinkSR != null) onWaterFaceBlinkSR.sortingOrder = order;
    }

    public void SetHubState(bool _bInHub)
    {
        bInHub = _bInHub;
    }

    public void SetTilemapDataProvider(ITilemapDataProvider _tilemapDataProvider)
    {
        characterAnimator?.SetTilemapDataProvider(_tilemapDataProvider);
    }

    // OffroadContainer/캐릭터 인벤토리에 아이템이 도착했을 때(Character.PlayItemAcquireBounce와 동일한
    // 감쇠 진동 곡선)의 뽀잉 연출. LumberjackNPC/OffroadPorterNPC 등 CharacterVisualComponent를 쓰는
    // 모든 유닛이 공용으로 사용한다.
    public void PlayItemAcquireBounce()
    {
        itemAcquireBounceTime = 0f;
    }

    // 아이템 획득(흡입/포물선 도착) 시의 짧고 옅은 하얀 플래시. 사망 플래시보다 약하고 짧다.
    public void PlayItemAcquireFlash(SpriteRenderer _extraRenderer = null)
    {
        PlayFlash(itemAcquireFlashDuration, itemAcquireFlashCurve, _extraRenderer);
    }

    // 나무 열기에 맞았을 때 잠깐 그을린 색으로 깜빡인다.
    public void PlayScorchFlash(SpriteRenderer _extraRenderer = null)
    {
        PlayFlash(scorchFlashDuration, scorchFlashCurve, _extraRenderer, scorchFlashColor);
    }

    /// <summary>
    /// 이 렌더러가 용암 빛을 받게 한다(Custom-Sprite-Default-NoSnap 셰이더). 렌더러 기준점이 발밑과 다르면
    /// 그 높이 차이(월드)를 넘긴다. 플래시와 같은 MaterialPropertyBlock을 읽고 써서 서로 지우지 않는다.
    /// </summary>
    public void SetLavaGlowReceiver(SpriteRenderer _renderer, float _groundOffset = 0f)
    {
        if (_renderer == null) return;
        if (flashMPB == null) flashMPB = new MaterialPropertyBlock();

        _renderer.GetPropertyBlock(flashMPB);
        flashMPB.SetVector(LavaGlowReceiverID, new Vector4(1f, _groundOffset, 0f, 0f));
        _renderer.SetPropertyBlock(flashMPB);
    }

    #endregion

    #region Private Methods

    private void UpdateCharacterColor()
    {
        float target = bIsUnderShadow ? 1f : 0f;
        float speed = currentFadeDuration > 0 ? 1.0f / currentFadeDuration : 100f;
        shadowLerp = Mathf.MoveTowards(shadowLerp, target, Time.deltaTime * speed);
        Color finalColor = Color.Lerp(normalColor, shadowTint, shadowLerp);

        // 그림자 보간이 목표에 도달한 뒤에도 매 프레임 렌더러 6개에 같은 색을 쓰던 것을 건너뛴다(정확히 같은 값일 때만).
        if (finalColor.r == appliedShadowColor.r && finalColor.g == appliedShadowColor.g
            && finalColor.b == appliedShadowColor.b && finalColor.a == appliedShadowColor.a) return;
        appliedShadowColor = finalColor;

        if (sr != null) sr.color = finalColor;
        if (onWaterSR != null) onWaterSR.color = finalColor;
        if (faceSR != null) faceSR.color = finalColor;
        if (faceBlinkSR != null) faceBlinkSR.color = finalColor;
        if (onWaterFaceSR != null) onWaterFaceSR.color = finalColor;
        if (onWaterFaceBlinkSR != null) onWaterFaceBlinkSR.color = finalColor;
    }

    private void UpdateBlink()
    {
        blinkTimer += Time.deltaTime;

        if (blinkTimer >= nextBlinkInterval)
        {
            float sequenceTime = blinkTimer - nextBlinkInterval;

            // 1회차 깜빡임 구간
            if (sequenceTime < blinkDuration)
            {
                SetBlinkState(true);
            }
            // 깜빡임 사이의 아주 짧은 눈 뜨는 간격 (2회 깜빡임 설정 시)
            else if (currentBlinkCountInSequence == 2 && sequenceTime < blinkDuration + blinkGapDuration)
            {
                SetBlinkState(false);
            }
            // 2회차 깜빡임 구간 (2회 깜빡임 설정 시)
            else if (currentBlinkCountInSequence == 2 && sequenceTime < (blinkDuration * 2) + blinkGapDuration)
            {
                SetBlinkState(true);
            }
            // 전체 깜빡임 시퀀스 종료 시점
            else
            {
                SetBlinkState(false);
                blinkTimer = 0f;
                nextBlinkInterval = Random.Range(2f, 5f);
                currentBlinkCountInSequence = Random.Range(1, 3); // 다음 주기의 깜빡임 횟수(1~2회) 결정
            }
        }
    }

    private void SetBlinkState(bool _isBlinking)
    {
        isBlinking = _isBlinking;
    }

    // 아이템 획득 뽀잉 연출 전용 업데이트. UpdateVisuals()(외부에서 수동 호출되는 공용 로직)와는
    // 완전히 분리된, 이 컴포넌트 자체의 MonoBehaviour Update이다 - 기존 로직에 영향을 주지 않는다.
    private void Update()
    {
        UpdateItemAcquireBounce(Time.deltaTime);
        UpdateInvulnerableBlink(Time.deltaTime);
    }

    /// <summary>무적 깜빡임을 처음부터 시작한다. 맞은 순간은 원래 모습으로 시작해 간격마다 반투명/원래 모습을 바꾼다.</summary>
    public void StartInvulnerableBlink(SpriteRenderer _extraRenderer = null)
    {
        StopInvulnerableBlink();

        bInvulnerableBlinking = true;
        invulnerableBlinkElapsed = 0f;
        invulnerableBlinkExtraRenderer = _extraRenderer;
    }

    /// <summary>무적 깜빡임을 끝내고 원래 모습(불투명)으로 되돌린다. 깜빡이는 중이 아니면 아무것도 하지 않는다.</summary>
    public void StopInvulnerableBlink()
    {
        if (false == bInvulnerableBlinking) return;

        bInvulnerableBlinking = false;
        SetInvulnerableHidden(false);
        invulnerableBlinkExtraRenderer = null;
    }

    private void UpdateInvulnerableBlink(float _deltaTime)
    {
        if (false == bInvulnerableBlinking) return;

        invulnerableBlinkElapsed += _deltaTime;
        bool bHidden = 1 == ((int)(invulnerableBlinkElapsed / InvulnerableBlinkInterval) & 1);
        if (bHidden != bInvulnerableHidden) SetInvulnerableHidden(bHidden);
    }

    private void SetInvulnerableHidden(bool _bHidden)
    {
        bInvulnerableHidden = _bHidden;
        if (flashMPB == null) flashMPB = new MaterialPropertyBlock();

        Color color = _bHidden ? new Color(1f, 1f, 1f, InvulnerableBlinkAlpha) : Color.white;
        ApplyColorToRenderer(sr, color);
        ApplyColorToRenderer(faceSR, color);
        ApplyColorToRenderer(faceBlinkSR, color);
        ApplyColorToRenderer(onWaterSR, color);
        ApplyColorToRenderer(onWaterFaceSR, color);
        ApplyColorToRenderer(onWaterFaceBlinkSR, color);
        ApplyColorToRenderer(invulnerableBlinkExtraRenderer, color);
    }

    private void ApplyColorToRenderer(SpriteRenderer _renderer, Color _color)
    {
        if (_renderer == null) return;

        _renderer.GetPropertyBlock(flashMPB);
        flashMPB.SetColor(ColorID, _color);
        _renderer.SetPropertyBlock(flashMPB);
    }

    private void LateUpdate()
    {
        UpdateDashAfterimages(Time.deltaTime);
    }

    /// <summary>
    /// 대시 잔상을 찍기 시작한다. 대시 시작 자리에 한 장을 남기고(다음 LateUpdate), StopDashAfterimages까지 _interval초마다 한 장씩 더 찍는다.
    /// _emitDuration(대시 이동 시간)은 처음 잔상을 만들 때 동시에 보일 최대 장수를 정하는 데만 쓴다.
    /// </summary>
    public void StartDashAfterimages(Material _material, Color _color, float _interval, float _fadeDuration, float _startAlpha, float _emitDuration)
    {
        if (null == _material || null == characterVisualComponent) return;

        dashAfterimageInterval = Mathf.Max(_interval, 0.01f);
        dashAfterimageFadeDuration = Mathf.Max(_fadeDuration, 0.01f);
        dashAfterimageStartAlpha = _startAlpha;
        dashAfterimageColor = _color;

        EnsureDashAfterimages(_material, _emitDuration);

        bDashAfterimageEmitting = true;
        bDashAfterimageFirstPending = true;
        dashAfterimageStartPosition = transform.position;
        dashAfterimageTimer = 0f;
    }

    /// <summary>잔상 찍기를 멈춘다. 이미 남긴 잔상은 끝까지 사라진다.</summary>
    public void StopDashAfterimages()
    {
        bDashAfterimageEmitting = false;
    }

    private void EnsureDashAfterimages(Material _material, float _emitDuration)
    {
        if (null != dashAfterimages) return;

        dashAfterimageSources = characterVisualComponent.GetComponentsInChildren<SpriteRenderer>(true);
        dashAfterimageSortingGroup = characterVisualComponent.GetComponent<SortingGroup>();
        dashAfterimageMaterial = _material;

        // 한 번의 대시에서 찍는 장수 + 마지막 장이 사라질 때까지 겹치는 장수. 연속 대시로 모자라면 사라지는 중인 잔상을 덮어쓰지 않고 늘린다(EmitDashAfterimage).
        int count = Mathf.CeilToInt((Mathf.Max(_emitDuration, 0f) + dashAfterimageFadeDuration) / dashAfterimageInterval) + 1;
        dashAfterimages = new DashAfterimage[count];

        for (int i = 0; i < count; i++)
        {
            dashAfterimages[i] = CreateDashAfterimage();
        }

        nextDashAfterimageIndex = 0;
    }

    private DashAfterimage CreateDashAfterimage()
    {
        DashAfterimage afterimage = DashAfterimage.Create(dashAfterimageSources.Length, dashAfterimageMaterial);
        // 캐릭터는 씬을 넘어 재사용되므로 잔상도 씬 전환에 함께 남는다(파괴는 OnDestroy에서).
        DontDestroyOnLoad(afterimage.gameObject);
        return afterimage;
    }

    private void UpdateDashAfterimages(float _deltaTime)
    {
        if (null == dashAfterimages) return;

        if (true == bDashAfterimageFirstPending)
        {
            bDashAfterimageFirstPending = false;
            dashAfterimageTimer = 0f;
            EmitDashAfterimage(dashAfterimageStartPosition - transform.position);
        }
        else if (true == bDashAfterimageEmitting)
        {
            dashAfterimageTimer += _deltaTime;
            if (dashAfterimageTimer >= dashAfterimageInterval)
            {
                // 프레임이 길게 끊겨도 한 번에 한 장만 찍는다(같은 자리에 여러 장이 겹치지 않게).
                dashAfterimageTimer = Mathf.Min(dashAfterimageTimer - dashAfterimageInterval, dashAfterimageInterval);
                EmitDashAfterimage(Vector3.zero);
            }
        }
    }

    private void EmitDashAfterimage(Vector3 _offset)
    {
        if (null == dashAfterimages || 0 == dashAfterimages.Length) return;

        DashAfterimage afterimage = dashAfterimages[nextDashAfterimageIndex];
        // 꽉 차면(연속 대시 등) 아직 사라지는 중인 잔상을 덮어쓰지 않고 링 버퍼를 두 배로 늘린다.
        // 늘어난 칸의 잔상은 처음 만들 때와 같은 방식으로 쓸 때 하나씩 만든다.
        if (null != afterimage && true == afterimage.gameObject.activeSelf)
        {
            int oldLength = dashAfterimages.Length;
            System.Array.Resize(ref dashAfterimages, oldLength * 2);
            nextDashAfterimageIndex = oldLength;
            afterimage = null;
        }

        if (null == afterimage)
        {
            afterimage = CreateDashAfterimage();
            dashAfterimages[nextDashAfterimageIndex] = afterimage;
        }

        nextDashAfterimageIndex = (nextDashAfterimageIndex + 1) % dashAfterimages.Length;

        // 잔상은 찍힌 자리의 캐릭터 정렬값보다 한 칸 뒤에 둔다 - 시작 위치에서 캐릭터와 겹쳐도 캐릭터를 덮지 않는다.
        // 자리를 옮겨 찍는 장(_offset)은 옮긴 자리의 정렬값을 쓴다(CustomSortable과 같은 규칙, y에 대해 선형이라 차이만 더한다).
        int sortingLayerID = null != dashAfterimageSortingGroup ? dashAfterimageSortingGroup.sortingLayerID : (null != sr ? sr.sortingLayerID : 0);
        int sortingOrder = GetCharacterSortingOrder() - 1;
        if (null != customSortable && 0f != _offset.y)
        {
            sortingOrder += customSortable.ComputeSortingOrder(_offset.y) - customSortable.ComputeSortingOrder(0f);
        }

        afterimage.Show(dashAfterimageSources, _offset, sortingLayerID, sortingOrder, dashAfterimageColor, dashAfterimageStartAlpha, dashAfterimageFadeDuration);
    }

    private int GetCharacterSortingOrder()
    {
        if (null != dashAfterimageSortingGroup) return dashAfterimageSortingGroup.sortingOrder;
        return null != sr ? sr.sortingOrder : 0;
    }

    private void OnDestroy()
    {
        if (null == dashAfterimages) return;

        for (int i = 0; i < dashAfterimages.Length; i++)
        {
            if (null != dashAfterimages[i]) Destroy(dashAfterimages[i].gameObject);
        }

        dashAfterimages = null;
    }

    private void UpdateItemAcquireBounce(float _deltaTime)
    {
        if (visualsRoot == null) return;

        if (itemAcquireBounceTime >= ITEM_ACQUIRE_BOUNCE_DURATION)
        {
            if (visualsRoot.transform.localScale != visualsRootOriginalScale)
                visualsRoot.transform.localScale = visualsRootOriginalScale;
            return;
        }

        itemAcquireBounceTime += _deltaTime;
        float t = itemAcquireBounceTime / ITEM_ACQUIRE_BOUNCE_DURATION;

        // 쫀득함(Squash & Stretch) 연출: 감쇠 진동 곡선(Damped Sine Wave). OffroadContainer.UpdateBounce와 동일한 방식.
        float curve = Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * 0.3f;

        visualsRoot.transform.localScale = new Vector3(
            visualsRootOriginalScale.x * (1f + curve),
            visualsRootOriginalScale.y * (1f - curve),
            visualsRootOriginalScale.z);
    }

    #endregion

    // 캐릭터 그림자 렌더러. 루미 그림자가 표시 여부(해 그림자 꺼짐·사망·DisableShadow)와 정렬 층을 그대로 따른다.
    public SpriteRenderer ShadowRenderer => shadowSR;

    public void CharacterIsDead(bool _boolean)
    {
        if (onWaterSR != null) onWaterSR.enabled = !_boolean;
        if (onWaterFaceSR != null) onWaterFaceSR.enabled = !_boolean;
        if (onWaterFaceBlinkSR != null) onWaterFaceBlinkSR.enabled = !_boolean;
        if (shadowSR != null) shadowSR.enabled = !_boolean;
        if (faceSR != null) faceSR.enabled = !_boolean;
        if (faceBlinkSR != null) faceBlinkSR.enabled = !_boolean;
    }

    // _extraRenderer: ArmComponent(무기) 등 CharacterVisualComponent 바깥의 렌더러도 함께 반짝여야 할 때
    // Character.cs가 넘겨준다(예: 던전에 있을 때만 무기 스프라이트 렌더러를 전달).
    public void PlayDeathFlash(SpriteRenderer _extraRenderer = null)
    {
        PlayFlash(deathFlashDuration, deathFlashCurve, _extraRenderer);
    }

    private void OnDisable()
    {
        ResetFlash();
        StopInvulnerableBlink();
        bDashAfterimageEmitting = false;
        bDashAfterimageFirstPending = false;
    }

    public void ResetFlash()
    {
        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
            flashCoroutine = null;
        }
        SetFlashAmount(0f, currentExtraRenderer);
        currentExtraRenderer = null;
        currentFlashColor = Color.white;
    }

    private void PlayFlash(float _duration, AnimationCurve _curve, SpriteRenderer _extraRenderer)
    {
        PlayFlash(_duration, _curve, _extraRenderer, Color.white);
    }

    private void PlayFlash(float _duration, AnimationCurve _curve, SpriteRenderer _extraRenderer, Color _color)
    {
        if (!gameObject.activeInHierarchy) return;

        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
        }
        // 새 코루틴이 시작하자마자(같은 프레임) 첫 세기를 쓰므로 앞 플래시의 세기는 바로 덮인다.
        currentFlashColor = _color;
        currentExtraRenderer = _extraRenderer;
        flashCoroutine = StartCoroutine(FlashRoutine(_duration, _curve, _extraRenderer));
    }

    private IEnumerator FlashRoutine(float _duration, AnimationCurve _curve, SpriteRenderer _extraRenderer)
    {
        if (flashMPB == null) flashMPB = new MaterialPropertyBlock();

        float elapsed = 0f;
        while (elapsed < _duration)
        {
            float t = elapsed / _duration;
            SetFlashAmount(_curve.Evaluate(t), _extraRenderer);
            elapsed += Time.deltaTime;
            yield return null;
        }

        SetFlashAmount(0f, _extraRenderer);
        flashCoroutine = null;
        currentExtraRenderer = null;
        currentFlashColor = Color.white;
    }

    private void SetFlashAmount(float _flash, SpriteRenderer _extraRenderer)
    {
        if (flashMPB == null) flashMPB = new MaterialPropertyBlock();

        ApplyFlashToRenderer(sr, _flash);
        ApplyFlashToRenderer(faceSR, _flash);
        ApplyFlashToRenderer(faceBlinkSR, _flash);
        ApplyFlashToRenderer(onWaterFaceSR, _flash);
        ApplyFlashToRenderer(onWaterFaceBlinkSR, _flash);
        ApplyFlashToRenderer(_extraRenderer, _flash);
    }

    private void ApplyFlashToRenderer(SpriteRenderer _renderer, float _flash)
    {
        if (_renderer == null) return;

        _renderer.GetPropertyBlock(flashMPB);
        flashMPB.SetFloat(FlashAmountID, _flash);
        // 평소에는 하양(재질 기본값과 같다), 그을림 플래시 동안만 그 색이다.
        flashMPB.SetColor(FlashColorID, currentFlashColor);
        _renderer.SetPropertyBlock(flashMPB);
    }
}
