using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 로그라이크 카드 한 장의 그림. 기획서 v2.4 "카드 선택 화면 구성"의 카드 본체 - 프레임 안에 카드 이미지, 하단 중앙에 레벨 표기만 둔다.
/// 카드 본체에는 텍스트를 넣지 않는다(이름·설명은 카드 아래 설명 패널이 맡는다).
///
/// [픽셀 규칙 - 기획서 10장 픽셀 UI 규칙]
///   - 스케일은 항상 1(뒤집힘 연출 중 일시적으로 폭만 줄어드는 것은 허용). 크기는 스프라이트 원본 픽셀 그대로(sizeDelta = sprite.rect.size), 위치는 정수 픽셀.
///   - 호버는 크기가 아니라 Visual을 위로 HoverLiftPixels(6px) 올린다. 마우스를 받는 HitBox는 올라간 범위까지 덮고 움직이지 않는다.
///     움직이는 그림(Visual 아래)은 raycastTarget을 끈다 - 그림이 올라가며 판정이 풀렸다 걸렸다 하는 떨림이 없다.
///   - 뒤집힘은 3D 회전이 아니라 FlipRoot의 폭을 정수 픽셀 단계로 줄였다 늘리는 방식이다(SetFlipWidth). 폭은 짝수 픽셀만 쓴다 - 가운데 기준이라 홀수 폭은 가장자리가 반 픽셀에 걸린다.
///
/// [호버 연출] 마우스 호버와 패드 선택이 같은 경로(SetHovered)를 쓴다. 모두 unscaled 시간이고 트윈 라이브러리 없이 이 클래스 Update에서 계산한다(호출당 힙 할당 없음).
///   들어올림  Visual 높이를 스프링으로 움직인다. 올라갈 때는 목표를 살짝 지나쳤다 돌아오는 탄성(약 7px → 6px), 내려갈 때와 눌릴 때는 지나침 없이 부드럽게.
///             값은 부동소수로 계산하고 화면에는 반올림한 정수 픽셀만 보낸다.
///   누름      마우스를 누르는 동안(SetPressed) 또는 패드 제출 순간(PlayPressPulse) PressDepthPixels만큼 눌린다. 떼면 탄성으로 돌아온다.
///   밝기 대비 SetDimmed(true)면 어두워진다. 화면은 호버한 카드를 뺀 나머지 카드를 어둡게 해 어느 카드가 선택 중인지 밝기로도 보이게 한다.
///   그림자    카드 밑 납작한 그림자는 카드가 올라가면 연해지고 ShadowDropPixels만큼 내려가 떠 있는 느낌을 준다.
///   시차      올라갈 때 아이콘이 프레임보다 IconParallaxPixels만큼 더 떠서 깊이를 준다.
///   반짝      PlayFlash는 프레임 모양 그대로 짧게 하얗게 번쩍인다(선택하는 순간, 뒤집혀 앞면이 드러나는 순간은 더 약하게).
///   말랑      카드 그림(FlipRoot, 피벗 아래 가운데)이 찌그러짐(가로로 퍼지며 납작) · 늘어남(세로로 길쭉) · 기울기를 감쇠가 약한 스프링으로 출렁인다(본편 HUD · 툴팁의 쫀쫀한 연출과 맞춤).
///             호버하면 길쭉하게 솟으며 좌우로 번갈아 기우뚱, 호버를 떼면 살짝 납작, 누르는 동안 납작하게 눌렸다가 떼면 튀어 오르고,
///             패드 제출 · 착지 · 선택(PlayPop)은 순간 찌그러짐을 준다. 멈추면 정확히 배율 1 · 각도 0으로 돌아온다(쉬는 그림은 원본 픽셀 그대로).
///             희귀 등장 연출처럼 카드 사각형을 따라 그리는 연출이 도는 동안에는 슬롯이 SetJellyLocked(true)로 출렁임을 끈다(빛이 카드 테두리에서 어긋나지 않게).
///
/// [뒤집힘 연출] 슬롯이 시간에 맞춰 SetFlipWidth(폭)·SetFlipLift(뜀)를 호출하고, 카드는 그에 맞춰 보이는 것을 정한다.
///   옆면     폭이 EdgeLineMaxWidth 이하로 얇아지면 카드 두께(4px)가 앞면 테두리 색(어두운 갈색 - 밝은 갈색 - 밝은 갈색 - 어두운 갈색)으로 보인다.
///            흰 선이 아니라 카드의 두께처럼 보이게 하려는 것이다. 위아래 끝은 프레임의 가장 밝은 하이라이트색.
///   그림자   떠 있는 높이에 따라 연해지고 좁아진다(호버와 뒤집힘이 같은 규칙).
///   착지     PlayLandingDust는 UI_RoguelikePixelFx로 먼지 알갱이·금빛 반짝을 낸다.
///
/// [아이콘] RoguelikeCardViewData.icon(= CardDefinitionSO.icon)을 그대로 쓴다. 특성 트리와 같은 스프라이트를 카드 에셋의 icon에 넣으면 된다.
/// [레벨] levelAfterPurchase를 I~VI로 그리고, maxLevel에 닿은 레벨은 MAX로 그린다(액티브 7레벨 = I~VI, MAX / 공통 패시브 5레벨 = I~IV, MAX).
///   루비(계약)·프리즘은 레벨이 없어 숨기고, 루비는 rubyBadgeSprite(±)가 있으면 그것을 그린다.
///   VI·MAX 이미지는 슬롯에 연결되어 있고, maxLevelSprite가 비어 있을 때만 MAX를 V로 대신 그리며, 레벨 이미지가 비어 있으면 레벨 표기를 숨긴다.
///   레벨 표기가 없는 카드(프리즘, rubyBadgeSprite가 빈 루비)는 레벨 홈이 없는 프레임(noLevelFrameSprite / noLevelGradeFrameSprite)을 쓴다.
/// [희귀 등급] 프레임 자체의 색을 등급 팔레트로 바꿔 그린다(셰이더 UI/CardGradeFrame, 팔레트 스왑). 프레임을 덮는 층이 아니다.
///   GradeFrame  프레임 스프라이트 복사본(Card_FrameFull)을 같은 자리에 그리는 층. 프레임의 5톤(안쪽 그림자·몸통·링 둘·하이라이트)을 등급 5톤으로 치환해
///               손으로 그린 명암·모서리가 그대로 남는다. 희귀 카드에서는 원래 프레임 이미지를 끄고 이 층이 대신 보인다. 일반 카드는 원래 프레임 그대로.
///   등급 대응   에메랄드(MAX가 되는 카드) = 실버, 프리즘(조합) = 어두운 보랏빛 + 무지개 링, 루비(계약) = 붉은색.
///   움직임      옅은 해칭·링 맥동·단계식 광택 띠·모서리 반짝(셰이더가 시간으로 그린다).
///   이펙트      UI_RoguelikeCardAura가 등급별 . + x 입자(별가루·불씨·모서리 글린트)를 그린다. 호버로 늘어난다.
///   공개        PlayGradeReveal은 앞면이 드러나는 순간 대각 광택 띠가 왼쪽 위에서 오른쪽 아래로 지나가며 일반 프레임이 레어로 바뀌게 한다(0.5초, 와이프). 띠 위에서 입자가 흩날린다.
///               Image.color의 R 채널 = 공개 진행도(1이면 완전히 레어), G 채널 = 밝기(어두워짐). 공개가 끝나기 전에는 원래 프레임을 켜 둔다(아직 안 지나간 자리가 보여야 한다).
/// [뒷면] SetFaceDown(true)면 프레임 자리에 정식 뒷면 그림(backSprite = Card_Back.png)을 틴트 없이 그린다. backSprite가 비어 있을 때만 기본 프레임을 어둡게(BackTint) 해서 대신 쓴다. 뒷면에서는 등급 층이 보이지 않는다.
/// [오로라] 시드 = 카드마다 SetCard 때 무작위(정점 색 B), 시간 = 멈추지 않는 시간(_CardAuroraTime 전역).
/// </summary>
public class UI_RoguelikeCard : MonoBehaviour
{
    public const int HoverLiftPixels = 6;
    /// <summary>
    /// 호버할 때 카드 그림 위끝이 칸(50x81) 위끝보다 가장 높이 올라가는 거리(px). 들림 스프링(넘침 포함) + 말랑 늘어남 + 기울기의 최대치를
    /// 이 클래스의 스프링 수치로 계산한 값(약 12.1px)을 올림했다. 카드를 격자로 늘어놓는 화면은 위쪽 여유 · 줄 간격을 이 값 이상으로 둔다(잘림 · 윗줄과 겹침 방지).
    /// 스프링 · 출렁임 수치를 바꾸면 다시 계산할 것.
    /// </summary>
    public const int HoverReachPixels = 13;
    // maxLevelSprite가 비어 있을 때만 MAX 표기 대신 쓰는 안전 대체 레벨(V)
    private const int FallbackMaxBadgeLevel = 5;

