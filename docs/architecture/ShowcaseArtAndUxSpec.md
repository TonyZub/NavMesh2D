# Interactive Showcase — Ori-Inspired 2D Art Pack (`128 PPU`) & UX Specification

**Статус:** Утверждённая спецификация Спринта 6 (`#46`)  
**Дата:** 2026-12-16  
**Область действия:** `NavMesh2D/Assets/Samples/PlatformNavigation2D/` и UPM-зеркало `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/`  
**Лицензия ассетов:** 100% оригинальный арт проекта, MIT License (без сторонних проприетарных материалов)  
**Связанные документы:** [AssemblyLayout.md](AssemblyLayout.md), [CodingStandards.md](CodingStandards.md), [ADR-006](../adr/ADR-006-traversal-links-state-machine-and-agent-api.md), [ADR-007](../adr/ADR-007-dynamic-world-islands-obstacles-and-invalidation.md)  
**Затронутые роли:** `art` (`#47`, `#48`), `unity` (`#49`), `qa` (`#50`), `harness` (`#45`)

---

## 1. Художественное направление, палитра и технические требования

### 1.1. Визуальный стиль (НЕ пиксель-арт)
Витрина `InteractiveShowcase.unity` оформляется в стиле **Ori-inspired clean HD / painterly bioluminescent 2D**:
- **Анти-требование:** **строго НЕ пиксель-арт** (никаких `FilterMode.Point`, жёстких пиксельных ступенек и 16x16 тайлов).
- **Атмосфера:** глубокая сумеречная пещера и древние мшистые руины с мягким внутренним живописным затенением и **биолюминесцентной подсветкой проходимых кромок**, чтобы навигационная геометрия (пол, уклоны `20°`/`45°`, узкий лаз `1.0 м`, потолочный свод `180°`, тонкие односторонние мостки, лестницы и врата) мгновенно читалась глазами даже без включения Debug Gizmos.
- **Самодостаточность при рендере:** все спрайты обязаны отлично выглядеть на стандартном **`Sprites/Default`** (Unlit) за счёт запечённого в текстуру мягкого свечения и контрастной кромки; опциональные URP `Light2D` / лёгкий Bloom в сцене служат только усилителем атмосферы, чтобы импорт `Samples~/InteractiveShowcase` в чистый проект без настройки 2D-света никогда не давал чёрных силуэтов.

### 1.2. Цветовая палитра (Hex-токены)

| Назначение | Основной цвет | Акцент / свечение | Роль в читаемости навигации |
|---|---|---|---|
| Фон пещеры (дальний / средний / ближний) | `#090E1A` / `#0F1A2E` | `#172740` + мягкие лучи `#1E4E5F` | Глубокий низкоконтрастный фон, не спорящий с платформами |
| Органический камень платформ и склонов | `#1D2C44` → `#293E5C` | `#45E6C8` / `#7DF9E6` (верхняя мшистая кромка) | Ярко выделяет твёрдые проходимые поверхности `0° / 20° / 45° / 180°` |
| Односторонний деревянный/лиановый мосток | `#6E4B3A` → `#9C6D51` | `#9DF5A8` (светящийся мох) | Тёплый тон мгновенно отличает `PlatformEffector2D` от сплошного камня |
| Парящая платформа-лифт (`DynamicIsland`) и доки | `#2B3F63` | `#38BDF8` / `#7DD3FC` (руны левитации) | Визуально маркирует подвижный остров и места его стыковки |
| Модульная лестница (`TraversalKind.Ladder`) | `#8C5E44` | `#7FFFD4` (светящиеся перекладины) | Чётко читаемая вертикальная траектория подъёма/спуска |
| Рунические врата (`NavigationObstacle2D`) | `#232D42` (арка) | Закрыты `#F43F5E` / `#FB7185` · Открыты `#34D399` | Мгновенный сигнал статуса шлюза (`F`) |
| Кристалл прыжкового линка (`NavigationLink2D`) | `#2A354D` (цоколь) | Активен `#F59E0B` / `#FDE047` · Выкл `#475569` | Мгновенный сигнал активности моста/прыжка (`E`) |
| Маяк цели (`Right-Click TargetBeacon`) | `#38BDF8` | `#C084FC` (пульсирующее кольцо) | Выделяется поверх любых платформ |
| **Player Spirit** (дух игрока) | `#E0F7FF` (tint `#D8F8FF`) | `#FFFFFF` (глаза и ядро) | Самый светлый силуэт на экране |
| **Ground Walker** (наземный дух) | `#34D399` (tint `#4ADE80`) | `#E6FFF5` (глаза) | Изумрудный — базовый пешеход и скалолаз по лестницам |
| **Agile Jumper** (прыгун) | `#FBBF24` (tint `#FCD34D`) | `#FFFBEB` (глаза) | Янтарно-золотой — прыгает через `NavigationLink2D` и лазает по лестницам |
| **Heavy Brute** (каменный страж-голем) | `#4A4E69` | `#FB7185` / `#F97316` (горящие руны) | Массивный силуэт `~1.8 м`, визуально не проходит в `1.0 м` лаз |
| **Wall / Ceiling Crawler** (ползун) | `#7E22CE` → `#C084FC` | `#E879F9` / `#67E8F9` (глаза и лапки) | Фиолетовый жучок/конструкт для стен `90°` и потолка `180°` |

