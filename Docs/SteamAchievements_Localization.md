# 스팀 도전과제 다국어 표

Steamworks > Stats & Achievements 화면의 순서(ID 0.0 ~ 0.10)와 같습니다.
언어 드롭다운에서 언어를 고른 뒤 위에서부터 차례로 넣으면 됩니다.

- 숲·씨앗·제재소·소풍 표기는 게임 현지화 파일(`Assets/Resources/Localization`)의 정식 표기를 그대로 썼습니다.
  (숲: `MenuPopupUI.json` mapName_2~5, 씨앗: `LootTooltipUI.json` name_*_t1, 제재소: `AbilityUI.json` ProcessLineExpand1_Name, 소풍: PicnicBasket_Name)
- 말투(존댓말·반말)는 각 언어의 게임 안 문장에 맞췄습니다. 예: 러시아어·프랑스어는 존칭, 독일어·스페인어·폴란드어·우크라이나어·체코어는 친근한 말투.
- 게임은 포르투갈어를 하나로 쓰므로 Steam의 **포르투갈어**와 **포르투갈어-브라질** 두 곳에 같은 문장을 넣습니다.
- 엔딩(0.4) 설명은 게임 안 "소풍" 특성 설명(`AbilityUI.json` AbilityDescription_PicnicBasket)을 그대로 썼습니다.
  한국어·일본어만 표의 다른 설명과 말투를 맞추려고 "소풍을 떠나세요." / "ピクニックに行く。"로 바꿨습니다.
- 한국어 이름은 기획 목록의 이름 그대로입니다.

---

## 한국어 (koreana)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | 풀빛너른숲 첫 입장 | 풀빛너른숲에 들어가세요. |
| 0.1 | ENTER_STAGE_2 | 몽글포자숲 첫 입장 | 몽글포자숲에 들어가세요. |
| 0.2 | ENTER_STAGE_3 | 별뿌리숲 첫 입장 | 별뿌리숲에 들어가세요. |
| 0.3 | ENTER_STAGE_4 | 용암숲 첫 입장 | 용암숲에 들어가세요. |
| 0.4 | ENDING_STARTED | 소풍가는 날 | 소풍을 떠나세요. |
| 0.5 | PUPPY_FIRST_INTERACT | 우리, 친구 할래? | 강아지와 놀아 주세요. |
| 0.6 | SAWMILL_LINE_3 | 목재 공장 | 제재소를 3개까지 증설하세요. |
| 0.7 | ACQUIRE_SEED_1 | 바람이 두고 간 것 | 바람개비 씨앗을 얻으세요. |
| 0.8 | ACQUIRE_SEED_2 | 포자가 피운 안개 | 몽글 씨앗을 얻으세요. |
| 0.9 | ACQUIRE_SEED_3 | 별비가 내린 자리 | 별비 씨앗을 얻으세요. |
| 0.10 | ACQUIRE_SEED_4 | 땅 속에 잠든 불 | 용암 씨앗을 얻으세요. |

## 영어 (english)

이미 입력한 문장에서 바뀐 줄: 0.0~0.3·0.5 설명("for the first time" 뺌), 0.4 설명, 0.7~0.10 설명("Obtain" → "Find"), 0.8 이름("Spore-Blown Haze" → "A Haze of Spores").
0.6과 나머지 이름은 그대로입니다.

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Into the Woods | Enter Greenreach Forest. |
| 0.1 | ENTER_STAGE_2 | Spore Patrol | Enter Puffspore Forest. |
| 0.2 | ENTER_STAGE_3 | Rooted in Starlight | Enter Starroot Forest. |
| 0.3 | ENTER_STAGE_4 | Hot Timber | Enter Magma Forest. |
| 0.4 | ENDING_STARTED | Picnic Time! | Go on a picnic. |
| 0.5 | PUPPY_FIRST_INTERACT | Wanna Be Friends? | Play with the puppy. |
| 0.6 | SAWMILL_LINE_3 | Lumber Factory | Expand the sawmill to three lines. |
| 0.7 | ACQUIRE_SEED_1 | What the Wind Left Behind | Find the Pinwheel Seed. |
| 0.8 | ACQUIRE_SEED_2 | A Haze of Spores | Find the Puffspore Seed. |
| 0.9 | ACQUIRE_SEED_3 | Where the Stars Fell | Find the Starfall Seed. |
| 0.10 | ACQUIRE_SEED_4 | The Fire Beneath | Find the Magma Seed. |