    // 들어올림 스프링. 각진동수 30(약 0.12초에 정점), 올라갈 때 감쇠비 0.45(약 20% 지나침), 내려갈 때·눌릴 때 1.0(지나침 없음).
    private const float SpringOmega = 30f;
    private const float RiseDamping = 0.45f;
    private const float FallDamping = 1f;
    private const float SimStep = 1f / 120f;
    private const float MaxFrameSeconds = 1f / 20f;
    private const float RestEpsilon = 0.02f;

    // 말랑 스프링. 찌그러짐 q(+ = 가로로 퍼지며 납작, - = 세로로 길쭉): 배율 (1 + q, 1 - q). 기울기는 도(+ = 반시계).
    // 감쇠비를 낮게 둬서 두세 번 출렁이다 멈춘다(약 0.4초).
    private const float JellyOmega = 26f;
    private const float JellyDamping = 0.3f;
    private const float TiltOmega = 20f;
    private const float TiltDamping = 0.32f;
    // 순간 출렁임은 첫 정점 크기(배율 · 도)로 적고, 속도로 바꿀 때 감쇠로 줄어드는 몫(약 0.67배)을 되돌려 곱한다(KickToVelocity).
    private const float KickPeakCompensation = 1.5f;
    private const float JellyPressSquash = 0.1f;
    private const float JellyHoverKick = -0.09f;
    private const float JellyUnhoverKick = 0.04f;
    private const float JellyPulseKick = 0.09f;
    private const float JellyLandingKick = 0.07f;
    private const float JellyPopKick = 0.14f;
    private const float TiltHoverKick = 4.5f;
    private const float JellyMaxAmount = 0.22f;
    private const float JellyRestEpsilon = 0.002f;
    private const float TiltRestEpsilon = 0.05f;

    private const int PressDepthPixels = 2;
    private const float PressPulseSeconds = 0.08f;
    private const int IconParallaxPixels = 1;
    private const int ShadowDropPixels = 2;
    private const float ShadowRestAlpha = 0.35f;
    private const float ShadowLiftedAlpha = 0.15f;
    private const float DimBrightness = 0.82f;
    private const float GradeRevealSeconds = 0.5f;
    private const float TintSeconds = 0.12f;
    private const float FlashRiseSeconds = 0.03f;
    private const float FlashSeconds = 0.1f;
    private const float FlashPeakAlpha = 0.7f;
    private const int EdgeLineMaxWidth = 10;
    private const int EdgeLineSolidWidth = 6;
    private const int ShadowShrinkPixels = 6;
    // 그림자 스프라이트(Card_Shadow 40x6)는 그림 5행 위에 투명 1행이 붙어 있다. 그림 가운데를 구할 때 이 행은 뺀다.
    private const int ShadowPadRows = 1;

