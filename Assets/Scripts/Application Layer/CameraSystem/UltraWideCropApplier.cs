using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 화면에 보이는 가로 폭이 기준 해상도(640)를 넘을 때 이 카메라의 Crop Frame을 Pillarbox로 켜서
/// 좌우를 잘라냅니다. 그 결과 어떤 해상도에서도 가로 시야가 정확히 640으로 고정됩니다.
///
/// 판정 기준이 "화면비"가 아니라 "보이는 가로 폭"인 이유:
/// 배율은 round(화면세로 / 360)이라 세로만 보고 정해지는데, 그 배율로 화면 가로를 나눈 값이
/// 실제로 보이는 폭입니다. 16:9 모니터여도 반올림 때문에 640을 넘을 수 있습니다.
/// (1600x900은 900/360=2.5가 2로 반올림되어 보이는 폭이 800, 1366x768은 683)
/// 화면비로 판정하면 이런 경우를 놓쳐서 UI 배경(640 폭)이 좌우를 못 덮습니다.
///
/// 세로는 자르지 않습니다. Pillarbox는 가로만 처리하고, 세로 시야는 화면에 따라
/// 350~450으로 가변입니다. UI 아트가 세로 450~500으로 넉넉해서 그 범위를 덮습니다.
/// 즉 이 프로젝트의 규칙은 "가로는 항상 640, 세로는 가변"입니다.
///
/// 주력 해상도(1920x1080, 2560x1440, 3840x2160, 16:10 프리셋 전부)는 보이는 폭이 정확히
/// 640이라 조건에 걸리지 않고 띠도 생기지 않습니다. 띠가 생기는 것은 1366x768(6%),
/// 1440x900(11%), 1600x900(20%) 같은 구형 해상도와 울트라와이드뿐입니다.
///
/// 이 카메라 하나만 다루므로 씬마다 카메라가 새로 생성·파괴되어도 안전합니다.
/// 정적 상태나 싱글톤 참조가 없어 이전 씬의 값이 남지 않습니다.
///
/// 월드 카메라와 UI 카메라 양쪽에 붙여야 합니다. 한쪽만 켜지면 UI가 검은 띠 위에 얹힙니다.
///
/// 이 컴포넌트는 카메라를 자르기만 합니다. 잘려 나간 띠를 비우는 것은 CroppedAreaGuard와
/// CroppedAreaFitter의 몫입니다. (카메라 스택을 쓰면 URP가 띠를 지워주지 않습니다)
/// </summary>
[RequireComponent(typeof(PixelPerfectCamera))]
public class UltraWideCropApplier : MonoBehaviour
{
    private PixelPerfectCamera pixelPerfectCamera;

    // 마지막으로 반영한 화면 크기. 변화가 없으면 아무 일도 하지 않기 위한 것이다.
    private int appliedWidth;
    private int appliedHeight;

    // Windowbox로 자르는 동안 기준 해상도를 화면에 맞춰 덮어쓰고, 자르기가 끝나면 되돌린다(RestoreReference). 기준 해상도를 고르는 쪽(PixelPerfectReferenceResolutionApplier)은 월드 카메라에만
    // 있고 UI 카메라에는 없으며, 에디터에서는 설정의 창모드 해상도를 기준으로 고르기 때문에, 그대로 두면 두 카메라가
    // 서로 다른 크기로 잘린다. (가로만 자르는 Pillarbox는 세로 기준값이 결과에 영향이 없어 이 문제가 없다)
    private bool bWindowboxReference;
    private Vector2Int savedReference;

    private void Awake()
    {
        pixelPerfectCamera = GetComponent<PixelPerfectCamera>();
    }

    private void OnEnable()
    {
        // 다시 활성화될 때는 무조건 한 번 계산하도록 캐시를 비운다.
        appliedWidth = 0;
        appliedHeight = 0;

        Apply();
    }

    /// <summary>
    /// 해상도 변경 이벤트를 구독하지 않고 실제 화면 크기를 직접 감시합니다.
    /// Screen.SetResolution은 호출 즉시 반영되지 않아 이벤트 시점의 Screen 값이 아직
    /// 예전 값일 수 있고, 모니터 교체처럼 그 이벤트를 거치지 않는 경로도 있기 때문입니다.
    /// 값이 그대로면 int 비교 두 번으로 끝납니다.
    /// </summary>
    private void Update()
    {
        if (true == bWindowboxReference) EnsureWindowboxReference();

        if (Screen.width == appliedWidth && Screen.height == appliedHeight) return;

        Apply();
    }

