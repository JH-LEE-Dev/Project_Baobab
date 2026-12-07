using System;
using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct TreeVFXColorData
{
    public TreeType treeType;
    public ParticleSystem.MinMaxGradient effectColor;
}

/// <summary>
/// 원목 등급(LogState)별 절단 VFX 색.
/// 보석 원목은 어느 나무에서 나왔든 등급 색(황금/다이아/무지개)으로 통일한다.
/// </summary>
[System.Serializable]
public struct LogStateVFXColorData
{
    public LogState logState;
    public ParticleSystem.MinMaxGradient effectColor;
}

public class LogCutter : MonoBehaviour, ILogCutter, ICutterCH
{
    public event Action CuttingDoneEvent;
    public event Action<ILogItemData> CuttingStartEvent;

    [Header("Data References")]
    [SerializeField] private LogItemTypeDataBase logItemTypeDataBase;
    [SerializeField] private List<LogItemDurabilityData> logItemDurabilityDatas;

    [Space(10)]
    [Header("Visual & Animation")]
    [SerializeField] private List<Sprite> cuttingAnimationSprites;

    [Space(10)]
    [Header("VFX Settings")]
    [SerializeField] private Transform effectTransform;
    [SerializeField] private List<TreeVFXColorData> treeVFXColorDatas;

    [Tooltip("보석 등급 원목의 절단 VFX 색. 나무 종류보다 우선 적용된다. 비워 두면 나무 종류 색을 그대로 쓴다.")]
    [SerializeField] private List<LogStateVFXColorData> logStateVFXColorDatas;

    [Space(10)]
    [Header("Processing")]
    [Tooltip("원목 하나(동시 가공 묶음이면 묶음 하나)를 켜는 최소 시간(실제 초). 특성·가공 콤보로 속도가 아무리 빨라져도 " +
             "이보다 빨리 끝나지 않는다. 너무 빨리 끝나면 커터 슬롯 UI에 원목 아이콘이 한두 프레임만 떠 보이지 않았다. " +
             "속도가 이 시간보다 느린 동안에는 아무 영향이 없다. 0이면 제한 없음.")]
    [SerializeField] private float minProcessingTime = 0.25f;

    private ParticleSystem.MinMaxGradient effectColor;

    // 새 게임+ 전용 가공량 표(LogProcessingManager가 새 게임+일 때만 넣는다). null이면 일반 모드 값 그대로.
    private LogDurabilityDataBase ngPlusDurabilityDataBase;

    // 이 커터에 원목을 넣어 주는 입고벨트(레일). 다음에 켤 원목을 UI에 미리 보여 주는 데만 쓴다(읽기 전용).
    private LogInBelt feedBelt;
    // pendingLog가 돌려줄 데이터. 벨트의 LogOutEvent 데이터(가공 중 logToCut이 그대로 들고 있다)와 섞이지 않게 따로 둔다.
    private readonly LogItemData pendingLogData = new LogItemData();

    // 내부 상태 및 컴포넌트 참조
    private LogItem cuttingItem;
    private float totalSpeedMultiplier = 1.0f;
    private PercentAccumulator totalSpeedAccum;
    private float globalSpeedMultiplier = 1.0f;

    public void SetGlobalSpeedMultiplier(float _mul)
    {
        globalSpeedMultiplier = _mul;
    }

    // 가공 콤보 스택에 따라 가공 루프 사운드가 올라가는 목표 피치(1 = 콤보 없음). 소리 높이만 바꾼다.
    private float comboPitchMultiplier = 1f;
    // 켜는 도중 콤보가 바뀌면 루프 피치를 이 속도(초당)로 목표 피치까지 따라 올린다(내린다).
    private const float ComboPitchFollowSpeed = 0.6f;

    public void SetComboPitchMultiplier(float _multiplier)
    {
        comboPitchMultiplier = Mathf.Max(1f, _multiplier);
    }

    // ---- 연출용 조회·색 (가공 콤보). 가공 동작에는 관여하지 않는다. ----

    /// <summary>톱날이 원목을 켜는 중(정방향)이면 true. 날이 되돌아가는 중이거나 쉬는 중이면 false.</summary>
    public bool IsCuttingForward => bIsCutting && !isReversing;

    /// <summary>절단 톱밥이 튀는 자리(절단 이펙트 위치). 없으면 커터 위치.</summary>
    public Vector3 EffectPoint => effectTransform != null ? effectTransform.position : transform.position;