    private static readonly Color BackTint = new Color(0.55f, 0.55f, 0.55f, 1f);
    // 오로라 시간 전역값(_CardAuroraTime = Time.unscaledTime). 카드가 여러 장이어도 프레임당 한 번만 넣는다.
    private static readonly int CardAuroraTimeId = Shader.PropertyToID("_CardAuroraTime");

    //내부 의존성 (프리팹에서 연결)
    [SerializeField] private RectTransform visual;
    [SerializeField] private RectTransform flipRoot;
    [SerializeField] private Image frameImage;
    [SerializeField] private Image profileImage;
    [SerializeField] private Image iconImage;
    [SerializeField] private Image levelImage;
    [SerializeField] private Image shadowImage;
    [SerializeField] private Image flashImage;
    [SerializeField] private Image edgeLineImage;
    [SerializeField] private UI_RoguelikePixelFx pixelFx;
    [SerializeField] private Image gradeFrameImage;
    [SerializeField] private UI_RoguelikeCardAura aura;

    [Header("에셋")]
    [Tooltip("레벨 1~6(I~VI) 표기. 인덱스 0이 레벨 1. 비어 있는 칸은 그 레벨의 표기를 숨긴다.")]
    [SerializeField] private Sprite[] levelSprites = new Sprite[6];
    [Tooltip("MAX 표기. 비어 있으면 V 이미지로 대신한다.")]
    [SerializeField] private Sprite maxLevelSprite;
    [Tooltip("루비 카드의 ± 표기. 비어 있으면 루비는 레벨 표기를 숨긴다.")]
    [SerializeField] private Sprite rubyBadgeSprite;
    [Tooltip("희귀 등급의 프레임 팔레트 스왑 머티리얼. 순서: 에메랄드(실버), 프리즘, 루비. 비어 있는 칸은 그 등급의 층을 끈다.")]
    [SerializeField] private Material[] gradeFrameMaterials = new Material[3];
    [Tooltip("정식 뒷면 스프라이트(Card_Back.png). 비어 있으면 기본 프레임을 어둡게 해서 뒷면으로 쓴다.")]
    [SerializeField] private Sprite backSprite;
    [Tooltip("레벨 표기가 없는 카드(프리즘·루비)의 기본 프레임(64x96, 레벨 홈 없음). 비어 있으면 기본 프레임을 쓴다.")]
    [SerializeField] private Sprite noLevelFrameSprite;
    [Tooltip("레벨 표기가 없는 카드의 등급 층 프레임(50x82, Card_FrameFull_NoSlot). 비어 있으면 기본 등급 층 그림을 쓴다.")]
    [SerializeField] private Sprite noLevelGradeFrameSprite;
    [Tooltip("일반 앞면 프레임용 오로라 머티리얼(UI_CardFrame_Normal). 비어 있으면 머티리얼 없이 그린다.")]
    [SerializeField] private Material normalFrameMaterial;

    [Header("배치 (프레임 왼쪽 아래 기준 정수 픽셀)")]
    [SerializeField] private Vector2Int iconCenter = new Vector2Int(25, 54);
    [SerializeField] private Vector2Int levelCenter = new Vector2Int(25, 20);

    //상태 변수
    private Sprite defaultFrameSprite;
    // 프리팹의 GradeFrame 스프라이트(홈 있는 기본 등급 층 그림). 처음 한 번 읽어 둔다.
    private Sprite defaultGradeFrameSprite;
    private int gradeIndex = -1;
    private float gradeRevealTime = -1f;
    private float gradeRevealProgress = 1f;
    private bool bHovered;
    private bool bPressed;
    private bool bFaceDown;
    private bool bIconVisible;
    private bool bLevelVisible;
    private int shakeOffsetX;
    // 희귀 등장 연출이 flashImage를 등급색 실루엣(덮기 머티리얼)으로 쓰는 중
    private bool bSilhouette;
    // 빛기둥 소환이 치기 전까지 카드 그림 · 그림자를 숨기는 중
    private bool bSummonHidden;

    private float liftPosition;
    private float liftVelocity;
    // 말랑 스프링 상태. flipScaleX = 뒤집힘이 정한 가로 배율(찌그러짐과 곱해 FlipRoot에 넣는다).
    private float jelly;
    private float jellyVelocity;
    private float tilt;
    private float tiltVelocity;
    private float flipScaleX = 1f;
    // 호버할 때마다 기우는 방향을 번갈아 바꾼다.
    private bool bTiltLeft;
    // true면 출렁임을 받지 않고 배율 1 · 각도 0을 유지한다(SetJellyLocked).
    private bool bJellyLocked;
    private float simAccumulator;
    private float pressPulseRemaining;
    private float dimAmount;
    private bool bDimTarget;
    private float flashTime = -1f;
    private float flashPeak = FlashPeakAlpha;
    private int flipLift;
    private float shadowBaseWidth;
    private bool bMotionActive;
    private Vector2 iconBasePosition;
    private Vector2 shadowBasePosition;
    private bool bShadowBaseCaptured;
    // 기본 프레임 그림(64x96 캔버스째)의 칸. 뒷면처럼 카드 그림 크기인 그림으로 바꿀 때는 (0, 0)에 그 크기로 놓고, 기본 프레임으로 돌아오면 이 칸으로 되돌린다.
    private Vector2 frameBasePosition;
    private Vector2 frameBaseSize;
    private bool bFrameBaseCaptured;
    private Color tint = Color.white;
    // 오로라 무늬 시드(0~1, 1/255 단위). SetCard 때 새로 뽑아 프레임 이미지 색의 B 채널로 셰이더에 넘긴다.
    private float auroraSeed;
    // 오로라 시간 전역값을 마지막으로 넣은 프레임(모든 카드가 공유)
    private static int auroraTimeFrame = -1;

