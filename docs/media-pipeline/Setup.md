# Platform Navigation 2D — Media Production Setup Guide

**Назначение:** локальная установка, конфигурация и проверка окружения для автоматизированного медиа-конвейера (`Unity Recorder` + `Node/TypeScript CLI` + `Remotion` + `FFmpeg`/`FFprobe`).  
**Связанные документы:** [NavMesh2D_Automated_Media_Production_Plan.md](NavMesh2D_Automated_Media_Production_Plan.md), [Decisions.md](Decisions.md), [CaptureGuide.md](CaptureGuide.md)

---

## 1. Требования к окружению и зафиксированный стек (`P0`)

Основная проверенная платформа: **Windows 10/11 с рабочим GPU и установленным Unity Editor**.

| Компонент | Проверенная / закреплённая версия | Где зафиксировано | Примечания |
|---|---|---|---|
| **Unity Editor** | `6000.3.10f1` (`e35f0c77bd8e`) | `NavMesh2D/ProjectSettings/ProjectVersion.txt` | Лицензия Unity, рабочий GPU (без `-nographics`) |
| **Unity Recorder** | `com.unity.recorder@5.1.8` | `NavMesh2D/Packages/manifest.json` и `packages-lock.json` | **Только dev-проект!** В `com.platformnavigation2d/package.json` не добавляется |
| **Node.js & npm** | `Node.js 20.17.0` (`npm 10.8.3`) | `MediaProduction/.node-version` и `package.json` (`>=20.17.0 <21.0.0`) | Устанавливать зависимости строго через `npm ci` |
| **Remotion** | `4.0.550` (exact pin) | `MediaProduction/package.json` + `package-lock.json` | `remotion`, `@remotion/cli`, `@remotion/renderer`, `@remotion/bundler`; Chromium скачивается Remotion локально |
| **FFmpeg & FFprobe** | `9.1` (`full_build`) | `MediaProduction/media.local.json` или `PATH` | Обязательны кодек `libx264` и фильтры `palettegen`, `paletteuse` |
| **Локальные шрифты** | `Inter` + `JetBrains Mono` (SIL OFL 1.1) | `MediaProduction/remotion/public/fonts/` | Подключаются через `staticFile()`, **без CDN / Google Fonts** |
| **Свободный диск** | `>= 5 GiB` | `MediaProduction/config/pipeline.json` (`doctor.minFreeDiskGiB`) | Для сырых 60 FPS клипов, кэша Remotion и рендеров |

### Лицензионные границы (важно перед переиспользованием)
- Пакет `Platform Navigation 2D` распространяется под **MIT License**, однако внешние инструменты медиа-конвейера имеют собственные лицензии и **не** входят в UPM-пакет:
  - **Remotion** — source-available (**Remotion Free License** бесплатна для индивидуальных разработчиков, некоммерческих проектов и коммерческих команд **до 3 человек**; для коммерческих организаций **4+ человек** требуется Remotion Company License).
  - **Unity Recorder** — Unity Companion License / Unity Package Distribution License (dev tooling only).
  - **Шрифты** (`Inter`, `JetBrains Mono`) — SIL Open Font License 1.1 (тексты лицензий лежат рядом в `MediaProduction/remotion/public/fonts/`).

---

## 2. Пошаговая установка

### Шаг 1. Установка FFmpeg и FFprobe (Windows)
Установите полную сборку `FFmpeg` с поддержкой `libx264`, `palettegen` и `paletteuse`, например через WinGet:

```powershell
winget install --id Gyan.FFmpeg -e
```

Откройте **новое** окно PowerShell (чтобы обновился `PATH`) и проверьте версии и кодеки:

```powershell
ffmpeg -version | Select-Object -First 2
ffprobe -version | Select-Object -First 2
ffmpeg -hide_banner -encoders | Select-String "libx264"
ffmpeg -hide_banner -filters | Select-String "palettegen|paletteuse"
```

### Шаг 2. Установка зависимостей `MediaProduction/`
Перейдите в рабочую папку медиа-конвейера и установите закреплённые пакеты:

```powershell
Set-Location MediaProduction
npm ci
```

> **Правило:** не запускайте `npx remotion@latest` — все команды должны использовать локально установленные exact versions из `package-lock.json`.

### Шаг 3. Настройка локальных путей (`media.local.json` или env)
Скопируйте шаблон `MediaProduction/media.local.example.json` в gitignored файл `MediaProduction/media.local.json`:

```powershell
Copy-Item MediaProduction/media.local.example.json MediaProduction/media.local.json
```

Укажите реальные пути вашей машины в `MediaProduction/media.local.json`:

```json
{
  "unityEditorPath": "C:\\Program Files\\Unity\\Hub\\Editor\\6000.3.10f1\\Editor\\Unity.exe",
  "ffmpegPath": "ffmpeg",
  "ffprobePath": "ffprobe"
}
```

Альтернативно (и с более высоким приоритетом над `media.local.json`) можно задать переменные окружения:
- `UNITY_EDITOR_PATH`
- `FFMPEG_PATH`
- `FFPROBE_PATH`

### Шаг 4. Опциональная озвучка (P5, не требуется для v1)
Первая версия ролика собирается **без озвучки (`--voice none`)** с крупными читаемыми английскими субтитрами и файлом `captions.en.srt` — никаких API-ключей для работы v1 не требуется.

Если на этапе `P5` подключается облачный TTS-провайдер (например ElevenLabs):
- передавайте секретный ключ **исключительно через переменную окружения / системное хранилище секретов** (например в текущей сессии PowerShell, не сохраняя в файлы репозитория);
- **строго запрещено** записывать любые ключи в `media.local.json`, JSON-конфиги, ассеты Unity, логи, `README.md` и Git.

### Шаг 5. Проверка dev-проекта Unity
Откройте `NavMesh2D/` в Unity `6000.3.10f1`:
1. Убедитесь, что `com.unity.recorder@5.1.8` разрешён в Package Manager (`NavMesh2D/Packages/manifest.json` + `packages-lock.json`) и в Console **0 ошибок компиляции**.
2. Проверьте, что потребительский пакет не нарушен:

```powershell
python .github/scripts/verify_package.py
```

---

## 3. Проверка окружения (`doctor`, `plan`, `smoke`, тесты)

Выполняйте команды из директории `MediaProduction/`:

```powershell
# 1. Проверка Node, FFmpeg/FFprobe, Unity, диска, 8 JSON-схем v1 и Remotion + шрифтов
npm run media -- doctor
npm run media -- doctor --json

# 2. Префлайт-проверка pipeline.json и компиляции всех JSON-схем v1
npm run media -- plan

# 3. TypeScript typecheck и unit-тесты (paths, spawn, frameMath, JSON Schema v1)
npm run typecheck
npm test

# 4. Воспроизводимый P0 smoke-рендер (синтетический 60 FPS клип -> 30 FPS MP4, GIF, PNG, contact-sheet.jpg)
npm run media -- smoke
```

Ожидаемый результат: `doctor`, `plan`, `typecheck`, `test` и `smoke` завершаются с кодом `0`, а временные артефакты складываются в gitignored `MediaProduction/work/p0-smoke/`.

---

## 4. Справочник команд CLI и кодов выхода

Единая точка входа: `npm run media -- <command> [options]` (рабочая папка `MediaProduction/`).

| Команда | Статус | Назначение |
|---|---|---|
| `doctor [--json]` | **Готово (`P0`)** | Проверяет Node, FFmpeg/FFprobe (`libx264`, `palettegen`, `paletteuse`), Unity, диск (`>= 5 GiB`), JSON-схемы v1, Remotion и локальные OFL-шрифты |
| `plan [--json]` | **Готово (`P0`)** | Валидация конфигов и JSON-схем v1 без изменения сцен и файлов |
| `smoke [--json]` | **Готово (`P0`)** | Синтетический smoke-прогон Remotion `1920×1080@30` + FFmpeg (`MP4`, `GIF`, `PNG`, `contact-sheet.jpg`) |
| `capture --demo <id>\|--all --run <runId>` | `P1–P2` | Запуск/синхронизация захвата Unity из `NavMesh2D/Recordings/<runId>/` в `MediaProduction/work/<runId>/` |
| `import --run <runId> --demo <id> --file "<path>"` | `P1–P2` | Резервный импорт (Вариант Б) ручного Editor-клипа или PNG с проверкой `ffprobe` и записью provenance |
| `voice --run <runId> --provider none` | `P1 / P5` | Подготовка аудиодорожки (`none` по умолчанию; локальный/облачный TTS на этапе P5) |
| `timeline --run <runId> --storyboard launch.en` | `P1 / P3` | Сборка `timeline.resolved.json`, `render-props.json` и `captions.en.srt` с целочисленными кадрами |
| `render --run <runId> --target linkedin --voice none` | `P1 / P3` | Рендер Remotion master + экспорт LinkedIn MP4 (`H.264`, `yuv420p`, TV-range BT.709, `30 FPS` CFR) |
| `export --run <runId> --target readme` | `P1 / P4` | Экспорт README GIF (`palettegen`/`paletteuse` из оригиналов) и точных PNG-кадров |
| `qa --run <runId>` | `P1 / P4` | Технические гейты `ffprobe`/`ffmpeg -f null`, генерация `contact-sheet` и QA-отчёта |
| `build --run <runId> --storyboard launch.en --voice none` | `P1–P4` | Полная цепочка `plan → capture/import → voice → timeline → render → export → qa` (при отсутствии ручного клипа возвращает код `6`) |
| `approve --run <runId>` | `P4` | Только ручное подтверждение владельца после визуального просмотра (привязывается к SHA-256 выходов) |
| `publish-readme --run <runId> [--dry-run]` | `P4` | По умолчанию `--dry-run`: готовит копирование утверждённых файлов в `docs/media/` и diff блока `<!-- media-pipeline:start -->` … `<!-- media-pipeline:end -->` без `git commit`/`push` |

