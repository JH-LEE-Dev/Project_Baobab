using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 감사 티켓을 가지면 마을 오프로드 자리에 프로펠러기를 세운다. TownObjectManager에 실행 중에 붙는다(일반 모드에서는 만들어지지 않는다).
///
///  - 특성 창을 연 채 티켓을 찍으면 창을 닫을 때 전리품 진화 연출과 함께 바뀐다. 세이브 불러오기 등 창 밖에서 켜지면 바로 바뀐다.
///  - 본편 오프로드는 그대로 두고 그림만 속성 블록 알파 0으로 감춘다. 충돌·상호작용 범위·운반 상자는 본편 것을 그대로 쓴다.
///  - 이 상태로 타면 새 게임+ 엔딩이 시작된다(TownProductionManager.StartNGPlusEndingDeparture). 엔딩을 본 뒤에는 숲으로 다시 떠날 수 있게 오프로드로 돌아온다.
/// </summary>
public sealed class NGPlusTownAirplane : MonoBehaviour
{
    // 진화 연출의 바닥 고리가 땅에 놓이는 높이(NGPlusAirplaneReveal 프리팹의 바닥 거리 16px와 같다)
    private static readonly Vector3 RevealOffset = new Vector3(0f, 0.5f, 0f);

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");

    private TownObjectManager manager;
    private NGPlusEndingSet endingSet;
    private NGPlusAirplane airplane;
    private NGPlusAirplaneReveal reveal;
    private MaterialPropertyBlock hideBlock;
    private SpriteRenderer[] hiddenRenderers;
    private Transform hiddenShadow;
    private Vector3 hiddenShadowScale;

    private bool bTicket;
    private bool bEndingSeen;
    private bool bTentUIOpen;
    private bool bRevealPending; // 창을 닫을 때 연출과 함께 바꾼다
    private bool bRevealing;     // 연출이 재생 중이고 폭발 시각에 바꾼다
    private bool bDeparting;

    /// <summary>이 상태로 타면 새 게임+ 엔딩이 시작되는지.</summary>
    public bool IsReady => bTicket && false == bEndingSeen && null != endingSet && null != manager.offroadVehicle;
    public bool HasTicket => bTicket;

    /// <summary>TownSystem.CanStartEnding이 부른다. _bBlocked는 본편과 같은 나머지 조건(이미 출발함·튜토리얼·마을이 아님).</summary>
    public static bool CanStartEnding(TownObjectManager _manager, bool _bBlocked)
    {
        return false == _bBlocked && BuildInfo.IsFullRelease && null != _manager && Of(_manager).IsReady;
    }

    public static NGPlusTownAirplane Of(TownObjectManager _manager)
    {
        if (_manager.TryGetComponent(out NGPlusTownAirplane found)) return found;

        NGPlusTownAirplane created = _manager.gameObject.AddComponent<NGPlusTownAirplane>();
        created.manager = _manager;
        InDungeonObjectManager provider = FindAnyObjectByType<InDungeonObjectManager>(FindObjectsInactive.Include);
        created.endingSet = null != provider && null != provider.NGPlusVfx ? provider.NGPlusVfx.endingSet : null;
        return created;
    }

    public void SetTicket(bool _bTicket)
    {
        bool bNewlyAcquired = _bTicket && false == bTicket;
        bTicket = _bTicket;

        // 특성 창에서 새로 찍었으면 창이 닫힐 때(SetTentUIOpen(false)) 연출과 함께 바꾼다.
        if (bNewlyAcquired && bTentUIOpen && IsReady)
        {
            bRevealPending = true;
            return;
        }

        bRevealPending = false;
        Refresh();
    }

    public void SetEndingSeen(bool _bEndingSeen)
    {
        bEndingSeen = _bEndingSeen;
        Refresh();
    }

    /// <summary>마을 오프로드가 놓인 직후(TownObjectManager.ReadyObj).</summary>
    public void TownReady()
    {
        bTentUIOpen = false;
        bRevealPending = false;
        bRevealing = false;
        bDeparting = false;
        Refresh();
    }

    public void SetTentUIOpen(bool _bOpen)
    {
        bTentUIOpen = _bOpen;
        if (_bOpen || false == bRevealPending) return;

        bRevealPending = false;
        if (IsReady) PlayReveal();
    }

    /// <summary>엔딩 출발: 바뀌는 연출이 아직 끝나지 않았으면 바로 끝내고 비행기를 돌려준다. 이때부터 자리는 출발 연출이 옮긴다.</summary>
    public NGPlusAirplane BeginDeparture()
    {
        bRevealPending = false;
        bRevealing = false;
        Refresh();
        if (null == airplane) return null;

        bDeparting = true;
        airplane.StopRevealPop();
        airplane.SetOutline(false);
        NGPlusEndingContext.Begin(endingSet);
        return airplane;
    }

