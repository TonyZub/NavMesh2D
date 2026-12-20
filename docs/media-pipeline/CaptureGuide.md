# Platform Navigation 2D — Unity Capture Guide

**Назначение:** практическое руководство по воспроизводимой записи Game View клипов (`Unity Recorder`), программному захвату диагностических и Editor-кадров (Вариант А / Вариант Б), подготовке capture-сцен и восстановлению после сбоев.  
**Связанные документы:** [Decisions.md](Decisions.md), [Setup.md](Setup.md), [NavMesh2D_Automated_Media_Production_Plan.md](NavMesh2D_Automated_Media_Production_Plan.md)

---

## 1. Архитектура Unity Capture Layer и обмен файлами

Весь код захвата полностью изолирован внутри dev-проекта Unity и **никогда не попадает** в потребительский UPM-пакет `com.platformnavigation2d` и в `Samples~/InteractiveShowcase/`:

- **Unity-проект:** `NavMesh2D/` (Unity `6000.3.10f1`, URP 2D `17.3.0`, `com.unity.recorder@5.1.8`).
- **Сборки захвата (`NavMesh2D/Assets/MediaProduction/`):**
  - `Runtime/PlatformNavigation2D.MediaProduction.Runtime.asmdef` — `ShowcaseDirector`, `ShowcaseBindings`, `ShowcaseActionExecutor`, `ShowcaseEventProbe`, `ShowcaseCameraRig`, `JsonUtility`-DTO Schema v1 (`autoReferenced: false`, без `Unity.Recorder*` и `UnityEditor`).
  - `Editor/PlatformNavigation2D.MediaProduction.Editor.asmdef` — `UnityRecorderSmokeRunner`, `EditorViewCaptureUtility`, будущий `MediaCaptureMenuWorker` (`includePlatforms: ["Editor"]`, ссылки на `Unity.Recorder`, `Unity.Recorder.Base`, `Unity.Recorder.Editor`).
- **Сцены-фигуранты (`NavMesh2D/Assets/MediaProduction/Scenes/`):** изолированные копии или additive capture rigs. **Строго запрещено** изменять baked assets эталонных `Assets/Scenes/Golden/Golden_01..08` и витрины `InteractiveShowcase.unity` ради съёмки.

### Поток обмена сырыми записями между Unity и Node CLI

```text
Unity Editor (зона unity)                    Node/TS CLI (зона media)
NavMesh2D/Recordings/<runId>/          --->  MediaProduction/work/<runId>/       --->  MediaProduction/output/<runId>/
├── captures/<demoId>.mp4                    ├── captures/<demoId>.mp4                 ├── NavMesh2D_LinkedIn_EN_Silent.mp4
├── screenshots/<id>.png                     ├── events/<demoId>.events.json           ├── captions.en.srt
├── events/<demoId>.events.json              ├── results/<demoId>.result.json          ├── readme/{*.gif,*.png}
└── results/<demoId>.result.json             ├── timeline.resolved.json                └── qa/{report.json,contact-sheet.png}
                                             └── run-manifest.json
```

- `NavMesh2D/Recordings/<runId>/` игнорируется Git (`/NavMesh2D/[Rr]ecordings/` в `.gitignore`) и является точкой выдачи сырых захватов Unity без пересечения файловых зон ролей.
- Node CLI копирует/индексирует файлы из `NavMesh2D/Recordings/<runId>/` в `MediaProduction/work/<runId>/`, проверяет их через `ffprobe -count_frames` и записывает SHA-256 в `run-manifest.json`.

---

## 2. Подготовка capture-фиксаций, кадрирование и правила сцены

