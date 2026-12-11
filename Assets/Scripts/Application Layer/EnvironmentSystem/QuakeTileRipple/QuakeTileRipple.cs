using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>지진 바닥 물결 연출 수치.</summary>
[Serializable]
public sealed class QuakeTileRippleSettings
{
    [Tooltip("물결 앞머리 속도(바닥 평면 거리/초). 아이소 화면에서 가로로는 이 속도, 세로로는 절반 속도로 퍼진다.")]
    public float frontSpeed = 10f;
    [Tooltip("진원 가까이에서 마루가 솟는 최대 높이(월드 단위, 1 = 32픽셀). 멀어질수록 줄어든다.")]
    public float rippleHeight = 0.56f;
    [Tooltip("물결 한 파장의 길이(바닥 평면 거리, 대략 칸 수). 짧을수록 칸마다 높이 차가 커져 출렁임이 거칠다.")]
    public float rippleWavelength = 6f;
    [Tooltip("앞머리 뒤로 물결이 몇 파장 동안 이어지다 잦아드는지. 마루 → 골 → 마루 순으로 줄어든다. 반 파장의 배수(2.5 등)면 끝에서 높이가 0이라 멈출 때 튀지 않는다.")]
    public float rippleWaves = 2.5f;
    [Tooltip("진원(캐릭터 발밑)에서 이 거리까지는 높이가 0에서 차오른다. 캐릭터가 선 칸이 튀어 발이 바닥에 묻히거나 뜨지 않게 한다.")]
    public float calmRadius = 1.2f;
    [Tooltip("물결이 닿는 거리(바닥 평면 거리). 여기서 높이가 0이 된다. 기준 화면(가로 20)의 가장자리쯤이면 화면 끝에서 자연스럽게 잦아든다.")]
    public float reachRadius = 15f;
    [Tooltip("진원에서 멀어질 때 높이가 줄어드는 곡선. 1이면 거리에 비례해 줄고, 클수록 진원 가까이에서 빨리 약해진다.")]
    public float reachFalloffPower = 1.2f;
    [Tooltip("물결 골(내려간 칸)이 가장 깊을 때 어두워지는 정도(0~1). 높이 차만으로는 골이 잘 안 읽힌다.")]
    public float troughShade = 0.3f;

    [Header("아웃라인")]
    [Tooltip("출렁이는 칸 윗면 테두리 색(일반 모드 지진). 바닥과 같은 재질(조명 영향)로 그린다. 알파는 최대 진하기다.")]
    public Color outlineColor = new Color(1f, 0.64f, 0.38f, 0.9f);
    [Tooltip("칸에 물결이 닿은 뒤 테두리가 다 드러나는 구간(물결 길이 대비 비율).")]
    [Range(0.01f, 1f)] public float outlineFadeIn = 0.08f;
    [Tooltip("물결 끝에서 테두리가 사라지기 시작하는 지점(물결 길이 대비 비율). 거기서 물결 끝까지 서서히 사라진다.")]
    [Range(0f, 0.99f)] public float outlineFadeOutStart = 0.4f;
    [Tooltip("진원에서 먼 칸(물결이 낮은 칸)의 테두리 진하기 곡선. 1이면 높이에 비례, 작을수록 먼 칸까지 테두리가 또렷하다.")]
    [Range(0.1f, 1f)] public float outlineFalloffPower = 0.5f;
    [Tooltip("칸이 수평(높이 0)을 지날 때의 테두리 진하기 비율. 마루·골에서 1이다. 낮을수록 마루·골의 띠만 또렷하다.")]
    [Range(0f, 1f)] public float outlineOnLevel = 0.15f;

    [Header("틈 빛")]
    [Tooltip("칸이 앞 칸보다 솟아 틈(옆벽)이 드러나면, 틈 바닥을 따라 빛을 비춘다. 물(용암) 층 재질 사본으로 그려 조명·낮밤 밝기가 물(용암) 층과 같다.")]
    public bool crackGlow = true;
    [Tooltip("틈 빛 HDR 세기. 용암 층(4스테이지 1.85)보다 높여 틈 빛에서 블룸이 번지게 한다. 2.5쯤부터 은은하게, 3.2쯤이면 또렷하게 번진다.")]
    [Min(0f)] public float crackGlowHDRIntensity = 3.2f;
    [Tooltip("물결이 터지는 순간 틈 빛 HDR 세기를 이 비율만큼 더 올렸다가(0.9 = 1.9배) crackGlowFlashSeconds 동안 원래 세기로 내린다. 0이면 번쩍이지 않는다.")]
    [Min(0f)] public float crackGlowFlashBoost = 1.4f;
    [Tooltip("틈 빛 번쩍임이 잦아드는 시간(초). 진원 둘레 첫 고리가 솟는 동안이다.")]
    [Min(0.01f)] public float crackGlowFlashSeconds = 0.6f;

    [Header("앞머리")]
    [Tooltip("물결 앞머리 바로 뒤 이 폭(바닥 평면 거리, 칸 한 걸음이 약 0.7)의 칸이 앞머리 줄이다. 화면 끝까지 쓸고 가는 선이 또렷하게 보인다. 0이면 강조하지 않는다.")]
    [Min(0f)] public float frontBand = 0.8f;
    [Tooltip("앞머리 줄 칸 이음매에 까는 용암 틈 빛 굵기(줄 수, 0~16). 실제로 솟은 틈이 더 깊으면 그 틈을 그대로 둔다. 0이면 깔지 않는다.")]
    [Range(0, 16)] public int frontGlowRows = 6;
    [Tooltip("앞머리 줄 칸의 윗면 테두리 색(일반 모드 지진). 진원에서 먼 칸도 이 진하기로 드러난다.")]
    public Color frontOutlineColor = new Color(1f, 0.93f, 0.72f, 1f);

    [Header("물체")]
    [Tooltip("물결 위의 물체(나무·원목·아이템·차량·캐릭터 등)도 선 칸 높이만큼 함께 출렁인다. 화면을 그리는 동안에만 옮겨 판정·정렬·충돌은 그대로다.")]
    public bool rideObjects = true;

    [Header("범위")]
    [Tooltip("화면 바깥으로 이만큼(월드 거리, 가로·세로 같게)까지 복제층에 옮겨 그린다. 연출(약 2.3초) 중 캐릭터를 따라 카메라가 움직여도" +
             " 복제층 경계가 화면에 들어오지 않게 넉넉히 둔다(이동 속도 3 기준 약 7).")]
    public float viewMargin = 8f;

    [Header("손맛")]
    [Tooltip("시작할 때 카메라 흔들림 세기(옵션 100% 기준). 시간이 지나며 0으로 잦아든다. 0이면 흔들지 않는다.")]
    public float cameraShakeIntensity = 3f;
    [Tooltip("카메라 흔들림 시간(초). 물결이 화면 끝에 닿을 무렵까지 잦아들며 이어진다.")]
    public float cameraShakeSeconds = 1.1f;
    [Tooltip("켜면 흔들림이 앞머리가 피해 범위 끝(화면 끝)에 닿을 때까지 이어진다(cameraShakeSeconds보다 짧아지지는 않는다).")]
    public bool cameraShakeFollowFront = true;
    [Tooltip("앞머리가 피해 범위 끝에 닿은 뒤 이만큼(초) 지나 작은 여진이 한 번 더 온다(흔들림·찍기·진동). 세기가 0이면 여진이 없다.")]
    public float aftershockDelay = 0.2f;
    public float aftershockShakeIntensity = 2.6f;
    public float aftershockShakeSeconds = 0.6f;
    public float aftershockKickDistance = 0.2f;
    [Tooltip("시작할 때 카메라를 아래로 한 번 찍는 거리(월드, 옵션 100% 기준). 찍은 뒤 되튀며 잦아들고 흔들림이 이어진다. 0이면 찍지 않는다.")]
    public float cameraKickDistance = 0.3f;
    [Tooltip("카메라 찍기가 잦아드는 시간(초).")]
    public float cameraKickSeconds = 0.3f;
    [Tooltip("시작할 때 화면을 순간 확대하는 배율(옵션 100% 기준, 1.035 = 3.5% 확대). 카메라 흔들림 옵션 비율만큼 줄어든다. 1 이하면 확대하지 않는다.")]
    public float cameraZoomPunch = 1.06f;
    [Tooltip("확대해 들어가는 시간·머무는 시간·돌아오는 시간(초).")]
    public float cameraZoomInSeconds = 0.05f;
    public float cameraZoomHoldSeconds = 0.08f;
    public float cameraZoomOutSeconds = 0.4f;

    [Header("시작 한 방")]
    [Tooltip("진원 둘레 첫 고리 높이를 이 비율만큼 더 키운다(0.6 = 최대 1.6배). 진원에서 멀어질수록 원래 높이로 돌아온다. 이웃 칸 높이 차 한도(옆벽 15픽셀, 물결 높이·파장·칸 크기로 정해진다)를 넘는 만큼은 잘리므로, 물결이 높으면 실제로 커지는 비율이 이보다 작다.")]
    public float epicenterBoost = 0.6f;
    [Tooltip("첫 고리를 키우는 거리(바닥 평면 거리). 진원에서 이 거리까지 키운 몫이 0으로 줄어든다.")]
    public float epicenterBoostRadius = 5f;
    [Tooltip("터지는 순간 진원 둘레 칸이 이 깊이(월드, 1 = 32픽셀)로 확 꺼졌다가 되튀어 솟는다(물결과 더해진다). 진원에서 멀어질수록 얕다. 0이면 꺼지지 않는다.")]
    [Min(0f)] public float slamDepth = 0.47f;
    [Tooltip("꺼지는 범위(바닥 평면 거리). 칸 높이가 진원에서 이 거리까지 매끄럽게 얕아져 이웃 칸 높이 차가 작다.")]
    [Min(0.5f)] public float slamRadius = 4.5f;
    [Tooltip("꺼졌다가 솟기까지 걸리는 시간(초, 반 주기)과 출렁임이 잦아드는 시간(초). 잦아드는 시간의 네 배쯤 지나면 멈춘다.")]
    [Min(0.02f)] public float slamBounceSeconds = 0.14f;
    [Min(0.02f)] public float slamDecaySeconds = 0.12f;
    [Tooltip("터지는 순간 게임 시간을 거의 멈추는 시간(실제 초, 히트스톱). 0이면 멈추지 않는다.")]
    [Min(0f)] public float hitStopSeconds = 0.12f;
    [Tooltip("히트스톱 동안의 게임 시간 배율.")]
    [Range(0f, 1f)] public float hitStopTimeScale = 0.02f;
    [Tooltip("터지는 순간 화면이 번쩍이는 세기(노출 EV에 더한다). 0이면 번쩍이지 않는다.")]
    [Min(0f)] public float flashExposure = 1f;
    [Tooltip("번쩍이는 동안 화면에 곱하는 색(HDR, 일반 모드 지진 - 주황빛). 1보다 크면 그 색 쪽으로 밝아진다.")]
    [ColorUsage(false, true)] public Color flashTint = new Color(1.7f, 1.15f, 0.7f, 1f);
    [Tooltip("번쩍임이 차오르는 시간·사라지는 시간(실제 초).")]
    public float flashInSeconds = 0.04f;
    public float flashOutSeconds = 0.45f;

    [Header("[새 게임+] 과열 지진")]
    [Tooltip("새 게임+ 과열 지진의 칸 윗면 테두리 색(outlineColor 대신). 일반 모드 지진은 outlineColor를 쓴다.")]
    public Color overheatOutlineColor = new Color(0.5f, 0.8f, 1f, 0.9f);
    [Tooltip("새 게임+ 과열 지진의 앞머리 줄 테두리 색(frontOutlineColor 대신).")]
    public Color overheatFrontOutlineColor = new Color(0.85f, 0.97f, 1f, 1f);
    [Tooltip("새 게임+ 과열 지진의 섬광 색(flashTint 대신, 푸른빛).")]
    [ColorUsage(false, true)] public Color overheatFlashTint = new Color(0.75f, 1.15f, 1.8f, 1f);
    [Tooltip("새 게임+ 과열 지진의 틈 빛 재질 사본에 씌우는 셰이더(물(용암) 그림의 밝기를 푸른 불꽃 색으로 다시 칠하고 틈에서 솟는 불길을 그리는 " +
             "QuakeOverheatCrackGlow). 속성은 물 셰이더와 같아야 한다. 비워 두면 물(용암) 층 셰이더 그대로 그린다. 일반 모드 지진은 늘 물(용암) 층 셰이더다.")]
    public Shader overheatCrackGlowShader;

    [Header("충격파 왜곡")]
    [Tooltip("물결 앞머리를 따라 화면이 고리 모양으로 일그러진다(VFX_QuakeShockwave 셰이더 재질). 비워 두면 그리지 않는다.")]
    public Material shockwaveMaterial;
    [Tooltip("고리가 화면을 밀어내는 세기(화면 세로 비율, 0.01 = 1%). 앞머리가 피해 범위 끝으로 갈수록 약해진다.")]
    [Min(0f)] public float shockwaveStrength = 0.02f;
    [Tooltip("고리 폭(바닥 평면 거리).")]
    [Min(0.05f)] public float shockwaveWidth = 0.9f;

    [Header("전조")]
    [Tooltip("복제층 준비가 끝난 뒤 터지기 전까지 땅이 웅웅 떠는 시간(게임 초). 그동안 진원 둘레 칸이 잘게 떨고 화면이 살짝 어두워지며 카메라가 잘게 떤다." +
             " 지진 피해도 이만큼 늦게 시작한다. 0이면 전조 없이 바로 터진다.")]
    [Min(0f)] public float buildUpSeconds = 0.35f;
    [Tooltip("전조 동안 떠는 칸의 범위(바닥 평면 거리). 진원에서 멀수록 덜 떤다.")]
    [Min(0.5f)] public float buildUpRadius = 6f;
    [Tooltip("전조 동안 칸이 떠는 최대 높이(픽셀). 터지기 직전으로 갈수록 커진다.")]
    [Range(0, 4)] public int buildUpTremblePixels = 2;
    [Tooltip("전조 떨림이 바뀌는 횟수(초당).")]
    [Min(1f)] public float buildUpTrembleHz = 22f;
    [Tooltip("전조 동안 카메라가 잘게 떠는 세기(옵션 100% 기준). 0이면 떨지 않는다.")]
    [Min(0f)] public float buildUpShakeIntensity = 0.9f;
    [Tooltip("전조 동안 화면이 어두워지는 정도(노출 EV를 뺀다). 터지는 순간 섬광으로 바뀐다. 0이면 어두워지지 않는다.")]
    [Min(0f)] public float buildUpDarkenExposure = 0.35f;

    [Header("물체 튐")]
    [Tooltip("앞머리가 지나갈 때 바닥의 원목·아이템과 캐릭터가 한 번 통 튄다(그리는 동안만 - 그림자는 바닥에 남고 판정은 그대로다).")]
    public bool objectPop = true;
    [Tooltip("원목·아이템이 튀는 높이(월드, 1 = 32픽셀)와 시간(초).")]
    [Min(0f)] public float objectPopHeight = 0.3f;
    [Min(0.05f)] public float objectPopSeconds = 0.32f;
    [Tooltip("캐릭터가 튀는 높이(월드). 진원이 캐릭터 발밑이라 터지는 순간 튄다.")]
    [Min(0f)] public float characterPopHeight = 0.22f;
    [Tooltip("터지는 순간 캐릭터가 눌리는 정도(0.22 = 가로 22% 늘고 세로 22% 줄었다가 튀어 오르며 늘어난 뒤 돌아온다)와 그 시간(초).")]
    [Range(0f, 0.5f)] public float characterSquash = 0.22f;
    [Min(0.05f)] public float characterSquashSeconds = 0.34f;

    [Header("흙먼지·파편")]
    [Tooltip("앞머리를 따라 흙먼지가 피어오르고 돌 부스러기가 튀어 오른다. 도트 사각형 입자를 이 재질로 그린다. 비워 두면 그리지 않는다.")]
    public Material debrisMaterial;
    [Tooltip("앞머리 둘레에 흙먼지를 내는 빈도(초당, 앞머리 반지름 4 기준 - 앞머리가 커질수록 늘어 화면에 보이는 띠의 밀도가 같다).")]
    [Min(0f)] public float dustPerSecond = 520f;
    [Tooltip("흙먼지 색(알파는 처음 진하기). 조명을 받는다.")]
    public Color dustColor = new Color(0.74f, 0.66f, 0.58f, 0.85f);
    [Tooltip("흙먼지 하나마다 돌 부스러기가 함께 튀어 오를 확률.")]
    [Range(0f, 1f)] public float chipChance = 0.3f;
    [Tooltip("돌 부스러기 색.")]
    public Color chipColor = new Color(0.5f, 0.43f, 0.38f, 1f);

    [Header("잔돌 낙하")]
    [Tooltip("터진 뒤 이 시간(게임 초) 동안 화면 위쪽에서 잔돌·먼지가 떨어진다. 갈수록 줄어든다. 0이면 떨어지지 않는다.")]
    [Min(0f)] public float fallSeconds = 1.3f;
    [Tooltip("처음 떨어지는 빈도(초당).")]
    [Min(0f)] public float fallPerSecond = 80f;

    [Header("피해 범위")]
    [Tooltip("피해 범위(지진이 넘겨줄 때만) 바깥 물결 높이 비율. 범위 안은 그대로, 바깥은 이만큼 낮게 출렁여 어디까지 맞는지 보인다.")]
    [Range(0f, 1f)] public float strikeOutsideScale = 0.45f;
    [Tooltip("피해 범위 경계에서 안쪽 높이가 바깥 높이로 바뀌는 폭(바닥 평면 거리). 피해 범위가 이 폭의 한가운데다.")]
    public float strikeEdge = 1.5f;

    [Header("나무 떨림")]
    [Tooltip("물결 앞머리가 닿은 나무가 잠깐 떨고(나무 셰이더), 지진에 맞은 나무는 위로 한 번 튄다(그리는 동안만 - 그림자는 바닥에 남는다).")]
    public bool treeShake = true;
    [Tooltip("피해 범위 안 나무의 떨림 각도(도).")]
    public float treeShiverDegrees = 3.5f;
    [Tooltip("피해 범위 밖 나무의 떨림 각도(도). 물결이 닿는 거리로 갈수록 0으로 줄어든다.")]
    public float treeShiverOutsideDegrees = 1.2f;
    [Tooltip("나무가 떠는 시간(초).")]
    public float treeShiverSeconds = 0.45f;
    [Tooltip("나무 떨림 진동수(Hz).")]
    public float treeShiverHz = 13f;
    [Tooltip("앞머리가 닿는 순간 나무가 진원 반대쪽으로 꺾이는 각도(도, 떨림에 더한다). 확 꺾였다가 한 번 되튀며 떨림 시간 안에 돌아온다. 진원 바로 위·아래 나무는 덜 꺾인다. 0이면 꺾이지 않는다.")]
    public float treeLeanDegrees = 24f;
    [Tooltip("지진에 맞은 나무가 튀는 높이(월드, 1 = 32픽셀, 최대 15픽셀). 쓰러진 나무는 따로 더 높이 튀어 올라 터진다(QuakeTreeLaunch).")]
    public float treePopHeight = 0.4f;
    [Tooltip("나무가 튀었다 내려오는 시간(초). 처음 30%에 빠르게 솟고 나머지 시간에 떨어진다.")]
    public float treePopSeconds = 0.3f;
}

