# Дорожная карта Спринта 8 (Оптимизация FPS, дебаунса A* и frame-pacing витрины `InteractiveShowcase`)

Предыдущая веха: [Спринт 7 — Визуальный и геймплейный полишинг `InteractiveShowcase`](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/tasks/roadmap-sprint7-polish.md).
Базовое исследование и замеры: [Showcase_FPS_Drops_Investigation.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/qa/Showcase_FPS_Drops_Investigation.md).

## Цель Спринта 8
Устранить ощутимые просадки FPS и регулярные микрофризы при беге и прыжках главного героя в `InteractiveShowcase`:
1. **Дебаунс A\* в `RepathScheduler` при `Unreachable` / `InvalidGoal`:** убрать обход `MinRepathIntervalSeconds` при `hasValidPath == false`, вызывавший `150×` шторм A\* (`~148` запросов/сек) во время прыжков игрока в режиме `ChasePlayer`.
2. **Плавный frame-pacing, синхронизация камеры и лёгкий Unlit-рендеринг витрины:** перевести `SampleShowcaseCamera2D` с неклампированного `Time.unscaledDeltaTime` на `Mathf.Min(Time.deltaTime, 0.05f)` в фазе с интерполяцией `Rigidbody2D`, включить `vSyncCount = 1` (и полное разрешение текстур `globalTextureMipmapLimit = 0`) в `QualitySettings` против `~700 FPS` GC-трэшинга URP RenderGraph (`21 МБ/с` → `GC.Collect` каждые `1.2 с`), а также перевести все `45` спрайтов витрины с `Sprite-Lit-Default` (при `0` `Light2D`) на Unlit.
3. **Нулевой оверхед окна `Navigation 2D` в PlayMode:** закэшировать `IsBakeStale` и форматированные строки в `Navigation2DWindow` по `GeometryVersion` / `Revision` без пересчёта хэша коллайдеров на каждый `OnGUI`.
4. **Повторное живое профилирование и автотесты (`Before / After`):** автотест на дебаунс `RepathScheduler` + контрольный замер `MainThread`, `GC/frame`, числа A\*-запросов и спайков в живом Unity 6 PlayMode.

---

## Очередь задач Спринта 8 (`#54–#57`)
- **#54 `[core]`** — Исправить обход `MinRepathIntervalSeconds` при `hasValidPath == false` в `RepathScheduler.ShouldRepathNow`.
- **#55 `[editor]`** — Закэшировать `IsBakeStale` и строки UI во вкладке `Surfaces & Baking` окна `Navigation2DWindow` (исключить пересчёт `ComputeCurrentSourceHash` и аллокации строк на каждый `OnGUI`).
- **#56 `[unity]`** — Синхронизировать `SampleShowcaseCamera2D` (`Mathf.Min(Time.deltaTime, 0.05f)`), настроить `vSyncCount = 1` и полное качество текстур в `QualitySettings.asset`, перевести спрайты `InteractiveShowcase` и префабов с `Sprite-Lit-Default` на Unlit (+ синхронизировать `Samples~`).
- **#57 `[qa]`** — Юнит-тесты дебаунса `RepathScheduler` для `Unreachable`/`InvalidGoal`, повторный замер `Before / After` в живом PlayMode Unity 6 (`Showcase_FPS_Drops_Investigation.md`) и полный прогон всех EditMode/PlayMode тестов.