1. **Привязки (`ShowcaseBindings`):** все акторы, цели, двери, линки, платформы и камера привязываются сериализуемыми типизированными ссылками в инспекторе fixture (никаких `FindObjectOfType` в `Update` и захардкоженных путей иерархии).
2. **Обязательное отключение интерактивных компонентов во время съёмки (с восстановлением в `OnDisable`/cleanup):**
   - **`SampleShowcaseHud` (`ShowcaseHudCanvas`):** **обязательно скрывать на крупных планах и фокусных дублях** (выставить `Canvas.enabled = false` или выключить объект HUD), чтобы верхняя левая панель HUD не перекрывала остров **`WallCeilingCrawler` (`Block_CrawlerCeilingLoop`)**, линии маршрутов и субтитры Remotion, а горячие клавиши (`E`, `F`, `C`, `Tab`, `V`) не срабатывали случайно.
   - **`SampleNpcBrain2D`:** отключать (`enabled = false`) на акторах, которыми `ShowcaseDirector` управляет напрямую через `setDestination` (иначе `Update()` мозга перезапишет цель).
   - **`SampleShowcaseCamera2D`:** отключать при `camera.mode = "fixed"` / `setCameraPose`, чтобы `SmoothDamp` и колесо мыши не смещали кадр.
   - **`SampleTargetBeacon2D`:** отключать обработку кликов мыши, если сценарий не демонстрирует маяк напрямую.
3. **Safe-зоны под титры и субтитры (`1920×1080`):**
   - Отступы: `80 px` слева/справа, `60–90 px` сверху/снизу; нижняя полоса ~`160–200 px` зарезервирована под двухстрочные субтитры `42–48 px`.
   - Если ключевая механика (например нижняя дверь `Door_LowerGate`) проходит у нижней кромки — поднять кадрирование камеры или указать `"captionPosition": "top"` в `StoryboardConfig`.
4. **Прогрев и кадровые часы (`captureFrame`):**
   - Каждый дубль включает `warmupFrames` (обычно `60–120` кадров) до начала записи и `0.5–2.0 с` pre-roll/post-roll вокруг ключевого события.
   - Все `atFrame` в `actions[]` и `beforeFrame` в `expectations[]` отсчитываются в **`captureFrame` (`0 .. capture.frames - 1`) строго после `warmupFrames`**, а не по `Time.frameCount`.
   - Запись ведётся при `FrameRatePlayback.Constant`, `FrameRate = 60`, `CapFrameRate = true`, `Time.fixedDeltaTime = 0.02f` — для стабильной воспроизводимости физических прыжков и шаттла платформы.

---

## 3. Режимы запуска захвата Game View (Unity Recorder `5.1.8`)

### Обязательные параметры `MovieRecorderSettings` для URP 2D
- **Источник изображения:** строго **`GameViewInputSettings`** (`OutputWidth = 1920`, `OutputHeight = 1080`). Использовать `CameraInputSettings` (`ActiveCamera` / `TargetedCamera`) в URP 2D **нельзя** — `com.unity.recorder@5.1.1+` отклоняет их с ошибкой.
- **Кодек и звук:** `CoreEncoderSettings` (`Codec = MP4`, `EncodingQuality = High`), `CaptureAudio = false`, `CaptureAlpha = false`.
- **Lifecycle (подтверждено спайком `#62`):** `RecorderController.PrepareRecording()` и `StartRecording()` требуют активного Play Mode (`Application.isPlaying == true`). Запуск из Edit Mode выполняется через `SessionState` + `[InitializeOnLoad]` + `EditorApplication.playModeStateChanged(PlayModeStateChange.EnteredPlayMode)` и корректно переживает domain reload.

### Режим A — Локальный интерактивный Editor Worker (основной MVP)
1. Откройте `NavMesh2D/` в Unity `6000.3.10f1` и убедитесь, что вкладка **Game** открыта (достаточно docked-вкладки, ручной масштаб не требуется — `GameViewInputSettings` задаёт `1920×1080`).
2. **Проверка P0 smoke-захвата (уже доступно):**
   - Меню: **`Tools → Platform Navigation 2D → Media Production → Run P0 GameView Smoke Capture`** (`UnityRecorderSmokeRunner.RunDefaultSmokeCaptureMenu`).
   - Автоматически открывает `InteractiveShowcase.unity`, входит в Play Mode, записывает ровно `120` кадров `1920×1080@60` CFR MP4 (`h264`/`yuv420p`, без аудио), закрывает файл, выходит из Play Mode и возвращает исходную сцену.
