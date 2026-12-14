# 특성 찍기 이펙트 가이드 (TraitApplyFx)

특성창(TentUI)에서 특성을 찍을 때의 연출입니다. 승인된 시안 5(`Docs/Roguelike/_Work/TraitApplyFx/template.html`, "시안 코드가 정답")를 Unity UGUI로 옮겼습니다. 계획서는 `Docs/Roguelike/_Work/TraitApplyFx_Plan.md`(8-A 연결 + 잔재 정리)입니다.

세 갈래입니다.

| 이름 | 하는 일 | 스크립트 |
|---|---|---|
| ① 노드 임팩트 | 특성을 찍은 노드 위에서 0.9초(최대 레벨 1.0초) | `UI_TraitNodeImpactFx` |
| ② 희귀 노드 장식 | 이름에 서식 태그(`<...>`)가 있는 노드에 상시 | `UI_TraitRareNodeFx` |
| ③ 게이지 도착 | 경험치 비행이 도착한 메인 바·지역 바 | `UI_PrestigeArrivalFx` |

스크립트는 모두 `Assets/Scripts/Presentation Layer/UISystem/UIView/TentUI/TraitFx/`(네임스페이스 `PresentationLayer.VFX`)에 있습니다. 공통 식은 `TraitFxShared`, 게이지 도착의 부드러운 빛 그래픽은 `UI_TraitSoftQuads`, 희귀 노드 장식의 공유 층은 `UI_TraitRareLayer`(그래픽) + `UI_TraitRareLayers`(조정자)입니다(v1.2).

---

## 1. 연결 지점

| 파일 | 연결 |
|---|---|
| `AbilityNode.cs` | `traitImpactFx` / `traitRareFx` 직렬화 필드. `RefreshImportantNodeEffect()`가 희귀 노드이고 보이면 `traitRareFx.Show(GetRareIndex())`, 아니면 `Hide()`(희귀 장식 색은 상태와 무관하게 청록 고정이라 색 인자가 없다). `PlayApprovedNodeEffect()`가 `traitImpactFx.Play(currentNodeFrameColor, 최대 레벨 여부)`. `PlayMaxLevelUpEffect()`가 같은 프레임에 먼저 불리면 최대 레벨 임팩트(금색 2틱 백열) |
| `UI_TentAbilityComponent.cs` | `prestigeArrivalFx` / `traitRareLayers` 필드. `BuildNodesIfNeeded()`가 `BuildLines()` 뒤에 `traitRareLayers.Arrange(moveTarget, spawnedNodes)`를 부른다(희귀 공유 층 순서 맞춤, 노드는 한 번만 만들어진다). 경험치 비행 도착점을 `GetMainArrivalAnchor` / `GetRegionArrivalAnchor`(채움 끝 앵커)로 바꾸고, `ApplyExperienceArrival`이 `PlayAbilityHUDEffect` 직후 `PlayPrestigeArrivalFx(before, after)` 호출 |
| `AbilityRegionBar.cs` | `GetFillEndLocalX(경험치, 한계)` 추가(바에 반영되기 전 값으로 채움 끝 x를 구함) |
| 프리팹 | `AbilityNode.prefab`(임팩트 · 희귀 프레임 · 희귀 데이터 제공자), `AbilityHUD.prefab`(게이지 도착), `TentUI.prefab`(`prestigeArrivalFx` 연결 + `AbilityContent` 아래 희귀 공유 층 2장 + `UI_TraitRareLayers`, `traitRareLayers` 연결). 모두 `Assets/Scripts/.../TraitFx/Editor/TraitApplyFxBuilder.cs`(메뉴 `LumberBoy/VFX/Build Trait Apply Fx`)가 `PrefabUtility.LoadPrefabContents`로 만든다. 여러 번 실행해도 같은 결과 |

- 희귀 위상·난수 시드는 `GetRareIndex() = (int)(((uint)(int)skillType * 2654435761u) >> 20)`(노드 데이터 ID 해시). 같은 노드는 항상 같은 값입니다.
- 희귀 판정은 `displayName`에 `<...>` 서식 태그가 있는지입니다(기존 `HasMarkupTag`). 현재 데이터: Full 204개 중 104개, NGPlus 205개 중 105개, Demo 34개 중 7개.

## 2. 에셋

| 종류 | 경로 |
|---|---|
| 셰이더 | `Assets/Shaders/VFX/UITraitFrameFlow.shader`(프레임 색 흐름, 알파 블렌드), `UITraitFxCombined.shader`(희귀 공유 층용 합친 셰이더, 미리 곱한 알파 블렌드, v1.2) |
| 머티리얼 | `Assets/Graphics/VFX/Materials/M_UITraitFrameFlow.mat`, `M_UITraitFxCombined.mat`(`_ColFrame`, `_ColMint`, `_ColViolet`, `_HaloRect`, `_GlowMax`). 그 밖에는 기존 `M_UILootGlowAdd`(가산) / `M_UILootGlowFlash`(덮기, TintScale 2) / `M_UILootParticles`(픽셀)를 재사용(임팩트 · 게이지 도착) |
| 텍스처 | `Assets/Graphics/VFX/TraitFx/` — `T_TraitNodeHalo_Impact`(r6.5, 62px), `T_TraitNodeHalo_Max`(r8, 68px), `T_TraitRareFrame_00..11`(32x32), `T_TraitSoftDot`(64x64, 게이지 도착용), `T_TraitFxAtlas`(136x68, 희귀 공유 층 아틀라스: 희귀 후광 r7 64px + 부드러운 점 64px, 사이 2텍셀 투명 여백), `T_TraitBadgeMask_00..10`(32x32, `AbilityLevels.png` 각 칸에서 최대 채널 > 200인 픽셀만 남긴 마스크). 후광은 노드 모양 구멍이 뚫려 있고 알파 = 0.6·블러(0.35r) + 0.4·블러(0.75r). 빌더가 다시 굽는다. v1.2에서 `T_TraitNodeHalo_Rare_00..11`, `M_UITraitRareHalo`, `UITraitRareHalo.shader`를 지웠다(참조 0 확인) |

