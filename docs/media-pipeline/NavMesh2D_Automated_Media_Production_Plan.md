# NavMesh2D — Automated Media Production Pipeline
## Техническое задание и план реализации для Codex / Claude Code

**Документ:** v1.0 · 20 декабря 2026  
**Проект:** [TonyZub/NavMesh2D](https://github.com/TonyZub/NavMesh2D) (Platform Navigation 2D)  
**Целевая версия проекта:** v0.1.0, Unity 6000.3.10f1 по публичному README  
**Основная платформа разработки:** Windows, локальная рабочая станция с GPU и установленным Unity Editor.  
**Статус:** проектирование нового вспомогательного инструментария, а не описание уже реализованного production pipeline.

> **Для агента:** сначала прочитай этот документ, затем актуальные AGENTS.md, CLAUDE.md, README.md, CHANGELOG.md, package.json, ProjectVersion.txt, руководство Interactive Showcase и правила архитектуры в локальном репозитории. Код и фактическое поведение проекта имеют приоритет над предположениями этого документа. Не переписывай навигационное ядро ради видео. Не начинай все этапы одновременно. Не публикуй ролики и не пушь изменения без разрешения владельца.

---

## 1. Цель и границы продукта

Создать воспроизводимый локальный конвейер, который автоматически показывает реальные возможности NavMesh2D, захватывает демонстрационные сцены и собирает из них готовые материалы для GitHub и LinkedIn.

Первый практический результат:

- Англоязычный ролик длиной около 58 секунд, с читаемыми встроенными субтитрами, без исходного звука Unity; опционально с синтезированной речью.
- 1 обзорный GIF и 4–6 тематических GIF из реальных захватов.
- 5–7 PNG: сложная геометрия, профили агентов, wall/ceiling traversal, динамические поверхности, инструменты редактора, а при наличии подходящего кадра — benchmark.
- Машиночитаемые метаданные исходников, проверок, версий, сценария и доказательной базы технических утверждений.
- Контактный лист кадров для визуального просмотра и отчет QA перед публикацией.

В перспективе одной командой обновлять демонстрационные материалы после релизов и переиспользовать конвейер для других Unity-проектов.

**Не цели v1:** генерация вымышленных игровых кадров, создание рекламного 3D-трейлера, автоматический постинг в LinkedIn, обязательная интеграция с облачным TTS, замена OBS для всех Editor-видеозахватов, полная автоматизация визуального суждения, переписывание gameplay/navigation API, поддержка всех ОС и движков на первом этапе.

### Приоритеты

| Приоритет | Требование |
|---|---|
| P0 | Достоверная съемка; автоматизированный Game View; импорт вручную снятых Editor-кадров; видео без голоса; субтитры; GIF/PNG; валидатор; сохранение результатов |
| P1 | Автоматизация Editor-вставок и PNG, озвучка, повторный рендер без запуска Unity, отдельные композиции для разных форматов |
| P2 | Графическая панель управления, переносимость на другие проекты, расширенная CI-автоматизация, дополнительные языки |

## 2. Что известно о текущем NavMesh2D

Проверено по публичному [README](https://github.com/TonyZub/NavMesh2D) на дату документа. Это исходные сведения автора проекта, не результаты независимого запуска Unity.

- Вложенный Unity-проект находится в `NavMesh2D/`, embedded package — `NavMesh2D/Packages/com.platformnavigation2d/`.
- Рабочая копия интерактивной демонстрации — `NavMesh2D/Assets/Samples/PlatformNavigation2D/`, экспортируемый sample — `Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/` внутри Unity-проекта.
- Демо-сцена называется `InteractiveShowcase.unity`. Точный asset path и доступные методы нужно извлечь из локальной копии.
- Имеются четыре архетипа: Ground Walker, Agile Jumper, Heavy Brute, Wall/Ceiling Crawler.
- Есть вручную определенные переходы, переключаемый прыжковый мост, дверь, перемещающаяся платформа и визуализация пути.
- Редактор содержит отдельное окно Navigation 2D и режимы визуальной диагностики геометрии, доступности, зазоров, графа, переходов и runtime.
- В репозитории есть Golden scenes, архитектурная документация, тесты и Benchmarks.

### Карта доказательств для ролика

| Утверждение | Что показать | Источник истины |
|---|---|---|
| Collider-based navigation | Bake сложного PolygonCollider2D, контур и пригодные участки | существующий bake workflow, Golden scenes |
| Different agent profiles | Маленький агент проходит тоннель, крупный выбирает обход | Interactive Showcase, реальные маршруты |
| Wall and ceiling traversal | Краулер непрерывно проходит пол, стену и потолок | фактический path/transform |
| Jump/drop traversal | Явно настроенный link и выполненный прыжок/падение | NavigationLink2D, sample adapter |
| Dynamic navigation | Дверь блокирует маршрут; платформа состыковывается с поверхностью | callbacks/telemetry, реальный путь |
| 1000-agent scaling | Отдельная нагрузочная сцена или достоверная запись benchmark | raw benchmark report и метаданные запуска |

Не утверждать автоматическую генерацию всех прыжковых links, поддержку любого произвольного Collider2D, любой физики или превосходство над штатным NavMesh без сравнительного теста.

README на момент проверки приводит 0.7329 ms p50, 0.8405 ms p95, 0 B GC/frame для steady-state обновления 1000 агентов. Среда: Unity 6000.3.10f1 Windows Editor, Mono, i7-14700KF; 90 кадров warm-up, 180 измеренных кадров; агенты с KinematicSurfaceAdapter2D без Rigidbody2D. Заявлено 120 пройденных EditMode/PlayMode тестов. Все эти сведения перед публикацией должны быть сверены с отчетом именно той версии, которая демонстрируется. Не выдавать стоимость обновления навигации за полный frame time и не подменять результаты замерами во время записи видео.

## 3. Архитектура конвейера

~~~mermaid
flowchart TD
  A[Storyboard and capture configuration] --> B[Node CLI: doctor, validate, plan]
  B --> C[Unity capture: Showcase Director]
  B --> D[Editor capture: user-assisted or automated]
  C --> E[Raw clips, PNG, event markers]
  D --> E
  E --> F[FFprobe and capture manifest]
  F --> G[Timeline compiler]
  H[Narration and optional TTS] --> G
  I[Verified benchmark evidence] --> G
  G --> J[Remotion composition]
  J --> K[FFmpeg export and verification]
  F --> K
  K --> L[MP4, SRT, GIF, PNG, README snippet]
  L --> M[Visual QA and human approval]
~~~

### 3.1 Разделение ответственности

1. **Unity Capture Layer:** управление сценой, объектами, камерой, целями агентов, динамическими событиями, запись в Play Mode через Unity Recorder, экспорт события/кадра.
2. **Editor Capture Layer:** захват реального интерфейса редактора отдельно от симуляции. На первом этапе допускает дежурный ручной клип или отдельный PNG с заданным framing.
3. **Media Orchestrator (Node/TypeScript):** управление задачами, путями, конфигурациями, запуск процессов, валидация и отчеты. Единый entry point для Codex и Claude.
4. **Timeline Compiler:** преобразование сценария и реальных event markers/длительностей в timeline с целочисленными номерами кадров. Не зависит от Unity.
5. **Remotion:** отрисовка видеофрагментов, титров, подписи, субтитры, графики, контролируемые crop/zoom, аудио. Данные передаются через props/JSON, а не хардкодятся в композициях.
6. **FFmpeg / FFprobe:** проверка/нормализация форматов, экспорт MP4, GIF из отдельных демонстраций, PNG/contact sheet, технический QA.
7. **Voice Provider:** опциональное преобразование текста в речь; независим от capture.
8. **Evidence & QA:** связь технических утверждений с исходниками, event markers, benchmark reports, отчеты о визуальной проверке.

### 3.2 Принципы

- Захваты только реального исполнения. Нельзя имитировать маршруты перемещением спрайтов или подменять цифры телеметрии.
- Использовать существующие публичные API библиотеки. Showcase instrumentation не должна быть частью core, runtime зависимостей UPM или экспортируемого sample без явного решения владельца.
- Независимость capture от монтажа: повторный монтаж не требует повторного запуска Unity.
- Принцип reproducible, not necessarily bitwise deterministic: фиксировать входные параметры, версии и события; не обещать одинаковые бинарные файлы на разных GPU/ОС.
- Ошибка любого обязательного этапа останавливает build; частичные результаты не маркируются approved.
- Один новый run = отдельная директория и manifest; исходники сохранены до ручной чистки.

## 4. Инструменты и предварительная проверка

| Система | Требование |
|---|---|
| Unity | 6000.3.10f1 или фактический ProjectVersion.txt; лицензия, рабочий GPU |
| Unity Recorder | `com.unity.recorder`, совместимая версия, pin в dev project manifest/lock; только tooling |
| Node.js | поддерживаемый LTS, зафиксированный в .node-version; npm lockfile |
| Remotion | согласованные exact versions пакетов и совместимый Chromium; проверить лицензию перед выбором версии |
| FFmpeg/FFprobe | конкретная версия в toolchain manifest, наличие H.264 encoder и palettegen/paletteuse |
| TTS | optional: ElevenLabs API или локальный/лицензированный провайдер; английский нейтральный голос |
| Fonts | локальные файлы шрифтов с разрешением на использование; не загружать CDN при рендере |

Перед началом проверить Unity Recorder API именно установленной версии. Не добавлять Recorder в зависимости `com.platformnavigation2d/package.json`. Провести smoke-test: вход в Play Mode, Recorder стартует, 2 секунды записи, корректный выход/закрытие файла, FFprobe подтверждает кадры.

Remotion лицензируется отдельно; проверить применимость к индивидуальному open-source проекту и будущему коммерческому использованию. Не считать лицензию MIT для NavMesh2D автоматически распространяющейся на инструменты и их зависимости.

Конфигурация локального окружения: `media.local.json` (gitignored) или переменные `UNITY_EDITOR_PATH`, `FFMPEG_PATH`, `FFPROBE_PATH`. Ключ TTS — только env/secret store; не писать в JSON, Unity assets, лог или README.

## 5. Структура репозитория

Предлагаемые новые пути; существующая структура сохраняется.

~~~text
NavMesh2D/                         # Git root
├── AGENTS.md                      # существующий
├── CLAUDE.md                      # существующий
├── README.md
├── Benchmarks/                    # существующие доказательства
├── docs/
│   ├── media/
│   │   ├── overview.gif
│   │   ├── geometry.png
│   │   ├── profiles.gif
│   │   ├── crawler.gif
│   │   ├── traversal.gif
│   │   ├── dynamic.gif
│   │   ├── editor.png
│   │   └── benchmark.png
│   └── media-pipeline/
│       ├── NavMesh2D_Automated_Media_Production_Plan.md
│       ├── Setup.md
│       ├── CaptureGuide.md
│       └── Decisions.md
├── NavMesh2D/                     # Unity project
│   ├── Assets/
│   │   └── MediaProduction/
│   │       ├── Runtime/           # Director + demo-specific adapters
│   │       ├── Editor/            # Recorder bridge, menu, capture bootstrap
│   │       ├── Scenes/            # capture-only fixtures
│   │       ├── Settings/
│   │       └── Tests/
│   └── Packages/                  # Recorder только в dev project
└── MediaProduction/
    ├── package.json
    ├── package-lock.json
    ├── config/
    │   ├── pipeline.json
    │   ├── demos/
    │   ├── storyboards/launch.en.json
    │   ├── narration/launch.en.json
    │   └── schemas/
    ├── src/
    │   ├── cli.ts
    │   ├── stages/
    │   ├── unity/
    │   ├── manifest/
    │   ├── timeline/
    │   ├── ffmpeg/
    │   ├── tts/
    │   └── qa/
    ├── remotion/
    │   ├── src/
    │   └── public/                 # static assets, generated staging excluded
    ├── tests/
    ├── fixtures/                  # small synthetic test clips, not publication
    ├── work/                      # ignored, per-run cache and raw recordings
    └── output/                    # ignored, approved delivery candidates
~~~

Для Runtime/Editor capture assemblies отдельные asmdef, Editor-only reference на Recorder. Capture fixtures не должны попадать в пользовательский build и образец UPM. Для безопасного bake использовать копию scene/prefab или специально выделенную fixture, не менять baked assets Golden scenes. Определить и проверить sync между dev sample и Samples~.

Хранить в Git код, конфиги, lockfiles, схему, небольшие утвержденные README-медиа и инструкции. Игнорировать необработанное видео, аудио TTS, временные кадры, local config, Unity logs/Library, Chromium cache, node_modules и output. Не добавлять тяжелые медиа через Git LFS без отдельного решения (проверить, как отображается README).

## 6. CLI — контракт использования

Команды ниже являются целевым интерфейсом, а не уже существующим кодом. Рабочая директория — MediaProduction. Реализовать единый npm script `media`, вызывающий TypeScript runner; не требовать ручного редактирования исходников для смены клипов.

~~~bash
npm ci
npm run media -- doctor
npm run media -- plan --storyboard launch.en
npm run media -- capture --demo crawler --run launch-001
npm run media -- capture --all --run launch-001
npm run media -- import --run launch-001 --demo editor-bake --file "D:/captures/bake.mp4"
npm run media -- voice --run launch-001 --provider none
npm run media -- timeline --run launch-001 --storyboard launch.en
npm run media -- render --run launch-001 --target linkedin --voice none
npm run media -- export --run launch-001 --target readme
npm run media -- qa --run launch-001
npm run media -- build --run launch-001 --storyboard launch.en --voice none
npm run media -- approve --run launch-001
npm run media -- publish-readme --run launch-001 --dry-run
~~~

- `doctor`: версии, доступность лицензии/Editor, путь к проекту, наличие графического контекста (проверить smoke-test), дисковое пространство, FFmpeg codecs, Remotion smoke render. Отдельно показать необязательные зависимости.
- `plan`: JSON-schema validation + resolution scene/demo ids, expected outputs, preview списка задач. Никакого изменения сцен.
- `capture`: запуск записи одного/нескольких demo; поддержать повтор отдельных failed demo с явной инвалидизацией их производных результатов.
- `import`: для editor desktop clips/PNG и ручных резервных захватов; проверка FFprobe, копирование в run, provenance и ручная привязка событий с подтверждением.
- `voice`: подготовка аудио по сегментам, `none` по умолчанию; отдельно `--provider elevenlabs|local` после настройки.
- `timeline`: сборка resolved timeline и SRT из script, актуальных capture manifests и audio durations.
- `render`: Remotion master + FFmpeg delivery; проверка input hashes.
- `export`: производные GIF/PNG из соответствующих original clips, а не сжатого LinkedIn master.
- `qa`: машинные checks + contact sheets + список проблем для ручного просмотра.
- `build`: последовательность plan → capture/import validation → voice → timeline → render → export → qa; если editor clip отсутствует, понятный статус waiting_for_import, а не ложный success.
- `approve`: только человеческое подтверждение после просмотра (интерактивное или явный флаг с именем reviewer); привязывается к hash итогов.
- `publish-readme`: копирует approved media из run в docs/media и создает/обновляет ограниченный README-блок по согласованию; не публикует, не делает commit/push. Поведение по умолчанию — dry-run.

Общие options: `--config`, `--dry-run`, `--resume`, `--force`, `--json`, `--timeout-sec`. При возобновлении проверять hashes и версии. Exit codes: 0 успех; 2 config/preflight; 3 capture; 4 dependency/render failure; 5 QA rejected; 6 required user input/import. Обрабатывать Ctrl+C: завершать дочерние процессы, остановить Recorder, пометить run interrupted, не уничтожать исходники. Использовать spawn с argv, без shell-интерполяции пользовательских путей. Windows paths with spaces — обязательный тест.

## 7. Данные и конфигурации

Использовать JSON Schema и runtime validation в Node. В Unity — поддерживаемые сериализуемые DTO (например, JsonUtility с массивами типизированных полей; не рассчитывать на произвольные Dictionary/полиморфизм). Общий schemaVersion и contract tests. Не использовать string reflection для исполнения arbitrary method names.

### 7.1 Capture demo definition

Иллюстративный конфиг (sceneAsset и binding ids агент уточняет по репозиторию и fixture; не считать перечисленные имена существующими объектами).

~~~json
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
    "audio": false
  },
  "camera": {
    "binding": "main-camera",
    "mode": "fixed",
    "orthographicSize": 5.0
  },
  "actions": [
    {"atFrame": 0, "type": "setDestination", "actor": "crawler", "target": "ceiling-goal"},
    {"atFrame": 300, "type": "setDestination", "actor": "crawler", "target": "return-goal"}
  ],
  "expectations": [
    {"event": "wall-contact", "beforeFrame": 300},
    {"event": "ceiling-contact", "beforeFrame": 500}
  ],
  "screenshots": [
    {"id": "crawler-ceiling", "event": "ceiling-contact", "offsetFrames": 12}
  ]
}
~~~

