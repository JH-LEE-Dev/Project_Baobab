#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 2~4스테이지 나무가 쓰러질 때 재생되는 계열 전용 사망 이펙트 에셋 구성기. 여러 번 실행해도 같은 결과로 맞춘다.
/// 기존 사망 이펙트(TreeDeadEffect_Top 잎 폭발 + TreeDeadEffect_Bottom 연기·고리 폭발)와 같은 두 자리(수관 Top, 밑동 Bottom)에서
/// 계열마다 다른 한 쌍으로 재생된다. 1스테이지 나무는 기존 이펙트 그대로다.
///
///  - 포자 계열(뭉글 포자 숲: 포자솜·균사솜·방울솔) "퐁, 둥실"
///    수관: 솜뭉치(일부는 민트빛 갓을 얹은 채)가 퐁 부풀며 흩어져 공중에 머물고, 떨어져 나온 포자 갓이 둥실 떠오르며,
///          포자 티끌이 반짝이며 흩날린다. 세 계열 중 가장 느리고 가볍다.
///    밑동: 옅은 솜먼지가 바닥을 따라 낮게 퍼지고, 민트빛 고리가 바닥에 번지며, 나무껍질 부스러기가 낮게 튄다.
///  - 별 계열(별뿌리 숲: 별뿌리·달무리·은하알) "반짝, 사르르"
///    수관: 큰 도트 별이 번쩍이고, 밤하늘 수관이 별점이 박힌 조각으로 깨져 떨어지며, 박혀 있던 별(셋 중 하나는 초승달)이 풀려나
///          반짝이다 푸르게 식고, 별가루가 깜빡이며 밑동 높이까지 사르르 내려앉는다.
///    밑동: 점선 별빛 고리가 바닥에 번지고, 작은 별이 바닥에서 반짝이며, 껍질 부스러기가 튄다.
///  - 용암 계열(용암 숲: 잿불·용암수액·흑요) "쩍, 치익"
///    수관: 들쭉날쭉한 섬광과 함께 결정이 모서리가 달아오른 조각으로 깨져 무겁게 튀었다 떨어지며 식고, 흰빛 용암 방울이 포물선으로 튀며
///          주황 -> 빨강 -> 검붉게 식고, 그을음과 1px 불티가 피어오른다.
///    밑동: 끊어진 불고리가 바닥에 번지며 식고, 달아오른 숯 부스러기가 튀고, 그을음이 낮게 깔린다.
///    바닥 불씨 아이템(빛나는 구슬)과 헷갈리지 않도록 빛나는 것은 모두 1~2px 크기이고 1초 안에 식어 사라진다.
///    용암 계열에는 큰 폭발 한 쌍(VFX_TreeDead_MagmaBlast_*, 머티리얼 따로)을 더해 함께 재생한다. BuildMagmaBlastSpec 참고.
///  - 세 계열 공통: 밑동에는 기존 밑동 폭발(VFX_TreeExplosion)의 큰 연기 덩이(VFX_ExplosionSmokes)를 원본 그대로 복사해 함께 낸다.
///  - 임팩트(1~4스테이지 공통 구조, 색만 계열별): 수관 자리에서 큰 섬광(꽉 찬 원 -> 고리), 방사 충격선, 한 박자 늦은 반짝 팝이 터진다.
///    1스테이지(Leaf)는 기존 잎 폭발·밑동 폭발 위에 이 임팩트만 더한다(VFX_TreeDead_Leaf_Top, 밑동 프리팹 없음).
///    2~4스테이지는 수관 조각·밑동 부스러기가 더 빠르게 튀었다 강하게 감속하고, 바닥 충격파 고리가 더 크고(가로 19px) 굵게 번진다.
///  - 보석 나무(황금·다이아·무지개): 최종으로 쓰러질 때는 나무 종류 대신 보석 단계별 한 쌍(VFX_TreeDead_Gem{Gold,Diamond,Rainbow}_*)으로
///    재생한다. 보석 조각·임팩트·큰 반짝이 별·보석 가루 분수 + 보석 부스러기·충격파 고리·큰 연기 덩이. 색은 덮어쓰지 않는다.
///
/// 그림 규칙(픽셀 아트)
///  - 입자는 전부 32 PPU 격자의 정수 픽셀 도트다. 입자 크기 = 칸 크기로 고정하고, 크기 변화는 모양 프레임을 계단식으로 넘겨서 낸다
///    (6px -> 5px -> 4px -> 3px...). 셰이더(PixelParticleShape)가 쿼드 꼭짓점을 격자에 맞춘다.
///  - 그림(텍스처)은 없다. 여기서는 프레임마다 모양 번호만 정하고, 픽셀은 셰이더가 도형 식(원·마름모·십자·타원 고리·방사선)으로 계산한다.
///  - 반투명 페이드 없음. 사라짐은 모양이 줄어들거나 깜빡이며 꺼지는 것으로만 낸다.
///  - 입자 하나는 몸통 한 색 + 명암 4단이고, 강조 픽셀만 머티리얼의 고정 색으로 그린다(별점, 달아오른 모서리, 포자 갓).
///  - 발광은 정점 알파(BrandWrapGlow와 같은 규약)라 빛나는 요소(포자 갓, 별, 용암)만 블룸을 받는다.
///  - 각 프리팹의 루트(수관 조각 / 밑동 부스러기)는 실행 중에 나무별 이펙트 색(TreeVisualData.topVfxColor / bottomVfxColor)으로 덮어써
///    나무 종류마다 색이 다르다. 자식 시스템은 계열 고유의 색을 쓴다.
///  - 바닥 고리는 등각 2:1 타원(중점 알고리즘, 1px 굵기, 앞쪽 반은 밝게 뒤쪽 반은 어둡게)이고 ShockWave 레이어(나무·캐릭터 아래)에 깔린다.
///
/// 성능: 모든 시스템이 "시간 0 버스트 1회"만 쓰므로 SharedBurstEmitter로 공유 재생된다(활성화 비용 0, 시스템당 드로우 1).
/// 그루당 입자 수는 수관+밑동 합쳐 40~52개(연기 덩이 3개 포함)로, 기존 한 쌍(잎 폭발 130개 + 밑동 폭발 209개)보다 훨씬 적다.
///
/// 생성물
///  1) Assets/Graphics/VFX/Materials/TreeDead/M_TreeDead_*.mat: PixelParticleShape 머티리얼. 속성(모양 번호표·강조색 등)이 같은 시스템끼리 공유한다
///  2) Assets/Prefabs/VFX/TreeDead/VFX_TreeDead_{계열}_{Top,Bottom}.prefab
///  3) GameInstaller.prefab: 기존 나무 사망 이펙트가 등록된 VFXComponent 풀에 태그를 등록한다(프리팹 값만, 미리 만들 인스턴스 0개)
///  이 빌드가 쓰지 않는 머티리얼은 1) 폴더에서 지운다(이 빌더 전용 폴더).
/// </summary>
public static class TreeDeadStageVfxBuilder
{
    private const string ShaderName = "Custom/VFX/PixelParticleShape";
    private const string MaterialFolder = "Assets/Graphics/VFX/Materials/TreeDead";
    private const string PrefabFolder = "Assets/Prefabs/VFX/TreeDead";
    private const string ReferenceTopPrefabPath = "Assets/Prefabs/VFX/Basic/Impact/VFX_LeafExplosion.prefab";
    // 기존 밑동 폭발 이펙트(TreeDeadEffect_Bottom)의 큰 연기 덩이. 계열 밑동 이펙트에 그대로 복사해 넣는다(색·크기·정렬 모두 원본 값).
    private const string ReferenceBottomPrefabPath = "Assets/Prefabs/VFX/Basic/Impact/VFX_TreeExplosion.prefab";
    private const string ReferenceSmokeChildName = "VFX_ExplosionSmokes";
    private const string InstallerPrefabPath ="Assets/Prefabs/Installer/Installer/GameInstaller.prefab";
    private const string ReferenceTag = "TreeDeadEffect_Top";
    private const string GroundSortingLayer = "ShockWave";

    private const float PixelsPerUnit = 32.0f;
    private const float GlowMax = 2.6f;

    // 렌더 순서(기존 잎 폭발 렌더러 순서 + 이 값): 뒤 티끌/그을음 < 몸통 조각 < 빛나는 요소 < 섬광
    private const int OrderBack = 0;
    private const int OrderBody = 1;
    private const int OrderGlow = 2;
    private const int OrderFlash = 3;

    private sealed class SystemSpec
    {
        public string name;
        public int cellPx = 8;
        public int[][] rows;               // rows[행][프레임] = 모양 번호(아래 "모양" 참고)
        public bool twoTone;               // 몸통 명암을 밝은 쪽·조금 어두운 쪽 두 단으로만 칠한다
        public float[] frameStarts;        // 프레임별 시작 시점(수명 비율). null이면 균등
        public int count;
        public Vector2 lifetime;
        public Vector2 speed;              // 방출 타원 바깥 방향 초기 속도(유닛/초)
        public float shapeRadius;
        public float shapeYScale = 0.8f;   // 방출 원의 세로 비율(수관은 살짝, 바닥은 납작하게 눌린다)
        public float gravity;              // gravityModifier (1 = 9.81 유닛/초²)
        public float drag;                 // 선형 감속(0이면 끔)
        public Vector2 rise;               // 수명 내내 더해지는 세로 속도(입자별 랜덤, 위 +)
        public float noiseStrength;
        public float noiseFrequency = 1.0f;
        public float noiseScroll;
        public Color colorA = Color.white; // 시작 색(둘 사이 랜덤). 루트는 실행 중 나무 색으로 덮어쓴다(빌드 값은 미리보기 색)
        public Color colorB = Color.white;
        public Gradient overLifetime;      // RGB는 색 변화(곱), 알파는 발광 세기
        public bool bodyGlow = true;       // false면 몸통은 빛나지 않고 정점 알파는 강조 픽셀 세기만 정한다
        public Color accentColor = Color.white;
        public Vector2 accentGlow = Vector2.one; // 강조 픽셀 HDR 배율(정점 알파 0, 1)
        public bool ground;                // true면 바닥 레이어(ShockWave)에 그린다
        public int sortingOffset;
        public float sortingFudge;         // 같은 순서·같은 위치끼리의 그리는 순서를 고정한다(+면 먼저 = 아래). 머티리얼을 공유해도 순서가 머티리얼 ID에 좌우되지 않게
        public bool randomStartFrame;      // 깜빡임 박자를 입자마다 어긋나게 한다
        public Gradient randomStartGradient; // 있으면 시작 색을 이 그라디언트에서 입자마다 랜덤으로 고른다(colorA/B 대신. 보석 팔레트·무지개)
    }