- **프레임 위상은 텍스처 R 채널**입니다. 희귀 프레임 스프라이트가 위상 12종이고, 노드 해시를 12로 나눈 나머지로 고릅니다. 정점 알파에 위상을 실으면 노드 루트 `CanvasGroup`(가격 필터 흐림, 알파 0.1)이 곱해져 깨지기 때문입니다. 후광은 v1.2부터 공유 층에서 그리므로 위상을 **정점 rgb.r**에 싣습니다(아래 5장).
- 셰이더에 `_FixedTime`(기본 −1 = `_Time.y`)이 있어 검수 하네스가 같은 시각의 프레임을 뽑을 수 있습니다. 게임에서는 건드리지 않습니다.
- 모든 이펙트 텍스처는 PPU 1, Point, 비압축, sRGB 끔(R 채널 값이 그대로 읽히도록)입니다. 이 캔버스는 `referencePixelsPerUnit` 32라서 `SetNativeSize()`를 쓰면 32배로 커집니다. 크기는 `sprite.rect.size`로 직접 정합니다.

## 3. 색·정점 규약

- 정점 색에 감마 rgb를 넣으면 엔진이 선형으로 바꿔 셰이더에 넘깁니다(`m_VertexColorAlwaysGammaSpace: 0`, 선형 색 공간). 알파는 바뀌지 않습니다. 그래서 코드는 선형 팔레트 색을 감마(`LinearToGammaSpace` 표)로 바꿔 `Color32`에 담습니다(`TraitFxShared.PixColor/AddColor/OverColor`).
- 가산·픽셀: 정점 rgb = 감마(c), 정점 알파 = 세기 / 2.5(`UIGlow` 셰이더가 알파 × 2.5를 곱함). 시안 `pix(c, s)`와 같은 결과입니다.
- 덮기(`M_UILootGlowFlash`, TintScale 2): 정점 rgb = 감마(c · s / 2), 알파 = 덮기 알파.
- 시안은 y가 아래쪽 +, UGUI는 위쪽 +입니다. 칸은 `(x, −y−1)`, 연속 좌표는 `(x, −y)`로 옮겼습니다. `Math.round`는 `floor(v + 0.5)`(`TraitFxShared.Round`).
- 난수는 시안과 같은 mulberry32(`TraitRng`)입니다. 노드 임팩트 시드는 `재생 횟수 × 7919 + 12345`(조각은 `^ 0xA5A5`), 게이지 도착 시드는 `floor(now × 1000) ^ 0xBEEF`(지역은 `^ 0xCAFE`).

## 4. ① 노드 임팩트 (`UI_TraitNodeImpactFx`)

시안 `drawImpact` 그대로입니다. 시간은 30fps 틱(`floor(t × 30)`)으로 끊어 씁니다.

| 요소 | 내용 |
|---|---|
| 후광 | 연속 시간. 가산 이미지(`ImpactHalo`)의 색을 `AddColor(색, 가중치 × hk²)`로. 가중치 0.84(최대 1.26), 길이 0.42초(최대 0.6초) |
| 백열·식음 | 덮기 이미지 4장(프레임·그림·배경·레벨 배지). 백열은 일반 **1틱**, 최대 **2틱**(흰색, 알파 0.85, 세기 1.4). 그 뒤 알파 0.55(1−f)², 색은 테두리색에서 흰색 쪽으로 0.25(1−f). f는 0.22초(최대 0.35초)에 걸쳐 증가. 가중치 프레임 1.0 / 그림 0.6 / 배경 0.25 / 레벨 1.0 |
| 레벨 배지 번쩍 | 0.1~0.2초, 흰색 1.7. 백열과 한 장으로 합쳐 덮음. 덮는 스프라이트는 현재 배지 칸의 밝은 픽셀 마스크(`badgeSprites` -> `badgeMasks` 참조 비교)라 어두운 외곽선은 칠하지 않는다. 마스크를 못 찾으면 배지는 덮지 않는다 |
| 모서리 반짝 | 노드 네 모서리 바깥 `17 + 4·easeOutCubic(t/0.2)`, 0.1초까지 `+5`, 0.17초까지 `+`, 0.23초까지 점 |
| 조각 | 일반 10개 / 최대 16개. 노드 네 변에서 바깥으로 |

- 임팩트 그래픽(`ImpactHalo`, `ImpactFlash*` 4장, `ImpactParticles`)은 자식 Canvas 없이 `AbilityVisual` 맨 뒤쪽(노드 그림 위)에 놓인 TentUI 캔버스의 일반 그래픽이고, 재생할 때만 켭니다. 같은 노드를 다시 찍으면 처음부터 다시 재생합니다. 재생 중 힙 할당 0입니다.
- 최대 레벨 임팩트는 금색 팔레트(`Gold`, `GoldHi`)입니다.

## 5. ② 희귀 노드 장식 (`UI_TraitRareNodeFx` + 공유 층 `UI_TraitRareLayers`)

시안 5의 확정 조합입니다. 기본 프레임 + 숨 쉬는 후광 + R1 반딧불 궤도 + R2 별가루 + F1 프레임 발광 + F2 결정 반짝임 + F4 색 흐름.