    public bool IsHovered => bHovered;

    /// <summary>희귀 등급 칸(0 에메랄드 · 1 프리즘 · 2 루비). 일반 카드이거나 등급 머티리얼이 비어 있으면 -1.</summary>
    public int GradeIndex => gradeIndex;

    /// <summary>뒤집힘 연출이 정한 현재 폭(픽셀)과 뜀(픽셀, 음수면 눌림). 희귀 등장 연출이 카드 모양을 따라가는 데 쓴다.</summary>
    public int FlipWidthPixels => null != flipRoot ? Mathf.RoundToInt(flipScaleX * flipRoot.rect.width) : 0;
    public int FlipLiftPixels => flipLift;

    /// <summary>카드 그림이 화면에서 실제로 놓인 자리(x = 떨림, y = 뜀 + 호버 높이, 정수 픽셀).</summary>
    public Vector2 VisualOffset => null != visual ? visual.anchoredPosition : Vector2.zero;

    /// <summary>카드 그림 영역(호버로 올라가는 부분). 커서 박스가 이 위치를 따라간다.</summary>
    public RectTransform VisualRect => visual;

    public void SetData(in RoguelikeCardViewData _data)
    {
        SetCard(_data.icon, _data.kind, _data.displayGrade, _data.levelAfterPurchase, _data.maxLevel, _data.bRuby);
    }

    public void SetCard(Sprite _icon, ECardKind _kind, ECardDisplayGrade _grade, int _level, int _maxLevel, bool _bRuby)
    {
        auroraSeed = Mathf.Round(UnityEngine.Random.value * 255f) / 255f;
        ApplyFrame(_grade);
        ApplyIcon(_icon);
        ApplyLevel(_kind, _level, _maxLevel, _bRuby);
        ApplyFace();
        ApplyVisualPosition();
    }

    /// <summary>호버(마우스·커서 박스 공통). 그림만 정수 픽셀 위로 올리고 판정은 그대로다.</summary>
    public void SetHovered(bool _bHovered)
    {
        if (_bHovered != bHovered && false == bFaceDown && false == bSummonHidden)
        {
            if (true == _bHovered)
            {
                // 길쭉하게 솟으며 기우뚱(방향은 호버마다 번갈아).
                KickJelly(JellyHoverKick);
                bTiltLeft = false == bTiltLeft;
                if (false == bJellyLocked) tiltVelocity += (true == bTiltLeft ? TiltHoverKick : -TiltHoverKick) * TiltOmega * KickPeakCompensation;
            }
            else
            {
                KickJelly(JellyUnhoverKick);
            }
        }

        bHovered = _bHovered;
        bMotionActive = true;

        if (null != aura) aura.SetIntensity(_bHovered ? 1f : 0f);
    }

    /// <summary>마우스를 누르고 있는 동안 true. 눌린 만큼 카드가 내려간다.</summary>
    public void SetPressed(bool _bPressed)
    {
        bPressed = _bPressed;
        bMotionActive = true;
    }

    /// <summary>패드 제출처럼 누름과 뗌이 한 번에 오는 입력용. 짧게 눌렸다가 탄성으로 돌아온다.</summary>
    public void PlayPressPulse()
    {
        pressPulseRemaining = PressPulseSeconds;
        KickJelly(JellyPulseKick);
        bMotionActive = true;
    }

    /// <summary>선택하는 순간의 쫀득한 찌그러짐(납작 → 길쭉 → 출렁). 반짝(PlayFlash)과 함께 부른다.</summary>
    public void PlayPop()
    {
        KickJelly(JellyPopKick);
        bMotionActive = true;
    }

    /// <summary>
    /// true면 말랑 출렁임(찌그러짐 · 기울기)을 즉시 멈추고 배율 1 · 각도 0으로 고정한다. 호버 · 누름 · 착지 · 선택의 출렁임도 받지 않는다(들림 · 눌림 높이는 그대로).
    /// 희귀 등장 연출(UI_RoguelikeRareRevealFx)이 카드 사각형 모양의 빛(테두리 빛 · 충격파 · 테두리를 도는 빛)을 그리는 동안 슬롯이 켠다. ResetMotion이 푼다.
    /// </summary>
    public void SetJellyLocked(bool _bLocked)
    {
        if (_bLocked == bJellyLocked) return;

        bJellyLocked = _bLocked;
        if (true == _bLocked)
        {
            jelly = 0f;
            jellyVelocity = 0f;
            tilt = 0f;
            tiltVelocity = 0f;
            ApplyFlipTransform();
        }

        bMotionActive = true;
    }

    private void KickJelly(float _peak)
    {
        if (true == bJellyLocked) return;

        jellyVelocity += _peak * JellyOmega * KickPeakCompensation;
    }

    /// <summary>찌그러짐이 향하는 값: 누르는 동안 납작(JellyPressSquash), 아니면 0. 출렁임을 막은 동안은 0.</summary>
    private float JellyTarget => false == bJellyLocked && (bPressed || 0f < pressPulseRemaining) ? JellyPressSquash : 0f;

    /// <summary>true면 어두워진다(다른 카드가 선택 중일 때). 밝기 대비로 선택 중인 카드를 구분한다.</summary>
    public void SetDimmed(bool _bDimmed)
    {
        bDimTarget = _bDimmed;
        bMotionActive = true;
    }

