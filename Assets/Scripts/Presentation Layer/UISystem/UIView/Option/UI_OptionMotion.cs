using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 옵션 창의 움직임(열기·닫기·탭 넘기기·줄과 탭의 강조·버튼·입자·스크롤)을 한 곳에서 진행합니다.
/// 움직이는 것이 없으면 스스로 꺼지고(enabled = false), 상태가 바뀐 쪽이 Wake()로 다시 켭니다.
/// 시간 정지(ESC) 중에도 돌아야 하므로 unscaledDeltaTime을 씁니다.
/// </summary>
public class UI_OptionMotion : MonoBehaviour
{
    // 아래 줄 버튼(뒤로·적용·초기화) 하나의 움직이는 부분
    private class ButtonPart
    {
        public UI_OptionButton button;
        public CanvasGroup group;
        public RectTransform art;
        public Image artImage;
        public RectTransform icon;
        public Image iconImage;
        public RectTransform shortcut;
        public Vector2 artOffsetMin;
        public Vector2 artOffsetMax;
        public Vector2 iconPosition;
        public Vector2 shortcutPosition;
        public float pressTime = PressEnd;
        public int clickSerial;

        // 이번 프레임에 그릴 값
        public float alpha = 1f;
        public Vector2 appear;
        public float shiftX;
        public float hop;
        public float sink;
    }

    // 한 프레임에 이 이상 진행하지 않는다. 여는 순간 화면이 잠깐 늦어져도 연출이 건너뛰지 않는다.
    private const float MaxStep = 0.033f;

    private const float AppearSeconds = 0.2f;
    private const float OpenEnd = 0.55f;
    private const float TabDelayStep = 0.03f;
    private const float TabOpenOffset = 10f;
    private const float OpenBottomRoom = 12f;           // 열기 동안 목록 마스크를 아래로 넓히는 양
    private const float RowDelayBase = 0.05f;
    private const float RowDelayStep = 0.03f;
    private const float RowOpenOffset = 12f;
    private const float BackDelay = 0.14f;
    private const float BottomDelay = 0.16f;
    private const float DimFadeSeconds = 0.18f;
    private const float PreviewDelay = 0.12f;           // 미리보기 창이 열기 시작 뒤 나타나는 때
    private const float PreviewSeconds = 0.16f;         // 창이 없는 탭에서 돌아올 때
    private const float PreviewOffset = 6f;

    private const float TabChangeSeconds = 0.16f;
    private const float TabChangeStep = 0.02f;
    private const float TabChangeOffset = 14f;
    private const float TabChangeStartAlpha = 0.6f;
    private const float TabChangeEnd = 0.4f;
    private const float TabChangeAllowedAfter = 0.4f;   // 열기 연출이 이만큼 지난 뒤의 탭 넘기기만 미끄러진다

    private const float CloseSeconds = 0.13f;
    private const float CloseOffset = 6f;

    private const float BackInSeconds = 0.1f;
    private const float BackOutSeconds = 0.12f;
    private const float BackHoverShift = 3f;
    private const float BackPressShift = 4f;
    private const float BackPressSeconds = 0.07f;

    private const float PressDeep = 0.08f;
    private const float PressEnd = 0.12f;
    private const float PressDepth = 2f;

    private const float LitInSeconds = 0.1f;
    private const float LitOutSeconds = 0.18f;
    private const float ApplyLitHold = 0.55f;
    private const float ApplyCheckDelay = 0.06f;
    private const float ApplyCheckSeconds = 0.16f;
    private const float ApplyCheckEnd = 0.24f;
    private const float ApplyBurstDelay = 0.08f;
    private const float WakeSeconds = 0.22f;
    private const float WakeHop = 4f;
    private const float ResetQuarterSeconds = 0.065f;
    private const int ResetQuarterCount = 4;

    private const float KeyResetStart = 0.1f;
    private const float KeyResetStep = 0.035f;

    private const int RowsPerColumn = 5;
    private const float RowPitch = 37f;
    private const int RowBufferCapacity = 16;

    //외부 의존성
    private CanvasGroup rootGroup;
    private RectTransform interactionRoot;
    private CanvasGroup interactionGroup;
    private Graphic dimGraphic;
    private UI_OptionTabButton[] tabs;
    private UI_OptionRowVisual[] rows;
    private UI_CustomScroll[] scrolls;
    private CanvasGroup[] scrollbarGroups;
    private RectMask2D[] listMasks;                     // 탭별 목록 마스크
    private Action onCloseFinished;
    private UI_OptionPreview preview;