**v1.2 구조(드로우콜 최적화)**: v1.1은 노드마다 후광·부드러운 빛·픽셀 그래픽 5장을 `AbilityVisual` 안에 두었습니다. 후광(여백 16px)·궤도(반지름 24px)·별가루가 이웃 노드와 겹쳐 UGUI가 노드 사이를 배칭하지 못했고 희귀 노드 하나당 머티리얼 전환이 약 6번(104개 → SetPass 약 660) 생겼습니다. 그래서 노드 안 장식 그래픽을 없애고, 화면 전체에 공유 층 두 장을 둡니다.

| 요소 | 구현 |
|---|---|
| 프레임(F4 + F1) | **노드 안에 남음**. `TraitRareFrame`(`PixelStableImage`, `AbilityBase`와 같은 사각형, 바로 위). 셰이더가 팔레트 [청록(88,215,242), 민트(110,255,180), 보라(150,128,255), 청록]을 `u = frac((lx+ly)/64 + Tq/6)`로 흘리고 `lvl = 0.75 + 0.25·bq`로 숨 쉬게 함. 노드(32px 격자)끼리 겹치지 않아 모두 한 깊이로 배칭됨 |
| 공유 층 두 장 | `AbilityContent`(`moveTarget`) 아래 `TraitRareLayerBack`(맨 앞 형제 = 모든 노드보다 먼저 그려져 노드가 가림), `TraitRareLayerFront`(마지막 노드 바로 뒤 = 노드 위, 선택 커서·지역 아이콘·툴팁보다는 아래). 순서는 `UI_TraitRareLayers.Arrange`가 `BuildNodesIfNeeded`에서 한 번 맞춘다. 확대·이동은 `moveTarget` 아래라 그대로 따라간다. 둘 다 `TentUICircleRevealStencil`(MaskReader) |
| `UI_TraitRareLayer` | `MaskableGraphic`. 정점 배열을 미리 잡아 두고 모자랄 때만 두 배로 늘린다. `VertexHelper` 없이 `UpdateGeometry`를 재정의해 `Mesh`에 직접 올린다(할당 없음). 모드는 uv0.x 정수 오프셋(모드 x 2)으로 정점마다 싣는다: 0 픽셀(`Pixel`/`Shape`), 1 부드러운 가산 빛(`Soft`), 2 후광(`Halo`) |
| `UITraitFxCombined` | 한 셰이더·한 머티리얼. 미리 곱한 알파 블렌드(One, OneMinusSrcAlpha). 모드 0은 `UIPixelGlow`, 모드 1은 `UIGlow` 가산, 모드 2는 옛 `UITraitRareHalo`의 F4 식(세기 `0.158 + 0.394·bq`)과 같은 결과. 텍스처 = 빌더가 굽는 아틀라스. 후광은 점 필터로 읽는다(아틀라스 자체는 부드러운 점 때문에 쌍선형) |
| 후광 정점 색 | 정점 **rgb.r = 노드 위상**(해시 % 12 / 12를 바이트로, 감마 인코딩 — 셰이더가 선형 색 공간이면 `LinearToGammaSpaceExact`로 되돌림), **알파 = 노드 흐림**. 계획서는 위상을 정점 알파에 싣기로 했지만, `AbiliyBG`의 `CanvasGroup`(열기·닫기 페이드)이 정점 알파에 곱해져 페이드 중 위상이 어긋나서 rgb로 옮겼다. 프레임색 청록은 머티리얼 `_ColFrame` |
| `UI_TraitRareNodeFx` | **데이터 제공자**. 켜질 때(`Show`/`OnEnable`) `UI_TraitRareLayers.Current`에 등록, 꺼질 때(`Hide`/`OnDisable`) 해제. 뷰포트 컬링으로 꺼진 노드는 자동으로 빠진다. `Emit(back, front, tq)`가 후광 1장 + 부드러운 빛 + 픽셀 쿼드를 층에 넣는다. 노드 중심은 `AbilityVisual` 사각형 중심을 층 로컬 좌표로 바꾼 값(`InverseTransformPoint`) — 레벨업 웨이브로 노드가 움직이면 장식도 따라간다. 노드 `CanvasGroup` 알파(가격 필터)는 세기에 곱한다 |
| `UI_TraitRareLayers` | 조정자(`AbilityContent`에 붙음). 30fps 틱이 바뀌거나 등록 노드의 위치·흐림이 바뀌면(매 프레임 확인) 등록 노드를 모두 다시 채운다. 한 층이 정점 64,000개에 닿으면 남은 노드는 다음 틱으로 미룬다(104개 x 약 44쿼드 x 4 = 약 18,000이라 실제로는 안 닿는다) |
| R1 궤도 | 반지름 24 x 8.5 타원, 기울기 −0.38, 주기 4.6초, 구슬 2개, 부드러운 꼬리 7점, 픽셀 심, 먼지 |
| R2 별가루 | 6칸 별가루 + 무작위 반짝임 |
| F2 | 결정 반짝임(`EvalCrystal`) |

