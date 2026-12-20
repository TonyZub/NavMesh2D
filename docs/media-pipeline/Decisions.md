# Platform Navigation 2D — Media Production Pipeline: Architecture Audit & Decisions (`P0`)

**Статус:** Утверждённые архитектурные решения и контракты Schema v1 (этап `P0.2`, `#61`)  
**Дата:** 2026-12-20  
**Базовый аудит коммита:** `09303de` (`09303de0f759643f3d587de8bd9d41b7b6310232`)  
**Целевой Unity Editor:** `6000.3.10f1 (e35f0c77bd8e)` · UPM-пакет: `com.platformnavigation2d@0.1.0`  
**Связанные документы:** [NavMesh2D_Automated_Media_Production_Plan.md](NavMesh2D_Automated_Media_Production_Plan.md), [Setup.md](Setup.md), [CaptureGuide.md](CaptureGuide.md), [AssemblyLayout.md](../architecture/AssemblyLayout.md), [CodingStandards.md](../architecture/CodingStandards.md), [ADR-008](../adr/ADR-008-path-scheduler-burst-evaluation-and-v01-release.md), [M5 Scaling Report](../../Benchmarks/results/M5_Scaling_2026-12-16.md), [Sprint 8 QA Report](../qa/Showcase_FPS_Drops_Investigation.md)  
**Затронутые роли:** `unity` (`#62`, capture layer), `media` (`#63`, Node/TS CLI + Remotion + FFmpeg), `qa` (verification gates), `architect` (контракты, `README.md`, `manifest.json`)

---

## 0. Утверждённые продуктовые решения (`P0`)

1. **Полный конвейер:** `Unity Recorder` (dev-only) + `Node/TypeScript CLI` (`MediaProduction/`) + `Remotion` (`1920×1080`, `30 FPS`, 16:9) + `FFmpeg` / `FFprobe`.
2. **Изоляция зависимостей UPM:** `com.unity.recorder` добавлен **только** в dev-манифест `NavMesh2D/Packages/manifest.json`. Манифест потребительского пакета `NavMesh2D/Packages/com.platformnavigation2d/package.json` остаётся неизменным (`com.unity.modules.physics2d: 1.0.0`, **0** сторонних runtime-зависимостей).
3. **Первая версия ролика (v1):** немая (`--voice none`, без аудиодорожки в LinkedIn MP4) с крупными читаемыми встроенными английскими субтитрами (`42–48 px`) и отдельным UTF-8 файлом `captions.en.srt`.
4. **Захват интерфейса Unity Editor:** основной путь — **Вариант А** (программный захват PNG высокого разрешения `SceneView` с гизмо `SurfaceDebugSettings` и окна `Navigation2DWindow`); в CLI обязательно сохраняется **Вариант Б** (`npm run media -- import`) как резервный импорт ручных захватов.

---

## 1. Фактический аудит репозитория (против предположений ТЗ)

### 1.1. Подтверждённые пути сцен, префабов, данных и сборок

| Категория | Проверенные пути в репозитории (`09303de`) | Примечания для `unity` / `media` |
|---|---|---|
| **Витрина (dev)** | `NavMesh2D/Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity` | `112` GameObjects; актуальный арт Спринтов 6–8 (`Sprites/Default` Unlit, `128 PPU`) |
| **Экспорт UPM Sample** | `NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` | 1:1 зеркало `.cs`, `.asmdef` и `Art/`, проверяется `verify_package.py` |
| **Golden-сцены (8 шт.)** | `NavMesh2D/Assets/Scenes/Golden/Golden_01_SlopeRamp.unity` … `Golden_08_DynamicPlatformsAndDoors.unity` | **Read-only эталон:** запрещено перезаписывать их baked assets; для съёмки использовать копии или additive fixture |
| **Префабы витрины** | `NavMesh2D/Assets/Samples/PlatformNavigation2D/Prefabs/{Player,NPC_GroundWalker,NPC_AgileJumper,NPC_HeavyBrute,NPC_WallCeilingCrawler}.prefab` | Готовые 4 архетипа + игрок |
| **Профили и Bake витрины** | `NavMesh2D/Assets/Samples/PlatformNavigation2D/Settings/{Showcase_Agent_*,Showcase_AreaCatalog,Showcase_BakeAsset,Showcase_MovingPlatformBakeAsset}.asset` | Эталонные профили пакета также лежат в `NavMesh2D/Assets/Settings/Navigation/` |
| **Сборки пакета и сэмпла** | `PlatformNavigation2D.Core`, `PlatformNavigation2D.Unity`, `PlatformNavigation2D.Editor`, `PlatformNavigation2D.Tests.EditMode`, `PlatformNavigation2D.Tests.PlayMode`, `PlatformNavigation2D.Samples` | `Samples` ссылается на `Core`, `Unity`, `Unity.InputSystem`, `UnityEngine.UI` |

**Ключевые объекты `InteractiveShowcase.unity` для `ShowcaseBindings` (типизированные сериализуемые ссылки, без поиска по имени в `Update`):**
- Мир и поверхность: `NavigationWorld`, `NavigationSurfaceRoot`, `Main Camera`, `BackgroundCavern` (`BG_Cavern_Far`, `BG_Cavern_Mid`, `BG_Cavern_NearMist`).
- Агенты и игрок: `Player`, `NPC_GroundWalker`, `NPC_AgileJumper`, `NPC_HeavyBrute`, `NPC_WallCeilingCrawler`.
- Навигационные элементы и динамика: `Door_LowerGate`, `MovingPlatform_DynamicIsland`, `DockLedge_Left`, `DockLedge_Right`, `Link_Jump_LeftToCenter_Toggleable`, `Link_Jump_LowerToLeftIsland`, `Link_Jump_CenterToRight`, `Link_Drop_RightToLowerFloor`, `Ladder_MainVertical`, `Ladder_TopHatch`, `TargetBeacon`.
- Геометрические зоны витрины: `Floor_LowerMain`, `Slope_Gentle20_Left`, `Slope_Steep45_Right`, `Ceiling_NarrowTunnel_1m`, `Block_CrawlerCeilingLoop`, `OneWay_StepUp`.
- Визуализация и UI: `ShowcaseUI` (`SampleRuntimePathVisualizer2D`), `ShowcaseHudCanvas` (`SampleShowcaseHud`), `EventSystem`.

### 1.2. Аудит публичных API управления и наблюдения (без имитации клавиш)

Все ключевые сценарии управляются **строго через существующий публичный API** без изменения `Runtime/Core/` и без имитации клавиатуры:

| Тип и namespace | Подтверждённый публичный API | Особенности для `ShowcaseDirector` / `EditorCapture` |
|---|---|---|
| `NavigationAgent2D` (`PlatformNavigation2D.Unity.Components`) | `SetDestination(Vector2)`, `ForceRepath()`, `Stop()`, `Resume()`, `CancelTraversal()`, `TryGetPath(...)`, `PathStatus`, `HasPath`, `RemainingDistance`, `CurrentTraversal`, `Destination`, `ActiveDynamicWorld`; события `PathCalculated`, `TraversalStarted`, `TraversalFinished`, `PathInvalidated` | Основной источник достоверных навигационных событий для `ShowcaseEventProbe` |
| `NavigationLink2D` (`PlatformNavigation2D.Unity.Components`) | `bool LinkEnabled { get; set; }`, `WorldStart`, `WorldEnd`, `TraversalKind`, `IsBidirectional` | $O(1)$ переключение прыжкового моста (`0 B GC`) с реальной инвалидацией маршрута |
| `NavigationObstacle2D` (`PlatformNavigation2D.Unity.Components`) | `bool IsBlocking { get; set; }`, `EffectiveIsBlocking` | $O(1)$ блокировка рёбер без ребейка (`0 B GC`) |
| `NavigationWorld2D` (`PlatformNavigation2D.Unity.World`) | `Active`, `FlushDynamicUpdates()`, `TrySamplePosition(...)`, `SchedulerTelemetry` | Принудительный flush при сбросе кадра/подготовке клипа |
| `SampleDoorController2D` (`PlatformNavigation2D.Samples.World`) | `SetClosed(bool)`, `ToggleDoor()`, `IsClosed`, `Obstacle` | Предпочтительнее прямого `NavigationObstacle2D.IsBlocking`, т.к. синхронно обновляет спрайт (`Env_Gate_Closed`/`Open`) и физический коллайдер |
| `SampleMovingPlatform2D` (`PlatformNavigation2D.Samples.World`) | `Configure(Vector2 dockA, Vector2 dockB, float moveSpeed, float dockDwellSeconds)`, `SnapToDock(bool dockA)`, `IsDocked`, `DockStatusLabel` (`"Left Dock"` / `"Transit"` / `"Right Dock"`) | Использует `Time.deltaTime` в `Update()` — детерминирован при `FrameRatePlayback.Constant` в Unity Recorder |
| `SampleNpcBrain2D` (`PlatformNavigation2D.Samples.AI`) | `SampleNpcMode` (`Patrol=0`, `ChasePlayer=1`, `MoveToBeacon=2`), `Mode`, `Agent`, `Configure(...)` | **Важно:** при активном `SampleNpcBrain2D.enabled == true` его `Update()` перезаписывает цель агента. Для прямого `setDestination` директор обязан выставлять `brain.enabled = false` на этом акторе (и восстанавливать в cleanup) |
| `SampleTargetBeacon2D` (`PlatformNavigation2D.Samples.World`) | `PlaceBeacon(Vector2, bool)`, `EnsureVisibleForBeaconMode()`, `HideBeacon()`, `TargetPosition`, `IsActive` | Читает клики мыши в `Update()` и использует `Time.unscaledTime` — отключать компонент в capture-режиме (если сценарий не тестирует сам маяк), чтобы случайные клики не портили дубль |
| `SampleShowcaseCamera2D` (`PlatformNavigation2D.Samples.Visuals`) | `ShowcaseCameraMode` (`FullArena=0`, `FollowPlayer=1`), `Mode`, `SetMode(...)`, `ToggleMode()`, `Configure(...)` | Зажимает `orthographicSize` в `[4.5, 13.0]`, использует `SmoothDamp` и читает колесо мыши. Для точного кадрирования `setCameraPose` `ShowcaseCameraRig` отключает `SampleShowcaseCamera2D` и напрямую управляет `Camera` (и сдвигом слоёв параллакса), восстанавливая состояние в `OnDisable` |
| `SampleRuntimePathVisualizer2D` (`PlatformNavigation2D.Samples.UI`) | `bool IsVisible { get; set; }`, `Configure(SampleNpcBrain2D[])` | Управляет отображением реальных линий маршрутов `LineRenderer` в Game View |
| `SampleShowcaseHud` (`PlatformNavigation2D.Samples.UI`) | `Configure(...)`, объект `ShowcaseHudCanvas` | **Правило кадрирования (`#64`):** на крупных планах и фокусных дублях `ShowcaseDirector` обязан отключать `SampleShowcaseHud` / `ShowcaseHudCanvas`, чтобы верхняя левая панель HUD не перекрывала остров `WallCeilingCrawler` (`Block_CrawlerCeilingLoop`), линии маршрутов и титры Remotion, а горячие клавиши HUD не перехватывали ввод |
| `SampleCrawlerMovementAdapter2D` (`PlatformNavigation2D.Samples.Adapters`) | `Vector2 CurrentNormal`, `IsExecutingTraversal` | Достоверный источник нормали для `wall-contact` (`|normal.x| >= 0.7`, наклон `60°..120°`) и `ceiling-contact` (`normal.y <= -0.7`, наклон `>= 135°`) |
| `SamplePhysicsJumpAdapter2D` (`PlatformNavigation2D.Samples.Adapters`) | `IsExecutingTraversal` | Состояние прыжка/спуска/лестницы у `AgileJumper` |
| `SurfaceDebugSettings` & `SurfaceDebugDisplayMode` (`PlatformNavigation2D.Editor.Debug`) | **Public static API:** `IsEnabled`, `DisplayMode` (`Geometry=0`, `Walkability=1`, `Clearance=2`, `Graph=3`, `Links=4`, `Runtime=5`), `ActiveAgentType`, `PreferBakedGraphs`, `ShowContours`, `ShowOutwardNormals`, `ShowSpanIds`, `ShowUnselectedSurfaces`, `ShowDynamicBridges`, `ShowObstacles`, `ResetToDefaults()` | **Аудит видимости:** `NavigationSurfaceSceneDrawer` объявлен `internal static` — обращаться к нему запрещено (никакой reflection и `InternalsVisibleTo`). Для Варианта А использовать исключительно `public` `SurfaceDebugSettings` + `SceneView.RepaintAll()` |
| `Navigation2DWindow` & `NavigationSurfaceBakeUtility` (`PlatformNavigation2D.Editor`) | `Navigation2DWindow.OpenWindow()`, `SelectedTab` (`TabSurfaces=0`, `TabAgentTypes=1`, `TabDiagnostics=2`, `TabDebugAndTelemetry=3`), `RefreshAllData()`, `RunSceneDiagnostics()`; `NavigationSurfaceBakeUtility.Bake/Validate` | Полностью публичный Editor API для программного открытия, переключения вкладок и захвата окна `Navigation 2D` |

### 1.3. Сверенные цифры доказательной базы (`Evidence Policy`)

