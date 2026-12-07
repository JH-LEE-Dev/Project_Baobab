using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public class TownTileManager : MonoBehaviour
{
    // 제재소 증설로 추가되는 건물 충돌 타일맵의 이름 규칙.
    // BuildingColliderTilemap_1 = 2번째 가공 라인, BuildingColliderTilemap_2 = 3번째 가공 라인.
    private const string BuildingColliderExpansionPrefix = "BuildingColliderTilemap_";

    [SerializeField] private GameObject tilemapPrefab;

    // 마을 돌풍. 켜져 있으면 GroundTilemap 머티리얼을 windGust.groundMaterial(GroundWindGustLit)로 바꿔 끼운다.
    [SerializeField] private WindGustSettings windGust = new WindGustSettings();
    // 마을 물 반짝임. 켜져 있으면 WaterTilemap 머티리얼을 waterShimmerMaterial(WaterTilemapShader)로 바꿔 끼운다.
    // 두 머티리얼 모두 전역값이 꺼져 있으면 원래 머티리얼과 같은 결과를 그린다.
    [SerializeField] private WaterShimmerSettings waterShimmer = new WaterShimmerSettings();
    [SerializeField] private Material waterShimmerMaterial;
    // 마을 색보정(기존 전역 후처리 위에 덧씌우는 프로필)
    [SerializeField] private StageColorGradingSettings colorGrading = new StageColorGradingSettings();
    // 마을 돌풍 꽃잎(돌풍이 켜져 있을 때만 생긴다)과 흐르는 구름 그림자
    [SerializeField] private WindPetalSettings windPetals = new WindPetalSettings();
    [SerializeField] private CloudShadowSettings cloudShadows = new CloudShadowSettings();

    private GameObject currentGrid;

    // 물·물가·스텐실 타일 애니메이션을 타일맵 대신 셰이더로 돌린다(던전과 같은 StageTileFrameAnimation, 렌더링 전용).
    // 애니메이션 타일 1만 2천여 칸을 타일맵이 매 프레임 훑던 비용(Tilemap.UpdateTileAnimation)이 없어진다.
    private readonly StageTileFrameAnimation tileFrameAnimation = new StageTileFrameAnimation();
    private readonly StageTileFrameAnimation.Layer[] tileFrameLayers = new StageTileFrameAnimation.Layer[4];
    private readonly BoundsInt[] tileFrameBounds = new BoundsInt[4];
    private readonly TileBase[][] tileFrameBuffers = new TileBase[4][];

    // 바닥·물 타일맵(개별 모드)을 줄마다 한 덩어리 메쉬로 대신 그린다(숲과 같은 TileRowStripRenderer, 그림은 같고 그리기만 싸다, 렌더링 전용).
    // 마을의 바닥·물 타일은 그리드를 만든 뒤 바뀌지 않는다(플레이 중 칸을 쓰는 곳은 충돌 타일맵뿐). 조건이 안 맞으면 원래 타일맵 그대로 그린다.
    private readonly TileRowStripRenderer rowStrips = new TileRowStripRenderer();

    // 이름 뒤 숫자(_1, _2) 순서로 정렬해서 담는다. 증설 단계 N이면 앞에서 N개만 활성화한다.
    private readonly List<Tilemap> buildingColliderExpansions = new List<Tilemap>(2);

    // Grid는 던전 진입 시 파괴되고 마을 복귀 시 새로 생성되므로, 증설 단계는 매니저 쪽에 남겨두고
    // CreateGrid()마다 다시 적용한다. (증설이 던전 안에서 해금되는 경우도 이 값으로 보관된다)
    private int buildingExpansionCount = 0;

    // LootPhillarColliderTilemap에 원래 찍혀 있던(=기본값 활성화) 타일들을 좌상단부터 순서대로 담아둔다.
    // CreateGrid() 직후 전부 비웠다가, ApplyLootPillarColliderState()가 획득한 종류만 다시 채운다.
    // 인덱스는 LootPillarManager.DisplayOrder와 1:1로 대응한다.
    private readonly List<Vector3Int> lootPillarColliderCells = new List<Vector3Int>(4);
    private readonly List<TileBase> lootPillarColliderTiles = new List<TileBase>(4);

    // 제재소 증설로 치워지는 마을 나무(TownTreeRemovedByLineExpansion)의 나무 충돌 칸(ColliderTilemap).
    // 나무만 끄고 이 칸을 그대로 두면 나무가 없는 자리에 보이지 않는 벽이 남는다. CreateGrid()마다 원래 타일을 기억해 두고,
    // 증설 단계에 맞춰 비우거나(나무를 치울 때) 되살린다(라인 수가 줄 때).
    private readonly List<TownTreeRemovedByLineExpansion> expansionTreeMarkers = new List<TownTreeRemovedByLineExpansion>(2);
    private readonly List<Vector3Int> expansionTreeCells = new List<Vector3Int>(2);
    private readonly List<TileBase> expansionTreeTiles = new List<TileBase>(2);

    public Tilemap GroundTilemap { get; private set; }
    public Tilemap WaterTilemap { get; private set; }
    public Tilemap WaterCornerTilemap { get; private set; }
    public Tilemap DecoTilemap { get; private set; }
    public Tilemap ColliderTilemap { get; private set; }
    public Tilemap BuildingColliderTilemap { get; private set; }
    public Tilemap WaterColliderTilemap { get; private set; }
    public Tilemap RockColliderTilemap { get; private set; }
    public Tilemap WaterStencilTilemap { get; private set; }
    public Tilemap GroundStencilTilemap { get; private set; }
    public Tilemap LootPillarColliderTilemap { get; private set; }

    /// <summary>
    /// 용광로 자리를 찍어둔 타일맵. 충돌뿐 아니라 배치 위치 자체를 이 타일이 정한다
    /// (BlastFurnaceManager가 여기 찍힌 칸의 중심에 용광로를 세운다).
    /// </summary>
    public Tilemap BlastColliderTilemap { get; private set; }

    /// <summary>
    /// 제재소 증설분 건물 충돌 타일맵들. 아직 증설되지 않은 것은 GameObject가 꺼져 있으므로,
    /// 길찾기 등에서 조회할 때는 반드시 활성 여부를 함께 확인해야 한다.
    /// </summary>
    public IReadOnlyList<Tilemap> BuildingColliderExpansionTilemaps => buildingColliderExpansions;

    public void Initialize()
    {

    }

    /// <summary>
    /// 던전 진입 등으로 마을 Grid가 더 이상 필요 없을 때 파괴합니다. 마을로 돌아오면
    /// CreateGrid()가 다시 새로 만들어줍니다.
    /// </summary>
    public void DestroyGrid()
    {
        StageAmbienceShaderGlobals.ClearTown();
        rowStrips.Dispose();
        tileFrameAnimation.End();

        if (currentGrid != null)
        {
            Destroy(currentGrid);
            currentGrid = null;
        }

        GroundTilemap = null;
        WaterTilemap = null;
        WaterCornerTilemap = null;
        DecoTilemap = null;
        ColliderTilemap = null;
        BuildingColliderTilemap = null;
        WaterColliderTilemap = null;
        RockColliderTilemap = null;
        WaterStencilTilemap = null;
        GroundStencilTilemap = null;
        LootPillarColliderTilemap = null;
        BlastColliderTilemap = null;

        // buildingExpansionCount는 유지한다(다음 CreateGrid에서 같은 단계로 복원하기 위함).
        buildingColliderExpansions.Clear();
        lootPillarColliderCells.Clear();
        lootPillarColliderTiles.Clear();
        ClearExpansionTreeCells();
    }

    public void CreateGrid()
    {
        if (tilemapPrefab == null)
        {
            Debug.LogError("Tilemap Prefab is not assigned in TownTileManager.");
            return;
        }

        if (currentGrid != null)
        {
            Destroy(currentGrid);
        }

        buildingColliderExpansions.Clear();

        // Instantiate the Grid prefab as a child of this manager
        currentGrid = Instantiate(tilemapPrefab, transform);

        // Find all Tilemap components in the instantiated prefab and map them
        Tilemap[] tilemaps = currentGrid.GetComponentsInChildren<Tilemap>(true);
        foreach (var tilemap in tilemaps)
        {
            switch (tilemap.gameObject.name)
            {
                case "GroundTilemap": GroundTilemap = tilemap; break;
                case "WaterTilemap": WaterTilemap = tilemap; break;
                case "WaterCornerTilemap": WaterCornerTilemap = tilemap; break;
                case "DecoTilemap": DecoTilemap = tilemap; break;
                case "ColliderTilemap": ColliderTilemap = tilemap; break;
                case "BuildingColliderTilemap": BuildingColliderTilemap = tilemap; break;
                case "WaterColliderTilemap": WaterColliderTilemap = tilemap; break;
                case "RockColliderTilemap": RockColliderTilemap = tilemap; break;
                case "WaterStencilTilemap": WaterStencilTilemap = tilemap; break;
                case "GroundStencilTilemap": GroundStencilTilemap = tilemap; break;
                case "LootPhillarColliderTilemap": LootPillarColliderTilemap = tilemap; break;
                case "BlastColliderTilemap": BlastColliderTilemap = tilemap; break;
                default:
                    if (tilemap.gameObject.name.StartsWith(BuildingColliderExpansionPrefix))
                        buildingColliderExpansions.Add(tilemap);
                    break;
            }
        }

        // "_1", "_2" 접미사 순서를 하이라키 배치 순서에 의존하지 않도록 이름으로 정렬한다.
        buildingColliderExpansions.Sort((a, b) => string.CompareOrdinal(a.gameObject.name, b.gameObject.name));

        CaptureExpansionTreeCells();
        ApplyBuildingExpansion();
        ApplyAmbience();
        // 물 머티리얼을 바꿔 끼운(ApplyAmbience) 뒤에 켠다. 켜짐 사본은 그 머티리얼을 복사해 만든다.
        ApplyTileFrameAnimation();
        // 바닥·물 타일과 재질(돌풍 · 물 반짝임 · 애니메이션 켜짐 사본)이 모두 정해진 뒤에 줄 메쉬를 굽는다. 타일 데이터는 건드리지 않는다.
        rowStrips.Rebuild(GroundTilemap, WaterTilemap);

        // 기본값은 4칸 모두 활성화(콜라이더 있음)된 상태로 배치되어 있으므로, 원본을 좌상단부터 기억해두고
        // 일단 전부 비활성화한다. 실제 활성화는 ApplyLootPillarColliderState()가 획득 상태에 맞춰 적용한다.
        CaptureLootPillarColliderTiles();
        ClearLootPillarColliderTiles();
    }

    // 마을 돌풍·물 반짝임·색보정·돌풍 꽃잎·구름 그림자를 켠다. 꺼진 연출은 원래 머티리얼 그대로 둔다.
    private void ApplyAmbience()
    {
        Material groundMaterial = StageAmbienceShaderGlobals.GetTownGroundMaterialOverride(windGust);
        bool useWind = null != groundMaterial && null != GroundTilemap;
        if (useWind && GroundTilemap.TryGetComponent(out TilemapRenderer groundRenderer))
        {
            groundRenderer.sharedMaterial = groundMaterial;
        }

        bool useWater = null != waterShimmer && waterShimmer.enabled && null != waterShimmerMaterial && null != WaterTilemap;
        if (useWater && WaterTilemap.TryGetComponent(out TilemapRenderer waterRenderer))
        {
            waterRenderer.sharedMaterial = waterShimmerMaterial;
        }

        StageAmbienceShaderGlobals.ApplyTown(useWind ? windGust : null, useWater ? waterShimmer : null, colorGrading, windPetals, cloudShadows);
    }

    // 프리팹에 깔려 있던 애니메이션 타일을 첫 프레임 그림 하나짜리 타일로 바꿔 다시 깐다. 조건(같은 프레임 순서·속도, 셰이더 지원 머티리얼 등)에
    // 하나라도 안 맞으면 StageTileFrameAnimation이 아무것도 바꾸지 않는다.
    // 애니메이션 타일이 속도를 뽑으며 쓰는 난수(Random.Range)는 Instantiate 때 이미 다 쓰였고, 바꾼 타일은 난수를 쓰지 않으므로 난수 흐름도 같다.
    private void ApplyTileFrameAnimation()
    {
        tileFrameLayers[0] = MakeTileFrameLayer(WaterTilemap, 0);
        tileFrameLayers[1] = MakeTileFrameLayer(WaterCornerTilemap, 1);
        tileFrameLayers[2] = MakeTileFrameLayer(WaterStencilTilemap, 2);
        tileFrameLayers[3] = MakeTileFrameLayer(GroundStencilTilemap, 3);

        // 시계는 Grid 밑에 둔다(씬 맨 위 오브젝트 순서를 바꾸지 않고, Grid와 함께 지워진다). 엔진 타일맵 시계와 같은 박자로 흐른다.
        if (tileFrameAnimation.Begin(true, "TownScene", tileFrameLayers, currentGrid.transform))
        {
            for (int i = 0; i < tileFrameLayers.Length; i++)
            {
                Tilemap tilemap = tileFrameLayers[i].tilemap;
                if (null == tilemap) continue;

                tilemap.SetTilesBlock(tileFrameBounds[i], tileFrameAnimation.Convert(tileFrameLayers[i].tiles, ref tileFrameBuffers[i]));
            }
        }

        for (int i = 0; i < tileFrameLayers.Length; i++)
        {
            tileFrameLayers[i] = default;
        }
    }

    private StageTileFrameAnimation.Layer MakeTileFrameLayer(Tilemap _tilemap, int _index)
    {
        if (null == _tilemap) return default;

        BoundsInt bounds = _tilemap.cellBounds;
        tileFrameBounds[_index] = bounds;
        return new StageTileFrameAnimation.Layer { tilemap = _tilemap, tiles = _tilemap.GetTilesBlock(bounds) };
    }

    private void OnDestroy()
    {
        if (null != currentGrid)
        {
            StageAmbienceShaderGlobals.ClearTown();
        }

        rowStrips.Dispose();
        tileFrameAnimation.End();
    }

    /// <summary>
    /// LootPhillarColliderTilemap에 원래 찍혀 있던 타일들을 좌상단(위→아래, 왼→오른쪽)부터 순서대로
    /// 기억해둔다. 이 순서가 LootPillarManager.DisplayOrder의 인덱스와 그대로 대응된다.
    /// </summary>
    private void CaptureLootPillarColliderTiles()
    {
        lootPillarColliderCells.Clear();
        lootPillarColliderTiles.Clear();

        if (LootPillarColliderTilemap == null) return;

        LootPillarColliderTilemap.CompressBounds();
        BoundsInt bounds = LootPillarColliderTilemap.cellBounds;

        for (int y = bounds.yMax - 1; y >= bounds.yMin; y--)
        {
            for (int x = bounds.xMin; x < bounds.xMax; x++)
            {
                Vector3Int cell = new Vector3Int(x, y, 0);
                TileBase tile = LootPillarColliderTilemap.GetTile(cell);
                if (tile == null) continue;

                lootPillarColliderCells.Add(cell);
                lootPillarColliderTiles.Add(tile);
            }
        }
    }

    private void ClearLootPillarColliderTiles()
    {
        if (LootPillarColliderTilemap == null) return;

        for (int i = 0; i < lootPillarColliderCells.Count; i++)
        {
            LootPillarColliderTilemap.SetTile(lootPillarColliderCells[i], null);
        }
    }

    /// <summary>
    /// 영구 획득한 전리품 종류만큼 LootPhillarColliderTilemap의 타일을 켠다.
    ///
    /// 채우는 방식이 LootPillarManager.SpawnAcquiredPillars()와 반드시 같아야 한다. 그쪽은 획득한
    /// 것만 LootPoint_01부터 "앞에서부터 빈칸 없이" 채우므로(미획득은 건너뛰고 인덱스를 올리지 않는다),
    /// 콜라이더도 똑같이 앞에서부터 채운다. 예전엔 여기서 DisplayOrder의 자리를 그대로 켰는데,
    /// 그러면 획득 집합이 DisplayOrder의 접두사가 아닐 때(예: 포자 포션만 보유) 그림과 콜라이더가
    /// 한 칸씩 어긋나 통과되는 기둥과 보이지 않는 벽이 동시에 생겼다.
    /// (DisplayOrder 배열을 공유하는 것만으로는 부족하고, 채우는 규칙까지 같아야 한다)
    /// </summary>
    public void ApplyLootPillarColliderState(InDungeonObjectManager _inDungeonObjectManager)
    {
        if (LootPillarColliderTilemap == null || _inDungeonObjectManager == null) return;

        // 이 메서드만 따로 다시 호출돼도 결과가 같도록, 먼저 전부 비운 뒤 채운다.
        ClearLootPillarColliderTiles();

        int cellIndex = 0;
        for (int i = 0; i < LootPillarManager.DisplayOrder.Length && cellIndex < lootPillarColliderCells.Count; i++)
        {
            if (!LootPillarManager.IsAcquired(_inDungeonObjectManager, LootPillarManager.DisplayOrder[i])) continue;

            LootPillarColliderTilemap.SetTile(lootPillarColliderCells[cellIndex], lootPillarColliderTiles[cellIndex]);
            cellIndex++;
        }
    }

    /// <summary>
    /// 제재소 증설 단계를 반영해 추가 건물 충돌 타일맵을 켜고 끕니다.
    /// _count는 "기본 건물 외에 추가로 지어진 동 수"(가공 라인 수 - 1)입니다.
    /// Grid가 아직 없을 때(던전 중) 호출되면 값만 기억해두고 CreateGrid()에서 적용합니다.
    /// </summary>
    public void SetBuildingExpansionCount(int _count)
    {
        buildingExpansionCount = Mathf.Max(0, _count);
        ApplyBuildingExpansion();
    }

    private void ApplyBuildingExpansion()
    {
        for (int i = 0; i < buildingColliderExpansions.Count; i++)
        {
            Tilemap expansion = buildingColliderExpansions[i];
            if (expansion == null) continue;

            bool bActive = i < buildingExpansionCount;
            if (expansion.gameObject.activeSelf != bActive)
                expansion.gameObject.SetActive(bActive);
        }

        ApplyExpansionTreeCells(buildingExpansionCount + 1);
    }

    private void ClearExpansionTreeCells()
    {
        expansionTreeMarkers.Clear();
        expansionTreeCells.Clear();
        expansionTreeTiles.Clear();
    }

    // 새 Grid의 나무 충돌 칸 중 증설로 치워지는 나무 자리를 기억한다(나무는 마을 씬에 있고 Grid보다 오래 산다).
    private void CaptureExpansionTreeCells()
    {
        ClearExpansionTreeCells();
        if (ColliderTilemap == null) return;

        TownTreeRemovedByLineExpansion[] markers = FindObjectsByType<TownTreeRemovedByLineExpansion>(FindObjectsInactive.Include);
        for (int i = 0; i < markers.Length; i++)
        {
            TownTreeRemovedByLineExpansion marker = markers[i];
            if (marker == null) continue;

            // 나무 위치(밑동)는 칸 중심보다 반 칸 위라 그대로 넣으면 칸 경계에 걸려 위 칸이 나온다.
            // 마을 길찾기(TownTilemapDataProvider.WorldToCell)와 같이 반 칸 내려 그 나무가 선 칸을 찾는다.
            Vector3 foot = marker.transform.position;
            foot.y -= ColliderTilemap.cellSize.y * 0.5f;
            Vector3Int cell = ColliderTilemap.WorldToCell(foot);
            TileBase tile = ColliderTilemap.GetTile(cell);
            if (tile == null) continue;

            expansionTreeMarkers.Add(marker);
            expansionTreeCells.Add(cell);
            expansionTreeTiles.Add(tile);
        }
    }

    // 가공 라인 수에 맞춰 치운 나무 자리의 충돌 칸을 비우거나 되살린다(TownObjectManager.SetProcessLineCount의 나무 끄기와 같은 조건).
    private void ApplyExpansionTreeCells(int _activeLineCount)
    {
        if (ColliderTilemap == null) return;

        for (int i = 0; i < expansionTreeMarkers.Count; i++)
        {
            TownTreeRemovedByLineExpansion marker = expansionTreeMarkers[i];
            if (marker == null) continue;

            TileBase wanted = marker.ShouldBeRemoved(_activeLineCount) ? null : expansionTreeTiles[i];
            if (ColliderTilemap.GetTile(expansionTreeCells[i]) != wanted)
                ColliderTilemap.SetTile(expansionTreeCells[i], wanted);
        }
    }
}