- **색은 청록 (88,215,242) 고정**입니다(사용자 결정 2026-12-14). 프레임 재착색·후광·F2·R1·R2 모두 상태(강화 가능·불가·완료)와 무관하고, `TraitRareFrame`의 `Image.color`와 머티리얼 `_ColFrame`은 빌더가 구워 둡니다(`TraitFxShared.RareFrameUi` / `RareFrame`). `Show`/`Hide`에는 색 인자가 없습니다.
- 숨쉬기 주기 2.6초. 후광·프레임 색 흐름은 셰이더 시간(CPU 0), 궤도·별가루·결정 반짝임은 **30fps 틱이 바뀔 때만** 다시 만듭니다.
- **앞 층은 모든 노드 위에 그려집니다**: 앞 층 장식(앞으로 지나는 궤도 구슬·반짝임)은 이웃 노드 위와 자기 노드의 클릭 번쩍·임팩트 위에도 그려집니다(시안도 장식이 이웃 노드 위로 지남). 툴팁·선택 커서·지역 아이콘은 `SetAsLastSibling` 정렬(`RefreshPadCursorDrawOrder`)이 앞 층보다 뒤(= 위)로 보내 가려지지 않습니다.
- **자식 Canvas 없음**. 모두 TentUI 캔버스의 일반 그래픽이라 같은 캔버스의 툴팁·선택 커서·`CircleRevealDim`이 이펙트 위에 그려지고, 원형 공개 스텐실이 그대로 적용됩니다.
- 두 새 셰이더는 UGUI 표준 스텐실 속성(`_Stencil`, `_StencilOp`, `_StencilComp`, `_StencilReadMask`, `_StencilWriteMask`, `_ColorMask`, `_UseUIAlphaClip`)을 갖고 있어 리더가 `StencilMaterial` 사본으로 바꿔 줍니다(사본은 원본 속성을 복사하므로 `_ColFrame` 등도 그대로).
- `TraitFxShared.ToGammaByte`는 `Mathf.LinearToGammaSpace` 호출 대신 16,385칸 표(첫 사용 때 한 번 만듦, 오차 0.5 바이트 이하)를 읽습니다. 정점 색 수만 개를 만들 때 네이티브 호출 비용이 컸습니다(`Evaluate` 0.74 -> 0.57ms).
- `ProfilerMarker`: `TraitRareLayers.Evaluate`(틱 검사 + 위치 확인 + Emit), `TraitRareLayers.Emit`, `TraitRareLayer.UpdateGeometry`.

## 6. ③ 게이지 도착 (`UI_PrestigeArrivalFx`)

| 함수 | 내용 |
|---|---|
| `GetMainArrivalAnchor(도착 뒤 경험치, 한계)` | 메인 Fill 채움 끝 x − 1, 채움 높이 가운데에 앵커를 놓고 반환(레벨업으로 넘기면 한계값을 넘긴다). 앵커 12개 풀 |
| `GetRegionArrivalAnchor(도착 뒤 경험치, 한계)` | 지역 바 채움 끝 x − 1. 앵커는 지역 Fill의 자식이라 지역 바가 내려오는 동안 같이 움직인다 |
| `PlayMainArrival(전, 후, 한계, 증가량)` | 메인 바 도착 반응. 슬롯 8개. `+N` 라벨은 0.55초 안에 이어지면 합산 |
| `PlayRegionArrival(지역, 후, 한계)` | 지역 바 도착 반응(지역 색: 기본 연두, 3 파랑, 4 주황). 슬롯 4개. 지역 바가 켜져 있어야 함 |

메인 바: 채움 들림(`FillLift`), 하얀 머리 열(1.6), 새 구간 밝은 연두(1.3), 머리 후광(반지름 11), 조각 7개, 숫자 흰빛(0.1초), `+N` 라벨(7px 떠오름), 1px 눌림(0.05초).
지역 바: 마지막 3열 흰빛(0.05초) 뒤 지역색, 후광(반지름 8), 조각 4개, 숫자 흰빛.

- 도착점 앵커는 항상 켜진 `PrestigeArrivalFx` 호스트 아래(Visual 자식, 항등 변환)에 둡니다. 눌리는 `Fill`의 자식으로 두면 비행 도착점이 같이 흔들리기 때문입니다.
- 채움 열별 최저·최고 y(`mainColumnMinY/MaxY`, `regionColumnMinY/MaxY`)와 숫자 글리프 텍스처·여백·잉크 폭은 빌더가 텍스처에서 읽어 직렬화합니다(런타임에 읽지 않음). 바 스프라이트나 숫자 폰트를 바꾸면 빌더를 다시 실행하세요.
- `+N` 라벨은 `FontMaker.SetNumber`가 문자열을 할당하므로 쓰지 않고, 자체 글리프 `RawImage` 4개(`+` + 3자리)로 그립니다.
- 눌림은 `Main`·`Fill`·`FillLift`만 움직입니다. 숫자(`FontMaker_For_Bar`)는 `AbilityHUD`가 흔들기·크기 연출로 이미 움직이고 있어 건드리지 않습니다(시안은 숫자도 같이 눌림).
- **자식 Canvas 없음(v1.1)**. 메인 도착 그래픽(`FillLift`, `ArrivalOver/Soft/Pixels`)은 `Visual` 아래 `MainArrivalFx` 컨테이너(Canvas 없는 RectTransform)로 `Fill` 바로 뒤, `FontMaker_For_Bar` 앞 형제에 놓이고, 지역 도착 그래픽(`RegionOver/Soft/Pixels`)은 `RegionArrivalFx` 컨테이너로 지역 `Fill`과 `NumberRoot` 사이에 놓입니다. 숫자는 항상 이펙트 위에 그려집니다. `+N` 라벨(`PlusLabel`)은 숫자 위에 그려지는 호스트 아래에 둡니다. 새 그래픽마다 `TentUICircleRevealStencil`(MaskReader)이 붙습니다.
- `ProfilerMarker`: `PrestigeArrivalFx.Update`.

## 7. 알아둘 점