## 중국어 간체 (schinese)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | 走进森林 | 进入翠绿森林。 |
| 0.1 | ENTER_STAGE_2 | 孢子巡逻队 | 进入绒孢森林。 |
| 0.2 | ENTER_STAGE_3 | 扎根星光 | 进入晨星森林。 |
| 0.3 | ENTER_STAGE_4 | 炽热木材 | 进入熔岩森林。 |
| 0.4 | ENDING_STARTED | 野餐时间！ | 去野餐。 |
| 0.5 | PUPPY_FIRST_INTERACT | 我们做朋友吧？ | 和小狗一起玩。 |
| 0.6 | SAWMILL_LINE_3 | 木材工厂 | 将锯木厂扩建到三条生产线。 |
| 0.7 | ACQUIRE_SEED_1 | 风留下的东西 | 获得风车种子。 |
| 0.8 | ACQUIRE_SEED_2 | 孢子薄雾 | 获得绒孢种子。 |
| 0.9 | ACQUIRE_SEED_3 | 星星坠落之处 | 获得星雨种子。 |
| 0.10 | ACQUIRE_SEED_4 | 沉睡地下的火 | 获得熔岩种子。 |

## 중국어 번체 (tchinese)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | 走進森林 | 進入翠綠森林。 |
| 0.1 | ENTER_STAGE_2 | 孢子巡邏隊 | 進入絨孢森林。 |
| 0.2 | ENTER_STAGE_3 | 扎根星光 | 進入晨星森林。 |
| 0.3 | ENTER_STAGE_4 | 熾熱木材 | 進入熔岩森林。 |
| 0.4 | ENDING_STARTED | 野餐時間！ | 去野餐。 |
| 0.5 | PUPPY_FIRST_INTERACT | 我們做朋友吧？ | 和小狗一起玩。 |
| 0.6 | SAWMILL_LINE_3 | 木材工廠 | 將鋸木廠擴建到三條生產線。 |
| 0.7 | ACQUIRE_SEED_1 | 風留下的東西 | 獲得風車種子。 |
| 0.8 | ACQUIRE_SEED_2 | 孢子薄霧 | 獲得絨孢種子。 |
| 0.9 | ACQUIRE_SEED_3 | 星星墜落之處 | 獲得星雨種子。 |
| 0.10 | ACQUIRE_SEED_4 | 沉睡地下的火 | 獲得熔岩種子。 |

## 일본어 (japanese)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | 森の中へ | グリーンリーチの森に入る。 |
| 0.1 | ENTER_STAGE_2 | 胞子パトロール | パフスポアの森に入る。 |
| 0.2 | ENTER_STAGE_3 | 星明かりに根ざして | スタールートの森に入る。 |
| 0.3 | ENTER_STAGE_4 | アツアツの木材 | マグマの森に入る。 |
| 0.4 | ENDING_STARTED | ピクニックの時間！ | ピクニックに行く。 |
| 0.5 | PUPPY_FIRST_INTERACT | 友だちになってくれる？ | 子犬と遊ぶ。 |
| 0.6 | SAWMILL_LINE_3 | 木材工場 | 製材所を3ラインまで増設する。 |
| 0.7 | ACQUIRE_SEED_1 | 風が残したもの | かざぐるまの種を手に入れる。 |
| 0.8 | ACQUIRE_SEED_2 | 胞子のもや | パフスポアの種を手に入れる。 |
| 0.9 | ACQUIRE_SEED_3 | 星が降った場所 | 星降りの種を手に入れる。 |
| 0.10 | ACQUIRE_SEED_4 | 地中に眠る火 | マグマの種を手に入れる。 |