| Утверждение / группа | Подтверждённое значение | Источник истины (файл и коммит) | Правило отображения и синхронизации |
|---|---|---|---|
| **Steady-State `1,000` агентов** | **`0.7329 ms/frame` p50**, **`0.8405 ms/frame` p95**, `1.0531 ms/frame` p99 (`0.73 µs/agent`, `4.40%` от 60 FPS), **`0 B GC/frame`** | [Benchmarks/results/M5_Scaling_2026-12-16.md](../../Benchmarks/results/M5_Scaling_2026-12-16.md) (`v0.1.0`, commit `4c0b5f6`) | Обязательно указывать квалификаторы: `p50`, `steady-state`, `v0.1.0 release benchmark`, `Unity 6000.3.10f1 · Windows Editor/Mono · i7-14700KF`, `KinematicSurfaceAdapter2D (no Rigidbody2D)`. Не выдавать за live-замер при записи видео! |
| **Масштабирование `10 / 100 / 500 / 1000`** | `0.0065` / `0.0652` / `0.3597` / `0.7329 ms` p50 (все **`0 B GC/frame`**) | Там же (`90` warmup, `180` measured, `seed=20260005`) | Используется в `EvidenceManifest` и опционально в таблице `BenchmarkCard` |
| **Burst `500` запросов (`Immediate` vs `Scheduled`)** | **`1.1693 ms` peak** (`Scheduled`, `32/frame`, `16` frames) vs **`14.8668 ms` peak** (`Immediate`) — **`12.71×`** снижение пика, **`0 B GC`**, `500/500 Complete` | Там же (`120`-platform terrace, `240` nodes, `478` edges) | Разрешено для вторичной строки `BenchmarkCard` или `benchmark.png` |
| **Плотность памяти `SurfaceGraph`** | `64,020 B` (`62.52 KB`) на `480` spans / `240` nodes / `478` edges (`133.38 B/span`, `266.75 B/node`, `133.93 B/edge`) | Там же (`SurfaceGraph.GetMemoryEstimate()`) | Подтверждённый факт `v0.1.0` |
| **Базовые замеры `M0–M4`** | `M0` extract `0.9589 ms`, `M2 A*` `0.0365 ms`, `M4` door toggle `0.0008 ms`, island move `0.0069 ms`, multi-island A\* `0.0053 ms` (все **`0 B GC`**) | Там же (разд. 4, `4c0b5f6`) | Подтверждённый факт `v0.1.0` |
| **Автотесты (расхождение `README` vs `main`)** | В релизном сертификате `v0.1.0` (`4c0b5f6`): `120/120` (`100` EditMode + `20` PlayMode). В текущем `main` (после Спринтов 6–8, проверено в `e1d4a4b` и пересчитано на `09303de`): **`134/134` PASS (`109` EditMode + `25` PlayMode)**, `0` errors/warnings | [docs/qa/ReleaseCandidate_0.1.0_Report.md](../qa/ReleaseCandidate_0.1.0_Report.md) (`120/120`) и [docs/qa/Showcase_FPS_Drops_Investigation.md](../qa/Showcase_FPS_Drops_Investigation.md) §5.4 (`134/134`, `e1d4a4b`) | **Политика синхронизации:**<br>1. На `BenchmarkCard` метрика тестов всегда отделяется от скорости и использует актуальное подтверждённое число текущего `main` (**`134 automated EditMode + PlayMode tests passing`**) с привязкой к коммиту `>= e1d4a4b` (после прогона QA перед финальным `approve`).<br>2. В `README.md` при обновлении на этапе P4 (`publish-readme`, ревью `architect`) явно разделить: сертификат релиза `v0.1.0` (`120/120`) и актуальное состояние `main` (`134/134`, `109` EditMode + `25` PlayMode), чтобы убрать разночтение с видео и тестами |

---

## 2. Инструментарий, лицензии и архитектурные решения (`D-01 .. D-09`)

### D-01. `com.unity.recorder`: версия, совместимость с URP 2D и изоляция
- **Решение:** В dev-манифест `NavMesh2D/Packages/manifest.json` добавлен `"com.unity.recorder": "5.1.8"`. Файл `NavMesh2D/Packages/com.platformnavigation2d/package.json` не изменён.
- **Обоснование выбора `5.1.8` вместо `5.1.3`:**
  - Встроенный каталог Unity `6000.3.10f1` (`Editor/Data/Resources/PackageManager/Editor/manifest.json`) задаёт `minimumVersion: "5.1.5"` для `com.unity.recorder` — `5.1.3` ниже минимального порога редактора.
  - В `5.1.6` официально исправлены ошибки совместимости с **URP 2D renderer** (проект использует URP 2D `17.3.0`).
  - В `5.1.7` минимальная версия Unity поднята до `6000.0` и исправлена гонка async GPU readback при завершении image sequence.
  - `5.1.8` — текущая стабильная `latest` версия в официальном реестре Unity (`unity: "6000.0"`, зависимости `com.unity.timeline >= 1.8.7` [установлена `1.8.10`], `com.unity.collections >= 1.2.4` [установлена `2.6.2`], `com.unity.bindings.openimageio >= 1.0.2`).
- **Ограничение URP 2D:** Начиная с `5.1.1`, `CameraInputSettings` (`ActiveCamera` / `TargetedCamera`) в SRP/URP отклоняется. Для записи видео через `MovieRecorderSettings` обязательно использовать **`GameViewInputSettings`**.
- **Сборки пакета `com.unity.recorder@5.1.8` (проверено по архиву реестра):** `Unity.Recorder.Editor` (`includePlatforms: ["Editor"]`), `Unity.Recorder`, `Unity.Recorder.Base`.
- **Лицензия:** Unity Companion License (исходный код) / Unity Package Distribution License — исключительно dev tooling, не распространяется в UPM-пакете.
- **Lockfile:** `NavMesh2D/Packages/packages-lock.json` успешно разрешён Unity `6000.3.10f1` на этапе `#62` (`com.unity.recorder@5.1.8` + транзитивный `com.unity.bindings.openimageio@1.0.2`) и зафиксирован в Git (`0` ошибок консоли, `134/134` тестов PASS).

### D-02. Remotion: применимость лицензии и фиксация версий
- **Лицензионный статус:** Remotion — **source-available** (не OSI open-source), распространяется по **Remotion License** (`https://www.remotion.dev/docs/license`).
- **Применимость к проекту:** **Remotion Free License** полностью покрывает данный проект (индивидуальный разработчик, некоммерческая организация или коммерческая команда **до 3 человек включительно** — без функциональных ограничений и платы).
- **Граница лицензий:** Лицензия MIT пакета `Platform Navigation 2D` **не** распространяется на Remotion, Chromium и FFmpeg. В `MediaProduction/README` и `Setup.md` явно указать, что коммерческим организациям численностью **4+ человек**, переиспользующим `MediaProduction/`, требуется платная Remotion Company License.
- **Фиксация версий (подтверждено в `#63`):** в `MediaProduction/package.json` + `package-lock.json` закреплены exact versions без `^`/`latest`: `remotion`, `@remotion/cli`, `@remotion/renderer`, `@remotion/bundler` = **`4.0.550`**, `react` / `react-dom` = `19.1.0`, `ajv` = `8.20.0`, `ajv-formats` = `3.0.1`, `typescript` = `5.9.3`, `tsx` = `4.23.16`, `vitest` = `3.2.4`; запуск через `npx remotion@latest` в конвейере запрещён.

