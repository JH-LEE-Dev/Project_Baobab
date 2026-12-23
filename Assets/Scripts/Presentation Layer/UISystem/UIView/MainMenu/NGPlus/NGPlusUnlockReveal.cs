using System;
using TMPro;
using UnityEngine;

/// <summary>
/// 메인 메뉴의 새 게임+ 버튼 해금 연출. 엔딩을 처음 보고 메인 메뉴에 왔을 때 한 번만 재생한다(SaveManager.IsNewGamePlusRevealPending).
/// 버튼은 잠긴(회색) 채로 다른 버튼과 함께 등장하고, 그 뒤 떨리며 빛을 모았다가 터지면서 원래 색으로 풀린다.
/// 숲 선택 창의 해금 연출(충전 → 펑)과 같은 흐름·소리·픽셀 입자를 쓴다.
/// 재생할 때만 버튼에 붙고 끝나면 스스로 없어진다. 버튼 자신의 등장·호버 트윈과 겹치지 않게 그 부모(Visual)만 움직인다.
/// </summary>
public class NGPlusUnlockReveal : MonoBehaviour
{
    // 시간(초). StartDelay는 모든 버튼의 순차 등장이 끝난 뒤 한 박자 쉰 시점이다.
    private const float StartDelay = 1.5f;
    private const float ChargeSeconds = 0.7f;
    private const float FlashSeconds = 0.45f;
    private const float BounceSeconds = 0.8f;
    private const float EndSeconds = 1.1f;
    private const float MaxStep = 0.05f;

    // 충전 떨림(캔버스 px)
    private const float ShakeStrength = 2.2f;
    private const float ShakeFrequency = 30f;

    // 펑 직후 튐(배율은 버튼 글자 한가운데 기준)
    private const float BounceStrength = 0.28f;
    private const float BounceDamping = 6f;
    private const float BounceFrequency = 20f;

    private const int GatherCount = 14;
    private const float GatherLife = 0.32f;
    private const int BurstCount = 30;
    private const float BurstDrag = 4f;
    private const float RingSeconds = 0.28f;
    private const float RingRadius = 15f;

    private struct Spark
    {
        public Vector2 from;
        public Vector2 velocity;
        public float delay;
        public float life;
        public Color32 color;
    }

    //내부 의존성
    private UI_MainMenu menu;
    private UI_MainMenuButton button;
    private Action onRevealed;
    private RectTransform visual;
    private TMP_Text dotText;
    private TMP_Text labelText;
    private HUD_PopupNav_RegionUnlockParticles particles;
    private readonly Spark[] gathers = new Spark[GatherCount];
    private readonly Spark[] bursts = new Spark[BurstCount];
    // 전역 난수를 건드리지 않는다.
    private readonly System.Random random = new System.Random();

    //상태 변수
    private float elapsed;
    private bool bChargeStarted;
    private bool bOpened;
    private Vector2 visualRestPosition;
    private Vector2 dotCenter;
    private float textRight;
    private Color openColorDot;
    private Color openColorText;

    /// <summary>잠긴 버튼에 연출을 건다. 버튼이 풀리는 순간 _onRevealed를 한 번 부른다. 이미 재생 중이면 처음부터 다시 한다.</summary>
    public static void Play(UI_MainMenu _menu, UI_MainMenuButton _button, Action _onRevealed)
    {
        if (null == _button.DotRect || null == _button.TextRect)
        {
            _button.SetLocked(false);
            _onRevealed?.Invoke();
            return;
        }

        if (false == _button.TryGetComponent(out NGPlusUnlockReveal _reveal))
        {
            _reveal = _button.gameObject.AddComponent<NGPlusUnlockReveal>();
            _reveal.Setup(_menu, _button);
        }

        _reveal.onRevealed = _onRevealed;
        _reveal.Restart();
    }

    private void Setup(UI_MainMenu _menu, UI_MainMenuButton _button)
    {
        menu = _menu;
        button = _button;
        visual = _button.DotRect.parent as RectTransform;
        visualRestPosition = visual.anchoredPosition;
        dotText = _button.DotRect.GetComponentInChildren<TMP_Text>();
        labelText = _button.TextRect.GetComponent<TMP_Text>();

        GameObject _overlay = new GameObject("NGPlusUnlockParticles", typeof(RectTransform), typeof(CanvasRenderer));
        _overlay.layer = gameObject.layer;
        RectTransform _rect = (RectTransform)_overlay.transform;
        _rect.SetParent(transform, false);
        // 그래픽 좌표의 원점(왼쪽 위)을 Visual의 원점에 맞춘다.
        _rect.pivot = new Vector2(0f, 1f);
        _rect.sizeDelta = Vector2.zero;
        _rect.anchoredPosition = visualRestPosition;
        particles = _overlay.AddComponent<HUD_PopupNav_RegionUnlockParticles>();
    }