3. **Запуск очереди сценариев (этап `P1+`):**
   - Node CLI готовит job-конфиг (`CaptureDemoConfig` v1) для `<runId>`, меню **`Tools → Platform Navigation 2D → Media Production → Run Capture Job`** исполняет сценарий через `ShowcaseDirector` и атомарно записывает `.mp4`, `<demoId>.events.json` и `<demoId>.result.json` в `NavMesh2D/Recordings/<runId>/`.
   - После успешного захвата пересборка видео/GIF/PNG в `MediaProduction/` **не требует повторного запуска Unity**.

### Режим B — Отдельный CLI-процесс Unity Editor (опционально после спайка P1/P2)
Допускается запуск отдельного процесса Unity Editor из `MediaProduction/` (`spawn` с `argv`, без shell-интерполяции):

```powershell
& "$env:UNITY_EDITOR_PATH" -projectPath "C:\Unity\Projects\NavMesh2D\NavMesh2D" -executeMethod "PlatformNavigation2D.MediaProduction.Editor.<EntryMethod>" -logFile "MediaProduction\work\<runId>\unity-capture.log"
```

**Жёсткие ограничения Режима B:**
- Проверять, что проект `NavMesh2D/` не открыт в другом экземпляре Unity Editor (не убивать существующий Editor автоматически).
- **Никогда не добавлять `-nographics`** (графический контекст обязателен для Game View и `RenderTexture`).
- Не передавать `-quit` до завершения асинхронной записи: выход из Editor выполняется только программно после `StopRecording()`, физического закрытия MP4 и атомарной записи `CaptureResult`.

---

## 4. Захват интерфейса редактора и диагностики (Вариант А и Вариант Б)

В обычной записи Game View нет окон Inspector, Toolbar и Scene View Handles. **Строго запрещено** рисовать поддельный UI редактора поверх Game View.

### Вариант А1 — 100% Offscreen диагностические кадры (`SceneView` + реальный Bake/Graph)
Реализован и проверен в `EditorViewCaptureUtility.CaptureSceneWithDebugOverlay(...)`:
- Рендерит активную сцену offscreen в `RenderTexture` `1920×1080` (MSAA 4×) и накладывает прямой `GL`-оверлей (`Hidden/Internal-Colored`) поверх **реальных** запечённых данных `NavigationSurface2D.BakedAsset` (`DirectedSurfaceSpan`, нормали, `WalkableSubspan`, `SurfaceGraph`, `NavigationLink2D`, `NavigationObstacle2D`) в палитре `SurfaceDebugPalette`.
- Поддерживаемые режимы: `Geometry`, `Walkability`, `Graph`, `Links`.
- **Главное преимущество:** не зависит от фокуса окна Unity на Windows DX12 и гарантированно не захватывает чужие окна рабочего стола (`source: "unity-editor-capture"`).

### Вариант А2 — Программный захват IMGUI-окна `Navigation2DWindow`
Реализован в `EditorViewCaptureUtility.CaptureNavigation2DWindow(outputPngPath, tabIndex)`:
- Использует публичный API `Navigation2DWindow.OpenWindow()`, `SelectedTab` (`0=Surfaces`, `1=AgentTypes`, `2=Diagnostics`, `3=DebugAndTelemetry`), `RefreshAllData()`.
- **Ограничение Windows DX12:** `InternalEditorUtility.ReadScreenPixel` читает буфер композитора ОС. В коде стоит обязательная защита `if (!InternalEditorUtility.isApplicationActive) throw InvalidOperationException(...)`, чтобы при фоновом запуске никогда не утечь чужие окна.
- Перед запуском в foreground: закрепите чистый layout Unity Editor, отключите всплывающие уведомления ОС и убедитесь, что в кадре нет личных путей/секретов.