### D-03. Шрифты (локальные OFL, без CDN)
- Используются **только локальные файлы шрифтов** под лицензией **SIL Open Font License 1.1 (OFL)** в `MediaProduction/remotion/public/fonts/`:
  - **`Inter`** (Regular / SemiBold / Bold) — заголовки разделов, субтитры, подписи;
  - **`JetBrains Mono`** (Regular / SemiBold) — табличные цифры `BenchmarkCard`, метрики, пути/CLI.
- Рядом хранится файл лицензии (`OFL.txt`). Загрузка шрифтов с Google Fonts / любых внешних CDN во время рендера строго запрещена.

### D-04. Локальный стек хоста и секреты
- Подтверждено на рабочей станции (`2026-12-20`): `Node.js v20.17.0`, `npm 10.8.3`, `FFmpeg 9.1` (`9.1-full_build-www.gyan.dev`, `libx264`, `palettegen`/`paletteuse`), `FFprobe 9.1`, `Unity 6000.3.10f1` (`C:\Program Files\Unity\Hub\Editor\6000.3.10f1\Editor\Unity.exe`).
- Машинно-зависимые пути (`UNITY_EDITOR_PATH`, `FFMPEG_PATH`, `FFPROBE_PATH`) задаются через переменные окружения или gitignored `MediaProduction/media.local.json`.
- Ключи TTS (этап P5) передаются **только** через env/secret store и никогда не пишутся в JSON, Unity assets, логи и Git.

### D-05. Запуск Unity и синхронизация кадровых часов (`captureFrame`)
- **Режим запуска A (обязательный MVP):** локальный интерактивный Unity Editor Worker (`Tools → Media Production → Run Capture Job`) читает `CaptureDemoConfig` из `MediaProduction/work/<runId>/jobs/`, входит в Play Mode, исполняет сценарий через `ShowcaseDirector` и атомарно записывает `CaptureResult` и `CaptureEventsSidecar`. **Подтверждено в `#62`:** `RecorderController.PrepareRecording()` и `StartRecording()` требуют активного Play Mode (`Application.isPlaying == true`), поэтому запуск из Edit Mode обязан выполняться через `SessionState` + `[InitializeOnLoad]` + `EditorApplication.playModeStateChanged(EnteredPlayMode)` (переживает domain reload).
- **Режим запуска B (опционально после спайка P0/P1):** запуск отдельного процесса Unity Editor (`-projectPath ... -executeMethod ... -logFile ...`) допускается только если рабочая копия не открыта другим Editor, **без** `-nographics`, и завершается строго после `StopRecording()` + flush файла.
- **Обмен сырыми захватами (`NavMesh2D/Recordings/<runId>/` → `MediaProduction/work/<runId>/`):**
  - Unity Capture Layer записывает сырые MP4/PNG, `events/<demoId>.events.json` и `results/<demoId>.result.json` в gitignored директорию **`NavMesh2D/Recordings/<runId>/`** (строго в зоне `unity`, игнорируется правилом `/NavMesh2D/[Rr]ecordings/` в `.gitignore`).
  - `MediaProduction/` CLI читает/импортирует результаты из `NavMesh2D/Recordings/<runId>/` в **`MediaProduction/work/<runId>/`** (зона `media`, также gitignored) с вычислением SHA-256 и `ffprobe`-валидацией.
- **Скрытие HUD на крупных планах:** на всех крупных планах и фокусных дублях захвата `ShowcaseDirector` отключает `SampleShowcaseHud` (`ShowcaseHudCanvas`), чтобы верхняя левая панель HUD не перекрывала остров `WallCeilingCrawler` (`Block_CrawlerCeilingLoop`) и не конкурировала с титрами/субтитрами Remotion (восстанавливается в cleanup).
- **Кадровые часы (`captureFrame`):**
  - `captureFrame` — целочисленный индекс `0 .. (capture.frames - 1)`, отсчитываемый **строго после завершения `warmupFrames`** и перехода Recorder в активную запись. Raw `Time.frameCount` не используется в контракте.
  - Запись ведётся с `FrameRatePlayback.Constant` (`capture.fps = 60`) и фиксированным шагом физики (`Time.fixedDeltaTime = 0.02f`), чтобы траектории прыжков, дверей и платформ были воспроизводимыми (проверяется в спайке `#62`).

### D-06. Захват интерфейса Unity Editor (Вариант А + резервный Вариант Б)
- **Критическая находка спайка `#62` (Windows DX12):** `InternalEditorUtility.ReadScreenPixel` считывает композитный буфер рабочего стола ОС — если Unity Editor не в фокусе (`!isApplicationActive`), захватываются чужие окна ОС (непригодно для фонового рендера и несёт риск утечки экрана), а `SceneView.camera.Render()` в `RenderTexture` не рисует `SceneView.duringSceneGui` `Handles`.
- **Вариант А (подтверждён для диагностических сцен `Graph` / `Walkability` / `Clearance`):** 100% offscreen `1920×1080` MSAA 4× рендер (`EditorViewCaptureUtility.CaptureSceneWithDebugOverlay`) через ортографическую камеру в `RenderTexture` + прямой `GL` оверлей (`Hidden/Internal-Colored`) поверх **реальных** запечённых данных `NavigationSurface2D.BakedAsset` (`DirectedSurfaceSpan`, `SurfaceGraph`, нормали, `WalkableSubspan`, `NavigationLink2D`, `NavigationObstacle2D`) в палитре `SurfaceDebugPalette`. Работает в фоне без фокуса и без риска утечки окон ОС (`source: "unity-editor-capture"`).
- **Ограничение для IMGUI-окна `Navigation2DWindow` (`docs/media/editor.png`):** в Unity 6 нет публичного offscreen-API для IMGUI `EditorWindow`. Метод `CaptureNavigation2DWindow` обязан держать жёсткий guard `if (!InternalEditorUtility.isApplicationActive) throw InvalidOperationException(...)` и запускаться либо в интерактивном foreground-режиме (`Tools → Media Production`), либо заменяться **Вариантом Б**.
- **Вариант Б (резервный, обязателен в CLI):** `npm run media -- import --run <runId> --demo <id> --file <path>` — валидирует файл через `ffprobe`, копирует в `work/<runId>/captures/` с `source: "manual-import"` и привязкой к `RunManifest`. Запрещено дорисовывать фейковый Inspector/UI поверх Game View.

