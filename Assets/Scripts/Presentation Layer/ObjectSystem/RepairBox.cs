using System;
using System.Collections;
using PresentationLayer.VFX;
using UnityEngine;
using UnityEngine.Tilemaps;

public class RepairBox : MonoBehaviour
{
    public event Action<bool> RepairBoxInteractStateChangedEvent;

    public CircleCollider2D col;

    private bool bCanReach = false;
    public bool bCanInteract { get; private set; }

    private int characterLayer;
    private bool bPhysicalOverlapped = false;
    private bool bLastInteractState = false;

    // RepairBox가 Active일 때만 길찾기 상 이동 불가 타일로 등록되는 발밑 ColliderTilemap
    private TilemapFootprintCollider footprintCollider;

    [Header("Visual Components")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private CustomSortable customSortable;
    [SerializeField] private GameObject outlineStencilObj;
    [SerializeField] private GameObject outlineObj;

    [Header("Repair Feedback")]
    [Tooltip("수리했을 때 모루가 하얗게 번쩍이는 시간")]
    [SerializeField] private float repairFlashDuration = 0.25f;
    [SerializeField] private AnimationCurve repairFlashCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
    [Tooltip("뽀잉(눌렸다 튀어오르는 스프링) 전체 시간")]
    [SerializeField] private float repairBounceDuration = 0.45f;
    [Tooltip("뽀잉 세기. 처음엔 옆으로 퍼지며 눌리고, 이어서 위로 늘어난다.")]
    [SerializeField] private float repairBounceAmplitude = 0.18f;
    [SerializeField] private float repairBounceFrequency = 22f;
    [SerializeField] private float repairBounceDamping = 6f;
    [Tooltip("뽀잉 기준점(그림 중심 기준 로컬 Y). 모루 받침 바닥에 두어야 땅에 붙은 채로 눌린다.")]
    [SerializeField] private float repairBounceAnchorY = -11f / 32f;

    [Header("Repair VFX (이펙트 담당이 채우는 자리)")]
    [Tooltip("수리 스파크를 재생할 VFXComponent. repairSparkTag로 등록된 이펙트가 없으면 아무것도 재생하지 않는다.")]
    [SerializeField] private VFXComponent repairVfx;
    [SerializeField] private string repairSparkTag = "RepairSpark";
    [Tooltip("스파크가 튀는 위치. 비어 있으면 모루 그림 위치를 쓴다.")]
    [SerializeField] private Transform repairSparkPoint;

    [Header("Count HUD (사용 안 함)")]
    [Tooltip("예전 사용 횟수 HUD. 모루에 사용 횟수가 없어져 띄우지 않는다(연결만 남겨 둔다).")]
    [SerializeField] private HUD_RepairKitCount countHud;

    [Header("Axe Deposit")]
    [Tooltip("도끼를 맡긴 동안 모루를 두드리는(번쩍임·뽀잉·스파크) 주기(초)")]
    [SerializeField] private float hammerInterval = 0.5f;
    [Tooltip("도끼를 맡긴 동안 1초에 회복하는 도끼 내구도(최대 내구도 대비 비율, 0.01 = 1%/s). 최대 내구도까지만 찬다. 수리 효율 특성 보너스는 이 값에 (1 + 보너스)로 곱해진다.")]
    [SerializeField] private float baseRepairRatePerSecond = 0.01f;

    [Header("Durability HUD (모루 위 원판)")]
    [Tooltip("화면 도끼 HUD의 원판 게이지 바탕(Gauge.png)")]
    [SerializeField] private Sprite gaugeBackgroundSprite;
    [Tooltip("원판 게이지 테두리(Gauge_Outline.png)")]
    [SerializeField] private Sprite gaugeOutlineSprite;
    [Tooltip("원판 게이지 채움(Gauge_Inside.png). 화면 도끼 HUD와 같이 위에서부터 반시계 방향으로 내구도만큼 칠한다.")]
    [SerializeField] private Sprite gaugeFillSprite;
    [SerializeField] private Shader gaugeShader;
    [Tooltip("원판 바닥 가운데 위치(모루 로컬)")]
    [SerializeField] private Vector2 gaugeLocalAnchor = new Vector2(0f, 0.875f);

    [Header("Durability HUD 피하기 (슬롯 UI 등 월드 팝업에 가려질 때)")]
    [Tooltip("모루 위 자리가 월드 팝업에 가려지면 원판이 미끄러져 가는 모루 왼쪽 자리(원판 바닥 가운데, 모루 로컬). 기본값은 원판 테두리(Gauge_Outline)의 보이는 오른쪽 끝을 수리 중 그림(Anvil_Repair)의 보이는 왼쪽 끝에서 2픽셀 띄우고, 원판 세로 가운데를 모루 그림 가운데에 맞춘 자리")]
    [SerializeField] private Vector2 gaugeLeftLocalAnchor = new Vector2(-29f / 32f, 0f);
    [Tooltip("모루 오른쪽 자리(원판 바닥 가운데, 모루 로컬). 기본값은 원판 테두리의 보이는 왼쪽 끝을 수리 중 그림의 보이는 오른쪽 끝에서 2픽셀 띄운 자리")]
    [SerializeField] private Vector2 gaugeRightLocalAnchor = new Vector2(24f / 32f, 0f);
    [Tooltip("가려짐 판정에서 원판 그림 네 변을 안으로 줄이는 픽셀. 원판 그림(30x30)은 둘레가 2~3픽셀 투명이라, 투명한 여백만 덮일 때는 피하지 않게 한다.")]
    [SerializeField] private int gaugeOcclusionInsetPx = 2;
    [Tooltip("원판이 자리를 옮길 때 미끄러지는 시간(초). 운반 상자 슬롯 UI가 좌우를 바꿀 때와 같은 시간·감속(OutQuart)")]
    [SerializeField] private float gaugeSlideDuration = 0.3f;

    [Header("Axe Throw")]
    [Tooltip("맡길 때 손 → 모루, 돌려받을 때 모루 → 손으로 날아가는 도끼 애니메이션 프레임(Axe_Throw, 시계 방향으로 도는 그림). 왼쪽으로 날아가면 좌우 반전해 반대로 돈다. 비어 있으면 날리지 않고 바로 맡기고/돌려받는다.")]
    [SerializeField] private Sprite[] throwAxeFrames;
    [Tooltip("날아가는 도끼 애니메이션 속도(초당 프레임, 반복 재생)")]
    [SerializeField] private float throwAxeFps = 16f;
    [Tooltip("날아가는 도끼 재질. 손에 든 도끼와 같은 재질(Custom-Sprite-Default-NoSnap)을 넣는다. 비어 있으면 기본 스프라이트 재질.")]
    [SerializeField] private Material throwAxeMaterial;
    [Tooltip("날아가는 도끼 흰색 아웃라인의 스텐실 작성 재질(OutlineStencilWriter_LogItem_NoSnap). 아래 아웃라인 재질과 짝으로 쓴다. 둘 중 하나라도 비어 있으면 아웃라인 없이 날린다.")]
    [SerializeField] private Material throwAxeOutlineStencilMaterial;
    [Tooltip("날아가는 도끼 흰색 아웃라인 재질(Outline_LogItem_NoSnap)")]
    [SerializeField] private Material throwAxeOutlineMaterial;
    [SerializeField] private Color throwAxeOutlineColor = Color.white;
    [Tooltip("도끼가 모루에 박혀 수리 중일 때의 모루 그림(Anvil_Repair). 비어 있으면 모루 그림을 바꾸지 않는다.")]
    [SerializeField] private Sprite repairingAnvilSprite;
    [Tooltip("손 ↔ 모루를 날아가는 시간(초). 맡길 때·돌려받을 때 같다.")]
    [SerializeField] private float throwDuration = 0.3f;
    [Tooltip("포물선 꼭대기 높이(유닛)")]
    [SerializeField] private float throwArcHeight = 1f;
    [Tooltip("도끼가 박히는(돌려받을 때 튀어나오는) 지점(모루 로컬). 기본값은 수리 스파크가 튀는 모루 윗면")]
    [SerializeField] private Vector2 throwLocalTarget = new Vector2(-5f / 32f, 21f / 32f);

    [Header("Axe Handoff Bounce (뽀잉)")]
    [Tooltip("도끼가 손을 떠날 때·모루에 얹힐 때·모루를 떠날 때 도끼가 뽀잉하는 시간(초)")]
    [SerializeField] private float axeBounceDuration = 0.45f;
    [Tooltip("도끼 뽀잉 세기. 처음엔 옆으로 퍼지며 눌리고, 이어서 위로 늘어난다.")]
    [SerializeField] private float axeBounceAmplitude = 0.3f;
    [SerializeField] private float axeBounceFrequency = 22f;
    [SerializeField] private float axeBounceDamping = 6f;
    [Tooltip("도끼를 던질 때·돌려받을 때 캐릭터가 뽀잉하는 시간(초). 모루는 위 Repair Feedback 뽀잉을 쓴다.")]
    [SerializeField] private float characterBounceDuration = 0.45f;
    [Tooltip("캐릭터 뽀잉 세기(발밑 기준으로 눌렸다 늘어난다)")]
    [SerializeField] private float characterBounceAmplitude = 0.2f;
    [SerializeField] private float characterBounceFrequency = 22f;
    [SerializeField] private float characterBounceDamping = 6f;
    [Tooltip("돌려받는 순간 손에 든 도끼 그림이 따로 뽀잉하는 세기(0이면 캐릭터와 함께만 출렁인다)")]
    [SerializeField] private float heldAxeBounceAmplitude = 0.3f;

    // 수리 효율 특성 보너스(기본 수리량에 곱하는 증가율, 0.5 = 1.5배). 초당 회복량 = 최대 내구도 × 기본 비율 × (1 + 보너스). OffroadVehicleObj.ResetRepairBox가 넣는다.
    private float repairRateBonus = 0f;

    // 도끼를 맡아 두고 있는지. 맡은 동안 다시 상호작용하면 돌려준다.
    private bool bHoldingAxe = false;
    private float hammerTimer = 0f;
    private AnvilRepairGauge repairGauge;

    // 원판 자리: 평소엔 모루 위, 그 자리가 월드 팝업에 가려지면 모루 왼쪽이나 오른쪽. 자리가 바뀌면 지금 보이는 자리에서 미끄러져 간다.
    private enum GaugeSpot { Top, Left, Right }
    private GaugeSpot gaugeSpot = GaugeSpot.Top;
    private Vector2 gaugeSlideFromLocal;
    private float gaugeSlideElapsed = float.MaxValue;

    // 맡긴 도끼 그림의 상태: 손 → 모루로 날아가는 중 / 모루에 박혀 있음(도끼 그림은 숨고 모루가 수리 중 그림) / 모루 → 손으로 돌아오는 중.
    // 날아가는 동안은 두드리지도, 내구도를 채우지도 않는다. 돌아오는 동안은 손에 닿는 순간까지 맡긴 상태 그대로다.
    private enum AxeVisualState { Hidden, ToAnvil, OnAnvil, ToHand }
    private AxeVisualState axeVisualState = AxeVisualState.Hidden;
    private bool bAxeInFlight => axeVisualState == AxeVisualState.ToAnvil || axeVisualState == AxeVisualState.ToHand;
    private bool bAxeReturning => axeVisualState == AxeVisualState.ToHand;
    private float throwElapsed = 0f;
    private Vector3 throwStartPos;
    private float throwDirection = 1f;
    private Transform thrownAxeRoot;                 // 위치·뽀잉 크기
    private SpriteRenderer throwAxeRenderer;         // 애니메이션 프레임·좌우 반전
    private SpriteRenderer throwAxeOutlineStencilSR; // 흰색 아웃라인(스텐실 작성)
    private SpriteRenderer throwAxeOutlineSR;        // 흰색 아웃라인
    private float axeBounceElapsed = float.MaxValue;
    private Sprite idleAnvilSprite;                  // 수리 중이 아닐 때의 모루 그림(프리팹에 넣어 둔 그림)
    private static readonly int OutlineColorID = Shader.PropertyToID("_OutlineColor");
    private const float ThrowPixelsPerUnit = 32f;

    private static readonly int FlashAmountID = Shader.PropertyToID("_FlashAmount");
    private MaterialPropertyBlock flashMPB;
    private Coroutine repairFeedbackCoroutine;
    private Vector3 visualBaseLocalPos;
    private Vector3 visualBaseLocalScale;

    private SpriteRenderer outlineStencilSR;
    private SpriteRenderer outlineSR;
    private Sprite currentSprite;

    private InputManager inputManager;
    private Character character;

    private void Awake()
    {
        characterLayer = LayerMask.NameToLayer("Character");

        footprintCollider = new TilemapFootprintCollider(GetComponentInChildren<Tilemap>(true));

        if (customSortable != null && spriteRenderer != null)
        {
            customSortable.Initialize(transform);
            customSortable.AddSpriteRenderer(spriteRenderer);
        }

        if (outlineStencilObj != null) outlineStencilSR = outlineStencilObj.GetComponent<SpriteRenderer>();
        if (outlineObj != null) outlineSR = outlineObj.GetComponentInChildren<SpriteRenderer>();

        if (spriteRenderer != null)
        {
            visualBaseLocalPos = spriteRenderer.transform.localPosition;
            visualBaseLocalScale = spriteRenderer.transform.localScale;
            idleAnvilSprite = spriteRenderer.sprite;
        }

        if (repairVfx != null) repairVfx.Initialize();

        repairGauge = AnvilRepairGauge.Create(transform, gaugeBackgroundSprite, gaugeOutlineSprite, gaugeFillSprite, gaugeShader);
    }

    private void Update()
    {
        if (false == bHoldingAxe)
        {
            // 맡기기 가능 여부는 도끼 내구도에 따라 바뀌므로(가득 차면 맡길 수 없다), 모루 앞에 있는 동안은 매 프레임 다시 판정한다.
            if (bCanReach && bPhysicalOverlapped) UpdateInteractState();
            return;
        }

        // 귀환 확정·사망·리셋 등으로 캐릭터가 도끼를 이미 돌려받았다면 맡은 상태만 정리한다.
        if (character == null || false == character.bAxeDeposited)
        {
            EndHoldingAxe();
            return;
        }

        if (bAxeInFlight)
        {
            UpdateAxeFlight(Time.deltaTime);
            UpdateAxeBounce(Time.deltaTime);
            return;
        }

        UpdateAxeBounce(Time.deltaTime);

        if (false == character.IsAxeDurabilityFull)
        {
            float dt = Time.deltaTime;
            float perSecond = character.AxeMaxDurability * baseRepairRatePerSecond * (1f + repairRateBonus);
            character.RestoreAxeDurabilityGradually(perSecond * dt);

            if (character.IsAxeDurabilityFull)
            {
                // 다 찬 순간 마지막으로 한 번 두드리고 HUD 도끼에도 수리 연출을 낸다. 이후로는 두드리지 않는다.
                PlayHammerHit(true);
            }
            else
            {
                hammerTimer -= dt;
                if (hammerTimer <= 0f)
                {
                    PlayHammerHit(false);
                    hammerTimer = Mathf.Max(hammerTimer + hammerInterval, 0.01f);
                }
            }
        }

        if (repairGauge != null)
        {
            UpdateGaugeSpot(Time.deltaTime);
            repairGauge.SetState(GetGaugeAnchor(), character.AxeDurabilityRatio);
        }
    }

    private void LateUpdate()
    {
        if (customSortable != null)
        {
            customSortable.SetHeight(0f);
            customSortable.ManualLateUpdate();
        }

        if (spriteRenderer != null)
        {
            currentSprite = spriteRenderer.sprite;
            if (outlineStencilSR != null) outlineStencilSR.sprite = currentSprite;
            if (outlineSR != null)
            {
                outlineSR.sprite = currentSprite;
                outlineSR.sortingOrder = spriteRenderer.sortingOrder + 1;
            }
        }
    }

    public void SetOutlineMaterial()
    {
        if (outlineStencilObj != null) outlineStencilObj.SetActive(true);
    }

    public void ResetMaterial()
    {
        if (outlineStencilObj != null) outlineStencilObj.SetActive(false);
    }

    public void SetCanReach(bool _bCanReach)
    {
        bCanReach = _bCanReach;
        UpdateInteractState();
    }

    public void SetRepairRateBonus(float _bonus)
    {
        repairRateBonus = _bonus;
    }

    private void UpdateInteractState()
    {
        // 모루는 사용 횟수 없이 몇 번이든 쓸 수 있다(나타나는지는 수리 특성 해금이 정한다 - OffroadVehicleObj.ResetRepairBox).
        // 도끼 내구도가 가득 차 있으면 맡길 수 없다(맡겨 둔 도끼를 돌려받는 것은 언제든 가능, 이미 돌아오는 중이면 제외).
        bool currentState = bCanReach && bPhysicalOverlapped && (bHoldingAxe ? false == bAxeReturning : CanDepositAxe());
        if (currentState != bLastInteractState)
        {
            bLastInteractState = currentState;
            bCanInteract = currentState;

            RepairBoxInteractStateChangedEvent?.Invoke(currentState);
        }
    }

    private void OnTriggerEnter2D(Collider2D _other)
    {
        if (_other.gameObject.layer == characterLayer)
        {
            bPhysicalOverlapped = true;
            UpdateInteractState();
        }
    }

    private void OnTriggerStay2D(Collider2D _other)
    {
        if (_other.gameObject.layer == characterLayer)
        {
            if (bPhysicalOverlapped == false)
            {
                bPhysicalOverlapped = true;
                UpdateInteractState();
            }
        }
    }

    private void OnTriggerExit2D(Collider2D _other)
    {
        if (_other.gameObject.layer == characterLayer)
        {
            bPhysicalOverlapped = false;
            UpdateInteractState();
        }
    }

    public void Initialize(InputManager _inputManager, Transform _characterTransform, IEnvironmentProvider _environmentProvider)
    {
        inputManager = _inputManager;
        footprintCollider.SetEnvironmentProvider(_environmentProvider);
        if (_characterTransform != null && _characterTransform.parent != null)
        {
            character = _characterTransform.parent.GetComponent<Character>();
        }

        BindEvents();

        // OnEnable이 environmentProvider가 세팅되기 전(활성 상태로 인스턴스화된 시점)에 먼저 실행됐을 수 있으므로
        // 여기서 다시 한번 등록을 시도한다. Register()는 매번 먼저 Clear()하고 다시 채우므로 중복 호출해도 안전하다.
        if (gameObject.activeInHierarchy)
        {
            footprintCollider.Register();
        }
    }

    private void OnEnable()
    {
        footprintCollider?.Register();

        // 던전 재입장 시 타일맵이 이후 프레임에 걸쳐 다시 초기화/갱신되면서 방금 한 등록이
        // 뒤늦게 걷어차이는 경우를 대비해, 몇 프레임 뒤 한 번 더 재등록해서 안전하게 확정한다.
        StopCoroutine(nameof(ReregisterFootprintDelayed));
        StartCoroutine(nameof(ReregisterFootprintDelayed));
    }

    private IEnumerator ReregisterFootprintDelayed()
    {
        yield return null;
        yield return null;
        footprintCollider?.Register();

        yield return new WaitForSeconds(0.2f);
        footprintCollider?.Register();
    }

    private void OnDisable()
    {
        footprintCollider?.Clear();

        // 맡은 도끼를 든 채 꺼지면 캐릭터에게 돌려준다(귀환 확정 경로는 캐릭터가 이미 돌려받아 아무 일도 없다).
        if (bHoldingAxe)
        {
            if (character != null) character.RetrieveAxe();
            EndHoldingAxe();
        }

        // 연출 도중 꺼지면(원정 종료 등) 다음에 켜질 때 찌그러진 채로 남지 않도록 원래 모습으로 돌린다.
        if (repairFeedbackCoroutine != null)
        {
            StopCoroutine(repairFeedbackCoroutine);
            repairFeedbackCoroutine = null;
        }
        ResetRepairFeedback();
    }

    public void BindEvents()
    {
        if (inputManager != null && inputManager.inputReader != null)
        {
            inputManager.inputReader.InteractionKeyPressedEvent -= InteractionKeyPressed;
            inputManager.inputReader.InteractionKeyPressedEvent += InteractionKeyPressed;
        }
    }

    public void ReleaseEvents()
    {
        if (inputManager != null && inputManager.inputReader != null)
        {
            inputManager.inputReader.InteractionKeyPressedEvent -= InteractionKeyPressed;
        }
    }

    private void InteractionKeyPressed()
    {
        if (!gameObject.activeInHierarchy) return;

        if (!bCanInteract) return;

        if (character == null) return;

        // 맡아 둔 도끼가 있으면 손으로 날려 보낸다(손에 닿으면 돌려받는다).
        if (bHoldingAxe)
        {
            if (false == bAxeReturning) StartAxeReturn();
            UpdateInteractState();
            return;
        }

        if (false == CanDepositAxe()) return;

        // 손을 떠나는 위치는 도끼 그림이 꺼지기 전에 잡아 둔다.
        Vector3 handPos = character.AxeWorldPosition;

        // 도끼를 맡는다(사용 횟수 제한·소모 없음). 캐릭터는 마을 모습이 되어 공격할 수 없고, 모루는 돌려줄 때까지 두드리며 내구도를 채운다.
        if (false == character.DepositAxe()) return;

        bHoldingAxe = true;

        // 던지는 순간 캐릭터가 뽀잉한다(손 도끼는 이미 꺼져 날아가는 도끼가 따로 뽀잉한다). 몸에서 도끼가 나가는 휘두르기 소리.
        PlayCharacterHandoffBounce(false);
        Sound.Play(SoundID.AxeThrowSwing, handPos);

        if (false == StartAxeFlight(handPos, false))
        {
            BeginHammering();
        }

        UpdateInteractState();
    }

    // 도끼가 모루에 닿았을 때(던지기 연출이 없으면 맡긴 즉시): 모루가 수리 중 그림으로 바뀌고 원판을 띄운 뒤 첫 번째로 두드린다(모루 번쩍임·뽀잉·스파크).
    // 첫 두드림은 망치 소리 대신 도착 소리(AnvilStart)를 낸다.
    private void BeginHammering()
    {
        SetAnvilRepairing(true);
        Sound.Play(SoundID.AnvilStart, GetAnvilAxePoint());

        if (repairGauge != null)
        {
            // 처음 뜰 때 이미 가려져 있으면 미끄러지지 않고 바로 옆자리에 뜬다.
            gaugeSpot = ChooseGaugeSpot();
            gaugeSlideElapsed = float.MaxValue;
            repairGauge.Show(GetGaugeAnchor(), character.AxeDurabilityRatio);
        }

        hammerTimer = hammerInterval;
        PlayHammerHit(false, false);
    }

    // 돌려받기 시작: 두드리기를 멈추고 원판을 내린 뒤 도끼를 모루(던지는 중이었다면 그 자리)에서 손으로 날린다.
    private void StartAxeReturn()
    {
        bool bWasOnAnvil = axeVisualState == AxeVisualState.OnAnvil;
        Vector3 from = bAxeInFlight && thrownAxeRoot != null ? thrownAxeRoot.position : GetAnvilAxePoint();

        if (repairGauge != null) repairGauge.Hide();

        // 마지막 두드림 이후 조금 더 찬 내구도를 HUD에 반영한다.
        character.NotifyAxeRepairTick(false);

        // 모루에 박혀 있던 도끼가 뽑혀 나온다: 모루는 원래 그림으로 돌아가고 뽑히는 소리를 낸다.
        if (bWasOnAnvil)
        {
            SetAnvilRepairing(false);
            Sound.Play(SoundID.AnvilEnd, from);
        }

        if (false == StartAxeFlight(from, true))
        {
            HideThrownAxe();
            CatchAxe();
            return;
        }

        // 모루를 박차고 떠나는 순간 모루도 뽀잉한다(번쩍임·스파크 없이).
        if (bWasOnAnvil) PlayAnvilBounce();
    }

    // 도끼가 손에 들어왔다: 돌려받고(모습·조작·HUD 도끼 복귀) 캐릭터와 손 도끼가 뽀잉한다.
    private void CatchAxe()
    {
        Sound.Play(SoundID.AxeGrab, character.transform.position);
        character.RetrieveAxe();
        PlayCharacterHandoffBounce(true);
        EndHoldingAxe();
    }

    private void PlayCharacterHandoffBounce(bool _bIncludeHeldAxe)
    {
        if (character == null) return;
        character.PlayAxeHandoffBounce(characterBounceDuration, characterBounceAmplitude, characterBounceFrequency, characterBounceDamping,
            _bIncludeHeldAxe ? heldAxeBounceAmplitude : 0f);
    }

    // ===== 손 ↔ 모루 도끼 날리기 =====
    private bool StartAxeFlight(Vector3 _startPos, bool _bReturning)
    {
        if (throwAxeFrames == null || throwAxeFrames.Length == 0 || throwDuration <= 0f) return false;

        EnsureThrownAxe();

        // 날아가는 동안은 FlyingItem 층에 그린다. 흰색 아웃라인은 원목 아이템과 같은 짝(스텐실 작성 -1, 아웃라인 = 본체 순서)으로 그린다.
        thrownAxeRoot.localScale = Vector3.one;
        throwAxeRenderer.sortingLayerName = "FlyingItem";
        throwAxeRenderer.sortingOrder = 4;
        if (throwAxeOutlineSR != null)
        {
            throwAxeOutlineSR.sortingLayerID = throwAxeRenderer.sortingLayerID;
            throwAxeOutlineSR.sortingOrder = throwAxeRenderer.sortingOrder;
            throwAxeOutlineStencilSR.sortingLayerID = throwAxeRenderer.sortingLayerID;
            throwAxeOutlineStencilSR.sortingOrder = throwAxeRenderer.sortingOrder - 1;
        }

        axeVisualState = _bReturning ? AxeVisualState.ToHand : AxeVisualState.ToAnvil;
        throwStartPos = _startPos;
        throwDirection = GetFlightTarget().x >= _startPos.x ? 1f : -1f;
        // 애니메이션 그림은 시계 방향으로 돈다: 오른쪽으로 날아가면 그대로, 왼쪽이면 좌우 반전해 반대로 돈다.
        SetThrownAxeFlip(throwDirection < 0f);
        throwElapsed = 0f;

        SetThrownAxeVisible(true);
        StartAxeBounce();
        PlaceFlyingAxe(0f);
        return true;
    }

    private void EnsureThrownAxe()
    {
        if (thrownAxeRoot != null) return;

        GameObject root = new GameObject("ThrownAxe");
        root.transform.SetParent(transform, false);
        thrownAxeRoot = root.transform;

        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(thrownAxeRoot, false);
        throwAxeRenderer = visual.AddComponent<SpriteRenderer>();
        if (throwAxeMaterial != null) throwAxeRenderer.sharedMaterial = throwAxeMaterial;
        throwAxeRenderer.enabled = false;

        if (throwAxeOutlineStencilMaterial != null && throwAxeOutlineMaterial != null)
        {
            throwAxeOutlineStencilSR = CreateThrownAxeOutlineRenderer(visual.transform, "OutlineStencil", throwAxeOutlineStencilMaterial);
            throwAxeOutlineSR = CreateThrownAxeOutlineRenderer(visual.transform, "Outline", throwAxeOutlineMaterial);

            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            throwAxeOutlineSR.GetPropertyBlock(mpb);
            mpb.SetColor(OutlineColorID, throwAxeOutlineColor);
            throwAxeOutlineSR.SetPropertyBlock(mpb);
        }
    }

    private static SpriteRenderer CreateThrownAxeOutlineRenderer(Transform _parent, string _name, Material _material)
    {
        GameObject go = new GameObject(_name);
        go.transform.SetParent(_parent, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sharedMaterial = _material;
        sr.enabled = false;
        return sr;
    }

    private void SetThrownAxeVisible(bool _bVisible)
    {
        if (throwAxeRenderer != null) throwAxeRenderer.enabled = _bVisible;
        if (throwAxeOutlineSR != null) throwAxeOutlineSR.enabled = _bVisible;
        if (throwAxeOutlineStencilSR != null) throwAxeOutlineStencilSR.enabled = _bVisible;
    }

    // 아웃라인 셰이더는 SpriteRenderer.flipX를 반영하지 않아(본체만 뒤집혀 테두리가 어긋난다) 그림 Transform의 x 크기로 뒤집는다.
    private void SetThrownAxeFlip(bool _bFlip)
    {
        throwAxeRenderer.transform.localScale = new Vector3(_bFlip ? -1f : 1f, 1f, 1f);
    }

    // 날아간 시간으로 애니메이션 프레임을 고른다(반복 재생). 아웃라인도 같은 그림을 쓴다.
    private void SetThrownAxeFrame()
    {
        int index = throwAxeFps > 0f ? Mathf.FloorToInt(throwElapsed * throwAxeFps) % throwAxeFrames.Length : 0;
        Sprite frame = throwAxeFrames[index];
        throwAxeRenderer.sprite = frame;
        if (throwAxeOutlineSR != null) throwAxeOutlineSR.sprite = frame;
        if (throwAxeOutlineStencilSR != null) throwAxeOutlineStencilSR.sprite = frame;
    }

    private void UpdateAxeFlight(float _dt)
    {
        throwElapsed += _dt;
        float t = Mathf.Clamp01(throwElapsed / throwDuration);
        PlaceFlyingAxe(t);

        if (t < 1f) return;

        if (bAxeReturning)
        {
            HideThrownAxe();
            CatchAxe();
        }
        else
        {
            // 모루에 박혔다: 날아가던 도끼는 숨고 모루가 수리 중 그림이 되어 첫 두드림(번쩍임·뽀잉·스파크)으로 받는다.
            PlaceAxeOnAnvil();
            BeginHammering();
        }
    }

    // 출발점 → 도착점을 잇는 포물선 위에 놓는다. 픽셀 격자에 맞추고, 도는 모습은 애니메이션 프레임이 낸다.
    // 돌아올 때는 움직이는 손을 매 프레임 따라간다.
    private void PlaceFlyingAxe(float _t)
    {
        Vector3 target = GetFlightTarget();
        Vector3 pos = Vector3.Lerp(throwStartPos, target, _t);
        pos.y += throwArcHeight * 4f * _t * (1f - _t);
        pos.x = Mathf.Round(pos.x * ThrowPixelsPerUnit) / ThrowPixelsPerUnit;
        pos.y = Mathf.Round(pos.y * ThrowPixelsPerUnit) / ThrowPixelsPerUnit;
        pos.z = 0f;

        thrownAxeRoot.position = pos;
        SetThrownAxeFrame();
    }

    // 도끼가 모루에 박혔다: 날아가던 도끼 그림을 숨긴다(박힌 모습은 모루의 수리 중 그림이 보여 준다).
    private void PlaceAxeOnAnvil()
    {
        axeVisualState = AxeVisualState.OnAnvil;
        axeBounceElapsed = float.MaxValue;
        SetThrownAxeVisible(false);
    }

    // 모루 그림을 수리 중(도끼가 박힌 그림) / 평소 그림으로 바꾼다. 상호작용 아웃라인은 LateUpdate에서 같은 그림을 따라간다.
    private void SetAnvilRepairing(bool _bRepairing)
    {
        if (spriteRenderer == null || repairingAnvilSprite == null) return;
        spriteRenderer.sprite = _bRepairing ? repairingAnvilSprite : idleAnvilSprite;
    }

    private void StartAxeBounce()
    {
        axeBounceElapsed = 0f;
    }

    // 날아가는 도끼 뽀잉(모루 뽀잉과 같은 감쇠 스프링). 손·모루를 떠나는 순간 시작한다.
    private void UpdateAxeBounce(float _dt)
    {
        if (false == bAxeInFlight || thrownAxeRoot == null) return;

        if (axeBounceElapsed < float.MaxValue) axeBounceElapsed += _dt;
        float t = axeBounceDuration > 0f ? Mathf.Clamp01(axeBounceElapsed / axeBounceDuration) : 1f;
        float spring = t < 1f ? Mathf.Exp(-axeBounceDamping * t) * Mathf.Sin(axeBounceFrequency * t) : 0f;
        float sx = 1f + spring * axeBounceAmplitude;
        float sy = 1f - spring * axeBounceAmplitude;
        thrownAxeRoot.localScale = new Vector3(sx, sy, 1f);
    }

    // 도끼 그림을 숨기고 모루를 평소 그림으로 돌린다. 끌 때(OnDisable)도 불린다.
    private void HideThrownAxe()
    {
        axeVisualState = AxeVisualState.Hidden;
        axeBounceElapsed = float.MaxValue;
        SetThrownAxeVisible(false);
        SetAnvilRepairing(false);
    }

    private Vector3 GetFlightTarget()
    {
        return bAxeReturning && character != null ? character.AxeWorldPosition : GetAnvilAxePoint();
    }

    private Vector3 GetAnvilAxePoint()
    {
        return transform.TransformPoint(throwLocalTarget);
    }

    // 모루를 한 번 두드린다: 기존 수리 연출(번쩍임·뽀잉·스파크) + 게이지 번쩍임 + HUD 도끼 내구도 갱신 + 망치 소리.
    private void PlayHammerHit(bool _bPlayHudRepairEffect, bool _bPlaySound = true)
    {
        PlayRepairFeedback();
        if (repairGauge != null) repairGauge.PlayHit();
        if (character != null) character.NotifyAxeRepairTick(_bPlayHudRepairEffect);
        if (_bPlaySound) Sound.Play(SoundID.AnvilHit, GetAnvilAxePoint());
    }

    private void EndHoldingAxe()
    {
        if (false == bHoldingAxe) return;

        bHoldingAxe = false;
        HideThrownAxe();
        if (repairGauge != null) repairGauge.Hide();

        // 마지막 두드림 이후 조금 더 찬 내구도를 HUD에 반영한다.
        if (character != null) character.NotifyAxeRepairTick(false);

        UpdateInteractState();
    }

    private bool CanDepositAxe()
    {
        return character != null && false == character.IsAxeDurabilityFull;
    }

    // 지금 원판을 그릴 자리(원판 바닥 가운데, 월드). 미끄러지는 중이면 출발 자리와 도착 자리 사이.
    private Vector3 GetGaugeAnchor()
    {
        return transform.TransformPoint(GetGaugeCurrentLocal());
    }

    private Vector2 GetGaugeCurrentLocal()
    {
        Vector2 to = GetGaugeSpotLocal(gaugeSpot);
        if (gaugeSlideDuration <= 0f || gaugeSlideElapsed >= gaugeSlideDuration) return to;

        // 슬롯 UI 위치 트윈과 같은 OutQuart 감속
        float k = 1f - gaugeSlideElapsed / gaugeSlideDuration;
        return Vector2.LerpUnclamped(gaugeSlideFromLocal, to, 1f - k * k * k * k);
    }

    private Vector2 GetGaugeSpotLocal(GaugeSpot _spot)
    {
        switch (_spot)
        {
            case GaugeSpot.Left: return gaugeLeftLocalAnchor;
            case GaugeSpot.Right: return gaugeRightLocalAnchor;
            default: return gaugeLocalAnchor;
        }
    }

    // 원판이 있어야 할 자리가 바뀌었으면 지금 보이는 자리에서 그쪽으로 미끄러지기 시작한다.
    private void UpdateGaugeSpot(float _dt)
    {
        if (gaugeSlideElapsed < float.MaxValue) gaugeSlideElapsed += _dt;

        GaugeSpot wanted = ChooseGaugeSpot();
        if (wanted == gaugeSpot) return;

        gaugeSlideFromLocal = GetGaugeCurrentLocal();
        gaugeSpot = wanted;
        gaugeSlideElapsed = 0f;
    }

    // 모루 위 자리가 월드 팝업(슬롯 UI 등)이 차지할 영역에 가려지면, 가리는 영역의 반대쪽 옆자리로 피한다.
    // 이미 옆자리에 피해 있고 그 자리가 안 가려지면 그대로 둔다(슬롯 UI가 반대편으로 지나가는 동안 반대쪽 옆자리로 건너가지 않게).
    // 그 옆자리도 가려지면 다른 쪽 옆자리, 양쪽 다 가려지면 피해도 소용없으니 모루 위에 둔다.
    private GaugeSpot ChooseGaugeSpot()
    {
        if (repairGauge == null) return GaugeSpot.Top;

        Vector3 top = transform.TransformPoint(gaugeLocalAnchor);
        if (false == WorldPopupOccluders.TryGetOverlap(repairGauge.GetWorldRectAt(top, gaugeOcclusionInsetPx), out Rect occluderRest)) return GaugeSpot.Top;

        if (gaugeSpot != GaugeSpot.Top && false == IsGaugeSpotOccluded(gaugeSpot)) return gaugeSpot;

        // 방향은 지나가는 영역이 아니라 팝업이 머물 자리 기준(머물 자리의 반대쪽)
        GaugeSpot first = occluderRest.center.x >= top.x ? GaugeSpot.Left : GaugeSpot.Right;
        GaugeSpot second = first == GaugeSpot.Left ? GaugeSpot.Right : GaugeSpot.Left;
        if (false == IsGaugeSpotOccluded(first)) return first;
        if (false == IsGaugeSpotOccluded(second)) return second;
        return GaugeSpot.Top;
    }

    private bool IsGaugeSpotOccluded(GaugeSpot _spot)
    {
        Vector3 anchor = transform.TransformPoint(GetGaugeSpotLocal(_spot));
        return WorldPopupOccluders.TryGetOverlap(repairGauge.GetWorldRectAt(anchor, gaugeOcclusionInsetPx), out _);
    }

    // 수리 성공 연출: 하얀 번쩍임 + 뽀잉 + 스파크(이펙트가 등록돼 있을 때만)
    private void PlayRepairFeedback()
    {
        if (repairVfx != null)
        {
            Vector3 sparkPos = repairSparkPoint != null ? repairSparkPoint.position
                : (spriteRenderer != null ? spriteRenderer.transform.position : transform.position);
            ParticleSystem sparkEffect = repairVfx.Play(repairSparkTag, sparkPos, Quaternion.identity);

            // 모루 그림 위에 그려지도록 정렬을 맞춘다(그림의 정렬 순서는 CustomSortable이 위치에 따라 정한다).
            if (null != sparkEffect && null != spriteRenderer)
            {
                repairVfx.SetSortingSettings(sparkEffect, spriteRenderer.sortingLayerID, spriteRenderer.sortingOrder + 3);
            }
        }

        if (spriteRenderer == null || !gameObject.activeInHierarchy) return;

        if (repairFeedbackCoroutine != null) StopCoroutine(repairFeedbackCoroutine);
        repairFeedbackCoroutine = StartCoroutine(RepairFeedbackRoutine(true));
    }

    // 번쩍임·스파크 없이 뽀잉만(도끼가 모루를 박차고 떠날 때).
    private void PlayAnvilBounce()
    {
        if (spriteRenderer == null || !gameObject.activeInHierarchy) return;

        if (repairFeedbackCoroutine != null) StopCoroutine(repairFeedbackCoroutine);
        repairFeedbackCoroutine = StartCoroutine(RepairFeedbackRoutine(false));
    }

    private IEnumerator RepairFeedbackRoutine(bool _bFlash)
    {
        if (flashMPB == null) flashMPB = new MaterialPropertyBlock();
        Transform visual = spriteRenderer.transform;

        float total = _bFlash ? Mathf.Max(repairFlashDuration, repairBounceDuration) : repairBounceDuration;
        float elapsed = 0f;
        while (elapsed < total)
        {
            float flash = _bFlash && repairFlashDuration > 0f && elapsed < repairFlashDuration
                ? repairFlashCurve.Evaluate(elapsed / repairFlashDuration) : 0f;
            spriteRenderer.GetPropertyBlock(flashMPB);
            flashMPB.SetFloat(FlashAmountID, flash);
            spriteRenderer.SetPropertyBlock(flashMPB);

            // 차량 착지 연출과 같은 감쇠 스프링. 받침 바닥(repairBounceAnchorY)은 그 자리에 두고 크기만 출렁인다.
            float t = repairBounceDuration > 0f ? Mathf.Clamp01(elapsed / repairBounceDuration) : 1f;
            float spring = t < 1f ? Mathf.Exp(-repairBounceDamping * t) * Mathf.Sin(repairBounceFrequency * t) : 0f;
            float sx = 1f + spring * repairBounceAmplitude;
            float sy = 1f - spring * repairBounceAmplitude;
            visual.localScale = new Vector3(visualBaseLocalScale.x * sx, visualBaseLocalScale.y * sy, visualBaseLocalScale.z);
            visual.localPosition = visualBaseLocalPos + new Vector3(0f, repairBounceAnchorY * visualBaseLocalScale.y * (1f - sy), 0f);

            elapsed += Time.deltaTime;
            yield return null;
        }

        ResetRepairFeedback();
        repairFeedbackCoroutine = null;
    }

    private void ResetRepairFeedback()
    {
        if (spriteRenderer == null) return;

        Transform visual = spriteRenderer.transform;
        visual.localScale = visualBaseLocalScale;
        visual.localPosition = visualBaseLocalPos;

        if (flashMPB == null) return;
        spriteRenderer.GetPropertyBlock(flashMPB);
        flashMPB.SetFloat(FlashAmountID, 0f);
        spriteRenderer.SetPropertyBlock(flashMPB);
    }

    private void OnDestroy()
    {
        ReleaseEvents();
    }
}
