using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

// 픽셀 퍼펙트 캔버스에서 움직이는 Image의 메시 재생성 비용을 줄인 Image. 화면에 그려지는 결과는 Image와 같다.
//
// 픽셀 퍼펙트 캔버스는 그래픽이 움직인 프레임에 크기 변경 알림(OnRectTransformDimensionsChange)을 보내고(그 프레임의 캔버스 갱신 뒤에 온다),
// 그래픽은 다음 프레임의 캔버스 갱신에서 그때의 위치로 메시를 다시 만든다. 이 흐름은 그대로 두고 다시 만드는 순간에만 손을 댄다.
//
// 1) 화면이 정수 픽셀만큼만 움직였으면 메시를 그대로 둔다.
//    단순(Simple) Image 메시는 픽셀 보정 사각형(GetPixelAdjustedRect)과 스프라이트·색 같은 자기 설정으로만 정해지는데,
//    화면이 정수 픽셀만큼만 움직이면(마우스 드래그) 보정 사각형이 부동소수 오차(실측 0.001픽셀 미만)만큼만 달라진다.
//    다시 만들 차례에 지금 올라가 있는 메시의 보정 사각형과 지금 값이 화면에서 SameSnapTolerancePixels 안이고,
//    그 사이 정점 변경 요청이 이동 알림에서만 왔으면 다시 만들어도 같은 픽셀에 그려지므로 그대로 둔다.
//    비교 기준은 직전 프레임이 아니라 메시를 만든 순간이라 오차가 쌓이지 않는다.
//    색·스프라이트 등 다른 변경은 SetVerticesDirty를 직접 부르므로 원래대로 다시 만든다.
//    줌처럼 전부 다시 만들어야 하는 프레임에서는 판정이 연달아 "다시 만들기"로 나오므로, 그 프레임의 나머지는 판정하지 않는다.
//    가로·세로 채움(Filled) Image도 메시가 보정 사각형과 채움 설정으로만 정해지므로 같은 판정을 쓴다(채움 끝이 화면 반 픽셀 근처면 제외, TryPopulateLinearFilledSprite).
//
// 2) 보정 사각형을 같은 자리에 겹친 그림끼리 나눠 쓴다.
//    보정 사각형을 구하는 호출은 깊은 계층에서 비싸다(원래 재생성 비용의 절반쯤). 보정 사각형은 자기 로컬 사각형과
//    월드 변환(자기 로컬 위치·회전·크기 + 부모 사슬)과 캔버스로 정해지므로, 같은 캔버스 갱신 안에서 직전 그래픽과
//    부모·캔버스가 같고 로컬 사각형·위치·회전·크기가 비트까지 같으면 직전에 구한 값이 곧 자기 값이다.
//    메시를 다시 만들 때도 이 값을 쓰려고, 단순 스프라이트의 사각형 메시는 Image.GenerateSimpleSprite와 같은 식으로 여기서 만든다
//    (비율 유지·스프라이트 메시·다른 Image 종류·스프라이트 없음은 원래 Image가 만든다).
//
// 3) 화면 정수 픽셀만큼 평행 이동만 한 그래픽은 재구성 대기열에 넣지 않는다.
//    1)은 대기열에 들어온 뒤 "그대로 둬도 되나"를 보정 사각형으로 확인하는데, 그 확인과 대기열 처리 자체가 그래픽마다 든다.
//    이동 알림을 받으면 바로 대기열에 넣지 않고 모아 두었다가, 다음 캔버스 갱신 직전(예전에 대기열을 처리하던 바로 그 갱신, 같은 위치)에
//    메시를 만든 순간의 월드 행렬 · 루트 캔버스 역행렬과 지금 것을 비교한다. 루트 캔버스 · 배율 · 루트 역행렬이 그대로이고, 월드 행렬의 회전·크기 부분이 비트까지 같고
//    루트 캔버스 기준 이동이 화면 정수 픽셀(SameSnapTolerancePixels 안)이며 로컬 사각형이 같으면, 보정 사각형의 두 꼭짓점이 모두 같은 정수만큼 옮겨져 1)의 판정도 반드시 "그대로 둔다"이므로 아무것도 하지 않는다.
//    메시를 만들 때 꼭짓점이 화면 반 픽셀 경계 근처(이번 이동이 정수에서 벗어난 양 + halfPixelGuardPixels 안)였으면 반올림이 갈릴 수 있어 이 건너뛰기를 쓰지 않는다.
//    그 밖의 경우(소수 이동·줌·크기 변경·다른 정점 변경 대기·메시 수정 컴포넌트 등)는 그 자리에서 원래 이동 알림 처리(대기열 + 레이아웃 표시)를 한다.
//    레이아웃 다시 계산은 위치가 아니라 크기·설정으로 정해지므로, 크기가 그대로인 평행 이동에서 빼도 결과가 같다.
//    같은 오브젝트의 PixelStableUIEffect(위치와 무관한 UIEffect)가 받는 이동 알림도 여기에 맡겨, 정수 이동이 아니면 효과의 원래 처리를 대신 한다.
public class PixelStableImage : Image
{
    // 래스터라이저의 서브픽셀 격자(보통 1/256픽셀) 반 칸(약 0.002픽셀)보다 작게 잡는다.
    private const float SameSnapTolerancePixels = 0.001f;

