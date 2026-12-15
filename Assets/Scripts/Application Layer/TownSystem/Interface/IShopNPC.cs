using System;
using UnityEngine;

public interface IShopNPC
{
    public Transform npcTransform { get; }
    public long currentMoney { get; }
    public event Action ShopMoneyChangedEvent;
    public event Action<bool> RemoteDepositModeChangedEvent;
    /// <summary>자동 입금으로 상점 돈 HUD가 숨겨져 있는지(이때는 "+금액"만 띄운다).</summary>
    public bool IsRemoteDepositLocked { get; }
    /// <summary>자동 입금 중 상점에 들어온 금액. 상점 돈 HUD 자리에 "+금액"으로 띄운다.</summary>
    public event Action<long> RemoteDepositAmountShownEvent;
}