- Все `atFrame` — кадры захвата после warm-up, не номера кадров Unity Editor.
- `actions` — белый список типизированных команд: setDestination, setLinkEnabled, setObstacleBlocking, setCameraPose, setDebugMode, setAgentMode, waitForEvent/marker (последнее по отдельной согласованной модели timeline).
- `expectations` проверяют реальное состояние, например нормаль опоры, достижение цели, событие replan, смену path status, факт landing или docking. Не считать просто выполнение команды доказательством поведения.
- Если ожидание не выполняется, сохраняется failed capture и диагностические кадры; автоматические ограниченные retries только для временных ошибок.

### 7.2 Storyboard

~~~json
{
  "schemaVersion": 1,
  "id": "launch.en",
  "language": "en-US",
  "fps": 30,
  "width": 1920,
  "height": 1080,
  "segments": [
    {
      "id": "crawler",
      "demoId": "crawler",
      "sourceRange": {"startEvent": "wall-contact", "durationSeconds": 7},
      "timelineFrames": 210,
      "title": "Wall & ceiling navigation",
      "narrationId": "crawler",
      "evidenceIds": ["crawler-contact-proof"],
      "layout": "full-bleed"
    }
  ]
}
~~~

Сценарий хранит желаемые тайминги, а timeline compiler разрешает конкретные интервалы. Если source range за пределами клипа, завершать ошибкой или требовать явного hold/скорости в storyboard; нельзя автоматически растягивать действие так, чтобы исказить его смысл.