    // 채움(Filled) 그림의 채움 끝이 화면 반 픽셀(픽셀 중심)에서 이보다 가까우면 메시를 그대로 둘 근거를 적지 않는다(TryPopulateLinearFilledSprite).
    private const float HalfPixelMarginPixels = 0.01f;

    // 3)의 건너뛰기에 필요한 여유: 메시를 만들 때 꼭짓점이 화면 반 픽셀 경계에서 (이번 이동이 정수 픽셀에서 벗어난 양 + 이 값) 넘게 떨어져 있어야 한다.
    // 이동이 정수에서 벗어난 만큼은 꼭짓점이 경계 쪽으로 갈 수 있으므로 따로 더하고, 이 값은 계산 순서 차이에 따른 부동소수 오차 몫이다.
    // 예전에는 벗어난 양과 상관없이 0.01을 요구해, 줌 뒤 시야 소수부가 그 띠에 걸리면 노드 그림 수백 장이 끌기 프레임마다 보정 사각형을 다시 확인했다.
    // 도구가 0으로 바꿔 경계에서 판정이 실제로 갈리는 거리를 잰다(측정·대조용).
    public static float halfPixelGuardPixels = 0.002f;

    // 끄면(false) 예전처럼 이동 알림마다 바로 재구성 대기열에 넣는다(측정·대조용 스위치).
    public static bool bDeferIntegerMoveNotifications = true;

    // 이동 알림을 받고 다음 캔버스 갱신 직전에 확인할 그래픽
    private static readonly List<PixelStableImage> deferredMoveChecks = new List<PixelStableImage>(512);

    // 한 프레임에 그대로 둔 그래픽 없이 이만큼 "다시 만들기" 판정이 나오면 전부 다시 만드는 프레임으로 본다.
    // 노드 하나가 모션으로 혼자 움직일 때(그림 최대 7장)는 넘지 않게 잡는다.
    // 잘못 봐도(실은 그대로 둘 수 있었어도) 원래 Image처럼 다시 만들 뿐이라 화면은 같다.
    private const int RejectsBeforeSkippingCheck = 8;

    // 바로 앞 프레임도 전부 다시 만드는 프레임이었으면(줌이 이어지는 중) 이만큼만 판정하고 판단한다.
    private const int RejectsBeforeSkippingCheckWhenSustained = 2;

    private static readonly List<Component> meshModifierBuffer = new List<Component>(4);

    // 이번 프레임에 그대로 둔 횟수·다시 만들기로 판정한 횟수(같이 움직인 그래픽은 판정이 대개 같다)
    private static int judgedFrame = -1;
    private static int keptThisFrame;
    private static int rejectedThisFrame;
    private static bool wasAllRebuildPreviousFrame;

    // 직전 그래픽의 픽셀 보정 사각형과 그때의 조건(같은 자리에 겹친 그림들이 나눠 쓴다)
    private static int canvasUpdateSerial;
    private static int sharedSerial = -1;
    private static Transform sharedParent;
    private static Canvas sharedCanvas;
    private static Rect sharedRect;
    private static Vector3 sharedLocalPosition;
    private static Quaternion sharedLocalRotation;
    private static Vector3 sharedLocalScale;
    private static Rect sharedAdjustedRect;
    private static bool hasSharedPixelsPerUnit;
    private static float sharedPixelsPerUnit;

    // 지금 CanvasRenderer에 올라가 있는 메시의 보정 사각형(메시를 만들 때 쓴 값)
    private bool hasBuiltSnapshot;
    private Vector2 builtMin;
    private Vector2 builtMax;

    // 메시를 만든 순간의 월드 행렬 · 로컬 사각형 · 루트 캔버스와 그 역행렬 · 배율(3)의 건너뛰기 판정 기준)
    private bool hasBuiltPlacement;
    private Matrix4x4 builtWorldMatrix;
    private Matrix4x4 builtRootInverse;
    private Rect builtLocalRect;
    private Canvas builtRootCanvas;
    private float builtScaleFactor;
    // 메시를 만든 순간 꼭짓점이 화면 반 픽셀 경계에서 떨어져 있었는지(0 = 아직 안 봄, 1 = halfPixelGuardPixels 이상 떨어짐, 2 = 그보다 가까움). 처음 확인할 때 한 번만 계산한다.
    private byte builtMarginState;
    // 그때 네 꼭짓점 좌표 중 반 픽셀 경계에 가장 가까운 것의 거리(화면 픽셀). builtMarginState가 0이 아닐 때만 뜻이 있다.
    private float builtHalfPixelClearance;
    private bool isMoveCheckDeferred;