    //내부 의존성
    private readonly ButtonPart backPart = new ButtonPart();
    private readonly ButtonPart applyPart = new ButtonPart();
    private readonly ButtonPart resetPart = new ButtonPart();
    private readonly List<UI_OptionRowVisual> currentRows = new List<UI_OptionRowVisual>(RowBufferCapacity);
    private UI_OptionSparkGraphic spark;
    private Vector2 interactionPosition;
    private Action cachedWake;

    //상태 변수
    private float openTime = OpenEnd;
    private float tabTime = TabChangeEnd;
    private float tabDirection = 0f;
    private float closeTime = 0f;
    private float applyTime = float.PositiveInfinity;
    private float resetTime = float.PositiveInfinity;
    private float wakeTime = WakeSeconds;
    private float previewTime = PreviewSeconds;
    private float applyLit = 0f;
    private float backLit = 0f;
    private bool isBurstPending = false;
    private bool wasDirty = false;
    private bool isOpen = false;
    private bool isClosing = false;
    private int tabIndex = 0;

    /// <summary>창이 열려 있고 닫히는 중이 아니면 true. 아니면 줄·탭은 움직이지 않고 바로 반영합니다.</summary>
    public bool IsLive => true == isOpen && false == isClosing;

    /// <summary>닫히는 동안 true. 보이는 모습을 그대로 둡니다.</summary>
    public bool IsFrozen => isClosing;

    //퍼블릭 초기화 및 제어 메서드
    public void Initialize(Transform _root, UI_OptionTabGroup _tabGroup, UI_OptionButton _back, UI_OptionButton _apply,
        UI_OptionButton _reset, UI_OptionPreview _preview, Action _onCloseFinished)
    {
        onCloseFinished = _onCloseFinished;
        preview = _preview;
        if (null == cachedWake) cachedWake = Wake;

        rootGroup = GetOrAddGroup(_root.gameObject);

        Transform _interaction = _root.Find("InteractionRoot");
        if (null != _interaction)
        {
            interactionRoot = _interaction as RectTransform;
            interactionGroup = GetOrAddGroup(_interaction.gameObject);
            interactionPosition = interactionRoot.anchoredPosition;
        }

        Transform _dim = _root.Find("BG");
        if (null != _dim) dimGraphic = _dim.GetComponent<Graphic>();

        tabs = new UI_OptionTabButton[_tabGroup.TabCount];
        scrollbarGroups = new CanvasGroup[_tabGroup.TabCount];
        listMasks = new RectMask2D[_tabGroup.TabCount];
        for (int i = 0; tabs.Length > i; i++)
        {
            tabs[i] = _tabGroup.GetTabButton(i);
            if (null != tabs[i]) tabs[i].BindMotion(this);

            GameObject _panel = _tabGroup.GetTabPanel(i);
            Transform _scrollbar = (null != _panel) ? _panel.transform.Find("VerticalScrollBar") : null;
            if (null != _scrollbar) scrollbarGroups[i] = GetOrAddGroup(_scrollbar.gameObject);

            Transform _view = (null != _panel) ? _panel.transform.Find("ViewRect") : null;
            if (null != _view) listMasks[i] = _view.GetComponent<RectMask2D>();
        }

        rows = _root.GetComponentsInChildren<UI_OptionRowVisual>(true);
        for (int i = 0; rows.Length > i; i++) rows[i].BindMotion(this);

        scrolls = _root.GetComponentsInChildren<UI_CustomScroll>(true);
        for (int i = 0; scrolls.Length > i; i++) scrolls[i].SetFollowListener(cachedWake);

        BindButton(backPart, _back);
        BindButton(applyPart, _apply);
        BindButton(resetPart, _reset);

        if (null != applyPart.iconImage)
        {
            // 체크를 왼쪽부터 다시 그리기 위해 채우기 방식으로 둔다. 다 채운 모습은 원래 그림과 같다.
            applyPart.iconImage.type = Image.Type.Filled;
            applyPart.iconImage.fillMethod = Image.FillMethod.Horizontal;
            applyPart.iconImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            applyPart.iconImage.fillAmount = 1f;
        }

        if (null != _apply && null == spark) spark = UI_OptionSparkGraphic.Create(_apply.transform as RectTransform);

        enabled = false;
    }

