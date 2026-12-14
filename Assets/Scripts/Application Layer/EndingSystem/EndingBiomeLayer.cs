using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// 엔딩 오솔길의 스테이지 하나(1~4)를 그리는 타일맵 묶음. 본편 던전과 같은 Grid 프리팹의 타일맵에 그 스테이지의
/// 재질·HDR 값·장식 높이를 본편 TileMapGenerator(GenerateMap, ApplyStageAmbienceForStage)와 같은 규칙으로 입힌다.
/// 스테이지마다 묶음을 따로 두어, 경계에서 두 스테이지의 땅·물이 섞여도 각자 자기 재질로 그려진다(렌더링 전용).
///
/// 바위·나비·물 장식은 본편 AnimatedObjGenerator로 띄운다. 버섯 포자(2스테이지)·장식 숨쉬기(3스테이지) 연출이
/// 생성기의 활성 목록을 읽기 때문이다. 지나간 줄의 장식은 생성기 컬링이 끄고, 오솔길을 다 걷을 때 한꺼번에 돌려받는다.
/// </summary>
public class EndingBiomeLayer
{
    private static readonly int HDRIntensityID = Shader.PropertyToID("_HDRIntensity");
    private static readonly int HDRGlowOnlyID = Shader.PropertyToID("_HDRGlowOnly");
    private static readonly int HDRGlowRangeID = Shader.PropertyToID("_HDRGlowRange");

    public StageTileDataSO Data { get; private set; }
    public Grid Grid { get; private set; }
    public AnimatedObjGenerator Generator { get; private set; }
    public TreeType[] TreeTypes { get; private set; }
    public float[] TreeWeights { get; private set; }

    public Tilemap Ground { get; private set; }
    public Tilemap Deco { get; private set; }
    public Tilemap BloomDeco { get; private set; }
    public Tilemap Water { get; private set; }
    public Tilemap WaterCorner { get; private set; }
    public Tilemap WaterStencil { get; private set; }
    public Tilemap GroundStencil { get; private set; }
    public Tilemap WaterDeco { get; private set; }
    public Tilemap BloomWaterDeco { get; private set; }

    // 한 줄을 깔 때 쓰는 타일 배열(칸 위치 배열은 EndingForest가 모든 묶음에 같이 쓴다).
    public TileBase[] RowGround;
    public TileBase[] RowDeco;
    public TileBase[] RowBloomDeco;
    public TileBase[] RowWater;
    public TileBase[] RowWaterCorner;
    public TileBase[] RowWaterStencil;
    public TileBase[] RowGroundStencil;
    public TileBase[] RowWaterDeco;
    public TileBase[] RowBloomWaterDeco;

    /// <summary>이번 줄에 이 묶음 칸이 하나라도 있는지(없으면 SetTiles를 건너뛴다).</summary>
    public bool bRowUsed;
    /// <summary>이번 줄에 물(용암) 칸이 있는지(없으면 물 쪽 타일맵을 건너뛴다).</summary>
    public bool bRowWater;

    /// <summary>
    /// 켜져 있으면 물·물가·스텐실의 애니메이션 타일을 첫 프레임 그림 타일로 바꿔 깐다(셰이더가 전역 시계 하나로 돌린다).
    /// 엔딩은 줄마다 다른 때에 타일을 까므로, 타일맵 애니메이션으로 두면 칸마다 박자가 어긋난다.
    /// </summary>
    public StageTileFrameAnimation FrameAnimation;
    private TileBase[] waterFrameBuffer;
    private TileBase[] waterCornerFrameBuffer;
    private TileBase[] waterStencilFrameBuffer;
    private TileBase[] groundStencilFrameBuffer;

    private Material originalGroundMaterial;
    private Material originalDecoMaterial;
    private Material originalBloomDecoMaterial;
    private Material originalWaterStencilMaterial;
    private Material originalGroundStencilMaterial;

