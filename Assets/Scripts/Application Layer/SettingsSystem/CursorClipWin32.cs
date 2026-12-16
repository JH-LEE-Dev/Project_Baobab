#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// 창 모드 커서 가두기(Windows 빌드 전용).
/// Unity의 CursorLockMode.Confined는 커서 기준점(나무 커서의 왼쪽 위 끝)만 창 안에 가둬서,
/// 오른쪽·아래 가장자리에서는 커서 그림이 창 밖으로 삐져나간다.
/// 여기서는 지금 보이는 커서 그림의 크기·기준점을 읽어, 그림 전체가 창 안에 남도록
/// 가두는 영역을 줄여 직접 ClipCursor로 건다.
/// 창 이동·크기 변경, 다른 쪽에서 풀어 버린 경우도 매 프레임 비교해 다시 맞춘다.
/// </summary>
public static class CursorClipWin32
{
    private const string UNITY_WINDOW_CLASS = "UnityWndClass";
    private const int CURSOR_SHOWING = 0x00000001;

    private static IntPtr hWnd = IntPtr.Zero;
    private static bool bClipApplied = false;

    // 커서 그림이 기준점에서 오른쪽·아래로 차지하는 크기(기준점 화소 포함)와 기준점 위치. 커서 핸들이 바뀔 때만 다시 읽는다.
    private static IntPtr measuredCursor = IntPtr.Zero;
    private static int cursorHotspotX = 0;
    private static int cursorHotspotY = 0;
    private static int cursorExtentRight = 1;
    private static int cursorExtentBottom = 1;

    /// <summary>
    /// 가두기를 걸거나 유지합니다. 게임 창이 활성일 때 매 프레임 부릅니다.
    /// </summary>
    public static void Confine()
    {
        if (false == EnsureWindow()) return;

        RECT _client;
        if (false == GetClientRect(hWnd, out _client)) return;

        POINT _topLeft = new POINT { x = _client.left, y = _client.top };
        POINT _bottomRight = new POINT { x = _client.right, y = _client.bottom };
        if (false == ClientToScreen(hWnd, ref _topLeft)) return;
        if (false == ClientToScreen(hWnd, ref _bottomRight)) return;

        MeasureCursorIfInside(_topLeft, _bottomRight);

        // 기준점 위치 p에서 그림은 [p - hotspot, p - hotspot + 크기 - 1]을 차지한다. 그 범위가 창 안에 들도록 p를 묶는다.
        // ClipCursor의 right/bottom은 그 값을 포함하지 않는다.
        RECT _clip;
        _clip.left = _topLeft.x + cursorHotspotX;
        _clip.top = _topLeft.y + cursorHotspotY;
        _clip.right = _bottomRight.x - cursorExtentRight + 1;
        _clip.bottom = _bottomRight.y - cursorExtentBottom + 1;

        // 창이 커서보다 작으면 그림이 다 들어갈 자리가 없다. 기준점이라도 창 안에 남게 한다.
        if (_clip.right <= _clip.left) { _clip.left = _topLeft.x; _clip.right = Math.Max(_topLeft.x + 1, _bottomRight.x); }
        if (_clip.bottom <= _clip.top) { _clip.top = _topLeft.y; _clip.bottom = Math.Max(_topLeft.y + 1, _bottomRight.y); }

        RECT _current;
        if (true == bClipApplied && true == GetClipCursor(out _current)
            && _current.left == _clip.left && _current.top == _clip.top
            && _current.right == _clip.right && _current.bottom == _clip.bottom)
        {
            return;
        }

        if (true == ClipCursor(ref _clip)) bClipApplied = true;
    }

    /// <summary>
    /// 가두기를 풉니다. 걸어 둔 적이 있을 때만 엔진 밖 상태를 건드린다.
    /// </summary>
    public static void Release()
    {
        if (false == bClipApplied) return;

        bClipApplied = false;
        ClipCursor(IntPtr.Zero);
    }

