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

## Очередь задач Спринта 8 (`#54–#59`) — ЗАВЕРШЕН (`134/134` тестов зелёные)
- [x] **#54 `[core]` (`Done`, `adbdbf6`)** — Исправить обход `MinRepathIntervalSeconds` при `hasValidPath == false` в `RepathScheduler.ShouldRepathNow`.
- [x] **#55 `[editor]` (`Done`, `281351a`)** — Закэшировать `IsBakeStale` и строки UI во вкладке `Surfaces & Baking` окна `Navigation2DWindow` (`0.137 µs/call`, `0 B GC`).
- [x] **#56 `[unity]` (`Done`, `8a6b98f`)** — Синхронизировать `SampleShowcaseCamera2D` (`Mathf.Min(Time.deltaTime, 0.05f)`), настроить `vSyncCount = 1` и пресет `High` (`globalTextureMipmapLimit = 0`) в `QualitySettings.asset`, перевести все `45` спрайтов сцены и `8` спрайтов префабов на Unlit `Sprites-Default` (`-48%` батчей, `-43%` GC/кадр, `0` спайков `GC.Collect`).
- [x] **#58 `[core]` (`Done`, `d013d3c`)** — Добавить `RepathScheduler.RequestDebouncedRepath()` для дебаунснутых проверок разблокировки без сброса при стационарном `SetDestination`.
- [x] **#59 `[unity]` (`Done`, `9c5297b`)** — Перевести ветку `waitingForUnblock` в `NavigationAgent2D.CheckGraphInvalidation` с `ForceRepath()` на `RequestDebouncedRepath()` без ложного `PathInvalidated` и выровнять `_minRepathIntervalSeconds = 0.25` у NPC витрины.
- [x] **#57 `[qa]` (`Done`, `e1d4a4b`)** — 4 регрессионных автотеста + живой замер `Before / After` в PlayMode Unity 6 (`305–370 → 35–40` A\* за `2.5 с`, макс. кадр `11.08 → 2.05 мс`, `134/134` PASS). Отчёт: [Showcase_FPS_Drops_Investigation.md](file:///C:/Unity/Projects/NavMesh2D/NavMesh2D/docs/qa/Showcase_FPS_Drops_Investigation.md).