    /// <summary>지금 켜는 원목의 톱밥 색을 하나 뽑는다(절단 이펙트와 같은 색 규칙). _t는 0~1.</summary>
    public Color SampleEffectColor(float _t)
    {
        return GetVFXColorForCurrentTree().Evaluate(_t, _t);
    }

    /// <summary>커터 그림의 월드 경계. 그림이 없으면 커터 위치에 크기 0.</summary>
    public Bounds VisualBounds => visualSpriteRenderer != null ? visualSpriteRenderer.bounds : new Bounds(transform.position, Vector3.zero);

    /// <summary>커터 그림에 곱할 색(달아오름 연출). 흰색이면 원래 색.</summary>
    public void SetVisualTint(Color _tint)
    {
        if (visualSpriteRenderer != null) visualSpriteRenderer.color = _tint;
    }
    private bool bIsCutting = false;
    private bool bPowerSupply = false;
    private float powerSupplyMultiplier = 1f; // 전력공급 특성 배율 (SC_PowerSupply의 amount, 예: 5 = 5배)
    private float maxDurability = 0f;
    private SpriteRenderer visualSpriteRenderer;
    private float animProgress = 0f;
    private bool isReversing = false;

    // 시각적 효과용 (Squash & Stretch)
    private Transform visualTransform;
    private float bounceTime = 1f;
    private const float BOUNCE_DURATION = 0.2f;

    private CustomSortable customSortable;
    private ILogItemData logToCut;
    private MapType mapType;
    private VFXComponent vfxComponent;
    private ParticleSystem cuttingEffect;
    private bool wasForward = false;

    // 프로퍼티
    public float timeRemaining
    {
        get
        {
            if (cuttingItem == null || !bIsCutting) return 0f;
            return cuttingItem.durability / GetCuttingSpeed();
        }
    }

    public float elapsedProcessingTime
    {
        get
        {
            if (cuttingItem == null || !bIsCutting) return 0f;
            return (maxDurability - cuttingItem.durability) / GetCuttingSpeed();
        }
    }

    public float totalProcessingTime
    {
        get
        {
            if (cuttingItem == null || !bIsCutting) return 0f;
            return maxDurability / GetCuttingSpeed();
        }
    }

    /// <summary>입고벨트(레일)를 알려 준다. 다음에 켤 원목(pendingLog)을 읽는 데만 쓴다.</summary>
    public void SetFeedBelt(LogInBelt _belt)
    {
        feedBelt = _belt;
    }

    /// <summary>
    /// 레일에 올라와 다음에 이 커터로 들어올 원목(맨 앞 원목). 없으면 null. 돌려주는 객체는 부를 때마다 다시 채워
    /// 쓰므로 들고 있지 말고 그 자리에서 읽을 것. 표시 전용이라 가공 동작과는 무관하다.
    /// </summary>
    public ILogItemData pendingLog
    {
        get
        {
            if (feedBelt == null) return null;

            LogItem next = feedBelt.PeekNextItem();
            if (next == null) return null;

            pendingLogData.itemType = next.itemType;
            pendingLogData.sprite = next.sprite;
            pendingLogData.color = next.color;
            pendingLogData.logState = next.logState;
            pendingLogData.treeType = next.treeType;
            return pendingLogData;
        }
    }

    ILogItemData ILogCutter.logToCut => logToCut;
    ILogItemData ILogCutter.pendingLog => pendingLog;
    bool ILogCutter.bIsCutting => bIsCutting;
    float ILogCutter.elapsedProcessingTime => elapsedProcessingTime;
    float ILogCutter.totalProcessingTime => totalProcessingTime;

    public void Initialize()
    {
        // 자식 오브젝트의 SpriteRenderer Transform 캐싱
        visualSpriteRenderer = GetComponent<SpriteRenderer>();
        if (visualSpriteRenderer != null) visualTransform = visualSpriteRenderer.transform;

        customSortable = GetComponent<CustomSortable>();
        customSortable.Initialize(transform);
        customSortable.AddSpriteRenderer(visualSpriteRenderer);

        vfxComponent = GetComponent<VFXComponent>();
        vfxComponent.Initialize();
    }