### 1.3. Технические параметры импорта Unity и бюджет размеров (защита от 24 MB)
- **Единый масштаб мира:** **`Pixels Per Unit (PPU) = 128`** для всех игровых спрайтов (`128 px == 1.0 world unit`).
- **Настройки `TextureImporter`:**
  - `textureType = Sprite`, `filterMode = Bilinear`, `mipmapEnabled = false`, `sRGBTexture = true`, `alphaIsTransparency = true`, `spriteMeshType = Tight`, `textureCompression = Compressed` (нормальное качество), `maxTextureSize` равен реальной большей стороне файла (`128 / 256 / 512 / 1024`).
  - `wrapMode = Clamp` для всех спрайтов, кроме тайлящихся по вертикали/горизонтали (`Env_Ladder_Middle` — `Repeat` при `SpriteDrawMode.Tiled`; фоны `BG_Cavern_*` — `Repeat` по X).
  - **Чистота альфа-канала:** строго `alpha == 0` вне силуэта, без белой каймы, без шахматного/серого фона и без полупрозрачного «мусора» по краям кадра.
  - **Соответствие коллайдерам (`PolygonCollider2D`):** контур каждой органической платформы должен быть чистым, без острых микро-зубцов и самопересечений, чтобы настраиваемый `PhysicsShape` / `PolygonCollider2D` (`12–24` вершин на платформу) точно совпадал с видимой светящейся кромкой (см. `ADR-001` и `ADR-002`).
- **Жёсткие бюджеты разрешения и веса PNG (против лимита 24 MB):**
  - Одиночный спрайт / проп / платформа: не крупнее **`512 × 512 px`**, не тяжелее **`150 KB`**.
  - Спрайт-лист персонажа (`Multiple` sprite sheet): не крупнее **`1024 × 512 px`**, не тяжелее **`350 KB`**.
  - Слой фона пещеры: не крупнее **`1024 × 512 px`**, не тяжелее **`250 KB`**.
  - **Суммарный бюджет всего каталога `Art/`:** целевой **`<= 3.0 MB`**, жёсткий потолок **`<= 6.0 MB`** (запас >4× ниже лимита `24 MB` даже с учётом зеркалирования в `Samples~/`).
  - Запрещено коммитить сырые 2K/4K выходы генератора — все PNG предварительно даунскейлятся до целевого разрешения и сжимаются (PNG8/PNG32 с оптимизацией) скриптом пайплайна роли `art`.

### 1.4. Структура каталогов, зеркалирование и порядок отрисовки (Sorting Order)
- Рабочая папка: `NavMesh2D/Assets/Samples/PlatformNavigation2D/Art/{Characters,Environment,UI}/`
- Обязательное точное зеркало в UPM Sample (идентичные PNG + `.meta` с сохранёнными GUID и нарезкой спрайтов):
  `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/Art/{Characters,Environment,UI}/`

