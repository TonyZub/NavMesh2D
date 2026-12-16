# Дорожная карта Спринта 6 (Custom Ori-Style MIT 2D Asset Pack & User-Friendly Showcase)

Предыдущая веха: [Спринт 5 — Release Candidate v0.1.0](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint5.md) (`120/120` тестов зелёные).

## Цель Спринта 6
Создать собственный 100% оригинальный MIT-лицензированный 2D-ассет-пак в атмосферном не-пиксельном стиле (**Ori-inspired clean HD / bioluminescent 2D**, `128 PPU`) силами выделенной роли **`art`** (с защитными лимитами против ошибки 24 MB по опыту проекта `MagicCards`) и полностью преобразить витринную сцену `InteractiveShowcase.unity`: органические неровные платформы и склоны, модульные лестницы с реальным `TraversalKind.Ladder`, анимированные/перекрашиваемые персонажи с разными силуэтами, `Right-Click` маяк цели, World-Space бейджи над NPC и современный Canvas HUD.

---

## Очередь задач Спринта 6 (`#45–#50`)

### Волна S6-P0 — Инфраструктура роли `art` (с лимитами из `MagicCards`) и Арт/UX-спецификация
- **#45 `[harness]`** — Введение роли `art` (перенос решения проблемы лимита 24 MB из `C:\Unity\Projects\MagicCards`, зоны `Art/` в `Assets/Samples/...` и `Samples~/...`, опция `art` на доске GitHub Projects, обновление `verify_package.py` и комната `Арт` в `office`).
- **#46 `[architect]`** — Арт- и UX-спецификация витрины `docs/architecture/ShowcaseArtAndUxSpec.md` (`128 PPU`, палитра, бюджеты текстур, манифест персонажей/органических платформ/модульных лестниц/врат/маяка и UX `Click-to-Move` + Canvas HUD).

### Волна S6-P1 — Создание и импорт 2D-ассет-пака (`art`)
- **#47 `[art]`** — Персонажи Ori-style (`128 PPU`): базовый дух-проводник с раздельной перекраской и светящимися акцентами + анимации (`Idle`, `Run`, `Jump`, `Fall`, `ClimbLadder`) под `Player`/`Walker`/`Jumper`, массивный страж `HeavyBrute` (`~1.8m`) и потолочный ползун `WallCeilingCrawler` (+ зеркалирование с `.meta` в `Samples~`).
- **#48 `[art]`** — Окружение Ori-style (`128 PPU`): непрямоугольные органические платформы и склоны (`0°`, `20°`, `45°`, потолочный свод `180°`), тонкие односторонние мостки, парящая платформа-лифт, модульная лестница (`Top`/`Middle`/`Bottom`), рунические врата-шлюз, кристалл-линк, маяк цели `TargetBeacon` и многослойный фон пещеры (+ зеркалирование с `.meta` в `Samples~`).

### Волна S6-P2 — Пересборка `InteractiveShowcase.unity` и нового UX (`unity`)
- **#49 `[unity]`** — Сборка обновлённой `InteractiveShowcase.unity`: подключение анимированных спрайтов персонажей, органического рельефа с `PolygonCollider2D`, модульных лестниц с `TraversalKind.Ladder` (для игрока `W/S` и NPC), `Right-Click` маяка цели (`Move To Beacon`), парящих World-Space бейджей над NPC, современного Canvas HUD и камеры `Overview / Follow Player + Zoom` (+ синхронизация `Samples~/InteractiveShowcase/`).

### Волна S6-P3 — Финальный QA Gate ассет-пака и витрины (`qa`)
- **#50 `[qa]`** — Верификация бюджета размеров PNG, целостности GUID / `verify_package.py`, отсутствия `Missing Sprite` и PlayMode-тесты обновлённой `InteractiveShowcase.unity` (включая подъём/спуск по лестницам `Ladder`, органические склоны, `TargetBeacon`, шлюз, лифт и `0 B GC/frame` в ядре).