    public void Wake()
    {
        enabled = true;
    }

    /// <summary>열기 연출을 처음부터 시작합니다. 첫 프레임부터 시작 모습이 보이게 바로 적용합니다.</summary>
    public void BeginOpen(int _tabIndex)
    {
        isOpen = true;
        isClosing = false;
        tabIndex = _tabIndex;
        openTime = 0f;
        tabTime = TabChangeEnd;
        applyTime = float.PositiveInfinity;
        resetTime = float.PositiveInfinity;
        wakeTime = WakeSeconds;
        previewTime = PreviewSeconds;
        isBurstPending = false;
        if (null != spark) spark.Clear();

        wasDirty = null != applyPart.button && true == applyPart.button.IsInteractable;
        applyLit = (true == wasDirty) ? 1f : 0f;
        backLit = 0f;

        rootGroup.alpha = 1f;
        if (null != interactionRoot) interactionRoot.anchoredPosition = interactionPosition;
        if (null != interactionGroup) interactionGroup.blocksRaycasts = true;

        for (int i = 0; rows.Length > i; i++) rows[i].Snap();
        for (int i = 0; tabs.Length > i; i++)
        {
            if (null != tabs[i]) tabs[i].Snap();
        }

        CollectRows();
        ResetButton(backPart);
        ResetButton(applyPart);
        ResetButton(resetPart);
        // 초기화 연출 도중에 닫으면 회전이 남는다.
        if (null != resetPart.icon) resetPart.icon.localRotation = Quaternion.identity;
        ApplyOpenPose();
        ApplyButtons();
        Wake();
    }

    /// <summary>탭을 넘기면 넘긴 방향에서 줄이 미끄러져 들어옵니다. 같은 탭이면 아무것도 하지 않습니다.</summary>
    /// <param name="_shiftDirection">LB·RB로 넘긴 방향. 눌러서 고른 경우는 0</param>
    public void BeginTabChange(int _tabIndex, int _shiftDirection)
    {
        if (tabIndex == _tabIndex) return;

        int _difference = _tabIndex - tabIndex;
        tabDirection = (0 != _shiftDirection) ? _shiftDirection : Mathf.Sign(_difference);
        tabIndex = _tabIndex;

        if (false == IsLive) return;

        CollectRows();
        if (TabChangeAllowedAfter < openTime)
        {
            tabTime = 0f;
            ApplyTabChangePose();
        }
        else
        {
            ApplyOpenPose();
        }
        Wake();
    }

    /// <summary>창이 없던 탭에서 있는 탭으로 올 때 미리보기 창을 나타나게 합니다.</summary>
    public void PlayPreviewAppear()
    {
        if (false == IsLive) return;

        previewTime = 0f;
        ApplyPreviewPose();
        Wake();
    }

    /// <summary>보이는 줄이 바뀐 때(입력 장치 전환 등) 움직일 줄 목록을 다시 모읍니다.</summary>
    public void RefreshRows()
    {
        if (false == IsLive) return;

        CollectRows();
        Wake();
    }

    public void BeginClose()
    {
        isClosing = true;
        closeTime = 0f;
        if (null != interactionGroup) interactionGroup.blocksRaycasts = false;
        Wake();
    }

    /// <summary>모든 위치와 투명도를 원래대로 돌립니다. 배치를 다시 잡기 전과 창을 끄기 직전에 부릅니다.</summary>
    public void ResetOffsets()
    {
        if (null == rows) return;

        for (int i = 0; rows.Length > i; i++) rows[i].SetAppear(1f, 0f, 0f);
        for (int i = 0; tabs.Length > i; i++)
        {
            if (null != tabs[i]) tabs[i].SetAppear(1f, 0f);
        }
        SetButtonRest(backPart);
        SetButtonRest(applyPart);
        SetButtonRest(resetPart);
        if (null != preview) preview.SetAppear(1f, 0f);
        for (int i = 0; scrollbarGroups.Length > i; i++)
        {
            if (null != scrollbarGroups[i]) scrollbarGroups[i].alpha = 1f;
        }
        if (null != interactionRoot) interactionRoot.anchoredPosition = interactionPosition;
        for (int i = 0; listMasks.Length > i; i++) SetBottomRoom(listMasks[i], 0f);
    }