    private void Update()
    {
        UpdateBounce(Time.deltaTime);
        UpdateAnimation(Time.deltaTime);

        if (!bIsCutting || cuttingItem == null)
        {
            UpdateVFXState();
            return;
        }

        float currentSpeed = GetCuttingSpeed();

        // 1초에 1 * currentSpeed 만큼 내구도 감소
        float decreaseAmount = Time.deltaTime * currentSpeed;
        cuttingItem.durability -= decreaseAmount;

        if (cuttingItem.durability <= 0f)
        {
            cuttingItem.durability = 0f;
            bIsCutting = false;
            CuttingDone();
        }

        UpdateVFXState();
    }

    private void LateUpdate()
    {
        if (customSortable != null)
            customSortable.ManualLateUpdate();
    }

    public void CuttingDone()
    {
        cuttingItem.gameObject.SetActive(true);
        // 사운드는 여기서 직접 처리하지 않는다. 완료 직후 Update()가 다시 UpdateVFXState()를
        // 호출하면서 정방향->역방향 전환으로 인식되어 자연스럽게 파워다운 사운드로 이어진다.
        CuttingDoneEvent?.Invoke();
    }

    /// <summary>
    /// 새 게임+ 전용 가공량 표를 쓴다(LogProcessingManager가 새 게임+일 때만 부른다). null이면 일반 값 그대로.
    /// </summary>
    public void UseNewGamePlusDurability(LogDurabilityDataBase _dataBase)
    {
        ngPlusDurabilityDataBase = _dataBase;
    }

    // 새 게임+ 가공량 = 전용 표의 수종 내구도 x 전용 표의 등급 배율. 표에 없으면 일반 값(원목 기본 내구도·이 커터의 등급 배율)을 쓴다.
    private float GetNewGamePlusDurability(LogItem _item)
    {
        float baseDurability;
        if (false == ngPlusDurabilityDataBase.TryGetDurability(_item.treeType, out baseDurability))
        {
            baseDurability = _item.durability;
        }

        float multiplier;
        if (false == ngPlusDurabilityDataBase.TryGetStateMultiplier(_item.logState, out multiplier))
        {
            multiplier = 1f;
            if (logItemDurabilityDatas != null)
            {
                for (int i = 0; i < logItemDurabilityDatas.Count; i++)
                {
                    if (logItemDurabilityDatas[i].logState == _item.logState)
                    {
                        multiplier = logItemDurabilityDatas[i].durabilityMultiplier;
                        break;
                    }
                }
            }
        }

        return baseDurability * multiplier;
    }

    public void StartCutting(LogItem _item, ILogItemData _itemData)
    {
        if (bIsCutting) return;

        Sound.Play(SoundID.ConvayerCutterGetWood, transform.position, GetSoundVolume());

        cuttingItem = _item;
        bIsCutting = true;
        isReversing = false; // 되돌아가는 도중에 나무가 들어오면 즉시 정방향으로 전환

        // 내구도 멀티플라이어 적용
        if (ngPlusDurabilityDataBase != null)
        {
            // 새 게임+: 가공량을 전용 표에서 다시 정한다(일반 모드는 이 분기를 타지 않는다).
            cuttingItem.durability = GetNewGamePlusDurability(cuttingItem);
        }
        else if (logItemDurabilityDatas != null)
        {
            for (int i = 0; i < logItemDurabilityDatas.Count; i++)
            {
                if (logItemDurabilityDatas[i].logState == _item.logState)
                {
                    cuttingItem.durability *= logItemDurabilityDatas[i].durabilityMultiplier;
                    break;
                }
            }
        }

        maxDurability = cuttingItem.durability;
        logToCut = _itemData;
        TriggerBounce();
        CuttingStartEvent?.Invoke(logToCut);

        UpdateVFXState();
    }

    public Transform GetTransform()
    {
        return transform;
    }

    public LogItem GetCuttingLogItem()
    {
        cuttingItem.SetTimberSprite();
        return cuttingItem;
    }

    public void IncreaseCutSpeed(float _amount)
    {
        // _amount는 0보다 큰 수이고 퍼센트 (예: 10.0f는 10% 속도 증가)
        totalSpeedMultiplier = totalSpeedAccum.Add(totalSpeedMultiplier, _amount);
    }