### D-07. Сериализация JSON на границе Unity ↔ Node
- Все схемы на границе Unity ↔ Node (`CaptureDemoConfig`, `CaptureEventsSidecar`, `CaptureResult`) обязаны быть **100% совместимы с `UnityEngine.JsonUtility`**:
  - только плоские типизированные поля, списки/массивы (`T[]`) и вложенные `[Serializable]` структуры;
  - запрещены произвольные `Dictionary<string, object>`, полиморфные union-объекты без плоской схемы и вложенные массивы массивов (`[][]`);
  - в `MediaProduction/` все входные и выходные JSON валидируются на этапе выполнения по JSON Schema Draft 2020-12 (Ajv/Zod) с обязательной проверкой `schemaVersion === 1`.

### D-08. Озвучка, ретеншн данных, защита `24 MiB` и публикация README
- **Озвучка v1:** `--voice none` по умолчанию; аудиодорожка отсутствует в `NavMesh2D_LinkedIn_EN_Silent.mp4`. Опциональный TTS (P5) нормализуется к `-16 LUFS / -1 dBTP` и при недоступности ключа возвращает ошибку (`exit code 4`), не подменяя тихо режим.
- **Хранение и `.gitignore`:** `NavMesh2D/Recordings/` и `MediaProduction/{node_modules,work,output,media.local.json,.remotion,remotion/public/_staging}` игнорируются Git (подтверждено в `.gitignore`, `#60`). В Git попадают только код, конфиги, lockfiles, схемы, документация и утверждённые README-медиа в `docs/media/` (бюджет `<= 20 MB` суммарно, один GIF `<= 4 MB`, `overview.gif <= 6 MB`).
- **Защита контекста `agy` (`project_rules.py`):** запрещено открывать видео/аудио и изображения `> 350 KB` через `read_file`; проверка медиа ведётся через `ffprobe` и лёгкие JPEG-превью (`<= 768 px`, `<= 250 KB`).
- **Публикация README:** `publish-readme` по умолчанию работает в `--dry-run`, обновляет только блок между `<!-- media-pipeline:start -->` и `<!-- media-pipeline:end -->`, никогда не выполняет `git commit`/`push` и не выставляет `humanApproval` автоматически.

### D-09. Жизненный цикл и политика ошибок
- Коды выхода Node CLI: `0` успех · `2` config/preflight/schema · `3` capture/expectation failure · `4` dependency/render/FFmpeg failure · `5` QA rejected · `6` required user input / `waiting_for_import`.
- Любая ошибка обязательного этапа останавливает `build`; частичные артефакты не маркируются `approved`. Изменение хэша любого входа или выхода автоматически сбрасывает `approval.status` обратно в `pending`.

---

## 3. Изоляция сборок в `NavMesh2D/Assets/MediaProduction/`

Весь Unity-код медиа-конвейера размещается **строго внутри dev-проекта `NavMesh2D/Assets/MediaProduction/`** — за пределами `NavMesh2D/Packages/com.platformnavigation2d/` и за пределами `NavMesh2D/Assets/Samples/PlatformNavigation2D/`.

```text
NavMesh2D/Assets/MediaProduction/
├── Runtime/
│   ├── PlatformNavigation2D.MediaProduction.Runtime.asmdef
│   └── ... (ShowcaseDirector, ShowcaseBindings, ShowcaseActionExecutor,
│            ShowcaseEventProbe, ShowcaseCameraRig, CaptureDto)
├── Editor/
│   ├── PlatformNavigation2D.MediaProduction.Editor.asmdef
│   └── ... (UnityRecorderBridge, MediaCaptureMenuWorker,
│            EditorViewCaptureUtility, MediaCaptureCliBootstrap)
├── Scenes/          # Изолированные capture-only fixtures (не трогать Golden_01..08!)
├── Settings/        # Пресеты Recorder / Capture bindings
└── Tests/           # Изолированные capture-тесты (autoReferenced: false, UNITY_INCLUDE_TESTS)
```

### Контракты `.asmdef`

| Сборка | `includePlatforms` | `autoReferenced` | `allowUnsafeCode` | Разрешённые `references` |
|---|---|---:|---:|---|
| **`PlatformNavigation2D.MediaProduction.Runtime`** | `[]` | `false` | `false` | `PlatformNavigation2D.Core`, `PlatformNavigation2D.Unity`, `PlatformNavigation2D.Samples` *(строго **без** `Unity.Recorder*` и **без** `UnityEditor`)* |
| **`PlatformNavigation2D.MediaProduction.Editor`** | `["Editor"]` | `false` | `false` | `PlatformNavigation2D.Core`, `PlatformNavigation2D.Unity`, `PlatformNavigation2D.Samples`, `PlatformNavigation2D.Editor`, `PlatformNavigation2D.MediaProduction.Runtime`, `Unity.Recorder`, `Unity.Recorder.Base`, `Unity.Recorder.Editor` |

**Инварианты изоляции:**
1. Ни одна сборка пакета (`Core`, `Unity`, `Editor`, `Tests.*`) и ни `PlatformNavigation2D.Samples` не имеют права ссылаться на `PlatformNavigation2D.MediaProduction.*`.
2. Capture-сцена и префабы не добавляются в `Samples~/InteractiveShowcase/` и не попадают в пользовательские сборки.
3. Все C#-файлы в `Assets/MediaProduction/` соблюдают `docs/architecture/CodingStandards.md` (UTF-8 без BOM, 3-строчная шапка, C# 9.0 block-scoped namespaces, чистый `Update`).

---

## 4. Контракты Schema v1 (единый контракт между `unity` и `media`)

Все пути внутри JSON-манифестов — относительные POSIX-пути (`/`), без `..` и без абсолютных дисков (валидатор CLI обязан блокировать path traversal). Все временные метки — ISO-8601 UTC (`YYYY-MM-DDTHH:MM:SSZ`).

### 4.1. `CaptureDemoConfig` (v1)

**Файл:** `MediaProduction/config/demos/<demoId>.json` (и job-копия для Unity).  
**Координация кадров:** `atFrame`, `afterFrame`, `beforeFrame` задаются в системе **`captureFrame` (`0 .. capture.frames - 1`) строго после `warmupFrames`**.

#### Белый список типизированных команд `actions[].type` (без reflection)

