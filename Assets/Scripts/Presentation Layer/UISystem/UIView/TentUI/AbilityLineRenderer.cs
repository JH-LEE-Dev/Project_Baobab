using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class AbilityLineRenderer
{
    private const float StraightLineOverlap = 1f;

    private readonly Dictionary<AbilityLineSegmentSpriteType, Sprite> lineSpriteMap = new Dictionary<AbilityLineSegmentSpriteType, Sprite>();
    private readonly Dictionary<AbilityLineSegmentSpriteType, AbilityLineGraphic> lineGraphicMap = new Dictionary<AbilityLineSegmentSpriteType, AbilityLineGraphic>();
    private readonly Dictionary<AbilityLineSegmentSpriteType, List<AbilityLineMeshQuad>> lineQuadMap = new Dictionary<AbilityLineSegmentSpriteType, List<AbilityLineMeshQuad>>();
    private readonly Dictionary<SkillType, float> lineRevealProgressMap = new Dictionary<SkillType, float>();
    private readonly List<AbilityLineConnection> lineConnections = new List<AbilityLineConnection>();

    // 한 번의 RefreshLines 안에서는 노드 위치·화면 영역·캔버스 배율·라인 스프라이트가 바뀌지 않는다.
    // 그래서 같은 식으로 구한 값(노드 중심, 스프라이트 원본 크기)을 갱신마다 한 번씩만 구해 여러 연결이 나눠 쓴다(값이 같다).
    // 연결마다 양 끝 노드가 쓰는 중심 캐시 칸 번호(lineConnections와 같은 순서)
    private readonly List<int> connectionParentSlots = new List<int>();
    private readonly List<int> connectionChildSlots = new List<int>();
    private readonly Dictionary<AbilityNode, int> nodeCenterSlotMap = new Dictionary<AbilityNode, int>();
    private Vector2[] nodeCenterValues = new Vector2[0];
    private int[] nodeCenterStamps = new int[0];
    private static readonly int LineSpriteTypeCount = Enum.GetValues(typeof(AbilityLineSegmentSpriteType)).Length;
    private readonly Vector2[] spriteNativeSizeValues = new Vector2[LineSpriteTypeCount];
    private readonly int[] spriteNativeSizeStamps = new int[LineSpriteTypeCount];
    private int refreshStamp;

    private RectTransform abilityBackground;
    private RectTransform moveTarget;
    private RectTransform lineParent;
    private Canvas rootCanvas;
    private float gridCellSize;
    private Material lineMaterial;
    private bool hasConfiguredLineLayer;
    private Func<AbilityLineConnection, Color> lineColorResolver;
    private Func<SkillType, int> lineShineColorIndexResolver;

    public void Initialize(
        RectTransform _abilityBackground,
        RectTransform _moveTarget,
        RectTransform _lineParent,
        Canvas _rootCanvas,
        float _gridCellSize,
        Material _lineMaterial,
        Func<AbilityLineConnection, Color> _lineColorResolver,
        Func<SkillType, int> _lineShineColorIndexResolver)
    {
        abilityBackground = _abilityBackground;
        moveTarget = _moveTarget;
        lineParent = _lineParent;
        rootCanvas = _rootCanvas;
        gridCellSize = Mathf.Max(_gridCellSize, 0.0001f);
        lineMaterial = _lineMaterial;
        InvalidateShiftSnapshot();
        lineColorResolver = _lineColorResolver;
        lineShineColorIndexResolver = _lineShineColorIndexResolver;

        Canvas targetCanvas = rootCanvas != null && rootCanvas.rootCanvas != null
            ? rootCanvas.rootCanvas
            : rootCanvas;
        if (targetCanvas != null)
            targetCanvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;

        EnsureLineLayer();
        EnsureLineGraphics();
    }

    public void CacheLineSpriteBindings(List<AbilityLineSegmentSpriteBinding> _lineSpriteBindings)
    {
        lineSpriteMap.Clear();

        if (_lineSpriteBindings != null)
        {
            for (int i = 0; i < _lineSpriteBindings.Count; i++)
            {
                AbilityLineSegmentSpriteBinding binding = _lineSpriteBindings[i];
                if (binding == null || binding.sprite == null)
                    continue;

                lineSpriteMap[binding.lineType] = binding.sprite;
            }
        }

        InvalidateShiftSnapshot();
        EnsureLineGraphics();
    }

    public void RebuildConnections(
        List<AbilityNode> _spawnedNodes,
        Dictionary<SkillType, AbilityNode> _spawnedNodeMap,
        Dictionary<SkillType, AbilityNodeDefinitionJson> _nodeDefinitionMap)
    {
        InvalidateShiftSnapshot();
        lineConnections.Clear();
        connectionParentSlots.Clear();
        connectionChildSlots.Clear();
        nodeCenterSlotMap.Clear();

        if (_spawnedNodes == null)
        {
            ResetNodeCenterSlots();
            return;
        }

        for (int i = 0; i < _spawnedNodes.Count; i++)
        {
            AbilityNode childNode = _spawnedNodes[i];
            if (childNode == null)
                continue;

            SkillType[] parents = childNode.ParentSkillTypes;
            for (int parentIndex = 0; parentIndex < parents.Length; parentIndex++)
            {
                if (_spawnedNodeMap.TryGetValue(parents[parentIndex], out AbilityNode parentNode) == false)
                    continue;

                AbilityParentJson route = FindParentLineRoute(
                    _nodeDefinitionMap,
                    childNode.SkillType,
                    parents[parentIndex]);

                lineConnections.Add(route != null && route.usePivot
                    ? new AbilityLineConnection(parentNode, childNode, true, new Vector2Int(route.pivotX, route.pivotY))
                    : new AbilityLineConnection(parentNode, childNode));
                connectionParentSlots.Add(GetNodeCenterSlot(parentNode));
                connectionChildSlots.Add(GetNodeCenterSlot(childNode));
            }
        }

        ResetNodeCenterSlots();
    }

    private int GetNodeCenterSlot(AbilityNode _node)
    {
        if (nodeCenterSlotMap.TryGetValue(_node, out int slot))
            return slot;

        slot = nodeCenterSlotMap.Count;
        nodeCenterSlotMap.Add(_node, slot);
        return slot;
    }

    private void ResetNodeCenterSlots()
    {
        int count = nodeCenterSlotMap.Count;
        if (nodeCenterValues.Length != count)
        {
            nodeCenterValues = new Vector2[count];
            nodeCenterStamps = new int[count];
        }
        else
        {
            Array.Clear(nodeCenterStamps, 0, count);
        }

        Array.Clear(spriteNativeSizeStamps, 0, spriteNativeSizeStamps.Length);
        refreshStamp = 0;
    }

    public void SetLineRevealProgress(SkillType _childSkillType, float _progress)
    {
        lineRevealProgressMap[_childSkillType] = Mathf.Clamp01(_progress);
    }

    public void ClearLineRevealProgress(SkillType _childSkillType)
    {
        lineRevealProgressMap.Remove(_childSkillType);
    }

    public void InvalidateVisualData()
    {
        InvalidateShiftSnapshot();
    }

    public void RefreshLines(float _currentZoom)
    {
        EnsureLineLayer();
        EnsureLineGraphics();

        if (abilityBackground == null || lineParent == null)
            return;

        int segmentSize = GetActiveSegmentSize(_currentZoom);
        Rect viewRect = abilityBackground.rect;

        if (TryShiftForViewTranslation(segmentSize, viewRect))
            return;

        ResetViewTranslationShift();
        EnsureShiftSnapshotCapacity();

        ClearLineQuads();
        BeginRefreshCache();

        for (int i = 0; i < lineConnections.Count; i++)
        {
            shiftSnapshotVisible[i] = false;
            AbilityLineConnection connection = lineConnections[i];
            if (connection.ParentNode == null || connection.ChildNode == null)
                continue;

            if (connection.ParentNode.IsProgressionVisible == false ||
                connection.ChildNode.IsProgressionVisible == false)
                continue;

            shiftSnapshotVisible[i] = true;
            BuildLineSegments(connection, connectionParentSlots[i], connectionChildSlots[i], segmentSize, viewRect, i);
        }

        ApplyLineQuads();
        RecordShiftSnapshot(segmentSize, viewRect);
    }

    // ---- 화면 평행 이동 때 선 다시 만들기 대신 옮기기 ----
    // 선 사각형은 선 묶음(lineParent) 좌표로 만들어지고 노드(moveTarget 아래)가 움직이면 모두 바뀐다. 그런데 화면이 평행 이동만 했다면
    // 다시 만든 사각형은 지난번 사각형을 그 이동량만큼 옮긴 것과 같다(색 · 반짝임 진행값 · 조각 수는 위치와 무관하고, 화면 밖 연결 빼기만 위치에 달림).
    // 그래서 연결마다 노드 중심이 모두 같은 양만큼 옮겨졌고(허용 오차 ShiftCenterTolerance), 화면 밖 연결 빼기 · 색 · 반짝임 색 · 드러남 진행값 ·
    // 보이는지 여부가 지난번과 같으면, 사각형은 그대로 두고 선 그래픽(선 묶음의 자식, 화면 전체 사각형)을 그 이동량만큼 옮긴다.
    // 확대 · 축소(이동 외 변환이 바뀜) · 조각 크기 · 화면 영역이 바뀌거나 하나라도 다르면 그래픽 위치를 0으로 되돌리고 원래대로 다시 만든다.
    // 선 묶음 자체는 화면 흔들림이 직접 옮기므로 건드리지 않는다.
    // 끄면(false) 원래처럼 매번 다시 만든다(측정 · 대조용 스위치).
    public static bool bShiftOnViewTranslation = true;
    private const float ShiftCenterTolerance = 0.01f;

    private bool hasShiftSnapshot;
    private int shiftSnapshotSegmentSize;
    private Rect shiftSnapshotViewRect;
    private Vector3 shiftSnapshotAxisX;
    private Vector3 shiftSnapshotAxisY;
    private Vector2 shiftSnapshotOrigin;
    private bool[] shiftSnapshotVisible = new bool[0];
    private bool[] shiftSnapshotCulled = new bool[0];
    private Vector2[] shiftSnapshotStart = new Vector2[0];
    private Vector2[] shiftSnapshotEnd = new Vector2[0];
    private Vector2[] shiftSnapshotPivot = new Vector2[0];
    private Color[] shiftSnapshotColor = new Color[0];
    private int[] shiftSnapshotShineIndex = new int[0];
    private float[] shiftSnapshotProgress = new float[0];
    private Vector2 appliedViewShift;
    private bool hasAppliedViewShift;

    private void InvalidateShiftSnapshot()
    {
        hasShiftSnapshot = false;
    }

    private void EnsureShiftSnapshotCapacity()
    {
        int count = lineConnections.Count;
        if (shiftSnapshotVisible.Length == count)
            return;

        shiftSnapshotVisible = new bool[count];
        shiftSnapshotCulled = new bool[count];
        shiftSnapshotStart = new Vector2[count];
        shiftSnapshotEnd = new Vector2[count];
        shiftSnapshotPivot = new Vector2[count];
        shiftSnapshotColor = new Color[count];
        shiftSnapshotShineIndex = new int[count];
        shiftSnapshotProgress = new float[count];
    }

    private void RecordShiftSnapshot(int _segmentSize, Rect _viewRect)
    {
        if (moveTarget == null)
        {
            hasShiftSnapshot = false;
            return;
        }

        shiftSnapshotSegmentSize = _segmentSize;
        shiftSnapshotViewRect = _viewRect;
        shiftSnapshotAxisX = lineParent.InverseTransformVector(moveTarget.TransformVector(Vector3.right));
        shiftSnapshotAxisY = lineParent.InverseTransformVector(moveTarget.TransformVector(Vector3.up));
        shiftSnapshotOrigin = lineParent.InverseTransformPoint(moveTarget.position);
        hasShiftSnapshot = true;
    }

    private bool TryShiftForViewTranslation(int _segmentSize, Rect _viewRect)
    {
        if (false == bShiftOnViewTranslation || false == hasShiftSnapshot || moveTarget == null ||
            shiftSnapshotVisible.Length != lineConnections.Count ||
            _segmentSize != shiftSnapshotSegmentSize || _viewRect != shiftSnapshotViewRect)
        {
            return false;
        }

        // 노드 묶음 → 선 묶음 변환에서 이동 외 부분(배율 · 회전)이 비트까지 같아야 평행 이동이다.
        Vector3 axisX = lineParent.InverseTransformVector(moveTarget.TransformVector(Vector3.right));
        Vector3 axisY = lineParent.InverseTransformVector(moveTarget.TransformVector(Vector3.up));
        if (false == IsSameBits(axisX, shiftSnapshotAxisX) || false == IsSameBits(axisY, shiftSnapshotAxisY))
            return false;

        Vector2 shift = (Vector2)lineParent.InverseTransformPoint(moveTarget.position) - shiftSnapshotOrigin;

        // 다시 만들 때와 같은 식으로 노드 중심을 구해 모두 같은 양만큼 옮겨졌는지, 화면 밖 연결 빼기가 같은지 본다.
        BeginRefreshCache();
        for (int i = 0; i < lineConnections.Count; i++)
        {
            AbilityLineConnection connection = lineConnections[i];
            bool visible = connection.ParentNode != null && connection.ChildNode != null &&
                           connection.ParentNode.IsProgressionVisible && connection.ChildNode.IsProgressionVisible;
            if (visible != shiftSnapshotVisible[i])
                return false;

            if (false == visible)
                continue;

            Vector2 startCenter = GetCachedNodeCenter(connectionParentSlots[i], connection.ParentNode);
            Vector2 endCenter = GetCachedNodeCenter(connectionChildSlots[i], connection.ChildNode);
            bool hasPivot = connection.HasPivot;
            Vector2 pivotCenter = hasPivot ? GetGridPointCenterInRectangle(connection.PivotGrid) : Vector2.zero;

            if (false == IsShifted(startCenter, shiftSnapshotStart[i], shift) ||
                false == IsShifted(endCenter, shiftSnapshotEnd[i], shift) ||
                (hasPivot && false == IsShifted(pivotCenter, shiftSnapshotPivot[i], shift)))
            {
                return false;
            }

            bool culled = ShouldCullLineConnection(startCenter, endCenter, pivotCenter, hasPivot, _segmentSize, _viewRect);
            if (culled != shiftSnapshotCulled[i])
                return false;

            if (culled)
                continue;

            SkillType childSkillType = connection.ChildNode.SkillType;
            if (GetLineRevealProgress(childSkillType) != shiftSnapshotProgress[i] ||
                GetLineColor(connection) != shiftSnapshotColor[i] ||
                GetLineShineColorIndex(childSkillType) != shiftSnapshotShineIndex[i])
            {
                return false;
            }
        }

        ApplyViewTranslationShift(shift);
        return true;
    }

    private static bool IsShifted(Vector2 _current, Vector2 _snapshot, Vector2 _shift)
    {
        Vector2 expected = _snapshot + _shift;
        return Mathf.Abs(_current.x - expected.x) <= ShiftCenterTolerance &&
               Mathf.Abs(_current.y - expected.y) <= ShiftCenterTolerance;
    }

    private static bool IsSameBits(Vector3 _a, Vector3 _b)
    {
        return BitConverter.SingleToInt32Bits(_a.x) == BitConverter.SingleToInt32Bits(_b.x) &&
               BitConverter.SingleToInt32Bits(_a.y) == BitConverter.SingleToInt32Bits(_b.y) &&
               BitConverter.SingleToInt32Bits(_a.z) == BitConverter.SingleToInt32Bits(_b.z);
    }

    private void ApplyViewTranslationShift(Vector2 _shift)
    {
        if (hasAppliedViewShift && _shift.x == appliedViewShift.x && _shift.y == appliedViewShift.y)
            return;

        foreach (AbilityLineGraphic graphic in lineGraphicMap.Values)
        {
            if (graphic != null)
                graphic.rectTransform.anchoredPosition = _shift;
        }

        appliedViewShift = _shift;
        hasAppliedViewShift = true;
    }

    private void ResetViewTranslationShift()
    {
        if (false == hasAppliedViewShift)
            return;

        foreach (AbilityLineGraphic graphic in lineGraphicMap.Values)
        {
            if (graphic != null)
                graphic.rectTransform.anchoredPosition = Vector2.zero;
        }

        appliedViewShift = Vector2.zero;
        hasAppliedViewShift = false;
    }

    private void BeginRefreshCache()
    {
        if (refreshStamp == int.MaxValue)
        {
            Array.Clear(nodeCenterStamps, 0, nodeCenterStamps.Length);
            Array.Clear(spriteNativeSizeStamps, 0, spriteNativeSizeStamps.Length);
            refreshStamp = 0;
        }

        refreshStamp++;
    }

    private Vector2 GetCachedNodeCenter(int _slot, AbilityNode _node)
    {
        if (nodeCenterStamps[_slot] == refreshStamp)
            return nodeCenterValues[_slot];

        Vector2 center = GetNodeCenterInRectangle(_node.RectTransform);
        nodeCenterValues[_slot] = center;
        nodeCenterStamps[_slot] = refreshStamp;
        return center;
    }

    private Vector2 GetCachedSpriteNativeSize(AbilityLineSegmentSpriteType _spriteType, Sprite _sprite)
    {
        int index = (int)_spriteType;
        if (spriteNativeSizeStamps[index] == refreshStamp)
            return spriteNativeSizeValues[index];

        Vector2 size = GetSpriteNativeSize(_sprite);
        spriteNativeSizeValues[index] = size;
        spriteNativeSizeStamps[index] = refreshStamp;
        return size;
    }

    private void EnsureLineLayer()
    {
        if (hasConfiguredLineLayer || abilityBackground == null || lineParent == null)
            return;

        if (lineParent.parent != abilityBackground)
            lineParent.SetParent(abilityBackground, false);

        lineParent.SetAsFirstSibling();
        lineParent.anchorMin = Vector2.zero;
        lineParent.anchorMax = Vector2.one;
        lineParent.pivot = new Vector2(0.5f, 0.5f);
        lineParent.offsetMin = Vector2.zero;
        lineParent.offsetMax = Vector2.zero;
        lineParent.localScale = Vector3.one;
        lineParent.localRotation = Quaternion.identity;

        AbilityLineGraphic legacyGraphic = lineParent.GetComponent<AbilityLineGraphic>();
        if (legacyGraphic != null)
            legacyGraphic.enabled = false;

        hasConfiguredLineLayer = true;
    }

    private void EnsureLineGraphics()
    {
        if (lineParent == null || lineSpriteMap.Count == 0)
            return;

        foreach (KeyValuePair<AbilityLineSegmentSpriteType, Sprite> pair in lineSpriteMap)
        {
            if (pair.Value == null)
                continue;

            if (lineGraphicMap.TryGetValue(pair.Key, out AbilityLineGraphic graphic) == false || graphic == null)
            {
                string objectName = $"AbilityLineBatch_{pair.Key}";
                Transform existingChild = lineParent.Find(objectName);
                if (existingChild != null)
                    graphic = existingChild.GetComponent<AbilityLineGraphic>();

                if (graphic == null)
                {
                    GameObject graphicObject = new GameObject(
                        objectName,
                        typeof(RectTransform),
                        typeof(CanvasRenderer),
                        typeof(AbilityLineGraphic));
                    graphicObject.layer = lineParent.gameObject.layer;
                    graphicObject.transform.SetParent(lineParent, false);
                    graphic = graphicObject.GetComponent<AbilityLineGraphic>();
                }

                PrepareFullScreenRect(graphic.rectTransform);
                lineGraphicMap[pair.Key] = graphic;
            }

            graphic.raycastTarget = false;
            graphic.color = Color.white;
            graphic.material = lineMaterial;
            graphic.SetLineSprite(pair.Value);

            if (lineQuadMap.ContainsKey(pair.Key) == false)
                lineQuadMap[pair.Key] = new List<AbilityLineMeshQuad>();
        }
    }

    private static void PrepareFullScreenRect(RectTransform _rectTransform)
    {
        if (_rectTransform == null)
            return;

        _rectTransform.anchorMin = Vector2.zero;
        _rectTransform.anchorMax = Vector2.one;
        _rectTransform.pivot = new Vector2(0.5f, 0.5f);
        _rectTransform.offsetMin = Vector2.zero;
        _rectTransform.offsetMax = Vector2.zero;
        _rectTransform.localScale = Vector3.one;
        _rectTransform.localRotation = Quaternion.identity;
    }

    private void ClearLineQuads()
    {
        foreach (List<AbilityLineMeshQuad> quads in lineQuadMap.Values)
            quads.Clear();
    }

    private void ApplyLineQuads()
    {
        foreach (KeyValuePair<AbilityLineSegmentSpriteType, AbilityLineGraphic> pair in lineGraphicMap)
        {
            if (pair.Value == null)
                continue;

            if (lineQuadMap.TryGetValue(pair.Key, out List<AbilityLineMeshQuad> quads) == false)
            {
                pair.Value.SetQuads(null);
                pair.Value.enabled = false;
                continue;
            }

            pair.Value.SetQuads(quads);
            pair.Value.enabled = quads.Count > 0;
        }
    }

    private AbilityParentJson FindParentLineRoute(
        Dictionary<SkillType, AbilityNodeDefinitionJson> _nodeDefinitionMap,
        SkillType _childSkillType,
        SkillType _parentSkillType)
    {
        if (_nodeDefinitionMap.TryGetValue(_childSkillType, out AbilityNodeDefinitionJson childDefinition) == false)
            return null;

        return childDefinition.FindParentLineRoute(_parentSkillType);
    }

    private void BuildLineSegments(
        AbilityLineConnection _connection,
        int _parentSlot,
        int _childSlot,
        int _segmentSize,
        Rect _viewRect,
        int _connectionIndex)
    {
        Vector2 startCenter = GetCachedNodeCenter(_parentSlot, _connection.ParentNode);
        Vector2 endCenter = GetCachedNodeCenter(_childSlot, _connection.ChildNode);
        bool hasPivot = _connection.HasPivot;
        Vector2 pivotCenter = hasPivot
            ? GetGridPointCenterInRectangle(_connection.PivotGrid)
            : Vector2.zero;

        // 평행 이동 판정용 기록
        shiftSnapshotStart[_connectionIndex] = startCenter;
        shiftSnapshotEnd[_connectionIndex] = endCenter;
        shiftSnapshotPivot[_connectionIndex] = pivotCenter;
        shiftSnapshotCulled[_connectionIndex] = true;

        if (ShouldCullLineConnection(startCenter, endCenter, pivotCenter, hasPivot, _segmentSize, _viewRect))
            return;

        float connectionProgress = GetLineRevealProgress(_connection.ChildNode.SkillType);
        Color color = GetLineColor(_connection);
        int shineColorIndex = GetLineShineColorIndex(_connection.ChildNode.SkillType);
        shiftSnapshotCulled[_connectionIndex] = false;
        shiftSnapshotProgress[_connectionIndex] = connectionProgress;
        shiftSnapshotColor[_connectionIndex] = color;
        shiftSnapshotShineIndex[_connectionIndex] = shineColorIndex;

        if (hasPivot)
        {
            float firstLength = Vector2.Distance(startCenter, pivotCenter);
            float secondLength = Vector2.Distance(pivotCenter, endCenter);
            float totalLength = firstLength + secondLength;
            float pivotProgress = totalLength > 0.0001f ? firstLength / totalLength : 0.5f;

            BuildLineSegmentPath(
                _connection.ParentNode.GridPosition,
                _connection.PivotGrid,
                startCenter,
                pivotCenter,
                _segmentSize,
                true,
                false,
                Mathf.Clamp01(connectionProgress * 2f),
                color,
                shineColorIndex,
                0f,
                pivotProgress);
            BuildLineSegmentPath(
                _connection.PivotGrid,
                _connection.ChildNode.GridPosition,
                pivotCenter,
                endCenter,
                _segmentSize,
                true,
                true,
                Mathf.Clamp01((connectionProgress - 0.5f) * 2f),
                color,
                shineColorIndex,
                pivotProgress,
                1f);
            return;
        }

        BuildLineSegmentPath(
            _connection.ParentNode.GridPosition,
            _connection.ChildNode.GridPosition,
            startCenter,
            endCenter,
            _segmentSize,
            false,
            false,
            connectionProgress,
            color,
            shineColorIndex,
            0f,
            1f);
    }

    private void BuildLineSegmentPath(
        Vector2Int _startGrid,
        Vector2Int _endGrid,
        Vector2 _startCenter,
        Vector2 _endCenter,
        int _segmentSize,
        bool _hasCornerAnchor,
        bool _isStartCornerAnchor,
        float _progress,
        Color _color,
        int _shineColorIndex,
        float _shineProgressStart,
        float _shineProgressEnd)
    {
        if (_progress <= 0f)
            return;

        int dx = _endGrid.x - _startGrid.x;
        int dy = _endGrid.y - _startGrid.y;
        int stepX = Math.Sign(dx);
        int stepY = Math.Sign(dy);
        int absDx = Mathf.Abs(dx);
        int absDy = Mathf.Abs(dy);

        bool isHorizontal = absDx > 0 && dy == 0;
        bool isVertical = absDy > 0 && dx == 0;
        bool isDiagonal = absDx == absDy && absDx > 0;
        if (isHorizontal == false && isVertical == false && isDiagonal == false)
            return;

        AbilityLineSegmentSpriteType spriteType = GetSegmentSpriteType(stepX, stepY, _segmentSize);
        if (lineSpriteMap.TryGetValue(spriteType, out Sprite sprite) == false || sprite == null)
            return;

        Vector2 delta = _endCenter - _startCenter;
        if (delta.sqrMagnitude <= 0.0001f)
            return;

        if (isHorizontal || isVertical)
        {
            BuildStretchedStraightLine(
                spriteType,
                sprite,
                _startCenter,
                _endCenter,
                isHorizontal,
                _hasCornerAnchor,
                _isStartCornerAnchor,
                _progress,
                _color,
                _shineColorIndex,
                _shineProgressStart,
                _shineProgressEnd);
            return;
        }

        float primaryDistance = Mathf.Abs(_endCenter.x - _startCenter.x);
        int segmentCount = Mathf.Max(1, Mathf.RoundToInt(primaryDistance / _segmentSize));
        float coveredDistance = segmentCount * _segmentSize;
        float remainingDistance = Mathf.Max(0f, primaryDistance - coveredDistance);
        float leadingOffset = remainingDistance * 0.5f;
        Vector2 segmentAxisStep = new Vector2(stepX * _segmentSize, stepY * _segmentSize);
        Vector2 firstSegmentCenter =
            _startCenter + new Vector2(stepX, stepY) * (leadingOffset + _segmentSize * 0.5f);
        Vector2 nativeSize = GetCachedSpriteNativeSize(spriteType, sprite);

        int revealSegmentCount = Mathf.CeilToInt(segmentCount * Mathf.Clamp01(_progress));
        for (int segmentIndex = 0; segmentIndex < revealSegmentCount; segmentIndex++)
        {
            Vector2 position = firstSegmentCenter + segmentAxisStep * segmentIndex;
            AddCenteredQuad(
                spriteType,
                position,
                nativeSize,
                _color,
                _shineColorIndex,
                _startCenter,
                _endCenter,
                _shineProgressStart,
                _shineProgressEnd);
        }
    }

    private void BuildStretchedStraightLine(
        AbilityLineSegmentSpriteType _spriteType,
        Sprite _sprite,
        Vector2 _startCenter,
        Vector2 _endCenter,
        bool _isHorizontal,
        bool _hasCornerAnchor,
        bool _isStartCornerAnchor,
        float _progress,
        Color _color,
        int _shineColorIndex,
        float _shineProgressStart,
        float _shineProgressEnd)
    {
        _progress = Mathf.Clamp01(_progress);
        Vector2 start = _startCenter;
        Vector2 end = _endCenter;

        if (_hasCornerAnchor)
        {
            Vector2 pivotCenter = _isStartCornerAnchor ? start : end;
            Vector2 farCenter = _isStartCornerAnchor ? end : start;
            Vector2 cornerAxisDirection = (farCenter - pivotCenter).normalized;
            float baseLength = _isHorizontal
                ? Mathf.Abs(farCenter.x - pivotCenter.x)
                : Mathf.Abs(farCenter.y - pivotCenter.y);
            if (baseLength <= 0.001f)
                return;

            float length = (baseLength + StraightLineOverlap) * _progress;
            if (length <= 0f)
                return;

            bool anchorAtStart = _isHorizontal
                ? farCenter.x >= pivotCenter.x
                : farCenter.y >= pivotCenter.y;
            Vector2 anchoredPosition = pivotCenter - cornerAxisDirection * StraightLineOverlap;
            AddAnchoredStraightQuad(
                _spriteType,
                _sprite,
                anchoredPosition,
                _isHorizontal,
                length,
                anchorAtStart,
                _color,
                _shineColorIndex,
                start,
                end,
                _shineProgressStart,
                _shineProgressEnd);
            return;
        }

        float directLength = _isHorizontal
            ? Mathf.Abs(end.x - start.x)
            : Mathf.Abs(end.y - start.y);
        if (directLength <= 0.001f)
            return;

        Vector2 axisDirection = (end - start).normalized;
        float lineLength = (directLength + StraightLineOverlap) * _progress;
        if (lineLength <= 0f)
            return;

        bool directAnchorAtStart = _isHorizontal
            ? end.x >= start.x
            : end.y >= start.y;
        Vector2 anchoredStartPosition = start - axisDirection * StraightLineOverlap;
        AddAnchoredStraightQuad(
            _spriteType,
            _sprite,
            anchoredStartPosition,
            _isHorizontal,
            lineLength,
            directAnchorAtStart,
            _color,
            _shineColorIndex,
            start,
            end,
            _shineProgressStart,
            _shineProgressEnd);
    }

    private void AddCenteredQuad(
        AbilityLineSegmentSpriteType _spriteType,
        Vector2 _center,
        Vector2 _size,
        Color _color,
        int _shineColorIndex,
        Vector2 _pathStart,
        Vector2 _pathEnd,
        float _shineProgressStart,
        float _shineProgressEnd)
    {
        Vector2 halfSize = _size * 0.5f;
        Rect rect = Rect.MinMaxRect(
            _center.x - halfSize.x,
            _center.y - halfSize.y,
            _center.x + halfSize.x,
            _center.y + halfSize.y);
        AddQuad(
            _spriteType,
            rect,
            _color,
            _shineColorIndex,
            _pathStart,
            _pathEnd,
            _shineProgressStart,
            _shineProgressEnd);
    }

    private void AddAnchoredStraightQuad(
        AbilityLineSegmentSpriteType _spriteType,
        Sprite _sprite,
        Vector2 _anchoredPosition,
        bool _isHorizontal,
        float _length,
        bool _anchorAtStart,
        Color _color,
        int _shineColorIndex,
        Vector2 _pathStart,
        Vector2 _pathEnd,
        float _shineProgressStart,
        float _shineProgressEnd)
    {
        Vector2 nativeSize = GetCachedSpriteNativeSize(_spriteType, _sprite);
        float length = Mathf.Max(_length, 1f);
        Rect rect;

        if (_isHorizontal)
        {
            float xMin = _anchorAtStart ? _anchoredPosition.x : _anchoredPosition.x - length;
            rect = new Rect(
                xMin,
                _anchoredPosition.y - nativeSize.y * 0.5f,
                length,
                nativeSize.y);
        }
        else
        {
            float yMin = _anchorAtStart ? _anchoredPosition.y : _anchoredPosition.y - length;
            rect = new Rect(
                _anchoredPosition.x - nativeSize.x * 0.5f,
                yMin,
                nativeSize.x,
                length);
        }

        AddQuad(
            _spriteType,
            rect,
            _color,
            _shineColorIndex,
            _pathStart,
            _pathEnd,
            _shineProgressStart,
            _shineProgressEnd);
    }

    private void AddQuad(
        AbilityLineSegmentSpriteType _spriteType,
        Rect _rect,
        Color _color,
        int _shineColorIndex,
        Vector2 _pathStart,
        Vector2 _pathEnd,
        float _shineProgressStart,
        float _shineProgressEnd)
    {
        if (lineQuadMap.TryGetValue(_spriteType, out List<AbilityLineMeshQuad> quads) == false)
        {
            quads = new List<AbilityLineMeshQuad>();
            lineQuadMap[_spriteType] = quads;
        }

        Vector4 shineProgress = CalculateShineProgress(
            _rect,
            _pathStart,
            _pathEnd,
            _shineProgressStart,
            _shineProgressEnd);
        quads.Add(new AbilityLineMeshQuad(_rect, _color, shineProgress, _shineColorIndex));
    }

    private static Vector4 CalculateShineProgress(
        Rect _rect,
        Vector2 _pathStart,
        Vector2 _pathEnd,
        float _shineProgressStart,
        float _shineProgressEnd)
    {
        Vector2 path = _pathEnd - _pathStart;
        float pathLengthSquared = path.sqrMagnitude;
        if (pathLengthSquared <= 0.0001f)
            return new Vector4(_shineProgressStart, _shineProgressStart, _shineProgressStart, _shineProgressStart);

        float inversePathLengthSquared = 1f / pathLengthSquared;
        float centerProgress = Vector2.Dot(_rect.center - _pathStart, path) * inversePathLengthSquared;
        float horizontalContribution = path.x * (_rect.width * 0.5f) * inversePathLengthSquared;
        float verticalContribution = path.y * (_rect.height * 0.5f) * inversePathLengthSquared;

        return new Vector4(
            Mathf.Lerp(_shineProgressStart, _shineProgressEnd, Mathf.Clamp01(centerProgress - horizontalContribution - verticalContribution)),
            Mathf.Lerp(_shineProgressStart, _shineProgressEnd, Mathf.Clamp01(centerProgress - horizontalContribution + verticalContribution)),
            Mathf.Lerp(_shineProgressStart, _shineProgressEnd, Mathf.Clamp01(centerProgress + horizontalContribution + verticalContribution)),
            Mathf.Lerp(_shineProgressStart, _shineProgressEnd, Mathf.Clamp01(centerProgress + horizontalContribution - verticalContribution)));
    }

    private Vector2 GetSpriteNativeSize(Sprite _sprite)
    {
        if (_sprite == null)
            return Vector2.zero;

        Canvas targetCanvas = rootCanvas != null && rootCanvas.rootCanvas != null
            ? rootCanvas.rootCanvas
            : rootCanvas;
        float referencePixelsPerUnit = targetCanvas != null
            ? Mathf.Max(targetCanvas.referencePixelsPerUnit, 0.0001f)
            : 100f;
        float pixelsPerUnit = Mathf.Max(_sprite.pixelsPerUnit / referencePixelsPerUnit, 0.0001f);
        return _sprite.rect.size / pixelsPerUnit;
    }

    private int GetActiveSegmentSize(float _currentZoom)
    {
        float projectedGridSize = gridCellSize * Mathf.Max(_currentZoom, 0f);
        return projectedGridSize >= 16f ? 8 : 4;
    }

    private static AbilityLineSegmentSpriteType GetSegmentSpriteType(
        int _stepX,
        int _stepY,
        int _segmentSize)
    {
        if (_segmentSize == 8)
        {
            if (_stepX != 0 && _stepY == 0)
                return AbilityLineSegmentSpriteType.Row8;

            if (_stepX == 0 && _stepY != 0)
                return AbilityLineSegmentSpriteType.Col8;

            return _stepX == _stepY
                ? AbilityLineSegmentSpriteType.DiagSWNE8
                : AbilityLineSegmentSpriteType.DiagSENW8;
        }

        if (_stepX != 0 && _stepY == 0)
            return AbilityLineSegmentSpriteType.Row4;

        if (_stepX == 0 && _stepY != 0)
            return AbilityLineSegmentSpriteType.Col4;

        return _stepX == _stepY
            ? AbilityLineSegmentSpriteType.DiagSWNE4
            : AbilityLineSegmentSpriteType.DiagSENW4;
    }

    private Vector2 GetNodeCenterInRectangle(RectTransform _nodeRect)
    {
        if (_nodeRect == null || lineParent == null)
            return Vector2.zero;

        Vector3 worldCenter = _nodeRect.TransformPoint(_nodeRect.rect.center);
        return lineParent.InverseTransformPoint(worldCenter);
    }

    private Vector2 GetGridPointCenterInRectangle(Vector2Int _gridPoint)
    {
        if (moveTarget == null || lineParent == null)
            return Vector2.zero;

        Vector3 worldPoint = moveTarget.TransformPoint(
            new Vector3(_gridPoint.x * gridCellSize, _gridPoint.y * gridCellSize, 0f));
        return lineParent.InverseTransformPoint(worldPoint);
    }

    private bool ShouldCullLineConnection(
        Vector2 _startCenter,
        Vector2 _endCenter,
        Vector2 _pivotCenter,
        bool _hasPivot,
        int _segmentSize,
        Rect _viewRect)
    {
        float minX = Mathf.Min(_startCenter.x, _endCenter.x);
        float maxX = Mathf.Max(_startCenter.x, _endCenter.x);
        float minY = Mathf.Min(_startCenter.y, _endCenter.y);
        float maxY = Mathf.Max(_startCenter.y, _endCenter.y);

        if (_hasPivot)
        {
            minX = Mathf.Min(minX, _pivotCenter.x);
            maxX = Mathf.Max(maxX, _pivotCenter.x);
            minY = Mathf.Min(minY, _pivotCenter.y);
            maxY = Mathf.Max(maxY, _pivotCenter.y);
        }

        Rect viewRect = _viewRect;
        float margin = _segmentSize * 2f;
        return maxX < viewRect.xMin - margin ||
               minX > viewRect.xMax + margin ||
               maxY < viewRect.yMin - margin ||
               minY > viewRect.yMax + margin;
    }

    private Color GetLineColor(AbilityLineConnection _connection)
    {
        return lineColorResolver != null ? lineColorResolver(_connection) : Color.white;
    }

    private int GetLineShineColorIndex(SkillType _childSkillType)
    {
        return lineShineColorIndexResolver != null ? lineShineColorIndexResolver(_childSkillType) : -1;
    }

    private float GetLineRevealProgress(SkillType _childSkillType)
    {
        return lineRevealProgressMap.TryGetValue(_childSkillType, out float progress) ? progress : 1f;
    }
}
