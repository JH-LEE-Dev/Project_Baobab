using UnityEngine;

public interface ITownObjSystemCH 
{
    public void CanTravel();
    public void SetPicnicBasket(bool _bPicnicBasket);
    /// <summary>[새 게임+ 전용] 감사 티켓. 새 게임+가 아니면 아무것도 하지 않는다.</summary>
    public void SetAppreciationTicket(bool _bTicket);
}