| `sortingOrder` | Слой / объекты |
|---:|---|
| `-30` | `BG_Cavern_Far` (дальний фон пещеры) |
| `-20` | `BG_Cavern_Mid` (средний слой руин/колонн с параллаксом) |
| `-10` | `BG_Cavern_NearMist` (мягкий нижний туман и споры) |
| `0` | Твёрдые органические платформы, склоны, колонны, потолочный свод |
| `5` | Односторонние деревянные мостки (`PlatformEffector2D`), парящий лифт (`DynamicIsland`) и доки |
| `8` | Модульные лестницы (`Ladder_*`), кристаллы линков (`LinkPad_*`), арка врат (`Gate_*`) |
| `15` | Линии маршрутов (`SampleRuntimePathVisualizer2D`) и маяк цели (`FX_TargetBeacon`) |
| `20` | `NPC_HeavyBrute` |
| `22` | `NPC_GroundWalker`, `NPC_AgileJumper`, `NPC_WallCeilingCrawler` (+ `EyesGlow` на `23`) |
| `25` | `Player` (+ `EyesGlow` на `26`) |
| `35` | World-Space бейджи над NPC (`SampleNpcWorldBadge2D`) |
| `100` | Screen-Space Overlay uGUI Canvas HUD (`SampleShowcaseHud`) |

---

## 2. Манифест персонажей (`Art/Characters/`, задача `#47`)

Все персонажи в состоянии движения ориентированы лицом вправо (`+X`), отражение влево выполняется через `SpriteRenderer.flipX`. Размеры откалиброваны под существующие `Showcase_Agent_*.asset` (`128 PPU`):

| Файл (`Art/Characters/`) | Размер (px) | Сетка кадров | Целевой вес | Мировой размер силуэта | Pivot | Состав кадров и назначение |
|---|---:|---|---:|---|---|---|
| `Char_Spirit_Body_Sheet.png` | `1024 × 512` | `8 × 4` (`128 × 128` / кадр) | `<= 250 KB` | `~0.85 м` высотой × `~0.55 м` шириной | `(0.5, 0.08)` | **Перекрашиваемое нейтрально-белое тело духа** (мягкий градиент с тёмно-серой нижней тенью для `SpriteRenderer.color`):<br>• Row 0 (4 кадра): `Idle` (0..3)<br>• Row 1 (6 кадров): `Run` (0..5)<br>• Row 2 (4 кадра): `Jump` (0..1), `Fall` (2..3)<br>• Row 3 (4 кадра): `ClimbLadder` (0..3, вид со спины/¾, перебор рук и ног) |
| `Char_Spirit_EyesGlow_Sheet.png` | `1024 × 512` | `8 × 4` (`128 × 128` / кадр) | `<= 120 KB` | Точное наложение 1:1 на `Body` | `(0.5, 0.08)` | **Неперекрашиваемый оверлей светящихся глаз и рунного ядра** (рендерится дочерним `SpriteRenderer` на `sortingOrder + 1` с белым цветом `#FFFFFF`, чтобы тинт **Player / Ground Walker / Agile Jumper** не «закрашивал» глаза) |
| `Char_HeavyBrute_Sheet.png` | `1024 × 512` | `4 × 2` (`256 × 256` / кадр) | `<= 320 KB` | **`~1.80 м`** высотой × **`~1.15 м`** шириной | `(0.5, 0.04)` | **Отдельный массивный рунический голем-страж (`HeavyBrute`):**<br>• Row 0 (4 кадра): `Idle` (тяжёлое дыхание, пульсация оранжево-коралловых рун)<br>• Row 1 (4 кадра): `Walk` (массивный шаг). Почти вдвое выше духов — визуально мгновенно понятно, почему не лезет в `1.0 м` туннель! |
| `Char_Crawler_Sheet.png` | `512 × 256` | `4 × 2` (`128 × 128` / кадр) | `<= 160 KB` | `~0.68 м` высотой × `~0.70 м` шириной | `(0.5, 0.12)` | **Биолюминесцентный фиолетовый ползун (`WallCeilingCrawler`):**<br>• Row 0 (4 кадра): `Idle` (шевеление усиков и свечение панциря)<br>• Row 1 (4 кадра): `Crawl` (перебор 6 лапок по плоскости `-Y`). Низкий приземистый профиль выглядит естественно на полу `0°`, стенах `90°` и потолке `180°` |