    private void Refresh()
    {
        if (bRevealing) return;

        if (IsReady) Show();
        else Hide();
    }

    private void Show()
    {
        if (null != airplane) return;

        OffroadVehicleObj vehicle = manager.offroadVehicle;
        airplane = NGPlusAirplane.Create(endingSet, vehicle.transform, vehicle.transform.position);
        if (null != airplane) SetVehicleHidden(vehicle, true);
    }

    private void Hide()
    {
        if (null == airplane) return;

        Destroy(airplane.gameObject);
        airplane = null;
        if (null != manager.offroadVehicle) SetVehicleHidden(manager.offroadVehicle, false);
    }

    private void PlayReveal()
    {
        OffroadVehicleObj vehicle = manager.offroadVehicle;
        if (null == endingSet.revealPrefab || false == vehicle.isActiveAndEnabled)
        {
            Refresh();
            return;
        }

        if (null == reveal) reveal = Instantiate(endingSet.revealPrefab, vehicle.transform);
        reveal.transform.position = vehicle.transform.position + RevealOffset;

        bRevealing = true;
        PresentationLayer.Environment.LootDisplayObject.PlayEvolveStartSound(vehicle.transform.position);
        int layerId = null != vehicle.baseSR ? vehicle.baseSR.sortingLayerID : 0;
        reveal.Play(layerId, -Mathf.RoundToInt(vehicle.transform.position.y * 100f), OnRevealBurst);
    }

    // 진화 연출의 폭발 시각. 그 사이 특성이 되돌려졌거나 출발했으면 아무것도 하지 않는다.
    private void OnRevealBurst()
    {
        if (false == bRevealing) return;

        bRevealing = false;
        Refresh();
        if (null == airplane || false == airplane.isActiveAndEnabled) return;

        PresentationLayer.Environment.LootDisplayObject.PlayEvolveBurstSound(airplane.transform.position);
        airplane.PlayRevealPop();
    }

    // 본편 차 그림을 감추거나 되돌린다. 렌더러 켜짐·정렬은 건드리지 않는다.
    private void SetVehicleHidden(OffroadVehicleObj _vehicle, bool _bHidden)
    {
        if (null == hideBlock)
        {
            hideBlock = new MaterialPropertyBlock();
            Color clear = new Color(1f, 1f, 1f, 0f);
            hideBlock.SetColor(ColorId, clear);
            hideBlock.SetColor(BaseColorId, clear);
            hideBlock.SetColor(OutlineColorId, clear);
        }

        if (_bHidden) hiddenRenderers = CollectVehicleRenderers(_vehicle);
        ApplyHideBlock(_bHidden);
        if (false == _bHidden) hiddenRenderers = null;

        // 그림자 셰이더는 투명해도 스텐실을 남겨 비행기 그림자를 파먹으므로 크기로 감춘다.
        Transform shadow = _vehicle.transform.Find("Shadow");
        if (null == shadow) return;
        if (_bHidden)
        {
            if (hiddenShadow != shadow)
            {
                hiddenShadow = shadow;
                hiddenShadowScale = shadow.localScale;
            }
            shadow.localScale = Vector3.zero;
        }
        else if (hiddenShadow == shadow)
        {
            shadow.localScale = hiddenShadowScale;
        }
    }

    private static SpriteRenderer[] CollectVehicleRenderers(OffroadVehicleObj _vehicle)
    {
        System.Collections.Generic.List<SpriteRenderer> found = new System.Collections.Generic.List<SpriteRenderer>(16);
        Transform body = _vehicle.transform.Find("Animator/Visual");
        Transform wheel = _vehicle.transform.Find("Animator/Wheel");
        if (null != body) found.AddRange(body.GetComponentsInChildren<SpriteRenderer>(true));
        if (null != wheel) found.AddRange(wheel.GetComponentsInChildren<SpriteRenderer>(true));
        return found.ToArray();
    }

    private void ApplyHideBlock(bool _bHidden)
    {
        if (null == hiddenRenderers) return;

        for (int i = 0; i < hiddenRenderers.Length; i++)
        {
            if (null != hiddenRenderers[i]) hiddenRenderers[i].SetPropertyBlock(_bHidden ? hideBlock : null);
        }
    }

    // 본편 차의 상호작용 외곽선이 켜지고 꺼지는 것을 비행기 외곽선이 그대로 따라간다.
    private void LateUpdate()
    {
        if (null == airplane) return;

        // 본편 차의 번쩍임(PlayShinyEffect)이 속성 블록을 갈아 끼우므로 매 프레임 다시 감춘다.
        ApplyHideBlock(true);
        if (bDeparting) return;

        OffroadVehicleObj vehicle = manager.offroadVehicle;
        if (null == vehicle || null == vehicle.baseOutlineStencilSR) return;

        airplane.SetOutline(vehicle.baseOutlineStencilSR.gameObject.activeInHierarchy);
    }
}
