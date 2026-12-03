using Coffee.UIEffects;

// UIEffect와 똑같이 동작하고, PixelStableImage 위에 붙었을 때 이동 알림만 그래픽의 정수 픽셀 이동 판정에 맡긴다.
//
// UIEffect(UIEffectBase)는 이동 알림(OnRectTransformDimensionsChange)마다 그래픽 메시를 다시 만들게 하는데,
// 메시 수정(UIEffectContext.ModifyMesh)은 입력 메시의 정점 · UV와 효과 설정값으로만 정해지고 그래픽의 위치를 읽지 않는다
// (반짝임 같은 화면 위치 연출은 메시가 아니라 재질의 시야 행렬로 움직인다). 거울 그림자만 기준 트랜스폼(transitionRoot)을 읽는다.
// 그래서 화면 정수 픽셀만큼 평행 이동해 PixelStableImage가 입력 메시를 그대로 둘 수 있으면, 다시 만들어도 같은 메시가 나온다.
// 그 판정을 PixelStableImage에 맡기고, 정수 이동이 아니면 그 자리에서 원래 UIEffect 처리(정점 다시 만들기 표시)를 한다.
public class PixelStableUIEffect : UIEffect
{
    // 끄면(false) 원래 UIEffect와 똑같이 이동 알림마다 정점 다시 만들기를 표시하고, 위치에 따라 정점을 바꿀 수 있는 효과로 취급한다(측정·대조용 스위치).
    public static bool bDeferMoveToGraphic = true;

    // 메시 수정이 그래픽의 위치와 무관한지(거울 그림자는 기준 트랜스폼을 읽고, 기준 트랜스폼이 따로 있으면 그 크기에 따라 수정 여부가 바뀐다)
    public bool IsMeshModificationPositionIndependent()
    {
        return bDeferMoveToGraphic && ShadowMode.Mirror != shadowMode && transitionRoot == transform;
    }

    protected override void OnRectTransformDimensionsChange()
    {
        if (bDeferMoveToGraphic && isActiveAndEnabled && graphic is PixelStableImage pixelStableImage && pixelStableImage.TryDeferModifierMoveNotification(this))
            return;

        base.OnRectTransformDimensionsChange();
    }
}