### Вариант Б — Ручной захват Editor-клипа/скриншота и `media import` (резерв)
Если нужен видеоклип реального рабочего процесса в окне `Navigation 2D` (например, нажатие кнопки **Bake**) или foreground-захват невозможен:
1. Снимите клип/PNG (`1920×1080`, без звука, без личных уведомлений и посторонних окон) через OBS или системный захват.
2. Импортируйте в текущий прогон через CLI:

```powershell
Set-Location MediaProduction
npm run media -- import --run launch-001 --demo editor-bake --file "D:\captures\editor-bake.mp4"
```

CLI проверит файл через `ffprobe`, скопирует его в `MediaProduction/work/launch-001/captures/`, запишет `source: "manual-import"` в `run-manifest.json` и снимет статус `waiting_for_import` (код `6`).

---

## 5. Быстрая верификация захвата (без утечки 24 MiB)

После завершения записи проверьте сырой файл через `ffprobe` и декодирование `ffmpeg`:

```powershell
# Проверка кодека, разрешения, yuv420p, CFR 60/1, отсутствия аудио и точного числа кадров
ffprobe -v error -show_format -show_streams -count_frames -of json "NavMesh2D\Recordings\launch-001\captures\crawler.mp4"

# Проверка полного декодирования без ошибок потока
ffmpeg -v error -xerror -i "NavMesh2D\Recordings\launch-001\captures\crawler.mp4" -f null -

# Безопасное JPEG-превью (<= 768 px, <= 250 КБ) для визуального просмотра
ffmpeg -hide_banner -y -i "NavMesh2D\Recordings\launch-001\captures\crawler.mp4" -vf "select=eq(n\,10)+eq(n\,110),scale=768:-2,tile=2x1" -fps_mode vfr -frames:v 1 -q:v 6 "sandbox\unity\preview.jpg"
```

---

## 6. Восстановление после сбоев и устранение неполадок

| Проблема | Диагностика | Как исправить |
|---|---|---|
| `RecorderController.StartRecording()` возвращает `false` или падает | Запуск вне Play Mode, неверный input (`CameraInputSettings` в URP 2D) или недоступен путь вывода | Запускать только в `PlayModeStateChange.EnteredPlayMode`, использовать `GameViewInputSettings`, убедиться, что директория `NavMesh2D/Recordings/<runId>/` доступна на запись |
| `CaptureNavigation2DWindow` бросает `InvalidOperationException` | Unity Editor не является активным окном ОС (`!isApplicationActive`) | Выведите Unity Editor на передний план перед вызовом или используйте `CaptureSceneWithDebugOverlay` (Вариант А1) / `npm run media -- import` (Вариант Б) |
| Верхняя левая панель HUD перекрывает `WallCeilingCrawler` на крупном плане | Не отключён `SampleShowcaseHud` (`ShowcaseHudCanvas`) | Убедитесь, что `ShowcaseDirector` скрывает `ShowcaseHudCanvas` для крупных планов и фокусных дублей |
| Провал `expectations` (`wall-contact` / `ceiling-contact` / `destination-reached`) | `SampleNpcBrain2D` перезаписал цель, не хватило `warmupFrames`, или `beforeFrame` слишком мал | Проверьте `events/<demoId>.events.json`, убедитесь в `disableNpcBrain: true`, скорректируйте кадры в `CaptureDemoConfig` и переснимите только этот demo (`--demo <id>`) |
| `SessionState` «завис» после Ctrl+C / падения домена | Предыдущая сессия прервалась до `EnteredEditMode` | Выйдите из Play Mode в Unity, проверьте отсутствие ошибок компиляции в Console (`read_console`), запустите job заново; сырые файлы не удаляются автоматически при `interrupted` |
| `build` завершился с кодом выхода `6` (`waiting_for_import`) | В `run-manifest.json` отсутствует обязательный `editor-bake` клип/PNG | Выполните `npm run media -- import --run <runId> --demo editor-bake --file "<path>"` и продолжите сборку с `--resume` |
| Расхождение между клипами после смены коммита | `run-manifest.json` фиксирует `gitCommit` и хэши конфигов | Переснимите изменённые demo новым `runId` (или `--force`); старые `approval` сбрасываются автоматически |