    // 캔버스 갱신 한 번 안에서 같은 캔버스의 루트 캔버스 · 배율 · 루트 역행렬은 같다(갱신 도중 루트 캔버스는 움직이지 않는다).
    private static int rootInfoSerial = -1;
    private static Canvas rootInfoCanvas;
    private static Canvas rootInfoRoot;
    private static float rootInfoScaleFactor;
    private static Matrix4x4 rootInfoInverse;

    // 위치에 따라 정점을 바꿀 수 있는 켜진 메시 수정 컴포넌트가 있는지(있으면 늘 다시 만든다).
    // 위치와 무관한 PixelStableUIEffect는 세지 않는다(입력 메시가 같으면 수정 결과도 같다).
    private bool isMeshModifierStateKnown;
    private bool hasActiveMeshModifier;

    // 이동 알림을 이 그래픽에 맡기고 기다리는 메시 수정 컴포넌트(정수 픽셀 이동이 아니면 원래 처리를 대신 해 준다)
    private PixelStableUIEffect deferredModifierEffect;

    // 이동 알림을 처리하는 중인지, 마지막으로 메시를 만든 뒤 이동 알림이 아닌 정점 변경 요청이 있었는지
    private bool isHandlingMoveNotification;
    private bool hasOtherVertexChange;

    // UpdateGeometry 안에서 메시를 만드는 중인지, 그때 쓴 보정 사각형
    private bool isUpdatingGeometry;
    private bool hasCapturedBounds;
    private Vector2 capturedMin;
    private Vector2 capturedMax;

    static PixelStableImage()
    {
        // 캔버스 갱신 한 번 안에서는 그래픽 재생성 사이에 위치가 바뀌지 않는다. 갱신이 새로 시작되면 나눠 쓰던 값을 버린다.
        Canvas.preWillRenderCanvases += OnCanvasUpdateStarting;
    }

    public override void SetVerticesDirty()
    {
        if (false == isHandlingMoveNotification)
        {
            hasOtherVertexChange = true;
            // 메시 수정 컴포넌트는 켜지고 꺼질 때 SetVerticesDirty를 부른다(UGUI BaseMeshEffect·UIEffect 모두). 다음에 만들 때 다시 확인한다.
            isMeshModifierStateKnown = false;
        }

        base.SetVerticesDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        if (bDeferIntegerMoveNotifications && CanDeferMoveNotification())
        {
            if (false == isMoveCheckDeferred)
            {
                isMoveCheckDeferred = true;
                deferredMoveChecks.Add(this);
            }

            return;
        }

        HandleMoveNotification();
    }

    // PixelStableUIEffect가 받은 이동 알림을 맡는다. 이 그래픽 자신의 알림처럼 모아 뒀다가 확인하고, 맡을 수 없으면 거짓(효과가 원래대로 처리).
    public bool TryDeferModifierMoveNotification(PixelStableUIEffect _effect)
    {
        if (false == bDeferIntegerMoveNotifications || false == CanDeferMoveNotification())
            return false;

        // 한 그래픽에 효과는 하나만 맡는다(UIEffect는 한 오브젝트에 하나뿐이다).
        if (null != deferredModifierEffect && false == ReferenceEquals(deferredModifierEffect, _effect))
            return false;

        deferredModifierEffect = _effect;
        if (false == isMoveCheckDeferred)
        {
            isMoveCheckDeferred = true;
            deferredMoveChecks.Add(this);
        }

        return true;
    }

    // 원래 이동 알림 처리(Graphic: 재구성 대기열 + 레이아웃 표시)
    private void HandleMoveNotification()
    {
        isHandlingMoveNotification = true;
        try
        {
            base.OnRectTransformDimensionsChange();
        }
        finally
        {
            isHandlingMoveNotification = false;
        }
    }

    // 그래픽 재생성 대기열은 그래픽마다 PreRender·LatePreRender 두 단계를 부르는데, Graphic은 PreRender에서만 일을 한다.
    public override void Rebuild(CanvasUpdate _update)
    {
        if (CanvasUpdate.PreRender != _update)
            return;

        base.Rebuild(_update);
    }

    protected override void UpdateGeometry()
    {
        BeginFrameIfNeeded();

        if (false == hasOtherVertexChange && hasBuiltSnapshot && isMeshModifierStateKnown && false == hasActiveMeshModifier &&
            false == IsAllRebuildFrame() && IsSameSnapAsBuiltMesh())
        {
            return;
        }

        hasCapturedBounds = false;
        isUpdatingGeometry = true;
        try
        {
            base.UpdateGeometry();
        }
        finally
        {
            isUpdatingGeometry = false;
        }

        if (false == isMeshModifierStateKnown)
        {
            hasActiveMeshModifier = HasActiveMeshModifier();
            isMeshModifierStateKnown = true;
        }

        hasOtherVertexChange = false;
        hasBuiltSnapshot = hasCapturedBounds;
        builtMin = capturedMin;
        builtMax = capturedMax;
        CaptureBuiltPlacement();
    }