| `type` | Обязательные поля | Опциональные поля и семантика |
|---|---|---|
| `setDestination` | `actor` (binding id), `target` (binding id) **или** `hasPosition: true` + `posX`/`posY` | `disableNpcBrain` (bool, default `true`) — отключает `SampleNpcBrain2D` и вызывает `NavigationAgent2D.SetDestination(...)` |
| `setLinkEnabled` | `target` (binding id `NavigationLink2D`), `enabled` (bool) | Устанавливает `NavigationLink2D.LinkEnabled = enabled` |
| `setObstacleBlocking` | `target` (binding id `SampleDoorController2D` / `NavigationObstacle2D`), `blocking` (bool) | Предпочтительно вызывает `SampleDoorController2D.SetClosed(blocking)`; fallback — `NavigationObstacle2D.IsBlocking = blocking` |
| `setCameraPose` | `cameraMode` (`"fixed" \| "follow" \| "fullArena"`), `posX`, `posY`, `orthographicSize` | `target` (binding id камеры, default `"main-camera"`), `smooth` (bool, default `false`). В режиме `"fixed"` отключает `SampleShowcaseCamera2D` |
| `setNpcMode` | `actor` (binding id `SampleNpcBrain2D` или `"*"` для всех), `npcMode` (`"Patrol" \| "ChasePlayer" \| "MoveToBeacon"`) | Включает `SampleNpcBrain2D` и переключает `Mode` |
| `setPathVisualizerVisible` | `visible` (bool) | `target` (binding id `SampleRuntimePathVisualizer2D`, default `"path-visualizer"`). Устанавливает `IsVisible` |
| `snapMovingPlatform` | `target` (binding id `SampleMovingPlatform2D`), `dock` (`"dockA" \| "dockB"`) | Опционально `moveSpeed > 0`, `dockDwellSeconds >= 0` → `Configure(...)` / `SnapToDock(dock == "dockA")` |
| `captureEditorView` | `editorTarget` (`"sceneView" \| "navigation2DWindow" \| "combined"`), `screenshotId` | `debugDisplayMode` (`"Geometry" \| "Walkability" \| "Clearance" \| "Graph" \| "Links" \| "Runtime"`), `agentType` (имя ассета), `windowTab` (`0..3`), `width`, `height` |

#### Пример `CaptureDemoConfig` (100% `JsonUtility`-совместимый)

```json
{
  "schemaVersion": 1,
  "id": "crawler",
  "sceneAsset": "Assets/MediaProduction/Scenes/CrawlerCapture.unity",
  "source": "unity-gameview",
  "seed": 42,
  "capture": {
    "width": 1920,
    "height": 1080,
    "fps": 60,
    "frames": 600,
    "warmupFrames": 120,
    "audio": false,
    "format": "mp4"
  },
  "camera": {
    "binding": "main-camera",
    "mode": "fixed",
    "posX": 7.5,
    "posY": 2.2,
    "orthographicSize": 4.8,
    "disableSampleCamera": true
  },
  "actions": [
    {
      "atFrame": 0,
      "type": "setPathVisualizerVisible",
      "target": "path-visualizer",
      "visible": true
    },
    {
      "atFrame": 0,
      "type": "setDestination",
      "actor": "crawler",
      "target": "ceiling-goal",
      "disableNpcBrain": true
    },
    {
      "atFrame": 320,
      "type": "setDestination",
      "actor": "crawler",
      "target": "return-goal",
      "disableNpcBrain": true
    }
  ],
  "expectations": [
    {
      "id": "crawler-wall",
      "event": "wall-contact",
      "actor": "crawler",
      "afterFrame": 0,
      "beforeFrame": 300,
      "required": true
    },
    {
      "id": "crawler-ceiling",
      "event": "ceiling-contact",
      "actor": "crawler",
      "afterFrame": 0,
      "beforeFrame": 500,
      "required": true
    }
  ],
  "screenshots": [
    {
      "id": "crawler-ceiling",
      "event": "ceiling-contact",
      "atFrame": -1,
      "offsetFrames": 12,
      "filename": "screenshots/crawler-ceiling.png"
    }
  ]
}
```

> **Стандартные типы событий `expectations[].event` / `CaptureEventsSidecar`:** `path-calculated`, `traversal-started`, `traversal-finished`, `path-invalidated`, `destination-reached`, `floor-contact`, `wall-contact`, `ceiling-contact`, `platform-docked`, `platform-undocked`, `obstacle-toggled`, `link-toggled`, `editor-view-captured`.

### 4.2. `CaptureEventsSidecar` (v1)

**Файл:** `MediaProduction/work/<runId>/events/<demoId>.events.json` (пишется Unity Capture Layer, читается Timeline Compiler).

```json
{
  "schemaVersion": 1,
  "runId": "launch-001",
  "demoId": "crawler",
  "sceneAsset": "Assets/MediaProduction/Scenes/CrawlerCapture.unity",
  "fps": 60,
  "warmupFrames": 120,
  "recordedFrames": 600,
  "events": [
    {
      "seq": 1,
      "event": "path-calculated",
      "captureFrame": 1,
      "simulationTime": 0.0167,
      "actor": "crawler",
      "posX": 4.20,
      "posY": -2.10,
      "normalX": 0.0,
      "normalY": 1.0,
      "status": "Complete",
      "detail": "waypoints=14"
    },
    {
      "seq": 2,
      "event": "wall-contact",
      "captureFrame": 118,
      "simulationTime": 1.9667,
      "actor": "crawler",
      "posX": 8.95,
      "posY": 0.45,
      "normalX": -1.0,
      "normalY": 0.0,
      "status": "Wall",
      "detail": "angle=90.0"
    },
    {
      "seq": 3,
      "event": "ceiling-contact",
      "captureFrame": 246,
      "simulationTime": 4.1000,
      "actor": "crawler",
      "posX": 7.40,
      "posY": 3.85,
      "normalX": 0.0,
      "normalY": -1.0,
      "status": "Ceiling",
      "detail": "angle=180.0"
    }
  ]
}
```

### 4.3. `CaptureResult` (v1)

**Файл:** `MediaProduction/work/<runId>/results/<demoId>.result.json` (атомарная запись `.tmp` → rename строго после завершения Recorder и закрытия выходного файла).

```json
{
  "schemaVersion": 1,
  "runId": "launch-001",
  "demoId": "crawler",
  "status": "pass",
  "source": "unity-gameview",
  "startedAtUtc": "2026-12-20T10:00:00Z",
  "finishedAtUtc": "2026-12-20T10:00:14Z",
  "unityVersion": "6000.3.10f1",
  "recorderVersion": "5.1.8",
  "sceneAsset": "Assets/MediaProduction/Scenes/CrawlerCapture.unity",
  "gitCommit": "09303de0f759643f3d587de8bd9d41b7b6310232",
  "outputPath": "captures/crawler.mp4",
  "eventsPath": "events/crawler.events.json",
  "width": 1920,
  "height": 1080,
  "fps": 60,
  "warmupFrames": 120,
  "recordedFrames": 600,
  "consoleErrorsCount": 0,
  "screenshots": [
    {
      "id": "crawler-ceiling",
      "path": "screenshots/crawler-ceiling.png",
      "captureFrame": 258,
      "width": 1920,
      "height": 1080
    }
  ],
  "expectations": [
    { "id": "crawler-wall", "event": "wall-contact", "passed": true, "actualFrame": 118, "message": "" },
    { "id": "crawler-ceiling", "event": "ceiling-contact", "passed": true, "actualFrame": 246, "message": "" }
  ],
  "errorMessage": ""
}
```