    /// <summary>창을 끄기 직전에 부릅니다. 다음에 열 때 깨끗한 상태가 됩니다.</summary>
    public void EndSession()
    {
        if (null == rows) return;

        isOpen = false;
        isClosing = false;
        openTime = OpenEnd;
        tabTime = TabChangeEnd;
        previewTime = PreviewSeconds;
        isBurstPending = false;
        if (null != spark) spark.Clear();

        ResetOffsets();
        rootGroup.alpha = 1f;
        if (null != interactionGroup) interactionGroup.blocksRaycasts = true;
        if (null != dimGraphic) dimGraphic.canvasRenderer.SetAlpha(1f);
        for (int i = 0; rows.Length > i; i++) rows[i].Snap();
        enabled = false;
    }

    public void PlayApply()
    {
        applyTime = 0f;
        isBurstPending = true;
        Wake();
    }

    /// <summary>초기화 화살표를 돌리고 키를 차례로 다시 찍습니다.</summary>
    public void PlayReset()
    {
        resetTime = 0f;

        int _order = 0;
        for (int i = 0; rows.Length > i; i++)
        {
            if (false == rows[i].HasKey || false == rows[i].gameObject.activeInHierarchy) continue;

            rows[i].PlayStamp(KeyResetStart + (_order * KeyResetStep));
            _order++;
        }
        Wake();
    }

    //내부 메서드
    private static CanvasGroup GetOrAddGroup(GameObject _target)
    {
        if (false == _target.TryGetComponent(out CanvasGroup _group))
        {
            _group = _target.AddComponent<CanvasGroup>();
        }
        return _group;
    }

    private static void BindButton(ButtonPart _part, UI_OptionButton _button)
    {
        _part.button = _button;
        if (null == _button) return;

        Transform _root = _button.transform;
        _part.group = GetOrAddGroup(_button.gameObject);

        Transform _art = _root.Find("IMG");
        if (null != _art)
        {
            _part.art = _art as RectTransform;
            _part.artImage = _art.GetComponent<Image>();
            _part.artOffsetMin = _part.art.offsetMin;
            _part.artOffsetMax = _part.art.offsetMax;

            Transform _icon = _art.Find("IMG_Icon");
            if (null != _icon)
            {
                _part.icon = _icon as RectTransform;
                _part.iconImage = _icon.GetComponent<Image>();
                _part.iconPosition = _part.icon.anchoredPosition;
            }
        }

        Transform _shortcut = _root.Find("IMG_ShortcutIcon");
        if (null != _shortcut)
        {
            _part.shortcut = _shortcut as RectTransform;
            _part.shortcutPosition = _part.shortcut.anchoredPosition;
        }
    }

    /// <summary>버튼이 올림·누름·활성 상태를 알리면 다시 움직이도록 연결합니다.</summary>
    public void ListenButtons()
    {
        if (null != backPart.button) backPart.button.SetStateListener(cachedWake);
        if (null != applyPart.button) applyPart.button.SetStateListener(cachedWake);
        if (null != resetPart.button) resetPart.button.SetStateListener(cachedWake);
    }

    // 지금 보이는 줄을 위에서부터 모은다. (다른 탭·다른 장치의 줄은 꺼져 있다)
    private void CollectRows()
    {
        currentRows.Clear();
        for (int i = 0; rows.Length > i; i++)
        {
            if (true == rows[i].gameObject.activeInHierarchy) currentRows.Add(rows[i]);
        }
    }

    // 등장 순서. 스크롤한 목록은 보이는 첫 줄부터, 두 칸 배치는 오른쪽 칸이 한 박자 늦다.
    private int GetRowSlot(int _index)
    {
        RectTransform _content = currentRows[_index].transform.parent as RectTransform;
        if (null == _content) return _index;

        if (true == _content.TryGetComponent(out GridLayoutGroup _grid) && GridLayoutGroup.Constraint.FixedRowCount == _grid.constraint)
        {
            return (_index % RowsPerColumn) + (_index / RowsPerColumn);
        }

        return Mathf.Max(0, _index - Mathf.FloorToInt(_content.anchoredPosition.y / RowPitch));
    }

    private static float OutCubic(float _t)
    {
        float _rest = 1f - Mathf.Clamp01(_t);
        return 1f - (_rest * _rest * _rest);
    }

    private static float Appear(float _time, float _delay)
    {
        return OutCubic((_time - _delay) / AppearSeconds);
    }