    public CutterSaveData GetSaveData()
    {
        CutterSaveData saveData = new CutterSaveData();
        saveData.bIsCutting = bIsCutting;

        if (bIsCutting && cuttingItem != null)
        {
            saveData.cuttingItemData = new ItemSaveData
            {
                itemType = cuttingItem.itemType,
                treeType = cuttingItem.treeType,
                logState = cuttingItem.logState,
                durability = cuttingItem.durability,
                color = cuttingItem.color, // 컬러 저장
                processBundleCount = ItemSaveData.ToSavedBundleCount(cuttingItem.ProcessBundleCount) // 동시 가공 묶음 수
            };
        }

        return saveData;
    }

    public void LoadSaveData(CutterSaveData _data, LogItemPoolingManager _poolingManager)
    {
        bIsCutting = _data.bIsCutting;

        if (bIsCutting && _data.cuttingItemData.itemType != ItemType.None)
        {
            LogItemData data = new LogItemData
            {
                itemType = _data.cuttingItemData.itemType,
                treeType = _data.cuttingItemData.treeType,
                logState = _data.cuttingItemData.logState,
                color = _data.cuttingItemData.color // 컬러 복구
            };

            // 스프라이트 복구 - 황금/다이아/무지개 원목은 상태별 스프라이트를 써야 한다.
            var typeData = logItemTypeDataBase.Get(data.treeType);
            if (typeData != null)
            {
                data.sprite = typeData.GetSprite(data.logState);
            }

            cuttingItem = _poolingManager.GetLogItem(data);
            if (cuttingItem != null)
            {
                float baseDurability = cuttingItem.durability;
                if (ngPlusDurabilityDataBase != null)
                {
                    baseDurability = GetNewGamePlusDurability(cuttingItem);
                }
                else if (logItemDurabilityDatas != null)
                {
                    for (int i = 0; i < logItemDurabilityDatas.Count; i++)
                    {
                        if (logItemDurabilityDatas[i].logState == cuttingItem.logState)
                        {
                            baseDurability *= logItemDurabilityDatas[i].durabilityMultiplier;
                            break;
                        }
                    }
                }
                maxDurability = baseDurability;

                cuttingItem.transform.position = transform.position; // 커터 위치로 설정
                cuttingItem.durability = _data.cuttingItemData.durability;
                if (_data.cuttingItemData.ProcessBundleCount > 1) cuttingItem.SetProcessBundleCount(_data.cuttingItemData.ProcessBundleCount);

                logToCut = data;

                // 가공 재개 전까지 비활성화. SetActive를 null 체크 안으로 넣어, 풀이 아이템을
                // 반환하지 못하는 경우의 NullReferenceException을 방지한다.
                cuttingItem.gameObject.SetActive(false);
            }
            else
            {
                // 풀에서 아이템을 받지 못하면 가공 중 상태를 유지할 수 없으므로 안전하게 비가공 처리.
                bIsCutting = false;
                logToCut = null;
                maxDurability = 0f;
            }
        }
        else
        {
            cuttingItem = null;
            logToCut = null;
            maxDurability = 0f;
        }

        Debug.Log("[LogCutter] Cutter Save Data Loaded.");
    }

    public void SetPowerSupply(bool _bPowerSupply, float _multiplier)
    {
        bPowerSupply = _bPowerSupply;
        powerSupplyMultiplier = _multiplier;
    }

    private bool isRestoredFromOtherMap = false;

    public void SetMapType(MapType _mapType)
    {
        MapType prevMap = mapType;
        mapType = _mapType;

        if (prevMap != mapType)
        {
            // 이 커터를 공용 가공 루프에서 뺀다. 모든 커터가 빠지면 루프(와 꺼지는 꼬리음)를 즉시 끊는다.
            SharedCuttingLoop.ExitImmediate(this, true);
            // 맵 상태가 바뀔 때(던전 -> 마을 복귀 등) sound 연출 상태를 리셋하여,
            // 정방향(가공 중)이든 역방향(날 복귀 중)이든 현재 단계에 맞춰 사운드가 100% 올바르게 재개되도록 유도
            wasForward = isReversing;

            if (mapType == MapType.Town && bIsCutting)
            {
                isRestoredFromOtherMap = true;
            }
        }
    }

    private void TriggerBounce()
    {
        bounceTime = 0f;
    }