    private void Restart()
    {
        elapsed = 0f;
        bChargeStarted = false;
        bOpened = false;
        RestoreVisual();
        enabled = true;
    }

    private void Update()
    {
        if (true == button.IsDisappearing)
        {
            Finish();
            return;
        }

        // 확인 창·옵션 등이 떠 있는 동안은 풀지 않고 기다렸다가 처음부터 모은다.
        if (false == bOpened && true == menu.IsInputBlocked)
        {
            if (true == bChargeStarted) Restart();
            return;
        }

        elapsed += Mathf.Min(Time.deltaTime, MaxStep);

        float _charge = elapsed - StartDelay;
        if (0f > _charge) return;

        if (false == bChargeStarted) BeginCharge();

        if (_charge < ChargeSeconds)
        {
            DrawCharge(_charge);
            return;
        }

        if (false == bOpened) Open();

        float _time = _charge - ChargeSeconds;
        if (EndSeconds <= _time)
        {
            Finish();
            return;
        }

        DrawOpened(_time);
    }

    private void BeginCharge()
    {
        bChargeStarted = true;
        dotCenter = button.DotRect.anchoredPosition;
        textRight = button.TextRect.anchoredPosition.x + (null != labelText ? labelText.preferredWidth : 0f);

        for (int i = 0; i < GatherCount; i++)
        {
            float _angle = (i + Range(-0.3f, 0.3f)) * Mathf.PI * 2f / GatherCount;
            gathers[i].from = new Vector2(Mathf.Cos(_angle), Mathf.Sin(_angle)) * Range(16f, 28f);
            gathers[i].delay = (ChargeSeconds - GatherLife) * i / (GatherCount - 1);
            gathers[i].life = GatherLife;
        }

        // 도는 순서대로 모이면 소용돌이처럼 보이므로 출발 시각을 섞는다.
        for (int i = GatherCount - 1; i > 0; i--)
        {
            int _j = random.Next(i + 1);
            (gathers[i].delay, gathers[_j].delay) = (gathers[_j].delay, gathers[i].delay);
        }

        Sound.PlayUI(SoundID.NaviUnLockStart);
    }

    private void Open()
    {
        bOpened = true;
        button.SetLocked(false);
        openColorDot = null != dotText ? dotText.color : Color.white;
        openColorText = null != labelText ? labelText.color : Color.white;

        Color _base = openColorText;
        Color _light = Color.Lerp(_base, Color.white, 0.6f);
        Color _deep = new Color(_base.r, _base.g * 0.82f, _base.b * 0.5f, 1f);
        float _left = dotCenter.x - 4f;

        for (int i = 0; i < BurstCount; i++)
        {
            // 글자 띠를 따라 고르게 놓고 위아래로 번갈아 튀게 한다.
            float _ratio = (i + Range(0f, 1f)) / BurstCount;
            float _side = 0 == i % 2 ? 1f : -1f;
            bursts[i].from = new Vector2(Mathf.Lerp(_left, textRight, _ratio), _side * Range(2f, 5f));
            bursts[i].velocity = new Vector2((_ratio - 0.5f) * 90f + Range(-20f, 20f), _side * Range(35f, 95f));
            bursts[i].delay = 0f;
            bursts[i].life = Range(0.4f, 0.85f);
            bursts[i].color = 0 == i % 3 ? _light : (1 == i % 3 ? _base : _deep);
        }

        Sound.PlayUI(SoundID.NaviUnLock);
        Sound.PlayUI(SoundID.NaviUnLockEX);
        onRevealed?.Invoke();
    }

    private void DrawCharge(float _time)
    {
        float _ratio = _time / ChargeSeconds;
        float _power = ShakeStrength * _ratio * _ratio;
        float _phase = _time * ShakeFrequency * Mathf.PI;
        visual.anchoredPosition = visualRestPosition + new Vector2(Mathf.Sin(_phase) * _power, Mathf.Sin(_phase * 1.7f + 1f) * _power * 0.4f);

        particles.Clear();
        for (int i = 0; i < GatherCount; i++)
        {
            float _t = (_time - gathers[i].delay) / gathers[i].life;
            if (0f > _t || 1f <= _t) continue;

            Vector2 _position = dotCenter + gathers[i].from * (1f - _t * _t);
            if (0.35f > _t) AddCell(_position, Color.white);
            else AddPlus(_position, Color.white);
        }
        particles.Commit();
    }

