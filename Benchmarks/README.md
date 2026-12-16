# Platform Navigation 2D — Benchmarks Harness

Рабочая директория для воспроизводимых сценариев и результатов замеров производительности и аллокаций памяти на этапах **M0–M5** (разделы 10, 13 и 14 [PlatformNavigation2D_Development_Plan.md](../docs/PlatformNavigation2D_Development_Plan.md)).

## Структура каталога

- `scenarios/` — фиксированные входные конфигурации, сиды и описания benchmark-сцен (добавляются по мере реализации M1–M5).
- `results/` — зафиксированные отчёты реальных прогонов в Unity 6 по шаблону [results/TEMPLATE.md](results/TEMPLATE.md).

## Правила и ограничения

1. **Единая методика:** все замеры выполняются строго по регламенту [docs/qa/BenchmarkMethodology.md](../docs/qa/BenchmarkMethodology.md) (обязательный warmup, фиксированный seed, отчёт по `median` / `p95` / `p99` и `GC bytes`).
2. **Честная среда измерений:** для каждого прогона явно указывается режим (Editor vs Standalone Player Build), версия Unity (`6000.3.10f1`), Scripting Backend (Mono / IL2CPP) и характеристики оборудования. Финальные релизные цифры (M5) снимаются в Player Build.
3. **Зависимости (AssemblyLayout.md):** на этапах M0–M1 дополнительные пакеты (`com.unity.test-framework.performance`, `Unity.Burst`, `Unity.Collections`) не подключаются до отдельного ADR, подтверждённого замерами профилировщика.
4. **Никаких неподтверждённых цифр:** в `results/` попадают только результаты фактических запусков в Unity с сохранённым протоколом условий прогона.