## 독일어 (german)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Ab in den Wald | Betritt den Grünweitenwald. |
| 0.1 | ENTER_STAGE_2 | Sporenpatrouille | Betritt den Flaumsporenwald. |
| 0.2 | ENTER_STAGE_3 | Im Sternenlicht verwurzelt | Betritt den Sternwurzelwald. |
| 0.3 | ENTER_STAGE_4 | Heißes Holz | Betritt den Magmawald. |
| 0.4 | ENDING_STARTED | Picknickzeit! | Zeit für ein Picknick. |
| 0.5 | PUPPY_FIRST_INTERACT | Wollen wir Freunde sein? | Spiel mit dem Welpen. |
| 0.6 | SAWMILL_LINE_3 | Holzfabrik | Baue das Sägewerk auf drei Produktionslinien aus. |
| 0.7 | ACQUIRE_SEED_1 | Was der Wind zurückließ | Finde den Windradsamen. |
| 0.8 | ACQUIRE_SEED_2 | Sporennebel | Finde den Flaumsporensamen. |
| 0.9 | ACQUIRE_SEED_3 | Wo die Sterne fielen | Finde den Sternregensamen. |
| 0.10 | ACQUIRE_SEED_4 | Das Feuer in der Tiefe | Finde den Magmasamen. |

## 프랑스어 (french)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Au cœur des bois | Entrez dans la Forêt de l'Étendue verte. |
| 0.1 | ENTER_STAGE_2 | Patrouille des spores | Entrez dans la Forêt des Spores duveteuses. |
| 0.2 | ENTER_STAGE_3 | Enraciné dans les étoiles | Entrez dans la Forêt des Racines étoilées. |
| 0.3 | ENTER_STAGE_4 | Bois brûlant | Entrez dans la Forêt de Magma. |
| 0.4 | ENDING_STARTED | C'est l'heure du pique-nique ! | Partez en pique-nique. |
| 0.5 | PUPPY_FIRST_INTERACT | On devient amis ? | Jouez avec le chiot. |
| 0.6 | SAWMILL_LINE_3 | Usine à bois | Agrandissez la scierie jusqu'à trois lignes de production. |
| 0.7 | ACQUIRE_SEED_1 | Ce que le vent a laissé | Trouvez la Graine de moulinet. |
| 0.8 | ACQUIRE_SEED_2 | Brume de spores | Trouvez la Graine de spores. |
| 0.9 | ACQUIRE_SEED_3 | Là où les étoiles sont tombées | Trouvez la Graine de pluie d'étoiles. |
| 0.10 | ACQUIRE_SEED_4 | Le feu endormi | Trouvez la Graine de magma. |

## 포르투갈어 (portuguese) · 포르투갈어-브라질 (brazilian) — 두 곳에 같은 문장

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Rumo à floresta | Entre na Floresta Verdejante. |
| 0.1 | ENTER_STAGE_2 | Patrulha dos Esporos | Entre na Floresta de Esporos Fofos. |
| 0.2 | ENTER_STAGE_3 | Raízes sob as estrelas | Entre na Floresta da Raiz Estelar. |
| 0.3 | ENTER_STAGE_4 | Madeira em brasa | Entre na Floresta de Magma. |
| 0.4 | ENDING_STARTED | Hora do piquenique! | Vá fazer um piquenique. |
| 0.5 | PUPPY_FIRST_INTERACT | Vamos ser amigos? | Brinque com o filhote. |
| 0.6 | SAWMILL_LINE_3 | Fábrica de madeira | Amplie a serraria para três linhas de produção. |
| 0.7 | ACQUIRE_SEED_1 | O que o vento deixou | Encontre a Semente de Cata-vento. |
| 0.8 | ACQUIRE_SEED_2 | Névoa de esporos | Encontre a Semente de Esporos. |
| 0.9 | ACQUIRE_SEED_3 | Onde as estrelas caíram | Encontre a Semente Estelar. |
| 0.10 | ACQUIRE_SEED_4 | O fogo adormecido | Encontre a Semente de Magma. |

## 스페인어-스페인 (spanish)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Al bosque | Entra en el Bosque del Gran Verdor. |
| 0.1 | ENTER_STAGE_2 | Patrulla de esporas | Entra en el Bosque de Esporas Mullidas. |
| 0.2 | ENTER_STAGE_3 | Raíces bajo las estrellas | Entra en el Bosque de la Raíz Estelar. |
| 0.3 | ENTER_STAGE_4 | Madera ardiente | Entra en el Bosque de Magma. |
| 0.4 | ENDING_STARTED | ¡Hora del pícnic! | Vete de pícnic. |
| 0.5 | PUPPY_FIRST_INTERACT | ¿Quieres ser mi amigo? | Juega con el cachorro. |
| 0.6 | SAWMILL_LINE_3 | Fábrica de madera | Amplía el aserradero hasta tres líneas de producción. |
| 0.7 | ACQUIRE_SEED_1 | Lo que dejó el viento | Encuentra la Semilla de Molinillo. |
| 0.8 | ACQUIRE_SEED_2 | Bruma de esporas | Encuentra la Semilla de Esporas. |
| 0.9 | ACQUIRE_SEED_3 | Donde cayeron las estrellas | Encuentra la Semilla Estelar. |
| 0.10 | ACQUIRE_SEED_4 | El fuego dormido | Encuentra la Semilla de Magma. |