**Правило именования нарезанных суб-спрайтов (в `.meta` `SpriteEditor`):**
- `Spirit_Body_Idle_0..3`, `Spirit_Body_Run_0..5`, `Spirit_Body_Jump_0..1`, `Spirit_Body_Fall_0..1`, `Spirit_Body_Climb_0..3`
- `Spirit_Glow_Idle_0..3`, `Spirit_Glow_Run_0..5`, `Spirit_Glow_Jump_0..1`, `Spirit_Glow_Fall_0..1`, `Spirit_Glow_Climb_0..3`
- `HeavyBrute_Idle_0..3`, `HeavyBrute_Walk_0..3`
- `Crawler_Idle_0..3`, `Crawler_Crawl_0..3`

---

## 3. Манифест окружения, органических платформ, лестниц и UI (`Art/Environment/` и `Art/UI/`, задача `#48`)

Все мировые элементы окружения импортируются с `128 PPU`. Непрямоугольные платформы рисуются с живым органическим силуэтом (камень, корни, биолюминесцентный мох), но со **сглаженной читаемой проходимой кромкой** под заданный угол наклона:

| # | Файл | Размер (px) | Мировой размер (`128 PPU`) | Целевой вес | Pivot | Назначение и коллайдер |
|---:|---|---:|---|---:|---|---|
| 1 | `Art/Environment/Env_Platform_MossPlateau.png` | `512 × 256` | `4.0 × 2.0 м` | `<= 140 KB` | `(0.5, 0.5)` | Органическое мшистое плато (`~0°` верх с лёгким живым рельефом и свисающими корнями) — `PolygonCollider2D` |
| 2 | `Art/Environment/Env_Slope_Gentle20.png` | `512 × 256` | `4.0 × 2.0 м` | `<= 130 KB` | `(0.5, 0.5)` | Органический пологий каменный склон **`~20°`** (проходим для всех, включая `HeavyBrute` `30°`) — `PolygonCollider2D` |
| 3 | `Art/Environment/Env_Slope_Steep45.png` | `512 × 384` | `4.0 × 3.0 м` | `<= 150 KB` | `(0.5, 0.5)` | Крутой корневой/скальный подъём **`~45°`** (проходим для `GroundWalker` `45°` и `AgileJumper` `50°`, отсекает `HeavyBrute` `30°`) — `PolygonCollider2D` |
| 4 | `Art/Environment/Env_RockColumn_TunnelWall.png` | `256 × 512` | `2.0 × 4.0 м` | `<= 130 KB` | `(0.5, 0.5)` | Скальный монолит / нависающий блок для формирования узкого **`1.0 м`** туннеля и широкого **`3.0 м`** обхода — `PolygonCollider2D` |
| 5 | `Art/Environment/Env_CeilingArch_Biolum.png` | `512 × 256` | `4.0 × 2.0 м` | `<= 140 KB` | `(0.5, 0.5)` | Потолочный биолюминесцентный каменный свод/арка (`180°` нижняя грань со светящейся кромкой и плавными боками для `WallCeilingCrawler`) — `PolygonCollider2D` |
| 6 | `Art/Environment/Env_OneWayBridge_Wood.png` | `512 × 128` | `4.0 × 1.0 м` *(толщина досок ~`0.28 м`)* | `<= 90 KB` | `(0.5, 0.75)` | Тонкий односторонний деревянно-лиановый мосток, визуально контрастирующий с камнем — `BoxCollider2D` / `EdgeCollider2D` + `PlatformEffector2D` |
| 7 | `Art/Environment/Env_DynamicPlatform_Lift.png` | `384 × 128` | `3.0 × 1.0 м` | `<= 100 KB` | `(0.5, 0.5)` | Парящая руническая каменная платформа-лифт (`SurfaceMobility.DynamicIsland`) с мягким голубым руническим свечением снизу |
| 8 | `Art/Environment/Env_DockPylon.png` | `128 × 128` | `1.0 × 1.0 м` | `<= 45 KB` | `(0.5, 0.08)` | Светящийся док-камень, обозначающий точки стыковки `Left Dock` / `Right Dock` подвижной платформы (декор без коллайдера) |
| 9 | `Art/Environment/Env_Ladder_Top.png` | `128 × 128` | `1.0 × 1.0 м` | `<= 45 KB` | `(0.5, 0.5)` | Верхнее крепление модульной лестницы (крюки/лианы, стыкуется вровень с `Ladder_Middle`) |
| 10 | `Art/Environment/Env_Ladder_Middle.png` | `128 × 128` | `1.0 × 1.0 м` | `<= 45 KB` | `(0.5, 0.5)` | Бесшовно тайлящаяся по вертикали секция модульной лестницы (боковые стойки + 3 светящиеся перекладины) |
| 11 | `Art/Environment/Env_Ladder_Bottom.png` | `128 × 128` | `1.0 × 1.0 м` | `<= 45 KB` | `(0.5, 0.5)` | Нижняя опора модульной лестницы, устойчиво опирающаяся на пол |
| 12 | `Art/Environment/Env_Gate_Closed.png` | `128 × 256` | `1.0 × 2.0 м` | `<= 85 KB` | `(0.5, 0.05)` | Рунические врата-шлюз в **закрытом** состоянии с багровым энергетическим барьером (`NavigationObstacle2D.IsBlocking == true`) |
| 13 | `Art/Environment/Env_Gate_Open.png` | `128 × 256` | `1.0 × 2.0 м` | `<= 75 KB` | `(0.5, 0.05)` | Те же рунические врата в **открытом** состоянии (свободный проход, спокойная изумрудная руна, `IsBlocking == false`) |
| 14 | `Art/Environment/Env_LinkPad_Active.png` | `128 × 128` | `1.0 × 1.0 м` | `<= 50 KB` | `(0.5, 0.10)` | Активный кристалл-эмиттер моста/прыжка (`NavigationLink2D.LinkEnabled == true`, янтарно-золотое свечение) |
| 15 | `Art/Environment/Env_LinkPad_Disabled.png` | `128 × 128` | `1.0 × 1.0 м` | `<= 45 KB` | `(0.5, 0.10)` | Погашенный кристалл-цоколь (`NavigationLink2D.LinkEnabled == false`) |
| 16 | `Art/Environment/FX_TargetBeacon.png` | `128 × 128` | `1.0 × 1.0 м` | `<= 45 KB` | `(0.5, 0.15)` | Светящийся парящий кристальный маяк цели с кольцом для `Right-Click` навигации |
| 17 | `Art/Environment/BG_Cavern_Far.png` | `1024 × 512` | Фон (`wrap X`) | `<= 220 KB` | `(0.5, 0.5)` | Глубокий индиго-фон пещеры с мягкими лучами света (низкая контрастность, без шума) |
| 18 | `Art/Environment/BG_Cavern_Mid.png` | `1024 × 512` | Средний параллакс (`wrap X`) | `<= 220 KB` | `(0.5, 0.5)` | Полупрозрачные силуэты древних арок, корней и светящихся грибов (прозрачный альфа-канал) |
| 19 | `Art/Environment/BG_Cavern_NearMist.png` | `1024 × 256` | Ближний туман (`wrap X`) | `<= 120 KB` | `(0.5, 0.5)` | Мягкая полоса биолюминесцентного тумана и спор у дна пещеры |
| 20 | `Art/UI/UI_BadgeFrame_9Slice.png` | `128 × 64` | `9-slice` (`border = 16 px`) | `<= 20 KB` | `(0.5, 0.5)` | Стильная тёмно-полупрозрачная скруглённая плашка со светящейся тонкой рамкой для HUD и World-Space бейджей |