    private void DrawOpened(float _time)
    {
        float _flash = Mathf.Clamp01(_time / FlashSeconds);
        _flash *= _flash;
        if (null != dotText) dotText.color = Color.Lerp(WithAlpha(Color.white, openColorDot.a), openColorDot, _flash);
        if (null != labelText) labelText.color = Color.Lerp(WithAlpha(Color.white, openColorText.a), openColorText, _flash);

        if (_time < BounceSeconds)
        {
            float _wave = BounceStrength * Mathf.Exp(-BounceDamping * _time) * Mathf.Cos(BounceFrequency * _time);
            Vector3 _scale = new Vector3(1f + _wave * 0.5f, 1f + _wave, 1f);
            float _centerX = (dotCenter.x + textRight) * 0.5f;
            visual.localScale = _scale;
            visual.anchoredPosition = visualRestPosition + new Vector2(_centerX * (1f - _scale.x), 0f);
        }
        else
        {
            RestoreVisual();
        }

        particles.Clear();
        if (_time < RingSeconds) AddRing(_time / RingSeconds);

        for (int i = 0; i < BurstCount; i++)
        {
            float _t = _time / bursts[i].life;
            if (1f <= _t) continue;

            Vector2 _position = bursts[i].from + bursts[i].velocity * ((1f - Mathf.Exp(-BurstDrag * _time)) / BurstDrag);
            if (0.3f > _t) AddDiamond(_position, bursts[i].color);
            else if (0.65f > _t) AddPlus(_position, bursts[i].color);
            else AddCell(_position, bursts[i].color);
        }
        particles.Commit();
    }

    // ◆에서 퍼지는 마름모 고리. 퍼질수록 칸이 듬성듬성해지며 사라진다.
    private void AddRing(float _ratio)
    {
        int _radius = Mathf.RoundToInt(Mathf.Lerp(4f, RingRadius, 1f - (1f - _ratio) * (1f - _ratio)));
        int _step = 0.5f > _ratio ? 1 : (0.8f > _ratio ? 2 : 3);
        for (int i = 0; i < _radius; i += _step)
        {
            AddCell(dotCenter + new Vector2(i, _radius - i), Color.white);
            AddCell(dotCenter + new Vector2(_radius - i, -i), Color.white);
            AddCell(dotCenter + new Vector2(-i, i - _radius), Color.white);
            AddCell(dotCenter + new Vector2(i - _radius, i), Color.white);
        }
    }

    private void AddDiamond(Vector2 _position, Color32 _color)
    {
        AddPlus(_position, _color);
        AddRect(_position, 5f, 1f, _color);
        AddRect(_position, 1f, 5f, _color);
        AddRect(_position, 3f, 3f, _color);
    }

    private void AddPlus(Vector2 _position, Color32 _color)
    {
        AddRect(_position, 3f, 1f, _color);
        AddRect(_position, 1f, 3f, _color);
    }

    private void AddCell(Vector2 _position, Color32 _color)
    {
        AddRect(_position, 1f, 1f, _color);
    }

    // 가운데 좌표(위가 +)를 그래픽의 왼쪽 위 좌표(아래가 +)로 바꾼다.
    private void AddRect(Vector2 _center, float _width, float _height, Color32 _color)
    {
        particles.AddRect(_center.x - _width * 0.5f, -_center.y - _height * 0.5f, _width, _height, _color);
    }

    private float Range(float _min, float _max)
    {
        return _min + (float)random.NextDouble() * (_max - _min);
    }

    private static Color WithAlpha(Color _color, float _alpha)
    {
        _color.a = _alpha;
        return _color;
    }

    private void RestoreVisual()
    {
        visual.anchoredPosition = visualRestPosition;
        visual.localScale = Vector3.one;
        particles.Clear();
        particles.Commit();
    }

    // 끝났거나 도중에 끊김. 풀리기 전에 끊기면 해금 표식을 남기지 않아 다음에 메뉴가 뜰 때 다시 재생된다.
    private void Finish()
    {
        RestoreVisual();
        if (true == bOpened) button.SetLocked(false);
        Destroy(particles.gameObject);
        Destroy(this);
    }

    // 버튼이 꺼지면(다른 버튼으로 게임 시작 등) 원래 자세로 돌려놓고 멈춘다. 메뉴가 다시 뜰 때 필요하면 Play가 다시 건다.
    private void OnDisable()
    {
        if (null == visual || null == particles) return;

        RestoreVisual();
        if (true == bOpened) button.SetLocked(false);
        enabled = false;
    }
}