    private void ApplyOpenPose()
    {
        if (null != dimGraphic) dimGraphic.canvasRenderer.SetAlpha(Mathf.Clamp01(openTime / DimFadeSeconds));

        for (int i = 0; tabs.Length > i; i++)
        {
            if (null == tabs[i]) continue;

            float _p = Appear(openTime, i * TabDelayStep);
            tabs[i].SetAppear(_p, TabOpenOffset * (1f - _p));
        }

        // 다섯 줄 창 밖의 줄은 넓힌 여유나 미끄러지는 동안에 비치지 않게 투명하게 둔다.
        RectMask2D _mask = listMasks[tabIndex];
        float _viewHeight = (null != _mask) ? _mask.rectTransform.rect.height : float.PositiveInfinity;
        bool _isBottomCut = false;
        for (int i = 0; currentRows.Count > i; i++)
        {
            float _p = Appear(openTime, RowDelayBase + (GetRowSlot(i) * RowDelayStep));

            RectTransform _row = (RectTransform)currentRows[i].transform;
            RectTransform _content = (RectTransform)_row.parent;
            float _top = _content.rect.yMax - (_row.localPosition.y + _row.rect.yMax) - _content.anchoredPosition.y;
            float _bottom = _top + _row.rect.height;
            bool _isOutside = _viewHeight - 0.5f <= _top || 0.5f >= _bottom;
            if (false == _isOutside && _viewHeight + 0.5f < _bottom) _isBottomCut = true;

            currentRows[i].SetAppear((true == _isOutside) ? 0f : _p, 0f, -RowOpenOffset * (1f - _p));
        }

        // 아래쪽 줄이 원래부터 잘려 있는 스크롤 위치에서는 넓히지 않는다(연출이 끝날 때 잘리며 튀지 않게).
        for (int i = 0; listMasks.Length > i; i++)
        {
            SetBottomRoom(listMasks[i], (tabIndex == i && false == _isBottomCut) ? OpenBottomRoom : 0f);
        }

        float _back = Appear(openTime, BackDelay);
        backPart.alpha = _back;
        backPart.appear = new Vector2(-RowOpenOffset * (1f - _back), 0f);

        float _bottomIn = Appear(openTime, BottomDelay);
        applyPart.alpha = _bottomIn;
        applyPart.appear = new Vector2(0f, -RowOpenOffset * (1f - _bottomIn));
        resetPart.alpha = _bottomIn;
        resetPart.appear = applyPart.appear;

        if (null != scrollbarGroups[tabIndex]) scrollbarGroups[tabIndex].alpha = _bottomIn;
        ApplyPreviewPose();
    }

    // 미리보기 창: 열기와 탭 넘기기 중 늦은 쪽을 따른다. 살짝 아래에서 올라온다.
    private void ApplyPreviewPose()
    {
        if (null == preview) return;

        float _p = (OpenEnd > openTime) ? Appear(openTime, PreviewDelay) : 1f;
        if (PreviewSeconds > previewTime) _p = Mathf.Min(_p, OutCubic(previewTime / PreviewSeconds));
        preview.SetAppear(_p, -PreviewOffset * (1f - _p));
    }

    // RectMask2D의 여유는 음수가 넓히는 쪽이다. 좌우 값은 프리팹에 있는 그대로 둔다.
    private static void SetBottomRoom(RectMask2D _mask, float _room)
    {
        if (null == _mask) return;

        Vector4 _padding = _mask.padding;
        if (-_room == _padding.y) return;

        _padding.y = -_room;
        _mask.padding = _padding;
    }

    private void ApplyTabChangePose()
    {
        for (int i = 0; currentRows.Count > i; i++)
        {
            float _p = OutCubic((tabTime - (GetRowSlot(i) * TabChangeStep)) / TabChangeSeconds);
            currentRows[i].SetAppear(TabChangeStartAlpha + ((1f - TabChangeStartAlpha) * _p), tabDirection * TabChangeOffset * (1f - _p), 0f);
        }
    }

    private void ApplyRestPose()
    {
        for (int i = 0; currentRows.Count > i; i++) currentRows[i].SetAppear(1f, 0f, 0f);
    }

