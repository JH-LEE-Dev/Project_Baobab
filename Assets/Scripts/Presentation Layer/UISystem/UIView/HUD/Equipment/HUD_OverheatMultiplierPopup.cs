using DG.Tweening;
using UnityEngine;

namespace PresentationLayer.UISystem.UIView.HUD.Equipment
{
    /// <summary>
    /// 불씨를 주울 때 캐릭터 머리 위에 잠깐 떠오르는 과열 배율 표시. 과열 게이지(HUD_HeatGauge)의 공격력 · 공격속도 줄과
    /// 같은 아이콘 · 같은 숫자(HUD_HeatNumber, "x1.00")를 월드 캔버스(1px = 1/32 유닛)에 그린다.
    /// EmberItemController가 원정 시작(로딩 중)에 만들어 두고, 불씨를 주울 때마다 Play를 부른다.
    /// 월드 캔버스 중 가장 아래(sortingOrder -1)에 그려, 같은 WorldUI 레이어의 말풍선 · 월드 HUD가 이 위를 덮는다.
    ///
    /// [연출] scaled 시간이라 ESC 일시정지 동안 멈춘다. 위치는 1px 단위로만 움직인다.
    ///   등장   아래에서 살짝 떠오르며 나타난다(투명 → 불투명).
    ///   유지   holdDuration 동안 캐릭터를 따라다닌다. 그 사이 또 주우면 유지 시간을 처음부터 다시 센다.
    ///   퇴장   조금 더 떠오르며 흐려져 사라진다. 사라지는 도중 또 주우면 지금 모습에서 다시 나타난다.
    ///   배율이 바뀐 줄은 게이지와 같은 뽀잉(커졌다 탄성 있게 제자리)을 한다.
    ///   기절 별이 같은 자리(머리 위)에 뜨므로, 기절하면 빠르게 흐려져 사라지고 기절 중에 주운 불씨로는 나타나지 않는다.
    /// 배율 숫자는 한 프레임에 여러 개를 주워도 LateUpdate에서 한 번만 다시 그린다(처음 나타날 때만 그 자리에서 그린다).
    /// </summary>
    public class HUD_OverheatMultiplierPopup : MonoBehaviour
    {
        private const float PixelsPerUnit = 32f;

        private enum EPhase { Hidden, Appear, Hold, Exit }

        // //외부 의존성
        [Header("UI Ref")]
        [Tooltip("월드 캔버스 설정(카메라, 소팅 레이어)을 맡는 컴포넌트")]
        [SerializeField] private WorldCanvasEnabler canvasEnabler;
        [Tooltip("전체 투명도")]
        [SerializeField] private CanvasGroup canvasGroup;
        [Tooltip("떠오름 연출 대상(두 줄의 부모)")]
        [SerializeField] private RectTransform visualRoot;
        [SerializeField] private RectTransform damageRow;
        [SerializeField] private RectTransform speedRow;
        [SerializeField] private HUD_HeatNumber damageNumber;
        [SerializeField] private HUD_HeatNumber speedNumber;

        [Header("Position")]
        [Tooltip("캐릭터 원점에서 표시 기준점(두 줄 가운데)까지의 거리(월드 유닛)")]
        [SerializeField] private Vector2 followOffset = new Vector2(0f, 0.9375f);

        [Header("Appear")]
        [SerializeField] private float appearDuration = 0.2f;
        [Tooltip("등장할 때 이만큼(px) 아래에서 떠오른다")]
        [SerializeField] private float appearRisePixels = 5f;

        [Header("Hold")]
        [SerializeField] private float holdDuration = 1.0f;

        [Header("Exit")]
        [SerializeField] private float exitDuration = 0.45f;
        [Tooltip("사라지는 동안 이만큼(px) 더 떠오른다")]
        [SerializeField] private float exitRisePixels = 6f;
        [Tooltip("기절해서 사라질 때 걸리는 시간(초). 떠오름은 퇴장과 같다")]
        [SerializeField] private float stunHideDuration = 0.15f;

        [Header("Row Pop (과열 게이지와 같은 값)")]
        [SerializeField] private float rowPopScale = 1.2f;
        [SerializeField] private float popDuration = 0.32f;

        // //내부 의존성
        private ICharacter character;
        private Transform target;
        private IOverheatComponent overheatState;