    private sealed class StageSpec
    {
        public string key;
        public SystemSpec[] top;    // [0]이 루트(수관 조각, 나무 top 색)
        public SystemSpec[] bottom; // [0]이 루트(밑동 부스러기, 나무 bottom 색)
        // 수관 한가운데 같은 정렬 순서로 정확히 겹치는 단일 입자 시스템의 그리는 순서(먼저 그리는 것부터, 이름).
        // 비워 두면 기본 순서(CenterDrawOrderDefault)를 쓴다. ApplyCenterDrawOrder 참고.
        public string[] centerDrawOrder;
    }

    public static string TopTag(string _key) => "TreeDeadEffect_" + _key + "Top";
    public static string BottomTag(string _key) => "TreeDeadEffect_" + _key + "Bottom";

    [MenuItem("LumberBoy/VFX/Build Tree Dead Stage VFX")]
    public static void Build()
    {
        Shader shader = Shader.Find(ShaderName);
        if (null == shader)
        {
            Debug.LogError("[TreeDeadStageVfxBuilder] 셰이더를 찾지 못했습니다: " + ShaderName);
            return;
        }

        ParticleSystemRenderer referenceRenderer = LoadReferenceRenderer();
        if (null == referenceRenderer)
        {
            Debug.LogError("[TreeDeadStageVfxBuilder] 기준 잎 폭발 프리팹을 찾지 못했습니다: " + ReferenceTopPrefabPath);
            return;
        }

        GameObject referenceSmoke = LoadReferenceSmoke();
        if (null == referenceSmoke)
        {
            Debug.LogError("[TreeDeadStageVfxBuilder] 기존 밑동 폭발의 연기 덩이를 찾지 못했습니다: " + ReferenceBottomPrefabPath + " / " + ReferenceSmokeChildName);
            return;
        }

        EnsureFolder(MaterialFolder);
        EnsureFolder(PrefabFolder);

        StageSpec[] stages =
        {
            BuildLeafSpec(), BuildSporeSpec(), BuildStarSpec(), BuildMagmaSpec(),
            BuildGemSpec("GemGold", new[] { "FFF6C8", "F2D27A", "D9A93A" }, "FFF2A8", "FFF8D8", "FFE27A", "FFE45C", "FFB52E"),
            BuildGemSpec("GemDiamond", new[] { "F0FCFF", "A8E4FF", "6FB4F0" }, "E0FAFF", "FFFFFF", "9ED8FF", "C8FFFF", "7FC8FF"),
            BuildGemSpec("GemRainbow", new[] { "FFB8E0", "FFD8A8", "FFF6A8", "B8F0C0", "A8D8FF", "D0B8FF", "FFB8E0" }, "FFE8F8", "FFFFFF", "E8C8FF", "FFFFFF", "FFFFFF"),
        };
        for (int i = 0; i < stages.Length; i++) ApplyCenterDrawOrder(stages[i]);

        System.Collections.Generic.List<string> tags = new System.Collections.Generic.List<string>(stages.Length * 2);
        System.Collections.Generic.List<ParticleSystem> prefabs = new System.Collections.Generic.List<ParticleSystem>(stages.Length * 2);

        // 모든 계열의 시스템을 한 줄로 모은다(계열 순서대로 수관 -> 밑동).
        // 속성이 모두 같은 머티리얼은 하나를 같이 쓴다(임팩트·보석 조각 등).
        System.Collections.Generic.List<SystemSpec> allSystems = new System.Collections.Generic.List<SystemSpec>(64);
        System.Collections.Generic.List<string> ownerKeys = new System.Collections.Generic.List<string>(64);
        for (int i = 0; i < stages.Length; i++)
        {
            foreach (SystemSpec spec in stages[i].top) { allSystems.Add(spec); ownerKeys.Add(stages[i].key); }
            foreach (SystemSpec spec in stages[i].bottom) { allSystems.Add(spec); ownerKeys.Add(stages[i].key); }
        }

        Material[] allMaterials = BuildMaterials(allSystems, ownerKeys, shader, MaterialFolder);

        int systemCursor = 0;
        for (int i = 0; i < stages.Length; i++)
        {
            StageSpec stage = stages[i];
            Material[] topMaterials = new Material[stage.top.Length];
            Material[] bottomMaterials = new Material[stage.bottom.Length];
            System.Array.Copy(allMaterials, systemCursor, topMaterials, 0, stage.top.Length);
            System.Array.Copy(allMaterials, systemCursor + stage.top.Length, bottomMaterials, 0, stage.bottom.Length);
            systemCursor += stage.top.Length + stage.bottom.Length;

            ParticleSystem topPrefab = BuildPrefab("VFX_TreeDead_" + stage.key + "_Top", stage.top, topMaterials, referenceRenderer, null);
            if (null == topPrefab) return;
            tags.Add(TopTag(stage.key));
            prefabs.Add(topPrefab);

            // 1스테이지(Leaf)는 수관 임팩트만 있고 밑동은 기존 밑동 폭발을 그대로 쓴다.
            if (0 < stage.bottom.Length)
            {
                ParticleSystem bottomPrefab = BuildPrefab("VFX_TreeDead_" + stage.key + "_Bottom", stage.bottom, bottomMaterials, referenceRenderer, referenceSmoke);
                if (null == bottomPrefab) return;
                tags.Add(BottomTag(stage.key));
                prefabs.Add(bottomPrefab);
            }
        }

        // AssetDatabase.SaveAssets()는 에디터에 열려 있는 다른 에셋(UI 프리팹 등)의 변경까지 저장하므로 쓰지 않는다.
        // 머티리얼은 만들 때 각각 저장하고, 프리팹은 쓰는 즉시 디스크에 기록된다.
        if (false == WireInstaller(tags.ToArray(), prefabs.ToArray())) return;

        // 쓰지 않게 된 머티리얼은 새 프리팹과 풀 연결이 모두 끝난 뒤에 지운다.
        // 도중에 실패하면 지우지 않고 남겨, 이전 프리팹이 머티리얼을 잃지 않게 한다.
        DeleteStaleMaterials(allMaterials, MaterialFolder);

        Debug.Log("[TreeDeadStageVfxBuilder] 완료: " + PrefabFolder + " / " + InstallerPrefabPath);

        // 용암 계열에 더해 터지는 폭발 한 쌍도 같이 맞춘다(머티리얼 폴더가 따로라 위 정리와 서로 건드리지 않는다).
        BuildMagmaBlast();
    }

    // ───────────────────────── 용암 폭발(4스테이지 나무 추가 이펙트) ─────────────────────────
    // 용암 계열(잿불·용암수액·흑요) 나무가 쓰러질 때 계열 이펙트(VFX_TreeDead_Magma_*) 위에 더해 재생하는 큰 폭발 한 쌍. "콰광!"
    //  수관: 흰빛 불덩이가 부풀어 오르며 노랑 -> 주황 -> 빨강으로 식고 구멍이 뚫리며 흩어진다. 불꽃 덩이가 사방으로 터져 나가 그을음으로 식고,
    //        불티가 빠르게 튀었다 확 멈추며, 한 박자씩 늦게 작은 폭발이 둘레에서 연달아 터지고, 불씨가 흔들리며 솟아오른다.
    //  밑동: 바닥이 한 번 번쩍이고, 계열 고리보다 큰 굵은 불고리가 바닥을 따라 번지며 식는다(한 시스템).
//  가벼움: 그루당 입자 34개·시스템 6개, 노이즈 모듈 없음. 범위 공격으로 한꺼번에 쓰러질 때는 재생 쪽(InDungeonVFXManager)이 개수를 제한한다.
    //  빛나는 것은 모두 허공에서 1초 안에 식어 사라진다(바닥 불씨 아이템과 헷갈리지 않게 바닥에 남는 빛은 없다).
    //  색은 실행 중에 덮어쓰지 않는다(나무 색 대신 이 폭발의 고정 색).
    // 머티리얼은 계열 것과 따로 둔다. 이 폭발만 고쳐 다시 구워도 기존 계열 머티리얼·프리팹은 바뀌지 않는다.
    private const string BlastKey = "MagmaBlast";
    private const string BlastMaterialFolder = "Assets/Graphics/VFX/Materials/TreeDeadBlast";
    private const int BlastFireballCell = 33;
    private const int BlastRingCell = 53;

    [MenuItem("LumberBoy/VFX/Build Tree Dead Magma Blast VFX")]
    public static void BuildMagmaBlast()
    {
        Shader shader = Shader.Find(ShaderName);
        ParticleSystemRenderer referenceRenderer = LoadReferenceRenderer();
        if (null == shader || null == referenceRenderer)
        {
            Debug.LogError("[TreeDeadStageVfxBuilder] 용암 폭발: 셰이더 또는 기준 잎 폭발 프리팹을 찾지 못했습니다.");
            return;
        }

        EnsureFolder(BlastMaterialFolder);
        EnsureFolder(PrefabFolder);

        StageSpec blast = BuildMagmaBlastSpec();
        System.Collections.Generic.List<SystemSpec> systems = new System.Collections.Generic.List<SystemSpec>(16);
        System.Collections.Generic.List<string> owners = new System.Collections.Generic.List<string>(16);
        foreach (SystemSpec spec in blast.top) { systems.Add(spec); owners.Add(blast.key); }
        foreach (SystemSpec spec in blast.bottom) { systems.Add(spec); owners.Add(blast.key); }

        Material[] materials = BuildMaterials(systems, owners, shader, BlastMaterialFolder);

        Material[] topMaterials = new Material[blast.top.Length];
        Material[] bottomMaterials = new Material[blast.bottom.Length];
        System.Array.Copy(materials, 0, topMaterials, 0, blast.top.Length);
        System.Array.Copy(materials, blast.top.Length, bottomMaterials, 0, blast.bottom.Length);

        ParticleSystem topPrefab = BuildPrefab("VFX_TreeDead_" + blast.key + "_Top", blast.top, topMaterials, referenceRenderer, null);
        if (null == topPrefab) return;
        ParticleSystem bottomPrefab = BuildPrefab("VFX_TreeDead_" + blast.key + "_Bottom", blast.bottom, bottomMaterials, referenceRenderer, null);
        if (null == bottomPrefab) return;

        if (false == WireInstaller(new[] { TopTag(blast.key), BottomTag(blast.key) }, new[] { topPrefab, bottomPrefab })) return;
        DeleteStaleMaterials(materials, BlastMaterialFolder);

        Debug.Log("[TreeDeadStageVfxBuilder] 용암 폭발 완료: " + PrefabFolder + "/VFX_TreeDead_" + blast.key + "_{Top,Bottom}");
    }