**Оценка суммарного веса всего арт-пака (24 файла: 4 персонажа + 20 окружение/UI):** ориентировочно **`1.8 – 2.8 MB`** (при целевом бюджете `3.0 MB`, жёстком потолке `6.0 MB` и системном лимите `24 MB`).

---

## 4. Контракт нового UX витрины (`PlatformNavigation2D.Samples`, задача `#49`)

Весь новый код витрины живёт **строго в `PlatformNavigation2D.Samples`** (синхронизируется в `Samples~/InteractiveShowcase/`), использует **только публичный API** библиотеки (`Core` + `Unity`, без `InternalsVisibleTo`) и полностью соблюдает [CodingStandards.md](CodingStandards.md) (чистые `Update`-оркестраторы, 3-строчные шапки файлов, `0 B GC/frame` в ядре навигации).

### 4.1. Зависимость `PlatformNavigation2D.Samples.asmdef`
- В `PlatformNavigation2D.Samples.asmdef` (и **только** в ней, синхронно с `Samples~/InteractiveShowcase/PlatformNavigation2D.Samples.asmdef`) добавляется встроенная ссылка **`"UnityEngine.UI"`** (пакет `com.unity.ugui: 2.0.0` уже установлен).
- Для текста uGUI используется встроенный `UnityEngine.UI.Text` со стандартным шрифтом Unity 6 `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")`, чтобы при импорте `Samples~/InteractiveShowcase` в чистый проект пользователя **не требовался ручной импорт TMP Essential Resources**.

