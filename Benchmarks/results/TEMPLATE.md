# Benchmark Run Report Template

- **Milestone / Issue:** `M<X> / #<N>`
- **Date:** `YYYY-MM-DD`
- **Commit SHA:** `<sha>`
- **Unity Version:** `6000.3.10f1`
- **Build Target & Mode:** `Editor` / `Windows Standalone Player (IL2CPP / Mono, Release / Development)`
- **Hardware:** `CPU / RAM / OS`
- **Scenario & Seed:** `<scenario-name>, seed=<int>`
- **Warmup / Measured Samples:** `<warmup_count> warmup, <sample_count> measured`

## Summary Metrics

| Scenario | Metric | Median (p50) | p95 | p99 | GC Alloc | Notes |
|---|---|---:|---:|---:|---:|---|
| `<name>` | Query latency (ms) | — | — | — | 0 B | — |
| `<name>` | Expanded nodes | — | — | — | — | — |
| `<name>` | Bake / Update duration (ms) | — | — | — | — | — |
| `<name>` | Frame CPU (ms/frame) | — | — | — | 0 B/frame | `N` agents |

## Verification Notes

- Console errors / warnings: `0 errors, 0 warnings`
- Determinism check (repeat run hash match): `PASS / N/A`
- Regressions vs previous baseline: `None / <details>`
