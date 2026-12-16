# InteractiveShowcase — Ori-Inspired 2D Art Pack (`128 PPU`, MIT)

**Статус:** Готов и синхронизирован (`#47`, `#48`)  
**Спецификация:** [ShowcaseArtAndUxSpec.md](../architecture/ShowcaseArtAndUxSpec.md)  
**Лицензия:** 100% оригинальный арт проекта Platform Navigation 2D, MIT License (без сторонних копирайтных материалов и водяных знаков).  
**Суммарный вес каталога `Art/`:** **1.40 MB** (`1404.2 KB`, 24 PNG: `518.9 KB` персонажи + `885.3 KB` окружение и UI — более чем в 2× ниже целевого бюджета `3.0 MB` и в 17× ниже системного лимита `24 MB`).

---

## Художественные и технические стандарты
- **Стиль:** Ori-inspired clean HD / painterly flat-shaded bioluminescent 2D (**строго не пиксель-арт**, `FilterMode.Bilinear`, `mipmapEnabled = false`, `sRGBTexture = true`).
- **Масштаб:** `128 Pixels Per Unit` (`128 px == 1.0 world unit`).
- **Рендер:** все спрайты самодостаточны на стандартном `Sprites/Default` (Unlit) за счёт запечённого биолюминесцентного свечения кромок и контрастных силуэтов.
- **Прозрачность:** `alphaIsTransparency = true`, строго `0 px` грязной полупрозрачности (`alpha in 1..10`) и без цветовой каймы.
- **Зеркалирование:** 1:1 синхронизация файлов и `.meta` (с сохранением GUID и `spriteSheet`) между:
  - `NavMesh2D/Assets/Samples/PlatformNavigation2D/Art/`
  - `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/Art/`

---

## 1. Персонажи (`Art/Characters/`, `#47` — 4 листа, 52 суб-спрайта)

| Файл | Размер (px) | Вес | Pivot | Суб-спрайты (`SpriteMode.Multiple`) |
|---|---:|---:|---|---|
| `Char_Spirit_Body_Sheet.png` | `1024 × 512` (`8×4`) | `214.6 KB` | `(0.5, 0.08)` | 18: `Spirit_Body_Idle_0..3`, `Spirit_Body_Run_0..5`, `Spirit_Body_Jump_0..1`, `Spirit_Body_Fall_0..1`, `Spirit_Body_Climb_0..3` |
| `Char_Spirit_EyesGlow_Sheet.png` | `1024 × 512` (`8×4`) | `15.7 KB` | `(0.5, 0.08)` | 18: `Spirit_Glow_Idle_0..3`, `Spirit_Glow_Run_0..5`, `Spirit_Glow_Jump_0..1`, `Spirit_Glow_Fall_0..1`, `Spirit_Glow_Climb_0..3` |
| `Char_HeavyBrute_Sheet.png` | `1024 × 512` (`4×2`) | `146.6 KB` | `(0.5, 0.04)` | 8: `HeavyBrute_Idle_0..3`, `HeavyBrute_Walk_0..3` (`~1.80 м`) |
| `Char_Crawler_Sheet.png` | `512 × 256` (`4×2`) | `142.0 KB` | `(0.5, 0.12)` | 8: `Crawler_Idle_0..3`, `Crawler_Crawl_0..3` (`~0.68 м`) |

---

## 2. Окружение, лестницы, пропы, фоны и UI (`Art/Environment/` и `Art/UI/`, `#48` — 20 спрайтов)

| Файл | Размер (px) | Вес | Pivot | Wrap / Mesh / Border |
|---|---:|---:|---|---|
| `Environment/Env_Platform_MossPlateau.png` | `512 × 256` | `124.0 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_Slope_Gentle20.png` | `512 × 256` | `112.7 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_Slope_Steep45.png` | `512 × 384` | `33.8 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_RockColumn_TunnelWall.png` | `256 × 512` | `29.2 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_CeilingArch_Biolum.png` | `512 × 256` | `129.4 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_OneWayBridge_Wood.png` | `512 × 128` | `69.0 KB` | `(0.5, 0.75)` | `Clamp` / `Tight` |
| `Environment/Env_DynamicPlatform_Lift.png` | `384 × 128` | `62.7 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_DockPylon.png` | `128 × 128` | `18.5 KB` | `(0.5, 0.08)` | `Clamp` / `Tight` |
| `Environment/Env_Ladder_Top.png` | `128 × 128` | `14.2 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_Ladder_Middle.png` | `128 × 128` | `14.0 KB` | `(0.5, 0.5)` | `Repeat` / `FullRect` (`SpriteDrawMode.Tiled`, 3 перекладины) |
| `Environment/Env_Ladder_Bottom.png` | `128 × 128` | `13.7 KB` | `(0.5, 0.5)` | `Clamp` / `Tight` |
| `Environment/Env_Gate_Closed.png` | `128 × 256` | `43.4 KB` | `(0.5, 0.05)` | `Clamp` / `Tight` |
| `Environment/Env_Gate_Open.png` | `128 × 256` | `28.2 KB` | `(0.5, 0.05)` | `Clamp` / `Tight` |
| `Environment/Env_LinkPad_Active.png` | `128 × 128` | `16.4 KB` | `(0.5, 0.10)` | `Clamp` / `Tight` |
| `Environment/Env_LinkPad_Disabled.png` | `128 × 128` | `15.6 KB` | `(0.5, 0.10)` | `Clamp` / `Tight` |
| `Environment/FX_TargetBeacon.png` | `128 × 128` | `15.5 KB` | `(0.5, 0.15)` | `Clamp` / `Tight` |
| `Environment/BG_Cavern_Far.png` | `1024 × 512` | `54.5 KB` | `(0.5, 0.5)` | `Repeat X, Clamp Y` / `FullRect` (бесшовный X) |
| `Environment/BG_Cavern_Mid.png` | `1024 × 512` | `64.8 KB` | `(0.5, 0.5)` | `Repeat X, Clamp Y` / `FullRect` (бесшовный X, альфа) |
| `Environment/BG_Cavern_NearMist.png` | `1024 × 256` | `22.9 KB` | `(0.5, 0.5)` | `Repeat X, Clamp Y` / `FullRect` (бесшовный X, альфа) |
| `UI/UI_BadgeFrame_9Slice.png` | `128 × 64` | `2.8 KB` | `(0.5, 0.5)` | `Clamp` / `FullRect` / `border = (16, 16, 16, 16)` |