## 스페인어-중남미 (latam)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Al bosque | Entra al Bosque de la Pradera Verde. |
| 0.1 | ENTER_STAGE_2 | Patrulla de esporas | Entra al Bosque de Esporas Esponjosas. |
| 0.2 | ENTER_STAGE_3 | Raíces bajo las estrellas | Entra al Bosque de Raíz Estelar. |
| 0.3 | ENTER_STAGE_4 | Madera ardiente | Entra al Bosque de Lava. |
| 0.4 | ENDING_STARTED | ¡Hora del pícnic! | Vete de pícnic. |
| 0.5 | PUPPY_FIRST_INTERACT | ¿Quieres ser mi amigo? | Juega con el cachorrito. |
| 0.6 | SAWMILL_LINE_3 | Fábrica de madera | Amplía el aserradero hasta tres líneas de producción. |
| 0.7 | ACQUIRE_SEED_1 | Lo que dejó el viento | Encuentra la Semilla de Molinete. |
| 0.8 | ACQUIRE_SEED_2 | Bruma de esporas | Encuentra la Semilla de Esporas. |
| 0.9 | ACQUIRE_SEED_3 | Donde cayeron las estrellas | Encuentra la Semilla Estelar. |
| 0.10 | ACQUIRE_SEED_4 | El fuego dormido | Encuentra la Semilla de Lava. |

## 러시아어 (russian)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | В лес! | Войдите в Лес Зелёных Просторов. |
| 0.1 | ENTER_STAGE_2 | Споровый патруль | Войдите в Лес Пушистых Спор. |
| 0.2 | ENTER_STAGE_3 | Корни в звёздном свете | Войдите в Лес Звёздных Корней. |
| 0.3 | ENTER_STAGE_4 | Горячая древесина | Войдите в Магмовый лес. |
| 0.4 | ENDING_STARTED | Время пикника! | Отправляйтесь на пикник. |
| 0.5 | PUPPY_FIRST_INTERACT | Давай дружить? | Поиграйте со щенком. |
| 0.6 | SAWMILL_LINE_3 | Лесозавод | Расширьте лесопилку до трёх производственных линий. |
| 0.7 | ACQUIRE_SEED_1 | Что оставил ветер | Найдите семя вертушки. |
| 0.8 | ACQUIRE_SEED_2 | Споровая дымка | Найдите семя спор. |
| 0.9 | ACQUIRE_SEED_3 | Там, где упали звёзды | Найдите семя звездопада. |
| 0.10 | ACQUIRE_SEED_4 | Огонь в глубине | Найдите семя магмы. |

## 폴란드어 (polish)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | W głąb lasu | Wejdź do Lasu Zielonej Polany. |
| 0.1 | ENTER_STAGE_2 | Patrol zarodników | Wejdź do Lasu Puchatych Zarodników. |
| 0.2 | ENTER_STAGE_3 | Zakorzeniony w gwiazdach | Wejdź do Lasu Gwiezdnych Korzeni. |
| 0.3 | ENTER_STAGE_4 | Gorące drewno | Wejdź do Lasu Lawy. |
| 0.4 | ENDING_STARTED | Czas na piknik! | Ruszaj na piknik. |
| 0.5 | PUPPY_FIRST_INTERACT | Zostaniemy przyjaciółmi? | Pobaw się ze szczeniakiem. |
| 0.6 | SAWMILL_LINE_3 | Fabryka drewna | Rozbuduj tartak do trzech linii produkcyjnych. |
| 0.7 | ACQUIRE_SEED_1 | Co zostawił wiatr | Znajdź Nasiono wiatraczka. |
| 0.8 | ACQUIRE_SEED_2 | Mgła zarodników | Znajdź Nasiono zarodników. |
| 0.9 | ACQUIRE_SEED_3 | Tam, gdzie spadły gwiazdy | Znajdź Gwiezdne nasiono. |
| 0.10 | ACQUIRE_SEED_4 | Uśpiony ogień | Znajdź Nasiono lawy. |