- **자식 Canvas를 쓰지 않습니다(v1.1)**. v1.0은 이펙트마다 자식 Canvas를 두었는데, 자식 Canvas는 부모 캔버스의 형제 순서를 무시하고 위에 그려져 툴팁·커서·`CircleRevealDim` 위에 이펙트가 비치고, 원형 공개 스텐실도 안 먹고, 게이지 숫자(`14/30`)를 덮었습니다. 지금은 모두 부모 캔버스의 일반 그래픽이라 형제 순서와 스텐실이 그대로 적용됩니다. 그래서 프리팹 레이어(5)와 UI 카메라 레이어(18) 차이를 맞추던 `MatchRootCanvasLayer`도 필요 없어 지웠습니다(컬링은 캔버스 GameObject 레이어로 하므로 일반 그래픽은 영향이 없다. 레이어 5 그대로 렌더 확인).
- **원형 공개 스텐실**: 원 안에서만 그려지는 것은 리더 컴포넌트가 붙은 그래픽뿐입니다. 빌더가 새 그래픽마다 리더를 붙이고, 런타임에도 `UI_TentAbilityComponent.EnsureCircleRevealStencilReaders`가 `abilityBackground` 아래 모든 그래픽에 리더를 보장합니다(HUD 포함). 새 그래픽을 더하면 같은 조건을 지키세요.
- **배칭(v1.2)**: 희귀 장식(후광·궤도·별가루)은 공유 층 두 장이 한 머티리얼로 그리므로 희귀 노드 수와 무관하게 드로우콜 2개입니다. 노드 안에는 프레임 재착색만 남아 노드(32px 격자)끼리 겹치지 않아 한 깊이로 배칭됩니다(프레임 위상 텍스처 12종이라 최대 12회, 측정은 8장 표). 프레임 위상을 6종으로 줄일 필요는 없었습니다. 새 장식을 더할 때는 노드 안에 그래픽을 두지 말고 공유 층에 쿼드를 내보내세요.
- 가격 필터로 흐려진 노드는 `CanvasGroup` 알파가 프레임에 그대로 곱해지고, 공유 층 장식은 노드 밖이라 곱해지지 않으므로 `UI_TraitRareNodeFx`가 같은 알파를 읽어 세기에 곱합니다(틱 사이에도 알파가 바뀌면 바로 다시 채움).
- `AbilityBG.png`가 완전 불투명이라 노드 모서리 12칸에는 후광이 보입니다(시안은 모서리를 투명으로 두고 후광이 채움).
- 시안의 "꽃 들림(flower lift)" 항목은 계획서에 없어 구현하지 않았습니다.
- 잔재 정리로 지운 것: Shiny `UIEffect`(AbilityBase), `LoopEffect_First/Second`, `PlaySharedNodeEffect`와 공용 노드 VFX 풀. `AbilityNode`의 `VFX` 컨테이너와 `VFXComponent` 파티클 템플릿은 최대 레벨 웨이브 루트 재배치(`EnsureLevelUpWaveRoot`)가 `vfxComponent`를 쓰기 때문에 남겨 두었습니다(템플릿 파티클 자체는 이제 안 쓰임 — 담당자 확인 필요).

## 8. 검수 결과 (v1.1 + v1.2, 편집 모드 하네스 + 플레이 모드 측정)

하네스는 PP UI 카메라(Base로 바꿔 렌더 텍스처에 그림) + 블룸, 선형 색 공간, `TentUICircleRevealStencil` 쓰기(원 마스크) 아래에 노드·HUD를 두는 구성입니다(런타임과 같은 리더 조건). 캡처는 `Docs/Roguelike/_Work/TraitApplyFx/cap/`(`impl_*.png`, `impl_v11_*.png`).

| 항목 | 결과 |
|---|---|
| 노드 임팩트 일반 / 최대 | 백열 1틱 / 2틱(덮기 알파 >= 200인 틱 수 측정). 6시점 캡처 `impl_impact_normal/max` |
| 레벨 배지 번쩍 | 밝은 픽셀만 칠해지고 어두운 외곽선은 그대로(`impl_v11_badge`). 배지 11칸 마스크 `T_TraitBadgeMask_00..10` |
| 희귀 노드 | 청록 고정 프레임 흐름 4노드 x 4시점(`impl_rare_nodes`), 후광 모서리 이음(`impl_rare_corner`), 줌 0.2/0.5/1 x 서브픽셀 2종(`impl_rare_zoom`) |
| 툴팁·커서 위 비침 | 툴팁 사각형 내부 72,384 픽셀(임팩트 최대 + 희귀 4시점) 중 이펙트로 바뀐 픽셀 0(`impl_v11_tooltip`) |
| 원형 공개 | 원(반지름 60) 밖 874,115 픽셀 중 이펙트가 비친 픽셀 0. 가장자리 노드는 원에서 잘리고 밖의 노드는 보이지 않음(`impl_v11_reveal`) |
| 숫자가 이펙트 위 | 메인 `14/30`: 도착 4칸 중(t > 0.15초) 숫자 픽셀 2,952개 중 이펙트로 바뀐 것 0 (`impl_v11_number_main`). 지역 숫자: 852개 중 0 |
| 게이지 도착 | 일반 / 레벨업 넘김 / 지역 바(`impl_arrive_main`, `impl_arrive_levelup`, `impl_arrive_region`), 정지 상태 `impl_hud_rest` |
| 힙 할당 | 희귀 104개 x 120프레임 `Evaluate` 0바이트(편집 모드) |
| CPU (플레이 모드, RTX 5060 Ti, 1920x1080, 60fps 고정) | 희귀 104개 표시: `TraitRareNodeFx.Update` 프레임당 0.39ms(합계), `Canvas.RenderSubBatch` 0.015 -> 0.75ms, SetPass 4 -> 660, `Canvas.BuildBatch`는 틱 프레임에서만(150/300프레임) 프레임 평균 0.008ms. 관리 힙 증가량은 이펙트 끔(31MB/300프레임)과 켬(26MB/300프레임)이 같은 수준이라 이펙트가 만드는 할당은 보이지 않음(프로젝트 다른 곳의 할당) |
| CPU (편집 모드) | 희귀 104개 `Evaluate` 프레임당 0.74ms(매 프레임이 틱인 최악), `Evaluate` + `ForceUpdateCanvases` 3.65ms(편집 모드, 비교용) |

