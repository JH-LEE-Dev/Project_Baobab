using UnityEngine;

/// <summary>
/// 가로가 기준 폭(640)보다 좁은 화면에서 UI를 보이는 폭 안으로 들이기 위한 공용 계산입니다.
///
/// [언제 좁아지는가]
/// 배율은 화면 세로로만 정해지고(SettingsData.GetPixelScale), 보이는 폭이 640을 넘으면 카메라가 좌우를
/// 잘라냅니다(SettingsData.IsPillarboxRequired). 그래서 UI 캔버스의 보이는 폭은 640보다 넓어지지 않고,
/// 세로에 비해 가로가 짧은 모니터에서만 640보다 좁아집니다.
///   1680×1050 → 560, 2880×1800 → 576, 3:2 노트북 → 547~564, 4:3 → 512, 5:4(1280×1024) → 427
/// 다만 이런 화면은 지금 배율을 낮춰 640x400(또는 640x360)만 그리므로(SettingsData.IsWindowboxRequired) 여기까지 오지 않고,
/// 그 영역이 1배로도 들어가지 않는 아주 작은 화면(가로 640 미만 등)만 남습니다.
///
/// [기준 화면에서는 아무것도 하지 않는다]
/// 16:9·16:10·울트라와이드는 보이는 폭이 정확히 640이라 모자란 폭(GetShortfall)이 0입니다.
/// 이 계산을 쓰는 코드는 모자란 폭이 0이면 배치를 한 번도 건드리지 않도록 짜여 있습니다.
///
/// [픽셀]
/// 크기를 줄이거나 배율을 바꾸지 않습니다. 쓰는 쪽은 위치와 칸의 폭만 정수 픽셀 단위로 옮기고,
/// 넘치는 글은 줄바꿈으로 받습니다.
/// </summary>
public static class NarrowScreenLayout
{
    /// <summary>UI가 설계된 보이는 폭입니다. (PixelPerfectCamera 기준 가로)</summary>
    public const float ReferenceWidth = SettingsData.PIXEL_PERFECT_REF_WIDTH;

    // 부동소수 오차로 639.9999가 "좁다"로 잡히지 않게 둔다. (SettingsData.PILLARBOX_WIDTH_EPSILON과 같은 값)
    private const float WidthEpsilon = 0.5f;

    /// <summary>
    /// 이 UI가 놓인 루트 캔버스를 찾습니다. 매 프레임 찾지 않도록 쓰는 쪽에서 들고 있다가 넘깁니다.
    /// 캔버스 아래가 아니면 null입니다.
    /// </summary>
    public static RectTransform FindRootCanvasRect(Transform _anyUnderCanvas)
    {
        if (null == _anyUnderCanvas) return null;

        Canvas _canvas = _anyUnderCanvas.GetComponentInParent<Canvas>(true);
        if (null == _canvas) return null;

        Canvas _root = _canvas.rootCanvas;
        return (null != _root ? _root.transform : _canvas.transform) as RectTransform;
    }

    /// <summary>
    /// 화면에서 실제로 보이는 영역입니다. 루트 캔버스 로컬 좌표(캔버스 단위)이며 세로는 캔버스 전체입니다.
    ///
    /// 루트 캔버스의 크기는 화면 크기 / 정수 배율입니다. 카메라에 연결된 캔버스는 잘린 카메라를 따라 이미
    /// 보이는 폭과 같고, 화면 전체를 쓰는 캔버스(Overlay)는 울트라와이드에서 640보다 넓지만 보이는 건
    /// 가운데 640뿐이라 기준 폭으로 자릅니다. 좁은 화면은 자르는 일이 없어 캔버스 폭이 곧 보이는 폭입니다.
    /// </summary>
    public static Rect GetVisibleRect(RectTransform _rootCanvasRect)
    {
        if (null == _rootCanvasRect) return new Rect(-ReferenceWidth * 0.5f, 0f, ReferenceWidth, 0f);

        Rect _canvasRect = _rootCanvasRect.rect;
        float _width = (_canvasRect.width > 0f) ? Mathf.Min(_canvasRect.width, ReferenceWidth) : ReferenceWidth;
        return new Rect(_canvasRect.center.x - (_width * 0.5f), _canvasRect.yMin, _width, _canvasRect.height);
    }

