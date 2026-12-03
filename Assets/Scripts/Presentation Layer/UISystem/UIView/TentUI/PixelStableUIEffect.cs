using System;
using System.Reflection;
using Coffee.UIEffects;
using UnityEngine;

// UIEffect와 똑같이 동작하고, PixelStableImage 위에 붙었을 때 이동 알림만 그래픽의 정수 픽셀 이동 판정에 맡긴다.
//
// UIEffect(UIEffectBase)는 이동 알림(OnRectTransformDimensionsChange)마다 그래픽 메시를 다시 만들게 하는데,
// 메시 수정(UIEffectContext.ModifyMesh)은 입력 메시의 정점 · UV와 효과 설정값으로만 정해지고 그래픽의 위치를 읽지 않는다
// (반짝임 같은 화면 위치 연출은 메시가 아니라 재질의 시야 행렬로 움직인다). 거울 그림자만 기준 트랜스폼(transitionRoot)을 읽는다.
// 그래서 화면 정수 픽셀만큼 평행 이동해 PixelStableImage가 입력 메시를 그대로 둘 수 있으면, 다시 만들어도 같은 메시가 나온다.
// 그 판정을 PixelStableImage에 맡기고, 정수 이동이 아니면 그 자리에서 원래 UIEffect 처리(정점 다시 만들기 표시)를 한다.
//
// 또 UIEffectBase는 캔버스 갱신이 끝날 때마다(UIExtraCallbacks.onAfterCanvasRebuild) 반짝임 같은 화면 위치 연출용 시야 행렬을
// 다시 계산해 재질에 넣는데(UIEffectContext.UpdateViewMatrix), 그 계산에 들어가는 값(재질 · 기준 트랜스폼의 역행렬 · 크기 · 피벗 ·
// 루트 캔버스의 그리기 방식 · 카메라 유무 · 행렬 · 효과 설정값)이 지난번에 넣었을 때와 모두 같으면 같은 행렬을 다시 넣는 것뿐이라 건너뛴다.
// 재질이 다시 만들어지면(GetModifiedMaterial - 다른 속성을 복사해 오며 행렬이 바뀔 수 있음) 기억을 지워 그 프레임에 다시 넣는다.
// 반짝임이 흐르는 것은 셰이더의 _Time으로 움직여 이 행렬과 무관하다.
public class PixelStableUIEffect : UIEffect
{
    // 끄면(false) 원래 UIEffect처럼 캔버스 갱신마다 시야 행렬을 다시 넣는다(측정 · 대조용 스위치).
    public static bool bSkipSameViewMatrix = true;

