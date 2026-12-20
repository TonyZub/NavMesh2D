# Дорожная карта Спринта 9 — Automated Media Production Pipeline (`P0 → P4`)

Спецификация: `docs/media-pipeline/NavMesh2D_Automated_Media_Production_Plan.md` (исходно в корне `NavMesh2D_Automated_Media_Production_Plan.md`).
Утверждённые решения пользователя перед стартом:
1. **Полный конвейер по ТЗ:** `Unity Recorder` + `Node.js/TypeScript CLI` + `Remotion` (16:9 `1920×1080`, 30 FPS) + `FFmpeg`/`FFprobe`.
2. **Пакет `com.unity.recorder`:** разрешено добавить в dev-манифест `NavMesh2D/Packages/manifest.json` (`com.platformnavigation2d/package.json` остаётся с `0` зависимостей).
3. **Озвучка для v1:** без голоса (`--voice none`), с читаемыми встроенными английскими субтитрами + `.srt`.
4. **Захват интерфейса Unity Editor:** **Вариант А** — программный экспорт высокого разрешения `SceneView` с гизмо и окна `Navigation 2D` (с сохранением `media import` как резервного Варианта Б).
5. **Инструменты хоста:** `harness` устанавливает `FFmpeg` (`ffmpeg` + `ffprobe`) и настраивает инфраструктуру команды.

---

## Этап P0 — Инфраструктура, аудит и технические спайки (`#60–#63`)
- [ ] **#60 `[harness]`** — Установить `FFmpeg` (`ffmpeg`/`ffprobe`), добавить роль `media` (`MediaProduction/`, `docs/media/`), расширить зону `architect` на `docs/media-pipeline/` и `NavMesh2D_Automated_Media_Production_Plan.md`, обновить `.gitignore` и защиту `24 MiB` (`project_rules.py`) на видео/аудио/тяжёлые GIF.
- [ ] **#61 `[architect]`** — Перенести/оформить `docs/media-pipeline/NavMesh2D_Automated_Media_Production_Plan.md` и `Decisions.md` (аудит реальных путей, API сэмпла, 134 тестов и релизных бенчмарков `v0.1.0`, JSON-схемы v1, проверка лицензии Remotion) и добавить `com.unity.recorder` только в dev `NavMesh2D/Packages/manifest.json`.
- [ ] **#62 `[unity]`** — Проверить компиляцию и API `com.unity.recorder` в Unity `6000.3.10f1`, провести P0 smoke-захват `Game View` (`120` кадров `60 FPS`, `1920×1080` MP4) и P0 спайк **Варианта А** (программный захват PNG высокого разрешения `SceneView` с гизмо графа/walkability и окна `Navigation2DWindow`) в `sandbox/unity/` без регрессий `134/134` тестов пакета.
- [ ] **#63 `[media]`** — Инициализировать `MediaProduction/` (`package.json`, pinned TypeScript + Remotion + Ajv/Zod + локальные OFL-шрифты без CDN, `media.local.json`), реализовать `npm run media -- doctor` и провести P0 smoke-рендер `Remotion` (`30 FPS`, титры + субтитры + `BenchmarkCard`) + `FFmpeg` (`MP4`, `palettegen/paletteuse` `GIF`, `PNG`, `contact-sheet`, `ffprobe` проверка кадров).