    private void UpdateBounce(float _deltaTime)
    {
        if (bounceTime >= BOUNCE_DURATION)
        {
            if (visualTransform != null && visualTransform.localScale != Vector3.one)
                visualTransform.localScale = Vector3.one;
            return;
        }

        bounceTime += _deltaTime;
        float t = bounceTime / BOUNCE_DURATION;

        // 진폭을 0.4로 키우고 감쇠를 3f로 늦춰 더 찰진 느낌 부여
        float curve = Mathf.Sin(t * Mathf.PI * 3f) * Mathf.Exp(-t * 1.5f) * 0.2f;

        if (visualTransform != null)
        {
            // X축 확대 시 Y축 축소 (Squash & Stretch)
            visualTransform.localScale = new Vector3(1f + curve, 1f - curve, 1f);
        }
    }

    /// <summary>
    /// 현재 커터 속도입니다.
    ///
    /// [전력공급(PowerSupply)이 마을에서 안 먹는 것은 의도입니다 - 지우지 마십시오]
    /// 아래 mapType != MapType.Town 조건은 <b>자리비움 생산 보너스</b>입니다. 플레이어가 던전에
    /// 나가 있는 동안에만 제재소가 powerSupplyMultiplier배로 돌고, 마을에 서서 지켜보는 동안에는
    /// 배율이 붙지 않습니다. 그래서 스킬을 찍고 마을에서 커터를 보면 "돈만 나가고 아무 변화가
    /// 없는" 것처럼 보이는데, 그것이 정상입니다.
    ///
    /// 같은 파일의 GetSoundVolume()도 똑같은 mapType == Town 검사를 쓰지만 목적이 다릅니다
    /// (던전에 있는 동안 제재소 소리를 끈다). 두 조건이 닮아서 한쪽을 다른 쪽에 맞추고 싶어
    /// 보이지만, 서로 아무 관계가 없습니다.
    /// </summary>
    private float GetCurrentSpeed()
    {
        float speed = totalSpeedMultiplier;
        if (bPowerSupply && mapType != MapType.Town) speed *= powerSupplyMultiplier;
        return speed * globalSpeedMultiplier;
    }

    /// <summary>
    /// 지금 원목을 실제로 켜는 속도. GetCurrentSpeed()가 지금 원목을 minProcessingTime보다 빨리 끝낼 만큼 빠르면
    /// 그 시간에 맞춘 속도로 묶는다. 그보다 느리면 GetCurrentSpeed() 그대로라 예전과 같다.
    /// 내구도 감소·남은/총 가공 시간·톱날 애니메이션이 모두 이 값을 쓴다(사운드 램프는 예전처럼 GetCurrentSpeed()).
    /// </summary>
    private float GetCuttingSpeed()
    {
        float speed = GetCurrentSpeed();
        if (minProcessingTime > 0f && maxDurability > 0f)
            speed = Mathf.Min(speed, maxDurability / minProcessingTime);
        return speed;
    }

    // 커터 속도가 1배(기본값)일 때는 기존 그대로 0.4초짜리 피치 램프를 쓰고, 거기서 속도가
    // 빨라진 만큼(GetCurrentSpeed()가 1보다 커진 비율만큼) 램프 시간을 반비례로 줄여
    // 피치가 변화하는 속도 자체도 비례해서 빨라지게 한다.
    private const float BASE_PITCH_RAMP_DURATION = 0.4f;

    private float GetPitchRampDuration()
    {
        float currentSpeed = GetCurrentSpeed();
        return currentSpeed > 0f ? BASE_PITCH_RAMP_DURATION / currentSpeed : BASE_PITCH_RAMP_DURATION;
    }

    private float GetSoundVolume()
    {
        return mapType == MapType.Town ? 1f : 0f;
    }

    private void UpdateVFXState()
    {
        bool isForward = bIsCutting && !isReversing;
        if (isForward != wasForward)
        {
            float soundVolume = GetSoundVolume();
            // 던전에 있는 동안(볼륨 0)에는 사운드를 재생하지 않는다. 예전엔 볼륨 0으로 루프를 계속 재생해 던전에서
            // AudioManager 풀 슬롯을 점유했다. 마을로 돌아오면 SetMapType이 wasForward를 되돌려 여기서 다시 재생된다.
            if (soundVolume <= 0f)
            {
                if (isForward) PlayCuttingEffect();
                else StopCuttingEffect();
                wasForward = isForward;
                return;
            }

            if (isForward)
            {
                PlayCuttingEffect();
                // 가공 루프는 커터마다 따로 틀지 않고 하나를 같이 쓴다(여러 루프가 겹치면 듣기 좋지 않다).
                // 이미 다른 커터가 켜는 중이면 그 루프에 합류만 하고, 아무도 안 켜고 있었으면 루프를 새로 튼다.
                SharedCuttingLoop.Enter(this, soundVolume, isRestoredFromOtherMap);
                isRestoredFromOtherMap = false;
            }
            else
            {
                StopCuttingEffect();
                // 켜는 커터가 하나도 남지 않을 때만 루프를 끊고 꺼지는 소리(파워다운)로 넘어간다.
                SharedCuttingLoop.Exit(this, soundVolume, GetPitchRampDuration());
            }
            wasForward = isForward;
        }

        if (isForward) SharedCuttingLoop.UpdateFrame();
    }