### 4.2. Модульная лестница и реальная навигация `TraversalKind.Ladder`
- **Компонент `SampleLadder2D` (`PlatformNavigation2D.Samples.World`):**
  - Принимает `int MiddleSectionCount` (`>= 1`, по умолчанию `3` → общая высота ~`4.5–5.0 м`), собирает стопку спрайтов `Env_Ladder_Bottom` + `N × Env_Ladder_Middle` + `Env_Ladder_Top`.
  - Содержит двунаправленный **`NavigationLink2D`**:
    - `TraversalKind = TraversalKind.Ladder`, `IsBidirectional = true`, `RequiredCapabilities = TraversalCapabilities.Ladder`;
    - якоря `StartOffset` (нижний пол) и `EndOffset` (верхняя платформа) точно выровнены по оси лестницы.
  - Содержит `BoxCollider2D` с **`isTrigger = true`** (автоматически игнорируется навигацией по `ADR-001`, служит зоной захвата лестницы игроком).
- **Способности 4 профилей в витрине (`Showcase_Agent_*.asset`):**
  - `Showcase_Agent_GroundWalker`: `Drop | Ladder | Teleport` (`42`) — **использует лестницы** для подъёма/спуска и проходит узкий `1.0 м` туннель; не прыгает через пропасти.
  - `Showcase_Agent_AgileJumper`: `Jump | Drop | Ladder | Teleport` (`43`) — использует прыжки, спрыгивания и лестницы.
  - `Showcase_Agent_HeavyBrute`: `Drop | Teleport` (`34`) — **не пользуется хрупкими лестницами** и не помещается в `1.0 м` туннель → идёт в обход по пологому `20°` склону и парящему лифту!
  - `Showcase_Agent_WallCeilingCrawler`: `Drop | Climb | Teleport` (`38`) — поднимается прямо по вертикальным стенам `90°` и потолочному своду `180°`.
- **Адаптеры движения на `TraversalKind.Ladder`:**
  - `KinematicSurfaceAdapter2D` (у `GroundWalker`) уже штатно исполняет `TraversalKind.Ladder` по `_climbSpeed`.
  - В `SamplePhysicsJumpAdapter2D` (у `AgileJumper`) добавляется явная ветка `TraversalKind.Ladder`: на время подъёма/спуска отключается гравитация `Rigidbody2D.gravityScale = 0`, тело плавно перемещается вдоль оси лестницы от `StartPosition` к `EndPosition`, по завершении или в `CancelTraversal` гравитация гарантированно восстанавливается.
