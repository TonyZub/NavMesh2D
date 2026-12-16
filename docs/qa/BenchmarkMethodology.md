# Методика замеров производительности и памяти (M0–M5)

**Статус:** Базовый регламент QA (M0 / Спринт 1)  
**Пакет:** `com.platformnavigation2d` (Unity `6000.3.10f1`)  
**Связанные документы:** [PlatformNavigation2D_Development_Plan.md](../PlatformNavigation2D_Development_Plan.md) (разд. 10, 13, 14, 16), [AssemblyLayout.md](../architecture/AssemblyLayout.md), [CodingStandards.md](../architecture/CodingStandards.md)

---

## 1. Цели и принципы

1. **Измерения до оптимизаций:** любые архитектурные оптимизации (включая подключение `Unity.Burst` / `Unity.Collections` или иерархический граф) принимаются только на основании зафиксированного baseline и воспроизводимого профилирования.
2. **Воспроизводимость:** каждый замер привязан к конкретному коммиту, фиксированному `seed`, конкретной сцене/набору контуров и описанию среды выполнения.
3. **Контроль GC в steady-state:** после фазы прогрева (warmup) покадровое следование по пути и повторные запросы через пул контекстов должны стремиться к **0 B/frame GC allocations** (любые отклонения фиксируются с объяснением источника).
4. **Честные сравнения:** сравнение с Unity NavMesh допустимо только в эквивалентных сценариях на одинаковом железе и версии Unity; 2D jump / wall / ceiling сценарии не сравниваются напрямую с 3D NavMesh.

---

## 2. Обязательный протокол замера

### 2.1. Среда выполнения
В каждом отчёте (`Benchmarks/results/`) фиксируются:
- версия Unity (базовая: `6000.3.10f1`);
- режим запуска: **Unity Editor** (для быстрой диагностики и регрессии в разработке) или **Standalone Player Build** (обязательно для финальных публикуемых цифр M5, без накладных расходов инспекторов и домен-релоада);
- Scripting Backend (`Mono` / `IL2CPP`), конфигурация (`Development` с Profiler / `Release`), VSync (выключен для CPU-таймингов);
- CPU, объём RAM, ОС, commit SHA.

### 2.2. Прогрев (Warmup) и выборка
- **Микро-бенчмарки алгоритмов (Geometry / Bake / A\* / Nearest Surface):**
  - **Warmup:** не менее `50` прогонов до старта таймера (исключает JIT-компиляцию, ленивую инициализацию статических буферов и первичный рост `List<T>`).
  - **Замер:** не менее `300` последовательных прогонов (рекомендуемо `1000` для быстрых запросов `< 1 ms`) по `System.Diagnostics.Stopwatch.GetTimestamp()`.
  - Перед стартом серии измерений (после warmup) выполняется `GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();`, затем фиксируется разница `GC.GetAllocatedBytesForCurrentThread()` (или `ProfilerRecorder` `GC Allocated In Frame` в Unity).
- **Runtime / Multi-Agent сценарии (PlayMode и Player Build):**
  - **Warmup:** не менее `120` кадров после спавна всех агентов и первого расчёта путей.
  - **Замер:** не менее `300` кадров в установившемся режиме (steady-state), фиксируется покадровый CPU time (`Main Thread` / маркеры `ProfilerMarker`) и `GC Allocated In Frame`.

### 2.3. Статистика и обязательные метрики
Среднее арифметическое (mean) не используется в отрыве от квантилей из-за выбросов. Для каждой временной серии вычисляются:
- **Median (`p50`)** — типичная задержка;
- **`p95`** — верхняя рабочая граница;
- **`p99`** — хвост задержек (критично для frame budget и спайков).

Полный набор отслеживаемых метрик (разд. 10 плана):

