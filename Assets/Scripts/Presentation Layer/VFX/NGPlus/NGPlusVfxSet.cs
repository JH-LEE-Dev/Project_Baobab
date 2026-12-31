using UnityEngine;

/// <summary>
/// 새 게임+ 전용 연출(충격파+ 소형 폭발, 벌목 로봇+ 관통 투사체·감전 파동, 루미 타격)이 쓰는 그림·재질 묶음.
/// 캐릭터 프리팹(Character, AxeExtraAttackCreator)이 이 에셋 하나만 참조한다(루미는 Character가 넘겨준다). 체험판 빌드에서는 DemoContentStripper가 참조를 비운다.
/// 일반 모드는 이 에셋을 읽지 않는다.
/// </summary>
[CreateAssetMenu(fileName = "NGPlusVfxSet", menuName = "Scriptable Objects/NGPlus/Vfx Set")]
public class NGPlusVfxSet : ScriptableObject
{
    [Header("충격파+ 소형 폭발 (ShockWaveExplosion 시트, 셰이더가 충격파 색으로 칠함)")]
    public Sprite[] explosionFrames;
    public Material explosionMaterial;
    public Material explosionOverheatMaterial;
    // 폭발 그림 둘레에 겹치는 바닥 고리·흙덩이·불티 층(NGPlusBlastDebris, 바탕은 quadSprite)
    public Material debrisMaterial;
    public Material debrisOverheatMaterial;

    [Header("벌목 로봇+ (quadSprite는 모든 절차적 연출이 같이 쓴다)")]
    // 셰이더가 그림을 읽지 않는 절차적 쿼드용 바탕(1유닛 정사각, FullRect). 본편 VFX의 Dot 스프라이트를 쓴다.
    public Sprite quadSprite;
    // 관통 투사체 "포탄"(탄·포구 화염·항적 연기)
    public Material shellMaterial;
    public Material shellOverheatMaterial;
    // 포탄이 나무를 꿰뚫는 순간의 섬광·충격 고리·불길. 없으면 그 연출만 빠진다.
    public Material shellImpactMaterial;
    public Material shellImpactOverheatMaterial;
    // 포탄 아래 땅의 먼지 물결과 포구 섬광(평소·과열 같이 쓴다). 땅 밝기가 스테이지마다 달라 따로 둔다. 순서는 1, 2, 3, 4스테이지. 없으면 땅 연출 없이 그린다.
    public Material[] shellGroundMaterials;
    // 포탄 아래 땅에 지는 그림자(다른 그림자와 같은 스텐실). 없으면 그림자 없이 그린다.
    public Material shellShadowMaterial;
    // 불똥·나뭇조각 파티클(NGPlusRobotShellDebris 프리팹)과 재질. 없으면 파티클 없이 그린다.
    public NGPlusRobotShellDebris shellDebrisPrefab;
    public Material shellSparkMaterial;
    public Material shellSparkOverheatMaterial;
    public Material shellChipMaterial;
    public Material shellChipOverheatMaterial;
    public Material shellEmberMaterial;
    public Material shellEmberOverheatMaterial;
    // 쓰러진 1스테이지 나무 밑동의 먼지(본편 쓰러짐 이펙트의 흰 원·고리 대신). 없으면 본편 것이 그대로 나온다.
    public Material shellDustMaterial;
    public Material shellDustOverheatMaterial;
    // 드론 포구(장전할 때 달아오르고 쏜 뒤 식는다). 없으면 포구 연출 없이 쏜다.
    public Material muzzleMaterial;
    public Material muzzleOverheatMaterial;
    public Material pulseMaterial;
    public Material pulseOverheatMaterial;

    [Header("루미 타격 (요정 화살 + 별빛 섬광, 바탕은 quadSprite)")]
    public Material lumiTracerMaterial;
    public Material lumiSparkMaterial;
    // 루미 본체(반딧불이: 1 ~ 2픽셀 도트 + 블룸 + 1픽셀 꼬리). 없으면 예전 Dot 스프라이트로 그린다.
    public Material lumiFireflyMaterial;
    // 루미·루미 화살 머리 아래 땅에 지는 작은 타원 그림자(다른 그림자와 같은 색·스텐실). 없으면 그림자 없이 그린다.
    public Material lumiShadowMaterial;

