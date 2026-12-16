# Дорожная карта Спринта 6 (Custom Ori-Style MIT 2D Asset Pack & User-Friendly Showcase) — ЗАВЕРШЁН (PASS, 125/125 тестов, 1.40 MB Art Pack)

Предыдущая веха: [Спринт 5 — Release Candidate v0.1.0](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint5.md) · Отчёт верификации Спринта 6: [Sprint6_Showcase_Verification_Report.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/qa/Sprint6_Showcase_Verification_Report.md) · Каталог ассет-пака: [InteractiveShowcase_ArtPack.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/art/InteractiveShowcase_ArtPack.md).

---

## Выполненные задачи Спринта 6 (`#45–#50`)

### Волна S6-P0 — Инфраструктура роли `art` (с защитой 24 MiB из `MagicCards`) и Арт/UX-спецификация
- [x] **#45 `[harness]`** (`Done`, `7d3a620`) — Роль `art` с жёстким хуком `read_file > 350 KB` в `project_rules.py`, утилитой `.claude/crew/tools/art_preview.py`, проверкой синхронности `Art/` и лимита `PNG <= 2 MB` в `verify_package.py`, опцией `Role = art` на доске и комнатой `Арт` в `office`.
- [x] **#46 `[architect]`** (`Done`, `8c34cf1`) — Спецификация `docs/architecture/ShowcaseArtAndUxSpec.md` (`128 PPU`, Ori-inspired bioluminescent 2D, 24 ассета и контракт нового UX).

### Волна S6-P1 — Создание и импорт Ori-Style 2D-ассет-пака (`art`)
- [x] **#47 `[art]`** (`Done`, `4ab6cde`) — 4 спрайт-листа персонажей (`52` нарезанных суб-спрайта, `128 PPU`, `518.9 KB`): двухслойный дух `Spirit_Body` + `Spirit_EyesGlow` (`Idle/Run/Jump/Fall/Climb`), крупный голем `HeavyBrute` (`~1.80m`) и ползун `WallCeilingCrawler`.
- [x] **#48 `[art]`** (`Done`, `eee256f`) — 20 ассетов окружения и UI (`128 PPU`, `885 KB`; суммарный вес всего пака `Art/` — **`1.40 MB`**): органические платформы и склоны (`0°/20°/45°`), потолочный свод (`180°`), односторонние мостки, рунический лифт + док-пилоны, модульная лестница (`Top`/`Middle`/`Bottom`), врата, пады линков, маяк `TargetBeacon` и 3-слойный пещерный фон.

### Волна S6-P2 — Пересборка `InteractiveShowcase.unity` и нового UX (`unity`)
- [x] **#49 `[unity]`** (`Done`, `20a8a99`) — Пересборка `InteractiveShowcase.unity` (+ синхронизация `Samples~/InteractiveShowcase/`): двухслойные аниматоры персонажей, органические неровные полигоны, модульные лестницы `SampleLadder2D` (`TraversalKind.Ladder` для NPC и `W/S` у игрока), `Right-Click` маяк `SampleTargetBeacon2D`, бейджи `SampleNpcWorldBadge2D`, `uGUI` Canvas HUD и камера `SampleShowcaseCamera2D` (`Overview / Follow + Zoom`).

### Волна S6-P3 — Финальный QA Gate ассет-пака и витрины (`qa`)
- [x] **#50 `[qa]`** (`Done`, `343c74f`) — Финальный QA Gate Спринта 6: **`125/125` тестов зелёные** (`103` EditMode + `22` PlayMode), `0` Missing Sprites/Scripts, `verify_package.py` и `crew scan-secrets` — `0` ошибок.