### 7.3 Run manifest

~~~json
{
  "schemaVersion": 1,
  "runId": "launch-001",
  "status": "captured",
  "project": {"gitCommit": "<resolved SHA>", "dirty": false, "unityVersion": "<detected>"},
  "toolchain": {"recorder": "<detected>", "remotion": "<detected>", "ffmpeg": "<detected>"},
  "captures": [
    {
      "demoId": "crawler",
      "path": "captures/crawler.mp4",
      "sha256": "<computed>",
      "source": "unity-recorder",
      "frameCount": 600,
      "fps": 60,
      "eventsPath": "events/crawler.json",
      "status": "pass"
    }
  ],
  "evidence": [],
  "outputs": [],
  "qa": {"status": "pending"}
}
~~~

Paths относительны к run root, нормализуются и проверяются на выход из директории. Обязательные метаданные: UTC timestamp, git commit + dirty flag (при dirty — diff/номер рабочего состояния, без secrets), schema/config hash, resolution/fps/duration, source, recorder settings, capture event log, command exit code, file checksum, status. Логи и manifests писать атомарно. States: planned/capturing/captured/waiting_for_import/rendered/qa_failed/qa_pending/approved/interrupted/failed. Approval сбрасывается при любом изменении результата.

### 7.4 Evidence manifest

Для каждого claim: id, human-readable text, commit/version, reference path, event ids или benchmark dataset, verified values, units, hardware/backend/scenario description, validation status. Не вычислять метрики из сгенерированного видео. Для release benchmark разрешен архивный source с явным release tag/commit; если версия отличается от видео, помечать это на экране либо удалить claim.

## 8. Unity Capture Layer: реализация

### 8.1 Сначала аудит существующей сцены

Найти фактические пути scene assets, asmdefs, NavigationAgent2D, SampleDoorController2D, SampleMovingPlatform2D, SamplePhysicsJumpAdapter2D, SampleCrawlerMovementAdapter2D, KinematicSurfaceAdapter2D, runtime path lines, editor overlays, test fixtures. Установить, можно ли управлять NPC/дверью/мостом через публичный API без имитации клавиш.

Если sample скрипт не предоставляет нужную команду, предпочтительны capture-only adapters, которые используют публичный API; не добавлять media-specific методы в core. Если нужен небольшой рефакторинг sample, согласовать его отдельно и проверить синхронизацию экспортируемого sample.

Сделать таблицу binding ids → Unity references. Привязки — сериализуемые ссылки на компоненты в fixture, а не FindObjectOfType каждый кадр, hardcoded hierarchy path или поиск по имени в hot path.

### 8.2 ShowcaseDirector

Предлагаемое разделение классов:

- `ShowcaseDirector`: lifecycle сценария, последовательность действий, frame clock, завершение.
- `ShowcaseBindings`: actor, goal, obstacle, link, camera, telemetry id → typed component references.
- `ShowcaseActionExecutor`: обработка разрешенных команд.
- `ShowcaseEventProbe`: подписка на доступные события навигации/адаптеров или проверка реальных состояний; журнал.
- `ShowcaseCameraRig`: фиксированное ортографическое кадрирование, controlled pan/zoom при необходимости.
- `ShowcaseDebugRenderer`: игровые линии пути, маркеры перехода, зоны clearance с прозрачностью; рисовать из настоящих навигационных данных или использовать существующий runtime overlay. Никакой fake telemetry.
- `ShowcaseRunResult`: итоговый статус, кадры, event markers, diagnostic metadata.

Состояния: Idle → LoadingScene → Preparing → Warmup → Armed → Recording → Finalizing → Completed/Failed/Cancelled. Каждый переход выполняется один раз; отписка от событий и восстановление Time settings в finally/OnDisable. Сценарий не зависит от wall-clock и ручных клавиш. Для физического прыжка сохранить согласованный fixed timestep и проверить связь recorded frame с simulation step. При pause или compilation — остановить capture, не продолжать битый take.

### 8.3 Unity Recorder bridge

Установить Recorder в development project через Package Manager. Проверить API установленного пакета: RecorderController, RecorderControllerSettings, MovieRecorderSettings, настройки источника GameView/камеры, output-file naming и frame interval. Конкретные классы и properties подтвердить компиляцией, не копировать примеры от другой версии вслепую.

Порядок:

1. Создать capture settings на основе demo config, зафиксировать resolution/FPS, отключить захват аудио.
2. Запустить сессию в Play Mode после готовности director/warm-up. Использовать PrepareRecording/StartRecording согласно поддерживаемому жизненному циклу Recorder.
3. Согласовать первый recorded frame с action clock. Начальный marker и frame-count проверяются в spike. Не предполагать, что Time.frameCount равен записанному кадру.
4. Записывать нужное число кадров (fixed-length Recorder session или проверенный stop condition); сохранять события в sidecar. Не читать GPU pixels на каждом кадре.
5. Остановить запись, дождаться flush и физического закрытия выходного файла, проверить FPS, длительность и успешное декодирование.
6. Вернуть exit status orchestration layer и перейти к следующему demo.

Сначала MP4/H.264 capture, если Recorder reliably поддерживает его на выбранной платформе. Резервный режим — image sequence PNG с нумерацией кадров и контролем места на диске; затем FFmpeg encoder. Не хранить огромные sequences в Git. Рекомендуемый режим v1 — 1920×1080, 60 fps, без аудио; 1440p только для кадров, где нужен запас при crop.

### 8.4 Способ запуска Unity

**Режим A (обязательный MVP):** локальный Unity Editor с открытым dev project, меню Tools → Media Production → Capture Config. Загружает run job из файла, входит в Play Mode, пишет manifest/result. Внешний CLI может подготовить job и ожидать completion file с timeout. Пользователь один раз запускает menu/worker; далее capture очереди без ручных действий. Это надежный fallback без обещания unattended UI recording.

**Режим B (после spike):** запуск отдельного Unity Editor процесса с аргументами, например `-projectPath <project> -executeMethod <qualified bootstrap> -logFile <log>` и собственным указателем job config. Точный способ передачи аргументов и lifecycle проверить. Не использовать -nographics для графического захвата. -batchmode и -quit не добавлять автоматически: совместимость Recorder/Game View в таком режиме проверяется отдельным тестом; Editor не должен закрываться до конца асинхронной записи. Для CLI-режима проверять, что тот же проект не занят другим Editor (не завершать его автоматически). При необходимости использовать отдельную рабочую копию с тем же commit.

