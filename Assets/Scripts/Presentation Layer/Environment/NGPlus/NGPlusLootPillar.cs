using UnityEngine;
using UnityEngine.UI;
using PresentationLayer.Environment;

/// <summary>
/// 새 게임+에서만 전리품 비석(마을, 상세보기 창)을 흰 대리석 + 금 받침 그림으로 바꾼다.
/// 본편 비석과 외곽·흙·피벗이 같아 상호작용 외곽선, 전리품 자리, 기둥 빛, 등장·진화 연출은 그대로 쓴다.
/// 마을 비석은 LootPillarManager가 세운 직후, 상세보기 창은 GameplayUIManager가 창을 만든 직후 모드 확인 뒤에 부른다.
/// </summary>
public static class NGPlusLootPillar
{
    public static void Apply(LootDisplayObject _pillar, NGPlusVfxSet _vfxSet)
    {
        if (null == _pillar || null == _vfxSet || null == _vfxSet.lootPillarSprite) return;

        SpriteRenderer pillarRenderer = _pillar.PillarRenderer;
        if (null == pillarRenderer) return;

        pillarRenderer.sprite = _vfxSet.lootPillarSprite;
    }

    /// <summary>상세보기 창의 큰 비석과 그 둘레에 떠 있는 돌파편을 바꾼다. 돌파편은 지금 그림의 시트 칸 번호로 짝을 찾는다.</summary>
    public static void ApplyDetail(RectTransform _pillarRect, RectTransform _rocksRoot, NGPlusVfxSet _vfxSet)
    {
        if (null == _vfxSet) return;

        if (null != _pillarRect && null != _vfxSet.lootDetailPillarSprite && _pillarRect.TryGetComponent(out Image pillarImage))
        {
            pillarImage.sprite = _vfxSet.lootDetailPillarSprite;
        }

        Sprite[] rockSprites = _vfxSet.lootDetailRockSprites;
        if (null == _rocksRoot || null == rockSprites) return;

        for (int i = 0; i < _rocksRoot.childCount; i++)
        {
            if (false == _rocksRoot.GetChild(i).TryGetComponent(out Image rockImage) || null == rockImage.sprite) continue;

            Rect rockRect = rockImage.sprite.rect;
            int rockIndex = Mathf.RoundToInt(rockRect.x / rockRect.width);
            if (rockIndex < rockSprites.Length && null != rockSprites[rockIndex]) rockImage.sprite = rockSprites[rockIndex];
        }
    }
}
