using UnityEngine;
using UnityEngine.UI;

/// <summary>Displays the layered card face and handles card motion and reveal effects.</summary>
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
    private const int SelectionOutlinePixels = 1;
    private const int SelectionShadowOffsetPixels = 3;
    private const float SelectionShadowRestAlpha = 0.7f;
    private const float SelectionShadowHoverAlpha = 0.4f;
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
    //내부 의존성 (프리팹에서 연결)
    [SerializeField] private RectTransform visual;
    [SerializeField] private RectTransform flipRoot;
    [SerializeField] private Image frameImage;
    [SerializeField] private Image labelShadowImage;
    [SerializeField] private Image labelImage;
    [SerializeField] private Image pictureImage;
    [SerializeField] private Image pictureShadowImage;
    [SerializeField] private Image levelImage;
    [SerializeField] private Image shadowImage;
    [SerializeField] private Image flashImage;
    [SerializeField] private Image edgeLineImage;
    [SerializeField] private UI_RoguelikePixelFx pixelFx;
    [SerializeField] private UI_RoguelikeCardAura aura;

    public const int FaceSize = 64;
    private const float RibbonSamplesPerSecond = 24f;
    private const float RibbonPhaseStep = 0.6180339f;
    private static int ribbonCardCount;

    [SerializeField] private Sprite activeBase;
    [SerializeField] private Sprite passiveBase;
    [SerializeField] private Sprite prismBase;
    [SerializeField] private Sprite rubyBase;
    [SerializeField] private Sprite normalLabel;
    [SerializeField] private Sprite maxLabel;
    [SerializeField] private Sprite[] levelSprites = new Sprite[10];
    [SerializeField] private Sprite maxLevelSprite;
    [SerializeField] private Sprite backSprite;
    [SerializeField] private Sprite defaultPicture;
    [SerializeField] private Sprite defaultPictureShadow;

    private Sprite frontSprite;
    private int gradeIndex = -1;
    private float gradeRevealTime = -1f;
    private float gradeRevealProgress = 1f;
    private bool bHovered;
    private bool bPressed;
    private bool bFaceDown;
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
    private Vector2 flipBasePosition;
    private bool bFlipBaseCaptured;
    private Vector2 entranceScale = Vector2.one;
    private float entranceTwist;
    private int entranceOffset;
    private float entranceAir;
    private int landedIdleLift;
    private float landedIdleTilt;
    private UI_RoguelikeCardShine landedShine;
    private Image landedShineMask;
    private bool bEntering;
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
    private Sprite selectionShadowSprite;
    private Image selectionOutline;
    private readonly int[] ribbonWave = new int[UI_RoguelikeCardRibbonMesh.Columns];
    private UI_RoguelikeCardRibbonMesh labelRibbon;
    private UI_RoguelikeCardRibbonMesh labelShadowRibbon;
    private UI_RoguelikeCardRibbonMesh selectionShadowRibbon;
    private UI_RoguelikeCardRibbonMesh selectionOutlineRibbon;
    private UI_RoguelikeCardRibbonMesh entranceFlashRibbon;
    private Vector2 ribbonLevelPosition;
    private float ribbonPhase;
    private int ribbonTick = -1;
    private float selectionShadowHover;
    private Vector2 shadowBaseSize;
    private bool bMotionActive;
    private Vector2 shadowBasePosition;
    private bool bShadowBaseCaptured;
    // 기본 프레임 그림(64x96 캔버스째)의 칸. 뒷면처럼 카드 그림 크기인 그림으로 바꿀 때는 (0, 0)에 그 크기로 놓고, 기본 프레임으로 돌아오면 이 칸으로 되돌린다.
    private Color tint = Color.white;
    // 오로라 무늬 시드(0~1, 1/255 단위). SetCard 때 새로 뽑아 프레임 이미지 색의 B 채널로 셰이더에 넘긴다.
    // 오로라 시간 전역값을 마지막으로 넣은 프레임(모든 카드가 공유)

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
    public RectTransform FaceRect => frameImage.rectTransform;

    public void SetSelectionStyle(Sprite _sprite)
    {
        if (null == shadowImage || null == _sprite) return;

        CaptureShadowLayout();
        selectionShadowSprite = _sprite;
        if (null == selectionOutline) CreateSelectionOutline();
        selectionOutline.sprite = _sprite;
        ApplySelectionOutline();
        ApplySelectionShadow();
    }

    public void SetEntrancePose(Vector2 _scale, int _height, float _air, float _white, float _twist = 0f)
    {
        bEntering = true;
        entranceScale = _scale;
        entranceTwist = _twist;
        entranceAir = _air;
        RectTransform face = frameImage.rectTransform;
        float pivotY = face.anchoredPosition.y;
        if (0f < _air) pivotY += face.rect.height * 0.5f;
        entranceOffset = _height + Mathf.RoundToInt((1f - _scale.y) * pivotY);
        if (null != flashImage)
        {
            Sprite mask = null != selectionShadowSprite ? selectionShadowSprite : frameImage.sprite;
            flashImage.sprite = mask;
            ApplyFrameRect(flashImage, mask);
            flashImage.color = new Color(1f, 1f, 1f, _white);
            flashImage.enabled = 0f < _white;
        }
        ApplyAura();
        ApplySelectionOutline();
        ApplyFlipTransform();
        ApplyVisualPosition();
    }

    public void ClearEntrancePose()
    {
        if (false == bEntering) return;

        bEntering = false;
        entranceScale = Vector2.one;
        entranceTwist = 0f;
        entranceOffset = 0;
        entranceAir = 0f;
        if (null != flashImage) flashImage.enabled = false;
        ApplyAura();
        ApplySelectionOutline();
        ApplyFlipTransform();
        ApplyVisualPosition();
    }

    public void SetLandedIdlePose(float _lift, float _tilt)
    {
        float blend = bEntering || bFaceDown || bSummonHidden ? 0f : 1f;
        int lift = Mathf.RoundToInt(_lift * blend);
        float angle = _tilt * blend;
        if (lift == landedIdleLift && Mathf.Approximately(angle, landedIdleTilt)) return;

        landedIdleLift = lift;
        landedIdleTilt = angle;
        ApplyFlipTransform();
        ApplyVisualPosition();
    }

    public void SetLandedShine(float _progress)
    {
        if (_progress < 0f || bEntering || bFaceDown || bSummonHidden || null == selectionShadowSprite)
        {
            if (null != landedShineMask && landedShineMask.gameObject.activeSelf)
                landedShineMask.gameObject.SetActive(false);
            return;
        }

        if (null == landedShine) CreateLandedShine();
        landedShineMask.sprite = frameImage.sprite;
        if (false == landedShineMask.gameObject.activeSelf) landedShineMask.gameObject.SetActive(true);
        landedShine.SetProgress(_progress);
    }

    public void SetData(in RoguelikeCardViewData _data)
    {
        SetCard(_data.kind, _data.displayGrade, _data.levelAfterPurchase, _data.maxLevel, _data.card);
    }

    public void SetCard(ECardKind _kind, ECardDisplayGrade _grade, int _level, int _maxLevel, CardDefinitionSO _card = null)
    {
        frontSprite = _kind switch
        {
            ECardKind.Passive => passiveBase,
            ECardKind.Prism => prismBase,
            ECardKind.Ruby => rubyBase,
            _ => activeBase,
        };
        gradeIndex = GetGradeIndex(_grade);

        bool bHasPicture = null != _card && null != _card.picture && null != _card.pictureShadow;
        if (null != pictureImage) pictureImage.sprite = bHasPicture ? _card.picture : defaultPicture;
        if (null != pictureShadowImage) pictureShadowImage.sprite = bHasPicture ? _card.pictureShadow : defaultPictureShadow;

        bool bMax = ECardKind.Prism == _kind || ECardKind.Ruby == _kind || (0 < _maxLevel && _level >= _maxLevel);
        labelImage.sprite = bMax ? maxLabel : normalLabel;
        int levelIndex = _level - 1;
        levelImage.sprite = bMax ? maxLevelSprite
            : 0 <= levelIndex && levelIndex < levelSprites.Length ? levelSprites[levelIndex] : null;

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
        ApplySelectionOutline();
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

    /// <summary>Starts the rare-card aura reveal.</summary>
    public void PlayGradeReveal()
    {
        PlayGradeReveal(false);
    }

    /// <summary>Reveals the rare-card aura with or without a transition.</summary>
    public void PlayGradeReveal(bool _bInstant)
    {
        if (gradeIndex < 0 || bFaceDown) return;

        if (true == _bInstant)
        {
            gradeRevealTime = -1f;
            gradeRevealProgress = 1f;
            if (null != aura) aura.SetRevealedImmediate();
            ApplyAura();
            return;
        }

        gradeRevealTime = 0f;
        gradeRevealProgress = 0f;
        ApplyAura();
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
        bEntering = false;
        entranceScale = Vector2.one;
        entranceTwist = 0f;
        entranceOffset = 0;
        entranceAir = 0f;
        landedIdleLift = 0;
        landedIdleTilt = 0f;
        SetLandedShine(-1f);
        bHovered = false;
        selectionShadowHover = 0f;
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

        CaptureShadowLayout();
        float landingY = shadowBasePosition.y + (shadowBaseSize.y - ShadowPadRows) * 0.5f;
        pixelFx.EmitLanding(FrameWidth * 0.5f, landingY);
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

        if (null != selectionShadowSprite)
        {
            float hoverTarget = bHovered ? 1f : 0f;
            selectionShadowHover = Mathf.MoveTowards(selectionShadowHover, hoverTarget, _dt / TintSeconds);
            bActive |= selectionShadowHover != hoverTarget;
        }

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

            ApplyAura();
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

    /// <summary>Scales around the bottom anchor and rotates around the center of the card art.</summary>
    private void ApplyFlipTransform()
    {
        if (null == flipRoot) return;

        if (false == bFlipBaseCaptured)
        {
            flipBasePosition = flipRoot.anchoredPosition;
            bFlipBaseCaptured = true;
        }

        var scale = new Vector3(entranceScale.x * flipScaleX * (1f + jelly), entranceScale.y * (1f - jelly), 1f);
        float angle = tilt + landedIdleTilt + entranceTwist;
        var rotation = Quaternion.Euler(0f, 0f, angle);
        Vector2 rotationOffset = Vector2.zero;
        if (null != frameImage && 0f != angle)
        {
            RectTransform frame = frameImage.rectTransform;
            Vector3 center = Vector3.Scale(frame.localPosition + (Vector3)frame.rect.center, scale);
            rotationOffset = center - rotation * center;
        }

        flipRoot.localScale = scale;
        flipRoot.localRotation = rotation;
        flipRoot.anchoredPosition = flipBasePosition + rotationOffset;
        ApplySelectionShadow();
    }

    /// <summary>Applies pixel-aligned lift to the card and its shadow.</summary>
    private void ApplyVisualPosition()
    {
        float totalLift = liftPosition + flipLift;
        int lift = Mathf.RoundToInt(totalLift);
        if (null != visual) visual.anchoredPosition = new Vector2(shakeOffsetX, lift + entranceOffset + landedIdleLift);

        if (null != selectionShadowSprite)
        {
            ApplySelectionShadow();
            return;
        }

        float liftRatio = Mathf.Clamp01(totalLift / HoverLiftPixels);

        if (null != shadowImage)
        {
            RectTransform shadowRect = shadowImage.rectTransform;
            CaptureShadowLayout();

            // 떠 있을수록 그림자가 연해지고 아래로 내려가며 좁아진다(폭은 짝수 픽셀 단위로 줄여 가운데를 유지한다).
            int shrink = Mathf.RoundToInt(ShadowShrinkPixels * 0.5f * liftRatio) * 2;
            shadowRect.sizeDelta = new Vector2(shadowBaseSize.x - shrink, shadowBaseSize.y);
            shadowRect.anchoredPosition = new Vector2(shadowBasePosition.x + shrink * 0.5f, shadowBasePosition.y - Mathf.RoundToInt(ShadowDropPixels * liftRatio));
            shadowImage.color = new Color(0f, 0f, 0f, Mathf.Lerp(ShadowRestAlpha, ShadowLiftedAlpha, liftRatio));
        }
    }

    private void CaptureShadowLayout()
    {
        if (bShadowBaseCaptured) return;

        RectTransform shadow = shadowImage.rectTransform;
        shadowBasePosition = shadow.anchoredPosition;
        shadowBaseSize = shadow.sizeDelta;
        bShadowBaseCaptured = true;
    }

    private void ApplySelectionShadow()
    {
        if (null == selectionShadowSprite || null == shadowImage || null == frameImage || null == flipRoot) return;

        RectTransform frame = frameImage.rectTransform;
        RectTransform shadow = shadowImage.rectTransform;
        shadowImage.sprite = bFaceDown && null != backSprite ? backSprite : selectionShadowSprite;
        shadow.sizeDelta = frame.sizeDelta;
        if (bEntering)
        {
            Vector3 ground = visual.localPosition + flipRoot.localPosition + frame.localPosition;
            ground -= (Vector3)(flipRoot.anchoredPosition - flipBasePosition);
            ground.y -= VisualOffset.y + SelectionShadowOffsetPixels;
            shadow.localScale = Vector3.one;
            shadow.SetPositionAndRotation(transform.TransformPoint(ground), transform.rotation);
            float entryAlpha = Mathf.Lerp(SelectionShadowRestAlpha, SelectionShadowHoverAlpha, entranceAir);
            shadowImage.color = new Color(0f, 0f, 0f, entryAlpha * Mathf.Clamp01(entranceScale.x * 1.3f));
            return;
        }

        shadow.localScale = flipRoot.localScale;
        // Counter the card lift so the shadow stays at ground level.
        float groundOffset = SelectionShadowOffsetPixels + VisualOffset.y - flipLift;
        Vector3 offset = transform.TransformVector(Vector3.down * groundOffset);
        shadow.SetPositionAndRotation(frame.position + offset, frame.rotation);
        float alpha = Mathf.Lerp(SelectionShadowRestAlpha, SelectionShadowHoverAlpha, selectionShadowHover);
        shadowImage.color = new Color(0f, 0f, 0f, alpha);
    }

    private void CreateLandedShine()
    {
        GameObject maskObject = new GameObject("LandedShineMask", typeof(RectTransform), typeof(Image), typeof(Mask));
        maskObject.layer = frameImage.gameObject.layer;
        RectTransform maskRect = (RectTransform)maskObject.transform;
        RectTransform frame = frameImage.rectTransform;
        maskRect.SetParent(flipRoot, false);
        maskRect.SetSiblingIndex(frame.GetSiblingIndex() + 1);
        maskRect.anchorMin = frame.anchorMin;
        maskRect.anchorMax = frame.anchorMax;
        maskRect.pivot = frame.pivot;
        maskRect.anchoredPosition = frame.anchoredPosition;
        maskRect.sizeDelta = frame.sizeDelta;
        landedShineMask = maskObject.GetComponent<Image>();
        landedShineMask.raycastTarget = false;
        maskObject.GetComponent<Mask>().showMaskGraphic = false;

        GameObject shineObject = new GameObject("LandedShine", typeof(RectTransform), typeof(CanvasRenderer), typeof(UI_RoguelikeCardShine));
        shineObject.layer = maskObject.layer;
        RectTransform shineRect = (RectTransform)shineObject.transform;
        shineRect.SetParent(maskRect, false);
        shineRect.anchorMin = Vector2.zero;
        shineRect.anchorMax = Vector2.one;
        shineRect.offsetMin = shineRect.offsetMax = Vector2.zero;
        landedShine = shineObject.GetComponent<UI_RoguelikeCardShine>();
        landedShine.raycastTarget = false;
    }

    private void CreateSelectionOutline()
    {
        GameObject outline = new GameObject("HoverOutline", typeof(RectTransform), typeof(Image));
        outline.layer = frameImage.gameObject.layer;
        selectionOutline = outline.GetComponent<Image>();
        selectionOutline.raycastTarget = false;

        RectTransform rect = selectionOutline.rectTransform;
        RectTransform frame = frameImage.rectTransform;
        rect.SetParent(flipRoot, false);
        rect.SetAsFirstSibling();
        rect.anchorMin = frame.anchorMin;
        rect.anchorMax = frame.anchorMax;
        rect.pivot = frame.pivot;

        // Bend the source silhouette before expanding its outline.
        selectionOutlineRibbon = outline.AddComponent<UI_RoguelikeCardRibbonMesh>();
        Outline edge = outline.AddComponent<Outline>();
        edge.effectColor = Color.white;
        edge.effectDistance = Vector2.one * SelectionOutlinePixels;
    }

    private void ApplySelectionOutline()
    {
        if (null == selectionOutline) return;

        selectionOutline.enabled = bHovered && false == bFaceDown && false == bEntering;
        if (false == selectionOutline.enabled) return;

        RectTransform frame = frameImage.rectTransform;
        selectionOutline.rectTransform.anchoredPosition = frame.anchoredPosition;
        selectionOutline.rectTransform.sizeDelta = frame.sizeDelta;
    }

    /// <summary>Maps the display grade to the rare-card aura.</summary>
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

    private void ApplyAura()
    {
        if (null == aura) return;

        aura.SetGrade(0 <= gradeIndex && false == bFaceDown && false == bEntering ? gradeIndex : -1);
        aura.SetDim(dimAmount);
        aura.SetRevealProgress(gradeRevealProgress);
    }

    private void ApplyFace()
    {
        bool bFront = false == bFaceDown;
        if (null != frameImage)
        {
            Sprite face = bFront || null == backSprite ? frontSprite : backSprite;
            if (null == face) face = activeBase;
            frameImage.sprite = face;
            ApplyFrameRect(frameImage, face);
            frameImage.color = (false == bFront && null == backSprite ? BackTint : Color.white) * tint;
        }

        ApplyFaceLayer(labelShadowImage, bFront);
        ApplyFaceLayer(labelImage, bFront);
        ApplyFaceLayer(levelImage, bFront);
        ApplyFaceLayer(pictureImage, bFront);
        ApplyFaceLayer(pictureShadowImage, bFront);
        ApplySelectionOutline();
        ApplyFlipTransform();
        ApplyAura();
    }

    private void ApplyFaceLayer(Image _image, bool _bFront)
    {
        if (null == _image) return;

        _image.enabled = _bFront && null != _image.sprite;
        _image.color = tint;
    }

    private void ApplyFrameRect(Image _image, Sprite _sprite)
    {
        if (null == _image || null == _sprite) return;

        RectTransform rect = _image.rectTransform;
        bool bBack = _sprite == backSprite;
        rect.sizeDelta = bBack ? _sprite.rect.size : new Vector2(FaceSize, FaceSize);
        rect.anchoredPosition = bBack ? Vector2.zero : labelImage.rectTransform.anchoredPosition;
    }

    private void LateUpdate()
    {
        UpdateRibbon(Time.unscaledTime);
    }

    private void UpdateRibbon(float _time)
    {
        if (null == labelImage || null == labelShadowImage) return;

        if (null == labelRibbon)
        {
            labelShadowRibbon = labelShadowImage.gameObject.AddComponent<UI_RoguelikeCardRibbonMesh>();
            labelRibbon = labelImage.gameObject.AddComponent<UI_RoguelikeCardRibbonMesh>();
            if (null != levelImage) ribbonLevelPosition = levelImage.rectTransform.anchoredPosition;
            ribbonPhase = Mathf.Repeat(++ribbonCardCount * RibbonPhaseStep, 1f) * 2f * Mathf.PI;
        }

        bool bChanged = false;
        int tick = Mathf.FloorToInt(_time * RibbonSamplesPerSecond);
        if (tick != ribbonTick)
        {
            ribbonTick = tick;
            float sample = tick / RibbonSamplesPerSecond;
            for (int i = 0; i < ribbonWave.Length; i++)
            {
                int offset = UI_RoguelikeCardRibbonMesh.Sample(i, sample, ribbonPhase);
                bChanged |= offset != ribbonWave[i];
                ribbonWave[i] = offset;
            }
        }

        bool bFront = false == bFaceDown;
        labelRibbon.SetWave(ribbonWave, bChanged, bFront);
        labelShadowRibbon.SetWave(ribbonWave, bChanged, bFront);
        if (null != levelImage)
        {
            int lift = bFront ? ribbonWave[ribbonWave.Length / 2] : 0;
            levelImage.rectTransform.anchoredPosition = ribbonLevelPosition + Vector2.up * lift;
        }
        if (null == selectionShadowSprite) return;

        if (null == selectionShadowRibbon && null != shadowImage)
            selectionShadowRibbon = shadowImage.gameObject.AddComponent<UI_RoguelikeCardRibbonMesh>();
        if (null == entranceFlashRibbon && null != flashImage)
            entranceFlashRibbon = flashImage.gameObject.AddComponent<UI_RoguelikeCardRibbonMesh>();

        if (null != selectionShadowRibbon) selectionShadowRibbon.SetWave(ribbonWave, bChanged, bFront);
        if (null != selectionOutlineRibbon) selectionOutlineRibbon.SetWave(ribbonWave, bChanged, bFront);
        if (null != entranceFlashRibbon)
            entranceFlashRibbon.SetWave(ribbonWave, bChanged, bFront && flashImage.sprite == selectionShadowSprite);
    }

    private void Update()
    {
        if (false == bMotionActive) return;

        bMotionActive = StepMotion(Mathf.Min(Time.unscaledDeltaTime, MaxFrameSeconds));
    }

    private void OnDisable()
    {
        shakeOffsetX = 0;
        ResetMotion();
    }
}