Bootstrap может сохранять job state через SessionState/temporary file и переживать domain reload; callbacks регистрации должны быть идемпотентны. Выходной код и result file выдавать только после finalization.

### 8.5 Game View vs Editor View — важное различие

В обычной записи игрового изображения не будут автоматически видны окна Unity Inspector, Toolbar, Scene View handles и Editor-only gizmos. Не добавлять overlay, визуально выдающий себя за настоящий Inspector.

- Runtime demo: реальный Game View с собственным debug display, путь агента и реальные markers.
- Editor workflow: отдельно снять Navigation 2D window, действие Bake, 1–2 meaningful Inspector views и Scene View overlays. v1 — скриншоты/короткий OBS clip, импорт через CLI. Статичный скриншот можно приблизить в Remotion, если он явно показан как статичный.
- P1: проверить возможность editor window screenshot через поддерживаемые API или захват окна Windows с разрешения владельца. Зафиксировать Unity layout, DPI, разрешение, тему, скрыть личные пути и данные. Автоматизация кликов по координатам допустима лишь как fallback с подтвержденным состоянием UI; изменение layout — повод остановиться.
- Для Editor capture без звука и без desktop notifications. Нельзя записывать пароль, API key, чужие окна, личные файлы.

### 8.6 Контроль capture, точность и failure handling

- Camera safe bounds и фиксированная framing region для всех выбранных событий; не выносить ключевую механику под субтитры.
- Каждый take имеет pre-roll/post-roll 0.5–2 с сверх нужной длительности.
- Event marker включает demo id, captureFrame, simulationTime, actor id, тип, полезные числовые данные (например, нормаль, target reached, path status).
- Сохранять только диагностически полезные события, без дорогостоящего per-frame logging в штатном benchmark.
- Проверять отсутствие exceptions, зависания, повторных callbacks, отсутствующих bindings. Не обещать zero-GC самой media instrumentation.
- Для повторной записи сбрасывать сцену, seed, агента, link, door, platform phase и transient subscriptions.
- Тест: два capture одинакового конфига дают одинаковый порядок обязательных событий и близкие кадры событий (tolerance задается для конкретной сцены), а не обязательно идентичный MP4 hash.

## 9. Библиотека демонстраций

| Demo ID | Источник/fixture | Управление и доказательства | Материалы |
|---|---|---|---|
| hook | Showcase overview | 3–4 агента движутся по различным поверхностям; реальные пути | opening clip, overview GIF |
| geometry | Golden scene / custom fixture | реальный полигон и baked spans; сложный контур, slope, overhang | clip + PNG |
| editor-bake | Unity Editor | открыть Navigation 2D, показать Bake и режим Graph/Walkability | clip или PNG |
| profiles | Showcase narrow tunnel | Ground Walker проходит; Heavy Brute действительно выбирает альтернативу; проверить цели и разные пути | GIF + PNG |
| crawler | Showcase or capture fixture | пол → стена → потолок; actual surface orientation | GIF + PNG |
| traversal | Showcase links | Agile Jumper завершает Jump/Drop; показать одностороннее направление при наличии сценария | GIF + PNG |
| dynamic-door | Showcase | toggle gate, affected path invalidation/replan; показать до/после | GIF |
| moving-platform | Showcase shuttle | ожидание/стыковка, фактическая динамическая связь, проезд | GIF/clip |
| scaling | dedicated benchmark visualization | видимый стресс-тест; benchmark stats отдельно из отчета | clip/PNG |
| API | optional editor/graphic | короткий проверенный пример SetDestination и отдельный adapter | optional PNG |

Не нужно создавать 10 новых сцен, если достаточно existing fixtures. Пусть директор переиспользует одну сцену через конфиги и bindings. Стресс-тест visual fixture может быть отдельным: сотни объектов на экране и отсутствие лишней визуальной нагрузки. Не обещать, что кадр с агентами снят в идентичной бенчмарку конфигурации, если это не доказано.

## 10. Первый ролик: LinkedIn Launch Showcase

Цель — не рекламировать непроверенные обещания, а продемонстрировать инженерное решение проблемы 2D-платформеров и открыто пригласить к обратной связи. Оригинальные кадры проекта, технический стиль, без музыки по умолчанию.

### 10.1 Storyboard (58 секунд, 1740 кадров при 30 fps)

| Таймкод | Кадры [start,end) | Изображение | Заголовок |
|---|---:|---|---|
| 00–04 | 0–120 | Сразу показать краулера и несколько агентов на сложной геометрии, маленький title | Platform Navigation 2D |
| 04–11 | 120–330 | Короткий Editor Bake, затем реальные baked contours, без ненужных панорам | Collider-based navigation |
| 11–19 | 330–570 | Маленький агент в тоннеле, крупный идет по обходной траектории | Agent-specific clearance |
| 19–26 | 570–780 | Краулер идет с пола на стену и потолок, камера не вращается | Floor · Wall · Ceiling |
| 26–33 | 780–990 | Показываем Jump/Drop link и выполненное действие | Custom traversal links |
| 33–43 | 990–1290 | Дверь перекрывает маршрут → replan; затем moving platform docking | Dynamic navigation |
| 43–52 | 1290–1560 | Сотни агентов в stress fixture; рядом verified benchmark card | 1,000-agent benchmark |
| 52–58 | 1560–1740 | Короткий обзор уровня на фоне, ссылка GitHub и MIT | Free & open source |

Это план целевых таймингов, не требование подстроить реальную механику под неверные интервалы. Если прыжок или платформа не успевают честно завершиться, изменить монтаж, сценарий или длительность. Не ускорять демонстрацию без маркировки. Для Editor Bake при ускоренном воспроизведении добавить маленькую подпись “Time-lapse”.

### 10.2 Английская озвучка и субтитры

Текст — одна каноническая narrative source, из которой генерируются captions и voice. Первая версия может быть полностью silent. Заголовки разделов не заменяют субтитры.

| Сегмент | Voice / caption text |
|---|---|
| Hook | I built a navigation framework for 2D platformers in Unity. |
| Geometry | It turns collider geometry into a baked navigation graph, with a familiar editor workflow. |
| Profiles | Agent profiles account for size, clearance and slopes, so different agents can take different routes. |
| Crawler | Navigation is not limited to the ground. Crawlers can follow walls and ceilings, too. |
| Links | Custom traversal links connect surfaces through jumps, drops and other movement actions. |
| Dynamic | Moving platforms and doors update the navigation world without requiring a full rebake. |
| Benchmark | In the release benchmark, updating one thousand agents took about point seven three milliseconds per frame, with zero steady-state GC allocations. |
| CTA | The first version is open source on GitHub. Feedback is welcome. |

Текст примерно 111 слов; при среднем темпе около 120–140 слов/мин он должен помещаться в ролик, но нужно измерить каждую фразу отдельно и пересчитать реальные cue timings. Для длинного benchmark-сегмента допустимо вынести “zero steady-state GC allocations” в экранную карточку и сократить речь, если она не помещается.

На карточке benchmark:

- 1,000 agents — 0.73 ms/frame (p50)
- p95: 0.84 ms · 0 B GC/frame (steady-state)
- Unity 6000.3.10f1 · Windows Editor / Mono · i7-14700KF
- Source: v0.1.0 release benchmark (уточнить commit/report).
- Если есть место: 120 automated EditMode + PlayMode tests passing (отдельно от скорости).

Не складывать в кадр больше информации, чем читается за девять секунд. Если hardware/backend footnote не читается в мобильном preview, вынести подробности в пост/README и сохранить ключевую квалификацию прямо на видео (p50 + steady-state + release benchmark). Не применять формулировки “certified”, “production-proven”, “faster than Unity NavMesh” без доказательств.

### 10.3 Визуальный язык

Темный нейтральный фон, контрастная геометрия, хорошо различимые профили, цветные пути и стрелки с понятными marker shapes. Не перекрашивать runtime path так, чтобы потерялась семантика существующих debugging modes. Основной шрифт sans-serif, monospaced для цифр при необходимости. Локальный font asset.

1080p master:
- margin 80 px по бокам; 60–90 px сверху/снизу.
- заголовок 48–64 px, субтитры 42–48 px, benchmark secondary 28–36 px; проверить на 360 px preview, увеличивать при необходимости.
- не более двух строк captions, умеренный темный translucent panel, минимум 4.5:1 контраста для обычного текста как ориентир.
- свободная нижняя зона под captions; если механика проходит внизу, сместить caption вверх или изменить framing.
- простой cut, короткая смена заголовка, без 3D transitions и distracting particle effects.
- логотип опционален; если отсутствует, достаточно названия Platform Navigation 2D. CTA: github.com/TonyZub/NavMesh2D. Никаких вымышленных рейтингов, брендов или testimonials.