/// <summary>
/// 지진 바닥 물결(본편 던전). 진원(캐릭터 자리)에서 바닥 칸들이 동심원 물결로 솟았다 가라앉으며 퍼져 나가고,
/// 출렁이는 동안 칸마다 윗면 테두리(아웃라인)가 드러나 한 칸 한 칸이 따로 움직이는 게 보인다.
///
/// 칸 높이는 앞머리에서 떨어진 거리의 매끄러운 함수다(마루 → 골 → 마루로 잦아드는 감쇠 물결). 이웃 칸 높이가 연속이라
/// 띠 전체가 한 물결로 출렁인다. 진폭은 진원 가까이(calmRadius)에서 0부터 차오르고 reachRadius로 갈수록 0으로 줄어
/// 화면 끝에서 자연스럽게 잦아든다. 높이는 픽셀(1/32) 단위로 끊어 도트가 번지지 않게 한다.
///
/// [지형은 그대로 - 보이기만 한다]
///   실제 타일맵(바닥·물·해안선)은 건드리지 않는다. 연출 동안 화면 둘레의 칸을 모든 타일 층 위의 복제층(리프트)에 옮겨 그리고
///   복제층의 칸만 움직인다. 끝나면 복제층을 숨기고 다음 프레임들에 나눠 비운다. 충돌·길찾기·나무 자리 등 게임 판정은 바뀌지 않는다.
///   - 움직이는 칸만 복제하면 앞 칸이 뒤 칸의 검은 옆면을 가리지 못한다(복제층이 실제 층보다 위에 그려진다). 그래서 화면 둘레
///     영역을 통째로 옮긴다([복제 범위]).
///   - 물(용암)도 같은 앞뒤 순서로 복제층에 그린다. 실제 층처럼 앞 칸의 물이 물가 절벽 아랫부분을 덮어야 한다. 물·해안선은 출렁이지 않는다.
///   - 스텐실 층(구름 그림자 가림)은 옮기지 않는다. 실제 층이 제자리에 그대로 있어 그대로 맞다.
///   - 복제층은 원래 층의 재질(속성 블록의 용암 HDR 세기는 재질 사본에 옮겨 담는다)·애니메이션 시간을 그대로 따른다.
///     끝나고 실제 층으로 돌아가도 밝기나 출렁임 위상이 튀지 않는다.
///   - 연출(약 2초) 동안 실제 층에 생긴 변화(나무가 쓰러져 되살아난 장식 타일 등)는 복제층이 숨겨질 때 드러난다.
///
/// [복제 범위 - 화면(+여유)을 덮는 칸 사각형 전부]
///   복제층은 모든 실제 층보다 위에 그려지므로, 복제한 칸과 실제 층에 남은 칸의 경계에서는 그리는 순서가 실제와 달라진다.
///   - 복제한 칸 바로 앞(아래) 칸이 남으면 복제한 칸의 옆면이 그 앞 칸 윗면을 덮는다(검은 절벽 띠).
///   - 복제한 칸 바로 뒤(위) 칸이 남으면, 뒤 칸의 위 층 타일(용암 모서리 등)이 앞 칸 위로 겹치던 부분을 복제한 앞 칸 바닥이 덮는다(실측).
///   그래서 출렁이는 칸 둘레만 고르지 않고 영역을 통째로 옮겨 경계를 화면(+여유) 밖에만 둔다.
///   대신 비어 있지 않은 칸만 층마다 한 번에 쓴다(타일 쓰기는 칸 수에 비례해 비싸고 빈 칸도 든다).
///   출렁이는 동안 바뀐 칸도 프레임마다 모아 층마다 한 번에 쓴다(칸마다 SetTile·SetColor를 따로 부르면 호출 비용이 크다).
///
/// [시작 준비 - 옮겨 쓰기는 여러 프레임에]
///   화면(+여유) 영역을 한 프레임에 다 옮겨 쓰면 시작 순간 한 프레임이 눈에 띄게 걸린다. 그래서 Begin은 칸 목록만 만들고,
///   복제층은 숨긴 채로 Tick마다 CopyCostPerTick만큼씩 나눠 쓴다(IsPreparing). 다 쓴 Tick에 복제층을 보이고 다음 Tick부터 물결이 퍼진다.
///   숨긴 동안은 실제 층만 보이니 화면은 그대로이고, 물결은 그만큼(몇 프레임) 늦게 시작한다.
///
/// [높이는 피벗을 옮긴 그림으로 - 앞뒤 순서가 높이에 흔들리지 않게]
///   칸마다 따로 정렬되는 타일맵(Individual)은 칸 변형(SetTransformMatrix)으로 옮긴 만큼 정렬 위치도 옮겨진다.
///   솟은 칸이 한 줄 간격(8픽셀)보다 높아지면 뒤 칸보다 먼저 그려져 뒤 칸에 덮인다(실측). 그래서 칸을 움직이지 않고
///   같은 그림의 피벗만 옮긴 사본 타일(높이 픽셀마다 하나, 처음 쓸 때 만들어 계속 재사용)로 바꿔 끼운다. 정렬은 칸 자리 그대로다.
///   바닥 위 장식(돌·풀) 층도 같은 방식으로 바닥과 같은 정렬 순서에 칸마다 섞는다(제 칸 바닥·테두리 다음, 앞 칸 바닥보다 먼저).
///   실제 층처럼 모든 바닥 위에 그리면 내려간 칸의 장식이 솟은 앞 칸 위로 비친다. 장식 층이 바닥보다 비켜 놓인 만큼(DecoTilemapYOffset)도 피벗에 담는다.
///
/// [아웃라인]
///   칸 윗면(마름모) 테두리 타일을 따로 만든 복제층에 깐다. 바닥 복제층과 정렬 순서가 같고 아주 조금 앞에 놓여,
///   칸마다 "제 바닥 바로 다음, 앞 칸 바닥보다 먼저" 그려진다 - 솟은 앞 칸이 뒤 칸의 테두리를 가린다.
///   테두리는 바닥과 같은 재질이라 조명(낮·밤)을 똑같이 받는다. 칸에 물결이 닿으면 드러나고 물결이 지나가면 사라진다.
///
/// [용암 틈 빛]
///   뒤 칸이 앞 칸보다 솟으면 둘 사이에 뒤 칸 옆벽이 드러난다. 그 틈 바닥(앞 칸의 뒤쪽 모서리 바로 위)을 따라 용암 빛을 깔아
///   솟은 칸 아래로 용암이 비치는 것처럼 보이게 한다. 드러난 벽 높이만큼만 그리고, 바닥에서 위로 갈수록 붉어지며 옅어진다.
///   물(용암) 복제층과 같은 재질 사본을 써서 HDR 세기·조명이 용암과 같다 - 깊은 틈만 블룸 임계값을 넘어 은은하게 번진다.
///   앞 칸 바닥·테두리 다음, 앞 칸 장식보다 먼저 그려 돌 같은 장식이나 더 앞의 칸이 틈을 자연스럽게 가린다.
///
/// [물체]
///   나무·원목·아이템·차량·캐릭터는 타일보다 위 정렬 층이라 복제층과 같이 움직이지 않는다. QuakeObjectRide가 화면을 그리는 동안에만
///   선 칸 높이(PixelsAt)만큼 옮겼다 되돌린다 - 게임 코드는 원래 자리만 본다.
/// </summary>
public sealed class QuakeTileRipple
{
    // 도트 한 픽셀(월드). 픽셀 퍼펙트 카메라 Assets PPU와 같다(PixelOutline.hlsl PIXEL_OUTLINE_PPU).
    internal const float PixelsPerUnit = 32f;
    // 아웃라인(한 번)·틈 빛(한 번 반)·장식(두 번) 복제층을 바닥 복제층보다 이만큼씩 앞(아래)에 둔다. 같은 칸끼리만 앞뒤가 갈리고
    // (바로 앞 줄은 0.25 아래) 화면에는 안 보이는 거리다.
    internal const float SortNudge = 0.001f;
    // 틈 빛 띠의 최대 높이(픽셀). 칸 옆벽 높이(16)와 같다.
    internal const int MaxGlowRows = 16;
    // 이웃 칸 높이 차의 한도(픽셀). 옆벽(16)보다 크면 뒤 칸 옆벽 아래로 틈이 뚫린다. 칸마다 픽셀로 반올림해 1픽셀 더 벌어질 수 있어 한 줄 뺀다.
    private const int MaxNeighborRise = MaxGlowRows - 1;
    // 이보다 얕은 틈(드러난 벽 줄 수)은 비추지 않는다. 물결 꼬리의 얕은 높이 차까지 빛나면 화면이 용암 격자처럼 번잡하다.
    internal const int GlowMinRows = 2;
    // 틈 빛 진하기: GlowMinRows줄 틈 → GlowFullRows줄 틈에서 최소 → 최대. 틈 바닥에서 GlowFadeRows줄 위로 갈수록 옅어진다.
    // 용암 층 HDR 세기(4스테이지 2.25)가 곱해져, 최대 진하기 쪽만 블룸 임계값을 넘는다.
    private const float GlowMinStrength = 0.3f;
    private const float GlowMaxStrength = 0.85f;
    private const int GlowFullRows = 6;
    private const int GlowFadeRows = 5;
    // 이만큼 깊은 틈부터 노란 심(용암 가장자리 색)이 보인다.
    private const int GlowCoreRows = 6;
    // 아웃라인 진하기 단계 수. 단계가 바뀐 칸만 색을 다시 쓴다.
    internal const int OutlineSteps = 16;
    // 피벗을 옮긴 사본 타일을 만들 수 있는 범위(픽셀, 위아래 각각).
    internal const int MaxOffsetPixels = 64;
    // 끝난 뒤 복제층을 비울 때 한 프레임에 비우는 칸 수(띠 하나). 이보다 적게 쓴 층은 ClearAllTiles로 한 번에 비운다.
    private const int ClearStripCells = 1536;
    private const int ClearAllBelow = 512;
    // 시작할 때 복제층에 옮겨 쓰는 몫([시작 준비]). Tick 한 번에 칸 비용 합이 이만큼이 될 때까지 쓴다(모든 층 합).
    // 보통 칸은 1, 애니메이션 칸(용암)은 AnimatedCopyCost다 - 쓰기와 애니메이션 시간 맞추기로 보통 칸의 약 세 배가 든다(실측).
    // 4스테이지 기본 화면(영역 약 8800칸, 쓸 칸 약 9400칸)이 서너 번에 나뉜다.
    private const int CopyCostPerTick = 3200;
    private const int AnimatedCopyCost = 3;

    private struct RippleCell
    {
        public int index;
        public Vector3Int cell;
        public float key;              // 진원에서의 바닥 평면 거리
        public float amplitude;        // 이 칸의 최대 높이(진원 거리 감쇠 적용)
        public float outlineStrength;  // 테두리 진하기 중 진원 거리로 정해지는 몫(매 프레임 Pow를 다시 하지 않는다)
    }

    // 시작 준비 때 옮겨 쓸 층 하나. floorLayer가 0 이상이면 바닥 층(영역 타일은 floorBlocks에 이미 떠 두었다),
    // -1이면 물·해안선 층(그 층 차례가 오면 blockBuffer에 뜬다).
    private struct CopyJob
    {
        public Tilemap source;
        public Tilemap lift;
        public int floorLayer;
        public Vector2Int offsetPixels;
        // 이 층에서 뜬 영역의 타일(고르게 나눠 옮길 때만 - PlanEvenCopy가 채운다). 없으면 예전처럼 floorBlocks / blockBuffer를 쓴다.
        public TileBase[] block;
    }

    // 끝난 복제층 비우기 한 번. bAll이면 ClearAllTiles, 아니면 row부터 띠 하나(clearStrip)를 비운다.
    private struct ClearJob
    {
        public Tilemap lift;
        public int row;
        public bool bAll;
    }

    private sealed class RippleCellComparer : IComparer<RippleCell>
    {
        public int Compare(RippleCell _a, RippleCell _b) => _a.key.CompareTo(_b.key);
    }

    private static readonly RippleCellComparer cellComparer = new RippleCellComparer();
    // 나무 셰이더 지진 떨림 전역값(TreeWindSway.hlsl ApplyQuakeShake).
    private static readonly int QuakeShakeAId = Shader.PropertyToID("_QuakeShakeA");
    private static readonly int QuakeShakeBId = Shader.PropertyToID("_QuakeShakeB");
    private static readonly int QuakeShakeCId = Shader.PropertyToID("_QuakeShakeC");
    private static readonly int QuakeShakeDId = Shader.PropertyToID("_QuakeShakeD");
    private static readonly int QuakeShakeEId = Shader.PropertyToID("_QuakeShakeE");
    private static Tile outlineTile;
    // 틈 빛 타일(띠 높이 1~MaxGlowRows별, 0번은 비움). 왼쪽 위·오른쪽 위 모서리용.
    private static Tile[] glowLeftTiles;
    private static Tile[] glowRightTiles;
    // [새 게임+] 과열 지진 틈 빛 타일(위쪽에 불길 자리 GlowFlameRows줄을 더 붙인 그림). 일반 모드 지진은 위의 원래 타일만 쓴다.
    private static Tile[] overheatGlowLeftTiles;
    private static Tile[] overheatGlowRightTiles;
    // 원래 타일 → 피벗을 옮긴 사본(가로·세로 픽셀 오프셋별). 타일 에셋은 씬이 바뀌어도 그대로라 한 번 만든 사본을 계속 쓴다.
    private static readonly Dictionary<TileBase, Dictionary<int, TileBase>> offsetTiles = new Dictionary<TileBase, Dictionary<int, TileBase>>(16);
    // SetTiles에 넘기는 배열(길이 2의 거듭제곱별로 재사용). SetTiles는 배열 전체를 쓰므로 남는 자리는 마지막 항목을 되풀이해 채운다
    // (같은 칸에 같은 값을 다시 쓰는 것이라 결과가 같다). 길이가 딱 맞는 배열을 매번 만들지 않는다.
    private static readonly Vector3Int[][] positionBatches = new Vector3Int[24][];
    private static readonly TileBase[][] tileBatches = new TileBase[24][];
    private static readonly TileChangeData[][] changeBatches = new TileChangeData[24][];

    private QuakeTileRippleSettings settings;
    // 이번 물결이 새 게임+ 과열 지진인지와, 그에 맞춘 테두리 색(SetOverheat).
    private bool bOverheat;
    private Color outlineColor;
    private Color frontOutlineColor;

    // 옮겨 그릴 실제 층(스텐실 제외). 바닥(움직임) - 0번이 바닥 블록, 물·해안선(제자리).
    private readonly List<Tilemap> floorLayers = new List<Tilemap>(4);
    private readonly List<Tilemap> waterLayers = new List<Tilemap>(4);
    private readonly List<Tilemap> shoreLayers = new List<Tilemap>(2);

    // 복제층(각 층과 같은 순서)과 아웃라인 복제층. 그리드가 새로 만들어지면 다시 만든다.
    private readonly List<Tilemap> floorLifts = new List<Tilemap>(4);
    private readonly List<Tilemap> waterLifts = new List<Tilemap>(4);
    private readonly List<Tilemap> shoreLifts = new List<Tilemap>(2);
    // 바닥 복제층마다 피벗에 더할 자리(픽셀). 장식 층이 바닥 층보다 비켜 놓인 만큼이다. 0번(바닥 블록)은 0.
    private readonly List<Vector2Int> floorLiftOffsets = new List<Vector2Int>(4);
    private Tilemap outlineLift;
    // 틈 빛 복제층. 칸의 왼쪽 위·오른쪽 위 모서리 위(뒤 칸의 드러난 옆벽)에 그린다.
    private Tilemap glowLeftLift;
    private Tilemap glowRightLift;
    private bool bGlow;
    private Transform liftParent;
    private MaterialPropertyBlock propertyBlock;
    // 타일 종류별 애니메이션 여부(복제층 칸의 애니메이션 시간을 맞출지).
    private readonly Dictionary<TileBase, bool> animatedTiles = new Dictionary<TileBase, bool>(32);
    // 실제 층에 속성 블록이 있는 복제층의 재질 사본(ApplySourceMaterial).
    private readonly Dictionary<TilemapRenderer, Material> liftMaterials = new Dictionary<TilemapRenderer, Material>(4);
    // 틈 빛 복제층 재질: 물 복제층 재질 사본에 셰이더 타일 애니메이션 표시를 끄고 HDR 세기만 올린 것(ApplyGlowMaterial). 복제층과 함께 지운다.
    private Material glowMaterial;
    // glowMaterial을 만든 물(용암) 층 재질의 셰이더(사본에 다른 셰이더를 씌웠을 때도 원본이 바뀌었는지 가린다).
    private Shader glowMaterialSourceShader;
    private static readonly int HDRIntensityId = Shader.PropertyToID("_HDRIntensity");

    private BoundsInt region;
    // 영역 칸 (0,0)의 칸 중심(월드)과 칸 좌표 x·y가 하나 늘 때 움직이는 거리. 칸 중심을 칸마다 그리드에 묻지 않고 계산한다.
    private Vector3 cellOrigin;
    private Vector3 cellStepX;
    private Vector3 cellStepY;
    // 영역 칸 수. 영역 크기 배열(blockBuffer·floorBlocks·orderOfIndex)은 늘리기만 하고 앞의 이만큼만 쓴다.
    private int regionCells;
    private TileBase[] blockBuffer;
    // 바닥 층마다 영역의 원래 타일(높이를 바꿀 때 사본을 고르는 기준).
    private readonly List<TileBase[]> floorBlocks = new List<TileBase[]>(4);

    // [타일 표] 타일 층 하나의 타일을 맵 단위로 한 번 떠 둔 것(ReadBlock 참고).
    private sealed class TileSheet
    {
        public Tilemap map;
        public BoundsInt bounds;
        public TileBase[] tiles = new TileBase[0];
        public int serial;
        public bool bValid;
    }

    private readonly List<TileSheet> tileSheets = new List<TileSheet>(8);
    // 타일 표를 새로 떠도 되는 때(로딩 중 미리 준비)인지. 플레이 중에는 뜨지 않는다 - 맵 전체를 뜨는 데 수 ms가 든다.
    private bool bBuildTileSheets;
    // 타일 표에서 꺼낸 영역을 실제 타일맵과 맞춰 보는 칸 수(지진마다, 층마다)
    private const int TileSheetCheckCells = 8;
    // 닿을 수 있는 칸을 덮는 네모에 두는 여유(칸)
    private const int ReachBoxPad = 2;
    // 복제층마다 옮겨 쓴 칸 수. 하나도 안 쓴 층은 비우지 않는다.
    private readonly Dictionary<Tilemap, int> liftWritten = new Dictionary<Tilemap, int>(8);
    private TileBase[] clearStrip = new TileBase[0];
    private int clearStripRows;
    // 시작 준비: 옮겨 쓸 층 차례(물 → 해안선 → 바닥)와 지금 층·그 층에서 다음에 볼 영역 칸 번호.
    private readonly List<CopyJob> copyJobs = new List<CopyJob>(8);
    private int copyJob;
    private int copyCell;