    private void Apply()
    {
        if (pixelPerfectCamera == null) return;

        // 화면 크기를 아직 신뢰할 수 없는 프레임에서는 캐시하지 않고 다음 프레임에 다시 시도한다.
        if (Screen.width <= 0 || Screen.height <= 0) return;

        appliedWidth = Screen.width;
        appliedHeight = Screen.height;

        // 잘린 영역을 비우는 쪽(CroppedAreaGuard)과 같은 판정을 써야 하므로 SettingsData에 맡긴다.
        // 좁은 화면(보이는 폭 640 미만)은 배율을 낮추고 가로·세로를 함께 자른다. (SettingsData.IsWindowboxRequired)
        PixelPerfectCamera.CropFrame _desired = PixelPerfectCamera.CropFrame.None;
        if (true == SettingsData.IsWindowboxRequired(appliedWidth, appliedHeight))
        {
            _desired = PixelPerfectCamera.CropFrame.Windowbox;
        }
        else if (true == SettingsData.IsPillarboxRequired(appliedWidth, appliedHeight))
        {
            _desired = PixelPerfectCamera.CropFrame.Pillarbox;
        }

        // 같은 값을 다시 넣으면 PixelPerfectCamera가 오프스크린 RT를 재할당할 수 있으므로
        // 실제로 바뀔 때만 쓴다.
        if (pixelPerfectCamera.cropFrame != _desired)
        {
            pixelPerfectCamera.cropFrame = _desired;
        }

        if (PixelPerfectCamera.CropFrame.Windowbox == _desired)
        {
            if (false == bWindowboxReference)
            {
                bWindowboxReference = true;
                savedReference = new Vector2Int(pixelPerfectCamera.refResolutionX, pixelPerfectCamera.refResolutionY);
            }
            EnsureWindowboxReference();
        }
        else
        {
            RestoreReference();
        }
    }

    /// <summary>
    /// Windowbox 영역 계산(SettingsData.GetCameraViewPixelRect)과 같은 기준 해상도를 카메라에 넣습니다.
    /// 다른 쪽이 그 사이 다른 값을 넣었어도 다음 프레임에 다시 맞춥니다. 같은 값이면 쓰지 않습니다.
    /// </summary>
    private void EnsureWindowboxReference()
    {
        SettingsData.GetReferenceResolution(appliedWidth, appliedHeight, out int _refWidth, out int _refHeight);
        if (pixelPerfectCamera.refResolutionX == _refWidth && pixelPerfectCamera.refResolutionY == _refHeight) return;

        pixelPerfectCamera.refResolutionX = _refWidth;
        pixelPerfectCamera.refResolutionY = _refHeight;
    }

    /// <summary>
    /// Windowbox가 끝나면 기준 해상도를 원래 주인에게 돌려줍니다.
    /// 같은 카메라에 기준 해상도를 고르는 쪽(PixelPerfectReferenceResolutionApplier)이 있으면 그쪽이 지금 화면으로 다시 고르게 합니다.
    /// 기억해 둔 값으로 되돌리면, 자르는 동안 그쪽이 새로 고른 값이 마침 같은 값이라 알아채지 못한 경우 옛 값이 남습니다.
    /// 고르는 쪽이 없는 카메라(UI 카메라)는 아무도 기준 해상도를 바꾸지 않으므로 자르기 전 값으로 되돌립니다.
    /// </summary>
    private void RestoreReference()
    {
        if (false == bWindowboxReference) return;
        bWindowboxReference = false;

        if (null == pixelPerfectCamera) return;

        if (true == TryGetComponent(out PixelPerfectReferenceResolutionApplier _referenceApplier)
            && true == _referenceApplier.isActiveAndEnabled
            && true == _referenceApplier.Reapply())
        {
            return;
        }

        pixelPerfectCamera.refResolutionX = savedReference.x;
        pixelPerfectCamera.refResolutionY = savedReference.y;
    }

    private void OnDisable()
    {
        // 이 컴포넌트가 멈추면 크롭 상태를 남기지 않는다. 그대로 두면 컴포넌트만 꺼진 채
        // 좌우가 잘린 화면이 유지되어 원인을 찾기 어려운 상태가 된다.
        if (pixelPerfectCamera != null)
        {
            pixelPerfectCamera.cropFrame = PixelPerfectCamera.CropFrame.None;
        }

        // 기준 해상도도 덮어쓴 채 남기지 않는다.
        RestoreReference();
    }
}