Вариант 4:5 для ленты LinkedIn — отдельная композиция после MVP с осмысленным кадрированием, не слепой crop центральных 60% исходника. Первая публикация — 16:9, чтобы сохранить геометрию и интерфейс.

## 11. Timeline compiler и Remotion

### 11.1 Timeline contract

Все времена итоговой композиции — integer frames при output fps. Интервалы полуоткрытые [startFrame, endFrame). Source in/out и fps отдельно. При capture 60 fps и output 30 fps преобразовывать timestamp явно, без смешивания sourceFrame и timelineFrame. Проверить FFprobe actual FPS; при VFR — нормализовать в CFR и сохранить mapping. Склейка сегментов без unintended gaps или overlaps; crossfade, freeze и speed — только через явную конфигурацию.

Timeline compiler принимает storyboard + capture manifest + evidence + narration/audio durations. Генерирует:
- `timeline.resolved.json` (clip path, in/out, title, crop, audio, subtitle cues, evidence, total frames).
- `captions.en.srt` с временем в миллисекундах.
- `render-props.json`, согласованный с runtime schema.

При необходимости адаптации длительности заново вычислять startFrame последующих сегментов (и SRT), а не редактировать вручную номера кадров. Текст captions/speech не должен расходиться по смыслу. Поддерживать silent mode без audio track. Voice mode: аудио ставится поверх немого источника.

### 11.2 Компоненты Remotion

- Root / registerRoot: composition `Launch16x9`, `ReadmePreview`, optional `Launch4x5`; dimensions/fps/duration from validated metadata.
- `DemoSequence`: source clip, trim, fit/intentional crop, layout.
- `FeatureTitle`: минимальное название возможности.
- `CaptionTrack`: отображение текущего cue в соответствии с relative/global frames.
- `BenchmarkCard`: только verified evidence; если unavailable — альтернативный текст без цифр и metadata flag.
- `OutroCard`, `EditorInset`, `SplitScreen` (только если обе записи корректно обозначены и синхронизированы).
- `VoiceTrack`: optional local audio fragments; audio source video muted.
- `SafeAreaDebug`: только preview overlay, исключить из рендера.

Использовать Sequence/AbsoluteFill/useCurrentFrame/interpolate и video/audio компоненты согласно зафиксированной версии Remotion. Media paths загружаются из run staging directory с разрешенными относительными путями; для staticFile копировать/линковать необходимые assets в staging public dir, либо использовать проверенный механизм выбранной версии. Не зависеть от localhost, который не доступен renderer worker, и внешних HTTP assets. Пример CLI smoke (адаптировать entrypoint для установленной версии):

~~~bash
npx remotion studio remotion/src/index.ts
npx remotion render remotion/src/index.ts Launch16x9 work/launch-001/master.mp4 --props=work/launch-001/render-props.json
~~~

Команды выполняются через локально установленный pinned пакет, не скачивать latest во время production render. В проектной CLI-заглушке предусмотреть render still для отдельных кадров и preview-композицию.

### 11.3 Производительность монтажа

Не рендерить все при каждом изменении. Cache keys: capture hash + storyboard hash + timeline/compiler version + styles/fonts + toolchain + output profile + voice hash. Для preview использовать proxy-ролики 540p/720p и малое качество, итоговый рендер только из оригиналов. Ограничить concurrency на основе памяти; при падении Chromium/FFmpeg разрешить один retry с меньшей concurrency и логом.

## 12. Озвучка: optional provider

Voice mode по умолчанию `none` — минимальный риск, ролик понятен без звука. Если включен TTS:

- Provider interface: synthesize(segmentId, text, voiceId, language, settings) -> audioPath + duration + provenance.
- ElevenLabs — опциональная интеграция после настройки API, лимита затрат и проверки разрешения публикации. Не использовать голос узнаваемого человека без разрешения. Локальный голос допустим при подходящей лицензии.
- Один аудиофайл на narration segment. Кеш по provider/model/voice/settings/text hash, повторно не платить за уже полученный вариант.
- Нормализовать в PCM WAV, 48 kHz; измерить duration через FFprobe; добавить небольшие паузы, без aggressive speed-up.
- Caption alignment: если provider предоставляет timing metadata, использовать его после проверки; иначе сегментное деление на короткие смысловые фразы с QA. Не называть грубую эвристику word-level alignment.
- Целевой speech loudness около -16 LUFS integrated, true peak не выше -1 dBTP после нормализации; проверить ffmpeg loudnorm/ebur128, применить двухпроходную обработку при необходимости. Не добавлять громкую музыку.
- API недоступен → явная ошибка выбранного режима, предложить render --voice none, а не молча выпускать ролик без заказанной озвучки. Лимиты запросов и retries; не логировать ключи.

## 13. FFmpeg и deliverables

Команды — примеры для smoke test. Production CLI строит аргументы процессу программно. В Windows не полагаться на Bash line continuation; ниже команды в одну строку для наглядности.

### 13.1 LinkedIn MP4

Рекомендуемый внутренний delivery profile (не обещание соответствия меняющимся ограничениям LinkedIn; перед публикацией проверить актуальные ограничения):
- 1920×1080, 30 fps CFR, 16:9.
- H.264, yuv420p, CRF 18–21, faststart.
- Silent version без audio stream; voice version AAC 48 kHz, 128–192 kbps.
- Target duration ~58 s; ориентир file size до 60 MB, quality first.
- Burned-in captions плюс отдельный SRT. Если платформа предлагает отдельные closed captions, не включать дублирующую видимую дорожку при публикации без необходимости.

~~~bash
ffmpeg -hide_banner -y -i master.mp4 -map 0:v:0 -an -vf "fps=30,format=yuv420p" -c:v libx264 -preset medium -crf 19 -movflags +faststart NavMesh2D_LinkedIn_EN_Silent.mp4
ffmpeg -hide_banner -y -i master-voice.mp4 -map 0:v:0 -map 0:a:0 -vf "fps=30,format=yuv420p" -c:v libx264 -preset medium -crf 19 -c:a aac -ar 48000 -b:a 160k -movflags +faststart NavMesh2D_LinkedIn_EN_Voice.mp4
~~~

Если Remotion master уже соответствует требованиям, предпочтительно не перекодировать без необходимости: remux с stream copy и faststart после проверки.

### 13.2 README GIF

Из capture клипов или специальной Remotion композиции без длинных субтитров. Обзор 8–12 секунд, width 960, 15 fps; отдельные 3–6 секунд, width 640–800, 12–15 fps; loop. Ограничить общий объем новых README-медиа целевыми 20 MB, предпочтительно меньше; один GIF до 4 MB (главный до 6 MB). Это внутренние бюджеты, не ограничения GitHub. Уменьшать FPS/width/dither/длительность при необходимости; не превращать путь и текст в нечитаемое пятно.

~~~bash
ffmpeg -hide_banner -y -ss 1.0 -i crawler.mp4 -t 5 -vf "fps=15,scale=800:-2:flags=lanczos,palettegen=stats_mode=diff" palette.png
ffmpeg -hide_banner -y -ss 1.0 -i crawler.mp4 -i palette.png -t 5 -filter_complex "[0:v]fps=15,scale=800:-2:flags=lanczos[v];[v][1:v]paletteuse=dither=sierra2_4a" -loop 0 crawler.gif
~~~

Палитру строить из точно того же source interval и preprocessing, что используется в paletteuse. Сравнить dithering по размеру и визуальному качеству. Для зацикливания подобрать начало/конец без misleading jump cut; если естественного loop нет, небольшой паузой связать кадры, не выдавая за реальное обратное движение.

### 13.3 PNG

Выбирать кадр по событию + offset, проверять вручную читаемость. Для exact frame extraction декодировать нужный source frame, а не рассчитывать на seek к ближайшему keyframe.

~~~bash
ffmpeg -hide_banner -y -i crawler.mp4 -vf "select=eq(n\,312)" -frames:v 1 crawler-ceiling.png
~~~

PNG editor screenshots брать из оригинального захвата, не из 640 px GIF. Допустима lossless optimization и обрезка пустых полей. Не дорисовывать UI. Добавить alt text на английском к каждому README-медиа.