    /// <summary>
    /// 모든 커터가 함께 쓰는 가공 루프 사운드. 커터 하나 이상이 켜는 중(정방향)이면 루프 하나만 재생하고,
    /// 켜는 커터가 모두 멈추면 그때 꺼지는 소리로 넘어간다. 소리 위치는 켜는 중인 커터들의 가운데다.
    /// </summary>
    private static class SharedCuttingLoop
    {
        private static readonly List<LogCutter> activeCutters = new List<LogCutter>(8);
        private static AudioHandle loopHandle = AudioHandle.Invalid;
        // 마지막 커터가 멈춘 뒤 피치가 내려가며 꺼지는 소리. 맵 전환·비활성화 때 즉시 끊기 위해 들고 있는다.
        private static AudioHandle tailHandle = AudioHandle.Invalid;
        private static LogCutter tailOwner;
        // 시동 피치 램프(PowerUp)가 끝나는 시각. 그 전에는 램프가 피치를 쥐고 있으므로 콤보 피치를 따라가지 않는다.
        private static float pitchFollowStartTime;
        private static int lastUpdateFrame = -1;
        private static Vector3 lastPosition;

        public static void Enter(LogCutter _cutter, float _volume, bool _bRestored)
        {
            if (!activeCutters.Contains(_cutter)) activeCutters.Add(_cutter);

            // 이미 루프가 돌고 있으면 합류만 한다.
            if (Sound.IsTrackedPlaying(loopHandle)) return;

            lastPosition = GetCenter();
            float targetPitch = GetTargetPitch();
            if (_bRestored)
            {
                // 이미 가공 중반에 던전에서 마을로 돌아온 경우:
                // 0 RPM에서 시동이 새로 걸리는 예열음(PowerUp) 대신, 이미 쌩쌩 가동 중인 정상 피치로 루프를 재생하여
                // 카메라 하강 오디오 페이드인 연출과 자연스럽게 이어지게 한다.
                loopHandle = Sound.PlayTracked(SoundID.SawmillCutterLoop, lastPosition, _volume, true, targetPitch);
                pitchFollowStartTime = Time.time;
            }
            else
            {
                // 새로 가공이 시작된 경우: 피치 램프(시동 연출) 적용. 가공 콤보가 쌓였으면 그만큼 높은 피치까지 올라간다.
                float rampDuration = _cutter.GetPitchRampDuration();
                loopHandle = Sound.PlayTrackedWithPowerUp(SoundID.SawmillCutterLoop, lastPosition,
                    _volume, true, rampDuration, 0.1f, targetPitch);
                // 램프 코루틴의 마지막 프레임과 겹치지 않도록 한 프레임 남짓 여유를 둔다.
                pitchFollowStartTime = Time.time + rampDuration + 0.05f;
            }
        }

        public static void Exit(LogCutter _cutter, float _volume, float _powerDownDuration)
        {
            if (!activeCutters.Remove(_cutter))
            {
                // 루프에 없던 커터가 멈췄다 = 던전에서 마을로 돌아온 순간 날이 되돌아가던 중이다(SetMapType이 전환을 다시
                // 일으킨다). 원래처럼 꺼지는 소리를 내되, 다른 커터의 루프나 꺼지는 소리가 이미 나고 있으면 겹쳐 내지 않는다.
                if (activeCutters.Count > 0 || Sound.IsTrackedPlaying(loopHandle) || Sound.IsTrackedPlaying(tailHandle)) return;

                PlayTail(_cutter, _cutter.transform.position, _volume, 1f, _powerDownDuration);
                return;
            }
            if (activeCutters.Count > 0) return;
            if (!Sound.IsTrackedPlaying(loopHandle))
            {
                loopHandle = AudioHandle.Invalid;
                return;
            }

            // 마지막 커터가 멈췄다: 루프를 끊고 기존 사운드로 바꾸되, 루프가 지금 올라와 있던 피치 그대로 이어받아
            // 거기서부터 (가공 속도에 비례한 속도로) 서서히 내려가며 꺼지는 느낌(전원이 빠지듯)을 준다.
            float pitchAtReversal = Sound.GetTrackedPitch(loopHandle);
            Sound.StopTracked(loopHandle);
            loopHandle = AudioHandle.Invalid;

            PlayTail(_cutter, lastPosition, _volume, pitchAtReversal, _powerDownDuration);
        }