    public EndingBiomeLayer(StageTileDataSO _data, Grid _grid, TreeType[] _treeTypes, float[] _treeWeights, int _rowWidth)
    {
        Data = _data;
        Grid = _grid;
        TreeTypes = _treeTypes;
        TreeWeights = _treeWeights;

        if (null != _grid)
        {
            Tilemap[] maps = _grid.GetComponentsInChildren<Tilemap>(true);
            for (int i = 0; i < maps.Length; i++)
            {
                // 본편 TileMapGenerator.InitializeMapData와 같은 이름으로 찾는다.
                switch (maps[i].name)
                {
                    case "GroundTilemap": Ground = maps[i]; break;
                    case "DecoTilemap": Deco = maps[i]; break;
                    case "BloomDecoTilemap": BloomDeco = maps[i]; break;
                    case "WaterTilemap": Water = maps[i]; break;
                    case "WaterCornerTilemap": WaterCorner = maps[i]; break;
                    case "WaterStencilTilemap": WaterStencil = maps[i]; break;
                    case "GroundStencilTilemap": GroundStencil = maps[i]; break;
                    case "WaterDecoTilemap": WaterDeco = maps[i]; break;
                    case "BloomWaterDecoTilemap": BloomWaterDeco = maps[i]; break;
                }
            }

            GameObject generatorRoot = new GameObject("EndingDecoGenerator");
            generatorRoot.transform.SetParent(_grid.transform, false);
            Generator = generatorRoot.AddComponent<AnimatedObjGenerator>();
            Generator.Initialize();
            if (null != _data)
            {
                Generator.SetPrefabs(_data.AnimatedObjPrefabs, _data.WaterAnimatedObjPrefabs, _data.GrassStaticObjPrefabs, _data.SandStaticObjPrefabs,
                    _data.ShorelineStaticObjPrefabs, _data.ShorelineAnimatedObjPrefabs, _data.WaterAnimatedOtherTypeObjPrefabs);
            }
        }

        RowGround = new TileBase[_rowWidth];
        RowDeco = new TileBase[_rowWidth];
        RowBloomDeco = new TileBase[_rowWidth];
        RowWater = new TileBase[_rowWidth];
        RowWaterCorner = new TileBase[_rowWidth];
        RowWaterStencil = new TileBase[_rowWidth];
        RowGroundStencil = new TileBase[_rowWidth];
        RowWaterDeco = new TileBase[_rowWidth];
        RowBloomWaterDeco = new TileBase[_rowWidth];

        ApplyStageLook();
    }

    /// <summary>
    /// 본편 TileMapGenerator.GenerateMap·ApplyStageAmbienceForStage와 같은 규칙으로 이 스테이지의 재질·HDR 값·장식 높이를 입힌다.
    /// 재질은 셰이더 전역값(돌풍·숲의 숨결·용암 빛 등)을 읽으므로 전역값이 다른 스테이지일 때는 효과 없이 원래 그림으로 그려진다.
    /// </summary>
    private void ApplyStageLook()
    {
        if (null == Data) return;

        if (null != Deco)
        {
            Vector3 decoLocalPos = Deco.transform.localPosition;
            decoLocalPos.y = Data.DecoTilemapYOffset;
            Deco.transform.localPosition = decoLocalPos;
        }

        TilemapRenderer groundRenderer = GetRenderer(Ground);
        if (null != groundRenderer)
        {
            originalGroundMaterial = groundRenderer.sharedMaterial;
            SetMaterial(groundRenderer, StageAmbienceShaderGlobals.GetGroundMaterialOverride(Data), originalGroundMaterial);
        }

        TilemapRenderer decoRenderer = GetRenderer(Deco);
        if (null != decoRenderer)
        {
            originalDecoMaterial = decoRenderer.sharedMaterial;
            SetMaterial(decoRenderer, StageAmbienceShaderGlobals.GetDecoMaterialOverride(Data), originalDecoMaterial);
        }

        TilemapRenderer bloomDecoRenderer = GetRenderer(BloomDeco);
        if (null != bloomDecoRenderer)
        {
            originalBloomDecoMaterial = bloomDecoRenderer.sharedMaterial;
            SetMaterial(bloomDecoRenderer, StageAmbienceShaderGlobals.GetBloomDecoMaterialOverride(Data), originalBloomDecoMaterial);

            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            bloomDecoRenderer.GetPropertyBlock(mpb);
            mpb.SetFloat(HDRIntensityID, Data.BloomDecoHDRIntensity);
            mpb.SetFloat(HDRGlowOnlyID, Data.BloomDecoGlowOnly ? 1f : 0f);
            Vector2 glowRange = Data.BloomDecoGlowRange;
            mpb.SetVector(HDRGlowRangeID, new Vector4(glowRange.x, glowRange.y, 0f, 0f));
            bloomDecoRenderer.SetPropertyBlock(mpb);
        }

        TilemapRenderer bloomWaterDecoRenderer = GetRenderer(BloomWaterDeco);
        if (null != bloomWaterDecoRenderer)
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            bloomWaterDecoRenderer.GetPropertyBlock(mpb);
            mpb.SetFloat(HDRIntensityID, Data.BloomWaterDecoHDRIntensity);
            bloomWaterDecoRenderer.SetPropertyBlock(mpb);
        }