### 13.4 Технический контроль

~~~bash
ffprobe -v error -show_format -show_streams -count_frames -of json NavMesh2D_LinkedIn_EN_Silent.mp4
ffmpeg -v error -xerror -i NavMesh2D_LinkedIn_EN_Silent.mp4 -f null -
ffmpeg -hide_banner -y -i NavMesh2D_LinkedIn_EN_Silent.mp4 -vf "fps=1/2,scale=320:-2,tile=5x6" -frames:v 1 contact-sheet.png
~~~

Contact sheet — быстрый обзор, не заменяет просмотр: отдельно извлечь first/last frame каждого сегмента, peak events, captions, editor text, benchmark card; сохранить PNG полного разрешения. Для 58 секунд каждые 2 секунды дают около 29 кадров, но tile не доказывает отсутствие коротких артефактов.

### 13.5 Выходной набор

~~~text
MediaProduction/output/launch-001/
├── NavMesh2D_LinkedIn_EN_Silent.mp4
├── NavMesh2D_LinkedIn_EN_Voice.mp4  # only if requested
├── captions.en.srt
├── readme/
│   ├── overview.gif
│   ├── geometry.png
│   ├── profiles.gif
│   ├── crawler.gif
│   ├── traversal.gif
│   ├── dynamic-door.gif
│   ├── moving-platform.gif
│   ├── profiles.png
│   ├── crawler-ceiling.png
│   ├── traversal.png
│   ├── dynamic-platform.png
│   ├── editor.png
│   └── benchmark.png
├── README_media_snippet.md
├── provenance.json
└── qa/
    ├── report.md
    ├── report.json
    ├── contact-sheet.png
    └── frames/
~~~

Не все PNG обязаны быть опубликованы. CLI экспортирует кандидаты и рекомендует наиболее информативные. Approved assets копируются в docs/media по бюджету, не вся output директория.

## 14. README production workflow

Верх README должен быстро отвечать: что это, для кого, как выглядит, как установить. Существующее архитектурное описание и цифры не удалять.

Вставка (черновой шаблон; пути проверяются после экспорта):

~~~markdown
## Platform Navigation 2D

Open-source surface-based navigation for 2D platformers in Unity 6.

![Agents navigating platforms, walls, and ceilings](docs/media/overview.gif)

### Features in action

| Agent-specific clearance | Wall and ceiling traversal |
| --- | --- |
| ![Small and large agents choosing different paths](docs/media/profiles.gif) | ![A crawler following a wall and ceiling](docs/media/crawler.gif) |

| Traversal links | Dynamic navigation |
| --- | --- |
| ![An agent traversing a jump link](docs/media/traversal.gif) | ![A moving platform connecting navigation surfaces](docs/media/moving-platform.gif) |

### Editor workflow

![Navigation 2D editor and baked walkability](docs/media/editor.png)
~~~

Утверждения alt text должны соответствовать конкретным кадрам. Использовать relative paths с точным регистром, протестировать рендер на GitHub preview. Не добавлять одновременно все GIF на первый экран: обзорный GIF + компактные тематические секции. Для accessibility и быстрого просмотра оставить статичные PNG там, где одного кадра достаточно. Если некоторые GIF не проходят визуальный/size gate, оставить PNG с понятным описанием. Не рассчитывать на автопроигрывание MP4 в Markdown; при необходимости после публикации владельцем дать ссылку на полную видеодемонстрацию.

`publish-readme` генерирует только media snippet/diff и файлы под docs/media. Использовать ограниченные marker comments, например `<!-- media-pipeline:start -->` и `<!-- media-pipeline:end -->`, только после согласования вставки. Не заменять весь README. Проверка ссылок должна удостовериться, что файлы реально существуют, включены в Git diff, не превышают бюджета и имеют ожидаемые hashes. Никакого автоматического изменения README с неподтвержденными benchmark numbers.

## 15. Визуальный QA и human approval

### 15.1 Machine gates

| Gate | Автоматическая проверка |
|---|---|
| Inputs | schema validation; все demo ids, path refs, evidence ids и bindings разрешаются |
| Capture | exit success, non-empty clips, required events, frame count, соответствие fps/resolution |
| Video | все frames декодируются, H.264/yuv420p, CFR, expected duration ±1 output frame, no stray audio в silent mode |
| Audio | requested voice stream present, duration aligned, no clipping, loudness result in report |
| Timeline | целочисленные frames, нет неявных gaps/overlaps, trim внутри source bounds |
| Captions | start < end, порядок, нет неявного наложения, присутствуют все обязательные cue, valid UTF-8 SRT |
| Visual layout | DOM bounds check (если возможно в preview), safe-area, проверка измеренного текста и wrap; full-size sampled frames |
| GIF/PNG | декодируются, правильный размер, budget, ожидаемые файлы, meaningful alt text |
| Claims | только approved evidence, конфигурация/commit/version согласованы |
| Privacy | отсутствуют известные secret patterns в текстовых логах, manual review кадров UI |
| Provenance | file hashes, commit, logs, config hashes; approval привязан к outputs |

Для video frame count использовать декодирование или FFprobe count_frames, а не доверять только container nb_frames. Generic black/freeze detector допустим как warning, поскольку статичный титр может быть намеренным; резкое черное изображение проверяется с учетом сегмента. OCR при наличии — вспомогательный check, не proof.

### 15.2 Проверка AI-агентом

Сформировать contact sheet с timestamp и segment id. Взять 2–4 кадра на сегмент: начало, ключевое действие, конец; для прыжков/платформ добавить последовательность кадров через 0.25–0.5 сек. Передать изображение агенту с visual capabilities, не ограничиваться описанием очереди команд.

Чеклист:
- У зрителя без звука есть ясное понимание каждого действия?
- Видны реальные агент, цель, путь, препятствие и результат?
- Не закрывает ли subtitle panel траекторию или стрелку?
- Связаны ли визуальные материалы и caption, нет ли утверждения о невидимом действии?
- Виден ли переход crawler на потолок, а не только статичный персонаж под потолком?
- В динамическом demo изменился ли маршрут в результате закрытия двери, а не просто из-за камеры?
- Не изображены ли benchmark figures как live, если взяты из отчета?
- Читается ли overlay в phone-scale preview?
- Нет ли clipped text, растянутой геометрии, неестественного speed, лишнего курсора/notification?
- Нет ли черных кадров, frozen frames, внезапной смены разрешения и audio glitches?
- Работает ли GIF loop и достаточно ли времени, чтобы понять действие?

Каждое замечание: severity (blocker/major/minor), output file, timestamp/frame, description, expected correction. Исправить исходный конфиг/fixture/style и перерендерить affected outputs; не закрашивать ошибку бессмысленными масками и не менять figure для красивого кадра.

### 15.3 Финальная проверка владельцем

1. Просмотреть полный итоговый MP4 со звуком (если есть), затем muted.
2. Проверить английский voice, pronunciation названий NavMesh2D/Unity и технических терминов.
3. Проверить все цифры и привязку версии к отчету.
4. Просмотреть итоговые GIF и README preview, проверить ссылку.
5. Убедиться в отсутствии персональных данных на Editor footage.
6. Approve конкретную версию, затем вручную опубликовать пост и обновить GitHub.

AI не маркирует human approval автоматически. Визуальная проверка агентом и прохождение FFprobe не заменяют этот этап.

Пример QA report:

~~~yaml
run: launch-001
commit: "<sha>"
technical: pass
visual: pending
humanApproval: pending
issues:
  - severity: major
    artifact: linkedin.mp4
    frame: 630
    message: "Crawler is occluded by subtitle panel."
    fix: "Move caption or adjust camera framing."
~~~

## 16. Тестовая стратегия

### Node/TypeScript unit tests
- Schema versions, malformed JSON, duplicate ids, null fields, negative durations.
- Frame ↔ seconds/PTS conversion (60→30, missing source frames, VFR input).
- Timeline overlaps, cue ordering, trim clipping, caption length.
- Resolution of paths and Windows Unicode paths/spaces; запрещенный traversal ../, symlink handling.
- Cache invalidation при изменении storyboard, clip, evidence, voice, tool version, style.
- FFmpeg args, subprocess nonzero, timeout, logs sanitized, duplicate run id.
- Evidence flags: отсутствующее/неподтвержденное значение не попадает в composition.