    // 지금 알림을 모아 뒀다가 다음 캔버스 갱신 직전에 확인해도 되는지. 레이아웃 · 그래픽 재구성 도중의 알림은 같은 갱신 안에서 처리돼야 하므로 바로 처리한다.
    private bool CanDeferMoveNotification()
    {
        return hasBuiltPlacement && 2 != builtMarginState && hasBuiltSnapshot && false == hasOtherVertexChange &&
               isMeshModifierStateKnown && false == hasActiveMeshModifier &&
               false == CanvasUpdateRegistry.IsRebuildingLayout() && false == CanvasUpdateRegistry.IsRebuildingGraphics() &&
               gameObject.activeInHierarchy;
    }

    // 캔버스 갱신 한 번 안에서 나눠 쓰는 루트 캔버스 정보. 루트 캔버스가 없거나 배율이 0 이하면 거짓.
    private static bool TryGetRootInfo(Canvas _ownCanvas, out Canvas _root, out float _scaleFactor, out Matrix4x4 _rootInverse)
    {
        if (rootInfoSerial != canvasUpdateSerial || false == ReferenceEquals(rootInfoCanvas, _ownCanvas))
        {
            Canvas root = _ownCanvas.rootCanvas;
            rootInfoSerial = canvasUpdateSerial;
            rootInfoCanvas = _ownCanvas;
            rootInfoRoot = root;
            rootInfoScaleFactor = null != root ? root.scaleFactor : 0f;
            rootInfoInverse = null != root ? root.transform.worldToLocalMatrix : Matrix4x4.identity;
        }

        _root = rootInfoRoot;
        _scaleFactor = rootInfoScaleFactor;
        _rootInverse = rootInfoInverse;
        return null != _root && _scaleFactor > 0f;
    }

    // 메시를 만든 순간의 배치를 적어 둔다(반 픽셀 경계 판정은 처음 확인할 때 한 번만 한다).
    private void CaptureBuiltPlacement()
    {
        hasBuiltPlacement = false;
        builtMarginState = 0;
        if (false == hasBuiltSnapshot)
            return;

        Canvas ownCanvas = canvas;
        if (null == ownCanvas || false == TryGetRootInfo(ownCanvas, out Canvas root, out float scaleFactor, out Matrix4x4 rootInverse))
            return;

        RectTransform ownTransform = rectTransform;
        builtWorldMatrix = ownTransform.localToWorldMatrix;
        builtLocalRect = ownTransform.rect;
        builtRootCanvas = root;
        builtScaleFactor = scaleFactor;
        builtRootInverse = rootInverse;
        hasBuiltPlacement = true;
    }

    // 메시를 만든 순간 보정 사각형의 원래 꼭짓점이 화면 반 픽셀 경계에서 얼마나 떨어져 있었는지(네 좌표 중 가장 가까운 거리, 화면 픽셀)
    private float GetBuiltHalfPixelClearance()
    {
        Matrix4x4 canvasMatrix = builtRootInverse * builtWorldMatrix;

        // 화면 픽셀 격자의 어긋남(홀수 해상도면 캔버스 중심이 반 픽셀에 놓인다)은 보정된 꼭짓점이 놓인 자리에서 읽는다.
        Vector3 snappedMin = canvasMatrix.MultiplyPoint3x4(new Vector3(builtMin.x, builtMin.y, 0f)) * builtScaleFactor;
        float latticeX = snappedMin.x - Mathf.Round(snappedMin.x);
        float latticeY = snappedMin.y - Mathf.Round(snappedMin.y);

        Vector3 cornerMin = canvasMatrix.MultiplyPoint3x4(new Vector3(builtLocalRect.xMin, builtLocalRect.yMin, 0f)) * builtScaleFactor;
        Vector3 cornerMax = canvasMatrix.MultiplyPoint3x4(new Vector3(builtLocalRect.xMax, builtLocalRect.yMax, 0f)) * builtScaleFactor;
        return Mathf.Min(Mathf.Min(GetHalfPixelClearance(cornerMin.x - latticeX), GetHalfPixelClearance(cornerMin.y - latticeY)),
                         Mathf.Min(GetHalfPixelClearance(cornerMax.x - latticeX), GetHalfPixelClearance(cornerMax.y - latticeY)));
    }

    private static float GetHalfPixelClearance(float _pixel)
    {
        float clearance = Mathf.Abs(_pixel - Mathf.Floor(_pixel) - 0.5f);
        // NaN · 무한대면 비교가 거짓이라 0(경계 위)으로 본다(건너뛰지 않음).
        return clearance >= 0f ? clearance : 0f;
    }