- **Управление игроком на лестнице (`SamplePlayerController2D`):**
  - При пересечении триггера `SampleLadder2D` и нажатии **`W` / `S`** (или `Up` / `Down`) игрок входит в режим лазания (`IsClimbingLadder = true`, `gravityScale = 0`, вертикальная скорость `4.0 м/с`, мягкое центрирование по оси `X` лестницы); нажатие `Space` спрыгивает с лестницы, а выход за верхнюю/нижнюю границу триггера возвращает обычное движение.

### 4.3. Right-Click Target Beacon (`Click-to-Move`)
- **Расширение `SampleNpcMode` (`PlatformNavigation2D.Samples.AI`):**
  `Patrol = 0`, `ChasePlayer = 1`, `MoveToBeacon = 2`.
- **Компонент `SampleTargetBeacon2D` (`PlatformNavigation2D.Samples.World`):**
  - Правый клик мыши (**`RMB`**) в любой точке арены (если курсор не находится над элементом uGUI `EventSystem.current?.IsPointerOverGameObject()`):
    1. Переводит координаты курсора в мировую 2D-точку через активную `Camera`;
    2. При наличии `NavigationWorld2D` опционально подтягивает маркер к ближайшей поверхности (`TrySamplePosition`, радиус `3.0 м`) для визуальной точности, сохраняя мировую цель;
    3. Показывает и мягко анимирует `FX_TargetBeacon.png` (лёгкое покачивание по синусоиде + пульсация масштаба) и переводит все NPC в режим **`MoveToBeacon`** (каждый архетип строит свой собственный оптимальный маршрут к маяку: `Walker` по лестнице/туннелю, `Jumper` прыжком, `Brute` в обход, `Crawler` по потолку!).
  - Клавиша **`Tab`** (и кнопка в HUD) циклически переключает режимы `Patrol → ChasePlayer → MoveToBeacon` (если маяк ещё не ставился, размещает его на дефолтной видной точке арены).

### 4.4. Анимация персонажей (`SampleCharacterAnimator2D`)
- Лёгкий кодовый контроллер покадровой анимации (`PlatformNavigation2D.Samples.Visuals`, **0 B GC/frame**):
  - Не требует тяжёлых `AnimatorController` и переходов графа — хранит массивы нарезанных `Sprite[]` (`Idle`, `Run`, `Jump`, `Fall`, `ClimbLadder`) и опциональные зеркальные массивы `EyesGlow[]` для дочернего `SpriteRenderer`.
  - Автоматически определяет текущее состояние по `NavigationAgent2D.CurrentTraversal` / скорости `Transform` (или `SamplePlayerController2D.IsGrounded` / `IsClimbingLadder`) и синхронно переключает `Body` + `EyesGlow` кадр в кадр.
  - Отражает `flipX` по горизонтальной составляющей касательной движения (для `WallCeilingCrawler` — с учётом локальной оси X при перевороте на потолке `180°`).

### 4.5. Парящие World-Space бейджи над NPC (`SampleNpcWorldBadge2D`)
- На каждом из 4 NPC крепится компактный World-Space uGUI `Canvas` (`scale = 0.01`, `sortingOrder = 35`) со смещением `+0.80 м` над духами/ползуном и `+1.35 м` над `HeavyBrute`.
- В `LateUpdate` бейдж удерживает **`transform.rotation = Quaternion.identity`** и фиксированное мировое смещение вверх `(0, offsetY)`, чтобы над `WallCeilingCrawler` на стене `90°` и потолке `180°` текст всегда оставался горизонтальным и легко читаемым!
- Отображает 2 строки на полупрозрачной плашке `UI_BadgeFrame_9Slice.png`:
  1. Имя архетипа в фирменном цвете (`Ground Walker`, `Agile Jumper`, `Heavy Brute`, `Wall Crawler`);
  2. Текущее семантическое действие (обновляется только при смене состояния или не чаще `0.15 s` без ежекадровых аллокаций строк): `Walk`, `Step`, `Jump`, `Drop`, `Ladder`, `Wall 90°`, `Ceiling 180°`, `Blocked / Reroute`, `Idle`.

