/// <summary>
/// 뎁스 스택(UIDepthController)의 맨 위 뷰가 닫히기 직전에 "뒤로 가기"를 먼저 처리할 기회를 받는 인터페이스입니다.
///
/// 창 안에 단계가 있는 화면(내비의 대지역 → 소지역, 인벤토리 → 상세 등)은 취소(패드 B / ESC) 한 번에
/// 창 전체가 닫히는 대신 안쪽 단계를 한 칸 되돌려야 합니다. IUIDepthCloseable에는 IsActive/Hide()만 있어
/// 뷰가 "이 취소는 내가 처리했으니 닫지 마라"고 답할 방법이 없었기 때문에 이 통로를 둡니다.
///
/// IUIDepthCloseable과 함께 구현합니다. 뎁스 스택에 올라가 있는 뷰에서만 호출됩니다.
/// </summary>
public interface IUIDepthBackHandler
{
    /// <summary>
    /// 창을 닫기 전에 뷰 안쪽 단계를 한 칸 되돌렸으면 true(= 창을 닫지 않음)를 반환합니다.
    /// 되돌릴 단계가 없으면 false를 반환하고, 그러면 평소처럼 Hide()가 불립니다.
    /// </summary>
    bool TryHandleBack();
}
