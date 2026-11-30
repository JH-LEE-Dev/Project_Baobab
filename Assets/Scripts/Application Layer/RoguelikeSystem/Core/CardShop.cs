using System;
using System.Collections.Generic;

/// <summary>카드 선택 한 번의 결과. 카드 UI 연출과 효과 적용이 이 값을 그대로 받는다.</summary>
public struct CardPurchaseResult
{
    public int offerIndex;
    public CardDefinitionSO card;
    /// <summary>고른 뒤의 레벨.</summary>
    public int newLevel;
    public bool bNewCard;
    public ECardDisplayGrade displayGrade;
}

public enum ECardShopResult
{
    Success = 0,
    NotOpen = 1,
    InvalidIndex = 2,
    RerollNotAllowed = 4,
}

/// <summary>
/// 카드 선택 단계의 규칙(제시·선택·리롤). 기획서 v3.4 4-1 "선택 단계 규칙".
///   - 모든 카드는 무료다. 골드·가격은 없다.
///   - 리롤은 카드 칸마다 정해진 횟수(rerollsPerSlot, 1회)만. 누른 칸의 카드 한 장만 바꾸고 다른 칸은 그대로다.
///     쓰지 않아도 다음 선택으로 이월하지 않는다. 첫 선택도 같다. 바꿀 후보가 없으면 횟수를 쓰지 않는다(4-2 "리롤 후보 없음").
///   - 건너뛰기는 없다. 카드를 고르면 선택이 닫히고 런 컨트롤러가 다음 단계(지형 전환 또는 전투)로 넘어간다.
/// 이름의 Buy·Purchase는 v2.3까지의 구매 흐름에서 온 것으로, 지금은 "고르기"를 뜻한다(UI 이벤트 이름과 맞춘다).
/// </summary>
public sealed class CardShop
{
    public event Action OffersChangedEvent;
    public event Action<CardPurchaseResult> CardPurchasedEvent;
    public event Action ModifiersChangedEvent;

    private readonly CardOfferGenerator generator = new CardOfferGenerator();
    private readonly List<CardOffer> offers = new List<CardOffer>(8);
    private readonly List<CardEffectEntry> effectScratch = new List<CardEffectEntry>(32);
    /// <summary>이번 선택 단계에 나온 카드(처음 제시 + 리롤로 들어오고 나간 카드). 리롤 후보에서 뺀다(기획서 v3.4 4-2 "리롤").</summary>
    private readonly List<CardDefinitionSO> shownThisSelection = new List<CardDefinitionSO>(16);
    /// <summary>칸별 남은 리롤 횟수. 크기는 offerCount, Open에서 채우고 Close · ResetRun에서 0.</summary>
    private int[] rerollsLeft = new int[0];

    private CardDatabaseSO database;
    private RoguelikeBalanceSO balance;
    private RunBuildState build;
    private RunModifiers modifiers;

    public bool IsOpen { get; private set; }
    public bool IsFirstPick { get; private set; }
    public IReadOnlyList<CardOffer> Offers => offers;

    /// <summary>제시된 _offerIndex번 칸에 리롤이 남아 있는지. 후보가 있는지는 보지 않는다(없으면 TryRerollSlot이 거절하고 횟수를 쓰지 않는다).</summary>
    public bool CanRerollSlot(int _offerIndex)
    {
        if (false == IsOpen || _offerIndex < 0 || _offerIndex >= offers.Count || _offerIndex >= rerollsLeft.Length) return false;
        return offers[_offerIndex].IsValid && rerollsLeft[_offerIndex] > 0;
    }

    public void Initialize(CardDatabaseSO _database, RoguelikeBalanceSO _balance, RunBuildState _build, RunModifiers _modifiers)
    {
        database = _database;
        balance = _balance;
        build = _build;
        modifiers = _modifiers;
    }

    public void ResetRun(int _seed)
    {
        generator.ResetRun(_seed);
        offers.Clear();
        IsOpen = false;
        IsFirstPick = false;
        shownThisSelection.Clear();
        Array.Clear(rerollsLeft, 0, rerollsLeft.Length);
        RecalculateModifiers();
    }

    public void Open(bool _bFirstPick)
    {
        IsFirstPick = _bFirstPick;

        int slotCount = Math.Max(1, balance.offerCount);
        if (rerollsLeft.Length != slotCount) rerollsLeft = new int[slotCount];
        int perSlot = Math.Max(0, balance.rerollsPerSlot);
        for (int i = 0; i < rerollsLeft.Length; i++) rerollsLeft[i] = perSlot;

        IsOpen = true;
        Regenerate();

        shownThisSelection.Clear();
        for (int i = 0; i < offers.Count; i++)
        {
            if (offers[i].IsValid) shownThisSelection.Add(offers[i].card);
        }
    }