### Unity tests
- Director lifecycle и отмена.
- Frame/action scheduler с test clock: команды однократно, warmup не считается.
- Binding validation.
- PlayMode fixture: profile path, crawler normal transition, link completion, door replan, docking; тесты на реальные ожидания.
- Capture-related checks в отдельной PlayMode/Editor suite; существующий package test suite не меняется.
- Проверка, что Recorder не вошел в consumer package dependencies и что сборка без tool assets остается возможной.

### Integration tests
1. Синтетический тестовый клип (явно помеченный TEST FIXTURE) + captions → Remotion → FFmpeg → QA; дает быстрый CI без Unity.
2. Silent mode + voice mode с локальным test audio, не тратит платный TTS API.
3. Unity real smoke 2–3 seconds (graphics machine).
4. One-demo full vertical slice (crawler) → clip → storyboard → MP4/GIF/PNG.
5. Failure simulations: отсутствует Unity/Ffmpeg, stale capture, ненайденный demo, Recorder timeout, broken clip, API unavailable, handoff waiting.
6. Full launch build; повторить render из cache без открытия Unity.

### CI

На обычном headless runner — schema tests, TypeScript, synthetic fixture rendering, FFmpeg smoke, README links, package verifier. Unity capture не является обязательной проверкой на generic CI без GPU и лицензии. Позже отдельный self-hosted Windows runner с графическим окружением после проверки Recorder, Unity licensing и управления доступом. Не помещать production secrets в публичные workflow. Настроить limits и не запускать платный TTS на pull requests.

## 17. План реализации по milestones

Оценки — ориентиры для опытного Unity/TypeScript разработчика с AI-агентами, не сроки гарантированной поставки. Для первого релиза не создавать универсальный video framework. Сначала получить один качественный clip-to-output workflow, потом расширять.

| Milestone | Результат | Оценка |
|---|---|---|
| P0 — Audit & spikes | выясненные пути/API, Recorder/Remotion smoke | 0.5–1.5 дня |
| P1 — Vertical slice | crawler, silent MP4/GIF/PNG, run manifest | 1–2 дня |
| P2 — Capture coverage | все ключевые demo, event markers, import Editor clip | 2–4 дня |
| P3 — Montage | launch storyboard, captions, verified benchmark card | 1–3 дня |
| P4 — Review & delivery | QA/export, README snippet, approved candidates | 1–2 дня |
| P5 — Optional voice & reuse | TTS, cache/resume UX, optional extra formats | 1–3 дня |

Ориентир 6–13 рабочих дней для первых полноценных материалов без опционального TTS; графический capture automation/непредвиденные scene issues могут увеличить срок. Если цель — быстро выпустить пост, ручной импорт Editor clips экономит время. Не откладывать публикацию на разработку полной автономности.

### P0 — Audit и технические spike

Задачи:
- Сверить live repository rules, commit, Unity version, fixture paths и sample control APIs.
- Создать docs/media-pipeline/Decisions.md с подтвержденными фактами и open decisions.
- Проверить toolchain и версии; Recorder install только в dev project.
- Spike Unity Recorder: 120 кадров Game View при 60 fps, finalize и ffprobe.
- Spike Remotion: 30 fps synthetic clip + captions; FFmpeg GIF и PNG; проверить Chromium.
- Определить способ triggering Editor capture (menu worker / отдельный process) и зафиксировать ограничения.

Acceptance:
- Проверенные команды smoke test + лог, а не только code compilation.
- Известен фактический способ запуска Recorder и подтверждена запись.
- Установлены pinned compatible versions, лицензии проверены.
- Существующий package verifier / tests не регрессировали (если среда недоступна — статус not run).
- Никаких изменений навигационного ядра.

### P1 — Первая вертикальная цепочка

Задачи:
- Создать Node workspace и CLI doctor/plan/capture/import/render/qa для одного demo.
- Schema v1/run manifest, subprocess wrapper и per-run folders.
- Capture-only fixture и ShowcaseDirector для crawler, проверяемые wall/ceiling events.
- First Remotion composition/timeline/captions.
- FFmpeg export silent MP4, 1 GIF, 1 PNG и contact sheet.

Acceptance:
- Реальный crawler clip можно получить и смонтировать повторно, не открывая Unity для второго рендера.
- Capture shows actual ceiling traversal; QA содержит event evidence и input hashes.
- Agent может запустить documented command; ручной вход Unity допустим и явно описан.
- Не требуется TTS, Photoshop, CapCut, OBS (за исключением ручного editor capture позднее).
- Не менее одного integration test проходит end-to-end для synthetic input.

### P2 — Полное покрытие функционала

Задачи:
- Demo configs для geometry/profiles/traversal/dynamic-door/moving-platform/scaling.
- Director actions, scene bindings, reset, retries и required expectations.
- Proxy screenshots + Editor import workflow.
- Передать Benchmark Evidence Reader: read actual repository report/raw output, схема метрик; вдумчивая проверка человеком.
- Убрать зависимости от игровых hotkeys и нестабильного timing.

Acceptance:
- Каждый обязательный demo имеет captured pass либо понятный failed status.
- Переходы/маршруты подтверждаются реальными состояниями.
- Не фальсифицируются benchmark figures/live data.
- Без изменений core API или с отдельным согласованным ADR.
- Запись работает по очереди для всех demo, также можно переснять один.

### P3 — Launch montage

Задачи:
- Собрать 58s storyboard из проверенных clips, уточнить реальные source windows.
- Реализовать layout/title/caption/benchmark/outro, timeline compiler, silent profile.
- Render preview в 720p, full res после проверки.
- Проверить SRT, typography, crop, margins, readability at mobile size.

Acceptance:
- Реальный MP4 около целевой длины, каждый caption соответствует действию.
- Source clip trim корректен, full frame QA без clipping.
- Статистика сопровождается условиями и source evidence; при отсутствии — исключена.
- Ссылка GitHub и название правильные, no marketing exaggeration.

### P4 — README + QA release candidate

Задачи:
- Export GIF/PNG, size optimization, contact sheet, full-size frames.
- README snippet, approved asset copy dry-run.
- Машинный QA report и review checklist; исправить замечания.
- Setup.md, CaptureGuide.md, how-to regenerate и troubleshooting.

Acceptance:
- Один полный run генерирует ожидаемые файлы, все декодируются.
- GIF содержат evidence, а не decorative shots; читаются и помещаются в budget.
- README preview и links проверены; исходные тяжёлые записи ignored.
- Владелец получает финальный MP4 и media; публикация только после его approval.

### P5 — Дополнительные улучшения

Задачи:
- VoiceProvider и cache with cost limit; audio timing/loudness.
- CLI resume/rebuild, optional UI, 4:5 composition, English caption updates.
- Automated editor window capture при подтвержденной технической реализуемости.
- Выделение reusable adapters для других Unity-проектов.

Acceptance:
- Silent workflow продолжает работать без TTS key.
- Одни и те же raw captures используются для silent/voice.
- Повторная генерация не дублирует оплаченный TTS и не снимает unchanged clips.
- Автоматизированный Editor захват не снимает чужие окна; ручной fallback сохранен.

## 18. Definition of Done для первого публичного видео

- [ ] README, репозиторий и технические утверждения сверены с текущим commit.
- [ ] Package runtime/consumer dependencies не изменились из-за медиа.
- [ ] Doctor и smoke test реально запускались; непроверенные платформы отмечены.
- [ ] Все обязательные демонстрации записаны из реального проекта.
- [ ] Required event checks прошли, нет console exceptions во время take.
- [ ] Editor footage честно показывает реальный Unity workflow (или используется verified screenshot).
- [ ] MP4 H.264/YUV420P/CFR, 1920×1080, корректная длительность; silent playback понятен.
- [ ] Субтитры и английский текст проверены, при voice — timing and loudness.
- [ ] GIF/PNG созданы и оптимизированы, alt texts корректны.
- [ ] Benchmark source/version/environment видны и подтверждены; нет недоказанных сравнений.
- [ ] Полный визуальный QA завершен, все blocker/major исправлены.
- [ ] Human approval зафиксирован и связан с hashes.
- [ ] Нет secrets, raw media не коммитятся, публикация не автоматическая.

## 19. Инженерные риски и решения