    /// <summary>프레임 모양 그대로 짧게 하얗게 번쩍인다. 선택하는 순간은 기본 세기, 뒤집혀 앞면이 드러나는 순간은 더 약하게 부른다.</summary>
    public void PlayFlash(float _peakAlpha = FlashPeakAlpha)
    {
        if (null == flashImage) return;

        if (true == bSilhouette) ReleaseSilhouette();

        flashPeak = _peakAlpha;
        flashTime = 0f;
        ApplyFrameRect(flashImage, frameImage.sprite);
        flashImage.sprite = frameImage.sprite;
        flashImage.enabled = true;
        bMotionActive = true;
    }

    /// <summary>
    /// 희귀 등급 공개: 대각 광택 띠가 지나가며 일반 프레임이 레어로 바뀐다. 앞면이 드러나는 순간에 부른다. 일반 카드·뒷면에서는 아무 일도 없다.
    /// </summary>
    public void PlayGradeReveal()
    {
        PlayGradeReveal(false);
    }

    /// <summary>
    /// _bInstant가 true면 와이프 없이 곧바로 레어 프레임으로 바꾼다(진행도 1, 오라 버스트·띠 스파크 없음). 희귀 등장 연출이 흰 실루엣으로 가린 채 부른다.
    /// </summary>
    public void PlayGradeReveal(bool _bInstant)
    {
        if (gradeIndex < 0 || bFaceDown) return;

        if (true == _bInstant)
        {
            gradeRevealTime = -1f;
            gradeRevealProgress = 1f;
            if (null != aura) aura.SetRevealedImmediate();
            ApplyGradeLayers();
            return;
        }

        gradeRevealTime = 0f;
        gradeRevealProgress = 0f;
        ApplyGradeLayers();
        bMotionActive = true;
    }

    /// <summary>
    /// 카드 위에 한 색(알파 포함)을 프레임 모양 그대로 덮는다. 희귀 등장 연출의 두근·공개 실루엣용이며 flashImage를 _material(덮기 머티리얼)로 바꿔 쓴다.
    /// 알파가 0이면 끄고 flashImage를 되돌린다. 켜져 있는 동안 반짝 애니메이션(PlayFlash)의 색 갱신은 멈춘다.
    /// </summary>
    public void SetSilhouette(Color _color, Material _material)
    {
        if (null == flashImage) return;

        if (0f >= _color.a)
        {
            if (true == bSilhouette) ReleaseSilhouette();
            return;
        }

        if (false == bSilhouette)
        {
            bSilhouette = true;
            flashImage.material = _material;
            ApplyFrameRect(flashImage, frameImage.sprite);
            flashImage.sprite = frameImage.sprite;
        }

        flashImage.color = _color;
        flashImage.enabled = true;
    }

    private void ReleaseSilhouette()
    {
        bSilhouette = false;
        flashImage.material = null;
        flashImage.enabled = 0f <= flashTime;
    }

    /// <summary>호버·누름·밝기·반짝을 모두 처음 상태로 즉시 되돌린다(카드를 새로 채울 때, 꺼질 때).</summary>
    public void ResetMotion()
    {
        bHovered = false;
        bPressed = false;
        bDimTarget = false;
        pressPulseRemaining = 0f;
        liftPosition = 0f;
        liftVelocity = 0f;
        jelly = 0f;
        jellyVelocity = 0f;
        tilt = 0f;
        tiltVelocity = 0f;
        bJellyLocked = false;
        simAccumulator = 0f;
        dimAmount = 0f;
        flashTime = -1f;
        flipLift = 0;
        gradeRevealTime = -1f;
        gradeRevealProgress = 1f;
        bMotionActive = false;
        bSilhouette = false;
        if (null != flashImage) flashImage.material = null;

        if (null != aura) aura.Clear();

        if (null != flashImage) flashImage.enabled = false;
        if (null != edgeLineImage) edgeLineImage.enabled = false;
        if (null != pixelFx) pixelFx.Clear();
        if (null != shadowImage) shadowImage.enabled = true;

        tint = Color.white;
        ApplyFlipTransform();
        ApplyFace();
        ApplyVisualPosition();
    }

    /// <summary>거절 반응용 좌우 흔들림(정수 픽셀). 0이면 제자리.</summary>
    public void SetShakeOffset(int _offsetX)
    {
        shakeOffsetX = _offsetX;
        ApplyVisualPosition();
    }

    /// <summary>뒷면(true)이면 뒷면 그림(backSprite, 비어 있으면 어둡게 한 기본 프레임)을 보이고 프로필·아이콘·레벨은 숨긴다.</summary>
    public void SetFaceDown(bool _bFaceDown)
    {
        bFaceDown = _bFaceDown;
        ApplyFace();
    }