        // //상태 변수
        private bool bInitialized = false;
        private EPhase phase = EPhase.Hidden;
        private float phaseAge = 0f;
        private float alpha = 0f;
        private float riseY = 0f;
        private float fromAlpha = 0f;
        private float fromRiseY = 0f;
        private int shownDamage = -1;
        private int shownSpeed = -1;
        private float damagePopAge = -1f;
        private float speedPopAge = -1f;
        private bool bValuesDirty = false;
        private bool bStunExit = false;
        // 마지막으로 넣은 값(같으면 대입 생략 - 대입은 캔버스 다시 그리기를 일으킨다)
        private float appliedAlpha = -1f;
        private int appliedRisePx = int.MinValue;

        // //퍼블릭 초기화 및 제어 메서드

        public void Initialize()
        {
            if (true == bInitialized)
                return;

            bInitialized = true;

            if (null != canvasEnabler)
                canvasEnabler.Initialize();

            if (null != damageNumber)
                damageNumber.Initialize();
            if (null != speedNumber)
                speedNumber.Initialize();

            HideImmediately();
        }

        /// <summary>
        /// 불씨를 주운 직후(과열을 올린 뒤) 부른다. _character 머리 위에 지금 배율을 띄운다.
        /// 이미 떠 있으면 유지 시간을 다시 세고, 사라지는 중이면 지금 모습에서 다시 나타난다. 기절 중이면 띄우지 않는다.
        /// </summary>
        public void Play(ICharacter _character)
        {
            Initialize();

            Transform _target = null != _character ? _character.GetTransform() : null;

            if (null == _target || true == _character.bStunVisualShown)
                return;

            character = _character;
            target = _target;
            overheatState = _character.overheatState;
            bStunExit = false;

            bool _bWasHidden = EPhase.Hidden == phase;

            if (true == _bWasHidden)
            {
                gameObject.SetActive(true);
                // 처음 나타날 때는 뽀잉 없이 지금 값으로 바로 맞춘다
                shownDamage = -1;
                shownSpeed = -1;
                alpha = 0f;
                riseY = -appearRisePixels;
                RefreshValues(false);
            }
            else
            {
                // 이미 떠 있으면 이번 프레임 마지막(LateUpdate)에 한 번만 다시 그린다
                bValuesDirty = true;
            }

            if (EPhase.Hold == phase)
            {
                phaseAge = 0f;
            }
            else if (EPhase.Appear != phase)
            {
                BeginPhase(EPhase.Appear);
            }

            ApplyVisual();
        }

        /// <summary>원정이 끝나거나 불씨를 치울 때 연출 없이 바로 숨긴다.</summary>
        public void HideImmediately()
        {
            phase = EPhase.Hidden;
            phaseAge = 0f;
            alpha = 0f;
            riseY = 0f;
            damagePopAge = -1f;
            speedPopAge = -1f;
            bValuesDirty = false;
            bStunExit = false;
            character = null;
            target = null;
            overheatState = null;

            if (null != damageRow)
                damageRow.localScale = Vector3.one;
            if (null != speedRow)
                speedRow.localScale = Vector3.one;
            if (null != canvasGroup)
                canvasGroup.alpha = 0f;

            appliedAlpha = 0f;
            appliedRisePx = int.MinValue;

            gameObject.SetActive(false);
        }

        // //일반 비즈니스 로직 및 내부 메서드

        private void BeginPhase(EPhase _phase)
        {
            phase = _phase;
            phaseAge = 0f;
            fromAlpha = alpha;
            fromRiseY = riseY;
        }

        // 지금 배율을 숫자에 넣는다. _bPop이면 바뀐 줄만 뽀잉한다(게이지와 같은 백분율 비교).
        private void RefreshValues(bool _bPop)
        {
            float _damage = null != overheatState ? overheatState.DamageMultiplier : 1f;
            float _speed = null != overheatState ? overheatState.AxeAttackSpeedMultiplier : 1f;
            int _damageHundredths = Mathf.RoundToInt(_damage * 100f);
            int _speedHundredths = Mathf.RoundToInt(_speed * 100f);

            if (true == _bPop && 0 <= shownDamage && _damageHundredths != shownDamage)
                damagePopAge = 0f;
            if (true == _bPop && 0 <= shownSpeed && _speedHundredths != shownSpeed)
                speedPopAge = 0f;

            if (null != damageNumber)
                damageNumber.SetMultiplier(_damageHundredths);
            if (null != speedNumber)
                speedNumber.SetMultiplier(_speedHundredths);

            shownDamage = _damageHundredths;
            shownSpeed = _speedHundredths;
        }