### Коды выхода CLI
- **`0`** — успех
- **`2`** — ошибка конфигурации, JSON-схемы или preflight (`doctor`/`plan`)
- **`3`** — ошибка захвата Unity или провал обязательных `expectations`
- **`4`** — ошибка зависимости, рендера Remotion, FFmpeg или недоступного TTS
- **`5`** — отклонено машинными гейтами QA
- **`6`** — требуется ручное действие или импорт (`waiting_for_import`)

---

## 5. Git-гигиена и защита контекста AI-агентов

- **Игнорируется Git (`.gitignore`):** `NavMesh2D/Recordings/`, `MediaProduction/node_modules/`, `MediaProduction/work/`, `MediaProduction/output/`, `MediaProduction/media.local.json`, `MediaProduction/.remotion/`, `MediaProduction/remotion/public/_staging/`.
- **В Git хранятся:** код, конфиги, lockfiles, JSON-схемы, локальные OFL-шрифты, документация `docs/media-pipeline/` и только утверждённые компактные README-медиа в `docs/media/` (бюджет `<= 20 MB` суммарно; отдельный GIF `<= 4 MB`, `overview.gif <= 6 MB`).
- **Проверка перед коммитом / пушем:** `python .github/scripts/verify_package.py` и `crew scan-secrets`.
- **Ограничение `24 MiB` для AI-агентов (`project_rules.py`):** запрещено читать видео/аудио и изображения `> 350 КБ` через `read_file`; используйте `ffprobe` и лёгкие JPEG-превью (`<= 768 px`, `<= 250 КБ`) через `ffmpeg` или `python .claude/crew/tools/art_preview.py preview "<path>"`.

---

## 6. Устранение неполадок установки

| Симптом | Причина | Решение |
|---|---|---|
| `ffmpeg` / `ffprobe` не найдены после `winget install` | Текущее окно терминала держит старый `PATH` | Откройте новый терминал или укажите полные пути `ffmpegPath` / `ffprobePath` в `MediaProduction/media.local.json` |
| Ошибка `FFmpeg 9.1`: `Unrecognized option 'vsync'` | Флаг `-vsync 0` удалён в FFmpeg 9.1 | Используйте `-fps_mode vfr` для точного извлечения кадров (`select=eq(n\,N)`) — уже зашито в CLI |
| Видео выходит в `yuvj420p` вместо `yuv420p` | Remotion master выдаёт full-range JPEG-YUV | Применяйте явный фильтр `scale=out_range=tv:out_color_matrix=bt709,format=yuv420p` и `-pix_fmt yuv420p -color_range tv` |
| Remotion падает по памяти или таймауту Chromium | Высокая concurrency на слабой/загруженной машине | Повторите рендер с пониженной concurrency; убедитесь, что свободны RAM и `>= 5 GiB` диска |
| `verify_package.py` сообщает о сторонней зависимости | `com.unity.recorder` по ошибке добавлен в `package.json` пакета | `com.unity.recorder` должен быть **только** в `NavMesh2D/Packages/manifest.json`; верните `NavMesh2D/Packages/com.platformnavigation2d/package.json` к `com.unity.modules.physics2d: 1.0.0` |