    // UIEffectBase가 등록하는 캔버스 갱신 뒤 콜백과 그 콜백 목록(패키지 내부 형식이라 리플렉션으로 찾는다, 못 찾으면 원래대로 둔다)
    private static readonly FieldInfo s_BaseAfterCanvasRebuildField =
        typeof(UIEffectBase).GetField("_onAfterCanvasRebuild", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly EventInfo s_AfterCanvasRebuildEvent =
        typeof(UIEffectBase).Assembly.GetType("Coffee.UIEffectInternal.UIExtraCallbacks")?.GetEvent("onAfterCanvasRebuild", BindingFlags.Static | BindingFlags.Public);

    // 루트 캔버스 쪽 입력값은 효과마다 같으므로 캔버스 갱신 한 번(같은 갱신 번호 · 같은 루트 캔버스) 안에서 나눠 쓴다.
    // 갱신 번호는 캔버스 갱신이 시작될 때마다(preWillRenderCanvases, ForceUpdateCanvases 포함) 늘린다.
    private static int s_CanvasUpdateSerial;
    private static int s_RootInfoSerial = -1;
    private static Canvas s_RootInfoCanvas;
    private static RenderMode s_RootInfoRenderMode;
    private static bool s_RootInfoHasWorldCamera;
    private static Matrix4x4 s_RootInfoLocalToWorld;

    static PixelStableUIEffect()
    {
        Canvas.preWillRenderCanvases += OnCanvasUpdateStarting;
    }

    private static void OnCanvasUpdateStarting()
    {
        s_CanvasUpdateSerial++;
    }

    private Action onAfterCanvasRebuildCached;
    private bool isAfterCanvasRebuildSwapped;

    // 지난번에 시야 행렬을 넣었을 때의 입력값
    private bool hasViewMatrixInputs;
    private Material viewMaterial;
    private Matrix4x4 viewWorldToLocal;
    private Vector2 viewRectSize;
    private Vector2 viewPivot;
    private Canvas viewRootCanvas;
    private RenderMode viewRenderMode;
    private bool viewHasWorldCamera;
    private Matrix4x4 viewCanvasLocalToWorld;
    private bool viewKeepAspectRatio;
    private Flip viewFlip;
    private float viewTransitionRotation;
    private GradationMode viewGradationMode;
    private float viewGradationRotation;
    private ShadowMode viewShadowMode;
    private float viewShadowMirrorScale;
    private Vector2 viewShadowDistance;

    // 끄면(false) 원래 UIEffect와 똑같이 이동 알림마다 정점 다시 만들기를 표시하고, 위치에 따라 정점을 바꿀 수 있는 효과로 취급한다(측정·대조용 스위치).
    public static bool bDeferMoveToGraphic = true;

    // 메시 수정이 그래픽의 위치와 무관한지(거울 그림자는 기준 트랜스폼을 읽고, 기준 트랜스폼이 따로 있으면 그 크기에 따라 수정 여부가 바뀐다)
    public bool IsMeshModificationPositionIndependent()
    {
        return bDeferMoveToGraphic && ShadowMode.Mirror != shadowMode && transitionRoot == transform;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        hasViewMatrixInputs = false;
        SwapAfterCanvasRebuild();
    }

    protected override void OnDisable()
    {
        RestoreAfterCanvasRebuild();
        hasViewMatrixInputs = false;
        base.OnDisable();
    }

    public override Material GetModifiedMaterial(Material _baseMaterial)
    {
        hasViewMatrixInputs = false;
        return base.GetModifiedMaterial(_baseMaterial);
    }

    // 원래 콜백을 빼고 같은 일을 하되 입력값이 같으면 건너뛰는 콜백을 넣는다.
    private void SwapAfterCanvasRebuild()
    {
        if (isAfterCanvasRebuildSwapped || null == s_BaseAfterCanvasRebuildField || null == s_AfterCanvasRebuildEvent)
            return;

        Action baseCallback = s_BaseAfterCanvasRebuildField.GetValue(this) as Action;
        if (null == baseCallback)
            return;

        onAfterCanvasRebuildCached ??= OnAfterCanvasRebuildCached;
        s_AfterCanvasRebuildEvent.RemoveEventHandler(null, baseCallback);
        s_AfterCanvasRebuildEvent.AddEventHandler(null, onAfterCanvasRebuildCached);
        isAfterCanvasRebuildSwapped = true;
    }

    private void RestoreAfterCanvasRebuild()
    {
        if (false == isAfterCanvasRebuildSwapped)
            return;

        // 원래 콜백은 base.OnDisable이 빼려 하므로(이미 빠져 있어 아무 일 없음) 우리 것만 뺀다.
        s_AfterCanvasRebuildEvent.RemoveEventHandler(null, onAfterCanvasRebuildCached);
        isAfterCanvasRebuildSwapped = false;
    }

    // UIEffectBase.OnAfterCanvasRebuild와 같은 조건 · 같은 계산이고, 입력값이 지난번과 모두 같을 때만 넣기를 건너뛴다.
    private void OnAfterCanvasRebuildCached()
    {
        if (!effectMaterial || !graphic || !canvas || context == null) return;
        UIEffectContext ctx = context;
        if (!ctx.useViewMatrix) return;

        Material material = GetCurrentMaterial();
        RectTransform root = transitionRoot;
        Canvas rootCanvas = canvas.rootCanvas;
        if (!material || !root || !rootCanvas)
        {
            // 원래 계산에 맡긴다(재질이 없으면 원래도 아무것도 하지 않는다).
            hasViewMatrixInputs = false;
            ctx.UpdateViewMatrix(material, root, rootCanvas);
            return;
        }

        Matrix4x4 worldToLocal = root.worldToLocalMatrix;
        Vector2 rectSize = root.rect.size;
        Vector2 pivot = root.pivot;
        if (s_CanvasUpdateSerial != s_RootInfoSerial || false == ReferenceEquals(rootCanvas, s_RootInfoCanvas))
        {
            s_RootInfoSerial = s_CanvasUpdateSerial;
            s_RootInfoCanvas = rootCanvas;
            s_RootInfoRenderMode = rootCanvas.renderMode;
            s_RootInfoHasWorldCamera = rootCanvas.worldCamera;
            s_RootInfoLocalToWorld = rootCanvas.transform.localToWorldMatrix;
        }

        RenderMode renderMode = s_RootInfoRenderMode;
        bool hasWorldCamera = s_RootInfoHasWorldCamera;
        Matrix4x4 canvasLocalToWorld = s_RootInfoLocalToWorld;

        if (bSkipSameViewMatrix && hasViewMatrixInputs &&
            ReferenceEquals(material, viewMaterial) && IsSame(worldToLocal, viewWorldToLocal) &&
            rectSize == viewRectSize && pivot == viewPivot && ReferenceEquals(rootCanvas, viewRootCanvas) &&
            renderMode == viewRenderMode && hasWorldCamera == viewHasWorldCamera && IsSame(canvasLocalToWorld, viewCanvasLocalToWorld) &&
            ctx.m_TransitionKeepAspectRatio == viewKeepAspectRatio && ctx.m_Flip == viewFlip &&
            ctx.m_TransitionRotation == viewTransitionRotation && ctx.m_GradationMode == viewGradationMode &&
            ctx.m_GradationRotation == viewGradationRotation && ctx.m_ShadowMode == viewShadowMode &&
            ctx.m_ShadowMirrorScale == viewShadowMirrorScale && ctx.m_ShadowDistance == viewShadowDistance)
        {
            return;
        }

        ctx.UpdateViewMatrix(material, root, rootCanvas);

        hasViewMatrixInputs = true;
        viewMaterial = material;
        viewWorldToLocal = worldToLocal;
        viewRectSize = rectSize;
        viewPivot = pivot;
        viewRootCanvas = rootCanvas;
        viewRenderMode = renderMode;
        viewHasWorldCamera = hasWorldCamera;
        viewCanvasLocalToWorld = canvasLocalToWorld;
        viewKeepAspectRatio = ctx.m_TransitionKeepAspectRatio;
        viewFlip = ctx.m_Flip;
        viewTransitionRotation = ctx.m_TransitionRotation;
        viewGradationMode = ctx.m_GradationMode;
        viewGradationRotation = ctx.m_GradationRotation;
        viewShadowMode = ctx.m_ShadowMode;
        viewShadowMirrorScale = ctx.m_ShadowMirrorScale;
        viewShadowDistance = ctx.m_ShadowDistance;
    }

    private static bool IsSame(Matrix4x4 _a, Matrix4x4 _b)
    {
        return _a.m00 == _b.m00 && _a.m01 == _b.m01 && _a.m02 == _b.m02 && _a.m03 == _b.m03 &&
               _a.m10 == _b.m10 && _a.m11 == _b.m11 && _a.m12 == _b.m12 && _a.m13 == _b.m13 &&
               _a.m20 == _b.m20 && _a.m21 == _b.m21 && _a.m22 == _b.m22 && _a.m23 == _b.m23 &&
               _a.m30 == _b.m30 && _a.m31 == _b.m31 && _a.m32 == _b.m32 && _a.m33 == _b.m33;
    }

    protected override void OnRectTransformDimensionsChange()
    {
        if (bDeferMoveToGraphic && isActiveAndEnabled && graphic is PixelStableImage pixelStableImage && pixelStableImage.TryDeferModifierMoveNotification(this))
            return;

        base.OnRectTransformDimensionsChange();
    }
}
