# Дорожная карта Спринта 9 — Automated Media Production Pipeline (`P0 → P4`)

Спецификация: `docs/media-pipeline/NavMesh2D_Automated_Media_Production_Plan.md` (исходно в корне `NavMesh2D_Automated_Media_Production_Plan.md`).
Утверждённые решения пользователя перед стартом:
1. **Полный конвейер по ТЗ:** `Unity Recorder` + `Node.js/TypeScript CLI` + `Remotion` (16:9 `1920×1080`, 30 FPS) + `FFmpeg`/`FFprobe`.
2. **Пакет `com.unity.recorder`:** разрешено добавить в dev-манифест `NavMesh2D/Packages/manifest.json` (`com.platformnavigation2d/package.json` остаётся с `0` зависимостей).
3. **Озвучка для v1:** без голоса (`--voice none`), с читаемыми встроенными английскими субтитрами + `.srt`.
4. **Захват интерфейса Unity Editor:** **Вариант А** — программный экспорт высокого разрешения `SceneView` с гизмо и окна `Navigation 2D` (с сохранением `media import` как резервного Варианта Б).
5. **Инструменты хоста:** `harness` устанавливает `FFmpeg` (`ffmpeg` + `ffprobe`) и настраивает инфраструктуру команды.

---

## Этап P0 — Инфраструктура, аудит и технические спайки (`#60–#63`) — ЗАВЕРШЕН
- [x] **#60 `[harness]` (`Done`, `09303de`)** — Установлен `FFmpeg 9.1` (`ffmpeg`/`ffprobe` с `libx264`, `palettegen`/`paletteuse`), создана и поднята роль `media` (`MediaProduction/`, `docs/media/`), расширена зона `architect`, обновлены `.gitignore` и защита `24 MiB` (`project_rules.py`) на видео/аудио расширения.
- [x] **#61 `[architect]` (`Done`, `5a3eb91`)** — Оформлены `docs/media-pipeline/NavMesh2D_Automated_Media_Production_Plan.md` и `Decisions.md` (аудит реальных путей/API сэмпла, 134 тестов и релизных бенчмарков `v0.1.0`, JSON-схемы v1, проверка лицензии Remotion) и добавлен `com.unity.recorder@5.1.8` только в dev `NavMesh2D/Packages/manifest.json`.
- [x] **#62 `[unity]` (`Done`, `dc026b0`)** — Проверен `com.unity.recorder@5.1.8` в Unity `6000.3.10f1` (`120` кадров `60 FPS` `1920×1080` CFR H.264 MP4) и реализован 100% offscreen Вариант А (`EditorViewCaptureUtility`: `1920×1080` MSAA 4× `RenderTexture` + `GL` оверлей реальных данных `BakedAsset`/`SurfaceGraph`/`Links`/`Obstacles` без захвата чужих окон ОС в фоне; `134/134` тестов зелёные).
- [x] **#63 `[media]` (`Done`, `7e9015b`, `7a601e9`)** — Инициализирован `MediaProduction/` (pinned `Remotion 4.0.550`, локальные OFL-шрифты `Inter`/`JetBrains Mono` без CDN, 8 JSON-схем v1, `media.local.json`, 14 unit-тестов), реализован `npm run media -- doctor` и проведён P0 smoke-рендер `Remotion` + `FFmpeg` (`MP4` H.264 `yuv420p` CFR silent, `palettegen/paletteuse` `GIF`, `PNG`, `contact-sheet.jpg` `108 КБ` + `ffprobe`).

---

## Этапы P1 → P4 — Полная реализация конвейера и выпуск материалов `launch-001` (`#64–#67`) — ЗАВЕРШЕНЫ (`139/139` Unity + `20/20` Node тестов зелёные)
- [x] **#64 `[architect]` (`Done`, `ec253ec`, `db07707`)** — Закоммичен `packages-lock.json`, дополнен `Decisions.md` результатами спайков `P0`, созданы `docs/media-pipeline/Setup.md` и `CaptureGuide.md`.
- [x] **#65 `[unity]` (`Done`, `ac01c8c`)** — Реализованы `ShowcaseDirector`, `ShowcaseBindings`, `ShowcaseActionExecutor`, `ShowcaseEventProbe`, `ShowcaseCameraRig`, стресс-сцена `ScalingCapture` (`360` реальных агентов), `MediaCaptureBatchRunner` + 5 тестов (`139/139` PASS) и отсняты все 8 живых `60 FPS 1080p` клипов + 4 диагностических PNG прогона `launch-001` в `NavMesh2D/Recordings/launch-001/`.
- [x] **#66 `[media]` (`Done`, `392620d`)** — Реализован полный CLI (`plan`, `ingest`/`import`, `voice --provider none`, `timeline`, `render`, `export`, `qa`, `build`, `approve`, `publish-readme --dry-run`), `EvidenceReader`, 58-секундная композиция `Remotion` (`Launch16x9` + `BenchmarkStill`), 20 unit/E2E тестов и собран релизный кандидат `MediaProduction/output/launch-001/` (`NavMesh2D_LinkedIn_EN_Silent.mp4` `19.41 MiB`, `captions.en.srt`, 13 GIF/PNG `16.95 MiB`).
- [x] **#67 `[qa]` (`Done`, `90d80e4`)** — Независимый машинный и визуальный QA Gate релиза `launch-001` (`0 blocker`, `0 major`, `11/11` visual checks PASS, `humanApproval: pending`). Отчёт: [MediaPipeline_Launch001_QA_Report.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/qa/MediaPipeline_Launch001_QA_Report.md).