플레이 모드 측정은 빈 씬(`playModeStartScene`)에서 카메라 + `ScreenSpaceCamera` 캔버스(pixelPerfect, 640x360 기준) + 원 마스크 + 노드 프리팹 104개로 했습니다. 실제 특성창(TentUI 전체)과 게임 씬에서는 재지 못했습니다.

### v1.2 드로우콜 최적화 검수 (희귀 공유 층)

캡처는 `Docs/Roguelike/_Work/TraitApplyFx/cap/impl_v12_*.png`(`rare_full`, `rare_nodes`, `tooltip`, `reveal`, `zoom02`, `zoom1`). 하네스는 v1.1과 같은 구성(PP UI 카메라 + 원 마스크 + 리더)에 `TentUI.prefab`의 `AbilityContent`(공유 층 포함)를 복제해 썼습니다.

| 항목 | 결과 |
|---|---|
| 모드별 동등성(v1.1 경로와 같은 입력을 같은 화면에 그려 비교) | 픽셀(`UI_LootGlowParticles` + `M_UILootParticles`), 부드러운 빛(`UI_TraitSoftQuads` + `M_UILootGlowAdd`), 후광(옛 `UITraitRareHalo` 셰이더 사본 + 위상 R 텍스처) 모두 최대 오차 **2/255**(8비트 반올림). 상위 `CanvasGroup` 알파 1.0 / 0.4 · 시각 2종에서 같음 |
| 툴팁이 가려지지 않음 | 앞 층 뒤 형제의 불투명 사각형 내부 9,744 픽셀 중 장식으로 바뀐 픽셀 0 (장식이 있을 때와 층을 비웠을 때 비교, 전체 화면은 29,945 픽셀 차이) |
| 원형 공개 마스크 | 원 반지름(렌더 px 300)에서 8px 이상 밖은 장식 누출 0. 300~308은 쓰기자 스프라이트 가장자리 번짐(노드 그림도 같음). 원 안에서는 장식 19,113 픽셀이 보임(`impl_v12_reveal`) |
| 가격 필터 흐림 | 노드 `CanvasGroup` 알파 0.1 -> 장식 에너지(노드 밖 고리 영역) 비율 0.110(기대 0.1). 알파를 1로 되돌리면 원래와 픽셀 동일. 알파가 바뀌면 `IsPlacementChanged`가 참 |
| 레벨업 웨이브(노드 이동) | `AbilityVisual`을 (6, 4) 옮기면 `IsPlacementChanged` 참, 틱 검사만 하는 `Evaluate(false)`로 다시 채워 옮기기 전 화면을 (12, 8) 렌더 px 옮긴 것과 200x200 중 118픽셀만 다름(최대 1) |
| 확대 0.2 / 1 / 2 | 확대를 바꿔도 노드 중심(층 로컬)이 변하지 않음(`IsPlacementChanged` 거짓 3회). 0.2 / 1 캡처 `impl_v12_zoom02`, `impl_v12_zoom1` |
| 힙 할당 | 희귀 104개 `Evaluate` 강제 300회 0바이트(편집 모드, `GC.GetAllocatedBytesForCurrentThread`). 플레이 모드 프레임당 힙 할당은 프로젝트 다른 곳(약 180KB/프레임)에 묻혀 이펙트 켬/끔 차이를 못 봄 |
| `Evaluate` (편집 모드) | 틱당 0.74 -> 0.57ms(색 표 적용), 위치·흐림 확인만 하는 프레임 0.024ms. 쿼드 약 4,540개(뒤 3,225 + 앞 1,315) |

플레이 모드(v1.1과 같은 단순 장면: 평범한 직교 카메라 + `ScreenSpaceCamera` 캔버스 pixelPerfect 640x360, 원 마스크, 노드 프리팹 104개, 60fps 고정, 300프레임 평균):

| 항목 | v1.1 | v1.2 | 목표 |
|---|---|---|---|
| SetPass (이펙트 켬) | 약 660 (끔 4) | **8** (끔 4) | <= 20 |
| `Canvas.RenderSubBatch` | 0.745ms (끔 0.015) | **0.024ms** (끔 0.013) | <= 0.1ms |
| 장식 CPU (Emit + 메쉬) | 0.39ms | **0.42ms** (`TraitRareLayers.Evaluate` 0.374 + `UpdateGeometry` 0.045) | <= 0.5ms |
| `Canvas.BuildBatch` | 프레임 평균 0.008ms | 0.006ms (틱 프레임 150/300에서만) | - |
| `Canvas.SendWillRenderCanvases` | 측정 못 함 | 측정 못 함(`ProfilerRecorder`가 이 이름의 마커를 못 찾음) | - |
| GC | 0 | 0(위 표) | 0 |

PP UI 카메라 + 실제 `ScreenSpaceCanvas` 프리팹 구성(기준선이 SetPass 21)에서는 끔 21 -> 켬 25, `Canvas.RenderSubBatch` 0.012 -> 0.024ms, `TraitRareLayers.Evaluate` 0.396ms, `UpdateGeometry` 0.047ms였습니다. 실제 특성창(TentUI 전체)과 게임 씬에서는 재지 못했습니다. 켠 구간 SetPass는 8로 일정했습니다(첫 측정 한 번에서 한 프레임 32가 있었으나 색 표 적용 뒤 재측정 두 번에서는 사라졌고 원인은 확인하지 못했습니다).

## 9. v1.3 플레이 피드백 수정 (2026-12-14)