    // [고르게 나눠 옮기기] 줄 메쉬가 받는 물결은 옮겨 쓰기를 예전과 같은 Tick 수에, 층마다의 일의 양에 맞춰 고르게 나눈다(PlanEvenCopy).
    private bool bEvenCopy;
    private int copyTicksLeft;
    private float copyTickTarget;
    // 층마다 칸 하나를 옮기는 일의 양(그 층의 칸 수와 줄 수로 어림한 것)
    private readonly List<float> copyJobWeights = new List<float>(8);
    // 물 · 해안선 층에서 뜬 영역의 타일(바닥 층은 floorBlocks)
    private readonly List<TileBase[]> sideBlocks = new List<TileBase[]>(4);
    private int[] copyRowStamps = new int[0];
    private int copyRowStamp;
    // 줄 하나를 처음 잡고 메쉬로 올리는 일은 칸 하나를 쓰는 일의 약 40배다(실측 2026-12-01: 칸 약 0.2, 줄 5 ~ 8마이크로초).
    private const float CopyRowWeight = 40f;
    // 층 하나를 시작하는 일(재질 맞추기)은 칸 약 500개 몫이다(실측: 층당 0.1ms 안팎).
    private const float CopyJobStartWeight = 500f;
    // 마지막 Tick에는 복제층 보이기(약 1ms)가 겹친다. 그만큼 옮겨 쓰기를 덜 맡긴다.
    private const float CopyShowWeight = 4500f;
    // 타일이 애니메이션인지 최근에 물어본 것 몇 개(같은 타일이 이어서 나오므로 사전을 매번 뒤지지 않는다)
    private readonly TileBase[] animatedRecentTiles = new TileBase[8];
    private readonly bool[] animatedRecentFlags = new bool[8];
    private int animatedRecentNext;
    private bool bPreparing;
    // 옮겨 쓸 칸을 모으는 버퍼(CopyStep).
    private readonly List<Vector3Int> copyPositions = new List<Vector3Int>(4096);
    private readonly List<TileBase> copyTiles = new List<TileBase>(4096);
    private readonly List<Vector3Int> copyAnimatedCells = new List<Vector3Int>(1024);
    // 이번 프레임에 복제층마다 바꿀 칸(바닥 복제층별·테두리·틈 빛). Tick 끝에 층마다 한 번에 쓴다(FlushChanges).
    private readonly List<List<TileChangeData>> floorChanges = new List<List<TileChangeData>>(4);
    private readonly List<TileChangeData> outlineChanges = new List<TileChangeData>(512);
    private readonly List<TileChangeData> glowLeftChanges = new List<TileChangeData>(256);
    private readonly List<TileChangeData> glowRightChanges = new List<TileChangeData>(256);

    private readonly List<RippleCell> cells = new List<RippleCell>(2048);
    // cells와 같은 순서. 지금 그려 둔 높이(픽셀)와 아웃라인 단계. 바뀐 칸만 다시 쓴다.
    private short[] lastPixels = new short[0];
    private sbyte[] lastOutlineSteps = new sbyte[0];
    // 틈 빛: 지금 깔아 둔 띠 높이(왼쪽·오른쪽)와 그때의 칸 높이. 높이가 바뀐 칸과 그 앞 칸만 다시 계산한다.
    private sbyte[] lastGlowLeft = new sbyte[0];
    private sbyte[] lastGlowRight = new sbyte[0];
    private short[] glowPixels = new short[0];
    private bool[] glowDirty = new bool[0];
    private readonly List<int> glowDirtyOrders = new List<int>(256);
    // cells와 같은 순서. 지금 앞머리 줄(frontBand)에 든 칸인지. 바뀐 칸만 테두리·틈 빛을 다시 쓴다.
    private bool[] frontFlags = new bool[0];
    // 진원 꺼짐(slamDepth)이 닿는 칸 수(cells 앞쪽 - 진원 거리 순). 꺼짐이 끝난 뒤 한 번 더 제자리로 맞추면 bSlamSettled.
    private int slamCellCount;
    private bool bSlamSettled;
    // 이번 Tick의 진원 꺼짐 시간 몫(되튐 코사인·잦아듦 지수). 칸마다 같은 값이라 Tick마다 한 번만 구한다(꺼짐 중에만 유효).
    private float slamBounce;
    private float slamDecay;
    // 전조: 떠는 칸 수(cells 앞쪽 - 진원 거리 buildUpRadius 안), 지난 시간, 지금 떨림 차례(바뀔 때만 칸을 다시 쓴다).
    private int buildUpCellCount;
    private bool bBuildingUp;
    private float buildUpElapsed;
    private int buildUpStep;
    // 영역 칸 번호 → cells 순서(물결이 닿지 않는 칸은 -1). 이웃 칸 높이를 찾는다.
    private int[] orderOfIndex = new int[0];

    private Vector3 center;
    // 지진이 넘겨준 피해 범위(바닥 평면 거리). 0이면 없음 - 물결 높이·나무 떨림이 범위를 가르지 않는다.
    private float strikeRadius;
    // 켜면 물결이 닿는 거리를 피해 범위로 맞춘다(reachRadius를 무시 - 범위 밖 칸은 출렁이지 않고 나무도 떨지 않는다). 흑요 부적 I(씨앗) 지진.
    private bool bReachIsStrike;
    private float elapsed;
    private int nextCell;   // 아직 물결이 닿지 않은 첫 칸
    private int doneCell;   // 물결이 다 지나가지 않은 첫 칸
    private bool bPlaying;
    private Grid rippleGrid;
    // 복제층에 옮겨 그린 영역(월드). 이 안의 물체만 함께 출렁인다.
    private Rect regionRect;
    private readonly QuakeObjectRide objectRide = new QuakeObjectRide();
    // 복제층을 층 × 줄 메쉬로 대신 그린다(그림은 같고 그리기 준비만 싸다, 렌더링 전용). QuakeLiftStripRenderer 참고.
    private readonly QuakeLiftStripRenderer liftStrips = new QuakeLiftStripRenderer();
    // 복제층 타일맵에 쓰고 있는지. 줄 메쉬가 그리는 동안은 쓰지 않는다(false) - 타일 쓰기가 물결 갱신에서 가장 큰 몫이다.
    // 줄 메쉬를 못 쓰게 되면 그 순간의 상태로 타일맵을 되살려(ReviveLiftTilemaps) 타일맵으로 그린다.
    private bool bLiftTilemapsLive = true;
    private bool bRevivingLiftTilemaps;
    // 물체 출렁임은 전조 첫 Tick(전조가 없으면 물결 첫 Tick)에 시작한다. 시작하는 프레임의 일(복제층 옮겨 쓰기)과 나눠 한 프레임이 무거워지지 않게 한다.
    // 물체 모으기는 진원에서 가까운 것부터 Tick마다 조금씩 한다(QuakeObjectRide) - 전조 동안 미리 모아 터지는 프레임이 무거워지지 않는다.
    // 물결이 돌기 전에는 칸 높이가 모두 0으로 읽혀(PixelsAt) 물체가 움직이지 않는다.
    private bool bObjectRidePending;
    private bool bObjectRideStarted;
    // 지금 높이가 0이 아닐 수 있는 칸의 거리 범위(바닥 평면 거리, Tick마다 갱신). 이 밖의 칸은 모두 제자리(0)다. 비었으면 min > max.
    private float posedKeyMin = float.PositiveInfinity;
    private float posedKeyMax = float.NegativeInfinity;
    // 물결이 끝나 숨겨 둔 복제층을 비우는 일(HideLifts). Tick마다 하나씩 한다.
    private readonly List<ClearJob> pendingClears = new List<ClearJob>(32);

    public bool IsPlaying => bPlaying;

    /// <summary>시작했지만 아직 복제층을 옮겨 쓰는 중이라 물결이 퍼지기 전(화면은 실제 층 그대로).</summary>
    public bool IsPreparing => bPreparing;

    /// <summary>복제층 준비가 끝나고 터지기 전 전조(진원 둘레 칸이 잘게 떤다) 중. 끝나는 Tick에 물결이 시작된다.</summary>
    public bool IsBuildingUp => bBuildingUp;

    /// <summary>전조가 지난 비율(0~1). 전조 중이 아니면 0.</summary>
    public float BuildUpProgress => bBuildingUp ? Mathf.Clamp01(buildUpElapsed / Mathf.Max(0.01f, settings.buildUpSeconds)) : 0f;

    /// <summary>물결을 준비하거나 돌고 있거나, 끝난 복제층을 아직 비우는 중(이때도 Tick을 불러야 한다).</summary>
    public bool IsBusy => bPreparing || bBuildingUp || bPlaying || pendingClears.Count > 0;

    /// <summary>진원(월드).</summary>
    public Vector3 Center => center;

    /// <summary>물결이 시작된 뒤 지난 시간(게임 초). 돌지 않으면 0.</summary>
    public float Elapsed => bPlaying ? elapsed : 0f;

    /// <summary>지금 앞머리가 닿은 거리(바닥 평면 거리). 돌지 않으면 0.</summary>
    public float FrontRadius => bPlaying ? elapsed * Mathf.Max(0.1f, settings.frontSpeed) : 0f;

    /// <summary>앞머리가 물결이 닿는 칸 끝(바닥 평면 거리)에 이르는 거리. 물결 칸이 없으면 0.</summary>
    public float ReachRadius => cells.Count > 0 ? cells[cells.Count - 1].key : 0f;

    /// <summary>
    /// _world(지면 위치)가 선 칸에 앞머리가 닿은 뒤 지난 시간(게임 초). 아직 안 닿았으면 음수,
    /// 물결이 돌지 않거나 물결이 닿지 않는 칸(물·영역 밖)이면 float.NegativeInfinity.
    /// </summary>
    public float FrontAgeAt(Vector3 _world)
    {
        int order = OrderAt(_world);
        if (order < 0) return float.NegativeInfinity;

        return elapsed - cells[order].key / Mathf.Max(0.1f, settings.frontSpeed);
    }

    /// <summary>_world가 물결이 닿는 바닥 칸 위인지(물·영역 밖이 아닌지). 물결이 돌 때만 true.</summary>
    public bool IsRippleGround(Vector3 _world) => OrderAt(_world) >= 0;

    /// <summary>IsRippleGround와 PixelsAt을 칸 한 번 찾기로 한다. 물결이 닿는 바닥 칸이면 그 칸의 지금 높이(픽셀)와 true.</summary>
    public bool TryGetRipplePixels(Vector3 _world, out int _pixels)
    {
        int order = OrderAt(_world);
        _pixels = order < 0 ? 0 : lastPixels[order];
        return order >= 0;
    }

    /// <summary>PixelsAt과 FrontAgeAt을 칸 한 번 찾기로 한다. 같은 자리로 두 함수를 따로 부른 것과 같은 값이다.</summary>
    public void SampleAt(Vector3 _world, out int _pixels, out float _frontAge)
    {
        int order = OrderAt(_world);
        if (order < 0)
        {
            _pixels = 0;
            _frontAge = float.NegativeInfinity;
            return;
        }

        _pixels = lastPixels[order];
        _frontAge = elapsed - cells[order].key / Mathf.Max(0.1f, settings.frontSpeed);
    }

    /// <summary>
    /// 앞머리가 지난 지 _seconds가 안 된 칸의 거리(key) 범위. FrontAgeAt이 0 이상 _seconds 미만인 칸은 모두 이 범위 안에 있다
    /// (나이 = 흐른 시간 - 거리 / 앞머리 속도). 물결이 돌지 않으면 빈 범위.
    /// </summary>
    public void GetFrontKeyWindow(float _seconds, out float _min, out float _max)
    {
        if (false == bPlaying)
        {
            _min = float.PositiveInfinity;
            _max = float.NegativeInfinity;
            return;
        }

        float speed = Mathf.Max(0.1f, settings.frontSpeed);
        _min = (elapsed - _seconds) * speed;
        _max = elapsed * speed;
    }

    private int OrderAt(Vector3 _world)
    {
        if (false == bPlaying || null == rippleGrid) return -1;

        Vector3Int cell = rippleGrid.WorldToCell(_world);
        int x = cell.x - region.xMin;
        int y = cell.y - region.yMin;
        if (x < 0 || y < 0 || x >= region.size.x || y >= region.size.y) return -1;

        return orderOfIndex[x + y * region.size.x];
    }

    public void Initialize(QuakeTileRippleSettings _settings)
    {
        settings = _settings ?? new QuakeTileRippleSettings();
        SetOverheat(false);
        ClearTreeShake();
    }

    /// <summary>
    /// 다음 물결(Begin·Prewarm)을 새 게임+ 과열 지진(true - 푸른 테두리·틈 빛 셰이더)으로 낼지, 일반 모드 지진(false - 원래 색)으로 낼지 정한다.
    /// Begin 앞에 부른다. 틈 빛 재질은 복제층이 보이기 시작할 때(ApplyGlowMaterial) 이 값으로 맞춘다.
    /// </summary>
    public void SetOverheat(bool _bOverheat)
    {
        bOverheat = _bOverheat;
        outlineColor = _bOverheat ? settings.overheatOutlineColor : settings.outlineColor;
        frontOutlineColor = _bOverheat ? settings.overheatFrontOutlineColor : settings.frontOutlineColor;
    }

    /// <summary>
    /// 물결을 시작한다. _floor·_water·_shore는 실제 시각 타일맵 묶음(TileMapGenerator.GetVisualTilemapsForRun과 같은 순서),
    /// _grid는 그 그리드, _viewRect는 지금 화면(월드). 이미 돌던 물결은 바로 끝내고 새로 시작한다.
    /// 물결이 닿을 바닥이 없으면 false. 물결은 복제층을 다 옮겨 쓴 Tick부터 퍼진다(IsPreparing, [시작 준비]).
    /// _strikeRadius(바닥 평면 거리)를 넘기면 그 안은 크게, 바깥은 낮게 출렁이고 안쪽 나무만 튄다. 0이면 범위를 가르지 않는다.
    /// _bReachIsStrike면 바깥은 출렁이지 않는다 - 물결(앞머리 줄·흙먼지·물체 튐 포함)과 나무 떨림이 피해 범위 끝에서 멈춘다.
    /// </summary>
    public bool Begin(Grid _grid, List<Tilemap> _floor, List<Tilemap> _water, List<Tilemap> _shore, Vector3 _center, Rect _viewRect, float _strikeRadius = 0f, bool _bReachIsStrike = false)
    {
        Stop();
        // 지난 영역을 마저 비운다. 새 영역이 달라 덮어쓰지 못한 칸이 남으면 안 된다.
        FinishClears();
        if (null == _grid) return false;

        BindLayers(_floor, _water, _shore);
        if (floorLayers.Count == 0) return false;
        if (false == EnsureLifts(_grid.transform)) return false;

        center = _center;
        strikeRadius = Mathf.Max(0f, _strikeRadius);
        bReachIsStrike = _bReachIsStrike && strikeRadius > 0f;
        rippleGrid = _grid;
        BuildRegion(_grid, _viewRect);
        ReadFloorBlocks();
        BuildCells();
        if (cells.Count == 0) return false;

        // 옮겨 쓰는 동안은 숨겨 둔다. 새로 만든 복제층(EnsureLifts)은 렌더러가 켜진 채라, 그대로 두면 반쯤 쓴 층이 보인다.
        SetLiftsVisible(false);
        BuildCopyJobs();
        BeginLiftStrips();
        PlanEvenCopy();
        bPreparing = true;
        return true;
    }

    /// <summary>
    /// [미리 준비] 물결의 시작 준비(복제층 만들기, 영역 타일 옮겨 쓰기, 물체 모으기 첫 몫)를 화면에 내지 않고 한 번 돌린 뒤 바로 끝낸다.
    /// 게임을 켠 뒤 첫 물결에서만 더 드는 준비 비용(실측 2026-11-26: 옮겨 쓰기 첫 프레임과 전조 첫 프레임이 각각 10ms쯤 더 무겁다)을
    /// 화면이 가려진 로딩 시점으로 옮긴다. 복제층은 내내 숨겨져 있고 끝나면 비워져, 준비 중에 끊긴 물결을 다 비운 뒤와 같은 상태다
    /// (실제 층·물체·게임 상태는 건드리지 않는다). 물결이 돌거나 복제층을 비우는 중이면 아무것도 하지 않는다.
    /// _viewRect는 물결이 처음 일어날 만한 화면(보통 시작 지점 둘레)이다.
    /// </summary>
    public void Prewarm(Grid _grid, List<Tilemap> _floor, List<Tilemap> _water, List<Tilemap> _shore, Vector3 _center, Rect _viewRect)
    {
        if (IsBusy) return;

        // 로딩 중이다. 타일 표를 여기서 떠 둔다(ReadBlock) - 아래의 Begin과 옮겨 쓰기가 층마다 한 번씩 읽는다.
        bBuildTileSheets = true;
        if (false == Begin(_grid, _floor, _water, _shore, _center, _viewRect))
        {
            bBuildTileSheets = false;
            // 물결이 닿을 바닥이 없었다. 새로 만든 복제층이 있으면(렌더러가 켜진 채다) 숨겨 둔다.
            SetLiftsVisible(false);
            return;
        }

        // 옮겨 쓰기를 끝까지 한다(복제층은 Begin이 숨겨 두었다). 부를 때마다 칸이나 층이 넘어가므로 반드시 끝난다.
        bool bCopied = CopyStep();
        while (false == bCopied) bCopied = CopyStep();
        bBuildTileSheets = false;

        // 물체 모으기도 첫 몫만 돌려 둔다. 모은 것은 아래 Stop에서 모두 돌려놓는다.
        if (NeedsObjectRide)
        {
            BeginObjectRide();
            objectRide.PrewarmGather();
        }

        // 준비 중에 끊긴 물결과 같은 길로 끝낸다: 복제층을 숨긴 채 비울 차례에 올리고(Stop) 바로 다 비운다.
        Stop();
        FinishClears();
    }

