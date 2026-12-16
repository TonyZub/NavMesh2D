# Benchmark Scenario: M3_AgentSteadyStateFollowing

Воспроизводимый базовый PlayMode-сценарий (M3 / Спринт 3) для измерения покадровой нагрузки CPU и аллокаций памяти при установившемся (steady-state) следовании по маршруту для **10** и **100** активных агентов `NavigationAgent2D` + `KinematicSurfaceAdapter2D` (без `Rigidbody2D`).

## Параметры генерации

- **Test Class / Method:** `PlatformNavigation2D.Tests.PlayMode.NavigationAgent2DPlayModeTests.Benchmark_M3SteadyStatePathFollowing_10And100Agents_ZeroGcBytesPerFrame`
- **Сцена:** плоская запечённая платформа шириной `80` world units (`NavigationSurface2D` + `NavigationBakeAsset2D` + `NavigationWorld2D`), профиль `AgentProfile.DefaultGroundWalker`.
- **Агенты:** `10` и `100` активных экземпляров `NavigationAgent2D` + `KinematicSurfaceAdapter2D` (`MoveSpeed = 0.5`), распределённых на левой стороне платформы и движущихся к цели `(35, 0)`.
- **Шаг симуляции:** `deltaTime = 1/60 s` (`NavigationAgent2D.ManualTick(deltaTime)` выполняет полный оркестратор `Update()`: `CheckGraphInvalidation -> ProcessScheduledRepath -> StepPathFollowing -> IMovementAdapter2D.MoveAlongSurface`).

## Протокол замера

- **Warmup:** `NavigationWorld2D.Warmup(agentType)` + `120` кадров движения для всех агентов (инициализация путей, буферов и JIT).
- **Очистка GC перед серией:** `GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();`.
- **Измеряемая серия:** `300` последовательных кадров `ManualTick` по всем агентам; время каждого кадра фиксируется через `Stopwatch.GetTimestamp()`, суммарные аллокации — через `GC.GetAllocatedBytesForCurrentThread()`.
- **Жёсткий инвариант DoD (разд. 2 и 16 плана):** `totalGC == 0 B` (**`0 B/frame`**).
