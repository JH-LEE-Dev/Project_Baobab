using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 적용 버튼을 눌렀을 때 튀는 + 모양 입자 7개를 그래픽 하나로 그립니다. 어두워지지 않고 모양이 작아지며 사라집니다.
/// 재생할 때만 켜집니다. 움직임은 UI_OptionMotion이 Tick으로 진행합니다.
/// </summary>
public class UI_OptionSparkGraphic : MaskableGraphic
{
    private struct Spark
    {
        public Vector2 position;
        public Vector2 velocity;
        public float time;
        public float life;
    }

    private const int SparkCount = 7;
    private const float Drag = 4f;
    private const float Gravity = 60f;
    private const float LargeAbove = 0.66f;
    private const float MediumAbove = 0.3f;
    private const float RectSize = 64f;
    private const float CenterOffsetY = 1f;

    // 버튼 가운데에서 잰 시작 위치, 속도, 늦게 나오는 시간, 수명 (위가 +)
    private static readonly Vector2[] StartPositions =
    {
        new Vector2(-8f, 1f), new Vector2(-5f, -3f), new Vector2(-1f, -1f), new Vector2(3f, 3f),
        new Vector2(6f, 5f), new Vector2(8f, 8f), new Vector2(9f, 7f)
    };
    private static readonly Vector2[] StartVelocities =
    {
        new Vector2(-34f, 30f), new Vector2(-12f, -38f), new Vector2(-20f, 58f), new Vector2(16f, 76f),
        new Vector2(52f, 34f), new Vector2(30f, 62f), new Vector2(70f, 12f)
    };
    private static readonly float[] StartDelays = { 0f, 0.02f, 0.05f, 0.08f, 0.1f, 0.13f, 0.15f };
    private static readonly float[] Lives = { 0.3f, 0.26f, 0.36f, 0.42f, 0.3f, 0.38f, 0.28f };

    private static readonly Color32 SparkColor = new Color32(0xD9, 0xF7, 0xA8, 0xFF);

    //내부 의존성
    private readonly Spark[] sparks = new Spark[SparkCount];

    //상태 변수
    private bool isPlaying = false;

    //퍼블릭 초기화 및 제어 메서드
    public static UI_OptionSparkGraphic Create(RectTransform _parent)
    {
        GameObject _object = new GameObject("FX_Spark", typeof(RectTransform), typeof(CanvasRenderer));
        _object.layer = _parent.gameObject.layer;

        RectTransform _rect = (RectTransform)_object.transform;
        _rect.SetParent(_parent, false);
        _rect.anchoredPosition = new Vector2(0f, CenterOffsetY);
        _rect.sizeDelta = new Vector2(RectSize, RectSize);

        UI_OptionSparkGraphic _spark = _object.AddComponent<UI_OptionSparkGraphic>();
        _spark.color = SparkColor;
        _spark.raycastTarget = false;
        _spark.enabled = false;
        return _spark;
    }

    public void Burst()
    {
        for (int i = 0; SparkCount > i; i++)
        {
            sparks[i].position = StartPositions[i];
            sparks[i].velocity = StartVelocities[i];
            sparks[i].time = -StartDelays[i];
            sparks[i].life = Lives[i];
        }

        isPlaying = true;
        enabled = true;
        SetVerticesDirty();
    }

    public void Clear()
    {
        isPlaying = false;
        enabled = false;
    }

    /// <returns>아직 남은 입자가 있으면 true</returns>
    public bool Tick(float _dt)
    {
        if (false == isPlaying) return false;

        bool _alive = false;
        float _decay = Mathf.Exp(-Drag * _dt);
        for (int i = 0; SparkCount > i; i++)
        {
            Spark _spark = sparks[i];
            _spark.time += _dt;
            if (0f <= _spark.time)
            {
                _spark.position += _spark.velocity * _dt;
                _spark.velocity.x *= _decay;
                _spark.velocity.y = (_spark.velocity.y * _decay) - (Gravity * _dt);
            }
            sparks[i] = _spark;
            _alive |= _spark.time < _spark.life;
        }

        if (false == _alive)
        {
            Clear();
            return false;
        }

        SetVerticesDirty();
        return true;
    }

    //내부 메서드
    private void AddQuad(VertexHelper _helper, float _x, float _y, float _width, float _height)
    {
        int _start = _helper.currentVertCount;
        UIVertex _vertex = UIVertex.simpleVert;
        _vertex.color = color;

        _vertex.position = new Vector3(_x, _y);
        _helper.AddVert(_vertex);
        _vertex.position = new Vector3(_x, _y + _height);
        _helper.AddVert(_vertex);
        _vertex.position = new Vector3(_x + _width, _y + _height);
        _helper.AddVert(_vertex);
        _vertex.position = new Vector3(_x + _width, _y);
        _helper.AddVert(_vertex);

        _helper.AddTriangle(_start, _start + 1, _start + 2);
        _helper.AddTriangle(_start + 2, _start + 3, _start);
    }

    //유니티 이벤트 함수
    protected override void OnPopulateMesh(VertexHelper _helper)
    {
        _helper.Clear();
        if (false == isPlaying) return;

        for (int i = 0; SparkCount > i; i++)
        {
            Spark _spark = sparks[i];
            if (0f > _spark.time || _spark.time >= _spark.life) continue;

            float _rest = 1f - (_spark.time / _spark.life);
            float _size = (LargeAbove < _rest) ? 2f : (MediumAbove < _rest) ? 1f : 0f;
            float _x = _spark.position.x - 0.5f;
            float _y = _spark.position.y - 0.5f;

            AddQuad(_helper, _x - _size, _y, (_size * 2f) + 1f, 1f);
            if (0f < _size)
            {
                // 가로 획과 겹치지 않게 위아래 두 조각으로 그린다.
                AddQuad(_helper, _x, _y + 1f, 1f, _size);
                AddQuad(_helper, _x, _y - _size, 1f, _size);
            }
        }
    }
}