    // Matrix4x4 ==는 근사 비교라 값을 하나씩 정확히 비교한다.
    private static bool IsSameBits(Matrix4x4 _a, Matrix4x4 _b)
    {
        return _a.m00 == _b.m00 && _a.m01 == _b.m01 && _a.m02 == _b.m02 && _a.m03 == _b.m03 &&
               _a.m10 == _b.m10 && _a.m11 == _b.m11 && _a.m12 == _b.m12 && _a.m13 == _b.m13 &&
               _a.m20 == _b.m20 && _a.m21 == _b.m21 && _a.m22 == _b.m22 && _a.m23 == _b.m23 &&
               _a.m30 == _b.m30 && _a.m31 == _b.m31 && _a.m32 == _b.m32 && _a.m33 == _b.m33;
    }

    private static bool IsNearHalfPixel(float _pixel)
    {
        // NaN · 무한대면 비교가 거짓이라 "가깝다"로 본다(건너뛰지 않음).
        float fraction = _pixel - Mathf.Floor(_pixel);
        return false == Mathf.Abs(fraction - 0.5f) >= HalfPixelMarginPixels;
    }

    // 메시를 만든 순간과 비교해 회전 · 크기 · 로컬 사각형 · 루트 캔버스가 그대로이고 화면 정수 픽셀만큼 평행 이동만 했는지
    // (반 픽셀 경계 판정 결과를 처음 한 번 적어 두는 것 말고는 상태를 바꾸지 않는다)
    private bool IsIntegerPixelMoveSinceBuilt()
    {
        if (false == hasBuiltPlacement || 2 == builtMarginState || false == hasBuiltSnapshot || hasOtherVertexChange ||
            false == isMeshModifierStateKnown || hasActiveMeshModifier)
        {
            return false;
        }

        Canvas ownCanvas = canvas;
        if (null == ownCanvas || false == TryGetRootInfo(ownCanvas, out Canvas root, out float scaleFactor, out Matrix4x4 rootInverse))
            return false;

        if (false == ReferenceEquals(root, builtRootCanvas) || scaleFactor != builtScaleFactor || false == IsSameBits(rootInverse, builtRootInverse))
            return false;

        RectTransform ownTransform = rectTransform;
        Rect localRect = ownTransform.rect;
        if (localRect.x != builtLocalRect.x || localRect.y != builtLocalRect.y ||
            localRect.width != builtLocalRect.width || localRect.height != builtLocalRect.height)
        {
            return false;
        }

        // 루트 역행렬이 같으므로 루트 캔버스 기준 행렬의 회전 · 크기 부분은 월드 행렬의 그 부분이 같을 때 같다.
        Matrix4x4 m = ownTransform.localToWorldMatrix;
        Matrix4x4 b = builtWorldMatrix;
        if (m.m00 != b.m00 || m.m01 != b.m01 || m.m02 != b.m02 ||
            m.m10 != b.m10 || m.m11 != b.m11 || m.m12 != b.m12 ||
            m.m20 != b.m20 || m.m21 != b.m21 || m.m22 != b.m22)
        {
            return false;
        }

        // 루트 캔버스 기준 이동량(화면 픽셀) = 루트 역행렬의 회전 · 크기 부분 × 월드 이동량 × 배율
        Vector3 move = rootInverse.MultiplyVector(new Vector3(m.m03 - b.m03, m.m13 - b.m13, m.m23 - b.m23)) * scaleFactor;
        // NaN이면 비교가 거짓이라 정수 이동이 아닌 것으로 본다.
        float offX = Mathf.Abs(move.x - Mathf.Round(move.x));
        float offY = Mathf.Abs(move.y - Mathf.Round(move.y));
        if (false == (offX <= SameSnapTolerancePixels &&
                      offY <= SameSnapTolerancePixels &&
                      Mathf.Abs(move.z) <= SameSnapTolerancePixels))
        {
            return false;
        }

        float guard = halfPixelGuardPixels;
        if (0 == builtMarginState)
        {
            builtHalfPixelClearance = GetBuiltHalfPixelClearance();
            builtMarginState = builtHalfPixelClearance >= guard ? (byte)1 : (byte)2;
        }

        // 꼭짓점은 이번 이동이 정수에서 벗어난 양(offX · offY)만큼 경계 쪽으로 갈 수 있으므로, 그만큼과 오차 몫(guard)을 더한 것보다 멀리 있어야 반올림이 갈리지 않는다.
        return 1 == builtMarginState && Mathf.Max(offX, offY) + guard <= builtHalfPixelClearance;
    }