> **Инвариант `status`:** `"pass"` допускается **только** если `consoleErrorsCount == 0`, выходной файл существует и непустой, `recordedFrames == capture.frames` (для видео), и все `expectations` с `required: true` имеют `passed: true`. Иначе `status` = `"failed"` или `"cancelled"` с заполненным `errorMessage`.

### 4.4. `StoryboardConfig` (v1)

**Файл:** `MediaProduction/config/storyboards/launch.en.json`.

```json
{
  "schemaVersion": 1,
  "id": "launch.en",
  "language": "en-US",
  "fps": 30,
  "width": 1920,
  "height": 1080,
  "voiceModeDefault": "none",
  "segments": [
    {
      "id": "crawler",
      "demoId": "crawler",
      "sourceRange": {
        "startEvent": "wall-contact",
        "offsetFrames": -30,
        "durationSeconds": 7.0
      },
      "timelineFrames": 210,
      "title": "Floor · Wall · Ceiling",
      "narrationId": "crawler",
      "evidenceIds": ["crawler-contact-proof"],
      "layout": "full-bleed",
      "captionPosition": "bottom",
      "speed": 1.0,
      "speedLabel": "",
      "holdEndFrames": 0
    }
  ]
}
```

- Разрешённые значения `layout`: `"full-bleed" | "editor-inset" | "split-screen" | "benchmark-card" | "outro-card"`.
- Если `speed != 1.0`, обязательно непустое `speedLabel` (например `"Time-lapse"` для Editor Bake).
- Выход `sourceRange` за пределы реального клипа завершается ошибкой Timeline Compiler (без молчаливого растягивания скорости).

### 4.5. `EvidenceManifest` (v1)

**Файл:** `MediaProduction/config/evidence/v0.1.0.json` (копируется и сверяется в каждый `runId`).

```json
{
  "schemaVersion": 1,
  "generatedAtUtc": "2026-12-20T09:30:00Z",
  "claims": [
    {
      "id": "bench-1000-agents",
      "category": "benchmark",
      "headline": "1,000 agents — 0.73 ms/frame (p50)",
      "sourceReportPath": "Benchmarks/results/M5_Scaling_2026-12-16.md",
      "sourceCommit": "4c0b5f6",
      "packageVersion": "0.1.0",
      "unityVersion": "6000.3.10f1",
      "environment": "Windows Editor / Mono · Intel Core i7-14700KF",
      "scenario": "Steady-state KinematicSurfaceAdapter2D (no Rigidbody2D), 90 warmup / 180 measured frames",
      "metrics": [
        { "key": "agents_1000_p50_ms", "label": "1,000 agents p50", "value": 0.7329, "unit": "ms/frame", "qualifier": "steady-state" },
        { "key": "agents_1000_p95_ms", "label": "1,000 agents p95", "value": 0.8405, "unit": "ms/frame", "qualifier": "steady-state" },
        { "key": "agents_1000_gc_bytes", "label": "GC Alloc", "value": 0, "unit": "B/frame", "qualifier": "steady-state" },
        { "key": "burst_500_scheduled_peak_ms", "label": "500-req burst Scheduled peak", "value": 1.1693, "unit": "ms", "qualifier": "vs 14.8668 ms Immediate (12.71x)" }
      ],
      "verificationStatus": "verified"
    },
    {
      "id": "qa-automated-tests",
      "category": "tests",
      "headline": "134 automated EditMode + PlayMode tests passing",
      "sourceReportPath": "docs/qa/Showcase_FPS_Drops_Investigation.md",
      "sourceCommit": "e1d4a4b",
      "packageVersion": "0.1.0",
      "unityVersion": "6000.3.10f1",
      "environment": "Unity 6 Test Runner (WindowsEditor, Mono)",
      "scenario": "109 EditMode + 25 PlayMode, 0 console errors/warnings",
      "metrics": [
        { "key": "tests_total", "label": "Total passing", "value": 134, "unit": "tests", "qualifier": "109 EditMode + 25 PlayMode" }
      ],
      "verificationStatus": "verified"
    }
  ]
}
```

> **Инвариант `BenchmarkCard`:** Remotion рендерит числовые значения только при `verificationStatus === "verified"`; при `stale` или `unverified` цифры исключаются и выставляется предупреждение в QA-отчёте.

### 4.6. `RunManifest` (v1)

**Файл:** `MediaProduction/work/<runId>/run-manifest.json` (атомарная запись после каждого этапа).

```json
{
  "schemaVersion": 1,
  "runId": "launch-001",
  "createdAtUtc": "2026-12-20T10:00:00Z",
  "updatedAtUtc": "2026-12-20T10:05:12Z",
  "status": "qa_pending",
  "project": {
    "gitCommit": "09303de0f759643f3d587de8bd9d41b7b6310232",
    "dirty": false,
    "packageVersion": "0.1.0",
    "unityVersion": "6000.3.10f1"
  },
  "toolchain": {
    "node": "20.17.0",
    "recorder": "5.1.8",
    "remotion": "4.0.550",
    "ffmpeg": "9.1",
    "ffprobe": "9.1"
  },
  "configHashes": {
    "storyboard": "<sha256>",
    "narration": "<sha256>",
    "evidence": "<sha256>"
  },
  "captures": [
    {
      "demoId": "crawler",
      "path": "captures/crawler.mp4",
      "sha256": "<sha256>",
      "source": "unity-gameview",
      "width": 1920,
      "height": 1080,
      "fps": 60,
      "frameCount": 600,
      "eventsPath": "events/crawler.events.json",
      "resultPath": "results/crawler.result.json",
      "status": "pass"
    }
  ],
  "evidencePath": "evidence/v0.1.0.json",
  "timelinePath": "timeline.resolved.json",
  "outputs": [
    {
      "id": "linkedin-silent",
      "kind": "mp4",
      "root": "output",
      "path": "NavMesh2D_LinkedIn_EN_Silent.mp4",
      "sha256": "<sha256>",
      "bytes": 18420190,
      "width": 1920,
      "height": 1080,
      "fps": 30,
      "frameCount": 1740,
      "durationSec": 58.0
    }
  ],
  "qa": {
    "status": "pending",
    "root": "output",
    "reportPath": "qa/report.json",
    "contactSheetPath": "qa/contact-sheet.png"
  },
  "approval": {
    "status": "pending",
    "reviewer": "",
    "approvedAtUtc": "",
    "outputsDigestSha256": ""
  }
}
```