        private static void PlayTail(LogCutter _owner, Vector3 _position, float _volume, float _pitch, float _powerDownDuration)
        {
            tailHandle = Sound.PlayTracked(SoundID.Cutter, _position, _volume, true, _pitch);
            tailOwner = _owner;
            Sound.StopTrackedWithPowerDown(tailHandle, _powerDownDuration);
        }

        /// <summary>
        /// 이 커터를 루프에서 빼고, 남은 커터가 없으면 루프를 페이드 없이 즉시 끊는다.
        /// 꺼지는 소리는 _bStopAnyTail이면(맵 전환 - 모든 커터가 함께 불린다) 누가 냈든 끊고, 아니면(비활성화)
        /// 이 커터가 낸 것일 때만 끊는다. 쉬던 커터가 꺼진다고 다른 커터의 꺼지는 소리가 잘리면 안 된다.
        /// </summary>
        public static void ExitImmediate(LogCutter _cutter, bool _bStopAnyTail)
        {
            activeCutters.Remove(_cutter);

            if (_bStopAnyTail || tailOwner == _cutter)
            {
                Sound.StopTracked(tailHandle);
                tailHandle = AudioHandle.Invalid;
                tailOwner = null;
            }

            if (activeCutters.Count > 0) return;

            Sound.StopTracked(loopHandle);
            loopHandle = AudioHandle.Invalid;
        }

        /// <summary>켜는 중인 커터가 매 프레임 부른다. 프레임당 한 번만 위치·콤보 피치를 갱신한다.</summary>
        public static void UpdateFrame()
        {
            if (lastUpdateFrame == Time.frameCount) return;
            lastUpdateFrame = Time.frameCount;

            if (activeCutters.Count == 0 || !loopHandle.IsValid) return;

            lastPosition = GetCenter();
            Sound.UpdateTrackedPosition(loopHandle, lastPosition);

            // 켜는 도중 가공 콤보가 바뀌면 루프 피치를 새 목표로 서서히 맞춘다.
            // 콤보가 없으면 목표가 1이고 램프도 1에서 끝나므로 아무것도 바꾸지 않는다.
            if (Time.time < pitchFollowStartTime) return;

            float target = GetTargetPitch();
            float current = Sound.GetTrackedPitch(loopHandle);
            if (Mathf.Abs(current - target) < 0.0005f) return;

            Sound.SetTrackedPitch(loopHandle, Mathf.MoveTowards(current, target, ComboPitchFollowSpeed * Time.deltaTime));
        }