    // 캔버스 갱신 직전: 모아 둔 이동 알림을 확인해 정수 픽셀 평행 이동이 아니면 원래대로 처리한다.
    private static void ProcessDeferredMoveChecks()
    {
        for (int i = 0; i < deferredMoveChecks.Count; i++)
        {
            PixelStableImage image = deferredMoveChecks[i];
            if (null == image)
                continue;

            image.isMoveCheckDeferred = false;
            PixelStableUIEffect modifierEffect = image.deferredModifierEffect;
            image.deferredModifierEffect = null;
            if (image.IsIntegerPixelMoveSinceBuilt())
                continue;

            image.HandleMoveNotification();

            // UIEffectBase의 이동 알림 처리와 같다(켜져 있으면 정점 다시 만들기 표시).
            if (null != modifierEffect && modifierEffect.isActiveAndEnabled)
                modifierEffect.SetVerticesDirty();
        }

        deferredMoveChecks.Clear();
    }

    protected override void OnPopulateMesh(VertexHelper _toFill)
    {
        if (isUpdatingGeometry && (TryPopulateSimpleSprite(_toFill) || TryPopulateLinearFilledSprite(_toFill)))
            return;

        base.OnPopulateMesh(_toFill);
    }

    // 가로·세로 채움(Filled) Image(2026-12-14, 특성 노드 진행 바·희귀 프레임). Image.GenerateFilledSprite의 가로·세로 경로(GetDrawingDimensions + 잘라 끝내기 + AddQuad)와 같은 식·같은 순서로 만든다.
    // 다른 점은 단순 스프라이트와 같이 픽셀 보정 사각형을 나눠 쓰는 것 하나다(원래 경로도 보정 사각형을 한 번 구하므로 재생성 비용은 늘지 않는다).
    // 메시는 보정 사각형과 채움 설정·스프라이트 UV로만 정해지고, 채움 설정·스프라이트가 바뀌면 Image가 SetVerticesDirty를 직접 불러 원래대로 다시 만든다.
    // 단순 스프라이트와 달리 채움 끝(잘린 쪽 변)은 보정 사각형 꼭짓점이 아니다. 화면에서 그 변이 반 픽셀(픽셀 중심) 근처면
    // 부동소수 오차로 칠해지는 줄이 갈릴 수 있으므로, 그때는 메시만 만들고 다음에 그대로 둘 근거(보정 사각형)는 적지 않는다(늘 다시 만든다).
    // 비율 유지·원형 채움·여백 있는 스프라이트·스프라이트 없음은 원래 Image가 만든다.
    private bool TryPopulateLinearFilledSprite(VertexHelper _toFill)
    {
        if (Type.Filled != type || preserveAspect)
            return false;

        FillMethod method = fillMethod;
        if (FillMethod.Horizontal != method && FillMethod.Vertical != method)
            return false;

        Sprite activeSprite = overrideSprite;
        if (null == activeSprite)
            return false;

        Vector4 padding = DataUtility.GetPadding(activeSprite);
        if (0f != padding.x || 0f != padding.y || 0f != padding.z || 0f != padding.w)
            return false;

        _toFill.Clear();

        float amount = fillAmount;
        if (amount < 0.001f)
            return true;

        Vector2 size = new Vector2(activeSprite.rect.width, activeSprite.rect.height);
        Rect r = GetSharedPixelAdjustedRect();

        int spriteW = Mathf.RoundToInt(size.x);
        int spriteH = Mathf.RoundToInt(size.y);

        Vector4 v = new Vector4(
            padding.x / spriteW,
            padding.y / spriteH,
            (spriteW - padding.z) / spriteW,
            (spriteH - padding.w) / spriteH);

        v = new Vector4(
            r.x + r.width * v.x,
            r.y + r.height * v.y,
            r.x + r.width * v.z,
            r.y + r.height * v.w);

        Vector4 outer = DataUtility.GetOuterUV(activeSprite);
        float tx0 = outer.x;
        float ty0 = outer.y;
        float tx1 = outer.z;
        float ty1 = outer.w;
        int origin = fillOrigin;

        if (FillMethod.Horizontal == method)
        {
            float fill = (tx1 - tx0) * amount;
            if (1 == origin)
            {
                v.x = v.z - (v.z - v.x) * amount;
                tx0 = tx1 - fill;
            }
            else
            {
                v.z = v.x + (v.z - v.x) * amount;
                tx1 = tx0 + fill;
            }
        }
        else
        {
            float fill = (ty1 - ty0) * amount;
            if (1 == origin)
            {
                v.y = v.w - (v.w - v.y) * amount;
                ty0 = ty1 - fill;
            }
            else
            {
                v.w = v.y + (v.w - v.y) * amount;
                ty1 = ty0 + fill;
            }
        }

        Color32 color32 = color;
        _toFill.AddVert(new Vector3(v.x, v.y), color32, new Vector3(tx0, ty0));
        _toFill.AddVert(new Vector3(v.x, v.w), color32, new Vector3(tx0, ty1));
        _toFill.AddVert(new Vector3(v.z, v.w), color32, new Vector3(tx1, ty1));
        _toFill.AddVert(new Vector3(v.z, v.y), color32, new Vector3(tx1, ty0));

        _toFill.AddTriangle(0, 1, 2);
        _toFill.AddTriangle(2, 3, 0);

        // 채움 끝의 화면 위치는 보정 사각형 꼭짓점(화면 픽셀 경계)에서 (길이 x 채움) 화면 픽셀만큼 떨어진 곳이다. NaN · 무한대면 IsNearHalfPixel이 참이라 적지 않는다.
        float extent = FillMethod.Vertical == method ? r.height : r.width;
        if (false == IsNearHalfPixel(extent * amount * GetSharedPixelsPerUnit()))
        {
            capturedMin = new Vector2(r.xMin, r.yMin);
            capturedMax = new Vector2(r.xMax, r.yMax);
            hasCapturedBounds = true;
        }

        return true;
    }