    /// <summary>
    /// 물결이 돌거나 끝난 복제층을 비우는 중이면(IsBusy) 매 프레임 부른다(게임 시간).
    /// 물결이 다 지나가면 복제층을 숨기고 false를 돌려준다. 그 뒤 부를 때마다 숨긴 복제층을 한 층씩 비운다.
    /// </summary>
    public bool Tick(float _deltaTime)
    {
        if (bPreparing)
        {
            if (NeedsLiftTilemapRevive) ReviveLiftTilemaps();
            if (false == CopyStep()) return true;
            // 옮겨 쓰는 중에 줄 메쉬를 못 쓰게 됐다. 타일맵에 처음부터 다시 옮겨 쓴다(빈 복제층을 보이지 않는다).
            if (NeedsLiftTilemapRevive)
            {
                ReviveLiftTilemaps();
                return true;
            }

            // 다 옮겨 썼다. 이 프레임부터 복제층이 보이고(아직 모든 칸이 제자리) 전조가 있으면 전조, 없으면 다음 Tick부터 물결이 퍼진다.
            bPreparing = false;
            ApplyGlowMaterial();
            SetLiftsVisible(true);

            bObjectRidePending = NeedsObjectRide;
            if (settings.buildUpSeconds > 0f && buildUpCellCount > 0)
            {
                bBuildingUp = true;
                buildUpElapsed = 0f;
                buildUpStep = -1;
                return true;
            }

            StartPlaying();
            return true;
        }

        if (NeedsLiftTilemapRevive && (bBuildingUp || bPlaying)) ReviveLiftTilemaps();

        if (bBuildingUp)
        {
            if (bObjectRidePending) BeginObjectRide();

            buildUpElapsed += _deltaTime;
            if (buildUpElapsed < settings.buildUpSeconds)
            {
                TrembleStep();
                objectRide.Tick(_deltaTime);
                return true;
            }

            // 전조 끝: 떨던 칸을 제자리로 돌리고 이 프레임부터 물결을 시작한다(첫 Tick은 아래에서 바로 돈다 - 앞머리 0).
            for (int i = 0; i < buildUpCellCount; i++) RestCell(i);
            bBuildingUp = false;
            StartPlaying();
        }

        if (false == bPlaying)
        {
            ClearOnePending();
            return false;
        }

        if (bObjectRidePending) BeginObjectRide();

        float previousElapsed = elapsed;
        elapsed += _deltaTime;
        UpdateGlowFlash(previousElapsed);
        float length = RippleLength;
        float front = elapsed * Mathf.Max(0.1f, settings.frontSpeed);

        while (nextCell < cells.Count && cells[nextCell].key <= front) nextCell++;

        // 진원 꺼짐 동안은 앞머리가 아직 닿지 않은 진원 둘레 칸도 움직인다. 꺼짐이 끝난 첫 Tick에 한 번 더 돌아 제자리(0)로 맞춘다.
        int poseEnd = nextCell;
        if (false == bSlamSettled)
        {
            poseEnd = Mathf.Max(nextCell, slamCellCount);
            if (elapsed >= SlamEndSeconds) bSlamSettled = true;
        }

        if (settings.slamDepth > 0f && elapsed < SlamEndSeconds)
        {
            slamBounce = Mathf.Cos(Mathf.PI * elapsed / Mathf.Max(0.02f, settings.slamBounceSeconds));
            slamDecay = Mathf.Exp(-elapsed / Mathf.Max(0.02f, settings.slamDecaySeconds));
        }

        for (int i = doneCell; i < poseEnd; i++)
        {
            float distance = front - cells[i].key;
            if (distance >= length)
            {
                if (i == doneCell) doneCell++;
                RestCell(i);
                continue;
            }

            PoseCell(i, distance, length);
        }

        // doneCell 앞은 모두 제자리로 돌렸고, poseEnd부터는 아직 움직이지 않았다(칸은 거리순).
        posedKeyMin = doneCell < cells.Count ? cells[doneCell].key : float.PositiveInfinity;
        posedKeyMax = poseEnd > 0 ? cells[Mathf.Min(poseEnd, cells.Count) - 1].key : float.NegativeInfinity;

        FlushGlow();
        FlushChanges();
        objectRide.Tick(_deltaTime);
        if (settings.treeShake) Shader.SetGlobalVector(QuakeShakeAId, new Vector4(center.x, center.y, front, strikeRadius));

        if (doneCell < cells.Count) return true;

        Stop();
        return false;
    }

    /// <summary>물결 시작(전조가 끝났거나 전조가 없을 때). 이 Tick부터 앞머리가 퍼진다.</summary>
    private void StartPlaying()
    {
        elapsed = 0f;
        nextCell = 0;
        doneCell = 0;
        bSlamSettled = 0 == slamCellCount;
        bPlaying = true;
        posedKeyMin = float.PositiveInfinity;
        posedKeyMax = float.NegativeInfinity;
        BeginTreeShake();
        // 나무 셰이더가 루트 z에 담긴 옮긴 높이를 풀게 한다(QuakeObjectRide [나무]). 물체 출렁임은 전조 때 이미 시작했거나 이 Tick에 시작한다.
        if (NeedsObjectRide) Shader.SetGlobalVector(QuakeShakeDId, new Vector4(1f, 0f, 0f, 0f));
    }

    // 물체 출렁임이 필요한지. 물체를 칸 높이만큼 옮기지 않아도(rideObjects 꺼짐) 맞은 나무가 튀려면 나무를 그리는 동안 높이를 담아야 한다.
    private bool NeedsObjectRide => settings.rideObjects || TreePopEnabled || settings.objectPop;

    private void BeginObjectRide()
    {
        bObjectRidePending = false;
        if (bObjectRideStarted) return;

        bObjectRideStarted = true;
        if (settings.objectPop) objectRide.ConfigurePop(settings.objectPopHeight, settings.characterPopHeight, settings.objectPopSeconds, settings.characterSquash, settings.characterSquashSeconds);
        else objectRide.ConfigurePop(0f, 0f, settings.objectPopSeconds, 0f, settings.characterSquashSeconds);
        objectRide.Begin(this, regionRect, center, settings.rideObjects, TreePopEnabled ? settings.treePopHeight : 0f, settings.treePopSeconds);
    }

    /// <summary>지금 높이가 0이 아닐 수 있는 칸의 거리 범위(바닥 평면 거리). 이 밖의 칸은 PixelsAt이 0이다. 비었으면 _min > _max.</summary>
    public void GetPosedKeyRange(out float _min, out float _max)
    {
        if (bPlaying)
        {
            _min = posedKeyMin;
            _max = posedKeyMax;
            return;
        }

        _min = float.PositiveInfinity;
        _max = float.NegativeInfinity;
    }

    /// <summary>
    /// 전조 떨림 한 번. buildUpTrembleHz마다 진원 둘레 칸 높이를 칸마다 다른 작은 값(최대 buildUpTremblePixels픽셀)으로 바꾼다.
    /// 터지기 직전으로 갈수록 커지고, 진원에서 멀수록 작다. 진원 둘레(calmRadius)는 캐릭터 발이 묻히지 않게 떨지 않는다.
    /// 값은 칸 번호·떨림 차례로 정해지는 해시라 게임 난수를 쓰지 않는다.
    /// </summary>
    private void TrembleStep()
    {
        int step = Mathf.FloorToInt(buildUpElapsed * Mathf.Max(1f, settings.buildUpTrembleHz));
        if (step == buildUpStep) return;
        buildUpStep = step;

        float ramp = Mathf.Clamp01(buildUpElapsed / Mathf.Max(0.01f, settings.buildUpSeconds));
        ramp = 0.35f + 0.65f * ramp * ramp;
        float radius = Mathf.Max(0.5f, settings.buildUpRadius);
        float calm = Mathf.Max(0f, settings.calmRadius);

        for (int i = 0; i < buildUpCellCount; i++)
        {
            float key = cells[i].key;
            float rise = calm > 0f ? Mathf.SmoothStep(0f, 1f, key / calm) : 1f;
            float reach = 1f - key / radius;
            float amplitude = settings.buildUpTremblePixels * ramp * rise * reach;

            uint hash = (uint)cells[i].index * 2654435761u ^ (uint)(step + 1) * 2246822519u;
            hash ^= hash >> 15;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            float noise = (hash & 0xFFFF) / 32767.5f - 1f;

            short pixels = (short)Mathf.RoundToInt(noise * amplitude);
            if (pixels == lastPixels[i]) continue;

            lastPixels[i] = pixels;
            QueueHeight(i);
        }

        FlushGlow();
        FlushChanges();
    }

    /// <summary>바로 끝낸다(복제층을 숨겨 실제 층만 보이게 한다). 맵을 새로 깔거나 던전을 떠날 때도 부른다.</summary>
    public void Stop()
    {
        if (false == bPlaying && false == bPreparing && false == bBuildingUp) return;

        // 준비 중이었으면 복제층은 아직 숨겨져 있고, 그때까지 옮겨 쓴 칸만 비운다(liftWritten).
        bPreparing = false;
        bBuildingUp = false;
        bPlaying = false;
        bObjectRidePending = false;
        bObjectRideStarted = false;
        objectRide.Stop();
        ClearTreeShake();
        HideLifts();
    }

    /// <summary>
    /// 지진에 맞은 나무(TreeObj 루트)를 알린다. 물결 위 물체로 함께 출렁이는 중이면 그리는 동안 위로 한 번 튄다(QuakeObjectRide).
    /// 물결이 돌지 않으면(준비 중·끝남) 무시한다.
    /// </summary>
    public void MarkStruck(Transform _target)
    {
        if (bPlaying) objectRide.MarkStruck(_target);
    }

    // 지진에 맞은 나무가 튀는지(나무 떨림 설정의 일부).
    private bool TreePopEnabled => settings.treeShake && settings.treePopHeight > 0f;

    /// <summary>나무 셰이더 떨림을 켠다. 물결 동안 바뀌지 않는 값은 여기서 한 번만 넘기고, 앞머리(A)는 Tick마다 넘긴다.</summary>
    private void BeginTreeShake()
    {
        if (false == settings.treeShake) return;

        Shader.SetGlobalVector(QuakeShakeAId, new Vector4(center.x, center.y, 0f, strikeRadius));
        // 물결이 피해 범위 끝에서 멈추면(bReachIsStrike) 나무 떨림도 범위 경계에서 딱 끊는다(경계 폭을 최소로 - 맞는 나무만 떤다).
        float shakeReach = bReachIsStrike ? strikeRadius : settings.reachRadius;
        float shakeEdge = bReachIsStrike ? 0.01f : settings.strikeEdge;
        Shader.SetGlobalVector(QuakeShakeBId, new Vector4(1f, Mathf.Max(0.1f, settings.frontSpeed), Mathf.Max(0.1f, shakeReach), Mathf.Max(0.01f, shakeEdge)));
        Shader.SetGlobalVector(QuakeShakeCId, new Vector4(settings.treeShiverDegrees, settings.treeShiverOutsideDegrees, settings.treeShiverSeconds, settings.treeShiverHz));
        Shader.SetGlobalVector(QuakeShakeEId, new Vector4(settings.treeLeanDegrees, 0f, 0f, 0f));
    }

    /// <summary>
    /// 나무 셰이더 지진 상태를 끈다(떨림 세기 0, 물결 높이 풀기 꺼짐 - 셰이더가 버텍스를 그대로 돌려준다).
    /// 연출 도중 시스템이 꺼질 때(씬 정리·에디터 플레이 종료)도 부른다. 전역값은 씬이 바뀌어도 남는다.
    /// </summary>
    public static void ClearTreeShake()
    {
        Shader.SetGlobalVector(QuakeShakeBId, Vector4.zero);
        Shader.SetGlobalVector(QuakeShakeDId, Vector4.zero);
        Shader.SetGlobalVector(QuakeShakeEId, Vector4.zero);
    }

    /// <summary>_world(지면 위치)가 선 칸의 지금 높이(픽셀, 위가 +). 물결이 닿지 않는 칸·물 칸·영역 밖은 0.</summary>
    public int PixelsAt(Vector3 _world)
    {
        int order = OrderAt(_world);
        return order < 0 ? 0 : lastPixels[order];
    }

    // // 내부

    private void BindLayers(List<Tilemap> _floor, List<Tilemap> _water, List<Tilemap> _shore)
    {
        CollectVisible(_floor, floorLayers);
        CollectVisible(_water, waterLayers);
        CollectVisible(_shore, shoreLayers);
    }

    /// <summary>
    /// 렌더러가 켜져 있고 스텐실 재질이 아닌 층만 고른다. 스텐실은 실제 층이 제자리에서 그대로 맞다.
    /// 바닥·물 층은 줄 메쉬(TileRowStripRenderer)가 대신 그리는 동안 원래 렌더러가 꺼져 있지만 화면에는 보이는 층이라 함께 고른다.
    /// </summary>
    private static void CollectVisible(List<Tilemap> _from, List<Tilemap> _into)
    {
        _into.Clear();
        if (null == _from) return;

        for (int i = 0; i < _from.Count; i++)
        {
            Tilemap layer = _from[i];
            if (null == layer) continue;

            TilemapRenderer renderer = layer.GetComponent<TilemapRenderer>();
            if (null == renderer || (false == renderer.enabled && false == TileRowStripRenderer.IsDrawing(layer))) continue;

            Material material = renderer.sharedMaterial;
            if (null != material && null != material.shader && material.shader.name.Contains("Stencil")) continue;

            _into.Add(layer);
        }
    }

    /// <summary>
    /// 복제층을 (처음, 또는 그리드가 바뀌었을 때) 만든다. 실제 층과 앞뒤 순서가 같도록, 정렬 순서가 같은 층은 같은 순서를,
    /// 다른 층은 그 차례대로 모든 실제 타일 층보다 위의 번호를 준다(바닥·물은 같은 번호라 칸 위치로 앞뒤가 섞인다).
    /// 아웃라인과 바닥 위 장식은 바닥 블록과 같은 번호에 아주 조금 앞으로 놓아 칸마다 섞는다.
    /// </summary>
    private bool EnsureLifts(Transform _gridTransform)
    {
        if (null != liftParent && liftParent == _gridTransform && null != outlineLift && null != glowLeftLift && null != glowRightLift && LiftsMatchSources()) return true;

        DestroyLifts();

        int highestOrder = int.MinValue;
        HighestOrder(floorLayers, ref highestOrder);
        HighestOrder(waterLayers, ref highestOrder);
        HighestOrder(shoreLayers, ref highestOrder);
        if (int.MinValue == highestOrder) return false;

        // 실제 정렬 순서 → 복제층 정렬 순서. 순서값이 작은 것부터 highestOrder + 1, + 2 ...
        List<int> orders = new List<int>(8);
        AddOrders(floorLayers, orders);
        AddOrders(waterLayers, orders);
        AddOrders(shoreLayers, orders);
        orders.Sort();

        CreateLifts(floorLayers, floorLifts, orders, highestOrder);
        CreateLifts(waterLayers, waterLifts, orders, highestOrder);
        CreateLifts(shoreLayers, shoreLifts, orders, highestOrder);

        Tilemap ground = floorLayers[0];
        Tilemap groundLift = floorLifts[0];
        int groundOrder = groundLift.GetComponent<TilemapRenderer>().sortingOrder;

        outlineLift = CreateLift(ground, ground.GetComponent<TilemapRenderer>(), groundOrder, "QuakeRippleOutline");
        outlineLift.transform.localPosition += new Vector3(0f, -SortNudge, 0f);

        // 틈 빛: 제 칸 바닥·테두리 다음, 제 칸 장식보다 먼저(돌이 틈 앞을 가린다). 재질은 시작할 때 물 복제층 것으로 맞춘다(ApplyGlowMaterial).
        glowLeftLift = CreateLift(ground, ground.GetComponent<TilemapRenderer>(), groundOrder, "QuakeRippleGlowLeft");
        glowLeftLift.transform.localPosition += new Vector3(0f, -1.5f * SortNudge, 0f);
        glowRightLift = CreateLift(ground, ground.GetComponent<TilemapRenderer>(), groundOrder, "QuakeRippleGlowRight");
        glowRightLift.transform.localPosition += new Vector3(0f, -1.5f * SortNudge, 0f);

        // 장식 층: 바닥 자리에 두고(정렬은 칸 자리) 비켜 놓인 만큼은 피벗으로 그린다.
        floorLiftOffsets.Clear();
        floorLiftOffsets.Add(Vector2Int.zero);
        for (int l = 1; l < floorLifts.Count; l++)
        {
            Vector3 offset = floorLayers[l].transform.localPosition - ground.transform.localPosition;
            floorLiftOffsets.Add(new Vector2Int(Mathf.RoundToInt(offset.x * PixelsPerUnit), Mathf.RoundToInt(offset.y * PixelsPerUnit)));
            floorLifts[l].transform.localPosition = groundLift.transform.localPosition + new Vector3(0f, -2f * SortNudge, 0f);
            floorLifts[l].GetComponent<TilemapRenderer>().sortingOrder = groundOrder;
        }

        floorChanges.Clear();
        for (int l = 0; l < floorLifts.Count; l++) floorChanges.Add(new List<TileChangeData>(512));

        liftParent = _gridTransform;
        return true;
    }

    private bool LiftsMatchSources()
    {
        return LiftsMatch(floorLayers, floorLifts) && LiftsMatch(waterLayers, waterLifts) && LiftsMatch(shoreLayers, shoreLifts);
    }

    private static bool LiftsMatch(List<Tilemap> _sources, List<Tilemap> _lifts)
    {
        if (_sources.Count != _lifts.Count) return false;
        for (int i = 0; i < _lifts.Count; i++)
        {
            if (null == _lifts[i]) return false;
        }

        return true;
    }

    private static void AddOrders(List<Tilemap> _layers, List<int> _orders)
    {
        for (int i = 0; i < _layers.Count; i++)
        {
            int order = _layers[i].GetComponent<TilemapRenderer>().sortingOrder;
            if (false == _orders.Contains(order)) _orders.Add(order);
        }
    }

    private static int LiftOrder(int _sourceOrder, List<int> _orders, int _highestOrder)
    {
        return _highestOrder + 1 + _orders.IndexOf(_sourceOrder);
    }

    private static void CreateLifts(List<Tilemap> _sources, List<Tilemap> _lifts, List<int> _orders, int _highestOrder)
    {
        _lifts.Clear();
        for (int i = 0; i < _sources.Count; i++)
        {
            TilemapRenderer renderer = _sources[i].GetComponent<TilemapRenderer>();
            _lifts.Add(CreateLift(_sources[i], renderer, LiftOrder(renderer.sortingOrder, _orders, _highestOrder), "QuakeRippleLift_" + _sources[i].name));
        }
    }

    private static Tilemap CreateLift(Tilemap _source, TilemapRenderer _sourceRenderer, int _order, string _name)
    {
        GameObject go = new GameObject(_name);
        go.transform.SetParent(_source.transform.parent, false);
        go.transform.localPosition = _source.transform.localPosition;
        go.transform.localRotation = _source.transform.localRotation;
        go.transform.localScale = _source.transform.localScale;

        Tilemap tilemap = go.AddComponent<Tilemap>();
        tilemap.orientation = _source.orientation;
        tilemap.orientationMatrix = _source.orientationMatrix;
        tilemap.tileAnchor = _source.tileAnchor;
        tilemap.color = _source.color;

        TilemapRenderer renderer = go.AddComponent<TilemapRenderer>();
        renderer.sharedMaterial = _sourceRenderer.sharedMaterial;
        renderer.sortingLayerID = _sourceRenderer.sortingLayerID;
        renderer.sortingOrder = _order;
        renderer.sortOrder = _sourceRenderer.sortOrder;
        renderer.maskInteraction = _sourceRenderer.maskInteraction;
        // 칸마다 따로 정렬해야 솟은 칸과 이웃 칸의 앞뒤가 맞는다.
        renderer.mode = TilemapRenderer.Mode.Individual;
        return tilemap;
    }

    private static void HighestOrder(List<Tilemap> _layers, ref int _order)
    {
        for (int i = 0; i < _layers.Count; i++)
        {
            int order = _layers[i].GetComponent<TilemapRenderer>().sortingOrder;
            if (order > _order) _order = order;
        }
    }

    private void DestroyLifts()
    {
        liftStrips.Dispose();
        DestroyAll(floorLifts);
        DestroyAll(waterLifts);
        DestroyAll(shoreLifts);
        if (null != outlineLift) DestroyObject(outlineLift.gameObject);
        if (null != glowLeftLift) DestroyObject(glowLeftLift.gameObject);
        if (null != glowRightLift) DestroyObject(glowRightLift.gameObject);
        outlineLift = null;
        glowLeftLift = null;
        glowRightLift = null;
        liftParent = null;
        pendingClears.Clear();
        liftWritten.Clear();

        foreach (Material copy in liftMaterials.Values)
        {
            if (null != copy) DestroyObject(copy);
        }

        liftMaterials.Clear();

        if (null != glowMaterial) DestroyObject(glowMaterial);
        glowMaterial = null;
    }

    private static void DestroyAll(List<Tilemap> _lifts)
    {
        for (int i = 0; i < _lifts.Count; i++)
        {
            if (null != _lifts[i]) DestroyObject(_lifts[i].gameObject);
        }

        _lifts.Clear();
    }

    private static void DestroyObject(UnityEngine.Object _object)
    {
        if (Application.isPlaying) UnityEngine.Object.Destroy(_object);
        else UnityEngine.Object.DestroyImmediate(_object);
    }