## 터키어 (turkish)

제재소가 터키어로 "Kereste Fabrikası"라서, "목재 공장" 이름은 겹치지 않게 "Ahşap Fabrikası"로 했습니다.

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Ormana Doğru | Yeşilova Ormanı'na gir. |
| 0.1 | ENTER_STAGE_2 | Spor Devriyesi | Pofuduk Spor Ormanı'na gir. |
| 0.2 | ENTER_STAGE_3 | Yıldız Işığında Kökler | Yıldızkök Ormanı'na gir. |
| 0.3 | ENTER_STAGE_4 | Sıcak Kereste | Lav Ormanı'na gir. |
| 0.4 | ENDING_STARTED | Piknik Zamanı! | Pikniğe git. |
| 0.5 | PUPPY_FIRST_INTERACT | Arkadaş Olalım mı? | Yavru köpekle oyna. |
| 0.6 | SAWMILL_LINE_3 | Ahşap Fabrikası | Kereste fabrikasını üç üretim hattına kadar genişlet. |
| 0.7 | ACQUIRE_SEED_1 | Rüzgârın Bıraktıkları | Fırıldak Tohumu'nu bul. |
| 0.8 | ACQUIRE_SEED_2 | Spor Sisi | Pofuduk Spor Tohumu'nu bul. |
| 0.9 | ACQUIRE_SEED_3 | Yıldızların Düştüğü Yer | Yıldız Yağmuru Tohumu'nu bul. |
| 0.10 | ACQUIRE_SEED_4 | Derinlerdeki Ateş | Lav Tohumu'nu bul. |

## 이탈리아어 (italian)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Nel bosco | Entra nella Foresta della Radura Verde. |
| 0.1 | ENTER_STAGE_2 | Pattuglia delle spore | Entra nella Foresta delle Spore Soffici. |
| 0.2 | ENTER_STAGE_3 | Radici sotto le stelle | Entra nella Foresta delle Radici Stellari. |
| 0.3 | ENTER_STAGE_4 | Legna bollente | Entra nella Foresta di Lava. |
| 0.4 | ENDING_STARTED | È ora del picnic! | Vai a fare un picnic. |
| 0.5 | PUPPY_FIRST_INTERACT | Diventiamo amici? | Gioca con il cucciolo. |
| 0.6 | SAWMILL_LINE_3 | Fabbrica del legno | Amplia la segheria fino a tre linee di produzione. |
| 0.7 | ACQUIRE_SEED_1 | Ciò che il vento ha lasciato | Trova il Seme di Girandola. |
| 0.8 | ACQUIRE_SEED_2 | Nebbia di spore | Trova il Seme di Spore Soffici. |
| 0.9 | ACQUIRE_SEED_3 | Dove caddero le stelle | Trova il Seme stellare. |
| 0.10 | ACQUIRE_SEED_4 | Il fuoco sopito | Trova il Seme di Lava. |

## 우크라이나어 (ukrainian)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | До лісу! | Увійди до Лісу Зеленої Галявини. |
| 0.1 | ENTER_STAGE_2 | Споровий патруль | Увійди до Лісу Пухнастих Спор. |
| 0.2 | ENTER_STAGE_3 | Коріння в зоряному світлі | Увійди до Лісу Зоряного Коріння. |
| 0.3 | ENTER_STAGE_4 | Гаряча деревина | Увійди до Лавового Лісу. |
| 0.4 | ENDING_STARTED | Час для пікніка! | Вирушай на пікнік. |
| 0.5 | PUPPY_FIRST_INTERACT | Будемо друзями? | Пограйся з цуценям. |
| 0.6 | SAWMILL_LINE_3 | Лісозавод | Розбудуй лісопильню до трьох виробничих ліній. |
| 0.7 | ACQUIRE_SEED_1 | Що залишив вітер | Знайди насіння вітрячка. |
| 0.8 | ACQUIRE_SEED_2 | Споровий серпанок | Знайди насіння спор. |
| 0.9 | ACQUIRE_SEED_3 | Там, де впали зорі | Знайди насіння зорепаду. |
| 0.10 | ACQUIRE_SEED_4 | Вогонь у глибині | Знайди насіння лави. |