- **프레임 색 흐름은 찍은 노드만**(사용자 결정 A안): `AbilityNode.RefreshImportantNodeEffect`가 `traitRareFx.Show(rareIndex, 0 < currentLevel)`로 레벨 여부를 넘긴다. `UI_TraitRareNodeFx.Show(int, bool _bLearned)`는 `_bLearned`이면 프레임(`TraitRareFrame`)을 켜고 아니면 끈다. 0레벨 희귀 노드는 원래 상태색 프레임(초록/빨강)을 보이고 후광·반딧불·별가루만 희귀함을 표시한다. 레벨이 바뀌는 경로(열기 / 승인)는 모두 `SyncNodeLevelsFromProvider` 뒤 `RefreshNodeAvailabilityVisuals` -> `ApplyVisualState` -> `RefreshImportantNodeEffect`를 지나므로 따로 호출을 더하지 않았다. 캡처 `cap/impl_v13_rare_levels_a.png`(같은 노드 0레벨 빨간 프레임 + 최대 레벨 청록 프레임), `impl_v13_rare_levels_b.png`(같은 노드 1레벨 청록 프레임).
- **프레스티지 레벨업 연출 중 찍기**(`UI_PrestigeArrivalFx`만 수정, `AbilityHUD` 무수정): AbilityHUD는 레벨업 연출(꽉 참 -> 비움) 동안 화면 게이지를 끝까지 찬 채로 두는데 도착 앵커·반응은 새 경험치(작은 값) 기준이라 게이지 앞쪽에서 차올랐다.
  - 비행 중 앵커는 매 프레임 `max(목표 채움 끝, 화면의 채움 끝)`으로 다시 놓는다(`Update` -> `UpdateAnchors`, 앵커마다 0.8초 추적. 평소엔 화면 값이 목표보다 작아 변화 없음). 화면의 채움 끝은 메인 `fillAmount`, 지역은 지역 `FillImage.fillAmount * 폭 - 폭/2`.
  - 도착 순간 화면의 채움 끝이 목표 끝보다 메인 1px / 지역 1열 넘게 앞이면 "연출 중 모드"(`bPresent`): 새 구간 강조·앞머리 이동 없이 화면의 채움 끝에서 앞머리(열) 1틱 + 빛 + 조각만 재생한다. 빛·앞머리는 비워지는 끝을 따라가고 조각은 도착 순간 끝에서 출발. 채움 밝아짐(`FillLift`)은 원래부터 `fillAmount`를 따른다. `+N` 누적은 그대로다.
  - 검수(`cap/impl_v13_levelup_sheet.png`, 60ms 간격 프레임 시트): 레벨업 클릭 직후 연타 5회 + 비우는 도중 1회에서 앵커가 꽉 찬 끝(x = 58)에 머물다 비워지면 줄어드는 끝(55.1 -> 46.3)을 따라갔고, 앞쪽 차오름은 나타나지 않았다. 지역 바(`bRegionResetActive`) 경로는 같은 규칙으로 구현했지만 레벨업 연출 중 지역 리셋 상황을 만들지 못해 실제로는 확인하지 못했다.
- **반딧불(R1)이 게임에서 안 보인다는 보고**: 실제 플레이 TentUI에서 등록 순서 경합은 재현되지 않았다(`cap/impl_v13_play_*.png`). 정적 등록 목록으로 바꾸는 수정은 하지 않았다. 진단 수치는 작업 보고에 있다.

## 10. v1.4 희귀 프레임 진행도 차오름 (2026-12-14)

- **원인**: `AbilityNode`의 레벨 진행 바(`AbilityBar`, `NodeBar.png` 32x26, 청록 단색)가 `TraitRareFrame`보다 나중에 그려져 색 흐름 프레임을 단색으로 덮고 이음새를 만들었다.
- **동작**: 0레벨 = 상태색 프레임 + 장식(v1.3 그대로), 1레벨 ~ 최대-1 = 프레임 아래에서부터 진행 비율만큼 색 흐름이 차오르고 나머지는 상태색, 최대 레벨 = 프레임 전체가 흐른다.
- **구현**
  - `TraitRareFrame`은 `Image.Type.Filled` / `FillMethod.Vertical` / `FillOrigin.Bottom`(`TraitApplyFxBuilder.BuildNodePrefab`이 설정). 채움은 UV를 늘이지 않고 잘라 쓰므로 `UITraitFrameFlow` 셰이더의 `floor(uv*32)` 픽셀 격자가 그대로 맞는다(캡처로 확인).
  - 형제 순서: `TraitRareFrame`은 `AbilityBar` 바로 뒤(둘 다 `AbilityVisual` 직계 자식). 진행 바가 칠하던 자리를 색 흐름이 덮는다. 프레임 마스크는 테두리 픽셀뿐이라 아이콘·레벨 배지는 가려지지 않는다.
  - `UI_TraitRareNodeFx.SetProgress(int _currentLevel, int _maxLevel)`: `fillAmount = (0 < max && current >= max) ? 1 : (3 + round(26 x current / max)) / 32`. 값이 바뀔 때만 쓴다(`frameFill` 캐시).
    - 3 = 프레임 아래 테두리 줄 수(`AbilityBar` 아래 끝 y = -13, 노드 아래 끝 y = -16), 26 = `AbilityNode.AbilityBarMaxHeight`. 실제 기하도 이 숫자와 같다(바 높이 `Mathf.Round(26 x levelRatio)`이므로 흐름 윗선 == 일반 노드 바 윗선).
  - `AbilityNode.ApplyLevelProgressBar` 맨 앞에서 `traitRareFx.SetProgress(_currentLevel, _maxLevel)`를 부른다(바가 없는 0레벨·최대 레벨 호출도 받는다).
  - `TraitApplyFxBuilder.BuildNodeOnly()`(메뉴 없음): 노드 프리팹만 다시 만든다. 전체 `Build()`는 `TentUI.prefab`의 `FontMaker_For_Bar` `m_SizeDelta.x` 덮어쓰기(23 -> 0)를 건드리므로 노드만 바꿀 때는 이쪽을 쓴다.