    [Header("텔레포트 (꽃잎 + 접히고 펴지는 실루엣 + 빛줄기)")]
    public Material teleportPetalMaterial;
    public Material teleportGhostMaterial;
    // 건너가는 빛줄기와 발밑 고리(정점 알파 = 발광 세기)
    public Material teleportLightMaterial;

    [Header("블랙홀 (본체·일렁임 / 빨려 드는 나무 / 별가루·빛 꼬리 / 번개가 비춘 땅 / 땅 그림자 / 앞에 선 것의 윤곽)")]
    public Material blackHoleMaterial;
    public Material blackHoleTreeMaterial;
    // 빨려 드는 나무의 체력바. 없으면 체력바는 빨려 들지 않고 그냥 사라진다.
    public Material blackHoleBarMaterial;
    public Material blackHoleDustMaterial;
    public Material blackHolePoolMaterial;
    // 블랙홀 바로 아래 땅에 지는 타원 그림자(다른 그림자와 같은 색·스텐실). 없으면 그림자 없이 그린다.
    public Material blackHoleShadowMaterial;
    // 블랙홀 앞에 선 나무·캐릭터의 윤곽을 찍는 재질(색은 그리지 않는다). 없으면 앞에 선 것도 블랙홀에 가려진다.
    public Material blackHoleFrontMaskMaterial;
    // 떨리는 바닥 장식의 사본 재질(제 박자로 밝아지는 장식에만 쓴다). 없으면 본편 재질을 그대로 베껴 쓴다.
    public Material tileTrembleDecoMaterial;

    [Header("도끼군무 (AxeControl 시트 16방향, 0번이 화면 안쪽을 보고 시계 방향)")]
    public Sprite[] axeDanceFrames;
    public Material axeDanceMaterial;
    // 도끼 바로 아래 땅에 지는 그림자(AxeControl_Shadow 시트, 순서는 위와 같다). 재질은 드론·부메랑 그림자와 같은 것. 없으면 그림자 없이 그린다.
    public Sprite[] axeDanceShadowFrames;
    public Material axeDanceShadowMaterial;
    // 불꽃 모양(굴러 베기·회전 베기·감아 치기·잔상 띠), 눕혀 도는 도끼, 빛 잔상·불씨, 불 알갱이. 넷 중 하나라도 없으면 이펙트 없이 16방향 그림만 그린다.
    public Material axeDanceFxMaterial;
    public Material axeDanceSpinMaterial;
    public Material axeDanceLightMaterial;
    public Material axeDanceEmberMaterial;
    // 액티브 동안 화면을 흑백으로 바꾸는 재질(NGPlusAxeDanceGrayPass). 없으면 흑백만 빠진다.
    public Material axeDanceGrayMaterial;

    [Header("운석 (낙하 / 폭발 / 땅의 불먼지·그을음 / 불티·돌·흙 / 땅 그림자 / 둘레를 비추는 불빛). 하나가 없으면 그 그림만 빠진다.")]
    public Material meteorFallMaterial;
    public Material meteorBlastMaterial;
    public Material meteorGroundMaterial;
    public Material meteorChunkMaterial;
    public Material meteorShadowMaterial;
    public Material meteorLightMaterial;

    [Header("마을 전리품 비석 (흰 대리석 + 금 받침)")]
    // 본편 비석(PillarGrassVer)과 외곽·흙·피벗이 같은 그림. 없으면 본편 비석 그대로 둔다.
    public Sprite lootPillarSprite;
    // 전리품 상세보기 창(HUD_LootReveal)의 큰 비석과 떠 있는 돌파편. 돌파편 순서는 본편 시트(RockParticle)와 같다. 없으면 본편 그림 그대로 둔다.
    public Sprite lootDetailPillarSprite;
    public Sprite[] lootDetailRockSprites;

    [Header("새 게임+ 엔딩 (감사 티켓 / 프로펠러기 / 오솔길 / 하늘). 없으면 감사 티켓이 있어도 본편 오프로드 그대로다.")]
    public NGPlusEndingSet endingSet;
}