    /// <summary>화면(+여유) 사각형이 덮는 칸의 최소 사각형(칸 좌표). 그리드 밖 바다(외곽 물)도 그대로 포함한다.</summary>
    private void BuildRegion(Grid _grid, Rect _viewRect)
    {
        float margin = Mathf.Max(0f, settings.viewMargin);
        Rect rect = Rect.MinMaxRect(_viewRect.xMin - margin, _viewRect.yMin - margin, _viewRect.xMax + margin, _viewRect.yMax + margin);
        regionRect = rect;

        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        for (int c = 0; c < 4; c++)
        {
            Vector3 corner = new Vector3((c & 1) == 0 ? rect.xMin : rect.xMax, (c & 2) == 0 ? rect.yMin : rect.yMax, 0f);
            Vector3Int cell = _grid.WorldToCell(corner);
            if (cell.x < minX) minX = cell.x;
            if (cell.y < minY) minY = cell.y;
            if (cell.x > maxX) maxX = cell.x;
            if (cell.y > maxY) maxY = cell.y;
        }

        // 칸 중심은 칸 좌표의 1차식이다(아이소 그리드). 기준 칸과 x·y 한 칸 차이만 그리드에 묻는다.
        Vector3 zero = _grid.GetCellCenterWorld(Vector3Int.zero);
        cellStepX = _grid.GetCellCenterWorld(Vector3Int.right) - zero;
        cellStepY = _grid.GetCellCenterWorld(Vector3Int.up) - zero;

        // 모서리 칸이 반쯤 걸치는 경우를 위해 한 칸씩 더.
        region = new BoundsInt(minX - 1, minY - 1, 0, maxX - minX + 3, maxY - minY + 3, 1);
        cellOrigin = _grid.GetCellCenterWorld(region.min);

        regionCells = region.size.x * region.size.y;
        if (null == blockBuffer || blockBuffer.Length < regionCells)
        {
            blockBuffer = new TileBase[regionCells];
            floorBlocks.Clear();
        }

        while (floorBlocks.Count < floorLayers.Count) floorBlocks.Add(new TileBase[blockBuffer.Length]);
    }

    /// <summary>바닥 층마다 영역의 원래 타일을 뜬다(물결이 닿는 칸 고르기·높이 사본 고르기의 기준).</summary>
    private void ReadFloorBlocks()
    {
        for (int l = 0; l < floorLayers.Count; l++) ReadBlock(floorLayers[l], floorBlocks[l]);
    }

    /// <summary>
    /// 타일 층에서 영역의 타일을 뜬다(Tilemap.GetTilesBlockNonAlloc(region, _block)과 같은 결과).
    /// [타일 표] 본편 숲의 바닥 · 물 층은 타일을 다 깐 뒤로 타일이 바뀌지 않는다(그 두 층을 대신 그리는 줄 메쉬 TileRowStripRenderer와
    ///   같은 전제). 그래서 로딩 중 미리 준비(Prewarm) 때 그 층의 맵 전체를 한 번 떠 두고, 지진마다 그 표에서 영역만 베낀다.
    ///   타일맵에서 바로 뜨면 바닥 층 한 장이 지진을 거는 프레임에 1ms 넘게 든다(실측 2026-12-01: 영역 약 8,700칸에 1.1 ~ 1.7ms).
    /// [쓰는 조건] 줄 메쉬가 그 층을 그리고 있고, 표를 뜬 뒤로 줄 메쉬가 다시 만들어지지 않았고(BuildSerial), 타일맵의 칸 범위가 그대로일
    ///   때만 쓴다. 그 밖에는(장식 · 해안선 층, 마을, 미리 준비를 거치지 않은 맵) 타일맵에서 바로 뜬다.
    ///   장식 층은 쓰지 않는다 - 미리 준비 뒤에도 장식 타일이 더해진다(실측: 표에 없는 장식 타일이 지진 14번 중 11번에서 나왔다).
    ///   꺼낸 영역은 몇 칸을 실제 타일맵과 맞춰 보고, 다르면 그 표를 버리고 바로 뜬다(전제가 크게 깨졌을 때의 안전장치 - 드문 변화는 못 잡는다).
    /// </summary>
    private void ReadBlock(Tilemap _layer, TileBase[] _block)
    {
        TileSheet sheet = TileSheetOf(_layer);
        if (null != sheet && ReadFromSheet(sheet, _block)) return;

        _layer.GetTilesBlockNonAlloc(region, _block);
    }

    private TileSheet TileSheetOf(Tilemap _layer)
    {
        TileRowStripRenderer baseStrips = TileRowStripRenderer.Current;
        if (null == baseStrips || false == baseStrips.IsActive)
        {
            if (tileSheets.Count > 0) tileSheets.Clear();
            return null;
        }

        // 줄 메쉬가 대신 그리는 층(바닥 · 물)만 떠 둔다. 그 밖의 층은 플레이 중 타일이 바뀐다.
        if (false == TileRowStripRenderer.IsDrawing(_layer)) return null;

        TileSheet sheet = null;
        for (int s = 0; s < tileSheets.Count; s++)
        {
            if (ReferenceEquals(tileSheets[s].map, _layer))
            {
                sheet = tileSheets[s];
                break;
            }
        }

        BoundsInt cellBounds = _layer.cellBounds;
        BoundsInt bounds = new BoundsInt(cellBounds.xMin, cellBounds.yMin, 0, cellBounds.size.x, cellBounds.size.y, 1);
        if (null != sheet && sheet.bValid && sheet.serial == TileRowStripRenderer.BuildSerial && sheet.bounds == bounds) return sheet;
        if (false == bBuildTileSheets || bounds.size.x <= 0 || bounds.size.y <= 0) return null;

        if (null == sheet)
        {
            // 지난 맵의 표(타일맵이 없어졌다)는 버린다
            for (int s = tileSheets.Count - 1; s >= 0; s--)
            {
                if (null == tileSheets[s].map) tileSheets.RemoveAt(s);
            }

            sheet = new TileSheet { map = _layer };
            tileSheets.Add(sheet);
        }

        int count = bounds.size.x * bounds.size.y;
        if (sheet.tiles.Length < count) sheet.tiles = new TileBase[count];
        _layer.GetTilesBlockNonAlloc(bounds, sheet.tiles);
        sheet.bounds = bounds;
        sheet.serial = TileRowStripRenderer.BuildSerial;
        sheet.bValid = true;
        return sheet;
    }

    /// <summary>타일 표에서 영역을 _block에 베낀다(표 범위 밖은 빈 칸). 몇 칸을 실제 타일맵과 맞춰 보고 다르면 표를 버리고 false.</summary>
    private bool ReadFromSheet(TileSheet _sheet, TileBase[] _block)
    {
        int width = region.size.x;
        int height = region.size.y;
        BoundsInt bounds = _sheet.bounds;
        int sheetWidth = bounds.size.x;
        // 영역과 표가 겹치는 x 범위(영역 칸 번호)
        int xFirst = Mathf.Max(0, bounds.xMin - region.xMin);
        int xEnd = Mathf.Min(width, bounds.xMax - region.xMin);
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            int sheetY = region.yMin + y - bounds.yMin;
            if (sheetY < 0 || sheetY >= bounds.size.y || xEnd <= xFirst)
            {
                Array.Clear(_block, row, width);
                continue;
            }

            if (xFirst > 0) Array.Clear(_block, row, xFirst);
            Array.Copy(_sheet.tiles, sheetY * sheetWidth + (region.xMin + xFirst - bounds.xMin), _block, row + xFirst, xEnd - xFirst);
            if (xEnd < width) Array.Clear(_block, row + xEnd, width - xEnd);
        }

        // 영역에 고르게 흩은 몇 칸을 실제 타일맵과 맞춰 본다(칸은 지진마다 달라진다. 게임 난수는 쓰지 않는다).
        int cellCount = width * height;
        int stride = Mathf.Max(1, cellCount / TileSheetCheckCells);
        int start = (int)((uint)Time.frameCount * 2654435761u % (uint)stride);
        for (int i = start; i < cellCount; i += stride)
        {
            if (ReferenceEquals(_sheet.map.GetTile(CellOf(i)), _block[i])) continue;

            _sheet.bValid = false;
            return false;
        }

