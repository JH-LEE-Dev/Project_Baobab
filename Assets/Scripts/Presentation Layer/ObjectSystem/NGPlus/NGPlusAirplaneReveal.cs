using System;
using PresentationLayer.VFX;
using UnityEngine;

/// <summary>
/// 오프로드가 프로펠러기로 바뀔 때 쓰는 전리품 진화 연출(VFX_LootEvolve). 운반 상자가 소풍 바구니로 바뀔 때와 같은 연출이다.
/// sortingAnchor는 그림이 없는 렌더러로, 연출의 가운데 층이 이 정렬 순서를 따라가 비행기 바로 뒤에 놓이게 한다.
/// </summary>
public sealed class NGPlusAirplaneReveal : MonoBehaviour
{
    [SerializeField] private VFX_LootEvolve effect;
    [SerializeField] private SpriteRenderer sortingAnchor;

    // 운반 상자의 바구니 전환(OffroadContainerVComponent)과 같은 단계
    private const int FromTier = 2;
    private const int ToTier = 3;

    public void Play(int _sortingLayerId, int _sortingOrder, Action _onBurst)
    {
        if (null == effect)
        {
            _onBurst?.Invoke();
            return;
        }

        if (null != sortingAnchor)
        {
            sortingAnchor.sortingLayerID = _sortingLayerId;
            sortingAnchor.sortingOrder = _sortingOrder;
        }

        effect.Play(FromTier, ToTier, _onBurst);
    }
}