    private static void ResetButton(ButtonPart _part)
    {
        _part.pressTime = PressEnd;
        _part.clickSerial = (null != _part.button) ? _part.button.ClickSerial : 0;
        _part.shiftX = 0f;
        _part.hop = 0f;
        _part.sink = 0f;
        _part.alpha = 1f;
        _part.appear = Vector2.zero;
    }

    private static void SetButtonRest(ButtonPart _part)
    {
        ResetButton(_part);
        ApplyButton(_part);
    }

    // 눌림 깊이. 누르고 있으면 계속 눌려 있다.
    private static bool TickPress(ButtonPart _part, float _dt)
    {
        if (null == _part.button) return false;

        bool _moving = false;
        if (_part.clickSerial != _part.button.ClickSerial)
        {
            _part.clickSerial = _part.button.ClickSerial;
            _part.pressTime = 0f;
            _moving = true;
        }
        else if (PressEnd > _part.pressTime)
        {
            _part.pressTime += _dt;
            _moving = true;
        }

        if (true == _part.button.IsHeld && true == _part.button.IsInteractable) _part.sink = PressDepth;
        else if (PressDeep > _part.pressTime) _part.sink = PressDepth;
        else if (PressEnd > _part.pressTime) _part.sink = 1f;
        else _part.sink = 0f;

        return _moving;
    }

    private static void ApplyButton(ButtonPart _part)
    {
        if (null == _part.button) return;

        if (null != _part.group) _part.group.alpha = _part.alpha;
        if (null != _part.shortcut) _part.shortcut.anchoredPosition = _part.shortcutPosition + _part.appear;
    }

    // 판이 있는 버튼(적용·초기화)은 눌리면 위쪽이 내려오고, 그림도 함께 내려간다.
    private static void ApplyPlate(ButtonPart _part)
    {
        ApplyButton(_part);
        if (null == _part.art) return;

        // 눌린 그림에는 위쪽 2px 빈칸이 이미 있어, 끝까지 눌린 동안에는 그림만 바꾸고 틀은 그대로 둔다.
        Sprite _pressed = (PressDepth <= _part.sink) ? _part.button.ClickSprite : null;
        float _inset = (null != _pressed) ? 0f : _part.sink;

        Vector2 _move = _part.appear + new Vector2(_part.shiftX, _part.hop);
        _part.art.offsetMin = _part.artOffsetMin + _move;
        _part.art.offsetMax = _part.artOffsetMax + _move - new Vector2(0f, _inset);

        // 판 가운데가 _inset의 절반만큼 내려가므로, 그림이 눌린 깊이만큼 내려가게 나머지를 더한다.
        if (null != _part.icon) _part.icon.anchoredPosition = _part.iconPosition - new Vector2(0f, _part.sink - (_inset * 0.5f));
        if (null != _part.artImage)
        {
            if (_part.artImage.overrideSprite != ((null != _pressed) ? _pressed : _part.artImage.sprite))
            {
                _part.artImage.overrideSprite = _pressed;
            }
        }
    }

    // 뒤로 화살표는 판이 없어 눌려도 높이가 그대로다.
    private void ApplyBack()
    {
        ApplyButton(backPart);
        if (null == backPart.art) return;

        Vector2 _move = backPart.appear + new Vector2(backPart.shiftX, 0f);
        backPart.art.offsetMin = backPart.artOffsetMin + _move;
        backPart.art.offsetMax = backPart.artOffsetMax + _move;
    }

    private void ApplyButtons()
    {
        ApplyBack();
        ApplyPlate(applyPart);
        ApplyPlate(resetPart);
        if (null != applyPart.button) applyPart.button.SetDimRatio(applyLit);
    }