        return true;
    }

    /// <summary>
    /// 이번 물결의 복제층을 줄 메쉬 렌더러에 알린다. 본편 숲에서 바닥·물을 줄 메쉬로 그리는 동안에만 쓴다
    /// (같은 범위 - 마을은 복제층 타일맵 그대로). 줄 메쉬를 쓰는 물결은 복제층 타일맵에 쓰지 않는다.
    /// </summary>
    private void BeginLiftStrips()
    {
        bLiftTilemapsLive = true;
        TileRowStripRenderer baseStrips = TileRowStripRenderer.Current;
        if (false == liftStrips.Begin(region, null != baseStrips && baseStrips.IsActive)) return;

        // 같은 줄 안에서 그려지는 차례: 바닥 블록 → 물 → 테두리 → 틈 빛 → 장식(복제층의 앞뒤 밀림 순서, EnsureLifts)
        liftStrips.AddLayer(floorLifts[0], 0, false);
        for (int l = 0; l < waterLifts.Count; l++) liftStrips.AddLayer(waterLifts[l], 1, false);
        for (int l = 0; l < shoreLifts.Count; l++) liftStrips.AddLayer(shoreLifts[l], 1, false);
        liftStrips.AddLayer(outlineLift, 2, true);
        liftStrips.AddLayer(glowLeftLift, 3, true);
        liftStrips.AddLayer(glowRightLift, 4, true);
        for (int l = 1; l < floorLifts.Count; l++) liftStrips.AddLayer(floorLifts[l], Mathf.Min(4 + floorLifts.Count - l, QuakeLiftStripRenderer.SubSlots - 1), false);
        liftStrips.Seal();
        bLiftTilemapsLive = false == liftStrips.IsFeeding;
    }

    // 복제층 타일맵에 쓰지 않고 있는데 줄 메쉬도 못 쓰게 됐다(못 그리는 타일을 만났거나 오류).
    private bool NeedsLiftTilemapRevive => false == bLiftTilemapsLive && false == liftStrips.IsFeeding;

    /// <summary>
    /// 복제층 타일맵을 지금 물결 상태로 되살리고, 이 뒤로는 타일맵에 쓴다. 준비 중이면 옮겨 쓰기를 처음부터 다시 하게만 해 두고
    /// (이어지는 Tick들이 나눠 쓴다 - 물결은 그만큼 늦게 시작한다), 복제층이 이미 보이는 중이면 한 번에 다 옮겨 쓴 뒤
    /// 칸 높이·테두리·틈 빛을 지금 값대로 다시 깐다(한 프레임이 무겁다 - 줄 메쉬를 못 쓰게 된 드문 경우뿐이다).
    /// </summary>
    private void ReviveLiftTilemaps()
    {
        bLiftTilemapsLive = true;
        ClearChanges();
        liftWritten.Clear();
        copyJob = 0;
        copyCell = 0;
        // 다시 옮겨 쓰는 것은 예전 방식(Tick마다 CopyCostPerTick)으로 한다. 고르게 나눈 계획은 줄 메쉬가 받을 때의 일의 양으로 세운 것이다.
        bEvenCopy = false;
        if (bPreparing) return;

        // 줄 메쉬에는 이미 지금 상태가 들어 있다. 되살리는 동안의 쓰기는 타일맵에만 한다.
        bRevivingLiftTilemaps = true;
        bool bCopied = CopyStep();
        while (false == bCopied) bCopied = CopyStep();

        for (int i = 0; i < cells.Count; i++)
        {
            if (0 != lastPixels[i]) QueueHeight(i);

            Vector3Int cell = cells[i].cell;
            if (lastOutlineSteps[i] > 0)
            {
                Color color = frontFlags[i] ? frontOutlineColor : outlineColor;
                color.a *= lastOutlineSteps[i] / (float)OutlineSteps;
                outlineChanges.Add(new TileChangeData(cell, OffsetTile(OutlineTile, new Vector2Int(0, lastPixels[i])), color, Matrix4x4.identity));
            }

            if (false == bGlow) continue;
            if (lastGlowLeft[i] > 0) glowLeftChanges.Add(new TileChangeData(cell, OffsetTile(ModeGlowTile(lastGlowLeft[i], true), new Vector2Int(0, glowPixels[i])), Color.white, Matrix4x4.identity));
            if (lastGlowRight[i] > 0) glowRightChanges.Add(new TileChangeData(cell, OffsetTile(ModeGlowTile(lastGlowRight[i], false), new Vector2Int(0, glowPixels[i])), Color.white, Matrix4x4.identity));
        }

        WriteLiftChanges();
        bRevivingLiftTilemaps = false;
    }

    /// <summary>옮겨 쓸 층 차례를 세운다(물 → 해안선 → 바닥). 칸은 Tick마다 CopyStep이 나눠 쓴다.</summary>
    private void BuildCopyJobs()
    {
        if (null == propertyBlock) propertyBlock = new MaterialPropertyBlock();

        liftWritten.Clear();
        copyJobs.Clear();
        copyJob = 0;
        copyCell = 0;

        for (int l = 0; l < waterLayers.Count; l++) copyJobs.Add(new CopyJob { source = waterLayers[l], lift = waterLifts[l], floorLayer = -1 });
        for (int l = 0; l < shoreLayers.Count; l++) copyJobs.Add(new CopyJob { source = shoreLayers[l], lift = shoreLifts[l], floorLayer = -1 });
        for (int l = 0; l < floorLayers.Count; l++) copyJobs.Add(new CopyJob { source = floorLayers[l], lift = floorLifts[l], floorLayer = l, offsetPixels = floorLiftOffsets[l] });
    }

    /// <summary>
    /// 실제 층에서 뜬 영역의 비어 있지 않은 칸을 복제층에 이어서 쓴다(모든 층 합 CopyCostPerTick만큼). 다 옮겼으면 true.
    /// 층마다 처음 쓸 때 재질(속성 블록 포함)·색을 맞추고, 쓴 칸의 애니메이션 시간도 실제 층에 맞춘다.
    /// 장식 층은 비켜 놓인 만큼(offsetPixels) 피벗을 옮긴 사본으로 쓴다.
    /// </summary>
    private bool CopyStep()
    {
        if (bEvenCopy) return CopyStepEven();

        int budget = CopyCostPerTick;
        while (copyJob < copyJobs.Count)
        {
            CopyJob job = copyJobs[copyJob];
            if (0 == copyCell) BeginCopyJob(job);
            TileBase[] tiles = null != job.block ? job.block : (job.floorLayer >= 0 ? floorBlocks[job.floorLayer] : blockBuffer);

            copyPositions.Clear();
            copyTiles.Clear();
            copyAnimatedCells.Clear();
            int i = copyCell;
            for (; i < regionCells && budget > 0; i++)
            {
                if (null == tiles[i]) continue;

                Vector3Int cell = CellOf(i);
                copyPositions.Add(cell);
                copyTiles.Add(OffsetTile(tiles[i], job.offsetPixels));

                if (IsAnimated(job.source, tiles[i], cell))
                {
                    copyAnimatedCells.Add(cell);
                    budget -= AnimatedCopyCost;
                }
                else
                {
                    budget -= 1;
                }
            }

            copyCell = i;
            WriteCopied(job);

            // 이 층을 다 쓰기 전에 이번 몫이 끝났다.
            if (copyCell < regionCells) return false;

            copyJob++;
            copyCell = 0;
            if (budget <= 0) break;
        }

        return copyJob >= copyJobs.Count;
    }

    /// <summary>
    /// [고르게 나눠 옮기기] 줄 메쉬가 받는 물결의 옮겨 쓰기 계획을 세운다(Begin에서 한 번).
    /// [왜] 예전 방식은 Tick마다 칸 수(CopyCostPerTick)로 끊는다. 줄 메쉬에 쓸 때의 일은 칸 수보다 줄 수에 달려 있어서(줄마다 메쉬를 잡고
    ///   올린다), 칸은 적고 줄은 많은 층(물 · 해안선 · 장식)이 몰리는 첫 Tick과 마지막 Tick이 가운데 Tick의 서너 배로 무겁다
    ///   (실측 2026-12-01: 첫 준비 프레임 2.7 ~ 4.2ms, 가운데 0.8 ~ 1.4ms).
    /// [어떻게] Tick 수는 예전 방식이 썼을 수와 똑같이 둔다 - 물결이 시작되는 시점이 달라지면 안 된다. 그래서 예전 방식의 끊기를 칸을 쓰지 않고
    ///   그대로 흉내 내어 Tick 수를 세고(몫이 떨어진 채 칸이 남으면 Tick을 넘기는 것까지), 그 수에 층마다의 일의 양(칸 수 + 줄 수 × CopyRowWeight)을
    ///   고르게 나눈다. 옮기는 칸과 그 차례는 예전과 같고, 어느 Tick에 옮기는지만 다르다(복제층은 옮겨 쓰는 동안 숨겨져 있다).
    ///   물 · 해안선 층의 타일은 제 차례가 아니라 여기서 미리 뜬다(세려면 필요하다).
    /// 줄 메쉬가 받지 않는 물결(마을, 줄 메쉬로 못 그리는 물결)은 예전 방식 그대로다.
    /// </summary>
    private void PlanEvenCopy()
    {
        bEvenCopy = false;
        if (bLiftTilemapsLive || copyJobs.Count == 0) return;

        int side = 0;
        for (int j = 0; j < copyJobs.Count; j++)
        {
            CopyJob job = copyJobs[j];
            if (job.floorLayer >= 0)
            {
                job.block = floorBlocks[job.floorLayer];
            }
            else
            {
                while (sideBlocks.Count <= side) sideBlocks.Add(new TileBase[blockBuffer.Length]);
                if (sideBlocks[side].Length < regionCells) sideBlocks[side] = new TileBase[blockBuffer.Length];
                ReadBlock(job.source, sideBlocks[side]);
                job.block = sideBlocks[side];
                side++;
            }

            copyJobs[j] = job;
        }

        int width = region.size.x;
        int height = region.size.y;
        if (copyRowStamps.Length < width + height) copyRowStamps = new int[width + height];

        copyJobWeights.Clear();
        // 예전 방식(CopyStep)이 썼을 Tick 수. 첫 Tick이 돌고 있는 것으로 시작한다.
        int ticks = 1;
        int budget = CopyCostPerTick;
        float total = 0f;
        for (int j = 0; j < copyJobs.Count; j++)
        {
            CopyJob job = copyJobs[j];
            TileBase[] tiles = job.block;
            int stamp = ++copyRowStamp;
            int cellCount = 0;
            int rowCount = 0;
            int i = 0;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++, i++)
                {
                    // 몫이 다 떨어졌는데 칸이 남아 있으면(빈 칸뿐이어도) 예전 방식은 그 Tick을 끝내고 다음 Tick에 잇는다
                    if (budget <= 0)
                    {
                        ticks++;
                        budget = CopyCostPerTick;
                    }

                    TileBase tile = tiles[i];
                    if (ReferenceEquals(tile, null)) continue;

                    budget -= IsAnimatedRecent(job.source, tile, i) ? AnimatedCopyCost : 1;
                    cellCount++;
                    // 줄 = 칸 x + y가 같은 칸들(줄 메쉬 하나)
                    int row = x + y;
                    if (copyRowStamps[row] != stamp)
                    {
                        copyRowStamps[row] = stamp;
                        rowCount++;
                    }
                }
            }

            // 층을 다 썼을 때 몫이 떨어져 있으면 다음 층은 다음 Tick부터다(마지막 층이면 그 Tick에 끝난다)
            if (budget <= 0 && j < copyJobs.Count - 1)
            {
                ticks++;
                budget = CopyCostPerTick;
            }

            float work = cellCount + CopyRowWeight * rowCount;
            copyJobWeights.Add(cellCount > 0 ? work / cellCount : 0f);
            total += work + CopyJobStartWeight;
        }

        copyTicksLeft = ticks;
        copyTickTarget = (total + CopyShowWeight) / ticks;
        bEvenCopy = true;
    }

    /// <summary>
    /// [고르게 나눠 옮기기] CopyStep의 다른 끊기: 이번 Tick의 일의 양(copyTickTarget)이 찰 때까지 옮기고, 계획한 마지막 Tick에는 남은 것을 모두 옮긴다.
    /// 계획한 Tick 수가 될 때까지는 다 옮겼어도 false를 돌려준다 - 준비 프레임 수가 예전 방식과 같아야 한다.
    /// </summary>
    private bool CopyStepEven()
    {
        copyTicksLeft--;
        bool bLast = copyTicksLeft <= 0;
        float spent = 0f;
        while (copyJob < copyJobs.Count)
        {
            CopyJob job = copyJobs[copyJob];
            bool bStarted = 0 == copyCell;
            if (bStarted) BeginCopyJob(job);
            TileBase[] tiles = job.block;
            float weight = copyJobWeights[copyJob];

            copyPositions.Clear();
            copyTiles.Clear();
            copyAnimatedCells.Clear();
            int i = copyCell;
            for (; i < regionCells && (bLast || spent < copyTickTarget); i++)
            {
                TileBase tile = tiles[i];
                if (ReferenceEquals(tile, null)) continue;

                Vector3Int cell = CellOf(i);
                copyPositions.Add(cell);
                copyTiles.Add(OffsetTile(tile, job.offsetPixels));
                if (IsAnimatedRecent(job.source, tile, i)) copyAnimatedCells.Add(cell);
                spent += weight;
            }

            copyCell = i;
            WriteCopied(job);
            // 층을 시작하는 일(재질 맞추기)의 몫. 칸을 넘긴 뒤에 더한다 - 먼저 더하면 칸을 하나도 못 넘기고 Tick이 끝나 층을 두 번 시작할 수 있다.
            if (bStarted) spent += CopyJobStartWeight;

            // 이 층을 다 쓰기 전에 이번 몫이 찼다.
            if (copyCell < regionCells) break;

            copyJob++;
            copyCell = 0;
            if (false == bLast && spent >= copyTickTarget) break;
        }

        return bLast;
    }

    // IsAnimated와 같은 답. 최근에 물어본 타일은 사전을 뒤지지 않는다(_index = 영역 칸 차례).
    private bool IsAnimatedRecent(Tilemap _source, TileBase _tile, int _index)
    {
        for (int r = 0; r < animatedRecentTiles.Length; r++)
        {
            if (ReferenceEquals(animatedRecentTiles[r], _tile)) return animatedRecentFlags[r];
        }

        bool bAnimated = IsAnimated(_source, _tile, CellOf(_index));
        animatedRecentTiles[animatedRecentNext] = _tile;
        animatedRecentFlags[animatedRecentNext] = bAnimated;
        animatedRecentNext = (animatedRecentNext + 1) % animatedRecentTiles.Length;
        return bAnimated;
    }

    private void BeginCopyJob(CopyJob _job)
    {
        _job.lift.color = _job.source.color;
        ApplySourceMaterial(_job.source.GetComponent<TilemapRenderer>(), _job.lift.GetComponent<TilemapRenderer>());

        // 바닥 층은 Begin에서 이미 떴다(ReadFloorBlocks). 물·해안선은 제 차례에 뜬다(그 층을 다 쓸 때까지 blockBuffer를 쓴다).
        if (_job.floorLayer < 0 && null == _job.block) ReadBlock(_job.source, blockBuffer);
    }

    private void WriteCopied(CopyJob _job)
    {
        if (copyPositions.Count == 0) return;

        if (bLiftTilemapsLive) WriteCopiedToTilemap(_job);
        if (liftStrips.IsFeeding && false == bRevivingLiftTilemaps)
        {
            // 애니메이션 타일은 프레임마다 그림이 바뀌어 메쉬로 옮기지 못한다(그 물결은 복제층 타일맵으로 그린다)
            if (copyAnimatedCells.Count > 0) liftStrips.MarkUnsupported();
            else liftStrips.Copied(_job.lift, copyPositions, copyTiles);
        }
    }

    private void WriteCopiedToTilemap(CopyJob _job)
    {
        SetTiles(_job.lift, copyPositions, copyTiles);
        liftWritten.TryGetValue(_job.lift, out int written);
        liftWritten[_job.lift] = written + copyPositions.Count;

        // 애니메이션 타일(용암·물결)만 실제 층의 그 칸 시간에 맞춘다. 안 맞추면 끝나고 실제 층으로 돌아갈 때 출렁임 위상이 튄다.
        for (int c = 0; c < copyAnimatedCells.Count; c++)
        {
            Vector3Int cell = copyAnimatedCells[c];
            _job.lift.SetAnimationTime(cell, _job.source.GetAnimationTime(cell));
        }
    }

    // // 한 번에 쓰기

    /// <summary>길이가 2의 거듭제곱이고 _count 이상인 재사용 배열.</summary>
    private static T[] Batch<T>(T[][] _pool, int _count)
    {
        int slot = 0;
        while ((1 << slot) < _count) slot++;
        if (slot >= _pool.Length) return new T[_count];

        return _pool[slot] ??= new T[1 << slot];
    }

    // SetTiles는 넘긴 배열 전체를 쓰고 개수를 받는 오버로드가 없다. 배열 길이를 2의 거듭제곱으로 올려 남는 자리를 마지막 항목으로
    // 채우면 그만큼(평균 약 1/3) 같은 칸을 다시 쓰게 되므로, 개수를 2의 거듭제곱 조각(큰 것부터)으로 나눠 조각마다 꼭 맞는 재사용
    // 배열로 순서대로 쓴다. 쓰는 칸과 순서가 같아 결과는 같다(같은 칸을 두 번 쓰면 뒤의 것이 남는 것도 같다).
    private static void SetTiles(Tilemap _lift, List<Vector3Int> _positions, List<TileBase> _tiles)
    {
        int count = _positions.Count;
        if (0 == count) return;

        int start = 0;
        while (start < count)
        {
            int size = ChunkSize(count - start);
            Vector3Int[] positions = Batch(positionBatches, size);
            TileBase[] tiles = Batch(tileBatches, size);
            for (int i = 0; i < size; i++)
            {
                positions[i] = _positions[start + i];
                tiles[i] = _tiles[start + i];
            }

            _lift.SetTiles(positions, tiles);
            start += size;
        }
    }

    /// <summary>_remaining 이하인 가장 큰 2의 거듭제곱(재사용 배열이 없는 크기면 _remaining 그대로, Batch가 꼭 맞게 새로 만든다).</summary>
    private static int ChunkSize(int _remaining)
    {
        int slot = 0;
        while (slot + 1 < positionBatches.Length && (1 << (slot + 1)) <= _remaining) slot++;
        if (slot + 1 >= positionBatches.Length && (1 << slot) < _remaining) return _remaining;
        return 1 << slot;
    }

    /// <summary>이번 프레임에 모아 둔 칸 변경을 복제층마다 한 번에 쓴다.</summary>
    private void FlushChanges()
    {
        if (liftStrips.IsFeeding)
        {
            for (int l = 0; l < floorLifts.Count; l++) liftStrips.Changed(floorLifts[l], floorChanges[l]);
            liftStrips.Changed(outlineLift, outlineChanges);
            liftStrips.Changed(glowLeftLift, glowLeftChanges);
            liftStrips.Changed(glowRightLift, glowRightChanges);
            liftStrips.Flush();
        }

        if (false == bLiftTilemapsLive)
        {
            // 줄 메쉬가 그리는 동안은 복제층 타일맵에 쓰지 않는다. 방금 줄 메쉬를 못 쓰게 됐으면 타일맵을 지금 상태로 되살린다.
            if (liftStrips.IsFeeding) ClearChanges();
            else ReviveLiftTilemaps();
            return;
        }

        WriteLiftChanges();
    }

    private void WriteLiftChanges()
    {
        for (int l = 0; l < floorLifts.Count; l++) FlushChanges(floorLifts[l], floorChanges[l]);
        FlushChanges(outlineLift, outlineChanges);
        FlushChanges(glowLeftLift, glowLeftChanges);
        FlushChanges(glowRightLift, glowRightChanges);
    }

    internal static void FlushChanges(Tilemap _lift, List<TileChangeData> _changes)
    {
        int count = _changes.Count;
        if (0 == count) return;

        // 위 SetTiles와 같은 이유로 2의 거듭제곱 조각으로 나눠 꼭 맞게 쓴다.
        int start = 0;
        while (start < count)
        {
            int size = ChunkSize(count - start);
            TileChangeData[] batch = Batch(changeBatches, size);
            for (int i = 0; i < size; i++) batch[i] = _changes[start + i];

            _lift.SetTiles(batch, true);
            start += size;
        }

        _changes.Clear();
    }

    private void ClearChanges()
    {
        for (int l = 0; l < floorChanges.Count; l++) floorChanges[l].Clear();
        outlineChanges.Clear();
        glowLeftChanges.Clear();
        glowRightChanges.Clear();
    }

    /// <summary>
    /// 복제층 재질을 실제 층과 같게 한다. 실제 층의 속성 블록(용암 HDR 세기 등)은 재질 사본에 옮겨 담는다 -
    /// Individual 모드 타일맵에 속성 블록을 넣으면 칸마다의 스프라이트 텍스처 연결이 깨져 모든 칸이 한 그림으로 그려진다(실측).
    /// </summary>
    private void ApplySourceMaterial(TilemapRenderer _source, TilemapRenderer _lift)
    {
        Material material = _source.sharedMaterial;
        _source.GetPropertyBlock(propertyBlock);
        if (null == material || propertyBlock.isEmpty)
        {
            _lift.sharedMaterial = material;
            return;
        }

        if (false == liftMaterials.TryGetValue(_lift, out Material copy) || null == copy || copy.shader != material.shader)
        {
            copy = new Material(material) { name = material.name + " (QuakeRipple)" };
            liftMaterials[_lift] = copy;
        }
        else
        {
            copy.CopyPropertiesFromMaterial(material);
        }

        Shader shader = material.shader;
        int count = shader.GetPropertyCount();
        for (int p = 0; p < count; p++)
        {
            int id = shader.GetPropertyNameId(p);
            switch (shader.GetPropertyType(p))
            {
                case UnityEngine.Rendering.ShaderPropertyType.Float:
                case UnityEngine.Rendering.ShaderPropertyType.Range:
                    if (propertyBlock.HasFloat(id)) copy.SetFloat(id, propertyBlock.GetFloat(id));
                    break;
                case UnityEngine.Rendering.ShaderPropertyType.Color:
                    if (propertyBlock.HasColor(id)) copy.SetColor(id, propertyBlock.GetColor(id));
                    break;
                case UnityEngine.Rendering.ShaderPropertyType.Vector:
                    if (propertyBlock.HasVector(id)) copy.SetVector(id, propertyBlock.GetVector(id));
                    break;
            }
        }

        _lift.sharedMaterial = copy;
    }

    private bool IsAnimated(Tilemap _source, TileBase _tile, Vector3Int _cell)
    {
        if (animatedTiles.TryGetValue(_tile, out bool bAnimated)) return bAnimated;

        bAnimated = _source.GetAnimationFrameCount(_cell) > 1;
        animatedTiles.Add(_tile, bAnimated);
        return bAnimated;
    }

    /// <summary>
    /// 복제층을 숨기고 비울 차례에 올린다. 한 번에 비우면 끝나는 순간(화면이 잠잠해진 때) 한 프레임이 눈에 띄게 걸리므로,
    /// 숨기기만 하고 비우기는 다음 프레임부터 조금씩 한다(Tick). 숨긴 동안은 보이지 않으니 언제 비워도 같다.
    /// 많이 쓴 층은 영역을 띠(ClearStripCells칸)로 나눠 비우고, 조금 쓴 층·테두리·틈 빛은 ClearAllTiles로 한 번에 비운다.
    /// </summary>
    private void HideLifts()
    {
        SetLiftsVisible(false);
        bLiftTilemapsLive = true;
        ClearChanges();

        pendingClears.Clear();
        QueueClears(floorLifts);
        QueueClears(waterLifts);
        QueueClears(shoreLifts);
        QueueClearAll(outlineLift);
        QueueClearAll(glowLeftLift);
        QueueClearAll(glowRightLift);
        liftWritten.Clear();
    }

    private void QueueClears(List<Tilemap> _lifts)
    {
        for (int l = 0; l < _lifts.Count; l++)
        {
            Tilemap lift = _lifts[l];
            if (null == lift || false == liftWritten.TryGetValue(lift, out int written) || 0 == written) continue;

            if (written < ClearAllBelow)
            {
                QueueClearAll(lift);
                continue;
            }

            int width = region.size.x;
            int rows = region.size.y;
            clearStripRows = Mathf.Clamp(ClearStripCells / width, 1, rows);
            if (clearStrip.Length != width * clearStripRows) clearStrip = new TileBase[width * clearStripRows];

            // 마지막 띠도 같은 크기로 하려고 끝에 맞춰 당긴다(이미 비운 줄을 한 번 더 비울 뿐이다).
            for (int row = 0; row < rows; row += clearStripRows)
            {
                pendingClears.Add(new ClearJob { lift = lift, row = Mathf.Min(row, rows - clearStripRows) });
            }
        }
    }

    private void QueueClearAll(Tilemap _lift)
    {
        if (null != _lift) pendingClears.Add(new ClearJob { lift = _lift, bAll = true });
    }

    private void SetLiftsVisible(bool _bVisible)
    {
        SetVisible(floorLifts, _bVisible);
        SetVisible(waterLifts, _bVisible);
        SetVisible(shoreLifts, _bVisible);
        if (null != outlineLift) outlineLift.GetComponent<TilemapRenderer>().enabled = _bVisible;
        if (null != glowLeftLift) glowLeftLift.GetComponent<TilemapRenderer>().enabled = _bVisible && bGlow;
        if (null != glowRightLift) glowRightLift.GetComponent<TilemapRenderer>().enabled = _bVisible && bGlow;
        // 줄 메쉬로 그리는 동안에는 방금 켠 복제층 타일맵 렌더러 대신 줄 메쉬가 보인다
        liftStrips.SetVisible(_bVisible);
    }

    private static void SetVisible(List<Tilemap> _lifts, bool _bVisible)
    {
        for (int l = 0; l < _lifts.Count; l++)
        {
            if (null != _lifts[l]) _lifts[l].GetComponent<TilemapRenderer>().enabled = _bVisible;
        }
    }

    private void ClearOnePending()
    {
        int last = pendingClears.Count - 1;
        if (last < 0) return;

        ClearJob job = pendingClears[last];
        pendingClears.RemoveAt(last);
        if (null == job.lift) return;

        if (job.bAll)
        {
            job.lift.ClearAllTiles();
            return;
        }

        BoundsInt strip = new BoundsInt(region.xMin, region.yMin + job.row, 0, region.size.x, clearStripRows, 1);
        job.lift.SetTilesBlock(strip, clearStrip);
    }

    private void FinishClears()
    {
        while (pendingClears.Count > 0) ClearOnePending();
    }

    /// <summary>
    /// 물결이 닿는 바닥 칸(바닥 블록이 있고 reachRadius 안)을 진원 거리 순으로 모은다.
    /// 피해 범위가 reachRadius보다 멀면(지진 피해 범위는 화면 전체) 물결도 피해 범위 끝까지 간다 - 물결 없이 나무만 맞는 곳이 없게 한다.
    /// bReachIsStrike면 피해 범위 끝까지만 간다(범위 밖에서 물결만 출렁이는 곳도 없게 한다).
    /// </summary>
    private void BuildCells()
    {
        cells.Clear();

        float reach = bReachIsStrike ? Mathf.Max(0.1f, strikeRadius) : Mathf.Max(0.1f, settings.reachRadius, strikeRadius);
        float calm = Mathf.Max(0f, settings.calmRadius);
        float maxAmplitude = MaxAmplitude();
        TileBase[] ground = floorBlocks[0];
        int width = region.size.x;

        // 닿을 수 있는 칸은 진원 둘레의 일부다(영역의 15 ~ 19%). 그 칸들을 덮는 칸 번호 범위만 훑는다(GetReachBox).
        // 훑는 차례(y 먼저, 줄 안에서는 x)와 판정식은 영역 전체를 훑을 때와 같아 모이는 칸과 그 차례가 같다.
        GetReachBox(reach, width, region.size.y, out int xFirst, out int xLast, out int yFirst, out int yLast);
        for (int y = yFirst; y <= yLast; y++)
        {
            int rowStart = y * width;
            for (int x = xFirst; x <= xLast; x++)
            {
                int i = rowStart + x;
                if (null == ground[i]) continue;

                Vector3 pos = cellOrigin + cellStepX * x + cellStepY * y;
                // 바닥 평면 거리(아이소는 세로가 절반으로 눌려 보이므로 세로를 두 배로 편다). 진원에서 동심원으로 퍼진다.
                float key = new Vector2(pos.x - center.x, (pos.y - center.y) * 2f).magnitude;
                if (key >= reach) continue;

                // 진폭: 진원 둘레(calm)에서 0부터 차오르고, 멀어질수록 reach에서 0으로 잦아든다.
                float rise = calm > 0f ? Mathf.SmoothStep(0f, 1f, key / calm) : 1f;
                float falloff = Mathf.Pow(1f - key / reach, Mathf.Max(0.1f, settings.reachFalloffPower));
                float amplitude = Mathf.Min(maxAmplitude, settings.rippleHeight * rise * falloff * EpicenterScale(key) * StrikeScale(key));
                // 테두리 진하기 중 진원 거리 몫: 크게 출렁이는 칸일수록 진하다(PoseCell).
                float strength = settings.rippleHeight > 0f ? Mathf.Clamp01(amplitude / settings.rippleHeight) : 0f;

                cells.Add(new RippleCell
                {
                    index = i,
                    cell = CellOf(i),
                    key = key,
                    amplitude = amplitude,
                    outlineStrength = Mathf.Pow(strength, settings.outlineFalloffPower),
                });
            }
        }

        cells.Sort(cellComparer);

        // 진원 꺼짐이 닿는 칸은 진원 거리 순으로 앞에 모여 있다.
        slamCellCount = 0;
        if (settings.slamDepth > 0f)
        {
            float slamRadius = Mathf.Max(0.5f, settings.slamRadius);
            while (slamCellCount < cells.Count && cells[slamCellCount].key < slamRadius) slamCellCount++;
        }

        // 전조 떨림이 닿는 칸도 진원 거리 순으로 앞에 모여 있다.
        buildUpCellCount = 0;
        if (settings.buildUpSeconds > 0f && settings.buildUpTremblePixels > 0)
        {
            float buildUpRadius = Mathf.Max(0.5f, settings.buildUpRadius);
            while (buildUpCellCount < cells.Count && cells[buildUpCellCount].key < buildUpRadius) buildUpCellCount++;
        }

        if (lastPixels.Length < cells.Count)
        {
            lastPixels = new short[cells.Count];
            lastOutlineSteps = new sbyte[cells.Count];
            lastGlowLeft = new sbyte[cells.Count];
            lastGlowRight = new sbyte[cells.Count];
            glowPixels = new short[cells.Count];
            glowDirty = new bool[cells.Count];
            frontFlags = new bool[cells.Count];
        }

        Array.Clear(lastPixels, 0, cells.Count);
        Array.Clear(lastOutlineSteps, 0, cells.Count);
        Array.Clear(lastGlowLeft, 0, cells.Count);
        Array.Clear(lastGlowRight, 0, cells.Count);
        Array.Clear(glowPixels, 0, cells.Count);
        Array.Clear(glowDirty, 0, cells.Count);
        Array.Clear(frontFlags, 0, cells.Count);
        glowDirtyOrders.Clear();

        if (orderOfIndex.Length < regionCells) orderOfIndex = new int[ground.Length];
        for (int i = 0; i < regionCells; i++) orderOfIndex[i] = -1;
        for (int o = 0; o < cells.Count; o++) orderOfIndex[cells[o].index] = o;
    }

    /// <summary>
    /// 진원에서 바닥 평면 거리가 _reach보다 가까울 수 있는 칸을 모두 덮는 칸 번호 범위(영역 안의 x · y, 양 끝 포함)를 낸다.
    /// 칸 자리는 칸 번호의 1차식(cellOrigin + cellStepX · x + cellStepY · y)이라, 거리 원은 칸 번호 평면에서 기울어진 타원이다.
    /// 그 타원을 덮는 네모에 여유(ReachBoxPad칸)를 둔다. 범위 밖의 칸은 BuildCells의 거리 판정에서 어차피 빠지는 칸이다.
    /// 격자가 찌그러져 풀 수 없으면 영역 전체를 낸다.
    /// </summary>
    private void GetReachBox(float _reach, int _width, int _height, out int _xFirst, out int _xLast, out int _yFirst, out int _yLast)
    {
        _xFirst = 0;
        _xLast = _width - 1;
        _yFirst = 0;
        _yLast = _height - 1;

        // 바닥 평면 좌표(세로를 두 배로 편 것)에서 칸 번호 한 칸의 걸음
        double ux = cellStepX.x;
        double uy = cellStepX.y * 2.0;
        double vx = cellStepY.x;
        double vy = cellStepY.y * 2.0;
        double det = ux * vy - uy * vx;
        if (Math.Abs(det) < 1e-9) return;

        // 진원의 칸 번호(실수)와, 반지름 _reach인 원이 칸 번호 x · y로 뻗는 폭
        double fx = cellOrigin.x - center.x;
        double fy = (cellOrigin.y - center.y) * 2.0;
        double xCenter = (fy * vx - fx * vy) / det;
        double yCenter = (fx * uy - fy * ux) / det;
        double xReach = _reach * Math.Sqrt(vx * vx + vy * vy) / Math.Abs(det);
        double yReach = _reach * Math.Sqrt(ux * ux + uy * uy) / Math.Abs(det);

        _xFirst = Mathf.Clamp((int)Math.Floor(xCenter - xReach) - ReachBoxPad, 0, _width - 1);
        _xLast = Mathf.Clamp((int)Math.Ceiling(xCenter + xReach) + ReachBoxPad, 0, _width - 1);
        _yFirst = Mathf.Clamp((int)Math.Floor(yCenter - yReach) - ReachBoxPad, 0, _height - 1);
        _yLast = Mathf.Clamp((int)Math.Ceiling(yCenter + yReach) + ReachBoxPad, 0, _height - 1);
    }

    /// <summary>
    /// 칸 진폭의 한도. 물결이 가장 가파른 곳(앞머리, 기울기 = 진폭 × 2π/파장)에서 이웃 칸 높이 차가 MaxNeighborRise 픽셀을 넘지 않게 한다.
    /// 이웃 칸은 진원 거리로 칸 한 걸음(cellStepX·cellStepY 중 긴 쪽)만큼 떨어져 있다. 기본 물결(첫 고리를 키우지 않은 높이)은 이 한도 아래다.
    /// </summary>
    private float MaxAmplitude()
    {
        float step = Mathf.Max(FloorDistance(cellStepX), FloorDistance(cellStepY));
        float slope = 2f * Mathf.PI / Mathf.Max(0.1f, settings.rippleWavelength) * Mathf.Max(0.01f, step);
        return MaxNeighborRise / PixelsPerUnit / slope;
    }

    // 바닥 평면 거리(세로를 두 배로 편다 - 진원 거리 key와 같은 공식).
    private static float FloorDistance(Vector3 _step) => new Vector2(_step.x, _step.y * 2f).magnitude;

    /// <summary>진원 둘레 첫 고리를 키우는 배율. 진원에서 epicenterBoostRadius까지 1 + epicenterBoost에서 1로 줄어든다.</summary>
    private float EpicenterScale(float _key)
    {
        if (settings.epicenterBoost <= 0f || settings.epicenterBoostRadius <= 0f) return 1f;
        return 1f + settings.epicenterBoost * (1f - Mathf.SmoothStep(0f, 1f, _key / settings.epicenterBoostRadius));
    }

    /// <summary>
    /// 피해 범위 배율. 범위 안 1, 경계 폭(strikeEdge)을 지나며 strikeOutsideScale로 줄어든다. 피해 범위가 경계 폭의 한가운데라
    /// 높이가 절반쯤 줄어든 곳이 실제로 맞는 끝이다(나무 셰이더 떨림 각도도 같은 경계). 범위가 없으면 1.
    /// </summary>
    private float StrikeScale(float _key)
    {
        if (strikeRadius <= 0f) return 1f;
        float edge = Mathf.Max(0.01f, settings.strikeEdge);
        float outside = Mathf.SmoothStep(0f, 1f, (_key - strikeRadius) / edge + 0.5f);
        return Mathf.Lerp(1f, Mathf.Clamp01(settings.strikeOutsideScale), outside);
    }

    private Vector3Int CellOf(int _index) => new Vector3Int(region.xMin + _index % region.size.x, region.yMin + _index / region.size.x, 0);

    /// <summary>앞머리 뒤로 물결이 이어지는 거리(바닥 평면 거리). 이만큼 지나간 칸은 제자리에서 멈춘다.</summary>
    private float RippleLength => Mathf.Max(0.1f, settings.rippleWavelength) * Mathf.Max(0.25f, settings.rippleWaves);

    /// <summary>테두리 진하기(0~1): 물결이 닿으면 빠르게 드러나고, 끝 무렵 서서히 사라진다.</summary>
    private float OutlineEnvelope(float _distance, float _length)
    {
        float t = _distance / _length;
        float fadeIn = Mathf.Clamp01(t / Mathf.Max(0.01f, settings.outlineFadeIn));
        float fadeOutStart = Mathf.Clamp(settings.outlineFadeOutStart, 0f, 0.99f);
        float fadeOut = 1f - Mathf.Clamp01((t - fadeOutStart) / (1f - fadeOutStart));
        return Mathf.SmoothStep(0f, 1f, fadeIn) * Mathf.SmoothStep(0f, 1f, fadeOut);
    }

    /// <summary>
    /// 앞머리에서 _distance만큼 뒤에 있는 칸. 높이는 감쇠 물결 sin(2π·d/λ) × (1 - d/L) × 칸 진폭이다.
    /// 앞머리(0)와 끝(L)에서 0이고, 끝이 반 파장의 배수면 sin도 0이라 멈출 때 튀지 않는다.
    /// 앞머리가 아직 닿지 않은 칸(_distance &lt; 0)은 진원 꺼짐만 받는다. 앞머리 줄(frontBand)의 칸은 테두리·틈 빛을 강조한다.
    /// </summary>
    private void PoseCell(int _order, float _distance, float _length)
    {
        RippleCell cell = cells[_order];

        float wave = 0f;
        float height = 0f;
        if (_distance >= 0f)
        {
            wave = Mathf.Sin(2f * Mathf.PI * _distance / Mathf.Max(0.1f, settings.rippleWavelength));
            height = cell.amplitude * wave * (1f - _distance / _length);
        }

        float slam = SlamHeight(cell.key);
        height += slam;

        short pixels = (short)Mathf.Clamp(Mathf.RoundToInt(height * PixelsPerUnit), -MaxOffsetPixels, MaxOffsetPixels);
        bool bMoved = pixels != lastPixels[_order];
        if (bMoved)
        {
            lastPixels[_order] = pixels;
            QueueHeight(_order);
        }

        bool bFront = settings.frontBand > 0f && _distance >= 0f && _distance < settings.frontBand;
        bool bFrontChanged = bFront != frontFlags[_order];
        if (bFrontChanged)
        {
            frontFlags[_order] = bFront;
            if (bGlow && settings.frontGlowRows > 0) MarkGlowDirty(_order);
        }

        // 테두리: 이 칸이 얼마나 크게 출렁이는지(진원 거리), 물결 진행, 지금 마루·골에 있는지(수평을 지날 때는 옅게)로 진하기가 정해진다.
        // 마루·골을 따라 진한 띠가 퍼져 나가 칸마다 솟고 꺼지는 게 읽히고, 물결 전체가 격자 무늬로 덮이지 않는다.
        // 앞머리 줄은 진원 거리와 상관없이 가장 진하게, 진원 꺼짐 중인 칸은 꺼진 깊이만큼 드러난다.
        float outline;
        if (bFront)
        {
            outline = 1f;
        }
        else
        {
            float swing = Mathf.Lerp(Mathf.Clamp01(settings.outlineOnLevel), 1f, Mathf.Abs(wave));
            outline = _distance >= 0f ? OutlineEnvelope(_distance, _length) * cell.outlineStrength * swing : 0f;
            if (0f != slam && settings.slamDepth > 0f) outline = Mathf.Max(outline, Mathf.Clamp01(Mathf.Abs(slam) / settings.slamDepth));
        }

        QueueOutline(_order, (sbyte)Mathf.RoundToInt(outline * OutlineSteps), bMoved || bFrontChanged, bFront);
    }

    /// <summary>물결이 다 지나간 칸: 제자리·원래 색, 테두리 없음.</summary>
    private void RestCell(int _order)
    {
        bool bMoved = 0 != lastPixels[_order];
        if (bMoved)
        {
            lastPixels[_order] = 0;
            QueueHeight(_order);
        }

        if (frontFlags[_order])
        {
            frontFlags[_order] = false;
            if (bGlow) MarkGlowDirty(_order);
        }

        QueueOutline(_order, 0, bMoved, false);
    }

    /// <summary>
    /// 진원 꺼짐 높이(월드, 음수가 아래). 터지는 순간 가장 깊이 꺼졌다가(-slamDepth) 반 주기(slamBounceSeconds) 뒤 되튀어 솟고 잦아든다.
    /// 깊이는 진원에서 slamRadius까지 코사인 그릇 모양으로 얕아져 이웃 칸 높이 차가 작다. 끝난 뒤(SlamEndSeconds)는 0.
    /// </summary>
    private float SlamHeight(float _key)
    {
        if (settings.slamDepth <= 0f || _key >= settings.slamRadius || elapsed >= SlamEndSeconds) return 0f;

        float bowl = 0.5f + 0.5f * Mathf.Cos(Mathf.PI * _key / Mathf.Max(0.5f, settings.slamRadius));
        return -settings.slamDepth * bowl * slamDecay * slamBounce;
    }

    // 진원 꺼짐이 끝나는 시각(물결 시간). 잦아드는 시간의 네 배면 남은 높이가 2% 아래라 0으로 돌려도 픽셀이 튀지 않는다.
    private float SlamEndSeconds => Mathf.Max(0.02f, settings.slamDecaySeconds) * 4f;

    /// <summary>바닥 복제층(블록·장식)의 그 칸을 지금 높이(lastPixels)의 사본으로 바꾸도록 모은다. 골(내려간 칸)은 깊이만큼 어둡게 한다.</summary>
    private void QueueHeight(int _order)
    {
        RippleCell cell = cells[_order];
        int pixels = lastPixels[_order];

        float shade = 1f;
        if (pixels < 0 && settings.rippleHeight > 0f)
        {
            shade = 1f - Mathf.Clamp01(settings.troughShade) * Mathf.Clamp01(-pixels / PixelsPerUnit / settings.rippleHeight);
        }

        for (int l = 0; l < floorLifts.Count; l++)
        {
            TileBase source = floorBlocks[l][cell.index];
            if (null == source) continue;

            // SetTile처럼 타일의 색·변형을 그대로 쓰고, 골이면 색만 어둡게 덮는다.
            TileBase tile = OffsetTile(source, floorLiftOffsets[l] + new Vector2Int(0, pixels));
            Tile sprite = tile as Tile;
            Color color = shade < 1f ? new Color(shade, shade, shade, 1f) : (null != sprite ? sprite.color : Color.white);
            Matrix4x4 transform = null != sprite ? sprite.transform : Matrix4x4.identity;
            floorChanges[l].Add(new TileChangeData(cell.cell, tile, color, transform));
        }

        // 틈 빛: 이 칸(제 높이가 바뀌어 띠 자리·높이가 바뀐다)과, 이 칸을 뒤 칸으로 두는 앞 칸 둘(칸 좌표 x-1, y-1).
        if (false == bGlow) return;

        MarkGlowDirty(_order);
        int width = region.size.x;
        if (cell.index % width > 0) MarkGlowDirty(orderOfIndex[cell.index - 1]);
        if (cell.index >= width) MarkGlowDirty(orderOfIndex[cell.index - width]);
    }

    // // 틈 빛

    /// <summary>
    /// 틈 빛 복제층 재질을 물(용암) 복제층 재질 사본으로 맞춘다(조명·낮밤 밝기가 물(용암) 층과 같다). 새 게임+ 과열 지진이고 과열 지진 셰이더
    /// (overheatCrackGlowShader)가 있으면 사본에 씌워 푸른 불꽃 색으로 다시 칠한다(일반 모드 지진은 물(용암) 층 셰이더 그대로). HDR 세기를 crackGlowHDRIntensity로 올려 틈 빛에서 블룸이 번지게 한다. 물 층이 없거나 꺼 두면 그리지 않는다.
    /// </summary>
    private void ApplyGlowMaterial()
    {
        Material source = waterLifts.Count > 0 ? waterLifts[0].GetComponent<TilemapRenderer>().sharedMaterial : null;
        bGlow = settings.crackGlow && null != source;
        if (false == bGlow) return;

        // 사본은 매번 지금 물 복제층 재질 값으로 다시 맞춘다. 틈 빛은 애니메이션 없는 그림이라 셰이더 타일 애니메이션 표시는 끈다.
        // 셰이더를 바꿔 씌운 사본은 원본과 셰이더가 다르므로, 원본 셰이더가 바뀌었는지는 따로 기억해 둔 값으로 가린다.
        Shader glowShader = bOverheat && null != settings.overheatCrackGlowShader ? settings.overheatCrackGlowShader : source.shader;
        if (null == glowMaterial || glowMaterialSourceShader != source.shader || glowMaterial.shader != glowShader)
        {
            if (null != glowMaterial) DestroyObject(glowMaterial);
            glowMaterial = new Material(source) { name = source.name + " (QuakeGlow)" };
            if (glowMaterial.shader != glowShader) glowMaterial.shader = glowShader;
            glowMaterialSourceShader = source.shader;
        }
        else
        {
            glowMaterial.CopyPropertiesFromMaterial(source);
        }

        StageTileFrameAnimation.ClearFrameAnimation(glowMaterial);
        if (glowMaterial.HasProperty(HDRIntensityId)) glowMaterial.SetFloat(HDRIntensityId, settings.crackGlowHDRIntensity);

        glowLeftLift.GetComponent<TilemapRenderer>().sharedMaterial = glowMaterial;
        glowRightLift.GetComponent<TilemapRenderer>().sharedMaterial = glowMaterial;
    }

    /// <summary>
    /// 물결이 터지는 순간 틈 빛을 한 번 번쩍인다. 시작에서 HDR 세기가 (1 + crackGlowFlashBoost)배였다가 crackGlowFlashSeconds 동안
    /// 원래 세기로 내려온다(제곱 곡선 - 처음에 빨리 식는다). 끝나는 Tick에 원래 세기를 한 번 써 두고 그 뒤로는 건드리지 않는다.
    /// </summary>
    private void UpdateGlowFlash(float _previousElapsed)
    {
        if (false == bGlow || null == glowMaterial || settings.crackGlowFlashBoost <= 0f || false == glowMaterial.HasProperty(HDRIntensityId)) return;

        float seconds = Mathf.Max(0.01f, settings.crackGlowFlashSeconds);
        if (_previousElapsed >= seconds) return;

        float rest = 1f - Mathf.Clamp01(elapsed / seconds);
        glowMaterial.SetFloat(HDRIntensityId, settings.crackGlowHDRIntensity * (1f + settings.crackGlowFlashBoost * rest * rest));
    }

    private void MarkGlowDirty(int _order)
    {
        if (_order < 0 || glowDirty[_order]) return;

        glowDirty[_order] = true;
        glowDirtyOrders.Add(_order);
    }

    /// <summary>이번 프레임에 높이가 바뀐 칸 둘레의 틈 빛을 다시 깐다.</summary>
    private void FlushGlow()
    {
        for (int i = 0; i < glowDirtyOrders.Count; i++)
        {
            int order = glowDirtyOrders[i];
            glowDirty[order] = false;
            UpdateGlow(order);
        }

        glowDirtyOrders.Clear();
    }

    /// <summary>
    /// 이 칸(앞 칸)의 왼쪽 위·오른쪽 위 모서리에 생긴 틈 빛. 뒤 칸이 이 칸보다 솟은 만큼 뒤 칸 옆벽이 드러나고,
    /// 그 바닥(이 칸 모서리 바로 위)을 따라 용암 빛을 깐다. 띠는 이 칸 높이에 붙어 움직인다.
    /// 그림 틀상 이웃 칸 마름모가 한 줄 겹쳐 있어, 드러나는 벽은 높이 차보다 한 줄 적다.
    /// </summary>
    private void UpdateGlow(int _order)
    {
        RippleCell cell = cells[_order];
        int pixels = lastPixels[_order];
        int width = region.size.x;
        int x = cell.index % width;
        int y = cell.index / width;

        // 왼쪽 위 이웃은 칸 좌표 (x, y+1), 오른쪽 위 이웃은 (x+1, y).
        int leftBack = y + 1 < region.size.y ? cell.index + width : -1;
        int rightBack = x + 1 < width ? cell.index + 1 : -1;
        int left = GlowRows(leftBack, pixels);
        int right = GlowRows(rightBack, pixels);

        // 앞머리 줄: 뒤 칸이 바닥인 이음매를 일정한 굵기로 갈라 화면 끝까지 쓸고 가는 용암 선을 만든다(실제 틈이 더 깊으면 그대로).
        if (frontFlags[_order] && settings.frontGlowRows > 0)
        {
            int frontRows = Mathf.Clamp(settings.frontGlowRows, GlowMinRows, MaxGlowRows);
            if (leftBack >= 0 && null != floorBlocks[0][leftBack]) left = Mathf.Max(left, frontRows);
            if (rightBack >= 0 && null != floorBlocks[0][rightBack]) right = Mathf.Max(right, frontRows);
        }

        bool bMoved = pixels != glowPixels[_order];
        glowPixels[_order] = (short)pixels;

        if (left != lastGlowLeft[_order] || (left > 0 && bMoved))
        {
            lastGlowLeft[_order] = (sbyte)left;
            TileBase tile = left > 0 ? OffsetTile(ModeGlowTile(left, true), new Vector2Int(0, pixels)) : null;
            glowLeftChanges.Add(new TileChangeData(cell.cell, tile, Color.white, Matrix4x4.identity));
        }

        if (right != lastGlowRight[_order] || (right > 0 && bMoved))
        {
            lastGlowRight[_order] = (sbyte)right;
            TileBase tile = right > 0 ? OffsetTile(ModeGlowTile(right, false), new Vector2Int(0, pixels)) : null;
            glowRightChanges.Add(new TileChangeData(cell.cell, tile, Color.white, Matrix4x4.identity));
        }
    }

    /// <summary>뒤 칸(_backIndex, 영역 밖이면 -1)이 이 칸보다 솟아 드러난 옆벽 줄 수. 뒤 칸이 바닥이 아니거나(물·빈칸) 틈이 얕으면 0.</summary>
    private int GlowRows(int _backIndex, int _pixels)
    {
        if (_backIndex < 0 || null == floorBlocks[0][_backIndex]) return 0;

        int backOrder = orderOfIndex[_backIndex];
        int backPixels = backOrder >= 0 ? lastPixels[backOrder] : 0;
        int rows = Mathf.Min(backPixels - _pixels - 1, MaxGlowRows);
        return rows >= GlowMinRows ? rows : 0;
    }

    /// <summary>
    /// 이번 물결 모드에 맞는 틈 빛 타일(띠 _rows줄). 일반 모드 지진은 원래 타일(GlowTile), 새 게임+ 과열 지진은 불길 자리를 더 붙인 타일(OverheatGlowTile).
    /// </summary>
    private Tile ModeGlowTile(int _rows, bool _bLeft)
    {
        return bOverheat ? OverheatGlowTile(_rows, _bLeft) : GlowTile(_rows, _bLeft);
    }

    /// <summary>
    /// 틈 빛 타일(띠 _rows줄). 칸 그림과 같은 32픽셀 폭에, 칸 윗면 마름모 위쪽 16줄을 더 덮는 그림이다(피벗이 칸 중심).
    /// 모서리 바로 위가 틈 바닥이라 가장 밝고, 위로 갈수록 주황 → 붉은 빛이 옅어진다. 색은 용암 타일 그림의 색 그대로이고
    /// 재질의 HDR 세기가 곱해져 깊은 틈에서 블룸이 난다. 틈이 좁으면 은은하다.
    /// </summary>
    internal static Tile GlowTile(int _rows, bool _bLeft)
    {
        if (null == glowLeftTiles) BuildGlowTiles(glowPalette, "QuakeRippleCrackGlow", out glowLeftTiles, out glowRightTiles);
        return (_bLeft ? glowLeftTiles : glowRightTiles)[_rows];
    }

    /// <summary>
    /// [새 게임+] 과열 지진 틈 빛 타일(띠 _rows줄). GlowTile과 같은 그림 위에 불길 자리 GlowFlameRows줄을 더 붙였다(피벗이 칸 중심 - 아래쪽은 같은 자리).
    /// 불길 자리는 알파 0인 표시만 담고, 과열 지진 틈 빛 셰이더가 그 자리에 틈에서 솟는 불길을 그린다(QuakeOverheatGlow.hlsl QuakeCrackFlame).
    /// 일반 모드 지진은 이 타일을 쓰지 않는다 - 보이지 않는 불길 자리까지 물(용암) 셰이더로 칠하게 되기 때문이다.
    /// </summary>
    internal static Tile OverheatGlowTile(int _rows, bool _bLeft)
    {
        if (null == overheatGlowLeftTiles) BuildOverheatGlowTiles(glowPalette, "QuakeRippleCrackGlowOverheat", out overheatGlowLeftTiles, out overheatGlowRightTiles);
        return (_bLeft ? overheatGlowLeftTiles : overheatGlowRightTiles)[_rows];
    }

    // 용암 타일 그림(Stage04_WaterTile)의 색: 가장자리 노랑 → 호박 → 주황 → 붉은 주황.
    private static readonly Color32[] glowPalette =
    {
        new Color32(254, 247, 45, 255),
        new Color32(251, 185, 25, 255),
        new Color32(242, 125, 9, 255),
        new Color32(223, 67, 5, 255),
        new Color32(215, 51, 3, 255),
    };

    // 틈 빛 타일 그림 위쪽에 더 붙이는 빈 줄 수. 과열 지진 틈 빛 셰이더(QuakeOverheatCrackGlow)가 여기에 틈에서 솟는 불길을 그린다.
    private const int GlowFlameRows = 16;
    // 불길 자리 표시(알파 0인 픽셀의 색): R = 띠 맨 위에서 몇 줄 위인지 × 12, G = 틈 깊이(띠 줄 수) × 15, B = 255.
    // 알파가 0이라 다른 셰이더로 그리면 보이지 않는다. 셰이더는 sRGB로 되돌려 읽는다(QuakeCrackFlame).
    private const int GlowFlameRowStep = 12;
    private const int GlowFlameDepthStep = 15;

    private static void BuildGlowTiles(Color32[] _palette, string _name, out Tile[] _leftTiles, out Tile[] _rightTiles)
    {
        const int size = 32;
        // 띠 높이별 32x32 칸을 가로로, 왼쪽(아래 줄)·오른쪽(위 줄)을 세로로 늘어놓은 한 장.
        Texture2D texture = new Texture2D(size * MaxGlowRows, size * 2, TextureFormat.RGBA32, false);
        texture.name = _name;
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;

        Color32[] pixels = new Color32[texture.width * texture.height];
        for (int side = 0; side < 2; side++)
        {
            for (int rows = 1; rows <= MaxGlowRows; rows++)
            {
                // 틈이 깊을수록 밝다. 좁은 틈은 은은한 주황만 비치고(블룸 임계값 아래), 깊어지면 호박색 선이 블룸을 내며,
                // 아주 깊으면(GlowCoreRows줄 이상) 용암 가장자리처럼 노란 심이 보인다.
                float strength = Mathf.Lerp(GlowMinStrength, GlowMaxStrength, Mathf.Clamp01((rows - GlowMinRows) / (float)(GlowFullRows - GlowMinRows)));
                int firstColor = rows >= GlowCoreRows ? 0 : 1;
                int originX = (rows - 1) * size;
                int originY = side * size;

                for (int column = 0; column < size / 2; column++)
                {
                    // 칸 그림 기준 열. 그 열에서 칸 윗면 마름모가 시작하는 줄(위에서부터): 꼭짓점 쪽 0 ~ 옆 꼭짓점 쪽 7.
                    int x = 0 == side ? column : size / 2 + column;
                    int faceTop = 0 == side ? (size / 2 - 1 - x) / 2 : (x - size / 2) / 2;

                    for (int d = 0; d < rows; d++)
                    {
                        // 틈 그림은 칸 그림보다 16줄 위에서 시작한다(그림 줄 = 칸 줄 + 16). 텍스처는 아래가 0번 줄이다.
                        int tileRow = faceTop - 1 - d;
                        int glowRow = tileRow + size / 2;
                        if (glowRow < 0) break;

                        // 틈 바닥에서 멀어질수록 붉어지며 옅어진다.
                        Color32 color = _palette[Mathf.Min(firstColor + d, _palette.Length - 1)];
                        float alpha = strength * Mathf.Clamp01(1f - d / (float)GlowFadeRows);
                        color.a = (byte)Mathf.RoundToInt(255f * alpha);
                        pixels[(originX + x) + (originY + size - 1 - glowRow) * texture.width] = color;
                    }
                }
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);

        _leftTiles = new Tile[MaxGlowRows + 1];
        _rightTiles = new Tile[MaxGlowRows + 1];
        for (int side = 0; side < 2; side++)
        {
            Tile[] tiles = 0 == side ? _leftTiles : _rightTiles;
            for (int rows = 1; rows <= MaxGlowRows; rows++)
            {
                Rect rect = new Rect((rows - 1) * size, side * size, size, size);
                Tile tile = ScriptableObject.CreateInstance<Tile>();
                tile.name = _name + "_" + (0 == side ? "L" : "R") + rows;
                // 피벗은 그림 아래 가운데 = 칸 그림의 중심(칸 그림 위에서 16줄).
                tile.sprite = Sprite.Create(texture, rect, new Vector2(0.5f, 0f), PixelsPerUnit, 0, SpriteMeshType.FullRect);
                tile.sprite.name = tile.name;
                tile.colliderType = Tile.ColliderType.None;
                tile.flags = TileFlags.None;
                tiles[rows] = tile;
            }
        }
    }

    // [새 게임+] 과열 지진 틈 빛 타일. BuildGlowTiles와 같은 그림 위에 불길 자리 GlowFlameRows줄(알파 0인 표시)을 더 붙인다.
    private static void BuildOverheatGlowTiles(Color32[] _palette, string _name, out Tile[] _leftTiles, out Tile[] _rightTiles)
    {
        const int size = 32;
        const int height = size + GlowFlameRows;
        // 띠 높이별 32x48 칸을 가로로, 왼쪽(아래 줄)·오른쪽(위 줄)을 세로로 늘어놓은 한 장. 칸 그림 위 GlowFlameRows줄은 불길 자리다.
        Texture2D texture = new Texture2D(size * MaxGlowRows, height * 2, TextureFormat.RGBA32, false);
        texture.name = _name;
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;

        Color32[] pixels = new Color32[texture.width * texture.height];
        for (int side = 0; side < 2; side++)
        {
            for (int rows = 1; rows <= MaxGlowRows; rows++)
            {
                // 틈이 깊을수록 밝다. 좁은 틈은 은은한 주황만 비치고(블룸 임계값 아래), 깊어지면 호박색 선이 블룸을 내며,
                // 아주 깊으면(GlowCoreRows줄 이상) 용암 가장자리처럼 노란 심이 보인다.
                float strength = Mathf.Lerp(GlowMinStrength, GlowMaxStrength, Mathf.Clamp01((rows - GlowMinRows) / (float)(GlowFullRows - GlowMinRows)));
                int firstColor = rows >= GlowCoreRows ? 0 : 1;
                int originX = (rows - 1) * size;
                int originY = side * height;

                for (int column = 0; column < size / 2; column++)
                {
                    // 칸 그림 기준 열. 그 열에서 칸 윗면 마름모가 시작하는 줄(위에서부터): 꼭짓점 쪽 0 ~ 옆 꼭짓점 쪽 7.
                    int x = 0 == side ? column : size / 2 + column;
                    int faceTop = 0 == side ? (size / 2 - 1 - x) / 2 : (x - size / 2) / 2;
                    int topRow = int.MaxValue;

                    for (int d = 0; d < rows; d++)
                    {
                        // 틈 그림은 칸 그림보다 16줄 위에서 시작한다(그림 줄 = 칸 줄 + 16). 텍스처는 아래가 0번 줄이다.
                        int tileRow = faceTop - 1 - d;
                        int glowRow = tileRow + size / 2;
                        if (glowRow < 0) break;

                        // 틈 바닥에서 멀어질수록 붉어지며 옅어진다.
                        Color32 color = _palette[Mathf.Min(firstColor + d, _palette.Length - 1)];
                        float alpha = strength * Mathf.Clamp01(1f - d / (float)GlowFadeRows);
                        color.a = (byte)Mathf.RoundToInt(255f * alpha);
                        pixels[(originX + x) + (originY + size - 1 - glowRow) * texture.width] = color;
                        // 불길은 띠가 실제로 보이는 맨 위 줄 바로 위에서 시작한다(옅어져 다 사라진 줄은 불길 자리로 쓴다).
                        if (color.a > 0) topRow = glowRow;
                    }

                    // 띠 위(그림 줄이 작은 쪽, 붙인 불길 줄까지)에 불길 자리 표시를 깐다.
                    if (int.MaxValue == topRow) continue;
                    for (int k = 1; topRow - k >= -GlowFlameRows && k * GlowFlameRowStep <= 255; k++)
                    {
                        int row = topRow - k;
                        Color32 mark = new Color32((byte)(k * GlowFlameRowStep), (byte)(rows * GlowFlameDepthStep), 255, 0);
                        pixels[(originX + x) + (originY + size - 1 - row) * texture.width] = mark;
                    }
                }
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);

        _leftTiles = new Tile[MaxGlowRows + 1];
        _rightTiles = new Tile[MaxGlowRows + 1];
        for (int side = 0; side < 2; side++)
        {
            Tile[] tiles = 0 == side ? _leftTiles : _rightTiles;
            for (int rows = 1; rows <= MaxGlowRows; rows++)
            {
                Rect rect = new Rect((rows - 1) * size, side * height, size, height);
                Tile tile = ScriptableObject.CreateInstance<Tile>();
                tile.name = _name + "_" + (0 == side ? "L" : "R") + rows;
                // 피벗은 그림 아래 가운데 = 칸 그림의 중심(칸 그림 위에서 16줄).
                tile.sprite = Sprite.Create(texture, rect, new Vector2(0.5f, 0f), PixelsPerUnit, 0, SpriteMeshType.FullRect);
                tile.sprite.name = tile.name;
                tile.colliderType = Tile.ColliderType.None;
                tile.flags = TileFlags.None;
                tiles[rows] = tile;
            }
        }
    }

    /// <summary>
    /// 테두리 진하기를 _step 단계로 바꾸도록 모은다(0이면 테두리 타일을 걷는다). 칸 높이가 바뀌었으면(_bMoved) 진하기가 그대로여도
    /// 테두리를 새 높이의 사본으로 다시 깐다. 진하기는 칸 색(알파)에 담는다.
    /// </summary>
    private void QueueOutline(int _order, sbyte _step, bool _bMoved, bool _bFront)
    {
        sbyte last = lastOutlineSteps[_order];
        if (_step == last && (false == _bMoved || 0 == _step)) return;

        lastOutlineSteps[_order] = _step;
        Vector3Int cell = cells[_order].cell;
        if (_step > 0)
        {
            Color color = _bFront ? frontOutlineColor : outlineColor;
            color.a *= _step / (float)OutlineSteps;
            outlineChanges.Add(new TileChangeData(cell, OffsetTile(OutlineTile, new Vector2Int(0, lastPixels[_order])), color, Matrix4x4.identity));
        }
        else if (last > 0)
        {
            outlineChanges.Add(new TileChangeData(cell, null, Color.white, Matrix4x4.identity));
        }
    }

    /// <summary>
    /// _source를 _offsetPixels만큼 옮겨 그리는 사본 타일(피벗만 옮긴 같은 그림, 칸 색을 바꿀 수 있게 잠금 없음).
    /// 0이면 원래 타일, 그림 하나짜리 타일(Tile)이 아니면 옮기지 못하므로 원래 타일을 그대로 쓴다.
    /// </summary>
    internal static TileBase OffsetTile(TileBase _source, Vector2Int _offsetPixels)
    {
        if (null == _source || Vector2Int.zero == _offsetPixels) return _source;
        if (false == _source is Tile tile || null == tile.sprite) return _source;

        int x = Mathf.Clamp(_offsetPixels.x, -MaxOffsetPixels, MaxOffsetPixels);
        int y = Mathf.Clamp(_offsetPixels.y, -MaxOffsetPixels, MaxOffsetPixels);
        int key = (x + MaxOffsetPixels) * (2 * MaxOffsetPixels + 1) + (y + MaxOffsetPixels);

        if (false == offsetTiles.TryGetValue(_source, out Dictionary<int, TileBase> variants))
        {
            variants = new Dictionary<int, TileBase>(32);
            offsetTiles.Add(_source, variants);
        }

        if (variants.TryGetValue(key, out TileBase variant)) return variant;

        Sprite sprite = tile.sprite;
        Rect rect = sprite.rect;
        Vector2 pivot = sprite.pivot;
        float ppu = sprite.pixelsPerUnit;
        // 그림을 위로 y픽셀 올리려면 피벗(그림 안의 기준점)을 그만큼 아래로 내린다. 오프셋은 화면 픽셀(32 PPU) 기준이다.
        Vector2 shifted = new Vector2(pivot.x - x * ppu / PixelsPerUnit, pivot.y - y * ppu / PixelsPerUnit);

        int secondaryCount = sprite.GetSecondaryTextureCount();
        SecondarySpriteTexture[] secondary = new SecondarySpriteTexture[secondaryCount];
        if (secondaryCount > 0) sprite.GetSecondaryTextures(secondary);

        Sprite moved = Sprite.Create(sprite.texture, rect, new Vector2(shifted.x / rect.width, shifted.y / rect.height), ppu, 0,
            SpriteMeshType.FullRect, sprite.border, false, secondary);
        moved.name = sprite.name + "_Quake" + x + "_" + y;

        Tile copy = ScriptableObject.CreateInstance<Tile>();
        copy.name = moved.name;
        copy.sprite = moved;
        copy.color = tile.color;
        copy.transform = tile.transform;
        copy.gameObject = null;
        copy.flags = TileFlags.None;
        copy.colliderType = Tile.ColliderType.None;

        variants.Add(key, copy);
        return copy;
    }

    /// <summary>
    /// 칸 윗면(마름모) 테두리 타일. 바닥 블록 그림(32x32: 위 16줄이 윗면 마름모, 아래는 옆면)과 같은 틀로 만든다.
    /// 마름모 각 줄의 양 끝 2픽셀(2:1 아이소 선)과 맨 위·아래 줄이 테두리다. 이웃 칸의 테두리와 같은 픽셀에 겹쳐,
    /// 칸들이 제자리에 있으면 한 줄로 보이고 높이가 어긋나면 칸마다 따로 보인다.
    /// </summary>
    internal static Tile OutlineTile
    {
        get
        {
            if (null == outlineTile) outlineTile = CreateFaceTile("QuakeRippleOutline", 0);
            return outlineTile;
        }
    }

    /// <summary>
    /// 칸 윗면(마름모) 타일을 만든다. 테두리는 _rimAlpha(기본 불투명) 흰색, 안쪽은 _fillAlpha(0이면 비움) 흰색이다. 칸 색으로 물들인다.
    /// 지진 물결 테두리(OutlineTile)는 안쪽이 빈 것을 쓴다.
    /// </summary>
    internal static Tile CreateFaceTile(string _name, byte _fillAlpha, byte _rimAlpha = 255)
    {
        const int size = 32;
        const int faceRows = 16;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = _name;
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;

        Color32[] pixels = new Color32[size * size];
        Color32 rim = new Color32(255, 255, 255, _rimAlpha);
        Color32 fill = new Color32(255, 255, 255, _fillAlpha);
        for (int row = 0; row < faceRows; row++)
        {
            // 윗면 마름모의 그 줄 폭: 위에서부터 4, 8, ... 32, 32, ... 4픽셀.
            int fromEdge = row < faceRows / 2 ? row : faceRows - 1 - row;
            int left = size / 2 - 2 - 2 * fromEdge;
            int right = size / 2 + 1 + 2 * fromEdge;
            bool bCapRow = 0 == row || faceRows - 1 == row;

            // 텍스처는 아래가 0번 줄이다.
            int y = size - 1 - row;
            for (int x = left; x <= right; x++)
            {
                if (bCapRow || x <= left + 1 || x >= right - 1) pixels[x + y * size] = rim;
                else if (_fillAlpha > 0) pixels[x + y * size] = fill;
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);

        Tile tile = ScriptableObject.CreateInstance<Tile>();
        tile.name = _name;
        tile.sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), PixelsPerUnit, 0, SpriteMeshType.FullRect);
        tile.colliderType = Tile.ColliderType.None;
        tile.flags = TileFlags.None;
        return tile;
    }
}