        private static Vector3 GetCenter()
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < activeCutters.Count; i++) sum += activeCutters[i].transform.position;
            return sum / Mathf.Max(1, activeCutters.Count);
        }

        private static float GetTargetPitch()
        {
            float pitch = 1f;
            for (int i = 0; i < activeCutters.Count; i++) pitch = Mathf.Max(pitch, activeCutters[i].comboPitchMultiplier);
            return pitch;
        }
    }

    private void PlayCuttingEffect()
    {
        if (vfxComponent != null && effectTransform != null)
        {
            if (cuttingEffect != null)
            {
                vfxComponent.Stop(cuttingEffect, true);
            }
            ParticleSystem.MinMaxGradient color = GetVFXColorForCurrentTree();
            VFXPlaySettings settings = new VFXPlaySettings("CuttingEffect", effectTransform.position, effectTransform.rotation, color, effectTransform);
            cuttingEffect = vfxComponent.Play(settings);
        }
    }

    private void StopCuttingEffect()
    {
        if (vfxComponent != null && cuttingEffect != null)
        {
            vfxComponent.Stop(cuttingEffect);
            cuttingEffect = null;
        }
    }

    private ParticleSystem.MinMaxGradient GetVFXColorForCurrentTree()
    {
        if (cuttingItem == null) return effectColor;

        // 보석 등급 원목은 나무 종류와 무관하게 등급 색을 쓴다. 나무 종류 색보다 우선한다.
        if (cuttingItem.logState > LogState.Normal && logStateVFXColorDatas != null)
        {
            for (int i = 0; i < logStateVFXColorDatas.Count; i++)
            {
                if (logStateVFXColorDatas[i].logState == cuttingItem.logState)
                {
                    return logStateVFXColorDatas[i].effectColor;
                }
            }
        }

        if (treeVFXColorDatas != null)
        {
            for (int i = 0; i < treeVFXColorDatas.Count; i++)
            {
                if (treeVFXColorDatas[i].treeType == cuttingItem.treeType)
                {
                    return treeVFXColorDatas[i].effectColor;
                }
            }
        }

        return effectColor;
    }

    // 1회 왕복 사이클 내 정방향/역방향 비율 상수 (2:1 비율)
    private const float CYCLE_FORWARD_RATIO = 2f / 3f;
    private const float CYCLE_REVERSE_RATIO = 1f / 3f;
    private const float CYCLE_BASE_DURATION = 3f;

    /// <summary>
    /// 총 가공 소요 시간을 기준으로 수행할 총 왕복(Cycle) 횟수를 반환합니다.
    /// 3초 미만: 1회 왕복 (정:역 2:1)
    /// 3초 이상: Round(totalTime / 3.0)회 왕복 (각 3초 사이클 내 정2초/역1초)
    /// </summary>
    private int GetCycleCount(float _totalProcessingTime)
    {
        if (CYCLE_BASE_DURATION > _totalProcessingTime)
        {
            return 1;
        }

        return Mathf.Max(1, Mathf.RoundToInt(_totalProcessingTime / CYCLE_BASE_DURATION));
    }

    private void UpdateAnimation(float _deltaTime)
    {
        if (null == cuttingAnimationSprites || 0 == cuttingAnimationSprites.Count || null == visualSpriteRenderer) return;

        int totalFrames = cuttingAnimationSprites.Count;

        if (true == bIsCutting)
        {
            if (0f < maxDurability)
            {
                // 가공 진행률 (0.0 ~ 1.0)
                float progress = Mathf.Clamp01(1f - (cuttingItem.durability / maxDurability));

                float currentSpeed = GetCuttingSpeed();
                float totalTime = 0f < currentSpeed ? maxDurability / currentSpeed : 0f;
                int cycleCount = GetCycleCount(totalTime);

                // 전체 n회 왕복 구간에 대한 진행 위상 (0.0 ~ cycleCount)
                float totalCycleProgress = progress * cycleCount;
                int currentCycleIndex = Mathf.Min(Mathf.FloorToInt(totalCycleProgress), cycleCount - 1);
                float cycleProgress = totalCycleProgress - currentCycleIndex;

                // progress가 1.0(가공 완료)에 도달한 경우 마지막 사이클의 cycleProgress를 1.0으로 보정
                if (1f <= progress)
                {
                    cycleProgress = 1f;
                }

                // 1회 사이클 내에서 정방향(2/3) 및 역방향(1/3) 진행
                if (CYCLE_FORWARD_RATIO > cycleProgress)
                {
                    animProgress = cycleProgress / CYCLE_FORWARD_RATIO;
                    isReversing = false;
                }
                else
                {
                    animProgress = (1f - cycleProgress) / CYCLE_REVERSE_RATIO;
                    isReversing = true;
                }
            }
        }
        else
        {
            // 컷팅이 끝났거나 나무가 없을 경우 0프레임으로 되돌아가기
            if (0f < animProgress)
            {
                isReversing = true;
                animProgress -= _deltaTime;
                if (0f >= animProgress)
                {
                    animProgress = 0f;
                    isReversing = false;
                }
            }
        }

        int frameIndex = Mathf.Clamp(Mathf.FloorToInt(animProgress * (totalFrames - 1)), 0, totalFrames - 1);
        visualSpriteRenderer.sprite = cuttingAnimationSprites[frameIndex];
    }

    private void OnDisable()
    {
        StopCuttingEffect();
        // 씬 전환 등으로 비활성화되는 경우는 페이드아웃 없이 즉시 정지한다 (코루틴은 비활성 오브젝트에서 진행되지 않음).
        // 다른 커터가 아직 켜는 중이면 공용 루프는 계속된다.
        SharedCuttingLoop.ExitImmediate(this, false);
        wasForward = false;
    }
}