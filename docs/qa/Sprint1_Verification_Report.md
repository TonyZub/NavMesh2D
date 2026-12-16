# Sprint 1 Verification Report — Geometry Foundation (DoD Gate)

**Дата:** `2026-12-16`  
**Задача:** `#12` (финальный QA-гейт Спринта 1)  
**Среда проверки:** Unity `6000.3.10f1` (`WindowsEditor`), Unity Test Framework `1.6.0`, прогон через `unityEditorMCP`  
**Проверяемый baseline кода:** коммит `a49f620` (`Core/Geometry` #8–#9, `Unity` + 5 Golden Scenes #10, `Editor/Debug` #11)  
**Вердикт Sprint 1 DoD:** **PASS (100% тестов зелёные, 0 ошибок и предупреждений в консоли)**

---

## 1. Сводка прогона тестов в Unity 6

| Сборка | Режим | Всего | Passed | Failed | Skipped | Консоль (`error`/`warning`) |
|---|---|---:|---:|---:|---:|---|
| `PlatformNavigation2D.Tests.EditMode` | EditMode | 46 | **46** | 0 | 0 | 0 / 0 |
| `PlatformNavigation2D.Tests.PlayMode` | PlayMode | 2 | **2** | 0 | 0 | 0 / 0 |
| **Итого** | **EditMode + PlayMode** | **48** | **48** | **0** | **0** | **0 / 0** |

### Состав EditMode-набора (`Tests/EditMode/`)
- `PackageAssemblySmokeTests` (6 тестов): identity-константы `Core`/`Unity`/`Editor`, проверка ациклических границ сборок (`Core` без `Unity`/`Editor`/`Samples`/`UnityEditor`, `Unity` без `Editor`/`Samples`/`UnityEditor`, `Editor` без `Samples`).
- `Geometry/SurfaceOrientationMathTests` (6 тестов): эталонные углы ADR-003 `0° / 20° / 45° / 90° / 135° / 180°`, нестандартная/немасштабированная гравитация, крайние значения `dot == ±1` без `NaN`, `ArgumentException` при нулевых/неконечных векторах, классификация `SurfaceBand` (`Floor`/`Wall`/`Ceiling`).
- `Geometry/ContourNormalizationTests` (9 тестов): разворот CW -> CCW, внутренние отверстия (`holes`) и 3-уровневая вложенность (`even-odd`), epsilon-merge близких вершин (включая wrap-around), удаление нулевых рёбер и диагностика `DegenerateContour`, слияние почти коллинеарных сегментов с сохранением реальных выступов, детерминизм при циклическом сдвиге вершин и перестановке контуров, диагностика `SelfIntersection`, property-based/fuzz тест на 40 случайных звёздчатых полигонах (`seed=20260416`) с проверкой всех 7 инвариантов ADR-002.
- `Geometry/GeometryExtractorTransformAndFilterTests` (11 тестов): `offset`, поворот `30°`, неравномерный scale, отражённые масштабы (`scale.x < 0`, `scale.y < 0`, оба `< 0`, 5 параметризованных комбинаций для `Box` и `Polygon`), зеркальная иерархия родителя с внутренним отверстием, диагностика `DegenerateTransform` на нулевом scale и `NaN`, фильтрация `IsEnabled`/`IsTrigger`/`LayerMask`, детерминизм при повторном запуске и перемешивании источников, `OneWayEffectorInfo`.
- `Geometry/GoldenScenesValidationTests` (11 тестов): сквозная валидация всех 5 Golden Scenes (по 2 прогона на сцену, 0 диагностик, все 7 инвариантов ADR-002, проверка неинвертированных нормалей отверстий и детерминизма) + 5 сцено-специфичных проверок + тест `Collider2DSourceAdapter` на живых `PolygonCollider2D`/`BoxCollider2D`.
- `Geometry/GeometryExtractionBenchmarkTests` (1 тест, категория `Benchmark`): воспроизводимый M0 baseline сложного полигона 224 вершины с отверстием.
- `Debug/SurfaceDebugGizmoTests` (2 теста): clamping/безопасность `SurfaceDebugSettings` и distance culling в `SurfaceSpanGizmoRenderer`.

---

## 2. Валидация 5 Golden Scenes (`NavMesh2D/Assets/Scenes/Golden/`)

| Сцена | Проверяемый сценарий | Диагностики | Инварианты ADR-002 | Детерминизм | Статус |
|---|---|---:|---|---|---|
| `Golden_01_SlopeRamp.unity` | Углы `0°`, `20°`, `45°`, `90°` по ADR-003 | 0 | PASS | 100% (bitwise) | **PASS** |
| `Golden_02_ConcaveCave.unity` | Внутреннее отверстие (`IsHoleBoundary`), пол (`~0°`) и потолок (`~180°`) пещеры с нормалями внутрь полости | 0 | PASS | 100% (bitwise) | **PASS** |
| `Golden_03_CeilingLoop.unity` | Полная петля `Floor (0°)` -> `Wall (90°)` -> `Ceiling (180°)` | 0 | PASS | 100% (bitwise) | **PASS** |
| `Golden_04_NarrowPassage.unity` | Несколько противостоящих контуров узкого прохода и дымохода (`0°`/`90°`/`180°`) | 0 | PASS | 100% (bitwise) | **PASS** |
| `Golden_05_DisconnectedPlatforms.unity` | >= 6 островов, включая `offset`, поворот, неравномерный scale, `scale.x < 0`, `scale.y < 0` и двойное отражение родителя | 0 | PASS | 100% (bitwise) | **PASS** |

---

## 3. M0 Benchmark Baseline

Подробный протокол и отчёт: [Benchmarks/results/M0_Baseline_2026-12-16.md](../../Benchmarks/results/M0_Baseline_2026-12-16.md) (сценарий [M0_ComplexPolygon224v](../../Benchmarks/scenarios/M0_ComplexPolygon224v.md)).

- **Вход:** сложный невыпуклый полигон с отверстием (`160 + 64 = 224` вершины, отражённый scale `(-1.2, 1.1)` -> `223` spans).
- **Условия:** Unity `6000.3.10f1` Editor (`Mono`), i7-14700KF / 31.9 GB RAM / Windows 11 Pro, `seed=20260001`, `60` warmup + `500` measured runs.
- **Результаты:** `p50 = 0.9284 ms`, `p95 = 1.5448 ms`, `p99 = 3.8142 ms`, **`totalGC = 0 B` (`0 B/run`)**.

---

## 4. Наблюдения QA и критерии Sprint 1 DoD

1. **Критерии Sprint 1 DoD (разд. 17 плана):**
   - Проект открывается и компилируется в Unity `6000.3.10f1` без ошибок и предупреждений — **подтверждено**.
   - Геометрические тесты (включая winding, holes, mirrored transforms, углы `0°/20°/45°/90°/180°`, фильтрацию, fuzz и детерминизм) и 5 Golden Scenes проходят 100% зелено — **подтверждено (48/48)**.
   - Архитектурные границы (`Core` без `UnityEngine.Object`/`Collider2D`/`UnityEditor`, `Unity` без `Editor`/`Samples`) и отсутствие pathfinding до готовности geometry foundation — **подтверждено**.
   - Зафиксирован воспроизводимый M0 Benchmark Baseline с `0 B` steady-state GC — **подтверждено**.
2. **Неблокирующая заметка по эргономике C# 9 API (для M2 / `core` & `architect`):**
   - В `ContourNormalizer.Normalize` и `GeometryExtractor2D.Extract` одновременное наличие перегрузок `(ReadOnlySpan<T>, ...)` и `(IReadOnlyList<T>, ...)` при передаче массива `T[]` в C# 9.0 вызывает неоднозначность перегрузки (`CS0121`), требуя явного `.AsSpan()` или приведения к `IReadOnlyList<T>`. На функциональность и производительность это не влияет (и корректно работает с `.AsSpan()` / `List<T>`), но стоит учесть при проектировании публичного API M2.
