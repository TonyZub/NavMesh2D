# InteractiveShowcase — Ori-Inspired 2D Art Pack (`128 PPU`, MIT)

**Статус:** Готов, отполирован по плейтесту (`#47`, `#48`, `#51`) и синхронизирован 1:1  
**Спецификация:** [ShowcaseArtAndUxSpec.md](../architecture/ShowcaseArtAndUxSpec.md)  
**Лицензия:** 100% оригинальный арт проекта Platform Navigation 2D, MIT License (без сторонних копирайтных материалов и водяных знаков).  
**Суммарный вес каталога `Art/`:** **1.49 MB** (`1528.3 KB`, 24 PNG: `519.5 KB` персонажи + `1008.8 KB` окружение и UI — в 2× ниже целевого бюджета `3.0 MB` и в 16× ниже лимита `24 MB`).

---

## Художественные и технические стандарты (`#51` Polish)
- **Стиль:** Ori-inspired clean HD / painterly flat-shaded bioluminescent 2D (**строго не пиксель-арт**, `FilterMode.Bilinear`, `mipmapEnabled = false`, `sRGBTexture = true`).
- **Масштаб:** `128 Pixels Per Unit` (`128 px == 1.0 world unit`).
- **Рендер:** все спрайты самодостаточны на стандартном `Sprites/Default` (Unlit).
- **Чистота альфа-канала и деконтаминация (`#51`):**
  - Все спрайты прошли полную цветовую деконтаминацию (`remove_bg_pro` + `defringe_downscaled_rgba`) как на внешних контурах, так и **во всех внутренних вырезанных полостях** (пространство между перекладинами `Env_Ladder_*`, проём `Env_Gate_Open`, петли лиан `Env_OneWayBridge_Wood`, корни/камни платформ, зазоры между конечностями персонажей).
  - Программно проверено на тёмной подложке (`#070B16`): `0` белых/маджентовых засветов на краях и в полостях, `0 px` грязной полупрозрачности (`alpha in 1..10`).
- **Спокойный неконкурирующий фон (`#51`):**
  - `BG_Cavern_Far.png` и `BG_Cavern_Mid.png` — целостные широкоформатные композиции (`wrapMode = Clamp`, без тайлинга) в глубоких ночных индиго-тонах с низким локальным контрастом и свободным тёмным центром, чтобы платформы, маршруты и персонажи считывались мгновенно.
  - `BG_Cavern_NearMist.png` — деликатный бесшовный по X туман (`wrapModeU = Repeat, wrapModeV = Clamp`) с низкой плотностью альфы (`<= 28%`).
- **Зеркалирование:** 1:1 синхронизация файлов и `.meta` (с сохранением всех GUID и `spriteSheet`) между:
  - `NavMesh2D/Assets/Samples/PlatformNavigation2D/Art/`
  - `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/Art/`

---

## 1. Персонажи (`Art/Characters/`, `#47` + `#51` — 4 листа, 52 суб-спрайта)

Все опорные кадры (`Idle`, контактные `Run`/`Walk`/`Crawl`) посажены подошвами **строго на линию `pivot` (`gap = 0 px`, `localY = 0.000 м`)** без воздушного зазора. В `Char_Spirit_Body_Sheet.png` / `Char_Spirit_EyesGlow_Sheet.png` цикл `Idle_0..3` выровнен в спокойную, согласованную наземную стойку дыхания без парящих/чужих поз.