        TilemapRenderer waterRenderer = GetRenderer(Water);
        if (null != waterRenderer)
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            waterRenderer.GetPropertyBlock(mpb);
            mpb.SetFloat(HDRIntensityID, Data.UseWaterTileBloom ? Data.WaterTileHDRIntensity : 1f);
            waterRenderer.SetPropertyBlock(mpb);
        }

        // 한쪽 렌더러라도 없으면 바꾸지 않는다(본편 ApplyStencilMaterialsForStage와 같다).
        TilemapRenderer waterStencilRenderer = GetRenderer(WaterStencil);
        TilemapRenderer groundStencilRenderer = GetRenderer(GroundStencil);
        if (null != waterStencilRenderer) originalWaterStencilMaterial = waterStencilRenderer.sharedMaterial;
        if (null != groundStencilRenderer) originalGroundStencilMaterial = groundStencilRenderer.sharedMaterial;
        bool bStencilOverride = StageAmbienceShaderGlobals.TryGetStencilMaterialOverrides(Data, out Material waterStencil, out Material groundStencil)
            && null != waterStencilRenderer && null != groundStencilRenderer;
        if (bStencilOverride)
        {
            SetMaterial(waterStencilRenderer, waterStencil, originalWaterStencilMaterial);
            SetMaterial(groundStencilRenderer, groundStencil, originalGroundStencilMaterial);
        }
    }

    private static TilemapRenderer GetRenderer(Tilemap _tilemap)
    {
        return null != _tilemap ? _tilemap.GetComponent<TilemapRenderer>() : null;
    }

    private static void SetMaterial(TilemapRenderer _renderer, Material _override, Material _original)
    {
        Material target = null != _override ? _override : _original;
        if (null != _renderer && null != target && _renderer.sharedMaterial != target)
        {
            _renderer.sharedMaterial = target;
        }
    }

    /// <summary>줄 배열을 비운다(다음 줄을 채우기 전).</summary>
    public void ResetRow()
    {
        System.Array.Clear(RowGround, 0, RowGround.Length);
        System.Array.Clear(RowDeco, 0, RowDeco.Length);
        System.Array.Clear(RowBloomDeco, 0, RowBloomDeco.Length);
        System.Array.Clear(RowWater, 0, RowWater.Length);
        System.Array.Clear(RowWaterCorner, 0, RowWaterCorner.Length);
        System.Array.Clear(RowWaterStencil, 0, RowWaterStencil.Length);
        System.Array.Clear(RowGroundStencil, 0, RowGroundStencil.Length);
        System.Array.Clear(RowWaterDeco, 0, RowWaterDeco.Length);
        System.Array.Clear(RowBloomWaterDeco, 0, RowBloomWaterDeco.Length);
        bRowUsed = false;
        bRowWater = false;
    }

    /// <summary>채운 줄 배열을 타일맵에 깐다. 비운 배열을 깔면 그 줄을 지운다.</summary>
    public void ApplyRow(Vector3Int[] _positions, bool _bClear)
    {
        if (false == _bClear && false == bRowUsed) return;

        SetTiles(Ground, _positions, RowGround);
        SetTiles(Deco, _positions, RowDeco);
        SetTiles(BloomDeco, _positions, RowBloomDeco);
        SetTiles(GroundStencil, _positions, Convert(RowGroundStencil, ref groundStencilFrameBuffer));

        if (false == _bClear && false == bRowWater) return;

        SetTiles(Water, _positions, Convert(RowWater, ref waterFrameBuffer));
        SetTiles(WaterCorner, _positions, Convert(RowWaterCorner, ref waterCornerFrameBuffer));
        SetTiles(WaterStencil, _positions, Convert(RowWaterStencil, ref waterStencilFrameBuffer));
        SetTiles(WaterDeco, _positions, RowWaterDeco);
        SetTiles(BloomWaterDeco, _positions, RowBloomWaterDeco);
    }

    /// <summary>
    /// 줄 배열 중 _indices 칸만 타일맵에 깐다(나머지 칸은 건드리지 않는다). _bClear면 그 칸들을 모든 층에서 지운다.
    /// 바이옴 전환 물결이 지나간 칸만 다른 스테이지로 바꿀 때 쓴다.
    /// </summary>
    public void ApplyCells(Vector3Int[] _rowPositions, List<int> _indices, bool _bClear)
    {
        int count = _indices.Count;
        if (0 == count) return;

        Vector3Int[] positions = new Vector3Int[count];
        for (int k = 0; k < count; k++) positions[k] = _rowPositions[_indices[k]];

        SetCellTiles(Ground, positions, RowGround, _indices, _bClear, false);
        SetCellTiles(Deco, positions, RowDeco, _indices, _bClear, false);
        SetCellTiles(BloomDeco, positions, RowBloomDeco, _indices, _bClear, false);
        SetCellTiles(GroundStencil, positions, RowGroundStencil, _indices, _bClear, true);
        SetCellTiles(Water, positions, RowWater, _indices, _bClear, true);
        SetCellTiles(WaterCorner, positions, RowWaterCorner, _indices, _bClear, true);
        SetCellTiles(WaterStencil, positions, RowWaterStencil, _indices, _bClear, true);
        SetCellTiles(WaterDeco, positions, RowWaterDeco, _indices, _bClear, false);
        SetCellTiles(BloomWaterDeco, positions, RowBloomWaterDeco, _indices, _bClear, false);
    }

    private void SetCellTiles(Tilemap _tilemap, Vector3Int[] _positions, TileBase[] _row, List<int> _indices, bool _bClear, bool _bFramed)
    {
        if (null == _tilemap) return;

        TileBase[] tiles = new TileBase[_positions.Length];
        if (false == _bClear)
        {
            for (int k = 0; k < tiles.Length; k++) tiles[k] = _row[_indices[k]];
            if (_bFramed && null != FrameAnimation)
            {
                TileBase[] buffer = null;
                tiles = FrameAnimation.Convert(tiles, ref buffer);
            }
        }

        _tilemap.SetTiles(_positions, tiles);
    }

    /// <summary>
    /// 셰이더 타일 애니메이션(본편 TileMapGenerator와 같은 StageTileFrameAnimation)에 넘길 이 묶음의 층들.
    /// 물·물가·물 스텐실·땅 스텐실 타일맵과, 거기 깔릴 수 있는 타일 전부(엔딩은 줄마다 깔므로 미리 모은다).
    /// </summary>
    public void AddFrameAnimationLayers(List<StageTileFrameAnimation.Layer> _layers)
    {
        if (null == Data) return;

        StageTileDataSO d = Data;
        _layers.Add(new StageTileFrameAnimation.Layer { tilemap = Water, tiles = new[] {
            d.WaterTile, d.WaterTileBorderRU, d.WaterTileBorderRD, d.WaterTileBorderRURD, d.WaterTileBorderLU, d.WaterTileBorderRULU,
            d.WaterTileBorderRDLU, d.WaterTileBorderRURDLU, d.WaterTileBorderLD, d.WaterTileBorderRULD, d.WaterTileBorderRDLD,
            d.WaterTileBorderRURDLD, d.WaterTileBorderLULD, d.WaterTileBorderRULULD, d.WaterTileBorderRDLULD, d.WaterTileBorderAll } });
        _layers.Add(new StageTileFrameAnimation.Layer { tilemap = WaterCorner, tiles = new[] {
            d.WaterTileCornerU, d.WaterTileCornerR, d.WaterTileCornerUR, d.WaterTileCornerD, d.WaterTileCornerUD, d.WaterTileCornerRD,
            d.WaterTileCornerURD, d.WaterTileCornerL, d.WaterTileCornerUL, d.WaterTileCornerRL, d.WaterTileCornerURL, d.WaterTileCornerDL,
            d.WaterTileCornerUDL, d.WaterTileCornerRDL, d.WaterTileCornerAll } });
        _layers.Add(new StageTileFrameAnimation.Layer { tilemap = WaterStencil, tiles = new[] { d.StencilTile } });
        _layers.Add(new StageTileFrameAnimation.Layer { tilemap = GroundStencil, tiles = new[] { d.GroundStencilTile } });
    }

    private TileBase[] Convert(TileBase[] _tiles, ref TileBase[] _buffer)
    {
        return null != FrameAnimation ? FrameAnimation.Convert(_tiles, ref _buffer) : _tiles;
    }

    private static void SetTiles(Tilemap _tilemap, Vector3Int[] _positions, TileBase[] _tiles)
    {
        if (null != _tilemap) _tilemap.SetTiles(_positions, _tiles);
    }

    /// <summary>타일을 모두 지우고 장식을 생성기에 돌려준다.</summary>
    public void ClearAll()
    {
        ClearTilemap(Ground);
        ClearTilemap(Deco);
        ClearTilemap(BloomDeco);
        ClearTilemap(Water);
        ClearTilemap(WaterCorner);
        ClearTilemap(WaterStencil);
        ClearTilemap(GroundStencil);
        ClearTilemap(WaterDeco);
        ClearTilemap(BloomWaterDeco);

        if (null != Generator) Generator.ReleaseAllActive();
    }

    private static void ClearTilemap(Tilemap _tilemap)
    {
        if (null != _tilemap) _tilemap.ClearAllTiles();
    }
}