    public void Close()
    {
        IsOpen = false;
        shownThisSelection.Clear();
        Array.Clear(rerollsLeft, 0, rerollsLeft.Length);
    }

    /// <summary>
    /// 제시된 _offerIndex번 카드를 고른다. 성공하면 선택이 닫힌다.
    /// _discardedOfferIndices에는 같은 배타 그룹(또는 재료가 겹치는 조합)이라 함께 사라져야 하는 다른 제시 카드의 인덱스가 담긴다(기획서 10-3 "배타 카드 소멸").
    /// </summary>
    public ECardShopResult TryBuy(int _offerIndex, out CardPurchaseResult _result, List<int> _discardedOfferIndices)
    {
        _result = default;
        _discardedOfferIndices?.Clear();

        if (false == IsOpen) return ECardShopResult.NotOpen;
        if (_offerIndex < 0 || _offerIndex >= offers.Count || false == offers[_offerIndex].IsValid) return ECardShopResult.InvalidIndex;

        CardOffer offer = offers[_offerIndex];

        // 제시 이후 이미 MAX가 됐거나 배타로 막힌 카드는 고를 수 없다.
        if (build.IsMax(offer.card) || build.IsExcluded(offer.card)) return ECardShopResult.InvalidIndex;

        build.Acquire(offer.card);

        _result = new CardPurchaseResult
        {
            offerIndex = _offerIndex,
            card = offer.card,
            newLevel = build.GetLevel(offer.card),
            bNewCard = offer.bNewCard,
            displayGrade = offer.displayGrade,
        };

        if (null != _discardedOfferIndices)
        {
            for (int i = 0; i < offers.Count; i++)
            {
                if (i == _offerIndex || false == offers[i].IsValid) continue;
                if (offer.card.ConflictsWith(offers[i].card)) _discardedOfferIndices.Add(i);
            }
        }

        Close();
        RecalculateModifiers();
        CardPurchasedEvent?.Invoke(_result);

        return ECardShopResult.Success;
    }

    /// <summary>
    /// 제시된 _offerIndex번 칸의 카드 한 장만 바꾼다(기획서 v3.4 4-1 · 4-2 "리롤"). 칸마다 정해진 횟수만 쓸 수 있다.
    /// 우선순위 없이 균등하게 뽑고, 이번 선택에 이미 나온 카드는 다시 나오지 않으며, 바꾸는 카드가 유일한 액티브면 액티브로 바꾼다.
    /// 후보가 없으면 RerollNotAllowed를 돌려주고 횟수를 쓰지 않는다.
    /// </summary>
    public ECardShopResult TryRerollSlot(int _offerIndex)
    {
        if (false == IsOpen) return ECardShopResult.NotOpen;
        if (_offerIndex < 0 || _offerIndex >= offers.Count || false == offers[_offerIndex].IsValid) return ECardShopResult.InvalidIndex;
        if (false == CanRerollSlot(_offerIndex)) return ECardShopResult.RerollNotAllowed;

        CardOfferContext ctx = CreateContext();
        if (false == generator.RerollSlot(in ctx, offers, _offerIndex, shownThisSelection)) return ECardShopResult.RerollNotAllowed;

        shownThisSelection.Add(offers[_offerIndex].card);
        rerollsLeft[_offerIndex]--;

        return ECardShopResult.Success;
    }

    /// <summary>디버그·테스트용. 제시와 무관하게 카드를 바로 얻는다(선택 횟수에는 센다).</summary>
    public bool GrantDirect(CardDefinitionSO _card)
    {
        if (false == build.Acquire(_card)) return false;
        RecalculateModifiers();
        return true;
    }

    public void RecalculateModifiers()
    {
        // 보유 카드나 레벨이 바뀌는 모든 경로(선택·디버그 지급·런 초기화)가 여기를 지난다.
        RunEffectResolver.Resolve(build, modifiers, effectScratch);
        ModifiersChangedEvent?.Invoke();
    }

    private void Regenerate()
    {
        CardOfferContext ctx = CreateContext();
        generator.Generate(in ctx, offers);
        OffersChangedEvent?.Invoke();
    }

    private CardOfferContext CreateContext()
    {
        return new CardOfferContext
        {
            database = database,
            build = build,
            balance = balance,
            bFirstPick = IsFirstPick,
        };
    }
}
