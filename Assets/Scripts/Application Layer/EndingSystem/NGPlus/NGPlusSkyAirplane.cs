using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// [새 게임+ 전용] 엔딩 마지막 장면의 맑은 하늘을 별처럼 작게 가로지르는 비행기. 엔딩 덮개(EndingSkyCover)의 하늘 그림 바로 앞, 구름 뒤에 놓인다.
/// 그림이 뭉개지지 않게 늘 캔버스 1칸 단위로 움직인다. 덮개가 사라질 때 함께 사라진다.
/// </summary>
public sealed class NGPlusSkyAirplane : MonoBehaviour
{
    private const float Speed = 11f;          // 캔버스 단위/초
    private const float StartX = -60f; // 구름 조각에 겹치지 않는 트인 하늘에서 시작한다
    private const float WrapX = 350f;         // 화면(폭 640) 밖으로 나가면 반대쪽에서 다시 들어온다
    private const float BaseY = 62f;          // 하늘 그림 가운데 기준
    private const float BobHeight = 4f;
    private const float BobSeconds = 5f;

    private RectTransform rect;
    private float x = StartX;
    private float time;

    public static NGPlusSkyAirplane Create(EndingSkyCover _cover, Sprite _sprite)
    {
        Transform sky = null != _cover ? _cover.transform.Find("Sky/Sky") : null;
        if (null == sky || null == _sprite) return null;

        GameObject go = new GameObject("NGPlusSkyAirplane", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(NGPlusSkyAirplane));
        go.layer = sky.gameObject.layer;
        go.transform.SetParent(sky, false);

        Image image = go.GetComponent<Image>();
        image.sprite = _sprite;
        image.raycastTarget = false;

        NGPlusSkyAirplane airplane = go.GetComponent<NGPlusSkyAirplane>();
        airplane.rect = (RectTransform)go.transform;
        airplane.rect.sizeDelta = _sprite.rect.size;
        airplane.Place();
        return airplane;
    }

    private void Update()
    {
        time += Time.unscaledDeltaTime;
        x += Speed * Time.unscaledDeltaTime;
        if (x > WrapX) x = -WrapX;
        Place();
    }

    private void Place()
    {
        float y = BaseY + Mathf.Sin(time * 2f * Mathf.PI / BobSeconds) * BobHeight;
        rect.anchoredPosition = new Vector2(Mathf.Round(x), Mathf.Round(y));
    }
}