    private static bool EnsureWindow()
    {
        if (IntPtr.Zero != hWnd && true == IsWindow(hWnd)) return true;

        hWnd = IntPtr.Zero;
        uint _pid = GetCurrentProcessId();

        // 콜백(EnumWindows) 없이 Unity 창 클래스를 차례로 훑어 이 프로세스의 창을 찾는다. 상한을 둔다.
        IntPtr _candidate = IntPtr.Zero;
        for (int i = 0; i < 64; ++i)
        {
            _candidate = FindWindowExW(IntPtr.Zero, _candidate, UNITY_WINDOW_CLASS, null);
            if (IntPtr.Zero == _candidate) break;

            uint _windowPid;
            GetWindowThreadProcessId(_candidate, out _windowPid);
            if (_windowPid == _pid)
            {
                hWnd = _candidate;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 커서가 게임 창 안에 보이고 있을 때만 그 커서 그림을 잰다. 창 밖(제목 표시줄·테두리)에서는
    /// 시스템 화살표·크기 조절 커서일 수 있어 재지 않는다. 숨겨져 있으면 마지막으로 잰 값을 쓴다.
    /// </summary>
    private static void MeasureCursorIfInside(POINT _clientTopLeft, POINT _clientBottomRight)
    {
        CURSORINFO _info = new CURSORINFO();
        _info.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
        if (false == GetCursorInfo(ref _info)) return;
        if (0 == (_info.flags & CURSOR_SHOWING) || IntPtr.Zero == _info.hCursor) return;
        if (_info.hCursor == measuredCursor) return;

        if (_info.ptScreenPos.x < _clientTopLeft.x || _info.ptScreenPos.x >= _clientBottomRight.x) return;
        if (_info.ptScreenPos.y < _clientTopLeft.y || _info.ptScreenPos.y >= _clientBottomRight.y) return;

        ICONINFO _icon;
        if (false == GetIconInfo(_info.hCursor, out _icon)) return;

        try
        {
            int _width;
            int _height;
            if (IntPtr.Zero != _icon.hbmColor)
            {
                if (false == GetBitmapSize(_icon.hbmColor, out _width, out _height)) return;
            }
            else
            {
                // 흑백 커서는 마스크 한 장에 AND·XOR가 위아래로 붙어 높이가 두 배다.
                if (false == GetBitmapSize(_icon.hbmMask, out _width, out _height)) return;
                _height /= 2;
            }

            int _hotX = Mathf.Clamp(_icon.xHotspot, 0, Math.Max(0, _width - 1));
            int _hotY = Mathf.Clamp(_icon.yHotspot, 0, Math.Max(0, _height - 1));

            measuredCursor = _info.hCursor;
            cursorHotspotX = _hotX;
            cursorHotspotY = _hotY;
            cursorExtentRight = Math.Max(1, _width - _hotX);
            cursorExtentBottom = Math.Max(1, _height - _hotY);
        }
        finally
        {
            // GetIconInfo가 만들어 준 비트맵은 받은 쪽이 지운다.
            if (IntPtr.Zero != _icon.hbmColor) DeleteObject(_icon.hbmColor);
            if (IntPtr.Zero != _icon.hbmMask) DeleteObject(_icon.hbmMask);
        }
    }

    private static bool GetBitmapSize(IntPtr _hBitmap, out int _width, out int _height)
    {
        _width = 0;
        _height = 0;
        if (IntPtr.Zero == _hBitmap) return false;

        BITMAP _bitmap = new BITMAP();
        if (0 == GetObjectW(_hBitmap, Marshal.SizeOf(typeof(BITMAP)), ref _bitmap)) return false;

        _width = _bitmap.bmWidth;
        _height = Math.Abs(_bitmap.bmHeight);
        return _width > 0 && _height > 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int left; public int top; public int right; public int bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x; public int y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        [MarshalAs(UnmanagedType.Bool)] public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public IntPtr bmBits;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowExW(IntPtr _hWndParent, IntPtr _hWndChildAfter, string _className, string _windowName);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentProcessId();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr _hWnd, out uint _processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr _hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr _hWnd, out RECT _rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr _hWnd, ref POINT _point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClipCursor(ref RECT _rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClipCursor(IntPtr _rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClipCursor(out RECT _rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorInfo(ref CURSORINFO _info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIconInfo(IntPtr _hIcon, out ICONINFO _info);

    [DllImport("gdi32.dll")]
    private static extern int GetObjectW(IntPtr _hObject, int _size, ref BITMAP _bitmap);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr _hObject);
}
#endif