    protected override void OnDisable()
    {
        // 꺼지면 CanvasRenderer 메시가 지워지므로, 다시 켜질 때는 원래대로 한 번 만든다.
        hasBuiltSnapshot = false;
        hasBuiltPlacement = false;
        builtMarginState = 0;
        isMeshModifierStateKnown = false;
        base.OnDisable();
    }

    // Image.OnPopulateMesh가 단순 스프라이트에서 타는 경로(GenerateSimpleSprite + GetDrawingDimensions)와 같은 식·같은 순서로 만든다.
    // 다른 점은 픽셀 보정 사각형을 나눠 쓰는 것 하나다. 비율 유지는 사각형을 한 번 더 바꾸므로 원래 Image에 맡긴다.
    private bool TryPopulateSimpleSprite(VertexHelper _toFill)
    {
        if (Type.Simple != type || useSpriteMesh || preserveAspect)
            return false;

        Sprite activeSprite = overrideSprite;
        if (null == activeSprite)
            return false;

        Vector4 padding = DataUtility.GetPadding(activeSprite);
        Vector2 size = new Vector2(activeSprite.rect.width, activeSprite.rect.height);

        Rect r = GetSharedPixelAdjustedRect();

        int spriteW = Mathf.RoundToInt(size.x);
        int spriteH = Mathf.RoundToInt(size.y);

        Vector4 v = new Vector4(
            padding.x / spriteW,
            padding.y / spriteH,
            (spriteW - padding.z) / spriteW,
            (spriteH - padding.w) / spriteH);

        v = new Vector4(
            r.x + r.width * v.x,
            r.y + r.height * v.y,
            r.x + r.width * v.z,
            r.y + r.height * v.w);

        Vector4 uv = DataUtility.GetOuterUV(activeSprite);

        Color color32 = color;
        _toFill.Clear();
        _toFill.AddVert(new Vector3(v.x, v.y), color32, new Vector2(uv.x, uv.y));
        _toFill.AddVert(new Vector3(v.x, v.w), color32, new Vector2(uv.x, uv.w));
        _toFill.AddVert(new Vector3(v.z, v.w), color32, new Vector2(uv.z, uv.w));
        _toFill.AddVert(new Vector3(v.z, v.y), color32, new Vector2(uv.z, uv.y));

        _toFill.AddTriangle(0, 1, 2);
        _toFill.AddTriangle(2, 3, 0);

        // 여백 없는 스프라이트는 네 정점이 보정 사각형의 네 꼭짓점이라 화면 픽셀 경계에 놓인다. 이때만 다음에 메시를 그대로 둘 수 있다.
        if (0f == padding.x && 0f == padding.y && 0f == padding.z && 0f == padding.w)
        {
            capturedMin = new Vector2(r.xMin, r.yMin);
            capturedMax = new Vector2(r.xMax, r.yMax);
            hasCapturedBounds = true;
        }

        return true;
    }

    private static void BeginFrameIfNeeded()
    {
        int frame = Time.frameCount;
        if (frame == judgedFrame)
            return;

        wasAllRebuildPreviousFrame = frame == judgedFrame + 1 && IsAllRebuildFrame();
        judgedFrame = frame;
        keptThisFrame = 0;
        rejectedThisFrame = 0;
    }

    private static int GetRejectsBeforeSkippingCheck()
    {
        return wasAllRebuildPreviousFrame ? RejectsBeforeSkippingCheckWhenSustained : RejectsBeforeSkippingCheck;
    }

    private static bool IsAllRebuildFrame()
    {
        return 0 == keptThisFrame && GetRejectsBeforeSkippingCheck() <= rejectedThisFrame;
    }