| Категория | Метрика | Единица | Целевой инвариант / примечание |
|---|---|---|---|
| Поиск пути | Query latency (`p50`, `p95`, `p99`) | `ms` / `µs` | Замер на коротких, средних и длинных маршрутах |
| Поиск пути | Expanded nodes (`p50`, `p95`, `max`) | `nodes` | Контроль качества эвристики A* относительно Dijkstra |
| Построение графа | Bake duration (`p50`, `p95`) | `ms` | Отдельно для Golden Scenes и плотных карт |
| Динамика | Runtime graph update (`p50`, `p95`, `p99`) | `ms` | Без полного rebake при сдвиге динамического острова |
| Масштабирование | CPU time при **10 / 100 / 500 / 1000** агентах | `ms/frame` | Отдельно Editor (диагностика) и Player Build (релиз) |
| Память и GC | `GC bytes/frame` (steady-state) | `B/frame` | Целевое значение: **0 B/frame** после warmup |
| Память и GC | Peak allocations (bake / query) | `KB` / `B` | Контроль всплесков при bake и repath |
| Память и GC | Memory footprint per span / edge | `B/item` | Оценка компактности SoA/CSR-представления |
| Надёжность | Traversal success rate | `%` | Доля успешных завершений маршрутов на регрессионных сценах |

---

## 3. План замеров по вехам M0–M5

| Веха | Фокус измерений | Сценарии и артефакты | Критерий прохождения QA |
|---|---|---|---|
| **M0** (Спринт 1) | Каркас тестов и методика | `Tests/EditMode`, `Tests/PlayMode`, `Benchmarks/`, `docs/qa/BenchmarkMethodology.md`, шаблон отчёта | Smoke-тесты зелёные в Unity 6; 0 ошибок/предупреждений в консоли |
| **M1** (Geometry & Bake) | Извлечение контуров, нормализация, статический Bake | 5 Golden Scenes (`slope ramp`, `concave cave`, `ceiling loop`, `narrow passage`, `disconnected platforms`) + стресс-набор полигонов (1k/5k сегментов) | Детерминированный bake hash (100% совпадение при перестановке входов), снят baseline `bake duration`, `peak allocations`, `bytes/span` |
| **M2** (Core Pathfinding) | A*, Dijkstra-оракул, clearance, nearest-surface | Фиксированные сиды на графах разного размера; профили Ground / Brute / Crawler | 100% совпадение оптимальной стоимости A* с Dijkstra; сняты `query latency (p50/p95/p99)`, `expanded nodes`, `GC bytes/query` |
| **M3** (Traversal & Runtime) | Path following, Jump/Drop, отмена traversal | PlayMode-сценарии 10 и 100 агентов (с и без `Rigidbody2D`), частый `SetDestination`, отмена mid-jump | **0 B/frame** GC в steady-state path following после warmup; зафиксирован `traversal success rate` |
| **M4** (Dynamic World) | Динамические острова, двери, препятствия | Движущиеся платформы, toggle дверей, локальная перестройка острова при активных агентах | Подтверждено отсутствие full rebake; снят `runtime graph update (p50/p95/p99)` и отсутствие утечек/гонок при отмене |
| **M5** (Performance & Polish) | Масштабирование, профилирование, Player Build | Полная матрица **10 / 100 / 500 / 1000** агентов в Standalone Player Build; сравнение baseline vs оптимизации (ADR для Burst/Jobs при наличии доказанного выигрыша) | Опубликованные воспроизводимые отчёты в `Benchmarks/results/`, зелёная регрессия, 0 B/frame steady-state |

---

## 4. Инструментарий и ограничения (M0–M5)

- **На этапах M0–M1:** замеры оформляются как воспроизводимые сценарии без добавления сторонних пакетов (согласно `AssemblyLayout.md`, подключение `com.unity.test-framework.performance` и выделение `PlatformNavigation2D.Tests.Performance.asmdef` допускается только после отдельного ADR).
- **Профилирование в Unity:** используется встроенный `Unity.Profiling.ProfilerRecorder` / `ProfilerMarker` и `unityEditorMCP` (`manage_profiler`, `run_tests`, `read_console`).
- **Запреты:** не использовать reflection в измеряемом runtime hot path; не подгонять бенчмарки под искусственные пустые циклы; не публиковать цифры без указания commit SHA, warmup и конфигурации билда.