### 4.6. Современный uGUI Canvas HUD (`SampleShowcaseHud`) и Камера (`SampleShowcaseCamera2D`)
- **uGUI Canvas HUD (`SampleShowcaseHud`):**
  - Заменяет прежний `OnGUI` на аккуратный Screen-Space Overlay `Canvas` (`CanvasScaler`: `ScaleWithScreenSize`, `1920 × 1080`, `match = 0.5`, стиль `UI_BadgeFrame_9Slice.png`).
  - **Верхняя левая компактная панель:** заголовок, кнопки **`Mode` (`Tab`)**, **`Link` (`E`)**, **`Door` (`F`)**, **`Camera` (`C`)**, **`Paths` (`V`)**, и статус подвижной платформы (`Left Dock` / `Transit` / `Right Dock`).
  - **Нижняя компактная строка подсказок:** `A/D Move · Space Jump · W/S Ladder · Right-Click Target Beacon · E Link · F Door · C Camera · Scroll Zoom · Tab Mode · V Paths`.
  - Сохраняет обратную совместимость публичного метода `Configure(...)` для автоматических PlayMode-тестов `InteractiveShowcasePlayModeTests`.
- **Камера (`SampleShowcaseCamera2D`, `PlatformNavigation2D.Samples.Visuals`):**
  - Режимы (`ShowcaseCameraMode`, переключение клавишей **`C`** или кнопкой HUD):
    1. **`FullArena` (по умолчанию при старте):** охватывает всю арену целиком (`orthographicSize ≈ 9.2`), чтобы зритель сразу видел взаимодействие всех 4 NPC, склонов, узкого лаза, лестницы, врат, лифта и потолочной арки.
    2. **`FollowPlayer`:** плавное следование (`Vector3.SmoothDamp`) за игроком с приближением (`orthographicSize ≈ 5.8`) и мягким ограничением границами пещеры.
  - **Зум колесом мыши (`Scroll`):** плавно регулирует `orthographicSize` в диапазоне **`[4.5, 13.0]`** в обоих режимах.
  - **Лёгкий параллакс фонов:** смещает `BG_Cavern_Mid` (`factor = 0.20`) и `BG_Cavern_NearMist` (`factor = 0.35`) относительно позиции камеры (0 B GC).

---

## 5. Критерии приёмки Спринта 6 (для `art`, `unity` и `qa`)

1. **Арт и бюджет (`#47`, `#48`, `#50`):** все 24 ассета (4 листа персонажей + 20 ассетов окружения/UI) созданы в едином Ori-inspired не-пиксельном стиле (`128 PPU`, `Bilinear`, чистая прозрачность, без белой каймы), укладываются в лимиты размеров (`<= 150–350 KB` на файл, весь `Art/` `<= 6.0 MB`), синхронизированы 1:1 с `.meta` между `Assets/Samples/PlatformNavigation2D/Art/` и `Samples~/InteractiveShowcase/Art/`, `verify_package.py` проходит с `0` ошибок.
2. **Геометрия и лестницы (`#49`, `#50`):** непрямоугольные органические платформы с `PolygonCollider2D` дают чистый запечённый `Showcase_BakeAsset.asset` (`0` диагностик, `IsBakeStale == false`); `GroundWalker` и `AgileJumper` реально поднимаются/спускаются по модульной лестнице (`TraversalKind.Ladder`), `HeavyBrute` обходит узкий `1.0 м` туннель и лестницу, `WallCeilingCrawler` ходит по потолочному своду `180°`.
3. **UX и производительность (`#49`, `#50`):** работают `Right-Click` `TargetBeacon`, World-Space бейджи, uGUI Canvas HUD, переключение камеры `C` + зум, двери `F`, линк `E` и подвижный лифт; `0` `Missing Sprite`, `0` ошибок/предупреждений консоли, и **`0 B GC/frame` в навигационном ядре**.