- **검수**: `cap/impl_v14_rare_vs_normal.png`(왼쪽 희귀 노드 / 오른쪽 일반 노드, 위에서부터 자연 0레벨, 1/6, 3/6, 5/6, 6/6). 플레이 모드 3배 확대에서 흐름 윗선 오프셋과 일반 바 윗선 오프셋이 노드 아래 끝 기준 21 / 48 / 75 / 36(9/26)화면 픽셀로 정확히 일치했다.

## 11. v1.5 반딧불·후광 미표시 수정 (2026-12-14)

- **증상**: 특성창에서 희귀 노드의 후광·반딧불·별가루가 안 보이고 프레임만 보인다. 실측(사용자 플레이)에서 공유 층(`UI_TraitRareLayer`) 두 장 모두 등록·정점은 정상인데 `CanvasRenderer.materialCount == 0`.
- **원인**: `UI_TraitRareLayer.UpdateGeometry`가 정점 0개일 때 `canvasRenderer.Clear()`를 불렀다. `Clear()`는 메시와 함께 머티리얼 목록까지 지우고, 이후 다시 등록돼도 `SetVerticesDirty`만 일어나 메시만 올라가고 머티리얼은 다시 들어가지 않았다(층이 꺼졌다 켜질 때까지 유지).
- **수정** (`UI_TraitRareLayer.cs`)
  - `UpdateGeometry` 0정점 분기: `Clear()` 대신 `layerMesh`가 있으면 `layerMesh.Clear()` + `SetMesh(layerMesh)`, 없으면 그냥 return. 머티리얼은 유지된다.
  - `Commit` 방어: `0 < vertexCount && 0 == canvasRenderer.materialCount`이면 `SetMaterialDirty()`. 다른 경로로 머티리얼이 빠져도 복구한다. 둘 다 할당 없음.
- **재현·검수**(실제 플레이, TownScene, 하네스로 `UI_TraitRareLayers` 상태 기록. `cap/impl_v15_before_*.png` / `impl_v15_*.png`)
  - 수정 전: 열자마자(희귀 노드 등록 0) 이미 `mat=0`. 등록이 0으로 갔다가 10으로 복귀하면 `back vc=1040 mat=0 / front vc=440 mat=0`으로 정점만 있고 머티리얼이 없어 후광·반딧불이 안 보임(`before_b_return`). 닫았다 다시 열면 층이 꺼졌다 켜지며 `mat=1`로 회복된다.
  - 수정 후: 열 때(a), 모두 숨겼다 복귀(b), 닫았다 다시 열기(c) 모두 두 층 `mat=1`이고 후광·반딧불·별가루가 보인다(`impl_v15_b_return.png`, `impl_v15_c_reopen.png`).

## 12. v1.6 호버·클릭 자국 / 마스터 색 (2026-12-14)

- **호버·클릭 연출 중 남던 자국**: 노드 모션(`ObjectMotionPlayer`가 `AbilityVisual`을 흔든다: 호버 `OMB_UIHoverWiggle` 20도 + 0.8배, 클릭 `OMB_UIClickTwistFlash`, 호버 해제 `OMB_UIHoverOffWiggle`, 불가 클릭 `OMB_UINonClickShake`)이 노드를 돌리고 줄여도, 공유 층의 희귀 후광은 중심만 따라가 똑바른 사각형이 남았다.
  - `UI_TraitRareNodeFx.ComputePlacement`가 중심 외에 `AbilityVisual`의 x / y 축 벡터(`layerSpace.InverseTransformVector(visualRoot.TransformVector(right / up))`, 회전·크기 포함)를 구한다.
  - `UI_TraitRareLayer.Halo(phase, alpha, axisXx, axisXy, axisYx, axisYy)`: 후광 네 꼭짓점 = 중심 ± 축X x 반폭 ± 축Y x 반높이. UV·셰이더는 그대로다. 반딧불·별가루는 점이라 중심만 따른다. 이전 `Halo(phase, alpha)`는 이 한 곳에서만 불려 대체했다.
  - `IsPlacementChanged`가 축 변화(`PlacementEpsilon`)도 비교하므로 모션 중에는 매 프레임 다시 그린다. 캐시는 float 4개(`lastAxisXx` 등), 할당 없음. 프리팹 수정 없음.
- **마스터(최대 레벨) 색**: `UI_TraitNodeImpactFx.Play`가 최대 레벨도 `colorMain = FromFrame(_frameColor)`, `colorHi = Mix(colorMain, White, 0.6)`로 정한다(완료 상태 프레임색 청록 88,215,242). 큰 후광 텍스처·긴 시간·백열 2틱·조각 수·거리 차별점은 유지. 쓰이지 않게 된 `TraitFxShared.Gold` / `GoldHi`는 삭제했다(전체 검색으로 다른 참조 없음 확인).
- **검수**(실제 플레이 TownScene, `cap/`): `impl_v16_motion_hover.png`, `_hoveroff.png`, `_click.png`, `_nonpass.png`(희귀 노드, 40ms 간격 12프레임, 후광이 노드와 같이 돌고 줄며 남는 사각형 없음), `impl_v16_max_normal.png`, `impl_v16_max_rare.png`(50ms 간격 16프레임, 청록·흰색 계열만, 금색 이펙트 픽셀 0. 노드 그림의 노란 아이콘은 이펙트 전후 같은 값).