| Файл | Размер (px) | Вес | Pivot | Суб-спрайты (`SpriteMode.Multiple`) |
|---|---:|---:|---|---|
| `Char_Spirit_Body_Sheet.png` | `1024 × 512` (`8×4`) | `215.2 KB` | `(0.5, 0.08)` | 18: `Spirit_Body_Idle_0..3` (grounded, `gap=0px`), `Spirit_Body_Run_0..5`, `Spirit_Body_Jump_0..1`, `Spirit_Body_Fall_0..1`, `Spirit_Body_Climb_0..3` |
| `Char_Spirit_EyesGlow_Sheet.png` | `1024 × 512` (`8×4`) | `15.0 KB` | `(0.5, 0.08)` | 18: `Spirit_Glow_Idle_0..3`, `Spirit_Glow_Run_0..5`, `Spirit_Glow_Jump_0..1`, `Spirit_Glow_Fall_0..1`, `Spirit_Glow_Climb_0..3` (1:1 поверх `Body`) |
| `Char_HeavyBrute_Sheet.png` | `1024 × 512` (`4×2`) | `144.5 KB` | `(0.5, 0.04)` | 8: `HeavyBrute_Idle_0..3`, `HeavyBrute_Walk_0..3` (`~1.80 м`, все 8 кадров `gap=0px`) |
| `Char_Crawler_Sheet.png` | `512 × 256` (`4×2`) | `144.8 KB` | `(0.5, 0.12)` | 8: `Crawler_Idle_0..3`, `Crawler_Crawl_0..3` (`~0.68 м`, все 8 кадров `gap=0px`) |

---

## 2. Окружение, лестницы, пропы, фоны и UI (`Art/Environment/` и `Art/UI/`, `#48` + `#51` — 20 спрайтов)

Лишние прозрачные поля сверху и снизу у платформ, склонов, колонны, свода, мостка, лифта и врат подрезаны до `2–3 px` (`<= 0.02 м`), чтобы коллайдеры точно совпадали с видимой кромкой.

| Файл | Размер (px) | Мировой размер (`128 PPU`) | Вес | Pivot | Wrap / Mesh / Border |
|---|---:|---|---:|---|---|
| `Environment/Env_Platform_MossPlateau.png` | `512 × 172` | `4.00 × 1.34 м` | `112.5 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_Slope_Gentle20.png` | `512 × 196` | `4.00 × 1.53 м` | `103.0 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_Slope_Steep45.png` | `512 × 352` | `4.00 × 2.75 м` | `30.8 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_RockColumn_TunnelWall.png` | `256 × 432` | `2.00 × 3.38 м` | `27.3 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_CeilingArch_Biolum.png` | `512 × 172` | `4.00 × 1.34 м` | `118.3 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_OneWayBridge_Wood.png` | `512 × 120` | `4.00 × 0.94 м` | `65.8 KB` | `(0.5, 0.75)` | `Clamp` / `Tight` |
| `Environment/Env_DynamicPlatform_Lift.png` | `384 × 124` | `3.00 × 0.97 м` | `63.2 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_DockPylon.png` | `128 × 128` | `1.00 × 1.00 м` | `19.7 KB` | `(0.5, 0.08)` | `Clamp` / `Tight` |
| `Environment/Env_Ladder_Top.png` | `128 × 128` | `1.00 × 1.00 м` | `14.0 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_Ladder_Middle.png` | `128 × 128` | `1.00 × 1.00 м` | `13.3 KB` | `(0.5, 0.5)` | `Repeat` / `FullRect` (`SpriteDrawMode.Tiled`, 3 перекладины) |
| `Environment/Env_Ladder_Bottom.png` | `128 × 128` | `1.00 × 1.00 м` | `13.4 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_Gate_Closed.png` | `128 × 196` | `1.00 × 1.53 м` | `43.0 KB` | `(0.5, 0.05)` | `Clamp` / `Tight` |
| `Environment/Env_Gate_Open.png` | `128 × 196` | `1.00 × 1.53 м` | `27.5 KB` | `(0.5, 0.05)` | `Clamp` / `Tight` |
| `Environment/Env_LinkPad_Active.png` | `128 × 128` | `1.00 × 1.00 м` | `17.4 KB` | `(0.5, 0.10)` | `Clamp` / `Tight` |
| `Environment/Env_LinkPad_Disabled.png` | `128 × 128` | `1.00 × 1.00 м` | `16.4 KB` | `(0.5, 0.10)` | `Clamp` / `Tight` |
| `Environment/FX_TargetBeacon.png` | `128 × 128` | `1.00 × 1.00 м` | `16.7 KB` | `(0.5, 0.15)` | `Clamp` / `Tight` |
| `Environment/BG_Cavern_Far.png` | `1024 × 512` | Панорама | `119.3 KB` | `(0.5, 0.5)` | `Clamp` / `FullRect` (спокойный цельный ночной фон) |
| `Environment/BG_Cavern_Mid.png` | `1024 × 512` | Панорама | `153.1 KB` | `(0.5, 0.5)` | `Clamp` / `FullRect` (мягкий силуэтный периметр, пустой центр) |
| `Environment/BG_Cavern_NearMist.png` | `1024 × 256` | `Tiled X` | `31.4 KB` | `(0.5, 0.5)` | `Repeat X, Clamp Y` / `FullRect` (деликатный туман `alpha <= 28%`) |
| `UI/UI_BadgeFrame_9Slice.png` | `128 × 64` | `9-slice` | `2.8 KB` | `(0.5, 0.5)` | `Clamp` / `FullRect` / `border = (16, 16, 16, 16)` |