    private bool TickButtons(float _dt)
    {
        bool _moving = false;

        // 뒤로: 고르면 왼쪽으로, 누르면 더
        if (null != backPart.button)
        {
            _moving |= TickPress(backPart, _dt);
            float _target = (true == backPart.button.IsHovered && false == isClosing) ? 1f : 0f;
            if (backLit != _target)
            {
                backLit = Mathf.MoveTowards(backLit, _target, _dt / ((0f < _target) ? BackInSeconds : BackOutSeconds));
                _moving = true;
            }
            float _press = (BackPressSeconds > backPart.pressTime) ? BackPressShift : 0f;
            backPart.shiftX = -(BackHoverShift * OutCubic(backLit)) - _press;
        }

        _moving |= TickPress(applyPart, _dt);
        _moving |= TickPress(resetPart, _dt);

        if (null != applyPart.button)
        {
            bool _dirty = applyPart.button.IsInteractable;
            if (true == _dirty && false == wasDirty)
            {
                wakeTime = 0f;
                _moving = true;
            }
            wasDirty = _dirty;

            float _hop = 0f;
            if (WakeSeconds > wakeTime)
            {
                wakeTime += _dt;
                _hop = WakeHop * Mathf.Sin(Mathf.PI * Mathf.Clamp01(wakeTime / WakeSeconds));
                _moving = true;
            }
            applyPart.hop = _hop;

            if (ApplyLitHold > applyTime)
            {
                applyTime += _dt;
                _moving = true;
            }

            float _lit = (true == _dirty || ApplyLitHold > applyTime) ? 1f : 0f;
            if (applyLit != _lit)
            {
                applyLit = Mathf.MoveTowards(applyLit, _lit, _dt / ((0f < _lit) ? LitInSeconds : LitOutSeconds));
                _moving = true;
            }

            if (null != applyPart.iconImage)
            {
                applyPart.iconImage.fillAmount = (ApplyCheckEnd > applyTime)
                    ? Mathf.Clamp01((applyTime - ApplyCheckDelay) / ApplyCheckSeconds)
                    : 1f;
            }

            if (true == isBurstPending && ApplyBurstDelay <= applyTime)
            {
                isBurstPending = false;
                if (null != spark) spark.Burst();
            }
        }

        if (null != resetPart.icon && false == float.IsPositiveInfinity(resetTime))
        {
            resetTime += _dt;
            int _quarter = Mathf.Min(ResetQuarterCount, Mathf.FloorToInt(resetTime / ResetQuarterSeconds));
            resetPart.icon.localRotation = Quaternion.Euler(0f, 0f, -90f * (_quarter % ResetQuarterCount));
            if (ResetQuarterCount <= _quarter) resetTime = float.PositiveInfinity;
            else _moving = true;
        }

        return _moving;
    }

    /// <summary>_dt만큼 진행합니다. 움직이는 것이 없으면 스스로 꺼집니다. 정한 시각의 모습을 확인할 때도 씁니다.</summary>
    public void Step(float _dt)
    {
        bool _moving = false;

        if (true == isClosing)
        {
            // 닫히는 동안에는 줄과 탭을 건드리지 않아 보이던 값이 그대로 사라진다.
            closeTime += _dt;
            float _p = Mathf.Clamp01(closeTime / CloseSeconds);
            rootGroup.alpha = 1f - _p;
            if (null != interactionRoot) interactionRoot.anchoredPosition = interactionPosition - new Vector2(0f, CloseOffset * _p);
            TickButtons(_dt);
            ApplyBack();

            if (CloseSeconds <= closeTime) onCloseFinished?.Invoke();
            return;
        }

        if (PreviewSeconds > previewTime)
        {
            previewTime += _dt;
            ApplyPreviewPose();
            _moving = true;
        }

        if (OpenEnd > openTime)
        {
            openTime += _dt;
            tabTime = TabChangeEnd;
            ApplyOpenPose();
            if (OpenEnd <= openTime)
            {
                // 가려 두었던 창 밖 줄을 되돌리고 마스크 여유를 없앤다.
                ApplyRestPose();
                for (int i = 0; listMasks.Length > i; i++) SetBottomRoom(listMasks[i], 0f);
            }
            _moving = true;
        }
        else if (TabChangeEnd > tabTime)
        {
            tabTime += _dt;
            if (TabChangeEnd > tabTime) ApplyTabChangePose();
            else ApplyRestPose();
            _moving = true;
        }

        for (int i = 0; rows.Length > i; i++) _moving |= rows[i].Tick(_dt);
        for (int i = 0; tabs.Length > i; i++)
        {
            if (null != tabs[i]) _moving |= tabs[i].Tick(_dt);
        }
        for (int i = 0; scrolls.Length > i; i++) _moving |= scrolls[i].Tick(_dt);
        if (null != spark) _moving |= spark.Tick(_dt);

        _moving |= TickButtons(_dt);
        ApplyButtons();

        if (false == _moving) enabled = false;
    }

    //유니티 이벤트 함수
    private void Update()
    {
        if (null == rows)
        {
            enabled = false;
            return;
        }

        Step(Mathf.Min(Time.unscaledDeltaTime, MaxStep));
    }
}