    /// <summary>뒤집힘 연출용 폭(픽셀). 프레임 폭이면 정상, 0이면 안 보인다. 짝수 픽셀만 쓰는 것이 호출 쪽 규칙이다.</summary>
    public void SetFlipWidth(int _width)
    {
        if (null == flipRoot) return;

        float frameWidth = flipRoot.rect.width;
        flipScaleX = 0f < frameWidth ? Mathf.Max(0f, _width / frameWidth) : 1f;
        ApplyFlipTransform();

        if (null == edgeLineImage) return;

        bool bEdge = _width < frameWidth && _width <= EdgeLineMaxWidth;
        edgeLineImage.enabled = bEdge;
        if (bEdge) edgeLineImage.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - (_width - EdgeLineSolidWidth) / (float)(EdgeLineMaxWidth - EdgeLineSolidWidth)));
    }

    /// <summary>뒤집힘 연출의 뜀(정수 픽셀, 음수면 눌림). 호버 높이에 더해져 그림과 그림자에 반영된다.</summary>
    public void SetFlipLift(int _pixels)
    {
        flipLift = _pixels;
        ApplyVisualPosition();
    }

    /// <summary>
    /// 빛기둥 소환 연출용. true면 카드 그림(Visual)과 밑 그림자를 숨기고, false면 되돌린다. 판정(HitBox)과 슬롯의 canvasGroup은 건드리지 않는다.
    /// 숨기는 동안에도 호버 · 뒤집힘 상태 계산은 그대로 진행된다.
    /// </summary>
    public void SetSummonHidden(bool _bHidden)
    {
        if (_bHidden == bSummonHidden) return;

        bSummonHidden = _bHidden;
        if (null != visual) visual.gameObject.SetActive(false == _bHidden);
        if (null != shadowImage) shadowImage.enabled = false == _bHidden;
    }

    /// <summary>카드 밑 그림자를 켜고 끈다(레어 카드를 아크릴 케이스에 끼울 때는 케이스 받침 위에 그림자가 얹히지 않게 끈다). ResetMotion이 다시 켠다.</summary>
    public void SetShadowVisible(bool _bVisible)
    {
        if (null != shadowImage) shadowImage.enabled = _bVisible;
    }

    /// <summary>착지 순간 그림자 자리에서 먼지·지면 링·금빛 반짝이 퍼진다.</summary>
    public void PlayLandingDust()
    {
        // 착지의 쫀득한 납작(먼지가 없어도 출렁인다).
        KickJelly(JellyLandingKick);
        bMotionActive = true;

        if (null == pixelFx || null == shadowImage) return;

        RectTransform shadowRect = shadowImage.rectTransform;
        pixelFx.EmitLanding(FrameWidth * 0.5f, shadowBasePosition.y + (shadowRect.sizeDelta.y - ShadowPadRows) * 0.5f);
    }

    /// <summary>프레임 폭(픽셀). 뒤집힘 폭 계산용.</summary>
    public int FrameWidth => null != flipRoot ? Mathf.RoundToInt(flipRoot.rect.width) : 0;

    // // 움직임

    /// <summary>dt초만큼 스프링·밝기·반짝을 진행한다. 아직 움직이는 것이 남았으면 true.</summary>
    private bool StepMotion(float _dt)
    {
        bool bActive = false;

        if (0f < pressPulseRemaining) pressPulseRemaining = Mathf.Max(0f, pressPulseRemaining - _dt);

        float target = (bHovered ? HoverLiftPixels : 0f) - (bPressed || 0f < pressPulseRemaining ? PressDepthPixels : 0f);

        simAccumulator += _dt;
        while (SimStep <= simAccumulator)
        {
            simAccumulator -= SimStep;
            IntegrateSpring(target);
            IntegrateJelly();
        }

        if (Mathf.Abs(target - liftPosition) < RestEpsilon && Mathf.Abs(liftVelocity) < RestEpsilon)
        {
            liftPosition = target;
            liftVelocity = 0f;
        }
        else
        {
            bActive = true;
        }

        float jellyTarget = JellyTarget;
        if (Mathf.Abs(jellyTarget - jelly) < JellyRestEpsilon && Mathf.Abs(jellyVelocity) < JellyRestEpsilon * JellyOmega
            && Mathf.Abs(tilt) < TiltRestEpsilon && Mathf.Abs(tiltVelocity) < TiltRestEpsilon * TiltOmega)
        {
            // 멈추면 정확한 값으로 맞춘다(쉬는 그림은 배율 1 · 각도 0 - 원본 픽셀 그대로).
            jelly = jellyTarget;
            jellyVelocity = 0f;
            tilt = 0f;
            tiltVelocity = 0f;
        }
        else
        {
            bActive = true;
        }

        ApplyFlipTransform();

        float dimTarget = bDimTarget ? 1f : 0f;
        if (dimAmount != dimTarget)
        {
            dimAmount = Mathf.MoveTowards(dimAmount, dimTarget, _dt / TintSeconds);
            float brightness = Mathf.Lerp(1f, DimBrightness, dimAmount);
            tint = new Color(brightness, brightness, brightness, 1f);
            ApplyFace();
            bActive = true;
        }

        if (0f <= gradeRevealTime)
        {
            gradeRevealTime += _dt;
            if (GradeRevealSeconds <= gradeRevealTime)
            {
                gradeRevealTime = -1f;
                gradeRevealProgress = 1f;
            }
            else
            {
                gradeRevealProgress = gradeRevealTime / GradeRevealSeconds;
                bActive = true;
            }

            ApplyGradeLayers();
        }

        if (0f <= flashTime)
        {
            flashTime += _dt;
            if (FlashSeconds <= flashTime)
            {
                flashTime = -1f;
                if (false == bSilhouette) flashImage.enabled = false;
            }
            else
            {
                float alpha = flashTime < FlashRiseSeconds ? flashTime / FlashRiseSeconds : 1f - (flashTime - FlashRiseSeconds) / (FlashSeconds - FlashRiseSeconds);
                if (false == bSilhouette) flashImage.color = new Color(1f, 1f, 1f, flashPeak * Mathf.Clamp01(alpha));
                bActive = true;
            }
        }

        ApplyVisualPosition();
        return bActive;
    }

    private void IntegrateSpring(float _target)
    {
        float damping = _target > liftPosition ? RiseDamping : FallDamping;
        float acceleration = SpringOmega * SpringOmega * (_target - liftPosition) - 2f * damping * SpringOmega * liftVelocity;
        liftVelocity += acceleration * SimStep;
        liftPosition += liftVelocity * SimStep;
    }

    /// <summary>말랑 스프링 한 단계. 찌그러짐은 누르는 동안 납작(JellyPressSquash)을, 기울기는 0을 향한다.</summary>
    private void IntegrateJelly()
    {
        float jellyTarget = JellyTarget;
        jellyVelocity += (JellyOmega * JellyOmega * (jellyTarget - jelly) - 2f * JellyDamping * JellyOmega * jellyVelocity) * SimStep;
        jelly = Mathf.Clamp(jelly + jellyVelocity * SimStep, -JellyMaxAmount, JellyMaxAmount);

        tiltVelocity += (-TiltOmega * TiltOmega * tilt - 2f * TiltDamping * TiltOmega * tiltVelocity) * SimStep;
        tilt += tiltVelocity * SimStep;
    }

    /// <summary>뒤집힘 가로 배율 × 말랑 배율(1 + q, 1 - q)과 기울기를 FlipRoot(피벗 아래 가운데)에 넣는다.</summary>
    private void ApplyFlipTransform()
    {
        if (null == flipRoot) return;

        flipRoot.localScale = new Vector3(flipScaleX * (1f + jelly), 1f - jelly, 1f);
        flipRoot.localEulerAngles = new Vector3(0f, 0f, tilt);
    }

    /// <summary>스프링 값과 뒤집힘 뜀을 정수 픽셀로 반올림해 그림·그림자·아이콘에 반영한다.</summary>
    private void ApplyVisualPosition()
    {
        float totalLift = liftPosition + flipLift;
        int lift = Mathf.RoundToInt(totalLift);
        if (null != visual) visual.anchoredPosition = new Vector2(shakeOffsetX, lift);

        float liftRatio = Mathf.Clamp01(totalLift / HoverLiftPixels);

        if (null != shadowImage)
        {
            RectTransform shadowRect = shadowImage.rectTransform;
            if (false == bShadowBaseCaptured)
            {
                shadowBasePosition = shadowRect.anchoredPosition;
                shadowBaseWidth = shadowRect.sizeDelta.x;
                bShadowBaseCaptured = true;
            }

            // 떠 있을수록 그림자가 연해지고 아래로 내려가며 좁아진다(폭은 짝수 픽셀 단위로 줄여 가운데를 유지한다).
            int shrink = Mathf.RoundToInt(ShadowShrinkPixels * 0.5f * liftRatio) * 2;
            shadowRect.sizeDelta = new Vector2(shadowBaseWidth - shrink, shadowRect.sizeDelta.y);
            shadowRect.anchoredPosition = new Vector2(shadowBasePosition.x + shrink * 0.5f, shadowBasePosition.y - Mathf.RoundToInt(ShadowDropPixels * liftRatio));
            shadowImage.color = new Color(0f, 0f, 0f, Mathf.Lerp(ShadowRestAlpha, ShadowLiftedAlpha, liftRatio));
        }

        if (null != iconImage && bIconVisible)
        {
            iconImage.rectTransform.anchoredPosition = new Vector2(iconBasePosition.x, iconBasePosition.y + Mathf.RoundToInt(IconParallaxPixels * Mathf.Clamp01(liftPosition / HoverLiftPixels)));
        }
    }

    private void ApplyFrame(ECardDisplayGrade _grade)
    {
        if (null != frameImage && null == defaultFrameSprite) defaultFrameSprite = frameImage.sprite;

        int index = GetGradeIndex(_grade);
        bool bHasLayer = 0 <= index && index < gradeFrameMaterials.Length && null != gradeFrameMaterials[index];
        gradeIndex = bHasLayer ? index : -1;

        if (null != gradeFrameImage && bHasLayer) gradeFrameImage.material = gradeFrameMaterials[index];
    }

    /// <summary>희귀 등급 → 머티리얼 칸. 에메랄드 0 · 프리즘 1 · 루비 2, 일반(브론즈, 더는 나오지 않는 실버·골드)은 -1.</summary>
    private static int GetGradeIndex(ECardDisplayGrade _grade)
    {
        switch (_grade)
        {
            case ECardDisplayGrade.Emerald: return 0;
            case ECardDisplayGrade.Prism: return 1;
            case ECardDisplayGrade.Ruby: return 2;
            default: return -1;
        }
    }

    /// <summary>
    /// 등급 층의 표시와 색. 희귀 카드(앞면)에서는 이 층이 원래 프레임을 대신하지만, 공개 연출이 끝나기 전에는 원래 프레임도 켜 둔다(아직 안 지나간 자리).
    /// 셰이더 약속: R = 공개 진행도(1이면 완전히 레어), G = 밝기(다른 카드가 선택 중일 때 어두워짐), B = 오로라 시드. 입자(Aura)도 같은 등급·어두워짐·진행도를 따른다.
    /// </summary>
    private void ApplyGradeLayers()
    {
        bool bShow = 0 <= gradeIndex && false == bFaceDown;
        bool bRevealDone = gradeRevealProgress >= 1f;

        if (null != gradeFrameImage)
        {
            float brightness = Mathf.Lerp(1f, DimBrightness, dimAmount);
            gradeFrameImage.enabled = bShow;
            gradeFrameImage.color = new Color(gradeRevealProgress, brightness, auroraSeed, 1f);
        }

        if (null != aura)
        {
            aura.SetGrade(bShow ? gradeIndex : -1);
            aura.SetDim(dimAmount);
            aura.SetRevealProgress(gradeRevealProgress);
        }

        if (null != frameImage) frameImage.enabled = false == (bShow && bRevealDone);
    }

    private void ApplyIcon(Sprite _icon)
    {
        if (null == iconImage) return;

        bIconVisible = null != _icon;
        if (false == bIconVisible) return;

        iconImage.sprite = _icon;
        PlaceCentered(iconImage.rectTransform, _icon, iconCenter);
        iconBasePosition = iconImage.rectTransform.anchoredPosition;
    }

    private void ApplyLevel(ECardKind _kind, int _level, int _maxLevel, bool _bRuby)
    {
        if (null == levelImage) return;

        Sprite sprite = null;
        if (_bRuby || ECardKind.Ruby == _kind)
        {
            sprite = rubyBadgeSprite;
        }
        else if (ECardKind.Prism != _kind)
        {
            bool bMax = 0 < _maxLevel && _level >= _maxLevel;
            if (bMax) sprite = null != maxLevelSprite ? maxLevelSprite : GetLevelSprite(Mathf.Min(_level, FallbackMaxBadgeLevel));
            else sprite = GetLevelSprite(_level);
        }

        bLevelVisible = null != sprite;
        if (false == bLevelVisible) return;

        levelImage.sprite = sprite;
        PlaceCentered(levelImage.rectTransform, sprite, levelCenter);
    }

    private Sprite GetLevelSprite(int _level)
    {
        int index = _level - 1;
        return null != levelSprites && 0 <= index && index < levelSprites.Length ? levelSprites[index] : null;
    }

    /// <summary>앞면/뒷면 상태와 밝기(tint)를 그림에 반영한다(프레임 스프라이트·색, 아이콘·레벨·프로필 표시).</summary>
    private void ApplyFace()
    {
        bool bFront = false == bFaceDown;

        if (null != frameImage)
        {
            if (null == defaultFrameSprite) defaultFrameSprite = frameImage.sprite;

            if (bFront)
            {
                // 레벨 표기가 없는 카드(프리즘·루비)는 레벨 홈이 없는 프레임을 쓴다(그림이 비어 있으면 기본 프레임).
                bool bNoLevelFrame = false == bLevelVisible && null != noLevelFrameSprite;
                Sprite frontSprite = true == bNoLevelFrame ? noLevelFrameSprite : defaultFrameSprite;
                ApplyFrameRect(frameImage, frontSprite);
                frameImage.sprite = frontSprite;
                frameImage.material = normalFrameMaterial;
                // 셰이더 약속(일반 앞면): G = 밝기(틴트는 항상 회색이라 g를 쓴다), B = 오로라 시드
                frameImage.color = new Color(tint.g, tint.g, auroraSeed, tint.a);

                if (null != gradeFrameImage)
                {
                    if (null == defaultGradeFrameSprite) defaultGradeFrameSprite = gradeFrameImage.sprite;
                    gradeFrameImage.sprite = false == bLevelVisible && null != noLevelGradeFrameSprite ? noLevelGradeFrameSprite : defaultGradeFrameSprite;
                }
            }
            else
            {
                Sprite faceSprite = null != backSprite ? backSprite : defaultFrameSprite;
                ApplyFrameRect(frameImage, faceSprite);
                frameImage.sprite = faceSprite;
                // 뒷면 그림에 오로라가 번지지 않게 기본 머티리얼로 되돌린다.
                frameImage.material = null;
                frameImage.color = (null != backSprite ? Color.white : BackTint) * tint;
            }
        }

        if (null != profileImage)
        {
            profileImage.enabled = bFront;
            profileImage.color = tint;
        }

        if (null != iconImage)
        {
            iconImage.enabled = bFront && bIconVisible;
            iconImage.color = tint;
        }

        if (null != levelImage)
        {
            levelImage.enabled = bFront && bLevelVisible;
            levelImage.color = tint;
        }

        ApplyGradeLayers();
    }

    /// <summary>
    /// 프레임 계열 이미지(프레임 · 반짝)의 칸을 _sprite에 맞춘다. 기본 프레임(64x96 캔버스째)은 프리팹에 놓인 칸 그대로, 그 밖의 그림(뒷면 등)은 카드 그림 크기 그대로 왼쪽 아래 (0, 0)에 놓는다.
    /// 기본 프레임의 칸은 처음 부를 때 프리팹 값에서 읽어 둔다.
    /// </summary>
    private void ApplyFrameRect(Image _image, Sprite _sprite)
    {
        if (null == _image || null == _sprite) return;

        if (false == bFrameBaseCaptured && null != frameImage)
        {
            RectTransform frameRect = frameImage.rectTransform;
            frameBasePosition = frameRect.anchoredPosition;
            frameBaseSize = frameRect.sizeDelta;
            bFrameBaseCaptured = true;
        }

        if (false == bFrameBaseCaptured) return;

        bool bBase = _sprite == defaultFrameSprite || (null != noLevelFrameSprite && _sprite == noLevelFrameSprite);
        _image.rectTransform.sizeDelta = true == bBase ? frameBaseSize : _sprite.rect.size;
        _image.rectTransform.anchoredPosition = true == bBase ? frameBasePosition : Vector2.zero;
    }

    /// <summary>
    /// 스프라이트 원본 픽셀 크기로 _center에 가운데 맞춘다. 크기가 홀수면 내림해서 항상 정수 픽셀에 놓는다.
    /// 대상 RectTransform은 앵커·피벗이 왼쪽 아래(0, 0)여야 한다(프리팹 빌더가 그렇게 만든다).
    /// </summary>
    private static void PlaceCentered(RectTransform _rect, Sprite _sprite, Vector2Int _center)
    {
        Vector2 size = _sprite.rect.size;
        _rect.sizeDelta = size;
        _rect.anchoredPosition = new Vector2(Mathf.Floor(_center.x - size.x * 0.5f), Mathf.Floor(_center.y - size.y * 0.5f));
    }

    private void Update()
    {
        // 오로라 시간(멈추지 않는 시간): 움직임이 없어도, 일시정지 중에도 프레임당 한 번 갱신한다.
        if (Time.frameCount != auroraTimeFrame)
        {
            auroraTimeFrame = Time.frameCount;
            Shader.SetGlobalFloat(CardAuroraTimeId, Time.unscaledTime);
        }

        if (false == bMotionActive) return;

        bMotionActive = StepMotion(Mathf.Min(Time.unscaledDeltaTime, MaxFrameSeconds));
    }

    private void OnDisable()
    {
        shakeOffsetX = 0;
        ResetMotion();
    }
}