    private static StageSpec BuildMagmaBlastSpec()
    {
        // ── 수관 ──
        // 1) 불덩이(루트): 흰빛 심을 품은 불덩이가 부풀어 오르며 식고, 바깥부터 구멍이 뚫리며 흩어진다.
        SystemSpec fireball = new SystemSpec
        {
            name = "TopFireball",
            cellPx = BlastFireballCell,
            rows = new[]
            {
                Frames(FireballA, 5),
                Frames(FireballB, 5),
            },
            frameStarts = new[] { 0.0f, 0.1f, 0.28f, 0.52f, 0.76f },
            count = 1,
            lifetime = new Vector2(0.4f, 0.4f),
            colorA = Color.white,
            colorB = Color.white,
            overLifetime = Grad(
                new[] { Key(0.0f, "FFF6C8"), Key(0.18f, "FFC24A"), Key(0.45f, "FF6A22"), Key(0.75f, "B02C12"), Key(1.0f, "4E1712") },
                new[] { Alpha(0.0f, 1.0f), Alpha(0.35f, 0.75f), Alpha(0.7f, 0.25f), Alpha(1.0f, 0.0f) }),
            accentColor = Hex("FFFBE6"),
            accentGlow = new Vector2(1.6f, 3.4f),
            sortingOffset = OrderFlash,
        };

        // 2) 불꽃 덩이: 사방으로 터져 나가 강하게 멈추며, 주황 -> 빨강 -> 그을음으로 식고 작아진다.
        SystemSpec flame = new SystemSpec
        {
            name = "TopFlame",
            rows = new[]
            {
                new[] { Puff6, Puff5, Puff4, Puff3, Block2Dark },
                new[] { Puff5, Puff5, Puff4, Puff3, DotM },
            },
            frameStarts = new[] { 0.0f, 0.3f, 0.5f, 0.7f, 0.88f },
            count = 8,
            lifetime = new Vector2(0.45f, 0.65f),
            speed = new Vector2(2.6f, 4.6f),
            shapeRadius = 0.2f,
            drag = 5.0f,
            rise = new Vector2(0.3f, 0.8f),
            colorA = Color.white,
            colorB = Color.white,
            overLifetime = Grad(
                new[] { Key(0.0f, "FFE9A0"), Key(0.2f, "FFA030"), Key(0.45f, "E8501E"), Key(0.7f, "6A2A20"), Key(1.0f, "3A2A2E") },
                new[] { Alpha(0.0f, 0.9f), Alpha(0.25f, 0.6f), Alpha(0.55f, 0.0f), Alpha(1.0f, 0.0f) }),
            sortingOffset = OrderGlow,
        };

        // 3) 불티: 빠르게 사방으로 튀었다 확 멈추고, 떨어지며 식는다.
        SystemSpec spark = new SystemSpec
        {
            name = "TopSpark",
            rows = new[]
            {
                new[] { Block2, Dot, Dot, DotL },
                new[] { Dot, Dot, DotL, Empty },
            },
            count = 14,
            lifetime = new Vector2(0.32f, 0.55f),
            speed = new Vector2(4.5f, 8.0f),
            shapeRadius = 0.25f,
            gravity = 0.5f,
            drag = 6.0f,
            colorA = Color.white,
            colorB = Color.white,
            overLifetime = Grad(
                new[] { Key(0.0f, "FFFFFF"), Key(0.2f, "FFE070"), Key(0.5f, "FF8A30"), Key(0.8f, "C83A18"), Key(1.0f, "5A1A10") },
                new[] { Alpha(0.0f, 1.0f), Alpha(0.3f, 0.9f), Alpha(0.7f, 0.45f), Alpha(1.0f, 0.0f) }),
            sortingOffset = OrderGlow,
        };

        // 4) 연쇄 폭발: 한 박자씩 늦게(앞쪽 빈 프레임) 불덩이 둘레에서 작은 폭발이 연달아 터진다.
        SystemSpec pop = new SystemSpec
        {
            name = "TopPop",
            cellPx = SparkleCell,
            rows = new[]
            {
                new[] { Empty, Burst7, Diamond5, Plus3, Dot, Empty, Empty, Empty },
                new[] { Empty, Empty, Empty, Burst7, Diamond5, Plus3, Dot, Empty },
                new[] { Empty, Empty, Empty, Empty, Empty, Burst7, Diamond5, Plus3 },
            },
            count = 4,
            lifetime = new Vector2(0.42f, 0.5f),
            speed = new Vector2(0.2f, 0.6f),
            shapeRadius = 0.6f,
            drag = 3.0f,
            colorA = Hex("FFF2C0"),
            colorB = Color.white,
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "FFB25A") }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.6f) }),
            sortingOffset = OrderFlash,
        };

        // 5) 불씨: 깜빡이며 솟아오르다 식는다. 흔들림(노이즈 모듈)은 입자마다 계산이 가장 무거운 모듈이라 쓰지 않고,
        //    처음 튀는 방향·솟는 빠르기를 입자마다 달리해 흩날리는 느낌만 낸다(계열 이펙트의 불티가 이미 흔들리며 날린다).
        SystemSpec ember = new SystemSpec
        {
            name = "TopEmber",
            rows = new[]
            {
                new[] { Dot, Dot, Empty, Dot, Dot, Empty },
                new[] { Dot, Empty, Dot, Dot, Empty, Dot },
            },
            count = 6,
            lifetime = new Vector2(0.7f, 1.0f),
            speed = new Vector2(1.0f, 2.2f),
            shapeRadius = 0.3f,
            drag = 2.5f,
            rise = new Vector2(0.8f, 1.7f),
            colorA = Color.white,
            colorB = Color.white,
            overLifetime = Grad(
                new[] { Key(0.0f, "FFE08A"), Key(0.4f, "FF7A2E"), Key(0.8f, "B8321A"), Key(1.0f, "4A1A12") },
                new[] { Alpha(0.0f, 0.9f), Alpha(0.4f, 0.6f), Alpha(0.8f, 0.2f), Alpha(1.0f, 0.0f) }),
            sortingOffset = OrderGlow,
            randomStartFrame = true,
        };

        // ── 밑동 ──
        // 바닥 불고리(루트, 시스템 하나): 밑동 둘레 바닥이 한 번 환하게 번쩍인 뒤, 번쩍임이 성글게 풀리는 동안 굵은 고리가
        // 계열 고리(가로 19px)보다 멀리(26px) 번지며 식는다. 번쩍임과 고리를 한 입자의 프레임에 같이 그려 시스템·드로우를 하나로 줄였다.
        SystemSpec ring = new SystemSpec
        {
            name = "BottomBlastRing",
            cellPx = BlastRingCell,
            rows = new[] { Frames(BlastRing, 4) },
            frameStarts = new[] { 0.0f, 0.16f, 0.4f, 0.7f },
            count = 1,
            lifetime = new Vector2(0.36f, 0.36f),
            colorA = Color.white,
            colorB = Color.white,
            overLifetime = Grad(
                new[] { Key(0.0f, "FFF6D0"), Key(0.3f, "FF9A3A"), Key(0.65f, "D8481E"), Key(1.0f, "7A2014") },
                new[] { Alpha(0.0f, 1.0f), Alpha(0.5f, 0.55f), Alpha(1.0f, 0.0f) }),
            ground = true,
        };

        return new StageSpec
        {
            key = BlastKey,
            top = new[] { fireball, flame, spark, pop, ember },
            bottom = new[] { ring },
        };
    }

    // ───────────────────────── 모양 ─────────────────────────
    // 모양은 번호로만 적는다. 번호마다의 도형 식은 셰이더 PixelParticleShape의 SmallShape(50 미만) / BigShape(50 이상)에 있다.
    // 번호에 Darker를 더하면 명암이 한 단계 어두워지고, Accent를 더하면 통째로 강조색이 된다.
    private const int Darker = 200;
    private const int Accent = 600;

    private const int Empty = 0;
    private const int Dot = 1;
    private const int DotL = Dot + Darker;
    private const int DotM = Dot + Darker * 2;
    private const int DotA = Dot + Accent;
    private const int Block2 = 2;
    private const int Block2Dark = Block2 + Darker;

    // 포자 솜뭉치(왼쪽 위가 밝고 오른쪽 아래가 어둡다). Cap 붙은 것은 나무처럼 민트빛 갓을 얹고 있다. 숫자는 지름(px)
    private const int Puff3 = 3;
    private const int Puff4 = 4;
    private const int Puff5 = 5;
    private const int Puff6 = 6;
    private const int Cluster7 = 7;
    private const int PuffCap5 = 8;
    private const int PuffCap6 = 9;

    // 포자 갓(나무 위 민트빛 덩이)
    private const int Cap5 = 10;
    private const int Cap4 = 11;
    private const int Cap3 = 12;

    // 별·섬광
    private const int Plus3 = 13;
    private const int Plus5 = 14;
    private const int Star5 = 15;
    private const int Star7 = 16;
    private const int Star9 = 17;
    private const int Plus3Soft = 18;
    private const int Diamond3 = 19;
    private const int Diamond5 = 20;
    private const int Burst7 = 21;
    private const int Crescent = 42;
    private const int CrescentSmall = 43;

    // 나무껍질 부스러기(Hot은 왼쪽 위 한 픽셀이 달아올라 있다)
    private const int Chip2 = Block2;
    private const int Chip21 = 22;
    private const int Chip12 = 23;
    private const int HotChip2 = 24;
    private const int HotChip21 = 25;
    private const int HotChip12 = 26;

    // 밤하늘 수관 조각(가운데 별점)
    private const int ShardSmall = HotChip2;
    private const int Shard3 = 27;
    private const int Shard32 = 28;
    private const int Shard23 = 29;

    // 용암 숲 결정 조각(왼쪽 위 모서리가 달아올라 있다)·용암 방울·그을음
    private const int CrystalA = 30;
    private const int CrystalA2 = 31;
    private const int CrystalB = 32;
    private const int CrystalB2 = 33;
    private const int CrystalC = 34;
    private const int Teardrop = 35;
    private const int Ash4 = 44;

    // 보석 조각(깎인 면 명암 + 위쪽 반짝임)
    private const int GemL = 36;
    private const int GemA = 37;
    private const int GemB = 38;
    private const int GemC = 39;
    private const int Gem3 = 40;
    private const int Gem2 = 41;

    // 큰 모양: 첫 프레임 번호. 뒤 프레임은 번호가 하나씩 이어진다(Frames).
    private const int ImpactFlash = 50;  // 4프레임
    private const int ImpactLinesA = 60; // 5프레임
    private const int ImpactLinesB = 65; // 5프레임
    private const int GroundRing = 70;   // 6프레임 x ERingStyle 순서
    private const int GroundRingFrames = 6;
    private const int FireballA = 90;    // 5프레임
    private const int FireballB = 95;    // 5프레임
    private const int BlastRing = 100;   // 4프레임

    // 셰이더가 받는 번호표 크기(_Row0A ~ _Row3B)
    private const int MaxShapeRows = 4;
    private const int MaxShapeFrames = 8;

    // 번호가 이어지는 프레임 줄
    private static int[] Frames(int _first, int _count)
    {
        int[] frames = new int[_count];
        for (int i = 0; i < _count; i++) frames[i] = _first + i;
        return frames;
    }

    // 바닥 고리: 등각 2:1 타원(가로 반지름 a, 세로 반지름 a/2). 순서는 셰이더의 고리 번호 순서와 같다.
    private const int RingCell = 41;
    private enum ERingStyle { Solid, Dotted, Broken }

    // ───────────────────────── 임팩트(쓰러지는 순간, 네 계열 공통 구조) ─────────────────────────
    // 수관 자리에서 한 번에 터진다. 색만 계열별로 다르다.
    //  1) 임팩트 섬광: 꽉 찬 원(지름 21px)이 1~2프레임 번쩍인 뒤 굵은 고리 -> 가는 고리 -> 점선 고리로 퍼지며 풀린다(강한 HDR 발광).
    //  2) 충격선: 수관 둘레로 8가닥 방사선이 바깥으로 뻗어 나가며 짧아지다 끝점만 남고 사라진다(두 가지 각도 배치 중 랜덤).
    //  3) 반짝 팝: 한 박자 늦게(앞쪽 빈 프레임으로 지연) 반짝이 별이 수관 둘레에서 차례로 톡톡 터진다.
    private const int ImpactFlashCell = 27;
    private const int ImpactLineCell = 49;
    private const int SparkleCell = 9;
    // 수관 한가운데 같은 섬광 순서로 정확히 겹치는 단일 입자(충격선·임팩트 섬광·계열 섬광)는 같은 정렬 순서·같은 위치라
    // 보정이 없으면 머티리얼에 따라 그리는 순서가 갈린다(머티리얼을 계열 사이에 공유하면 겹친 픽셀의 발광이 바뀐다).
    // 계열마다 선언한 순서를 거리 보정(sortingFudge)으로 못 박는다. 기본 순서와 별빛의 순서는 머티리얼을 계열마다 따로 쓰던 때
    // 실제로 그려지던 순서 그대로다. 공유 이미터에서 여러 그루가 0.2초 안에 서로 다른 자리에서 쓰러지면 시스템 bounds 중심이
    // 달라져 거리 정렬이 이 보정보다 앞선다(최적화 전과 같은 성질).
    private static readonly string[] CenterDrawOrderDefault = { "ImpactLines", "ImpactFlash", "TopFlash" };
    private const string CenterDrawOrderAnchor = "ImpactFlash"; // 보정 0인 기준(나머지는 앞이면 +, 뒤면 -)
    private const float CenterDrawOrderStep = 0.0001f;

    // 계열의 수관 시스템에 그리는 순서 보정을 매긴다. 목록에 없거나 계열에 없는 시스템은 보정 0.
    private static void ApplyCenterDrawOrder(StageSpec _stage)
    {
        string[] order = null != _stage.centerDrawOrder ? _stage.centerDrawOrder : CenterDrawOrderDefault;
        int anchor = System.Array.IndexOf(order, CenterDrawOrderAnchor);
        if (anchor < 0) anchor = 0;

        foreach (SystemSpec spec in _stage.top)
        {
            int index = System.Array.IndexOf(order, spec.name);
            spec.sortingFudge = index < 0 ? 0.0f : CenterDrawOrderStep * (anchor - index);
        }
    }

    private static SystemSpec[] BuildImpactSpecs(string _flashTint, string _lineColor, string _lineTint, string _sparkleColor, string _sparkleTint, int _sparkleCount = 6)
    {
        SystemSpec flash = new SystemSpec
        {
            name = "ImpactFlash",
            cellPx = ImpactFlashCell,
            rows = new[] { Frames(ImpactFlash, 4) },
            frameStarts = new[] { 0.0f, 0.22f, 0.5f, 0.78f },
            count = 1,
            lifetime = new Vector2(0.16f, 0.16f),
            colorA = Color.white,
            colorB = Color.white,
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(0.3f, _flashTint), Key(1.0f, _flashTint) }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.35f) }),
            sortingOffset = OrderFlash,
        };

        SystemSpec lines = new SystemSpec
        {
            name = "ImpactLines",
            cellPx = ImpactLineCell,
            rows = new[] { Frames(ImpactLinesA, 5), Frames(ImpactLinesB, 5) },
            frameStarts = new[] { 0.0f, 0.16f, 0.36f, 0.6f, 0.82f },
            count = 1,
            lifetime = new Vector2(0.22f, 0.22f),
            colorA = Hex(_lineColor),
            colorB = Hex(_lineColor),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, _lineTint) }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.3f) }),
            sortingOffset = OrderFlash,
        };

        SystemSpec sparkle = new SystemSpec
        {
            name = "ImpactSparkle",
            cellPx = SparkleCell,
            rows = new[]
            {
                new[] { Empty, Plus3, Star7, Plus5, Plus3, Dot, Empty },
                new[] { Empty, Empty, Plus3, Star7, Plus5, Plus3, Dot },
                new[] { Empty, Empty, Empty, Plus3, Star7, Plus5, Dot },
            },
            count = _sparkleCount,
            lifetime = new Vector2(0.5f, 0.6f),
            speed = new Vector2(1.4f, 2.4f),
            shapeRadius = 0.3f,
            drag = 4.5f,
            rise = new Vector2(0.1f, 0.3f),
            colorA = Hex(_sparkleColor),
            colorB = Color.white,
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, _sparkleTint) }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.4f) }),
            sortingOffset = OrderFlash,
        };

        return new[] { flash, lines, sparkle };
    }

    // ───────────────────────── 계열별 구성 ─────────────────────────

    // 보석 나무(황금·다이아·무지개 단계)가 최종으로 쓰러질 때. 나무 종류와 상관없이 보석 단계별로 한 쌍. "쨍그랑, 짤랑짤랑"
    //  수관: 보석 조각이 반짝임을 달고 사방으로 튀었다 떨어지며 작아지고, 임팩트(섬광·충격선·반짝 팝 10개)가 보석 빛으로 터지고,
    //        큰 반짝이 별 세 개가 차례로 번쩍이며, 작은 보석 가루가 분수처럼 솟았다 반짝이며 쏟아진다.
    //  밑동: 보석 부스러기가 튀고, 보석 빛 실선 충격파 고리가 번지며, 기존 밑동의 큰 연기 덩이가 함께 피어오른다.
    //  색은 실행 중에 덮어쓰지 않는다(_palette 그라디언트에서 입자마다 랜덤. 무지개는 여러 색을 섞는다).
    private static StageSpec BuildGemSpec(string _key, string[] _palette, string _flashTint, string _lineColor, string _lineTint, string _sparkleColor, string _sparkleTint)
    {
        GradientColorKey[] paletteKeys = new GradientColorKey[_palette.Length];
        for (int i = 0; i < _palette.Length; i++) paletteKeys[i] = Key((float)i / (_palette.Length - 1), _palette[i]);
        Gradient palette = Grad(paletteKeys, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 1.0f) });
        bool bRainbow = _palette.Length > 3;

        // ── 수관 ──
        // 1) 보석 조각(루트): 강하게 튀었다가 떨어지며 계단식으로 작아진다. 반짝임 칸은 하얗게 빛나다 식는다.
        SystemSpec shard = new SystemSpec
        {
            name = "TopShard",
            rows = new[]
            {
                new[] { GemL, GemA, Gem3, Gem2, DotA },
                new[] { GemA, GemA, Gem3, Gem2, DotA },
                new[] { GemB, GemB, Gem3, Gem2, DotL },
                new[] { GemC, GemC, Gem2, Gem2, DotA },
            },
            frameStarts = new[] { 0.0f, 0.45f, 0.68f, 0.84f, 0.94f },
            count = 14,
            lifetime = new Vector2(0.55f, 0.75f),
            speed = new Vector2(2.2f, 3.6f),
            shapeRadius = 0.22f,
            gravity = 0.5f,
            drag = 2.2f,
            rise = new Vector2(0.5f, 1.0f),
            randomStartGradient = palette,
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "E8E8E8") }, new[] { Alpha(0.0f, 0.4f), Alpha(1.0f, 0.0f) }),
            accentColor = Color.white,
            accentGlow = new Vector2(1.4f, 3.2f),
            sortingOffset = OrderBody,
        };

        SystemSpec[] impact = BuildImpactSpecs(_flashTint, _lineColor, _lineTint, _sparkleColor, _sparkleTint, 10);
        if (bRainbow) impact[2].randomStartGradient = palette;

        // 2) 큰 반짝이 별: 수관 둘레에서 세 개가 차례로 커졌다 작아지며 번쩍인다(앞쪽 빈 프레임으로 박자를 어긋낸다).
        SystemSpec glint = new SystemSpec
        {
            name = "TopGlint",
            cellPx = 9,
            rows = new[]
            {
                new[] { Plus3, Star7, Star9, Star7, Plus3, Dot, Empty, Empty },
                new[] { Empty, Empty, Plus3, Star7, Star9, Star7, Plus3, Dot },
                new[] { Empty, Empty, Empty, Empty, Plus3, Star7, Star9, Plus3 },
            },
            count = 3,
            lifetime = new Vector2(0.55f, 0.6f),
            speed = new Vector2(0.6f, 1.2f),
            shapeRadius = 0.35f,
            drag = 5.0f,
            colorA = Color.white,
            colorB = Color.white,
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, _lineTint) }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.6f) }),
            sortingOffset = OrderFlash,
        };

        // 3) 보석 가루: 분수처럼 높이 솟았다가 반짝이며 쏟아진다.
        SystemSpec rain = new SystemSpec
        {
            name = "TopRain",
            rows = new[]
            {
                new[] { Diamond3, Dot, Diamond3, DotL, Diamond3, Dot },
                new[] { Dot, Diamond3, DotL, Diamond3, Dot, Diamond3 },
            },
            count = 12,
            lifetime = new Vector2(0.75f, 0.95f),
            speed = new Vector2(0.5f, 1.2f),
            shapeRadius = 0.2f,
            gravity = 0.65f,
            drag = 0.5f,
            rise = new Vector2(1.8f, 2.8f),
            randomStartGradient = palette,
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "F0F0F0") }, new[] { Alpha(0.0f, 0.9f), Alpha(1.0f, 0.3f) }),
            sortingOffset = OrderGlow,
            randomStartFrame = true,
        };

        // ── 밑동 ──
        SystemSpec chip = BuildChipSpec(false, Color.white, 8);
        chip.randomStartGradient = palette;
        SystemSpec ring = BuildRingSpec(ERingStyle.Solid, 0.32f, Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, _lineTint) }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.1f) }));

        return new StageSpec
        {
            key = _key,
            top = Concat(new[] { shard }, Concat(impact, new[] { glint, rain })),
            bottom = new[] { chip, ring },
        };
    }

    // 1스테이지(참나무·소나무·자작나무): 기존 잎 폭발·밑동 폭발은 그대로 두고, 그 위에 수관 임팩트만 더한다.
    // 루트(섬광)는 색을 덮어쓰지 않고 재생한다(InDungeonVFXManager.PlayTreeDeadVFX).
    private static StageSpec BuildLeafSpec()
    {
        return new StageSpec
        {
            key = "Leaf",
            top = BuildImpactSpecs("E9FFB8", "FFF8D0", "C8F07A", "FFE45C", "FFB52E"),
            bottom = new SystemSpec[0],
        };
    }

    private static StageSpec BuildSporeSpec()
    {
        // ── 수관 ──
        // 1) 솜뭉치: 퐁 하고 퍼진 뒤 강한 감속으로 공중에 머물며 살짝 떠오르다 한 단계씩 작아진다. 일부는 민트빛 갓을 얹고 있다.
        SystemSpec puff = new SystemSpec
        {
            name = "TopPuff",
            rows = new[]
            {
                new[] { PuffCap6, Puff5, Puff4, Puff3, Block2 },
                new[] { Cluster7, Puff5, Puff4, Puff3, Block2 },
                new[] { PuffCap5, Puff5, Puff4, Puff3, Block2 },
                new[] { Puff6, Puff5, Puff4, Puff3, Block2 },
            },
            frameStarts = new[] { 0.0f, 0.35f, 0.55f, 0.72f, 0.86f },
            count = 12,
            lifetime = new Vector2(0.6f, 0.85f),
            speed = new Vector2(1.6f, 3.0f),
            shapeRadius = 0.18f,
            drag = 6.0f,
            rise = new Vector2(0.1f, 0.25f),
            colorA = Hex("A38EDD"),
            colorB = Hex("DDD1FF"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "E6E6F0") }, new[] { Alpha(0.0f, 0.0f), Alpha(1.0f, 0.0f) }),
            bodyGlow = false,
            accentColor = Hex("C9FFF6"),
            accentGlow = new Vector2(1.25f, 1.25f),
            sortingOffset = OrderBody,
        };

        // 2) 포자 갓: 떨어져 나온 민트빛 덩이가 둥실 떠오르며 흔들리다 작아진다(옅게 빛난다).
        SystemSpec cap = new SystemSpec
        {
            name = "TopCap",
            rows = new[]
            {
                new[] { Cap5, Cap4, Cap3, Dot },
                new[] { Cap4, Cap4, Cap3, Dot },
            },
            frameStarts = new[] { 0.0f, 0.45f, 0.7f, 0.88f },
            count = 4,
            lifetime = new Vector2(0.9f, 1.2f),
            speed = new Vector2(0.8f, 1.4f),
            shapeRadius = 0.22f,
            drag = 3.5f,
            rise = new Vector2(0.3f, 0.45f),
            noiseStrength = 0.25f,
            noiseFrequency = 1.2f,
            noiseScroll = 0.6f,
            colorA = Hex("D2FFF7"),
            colorB = Hex("A6F1E6"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(0.6f, "F2FFFC"), Key(1.0f, "B9D9D6") }, new[] { Alpha(0.0f, 0.55f), Alpha(0.6f, 0.35f), Alpha(1.0f, 0.1f) }),
            sortingOffset = OrderGlow,
        };

        // 3) 포자 티끌: `+` 와 `.` 를 오가며 반짝이고, 바람에 흔들리며 천천히 떠오른다.
        SystemSpec mote = new SystemSpec
        {
            name = "TopMote",
            rows = new[]
            {
                new[] { Plus3Soft, Dot, Plus3Soft, Dot, DotL },
                new[] { Dot, Plus3Soft, Dot, Dot, DotL },
            },
            count = 10,
            lifetime = new Vector2(0.9f, 1.4f),
            speed = new Vector2(0.3f, 0.9f),
            shapeRadius = 0.3f,
            drag = 2.0f,
            rise = new Vector2(0.3f, 0.6f),
            noiseStrength = 0.35f,
            noiseFrequency = 1.5f,
            noiseScroll = 0.8f,
            colorA = Hex("FFFFFF"),
            colorB = Hex("B5FFF0"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "C8D8E0") }, new[] { Alpha(0.0f, 0.7f), Alpha(1.0f, 0.2f) }),
            sortingOffset = OrderBack,
            randomStartFrame = true,
        };

        // ── 밑동 ──
        // 1) 껍질 부스러기: 낮게 튀었다 떨어진다.
        SystemSpec chip = BuildChipSpec(false, Color.white, 7);

        // 2) 솜먼지: 옅은 솜뭉치가 바닥을 따라 납작하게 퍼지며 작아진다.
        SystemSpec dust = new SystemSpec
        {
            name = "BottomDust",
            rows = new[]
            {
                new[] { Puff4, Puff4, Puff3, Block2 },
                new[] { Puff5, Puff4, Puff3, Block2 },
            },
            frameStarts = new[] { 0.0f, 0.4f, 0.65f, 0.85f },
            count = 6,
            lifetime = new Vector2(0.4f, 0.6f),
            speed = new Vector2(1.2f, 2.0f),
            shapeRadius = 0.1f,
            shapeYScale = 0.35f,
            drag = 4.5f,
            rise = new Vector2(0.05f, 0.15f),
            colorA = Hex("F1EAFF"),
            colorB = Hex("DDFBF5"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "E0E0EC") }, new[] { Alpha(0.0f, 0.0f), Alpha(1.0f, 0.0f) }),
            sortingOffset = OrderBody,
        };

        // 솜뭉치·갓·솜먼지는 명암을 밝은 쪽·조금 어두운 쪽 두 단으로만 칠해 그라데이션을 줄인다(같은 모양을 쓰는 용암 계열은 그대로).
        puff.twoTone = true;
        cap.twoTone = true;
        dust.twoTone = true;

        // 3) 바닥 고리: 민트빛 실선 고리가 번지다가 마지막에 점선으로 풀린다.
        SystemSpec ring = BuildRingSpec(ERingStyle.Solid, 0.32f, Grad(new[] { Key(0.0f, "E9FFFA"), Key(1.0f, "A6E6DA") }, new[] { Alpha(0.0f, 0.9f), Alpha(1.0f, 0.0f) }));

        return new StageSpec
        {
            key = "Spore",
            top = Concat(new[] { puff, cap, mote }, BuildImpactSpecs("DFFFF8", "F4EEFF", "A6E6DA", "C9FFF6", "B9A6F0")),
            bottom = new[] { chip, dust, ring },
        };
    }

    private static StageSpec BuildStarSpec()
    {
        // ── 수관 ──
        // 1) 밤하늘 조각: 별점이 박힌 수관 조각이 포물선으로 떨어지며 작아진다(별점은 반짝이다 식는다).
        SystemSpec shard = new SystemSpec
        {
            name = "TopShard",
            rows = new[]
            {
                new[] { Shard3, ShardSmall, DotL },
                new[] { Shard32, ShardSmall, DotL },
                new[] { Shard23, Block2Dark, DotM },
            },
            frameStarts = new[] { 0.0f, 0.55f, 0.82f },
            count = 13,
            lifetime = new Vector2(0.45f, 0.7f),
            speed = new Vector2(2.0f, 3.4f),
            shapeRadius = 0.2f,
            gravity = 0.35f,
            drag = 2.6f,
            colorA = Hex("2C59A2"),
            colorB = Hex("5098CF"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "C0C8E0") }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.0f) }),
            bodyGlow = false,
            accentColor = Hex("FFFFFF"),
            accentGlow = new Vector2(0.75f, 2.0f),
            sortingOffset = OrderBody,
        };

        // 2) 별 섬광: 쓰러지는 순간 수관 한가운데서 큰 도트 별이 번쩍이고 계단식으로 줄어든다.
        SystemSpec flash = new SystemSpec
        {
            name = "TopFlash",
            cellPx = 12,
            rows = new[] { new[] { Star9, Star7, Plus5, Plus3, Dot } },
            frameStarts = new[] { 0.0f, 0.25f, 0.5f, 0.72f, 0.88f },
            count = 1,
            lifetime = new Vector2(0.2f, 0.2f),
            colorA = Hex("FFFFFF"),
            colorB = Hex("FFFFFF"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "BFEFFF") }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.7f) }),
            sortingOffset = OrderFlash,
        };

        // 3) 풀려난 별: 수관에 박혀 있던 별(셋 중 하나는 초승달)이 퍼져 나가 머물며 반짝이다가 푸르게 식는다.
        SystemSpec freed = new SystemSpec
        {
            name = "TopFreed",
            rows = new[]
            {
                new[] { Star5, Plus3, Dot, Plus3, Star5, Plus3, Dot },
                new[] { Plus3, Star5, Plus3, Dot, Plus3, Dot, Dot },
                new[] { Crescent, Crescent, Crescent, Crescent, CrescentSmall, CrescentSmall, Dot },
            },
            count = 5,
            lifetime = new Vector2(0.8f, 1.15f),
            speed = new Vector2(1.0f, 1.8f),
            shapeRadius = 0.15f,
            gravity = 0.03f,
            drag = 3.5f,
            colorA = Hex("FFFFFF"),
            colorB = Hex("FFF0A8"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(0.6f, "F0F6FF"), Key(1.0f, "8CA8FF") }, new[] { Alpha(0.0f, 1.0f), Alpha(0.6f, 0.6f), Alpha(1.0f, 0.2f) }),
            sortingOffset = OrderGlow,
        };

        // 4) 별가루: 깜빡이며 밑동 높이까지 사르르 내려앉는다.
        SystemSpec dust = new SystemSpec
        {
            name = "TopDust",
            rows = new[]
            {
                new[] { Dot, Dot, Empty, Dot, DotL, Empty },
                new[] { Dot, Empty, Dot, Dot, Empty, DotL },
            },
            count = 14,
            lifetime = new Vector2(0.9f, 1.3f),
            speed = new Vector2(0.4f, 1.0f),
            shapeRadius = 0.3f,
            gravity = 0.06f,
            drag = 2.5f,
            rise = new Vector2(-0.4f, -0.25f),
            colorA = Hex("FFFFFF"),
            colorB = Hex("9EDBFF"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "8FA6FF") }, new[] { Alpha(0.0f, 0.75f), Alpha(1.0f, 0.15f) }),
            sortingOffset = OrderBack,
            randomStartFrame = true,
        };

        // ── 밑동 ──
        SystemSpec chip = BuildChipSpec(false, Color.white, 6);

        // 2) 바닥 별: 밑동 둘레 바닥에서 작은 별이 반짝이다 꺼진다.
        SystemSpec sparkle = new SystemSpec
        {
            name = "BottomSparkle",
            rows = new[]
            {
                new[] { Plus3, Dot, Plus3, Dot, Empty },
                new[] { Dot, Plus3, Dot, Dot, Empty },
            },
            count = 5,
            lifetime = new Vector2(0.5f, 0.8f),
            speed = new Vector2(0.6f, 1.2f),
            shapeRadius = 0.25f,
            shapeYScale = 0.45f,
            drag = 4.0f,
            colorA = Hex("FFFFFF"),
            colorB = Hex("BFEFFF"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "9FB8FF") }, new[] { Alpha(0.0f, 0.8f), Alpha(1.0f, 0.2f) }),
            sortingOffset = OrderGlow,
            randomStartFrame = true,
        };

        // 3) 바닥 고리: 점선 별빛 고리가 번진다.
        SystemSpec ring = BuildRingSpec(ERingStyle.Dotted, 0.36f, Grad(new[] { Key(0.0f, "FFFFFF"), Key(0.5f, "CFE8FF"), Key(1.0f, "8FA6FF") }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.1f) }));

        return new StageSpec
        {
            key = "Star",
            // 별빛만 임팩트 섬광이 맨 아래다(머티리얼을 계열마다 따로 쓰던 때 실제로 그려지던 순서)
            centerDrawOrder = new[] { "ImpactFlash", "TopFlash", "ImpactLines" },
            top = Concat(new[] { shard, flash, freed, dust }, BuildImpactSpecs("D8F4FF", "FFFFFF", "8FB4FF", "FFF6C8", "CCFDFC")),
            bottom = new[] { chip, sparkle, ring },
        };
    }

    private static StageSpec BuildMagmaSpec()
    {
        // ── 수관 ──
        // 1) 결정 조각: 모서리가 달아오른 조각이 무겁게 튀어 올랐다 떨어지며, 모서리가 주황에서 검붉게 식는다.
        SystemSpec shard = new SystemSpec
        {
            name = "TopShard",
            rows = new[]
            {
                new[] { CrystalA, CrystalA2, HotChip2, DotL },
                new[] { CrystalB, CrystalB2, HotChip2, DotL },
                new[] { CrystalC, CrystalA2, Block2Dark, DotM },
            },
            frameStarts = new[] { 0.0f, 0.5f, 0.72f, 0.88f },
            count = 12,
            lifetime = new Vector2(0.5f, 0.7f),
            speed = new Vector2(2.1f, 3.4f),
            shapeRadius = 0.2f,
            gravity = 0.45f,
            drag = 2.0f,
            rise = new Vector2(0.6f, 1.2f),
            colorA = Hex("290000"),
            colorB = Hex("6C0400"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "C8C0C0") }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.0f) }),
            bodyGlow = false,
            accentColor = Hex("FF7A2E"),
            accentGlow = new Vector2(0.55f, 2.0f),
            sortingOffset = OrderBody,
        };

        // 2) 용암 방울: 흰빛으로 튀어 포물선을 그리며 주황 -> 빨강 -> 검붉게 식는다.
        SystemSpec drop = new SystemSpec
        {
            name = "TopDrop",
            rows = new[]
            {
                new[] { Block2, Block2, Dot, Dot },
                new[] { Teardrop, Block2, Dot, Dot },
            },
            frameStarts = new[] { 0.0f, 0.4f, 0.65f, 0.85f },
            count = 8,
            lifetime = new Vector2(0.45f, 0.65f),
            speed = new Vector2(0.6f, 1.2f),
            shapeRadius = 0.15f,
            gravity = 0.6f,
            rise = new Vector2(1.6f, 2.8f),
            colorA = Hex("FFFFFF"),
            colorB = Hex("FFFFFF"),
            overLifetime = Grad(
                new[] { Key(0.0f, "FFF4B8"), Key(0.2f, "FFC046"), Key(0.5f, "F0602A"), Key(0.8f, "8E2414"), Key(1.0f, "4A1712") },
                new[] { Alpha(0.0f, 1.0f), Alpha(0.3f, 0.8f), Alpha(0.6f, 0.35f), Alpha(0.85f, 0.0f) }),
            sortingOffset = OrderGlow,
        };

        // 3) 깨짐 섬광: 들쭉날쭉한 도트 폭발이 한 번 번쩍인다.
        SystemSpec flash = new SystemSpec
        {
            name = "TopFlash",
            rows = new[] { new[] { Burst7, Diamond5, Plus3, Dot } },
            frameStarts = new[] { 0.0f, 0.3f, 0.6f, 0.82f },
            count = 1,
            lifetime = new Vector2(0.16f, 0.16f),
            colorA = Hex("FFE9A8"),
            colorB = Hex("FFE9A8"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "FF9A5A") }, new[] { Alpha(0.0f, 1.0f), Alpha(1.0f, 0.7f) }),
            sortingOffset = OrderFlash,
        };

        // 4) 그을음: 잿빛 덩이가 흔들리며 피어오르다 작아진다(발광 없음).
        SystemSpec ash = new SystemSpec
        {
            name = "TopAsh",
            rows = new[]
            {
                new[] { Ash4, Puff3, Block2Dark, DotM },
                new[] { Puff3, Puff3, Block2Dark, DotM },
            },
            frameStarts = new[] { 0.0f, 0.45f, 0.7f, 0.88f },
            count = 5,
            lifetime = new Vector2(0.75f, 1.05f),
            speed = new Vector2(0.4f, 0.8f),
            shapeRadius = 0.18f,
            drag = 2.5f,
            rise = new Vector2(0.45f, 0.65f),
            noiseStrength = 0.2f,
            noiseFrequency = 1.0f,
            noiseScroll = 0.5f,
            colorA = Hex("4D3F49"),
            colorB = Hex("66545E"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "C8C8C8") }, new[] { Alpha(0.0f, 0.0f), Alpha(1.0f, 0.0f) }),
            sortingOffset = OrderBack,
        };

        // 5) 불티: 1px 불티가 깜빡이며 위로 날리다 식는다.
        SystemSpec cinder = new SystemSpec
        {
            name = "TopCinder",
            rows = new[]
            {
                new[] { Dot, Dot, Empty, Dot, Dot, Empty },
                new[] { Dot, Empty, Dot, Dot, Empty, Dot },
            },
            count = 5,
            lifetime = new Vector2(0.55f, 0.85f),
            speed = new Vector2(0.3f, 0.7f),
            shapeRadius = 0.2f,
            drag = 1.5f,
            rise = new Vector2(0.7f, 1.1f),
            noiseStrength = 0.4f,
            noiseFrequency = 2.0f,
            noiseScroll = 1.0f,
            colorA = Hex("FFFFFF"),
            colorB = Hex("FFFFFF"),
            overLifetime = Grad(
                new[] { Key(0.0f, "FFD27A"), Key(0.4f, "FF7A2E"), Key(0.8f, "B8321A"), Key(1.0f, "4A1A12") },
                new[] { Alpha(0.0f, 0.85f), Alpha(0.4f, 0.6f), Alpha(0.8f, 0.2f), Alpha(1.0f, 0.0f) }),
            sortingOffset = OrderGlow,
            randomStartFrame = true,
        };

        // ── 밑동 ──
        // 1) 숯 부스러기: 한 픽셀이 달아올라 있다가 식는다.
        SystemSpec chip = BuildChipSpec(true, Hex("FF7A2E"), 7);

        // 2) 그을음: 바닥을 따라 낮게 깔린다.
        SystemSpec soot = new SystemSpec
        {
            name = "BottomSoot",
            rows = new[]
            {
                new[] { Ash4, Puff3, Block2Dark, DotM },
                new[] { Puff3, Puff3, Block2Dark, DotM },
            },
            frameStarts = new[] { 0.0f, 0.45f, 0.7f, 0.88f },
            count = 4,
            lifetime = new Vector2(0.45f, 0.65f),
            speed = new Vector2(0.8f, 1.4f),
            shapeRadius = 0.1f,
            shapeYScale = 0.4f,
            drag = 4.0f,
            rise = new Vector2(0.1f, 0.3f),
            colorA = Hex("3E3239"),
            colorB = Hex("55464E"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "C8C8C8") }, new[] { Alpha(0.0f, 0.0f), Alpha(1.0f, 0.0f) }),
            sortingOffset = OrderBack,
        };

        // 3) 바닥 고리: 끊어진 불고리가 번지며 식는다.
        SystemSpec ring = BuildRingSpec(ERingStyle.Broken, 0.3f, Grad(
            new[] { Key(0.0f, "FFE08A"), Key(0.35f, "FF8A3A"), Key(0.75f, "C8401E"), Key(1.0f, "6A1C12") },
            new[] { Alpha(0.0f, 1.0f), Alpha(0.5f, 0.4f), Alpha(1.0f, 0.0f) }));

        return new StageSpec
        {
            key = "Magma",
            top = Concat(new[] { shard, drop, flash, ash, cinder }, BuildImpactSpecs("FFB45A", "FFE9A8", "FF6A2A", "FFD27A", "FF7A2E")),
            bottom = new[] { chip, soot, ring },
        };
    }

    // 밑동 껍질 부스러기(루트, 실행 중 나무 bottom 색). _hot이면 한 픽셀이 달아올라 있다가 식는다.
    private static SystemSpec BuildChipSpec(bool _hot, Color _accent, int _count)
    {
        return new SystemSpec
        {
            name = "BottomChip",
            rows = _hot
                ? new[]
                {
                    new[] { HotChip2, HotChip2, DotA },
                    new[] { HotChip21, HotChip21, DotA },
                    new[] { HotChip12, Chip12, DotM },
                }
                : new[]
                {
                    new[] { Chip2, Chip2, DotL },
                    new[] { Chip21, Chip21, DotL },
                    new[] { Chip12, Chip12, DotM },
                },
            frameStarts = new[] { 0.0f, 0.6f, 0.85f },
            count = _count,
            lifetime = new Vector2(0.35f, 0.55f),
            speed = new Vector2(1.6f, 2.8f),
            shapeRadius = 0.12f,
            shapeYScale = 0.4f,
            gravity = 0.4f,
            drag = 2.6f,
            rise = new Vector2(0.6f, 1.0f),
            colorA = Hex("442E47"),
            colorB = Hex("7A5380"),
            overLifetime = Grad(new[] { Key(0.0f, "FFFFFF"), Key(1.0f, "D0D0D0") }, new[] { Alpha(0.0f, _hot ? 1.0f : 0.0f), Alpha(1.0f, 0.0f) }),
            bodyGlow = false,
            accentColor = _accent,
            accentGlow = _hot ? new Vector2(0.55f, 1.8f) : Vector2.one,
            sortingOffset = OrderBody,
        };
    }

    // 바닥 충격파 고리(밑동 자리에 1개). 가로 반지름 5 -> 19px로 처음엔 빠르게, 끝으로 갈수록 느리게 번진다.
    // 앞 세 프레임은 2px 굵기로 묵직하게 터지고, 마지막 두 프레임은 성글게 풀린다.
    private static SystemSpec BuildRingSpec(ERingStyle _style, float _lifetime, Gradient _overLifetime)
    {
        return new SystemSpec
        {
            name = "BottomRing",
            cellPx = RingCell,
            rows = new[] { Frames(GroundRing + GroundRingFrames * (int)_style, GroundRingFrames) },
            frameStarts = new[] { 0.0f, 0.1f, 0.24f, 0.42f, 0.64f, 0.84f },
            count = 1,
            lifetime = new Vector2(_lifetime, _lifetime),
            colorA = Color.white,
            colorB = Color.white,
            overLifetime = _overLifetime,
            ground = true,
        };
    }

    // ───────────────────────── 머티리얼 ─────────────────────────

    // 시스템별 머티리얼. 속성(칸 크기·모양 번호표·명암 단·몸통 발광·강조색·강조 발광)이 모두 같은 시스템끼리는 머티리얼 하나를 같이 쓴다
    // (이름은 처음 쓰는 계열·시스템 이름을 따른다). 반환 배열은 _systems와 같은 순서다.
    private static Material[] BuildMaterials(System.Collections.Generic.List<SystemSpec> _systems, System.Collections.Generic.List<string> _owners, Shader _shader, string _folder)
    {
        Material[] materials = new Material[_systems.Count];
        System.Collections.Generic.Dictionary<string, Material> byProps = new System.Collections.Generic.Dictionary<string, Material>(_systems.Count);
        for (int i = 0; i < _systems.Count; i++)
        {
            SystemSpec s = _systems[i];
            string propsKey = ShapeKey(s)
                + "|" + (s.bodyGlow ? 1 : 0)
                + "|" + ColorUtility.ToHtmlStringRGBA(s.accentColor)
                + "|" + s.accentGlow.x.ToString("R") + "," + s.accentGlow.y.ToString("R");

            Material material;
            if (byProps.TryGetValue(propsKey, out material))
            {
                materials[i] = material;
                continue;
            }

            string path = _folder + "/M_TreeDead_" + _owners[i] + "_" + s.name + ".mat";
            material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (null == material)
            {
                material = new Material(_shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != _shader)
            {
                material.shader = _shader;
            }

            SetShapeTable(material, s);
            material.SetFloat("_GlowMin", 1.0f);
            material.SetFloat("_GlowMax", GlowMax);
            material.SetFloat("_BodyGlow", s.bodyGlow ? 1.0f : 0.0f);
            material.SetColor("_AccentColor", s.accentColor);
            material.SetFloat("_AccentGlowMin", s.accentGlow.x);
            material.SetFloat("_AccentGlowMax", s.accentGlow.y);
            material.SetFloat("_PixelsPerUnit", PixelsPerUnit);
            RemoveStaleProperties(material);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            byProps.Add(propsKey, material);
            materials[i] = material;
        }

        return materials;
    }

    // 행마다 프레임 수가 다르면 마지막 프레임을 이어 쓴다.
    private static int ShapeAt(SystemSpec _spec, int _row, int _frame)
    {
        int[] row = _spec.rows[_row];
        return row[Mathf.Min(_frame, row.Length - 1)];
    }

    // 셰이더가 읽는 모양 번호표(행 r의 프레임 0~3은 _Row{r}A, 4~7은 _Row{r}B)를 넣는다.
    private static void SetShapeTable(Material _material, SystemSpec _spec)
    {
        int frames = FrameCount(_spec);
        if (_spec.rows.Length > MaxShapeRows || frames > MaxShapeFrames)
        {
            Debug.LogError("[TreeDeadStageVfxBuilder] 모양 번호표가 셰이더가 받는 크기보다 큽니다: " + _spec.name + " (" + _spec.rows.Length + "행 x " + frames + "프레임)");
        }

        _material.SetFloat("_CellPx", _spec.cellPx);
        _material.SetVector("_Grid", new Vector4(frames, _spec.rows.Length, 0.0f, 0.0f));
        _material.SetFloat("_TwoTone", _spec.twoTone ? 1.0f : 0.0f);
        for (int r = 0; r < MaxShapeRows; r++)
        {
            Vector4 a = Vector4.zero;
            Vector4 b = Vector4.zero;
            for (int f = 0; r < _spec.rows.Length && f < Mathf.Min(frames, MaxShapeFrames); f++)
            {
                if (f < 4) a[f] = ShapeAt(_spec, r, f);
                else b[f - 4] = ShapeAt(_spec, r, f);
            }

            _material.SetVector("_Row" + r + "A", a);
            _material.SetVector("_Row" + r + "B", b);
        }
    }

    // 시스템의 모양을 그대로 나타내는 키(칸 크기 + 명암 단 + 행·프레임별 모양 번호). 키가 같으면 그려지는 픽셀이 같다.
    private static string ShapeKey(SystemSpec _spec)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
        sb.Append(_spec.cellPx).Append(_spec.twoTone ? "t#" : "#");
        int frames = FrameCount(_spec);
        for (int r = 0; r < _spec.rows.Length; r++)
        {
            for (int f = 0; f < frames; f++) sb.Append(ShapeAt(_spec, r, f)).Append('|');
            sb.Append(';');
        }

        return sb.ToString();
    }

    // 지금 셰이더에 없는 저장 값을 지운다. 셰이더를 바꿔도 예전 셰이더의 값(텍스처 참조 등)은 에셋에 남아 그 텍스처가 빌드에 딸려 들어간다.
    // 값을 모두 넣은 뒤에 부른다(먼저 비우면 바로 다음에 넣는 값이 저장되지 않는다).
    private static void RemoveStaleProperties(Material _material)
    {
        SerializedObject serialized = new SerializedObject(_material);
        SerializedProperty saved = serialized.FindProperty("m_SavedProperties");
        foreach (string listName in new[] { "m_TexEnvs", "m_Floats", "m_Colors" })
        {
            SerializedProperty list = saved.FindPropertyRelative(listName);
            for (int i = list.arraySize - 1; i >= 0; i--)
            {
                string propertyName = list.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue;
                if (_material.shader.FindPropertyIndex(propertyName) < 0) list.DeleteArrayElementAtIndex(i);
            }
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    // 이 빌더 전용 폴더에서 이번 빌드가 쓰지 않는 머티리얼을 지운다.
    private static void DeleteStaleMaterials(Material[] _materials, string _materialFolder)
    {
        System.Collections.Generic.HashSet<string> keep = new System.Collections.Generic.HashSet<string>();
        for (int i = 0; i < _materials.Length; i++) keep.Add(AssetDatabase.GetAssetPath(_materials[i]));

        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { _materialFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (keep.Contains(path)) continue;
            AssetDatabase.DeleteAsset(path);
        }
    }

    // ───────────────────────── 프리팹 ─────────────────────────

    // 기존 밑동 폭발 프리팹에서 큰 연기 덩이 자식을 찾는다.
    private static GameObject LoadReferenceSmoke()
    {
        GameObject reference = AssetDatabase.LoadAssetAtPath<GameObject>(ReferenceBottomPrefabPath);
        if (null == reference) return null;

        foreach (ParticleSystem ps in reference.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (ReferenceSmokeChildName == ps.name) return ps.gameObject;
        }

        return null;
    }

    // _extraChild: 원본 그대로 복사해 자식으로 넣을 기존 이펙트 시스템(밑동의 큰 연기 덩이). 없으면 null.
    private static ParticleSystem BuildPrefab(string _name, SystemSpec[] _systems, Material[] _materials, ParticleSystemRenderer _reference, GameObject _extraChild)
    {
        string path = PrefabFolder + "/" + _name + ".prefab";

        // 매번 새로 만든다(이전 구성의 자식/모듈 값이 남지 않게). 같은 경로에 덮어써서 GUID는 유지된다.
        GameObject root = new GameObject(_name);
        try
        {
            float maxLifetime = 0.0f;
            for (int i = 0; i < _systems.Length; i++) maxLifetime = Mathf.Max(maxLifetime, _systems[i].lifetime.y);
            if (null != _extraChild) maxLifetime = Mathf.Max(maxLifetime, _extraChild.GetComponent<ParticleSystem>().main.startLifetime.constantMax);

            for (int i = 0; i < _systems.Length; i++)
            {
                GameObject target = root;
                if (0 < i)
                {
                    target = new GameObject(_systems[i].name);
                    target.transform.SetParent(root.transform, false);
                }

                // 풀 경로에서는 루트가 멈추면 풀로 돌아가므로, 루트의 재생 길이를 자식 중 가장 긴 수명까지 늘려 둔다.
                float duration = (0 == i) ? maxLifetime : 0.05f;
                ConfigureSystem(target.AddComponent<ParticleSystem>(), _systems[i], _materials[i], _reference, duration);
            }

            if (null != _extraChild)
            {
                // 원본의 로컬 위치·모듈 값·머티리얼·정렬을 그대로 둔다(기존 밑동 폭발과 같은 연기).
                GameObject extra = Object.Instantiate(_extraChild, root.transform, false);
                extra.name = _extraChild.name;
            }

            if (null == PrefabUtility.SaveAsPrefabAsset(root, path))
            {
                Debug.LogError("[TreeDeadStageVfxBuilder] 프리팹 저장 실패: " + path);
                return null;
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
        }

        ParticleSystem prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<ParticleSystem>();
        if (false == PresentationLayer.VFX.SharedBurstEmitter.IsCompatible(prefab))
        {
            Debug.LogWarning("[TreeDeadStageVfxBuilder] 공유 이미터 조건에 맞지 않아 풀 경로로 재생됩니다: " + path);
        }

        return prefab;
    }

    private static void ConfigureSystem(ParticleSystem _ps, SystemSpec _spec, Material _material, ParticleSystemRenderer _reference, float _duration)
    {
        _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = _ps.main;
        main.duration = _duration;
        main.loop = false;
        main.prewarm = false;
        main.startDelay = 0.0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(_spec.lifetime.x, _spec.lifetime.y);
        main.startSpeed = new ParticleSystem.MinMaxCurve(_spec.speed.x, _spec.speed.y);
        main.startSize3D = false;
        main.startSize = _spec.cellPx / PixelsPerUnit; // 입자 크기 = 칸 크기(정수 픽셀)
        main.startRotation3D = false;
        main.startRotation = 0.0f;
        main.flipRotation = 0.0f;
        if (null != _spec.randomStartGradient)
        {
            ParticleSystem.MinMaxGradient randomColor = new ParticleSystem.MinMaxGradient(_spec.randomStartGradient);
            randomColor.mode = ParticleSystemGradientMode.RandomColor;
            main.startColor = randomColor;
        }
        else
        {
            main.startColor = new ParticleSystem.MinMaxGradient(_spec.colorA, _spec.colorB);
        }
        main.gravityModifier = _spec.gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.simulationSpeed = 1.0f;
        main.useUnscaledTime = false;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.playOnAwake = true;
        main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
        main.maxParticles = Mathf.Max(8, _spec.count * 4);
        main.stopAction = ParticleSystemStopAction.None;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.ringBufferMode = ParticleSystemRingBufferMode.Disabled;

        ParticleSystem.EmissionModule emission = _ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0.0f;
        emission.rateOverDistance = 0.0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, (short)_spec.count) });

        ParticleSystem.ShapeModule shape = _ps.shape;
        bool bPoint = _spec.shapeRadius <= 0.0f;
        shape.enabled = false == bPoint;
        if (false == bPoint)
        {
            shape.shapeType = ParticleSystemShapeType.Circle; // XY 평면(화면) 원
            shape.radius = _spec.shapeRadius;
            shape.radiusThickness = 1.0f;
            shape.arc = 360.0f;
            shape.arcMode = ParticleSystemShapeMultiModeValue.Random;
            shape.position = Vector3.zero;
            shape.rotation = Vector3.zero;
            shape.scale = new Vector3(1.0f, _spec.shapeYScale, 1.0f);
            shape.randomDirectionAmount = 0.0f;
            shape.alignToDirection = false;
        }

        ParticleSystem.VelocityOverLifetimeModule velocity = _ps.velocityOverLifetime;
        bool bRise = 0.0f != _spec.rise.x || 0.0f != _spec.rise.y;
        velocity.enabled = bRise;
        if (bRise)
        {
            // 세 축의 곡선 모드가 같아야 한다
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(0.0f, 0.0f);
            velocity.y = new ParticleSystem.MinMaxCurve(_spec.rise.x, _spec.rise.y);
            velocity.z = new ParticleSystem.MinMaxCurve(0.0f, 0.0f);
        }

        ParticleSystem.LimitVelocityOverLifetimeModule limit = _ps.limitVelocityOverLifetime;
        limit.enabled = 0.0f < _spec.drag;
        if (0.0f < _spec.drag)
        {
            limit.separateAxes = false;
            limit.limit = 100.0f; // 속도 상한은 쓰지 않고 선형 감속(drag)만 쓴다
            limit.dampen = 0.0f;
            limit.drag = _spec.drag;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
        }

        ParticleSystem.NoiseModule noise = _ps.noise;
        noise.enabled = 0.0f < _spec.noiseStrength;
        if (0.0f < _spec.noiseStrength)
        {
            noise.separateAxes = false;
            noise.strength = _spec.noiseStrength;
            noise.frequency = _spec.noiseFrequency;
            noise.scrollSpeed = _spec.noiseScroll;
            noise.damping = true;
            noise.octaveCount = 1;
            noise.quality = ParticleSystemNoiseQuality.Low;
            noise.positionAmount = 1.0f;
            noise.rotationAmount = 0.0f;
            noise.sizeAmount = 0.0f;
        }

        ParticleSystem.ColorOverLifetimeModule col = _ps.colorOverLifetime;
        col.enabled = null != _spec.overLifetime;
        if (null != _spec.overLifetime) col.color = new ParticleSystem.MinMaxGradient(_spec.overLifetime);

        int frames = FrameCount(_spec);
        ParticleSystem.TextureSheetAnimationModule sheet = _ps.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = frames;
        sheet.numTilesY = _spec.rows.Length;
        sheet.animation = ParticleSystemAnimationType.SingleRow;
        sheet.rowMode = ParticleSystemAnimationRowMode.Random;
        sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1.0f, BuildFrameCurve(_spec.frameStarts, frames));
        // 시작 프레임은 한 바퀴에 대한 비율(0~1)이다. 깜빡임 시스템만 입자마다 한 바퀴 안에서 랜덤하게 어긋난다.
        sheet.startFrame = _spec.randomStartFrame ? new ParticleSystem.MinMaxCurve(0.0f, 0.999f) : new ParticleSystem.MinMaxCurve(0.0f);
        sheet.cycleCount = 1;
        sheet.uvChannelMask = UnityEngine.Rendering.UVChannelFlags.UV0;

        // 쓰지 않는 모듈은 꺼 둔다
        ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = _ps.sizeOverLifetime;
        sizeOverLifetime.enabled = false;
        ParticleSystem.RotationOverLifetimeModule rotationOverLifetime = _ps.rotationOverLifetime;
        rotationOverLifetime.enabled = false;
        ParticleSystem.SubEmittersModule subEmitters = _ps.subEmitters;
        subEmitters.enabled = false;
        ParticleSystem.TrailModule trails = _ps.trails;
        trails.enabled = false;
        ParticleSystem.InheritVelocityModule inherit = _ps.inheritVelocity;
        inherit.enabled = false;

        ParticleSystemRenderer renderer = _ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.sharedMaterial = _material;
        renderer.sortMode = ParticleSystemSortMode.None;
        renderer.minParticleSize = 0.0f;
        renderer.maxParticleSize = 10.0f;
        renderer.pivot = Vector3.zero;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        if (_spec.ground)
        {
            renderer.sortingLayerName = GroundSortingLayer;
            renderer.sortingOrder = 0;
        }
        else
        {
            renderer.sortingLayerID = _reference.sortingLayerID;
            renderer.sortingOrder = _reference.sortingOrder + _spec.sortingOffset;
        }
        renderer.sortingFudge = _spec.sortingFudge;
    }

    // 프레임 i가 frameStarts[i]에 정확히 시작하도록 꺾은선 곡선을 만든다(프레임 번호 = floor(값 × 프레임 수)).
    private static AnimationCurve BuildFrameCurve(float[] _starts, int _frames)
    {
        AnimationCurve curve = new AnimationCurve();
        for (int i = 0; i < _frames; i++)
        {
            float t = (null != _starts) ? _starts[i] : (float)i / _frames;
            curve.AddKey(new Keyframe(t, (float)i / _frames));
        }

        curve.AddKey(new Keyframe(1.0f, (_frames - 0.01f) / _frames));

        for (int i = 0; i < curve.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
        }

        return curve;
    }

    // ───────────────────────── GameInstaller ─────────────────────────

    private static bool WireInstaller(string[] _tags, ParticleSystem[] _prefabs)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(InstallerPrefabPath);

        try
        {
            // 기존 나무 사망 이펙트(TreeDeadEffect_Top)가 등록된 VFXComponent에 같이 등록한다
            VFXComponent target = null;
            VFXComponent[] components = root.GetComponentsInChildren<VFXComponent>(true);
            for (int i = 0; i < components.Length && null == target; i++)
            {
                SerializedProperty list = new SerializedObject(components[i]).FindProperty("vfxPoolDataList");
                if (null == list) continue;
                for (int j = 0; j < list.arraySize; j++)
                {
                    if (ReferenceTag == list.GetArrayElementAtIndex(j).FindPropertyRelative("vfxTag").stringValue)
                    {
                        target = components[i];
                        break;
                    }
                }
            }

            if (null == target)
            {
                Debug.LogError("[TreeDeadStageVfxBuilder] GameInstaller에서 " + ReferenceTag + "가 등록된 VFXComponent를 찾지 못했습니다.");
                return false;
            }

            SerializedObject so = new SerializedObject(target);
            SerializedProperty poolList = so.FindProperty("vfxPoolDataList");
            for (int i = 0; i < _tags.Length; i++)
            {
                // 실제 재생은 공유 이미터가 맡으므로 풀은 공유 조건이 깨졌을 때의 예비 경로다. 상한은 기존 사망 이펙트와 같다.
                // 미리 만들 인스턴스는 0개: 나무 루트는 회전하지 않아 항상 공유 이미터로 재생되고, 풀 경로는 만일을 위한 대비라
                // 필요할 때만 늘어나면 된다. 상한(70)은 공유 이미터의 처음 입자 용량 계산에만 쓰인다(TryGetPoolConfig).
                SetPoolEntry(poolList, _tags[i], _prefabs[i], 0, 70);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, InstallerPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        return true;
    }

    private static void SetPoolEntry(SerializedProperty _list, string _tag, ParticleSystem _prefab, int _initial, int _max)
    {
        SerializedProperty entry = null;
        for (int i = 0; i < _list.arraySize; i++)
        {
            SerializedProperty candidate = _list.GetArrayElementAtIndex(i);
            if (_tag == candidate.FindPropertyRelative("vfxTag").stringValue)
            {
                entry = candidate;
                break;
            }
        }

        if (null == entry)
        {
            _list.InsertArrayElementAtIndex(_list.arraySize);
            entry = _list.GetArrayElementAtIndex(_list.arraySize - 1);
        }

        entry.FindPropertyRelative("vfxTag").stringValue = _tag;
        entry.FindPropertyRelative("effectPrefab").objectReferenceValue = _prefab;
        entry.FindPropertyRelative("initialPoolSize").intValue = _initial;
        entry.FindPropertyRelative("allowDynamicExpansion").boolValue = true;
        entry.FindPropertyRelative("maxPoolSize").intValue = _max;
        entry.FindPropertyRelative("uiParticleScale").floatValue = 0.0f;
    }

    // ───────────────────────── 도우미 ─────────────────────────

    private static ParticleSystemRenderer LoadReferenceRenderer()
    {
        GameObject reference = AssetDatabase.LoadAssetAtPath<GameObject>(ReferenceTopPrefabPath);
        return null != reference ? reference.GetComponent<ParticleSystemRenderer>() : null;
    }

    private static int FrameCount(SystemSpec _spec)
    {
        int frames = 0;
        for (int r = 0; r < _spec.rows.Length; r++) frames = Mathf.Max(frames, _spec.rows[r].Length);
        return frames;
    }

    private static SystemSpec[] Concat(SystemSpec[] _a, SystemSpec[] _b)
    {
        SystemSpec[] all = new SystemSpec[_a.Length + _b.Length];
        System.Array.Copy(_a, 0, all, 0, _a.Length);
        System.Array.Copy(_b, 0, all, _a.Length, _b.Length);
        return all;
    }

    private static void EnsureFolder(string _path)
    {
        if (AssetDatabase.IsValidFolder(_path)) return;
        string parent = Path.GetDirectoryName(_path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(_path));
    }

    private static Color Hex(string _hex)
    {
        Color color;
        ColorUtility.TryParseHtmlString("#" + _hex, out color);
        return color;
    }

    private static GradientColorKey Key(float _time, string _hex)
    {
        return new GradientColorKey(Hex(_hex), _time);
    }

    private static GradientAlphaKey Alpha(float _time, float _alpha)
    {
        return new GradientAlphaKey(_alpha, _time);
    }

    private static Gradient Grad(GradientColorKey[] _colors, GradientAlphaKey[] _alphas)
    {
        Gradient gradient = new Gradient();
        gradient.mode = GradientMode.Blend;
        gradient.SetKeys(_colors, _alphas);
        return gradient;
    }
}
#endif