    // 지금 픽셀 보정 사각형이 올라가 있는 메시의 것과 화면에서 SameSnapTolerancePixels 안인지
    private bool IsSameSnapAsBuiltMesh()
    {
        Rect adjustedRect = GetSharedPixelAdjustedRect();
        float difference = Mathf.Abs(adjustedRect.xMin - builtMin.x);
        difference = Mathf.Max(difference, Mathf.Abs(adjustedRect.yMin - builtMin.y));
        difference = Mathf.Max(difference, Mathf.Abs(adjustedRect.xMax - builtMax.x));
        difference = Mathf.Max(difference, Mathf.Abs(adjustedRect.yMax - builtMax.y));

        // 로컬 단위 차이를 화면 픽셀로 바꿔 비교한다(확대·축소 배율에 따라 로컬 단위당 픽셀 수가 달라진다).
        // 배율이 0이라 NaN이 나오면 비교가 거짓이 되어 다시 만든다.
        bool isSame = 0f == difference || difference * GetSharedPixelsPerUnit() <= SameSnapTolerancePixels;

        if (isSame)
            keptThisFrame++;
        else
            rejectedThisFrame++;

        return isSame;
    }

    private static void OnCanvasUpdateStarting()
    {
        canvasUpdateSerial++;
        ProcessDeferredMoveChecks();
    }

    private Rect GetSharedPixelAdjustedRect()
    {
        RectTransform ownTransform = rectTransform;
        Transform parent = ownTransform.parent;
        Canvas ownCanvas = canvas;
        Rect rect = ownTransform.rect;
        Vector3 localPosition = ownTransform.localPosition;
        Quaternion localRotation = ownTransform.localRotation;
        Vector3 localScale = ownTransform.localScale;

        if (sharedSerial == canvasUpdateSerial &&
            ReferenceEquals(parent, sharedParent) && ReferenceEquals(ownCanvas, sharedCanvas) &&
            rect.x == sharedRect.x && rect.y == sharedRect.y && rect.width == sharedRect.width && rect.height == sharedRect.height &&
            localPosition.x == sharedLocalPosition.x && localPosition.y == sharedLocalPosition.y && localPosition.z == sharedLocalPosition.z &&
            localRotation.x == sharedLocalRotation.x && localRotation.y == sharedLocalRotation.y &&
            localRotation.z == sharedLocalRotation.z && localRotation.w == sharedLocalRotation.w &&
            localScale.x == sharedLocalScale.x && localScale.y == sharedLocalScale.y && localScale.z == sharedLocalScale.z
            )
        {
            return sharedAdjustedRect;
        }

        sharedSerial = canvasUpdateSerial;
        sharedParent = parent;
        sharedCanvas = ownCanvas;
        sharedRect = rect;
        sharedLocalPosition = localPosition;
        sharedLocalRotation = localRotation;
        sharedLocalScale = localScale;
        sharedAdjustedRect = GetPixelAdjustedRect();
        hasSharedPixelsPerUnit = false;
        return sharedAdjustedRect;
    }

    // GetSharedPixelAdjustedRect 바로 뒤에 부른다(나눠 쓰는 값이 지금 이 그래픽 것이다). 로컬 단위당 화면 픽셀 수도 같은 조건에서 같다.
    private float GetSharedPixelsPerUnit()
    {
        if (hasSharedPixelsPerUnit)
            return sharedPixelsPerUnit;

        float pixelsPerUnit = float.NaN;
        if (null != sharedCanvas)
        {
            Canvas rootCanvas = sharedCanvas.rootCanvas;
            Vector3 ownScale = rectTransform.lossyScale;
            Vector3 rootScale = rootCanvas.transform.lossyScale;
            pixelsPerUnit = rootCanvas.scaleFactor *
                            Mathf.Max(Mathf.Abs(ownScale.x / rootScale.x), Mathf.Abs(ownScale.y / rootScale.y));
        }

        sharedPixelsPerUnit = pixelsPerUnit;
        hasSharedPixelsPerUnit = true;
        return pixelsPerUnit;
    }

    // 꺼진 메시 수정 컴포넌트는 정점을 건드리지 않는다(UGUI BaseMeshEffect·UIEffect 모두 꺼져 있으면 바로 반환).
    // 효과 설정이 바뀌면 UIEffect가 SetVerticesDirty를 불러 다음에 만들 때 다시 확인한다.
    private bool HasActiveMeshModifier()
    {
        GetComponents(typeof(IMeshModifier), meshModifierBuffer);
        bool hasActive = false;
        for (int i = 0; i < meshModifierBuffer.Count; i++)
        {
            Behaviour behaviour = meshModifierBuffer[i] as Behaviour;
            if (null == behaviour || behaviour.isActiveAndEnabled)
            {
                if (behaviour is PixelStableUIEffect pixelStableEffect && pixelStableEffect.IsMeshModificationPositionIndependent())
                    continue;

                hasActive = true;
                break;
            }
        }

        meshModifierBuffer.Clear();
        return hasActive;
    }

}