| Риск | Контрмера / решение |
|---|---|
| Recorder не работает в unattended/headless режиме | Local interactive worker как baseline; spike отдельного процесса; ручной import |
| Editor gizmos отсутствуют в Game View | Runtime debug renderer из реальных данных + separate editor capture |
| Съемка меняет performance, timing и физику | Не мерить benchmarks во время записи; warmup, clock, evidence events; отдельный test runner |
| Демо отличается от текущего release | Commit provenance, cache invalidation, сверка report; watermark версии при необходимости |
| Agent меняет core ради красивого видео | Capture-only assemblies, public API, test regressions, owner approval |
| Voice не помещается в сцену | Segment-level durations, редактирование скрипта и recompiling timeline |
| Remotion renderer падает или несовместим | pinned packages, separate smoke test, smaller concurrency, FFmpeg fallback для простых GIF/PNG |
| GIF слишком большой | palettegen/use, уменьшение размера/FPS, выбор короткого клипа, статичный PNG |
| Нестабильный Editor layout / DPI | фиксированный layout, screenshot review, no coordinate-based automation by default |
| Утечка API key / личных данных | env secrets, sanitized logs, manual desktop footage review |
| Смена лицензии или platform requirements | проверить условия Remotion/TTS/LinkedIn перед выпуском; pin toolchain |
| Слишком большая разработка инфраструктуры | Vertical slice, optional voice, ручной Editor import, stop at useful release |

Решения, требующие короткого ADR/записи в Decisions.md до соответствующей реализации: Recorder version/launch mode; callback/clock mapping; fixture isolation; json serialization; Remotion version/licensing; capture data retention; benchmark evidence policy; TTS provider; file publication policy.

## 20. Инструкции для Codex и Claude Code

Документ рассчитан на работу с одним или несколькими агентами. Рекомендуется сначала назначить владельца архитектуры и согласовать контракты. Агенты могут менять код, но не должны подменять решение владельца проекта в вопросах публичного позиционирования, лицензий и затрат.

### Роли (при наличии нескольких агентов)

| Role | Scope | Выход |
|---|---|---|
| Technical lead/orchestrator | аудит, schemas, CLI contract, integration, decisions | reviewed plan, run manifest |
| Unity capture engineer | Assets/MediaProduction, Recorder, fixtures/bindings, tests | real captures, event manifests |
| Media engineer | MediaProduction/src/timeline, remotion, FFmpeg | render/export, synthetic tests |
| Narrative/evidence reviewer | storyboard, narration, README snippets, benchmark evidence | factual claims, script |
| QA reviewer | independent test/visual checks | issues and candidate report |

Параллелить после согласования schema v1 и fixture paths. Не поручать двум агентам одновременно правку одного manifest/assembly. Использовать отдельные ветки/worktrees или согласованные непересекающиеся paths; один integration owner. Unity Editor не может безопасно открывать одна и ту же рабочую копию одновременно двумя агентами. Не считать одну модель независимым human reviewer.

### Общие правила работы

1. Начать с чтения локальных правил и проверки существующих API, найти минимальный diff.
2. Предложить 3–8 шагов плана по текущему milestone и конкретные acceptance checks.
3. Сделать небольшой законченный diff. Не добавлять новый dependency без объяснения.
4. Выполнить тесты/съемку/рендер, где доступно. Если нет Unity GUI/лицензии, пометить “not run” и предоставить точную команду владельцу.
5. Показать filenames и реальные logs/metadata, не выдумывать результаты.
6. При проблеме выбрать ручной fallback или остановиться с actionable blocker; не подменять реальное footage synthetic clips.
7. Не менять существующий release benchmark, fixture, API и package dependencies молча.
8. Не commit/push/post без поручения. Не ставить платные сервисы и не расходовать API credits без лимита.
9. После каждого этапа фиксировать известные ограничения и следующий готовый к работе milestone.

### Первый промпт для ведущего агента

> Прочитай NavMesh2D_Automated_Media_Production_Plan.md, AGENTS.md, CLAUDE.md и текущий README. Выполни только milestone P0. Проверь структуру реального репозитория, сцены, API sample controllers и Editor tools. Не изменяй core/runtime библиотеки. Предложи размещение capture-only tooling, версионирование schemas и toolchain. Проверь доступность Unity Recorder, FFmpeg, Node, Remotion и лицензий. Проведи короткий Game View capture spike, если доступна графическая среда Unity, и Remotion/FFmpeg smoke test. Зафиксируй подтвержденные команды и результаты в docs/media-pipeline/Decisions.md. Если Unity недоступна, явно сообщи, что не проверено; не выдумывай логи. Заверши отчетом и планом P1, не переходи к нему самостоятельно.

### Промпт Unity capture engineer (после P0)

> Реализуй P1 Unity часть по утвержденной schema и решениям P0. Переиспользуй существующий crawler sample через public API, сделай isolated capture fixture и frame/event probes. Produce a real 60 fps clip plus manifest. Должны наблюдаться floor-to-wall-to-ceiling transitions. Предусмотри локальный menu worker, stop/finalize, cleanup и failure status. Протестируй lifecycle и не меняй package dependencies. Не проектируй NPC AI, не добавляй новые gameplay features.

### Промпт media engineer (после согласования контракта)

> Реализуй P1 media side: Node CLI, schema validation, run folders, import, timeline compiler, Remotion composition с титрами/captions, FFmpeg export и technical QA. Тестируй на помеченном synthetic fixture, затем используй реальный capture Unity engineer. Не создавай fake game footage и не hardcode benchmark. Все data paths должны проходить validation. Начни с silent MP4 и одного GIF/PNG, поддержи re-render без Unity.

### Промпт финального QA-агента

> Проверь указанный runId как reviewer, не исправляй данные источника. Сверь evidence с README/benchmark report и actual commit. Проверь ffprobe, decoded clips, captions/timeline и визуальные event frames. Просмотри contact sheet, затем full-resolution frames around each key event. Укажи blockers/major/minor с точным frame/time/file. Проверь отсутствие изменений в consumer package. Не выставляй human approval и не публикуй. Отчет должен различать проверенные факты и предположения.

## 21. Документация, которую должны создать агенты

- Setup.md — prerequisites, install, tool versions, optional key settings без secret values.
- CaptureGuide.md — Unity project path, меню, подготовка fixtures, CLI trigger, manual editor capture/import, failure recovery.
- Decisions.md — технические spike results, ADR decisions и known limitations.
- README Media workflow — regenerate, export, review и publish-readme dry-run.
- QA report для каждого run — provenance, gates, screenshots, issues и human approval.
- Changelog media tooling отдельно от runtime release changelog, если это не новая версия публичного UPM package.

## 22. Ссылки и статус достоверности

Изученные источники:
- [NavMesh2D README и структура репозитория](https://github.com/TonyZub/NavMesh2D) — продуктовые возможности, public benchmark summaries, размещение проекта, sample и documentation.
- [Unity RecorderController API](https://docs.unity3d.com/Packages/com.unity.recorder@5.1/api/UnityEditor.Recorder.RecorderController.html) — ориентир для Recorder orchestration; сверить документацию с установленной версией.
- [Remotion — Rendering](https://www.remotion.dev/docs/render) — CLI и варианты рендера.
- [Remotion — License and terms](https://www.remotion.dev/docs/license) — проверить применимость перед использованием.
- [FFmpeg Filters](https://ffmpeg.org/ffmpeg-filters.html) — фильтры преобразования, GIF и аудио.

Дополнительные официальные справочники для этапа P0 (проверить применимые версии):
- https://docs.unity3d.com/Manual/EditorCommandLineArguments.html
- https://ffmpeg.org/ffprobe.html
- https://www.remotion.dev/docs/
- https://elevenlabs.io/docs
- https://www.linkedin.com/help/linkedin/

Публичный README был прочитан. Содержимое AGENTS.md и CLAUDE.md не удалось получить через веб-проверку; их полное чтение в локальном checkout является обязательным первым шагом. Исходники, Unity-сцены, конкретные сигнатуры и бенчмарки в этой сессии не запускались. Предложенные имена новых классов, файлов, schema и CLI — проектное решение, а не уже существующая реализация. Версии Recorder/Remotion/Node, ограничения LinkedIn и фактическая совместимость требуют проверки на этапе P0.

**Оптимальная стратегия:** сначала гарантировать один хороший clip-to-video pipeline, затем покрыть остальные механики. Первый публичный ролик — цель, а универсальная автоматизация — инструмент для её достижения, не наоборот.