    /// <summary>
    /// 보이는 폭이 기준 폭보다 모자란 만큼입니다. 16:9·16:10·울트라와이드에서는 0입니다.
    /// </summary>
    public static float GetShortfall(RectTransform _rootCanvasRect)
    {
        if (false == IsCanvasScaleSettled(_rootCanvasRect))
            return 0f;

        float _shortfall = ReferenceWidth - GetVisibleRect(_rootCanvasRect).width;
        return (_shortfall > WidthEpsilon) ? _shortfall : 0f;
    }

    /// <summary>
    /// 캔버스 크기가 지금 화면의 정수 배율로 확정됐는지입니다. 확정되기 전에는 좁다고 보지 않습니다.
    ///
    /// 게임 캔버스는 "화면 세로에 맞춤(ScaleWithScreenSize)"으로 저장돼 있고, PixelPerfectCanvasScaleApplier가
    /// 정수 배율로 바꾼 값은 CanvasScaler의 다음 Update에서야 캔버스에 반영됩니다. 그 사이(부팅 첫 프레임,
    /// 해상도를 바꾼 직후)에는 캔버스 폭이 잠깐 틀립니다. 예를 들어 16:10(1920×1200)이 640이 아니라 576으로
    /// 잡혀, 기준 화면인데도 좁은 화면 맞춤이 걸릴 수 있습니다. 그 순간을 걸러 기준 화면에는 절대 손대지 않게 합니다.
    /// 배율 적용기가 없는 캔버스(현지화 검수 무대 등)는 크기를 직접 정한 것이므로 확정된 것으로 봅니다.
    /// </summary>
    public static bool IsCanvasScaleSettled(RectTransform _rootCanvasRect)
    {
        if (null == _rootCanvasRect)
            return true;

        PixelPerfectCanvasScaleApplier _applier = _rootCanvasRect.GetComponent<PixelPerfectCanvasScaleApplier>();
        if (null == _applier || false == _applier.isActiveAndEnabled)
            return true;

        Canvas _canvas = _rootCanvasRect.GetComponent<Canvas>();
        UnityEngine.UI.CanvasScaler _scaler = _rootCanvasRect.GetComponent<UnityEngine.UI.CanvasScaler>();
        if (null == _canvas || null == _scaler)
            return true;

        if (UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize != _scaler.uiScaleMode)
            return false;

        float _expected = SettingsData.GetPixelScale(Screen.width, Screen.height);
        return Mathf.Abs(_scaler.scaleFactor - _expected) < 0.001f && Mathf.Abs(_canvas.scaleFactor - _expected) < 0.001f;
    }

    /// <summary>
    /// 보이는 영역의 한쪽 끝이 기준 화면보다 안쪽으로 들어온 양입니다. 정수 캔버스 픽셀로 올림하므로,
    /// 이만큼 안으로 옮긴 UI는 기준 화면에서 화면 끝과 떨어져 있던 거리를 그대로(또는 1픽셀 미만 더) 지킵니다.
    /// 16:9·16:10·울트라와이드에서는 0입니다.
    /// </summary>
    public static float GetEdgeInset(RectTransform _rootCanvasRect)
    {
        float _shortfall = GetShortfall(_rootCanvasRect);
        if (0f >= _shortfall) return 0f;

        // 640 - 576 = 64처럼 딱 나눠떨어지는 값이 부동소수 오차로 한 칸 올라가지 않게 조금 깎고 올림한다.
        return Mathf.Ceil((_shortfall * 0.5f) - 0.01f);
    }

    /// <summary>
    /// 짝수로 내림합니다. 가운데 기준으로 놓인 칸의 폭이 홀수면 양 끝이 반 픽셀에 걸리므로 폭은 짝수로 맞춥니다.
    /// </summary>
    public static float FloorToEven(float _value)
    {
        int _floor = Mathf.FloorToInt(_value + 0.001f);
        return (0 == (_floor & 1)) ? _floor : _floor - 1;
    }

    /// <summary>
    /// RectTransform의 가로 범위(xMin, xMax)를 루트 캔버스 로컬 좌표로 돌려줍니다.
    /// 회전이 없는 UI를 전제로 합니다.
    /// </summary>
    public static Vector2 GetHorizontalExtent(RectTransform _target, RectTransform _rootCanvasRect)
    {
        Rect _rect = _target.rect;
        Vector3 _min = _rootCanvasRect.InverseTransformPoint(_target.TransformPoint(new Vector3(_rect.xMin, _rect.center.y, 0f)));
        Vector3 _max = _rootCanvasRect.InverseTransformPoint(_target.TransformPoint(new Vector3(_rect.xMax, _rect.center.y, 0f)));
        return new Vector2(Mathf.Min(_min.x, _max.x), Mathf.Max(_min.x, _max.x));
    }
}