- Разрешённые значения `RunManifest.status`: `"planned" | "capturing" | "captured" | "waiting_for_import" | "rendered" | "qa_failed" | "qa_pending" | "approved" | "interrupted" | "failed"`.
- **Запрет `..` во всех путях:** `captures[]`, `evidencePath`, `timelinePath` всегда относительны к `MediaProduction/work/<runId>/`; для `outputs[]` и `qa` используется явное поле `"root": "work" | "output"` + относительный путь внутри выбранного корня (`MediaProduction/output/<runId>/`), поэтому валидатор CLI безоговорочно отклоняет любые `..` и абсолютные пути в каждом поле `path`.

### 4.7. `ResolvedTimeline` (v1)

**Файлы:** `MediaProduction/work/<runId>/timeline.resolved.json` и `render-props.json` (вход для Remotion).

```json
{
  "schemaVersion": 1,
  "runId": "launch-001",
  "storyboardId": "launch.en",
  "fps": 30,
  "width": 1920,
  "height": 1080,
  "totalFrames": 1740,
  "voiceMode": "none",
  "segments": [
    {
      "id": "crawler",
      "demoId": "crawler",
      "startFrame": 570,
      "endFrame": 780,
      "sourcePath": "_staging/launch-001/crawler.mp4",
      "sourceKind": "video",
      "sourceFps": 60,
      "sourceInFrame": 88,
      "sourceOutFrame": 508,
      "speed": 1.0,
      "speedLabel": "",
      "holdEndFrames": 0,
      "title": "Floor · Wall · Ceiling",
      "layout": "full-bleed",
      "captionPosition": "bottom",
      "evidenceIds": []
    }
  ],
  "captions": [
    {
      "id": "crawler-1",
      "segmentId": "crawler",
      "startFrame": 576,
      "endFrame": 774,
      "startMs": 19200,
      "endMs": 25800,
      "text": "Navigation is not limited to the ground. Crawlers can follow walls and ceilings, too."
    }
  ],
  "audioTracks": [],
  "evidence": []
}
```

**Инварианты `ResolvedTimeline`:**
1. Интервалы сегментов полуоткрытые `[startFrame, endFrame)` и строго разбивают `[0, totalFrames)` без дыр и перекрытий (`segments[0].startFrame == 0`, `segments[i].endFrame == segments[i+1].startFrame`, `segments[last].endFrame == totalFrames`).
2. `sourceInFrame` и `sourceOutFrame` — целые кадры в `sourceFps` с обязательной проверкой `0 <= sourceInFrame < sourceOutFrame <= capture.frameCount`. Пересчёт `60 FPS → 30 FPS` выполняется явно в Timeline Compiler; VFR-клипы предварительно нормализуются в CFR.
3. Все `captions[]` строго упорядочены (`startFrame < endFrame`, без наложений) и синхронно экспортируются в `captions.en.srt`.

---

## 5. Подтверждённые результаты спайков этапа `P0` (`#60–#63`, `Gate PASS`)

Все технические спайки этапа `P0` выполнены и проверены на реальном оборудовании без изменения навигационного ядра и без изменения `com.platformnavigation2d/package.json`:

| Этап / Issue | Роль | Подтверждённые результаты и технические находки |
|---|---|---|
| **`#60` (`09303de`)** | `harness` | Установлен `FFmpeg 9.1` (`libx264`, `palettegen`/`paletteuse`) + `FFprobe 9.1`, создана роль `media`, обновлены `.gitignore` и защита `24 MiB` (`project_rules.py`) против `read_file` на видео/аудио и тяжёлых изображениях (`> 350 КБ`). |
| **`#61` (`5a3eb91` + lockfile)** | `architect` | ТЗ перенесено в `docs/media-pipeline/`, закреплён `com.unity.recorder@5.1.8` в dev `NavMesh2D/Packages/manifest.json` и `packages-lock.json`, утверждены аудит репозитория, `Evidence Policy` (`M5_Scaling` + `134` теста) и контракты Schema v1. |
| **`#62` (`dc026b0`, `Done`)** | `unity` | Созданы изолированные `.asmdef` в `Assets/MediaProduction/{Runtime,Editor}/`. **Game View Smoke:** `RecorderController` (`MovieRecorderSettings` + `GameViewInputSettings`, `CoreEncoderSettings` MP4 High, `CaptureAudio=false`, `FrameRatePlayback.Constant`, `60 FPS`, `0..119`) через `SessionState` + `EnteredPlayMode` записал реальный `1920×1080` `h264`/`yuv420p` CFR `60/1` клип (`120` read frames, `1.999983s`, `1.38 MiB`, без аудио). **Вариант А:** подтверждён 100% offscreen `1920×1080` `RenderTexture` + `GL` (`Graph`: `52` спана / `68` рёбер / `5` линков; `Walkability`: `52` спана) и foreground-guard (`InternalEditorUtility.isApplicationActive`) для `Navigation2DWindow`. **Обмен и HUD:** зафиксированы выход сырых записей в `NavMesh2D/Recordings/<runId>/` → `MediaProduction/work/<runId>/` и отключение `SampleShowcaseHud` на крупных планах (`WallCeilingCrawler`). **Регрессия:** `134/134` тестов Unity PASS (`109` EditMode + `25` PlayMode), `0` console errors/warnings, `verify_package.py` PASS. |
| **`#63` (`7e9015b` + sync)** | `media` | Инициализирован `MediaProduction/` (`Node v20.17.0`, pinned `Remotion 4.0.550`, `Ajv 8.20.0`, локальные OFL `Inter` + `JetBrains Mono`), `8` JSON-схем v1 синхронизированы с `Decisions.md` §4, `14/14` unit-тестов (`vitest`), `npm run media -- doctor` PASS (`7/7` checks). **Remotion + FFmpeg 9.1 Smoke:** `P0Smoke16x9` (`1920×1080`, `30 FPS`, `90` кадров) → silent delivery MP4 (`h264`, `yuv420p`, TV-range BT.709, `30 FPS` CFR, `hasAudio=false`), two-pass GIF (`800×450`, `15 FPS`, `palettegen=stats_mode=diff` + `paletteuse=dither=sierra2_4a`), exact-frame PNG и контакт-лист (`108 КБ` JPEG). **Находки FFmpeg 9.1:** устаревший `-vsync 0` удалён → обязательно использовать `-fps_mode vfr` для exact-frame extraction; явный `scale=out_range=tv:out_color_matrix=bt709,format=yuv420p` + `-pix_fmt yuv420p -color_range tv` предотвращает выпуск `yuvj420p`. |

**Статус ворот `P0 → P1`:** все риски `P0` закрыты; команда готова к этапу **`P1` (Vertical Slice `crawler`)** на базе утверждённых контрактов Schema v1 и зафиксированных параметров `RecorderController` / `Remotion 4.0.550` / `FFmpeg 9.1`.