---

## 3. Точные локальные Y-координаты поверхностей (для коллайдеров роли `unity`, `128 PPU`, масштаб `1.0`)

| Спрайт | `Sprite.bounds.y` | Локальная проходимая поверхность (`localY`) | Примечание по профилю (`localX -> localY`) |
|---|---|---|---|
| `Env_Platform_MossPlateau` | `[-0.672, +0.672]` | **`+0.58 м`** (верхний край мха `+0.65 м`) | Ровное мшистое плато: `x=-1.60:+0.59`, `x=-1.00:+0.62`, `x=0:+0.52`, `x=+1.00:+0.60`, `x=+1.59:+0.59` |
| `Env_DynamicPlatform_Lift` | `[-0.484, +0.484]` | **`+0.40 м`** (верхняя кромка `+0.46 м`) | Плоская каменная плита: `x=-1.20:+0.38`, `x=0:+0.40`, `x=+1.20:+0.38`, нижний пик `-0.47` |
| `Env_OneWayBridge_Wood` | `[-0.703, +0.234]` | **`+0.12 м`** (верх досок `+0.16..+0.21 м`) | Тонкий деревянный настил (`+0.13..-0.18 м`); висящие лианы уходят вниз до `-0.67 м` |
| `Env_Slope_Gentle20` | `[-0.766, +0.766]` | Наклон `~20°` (`x=-1.60:-0.34` → `x=+1.59:+0.70`) | Плоское основание на `localY = -0.73 м`, верхняя кромка: `(-1.60, -0.34)`, `(-1.00, -0.12)`, `(0, +0.13)`, `(+1.00, +0.54)`, `(+1.59, +0.70)` |
| `Env_Slope_Steep45` | `[-1.375, +1.375]` | Наклон `~45°` (`x=-1.60:-0.90` → `x=+1.59:+1.31`) | Плоское основание на `localY = -1.34 м`, верхняя кромка: `(-1.60, -0.90)`, `(-1.00, -0.41)`, `(0, +0.41)`, `(+1.00, +1.06)`, `(+1.59, +1.31)` |
| `Env_RockColumn_TunnelWall` | `[-1.688, +1.688]` | Верх **`+1.63 м`**, низ **`-1.66 м`** | Вертикальный скальный блок (`x ≈ ±0.80 м`, плоский низ `-1.66 м`) |
| `Env_CeilingArch_Biolum` | `[-0.672, +0.672]` | Потолочный свод `180°` снизу: `-0.65` → `-0.01` → `-0.65` | Нижняя биолюминесцентная дуга: `(-1.60, -0.65)`, `(-1.00, -0.36)`, `(0, -0.01)`, `(+1.00, -0.42)`, `(+1.59, -0.65)`; верх `+0.56..+0.65` |
| `Env_Gate_Closed` / `Open` | `[-0.077, +1.455]` | Основание арки на **`localY = 0.00 м`** (`-0.01 м`) | Верх арки `+1.43 м`; у `Gate_Open` центральный проём полностью прозрачен до `+1.16 м` |
