# QA & Verification — Platform Navigation 2D

Документация по тестированию, инвариантам качества и бенчмаркингу UPM-пакета `com.platformnavigation2d`.

## Документы

- [BenchmarkMethodology.md](BenchmarkMethodology.md) — регламент замеров производительности и памяти для вех **M0–M5** (warmup, `median`/`p95`/`p99`, `GC bytes`, условия среды).
- [Sprint1_Verification_Report.md](Sprint1_Verification_Report.md) — финальный отчёт верификации Sprint 1 DoD (48/48 EditMode/PlayMode тестов, 5 Golden Scenes, M0 Benchmark Baseline).
- [Sprint2_Verification_Report.md](Sprint2_Verification_Report.md) — финальный отчёт верификации Sprint 2 DoD / M1.2 + M2 (73/73 EditMode/PlayMode тестов, Dijkstra-оракул, 6 Golden Scenes x 4 профиля, M2 Benchmark Baseline 0 B GC/query).
- [Sprint3_Verification_Report.md](Sprint3_Verification_Report.md) — финальный отчёт верификации Sprint 3 DoD / M3 + `#13` Showcase (94/94 EditMode/PlayMode тестов, OffMeshLink/TraversalStateMachine, `InteractiveShowcase.unity`, M3 Benchmark 10/100 агентов `0 B GC/frame`).
- [Sprint4_Verification_Report.md](Sprint4_Verification_Report.md) — финальный отчёт верификации Sprint 4 DoD / M4 Dynamic World (107/107 EditMode/PlayMode тестов, мульти-островной Dijkstra-оракул, `Golden_08_DynamicPlatformsAndDoors.unity`, M4 Benchmark `0 B GC` на Idle/DoorToggle/IslandMove/A*).
- [ReleaseCandidate_0.1.0_Report.md](ReleaseCandidate_0.1.0_Report.md) — финальный сертификат приёмки Release Candidate `v0.1.0` / M5 (120/120 EditMode/PlayMode тестов, `PathRequestScheduler`, `Navigation2DWindow`, масштабирование `10/100/500/1000` агентов с `0 B GC/frame`, всплеск `500` запросов `Immediate` vs `Scheduled(32)` `12.71×` снижение пика, аудит `verify_package.py` PASS).
- [Sprint6_Showcase_Verification_Report.md](Sprint6_Showcase_Verification_Report.md) — финальный отчёт верификации Спринта 6 (125/125 EditMode/PlayMode тестов, аудит 24 Ori-style спрайтов `128 PPU` и 1:1 зеркала `Samples~/`, `TraversalKind.Ladder` подъём/спуск, органические склоны `PolygonCollider2D`, `TargetBeacon`, uGUI HUD и бейджи, `0 B GC`, `verify_package.py` и `crew scan-secrets` PASS).
- [Sprint7_Polish_Verification_Report.md](Sprint7_Polish_Verification_Report.md) — финальный отчёт верификации Спринта 7 (130/130 EditMode/PlayMode тестов, аудит альфа-ореолов, панорамный фон, прилегание 9 коллайдеров платформ к арту `<= 0.085 м`, Idle/плавность игрока по склону 20° + пойман и исправлен баг `UpdateGroundState` в `6ed47dd`, полный цикл `Ladder_TopHatch` с `PlatformEffector2D`).
- [Showcase_FPS_Drops_Investigation.md](Showcase_FPS_Drops_Investigation.md) — живое PlayMode-профилирование `InteractiveShowcase.unity` и QA Gate Спринта 8 (`#54`–`#59`): `Before vs After` (`PathCalc` `305–370 → 35–40`, `-88.5%`; `Navigation2DWindow` `-21%..-44%` ms и `-34%..-63%` GC; Unlit `Sprites/Default ×45` `-35%..-48%` draw calls/batches и `-43%` URP GC; `134/134` EditMode/PlayMode тестов PASS).
- [MediaPipeline_Launch001_QA_Report.md](MediaPipeline_Launch001_QA_Report.md) — независимый Technical & Visual QA Gate (`#67` + перепроверка Спринта 10 `#70`) релиза медиа-конвейера `launch-001` (`ffprobe`/`ffmpeg -xerror` мастер-MP4 `1920×1080` `30/1` CFR `1740 f` silent, `captions.en.srt`, `13/13` README GIF/PNG `17.23 MiB <= 20 MiB`, `16/16` SHA-256 `provenance.json`, `11/11` пунктов §15.2 с `0` blocker/major/minor, `20/20` `vitest` + `142/142` тестов Unity 6, `humanApproval: pending`).
- Связанные спецификации:
  - [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md) (разд. 10, 13, 14, 16)
  - [CodingStandards.md](../architecture/CodingStandards.md) (разд. 9 — стандарты тестов и бенчмарков)
  - [AssemblyLayout.md](../architecture/AssemblyLayout.md) (разд. 4.4–4.5 — тестовые `.asmdef`)
  - [ADR-001](../adr/ADR-001-coordinate-spaces.md), [ADR-002](../adr/ADR-002-surface-graph-and-spans.md), [ADR-003](../adr/ADR-003-agent-orientation-and-gravity.md)

## Тестовые сборки пакета

| Сборка | Путь | Назначение |
|---|---|---|
| `PlatformNavigation2D.Tests.EditMode` | `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/` | Быстрые детерминированные тесты без запуска PlayMode: границы слоёв, нормализация геометрии, инварианты графа, A* vs Dijkstra-оракул, fuzz/property-based тесты, валидация Editor. |
| `PlatformNavigation2D.Tests.PlayMode` | `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/` | Runtime-сценарии в Unity: lifecycle компонентов, агенты с/без `Rigidbody2D`, traversal state machine, отмена mid-jump, динамические платформы и additive scenes. |

## Запуск тестов в Unity 6

- **Внутри репозитория разработки:** пакет встроен в `NavMesh2D/Packages/com.platformnavigation2d/` (embedded package), поэтому Unity Test Framework (`1.6.0`) автоматически обнаруживает сборки `PlatformNavigation2D.Tests.EditMode` и `PlatformNavigation2D.Tests.PlayMode` без изменений `Packages/manifest.json`.
- **Во внешнем проекте-потребителе:** для включения пакетных тестов в Test Runner добавить в `Packages/manifest.json` проекта:
  ```json
  "testables": [
    "com.platformnavigation2d"
  ]
  ```
- **Критерий приёмки QA:** любой тестовый прогон считается подтверждённым только после фактического выполнения в Unity (`Test Runner` / `unityEditorMCP`) с проверкой `read_console` (`0 errors`, `0 warnings`).