## 체코어 (czech)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Do lesa | Vstup do Lesa Zelené pláně. |
| 0.1 | ENTER_STAGE_2 | Sporová hlídka | Vstup do Lesa Nadýchaných spor. |
| 0.2 | ENTER_STAGE_3 | Zakořeněný ve hvězdách | Vstup do Lesa Hvězdných kořenů. |
| 0.3 | ENTER_STAGE_4 | Horké dřevo | Vstup do Lávového lesa. |
| 0.4 | ENDING_STARTED | Čas na piknik! | Vyraz na piknik. |
| 0.5 | PUPPY_FIRST_INTERACT | Budeme kamarádi? | Pohraj si se štěnětem. |
| 0.6 | SAWMILL_LINE_3 | Továrna na dřevo | Rozšiř pilu na tři výrobní linky. |
| 0.7 | ACQUIRE_SEED_1 | Co zanechal vítr | Najdi Semínko větrníku. |
| 0.8 | ACQUIRE_SEED_2 | Sporový opar | Najdi Semínko spor. |
| 0.9 | ACQUIRE_SEED_3 | Kde padaly hvězdy | Najdi Hvězdné semínko. |
| 0.10 | ACQUIRE_SEED_4 | Spící oheň | Najdi Semínko lávy. |

## 인도네시아어 (indonesian)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Masuk Hutan | Masuki Hutan Padang Hijau. |
| 0.1 | ENTER_STAGE_2 | Patroli Spora | Masuki Hutan Spora Empuk. |
| 0.2 | ENTER_STAGE_3 | Berakar di Cahaya Bintang | Masuki Hutan Akar Bintang. |
| 0.3 | ENTER_STAGE_4 | Kayu Panas | Masuki Hutan Lava. |
| 0.4 | ENDING_STARTED | Waktunya Piknik! | Ayo piknik! |
| 0.5 | PUPPY_FIRST_INTERACT | Mau Berteman? | Bermainlah dengan anak anjing. |
| 0.6 | SAWMILL_LINE_3 | Pabrik Kayu | Perluas penggergajian hingga tiga jalur produksi. |
| 0.7 | ACQUIRE_SEED_1 | Titipan Angin | Temukan Benih Kincir Angin. |
| 0.8 | ACQUIRE_SEED_2 | Kabut Spora | Temukan Benih Spora Empuk. |
| 0.9 | ACQUIRE_SEED_3 | Tempat Bintang Jatuh | Temukan Benih Hujan Bintang. |
| 0.10 | ACQUIRE_SEED_4 | Api yang Tertidur | Temukan Benih Lava. |

## 베트남어 (vietnamese)

| ID | API 이름 | 표시 이름 | 설명 |
|---|---|---|---|
| 0.0 | ENTER_STAGE_1 | Vào rừng | Bước vào Rừng Đồng Xanh. |
| 0.1 | ENTER_STAGE_2 | Đội tuần tra bào tử | Bước vào Rừng Bào Tử Bồng Bềnh. |
| 0.2 | ENTER_STAGE_3 | Bén rễ dưới ánh sao | Bước vào Rừng Rễ Sao. |
| 0.3 | ENTER_STAGE_4 | Gỗ nóng hổi | Bước vào Rừng Dung Nham. |
| 0.4 | ENDING_STARTED | Đến giờ dã ngoại! | Đi dã ngoại. |
| 0.5 | PUPPY_FIRST_INTERACT | Làm bạn nhé? | Chơi với cún con. |
| 0.6 | SAWMILL_LINE_3 | Nhà máy gỗ | Mở rộng xưởng cưa lên ba dây chuyền. |
| 0.7 | ACQUIRE_SEED_1 | Thứ gió để lại | Tìm Hạt Chong Chóng. |
| 0.8 | ACQUIRE_SEED_2 | Màn sương bào tử | Tìm Hạt Bào Tử Bồng Bềnh. |
| 0.9 | ACQUIRE_SEED_3 | Nơi sao rơi | Tìm Hạt Mưa Sao. |
| 0.10 | ACQUIRE_SEED_4 | Ngọn lửa ngủ say | Tìm Hạt Dung Nham. |