        private void TickPhase(float _dt)
        {
            phaseAge += _dt;

            if (EPhase.Appear == phase)
            {
                float _t = 0f < appearDuration ? Mathf.Clamp01(phaseAge / appearDuration) : 1f;
                alpha = DOVirtual.EasedValue(fromAlpha, 1f, _t, Ease.OutQuad);
                riseY = DOVirtual.EasedValue(fromRiseY, 0f, _t, Ease.OutCubic);

                if (1f <= _t)
                    BeginPhase(EPhase.Hold);
            }
            else if (EPhase.Hold == phase)
            {
                alpha = 1f;
                riseY = 0f;

                if (holdDuration <= phaseAge)
                    BeginPhase(EPhase.Exit);
            }
            else if (EPhase.Exit == phase)
            {
                float _duration = true == bStunExit ? stunHideDuration : exitDuration;
                float _t = 0f < _duration ? Mathf.Clamp01(phaseAge / _duration) : 1f;
                alpha = DOVirtual.EasedValue(fromAlpha, 0f, _t, Ease.InQuad);
                riseY = DOVirtual.EasedValue(fromRiseY, exitRisePixels, _t, Ease.OutQuad);

                if (1f <= _t)
                    HideImmediately();
            }
        }

        // 게이지 PlayPop과 같은 모양: 25% 동안 커지고(OutQuad) 나머지 동안 탄성 있게 제자리로(OutElastic).
        private void TickPop(RectTransform _row, ref float _age, float _dt)
        {
            if (_age < 0f || null == _row)
                return;

            _age += _dt;

            float _up = popDuration * 0.25f;
            float _down = popDuration * 0.75f;
            float _scale;

            if (popDuration <= _age)
            {
                _age = -1f;
                _scale = 1f;
            }
            else if (_age < _up)
            {
                _scale = DOVirtual.EasedValue(1f, rowPopScale, Mathf.Clamp01(_age / _up), Ease.OutQuad);
            }
            else
            {
                _scale = DOVirtual.EasedValue(rowPopScale, 1f, Mathf.Clamp01((_age - _up) / _down), Ease.OutElastic);
            }

            _row.localScale = new Vector3(_scale, _scale, 1f);
        }

        // 캐릭터 머리 위 1px 격자에 놓고, 떠오름도 1px 단위로만 움직인다.
        private void ApplyVisual()
        {
            if (null != canvasGroup && alpha != appliedAlpha)
            {
                appliedAlpha = alpha;
                canvasGroup.alpha = alpha;
            }

            int _risePx = Mathf.RoundToInt(riseY);

            if (null != visualRoot && _risePx != appliedRisePx)
            {
                appliedRisePx = _risePx;
                visualRoot.anchoredPosition = new Vector2(0f, _risePx);
            }

            if (null == target)
                return;

            Vector3 _pos = target.position;
            float _x = Mathf.Round((_pos.x + followOffset.x) * PixelsPerUnit) / PixelsPerUnit;
            float _y = Mathf.Round((_pos.y + followOffset.y) * PixelsPerUnit) / PixelsPerUnit;
            Vector3 _current = transform.position;

            if (_current.x != _x || _current.y != _y)
                transform.position = new Vector3(_x, _y, _current.z);
        }

        // //유니티 라이프사이클 이벤트 함수

        // 캐릭터가 이번 프레임 움직인 뒤에 따라간다.
        private void LateUpdate()
        {
            Tick(Time.deltaTime);
        }

        private void Tick(float _dt)
        {
            if (EPhase.Hidden == phase)
                return;

            // 캐릭터가 사라졌으면(씬 전환 등) 함께 숨는다.
            if (null == target)
            {
                HideImmediately();
                return;
            }

            // 기절 별이 머리 위에 뜨면 빠르게 흐려져 비켜 준다(사라지는 중이면 그대로 둔다).
            if (false == bStunExit && EPhase.Exit != phase && null != character && true == character.bStunVisualShown)
            {
                bStunExit = true;
                BeginPhase(EPhase.Exit);
            }

            TickPhase(_dt);

            if (EPhase.Hidden == phase)
                return;

            if (true == bValuesDirty)
            {
                bValuesDirty = false;
                RefreshValues(true);
            }

            TickPop(damageRow, ref damagePopAge, _dt);
            TickPop(speedRow, ref speedPopAge, _dt);
            ApplyVisual();
        }
    }
}
