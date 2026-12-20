# Media Production Pipeline — Independent Technical & Visual QA Gate Report (`launch-001`)

- **Issues / Milestones:** `#67` (`P4` initial QA Gate) → **Re-verified in `#70` (Sprint 10 Polish & Re-verification)**
- **Date:** `2026-12-20`
- **Audited Repository Commits:** `868248c` (`#68` `1008e52` arch collider + zero-GC DynamicIsland riding + capture framing polish, `#69` `868248c` tuned GIF windows & fresh `--force` rebuild)
- **Output Directory:** `MediaProduction/output/launch-001/` *(gitignored build candidate)*
- **Toolchain Verified:** Unity `6000.3.10f1` (`com.unity.recorder@5.1.8` dev-only), Node `20.17.0`, Remotion `4.0.550`, FFmpeg/FFprobe `9.1-full_build-www.gyan.dev`
- **Related Specs:** [NavMesh2D_Automated_Media_Production_Plan.md](../media-pipeline/NavMesh2D_Automated_Media_Production_Plan.md) (§15), [Decisions.md](../media-pipeline/Decisions.md)

```yaml
run: launch-001
commit: "868248c"
provenanceCaptureCommit: "1008e520e3268e30931178873b4521eea6da4384"
exportedAtUtc: "2026-12-20T09:29:23.438Z"
technical: pass
visual: pass
humanApproval: pending
blockers: 0
majors: 0
minors: 0
```

> **Human Approval Policy (§15.3):** `humanApproval` remains strictly **`pending`**. Automated machine gates and AI visual inspection do **not** replace final owner review of the full MP4, README GIFs/PNGs, and manual GitHub/LinkedIn publishing.

---

## 1. Independent Machine Gates (§15.1 — Sprint 10 Rebuild)

| Gate | Tool / Command | Result | Evidence |
|---|---|---|---|
| **Master MP4 Codec & CFR** | `ffprobe -v error -count_frames -show_streams -show_format` | **PASS** | `NavMesh2D_LinkedIn_EN_Silent.mp4`: `1920×1080` (`16:9`), `H.264 High@4.0`, `yuv420p`, `r_frame_rate = 30/1`, `avg_frame_rate = 30/1` (true CFR), `nb_frames = nb_read_frames = 1740`, `duration = 58.000000 s` (`0` frame drift vs `timeline.resolved.json`), `nb_streams = 1` (**`0` audio streams**), `20,497,172 B` (`19.548 MiB`, `2.83 Mbps`) |
| **Master MP4 Full Decode** | `ffmpeg -v error -xerror -i ... -f null -` | **PASS** | Exit code `0`, `0` decode errors |
| **Black / Freeze Detection** | `ffmpeg -vf blackdetect=d=0.1:pix_th=0.05,freezedetect=n=0.0005:d=1.5` | **PASS** | `NONE` (`0` black segments, `0` frozen segments) |
| **Subtitles (`captions.en.srt`)** | UTF-8 & monotonic timing check vs `timeline.resolved.json` | **PASS** | `9` cues (`00:00:00,200` → `00:00:57,800`), valid UTF-8 (`1,061 B`), `start < end`, strictly monotonic with `0.400 s` gaps, `<= 2` lines/cue |
| **README GIF/PNG Decode & Budget** | `ffprobe -count_frames` + `ffmpeg -v error -xerror -f null -` on all `13` files | **PASS** | `13/13` files decode with `exit=0`; thematic GIFs `1.025–1.952 MiB` (all `<= 4.0 MiB`); `overview.gif` `4.276 MiB` (`<= 6.0 MiB`); **total `18,062,784 B` (`17.226 MiB` <= `20.0 MiB` budget)** |
| **Provenance SHA-256 Integrity** | `Get-FileHash -Algorithm SHA256` across all `16` outputs in `provenance.json` | **PASS** | `16/16` byte sizes and SHA-256 hashes match disk (`0` mismatches); `gitCommit = 1008e520e3268e30931178873b4521eea6da4384` |
| **Evidence & Claims Audit** | Cross-check vs [M5_Scaling_2026-12-16.md](../../Benchmarks/results/M5_Scaling_2026-12-16.md) & [Decisions.md](../media-pipeline/Decisions.md) | **PASS** | Exact match: `1,000` agents `0.7329 ms` p50 / `0.8405 ms` p95 / `1.0531 ms` p99 / `0 B GC/frame` (`4c0b5f6`, `v0.1.0`, `i7-14700KF`, `KinematicSurfaceAdapter2D`); `500`-query Scheduled burst `1.1693 ms` peak vs `14.87 ms` Immediate (`12.71×`); package test badge (`134` baseline, now `137` package + `5` MediaProduction = `142/142` passing) |
| **UPM Isolation (`package.json`)** | Inspect `NavMesh2D/Packages/com.platformnavigation2d/package.json` | **PASS** | `com.unity.recorder` absent (`0` third-party runtime dependencies) |

---

## 2. Verified Deliverable Inventory & SHA-256 Hashes (`Sprint 10 — 2026-12-20T09:29:23Z`)

| Artifact (`MediaProduction/output/launch-001/`) | Kind | Resolution / FPS / Frames | Size (`B` / `MiB`) | Decode (`-xerror`) | SHA-256 |
|---|---|---|---:|---|---|
| `NavMesh2D_LinkedIn_EN_Silent.mp4` | MP4 | `1920×1080`, `30/1` CFR, `1740 f` (`58.00 s`) | `20,497,172` (`19.548`) | `PASS` | `3e3b9133007685ff7603152f513c610611c2ef2b89b54eb04fcd9e541943fa09` |
| `captions.en.srt` | SRT | UTF-8, `9` cues | `1,061` (`0.001`) | `PASS` | `1371261977e22725d690b9d8f327f8945331675c7b5caabc892302e0f9a3f108` |
| `qa/contact-sheet.jpg` | JPG | `20`-tile QA contact sheet | `183,494` (`0.175`) | `PASS` | `8ca301c1e1c6dc87f666d2582011f03ad44a3d3227c44755ecca9bc9ae327a2c` |
| `readme/overview.gif` | GIF | `960×540`, `15 fps`, `120 f` (`8.00 s`) | `4,483,351` (`4.276`) | `PASS` | `402ce6fcd491a55d443075ec99d20e66b46c596e2093f47416daa0187fa1d287` |
| `readme/profiles.gif` | GIF | `760×428`, `15 fps`, `75 f` (`5.00 s`) | `2,046,930` (`1.952`) | `PASS` | `5a15c5566e980395b9b0ba65648ba0594a0c5098a624bec62285f23841770d41` |
| `readme/crawler.gif` | GIF | `760×428`, `15 fps`, `83 f` (`5.54 s`) | `1,097,581` (`1.047`) | `PASS` | `21b524d0c4ca9055c87ae2c00f9d8d9be58f50fcdb6f57bddb2f5a073b604e7e` |
| `readme/traversal.gif` | GIF | `760×428`, `15 fps`, `68 f` (`4.54 s`) | `1,802,266` (`1.719`) | `PASS` | `85863c1cb7a65037753b61c2bd94b49113d44ddbca4dc2b3453e5164780a5fa1` |
| `readme/dynamic-door.gif` | GIF | `760×428`, `15 fps`, `81 f` (`5.40 s`) | `1,095,587` (`1.045`) | `PASS` | `bef0bd37b44a2825bd734acad9f300e2bd2a05529188dd9b7f82f66098341d11` |
| `readme/moving-platform.gif` | GIF | `760×428`, `15 fps`, `83 f` (`5.54 s`) | `1,074,402` (`1.025`) | `PASS` | `b8ac5d8d3a7848efad9652671c84966d66288ca5f2a85d3b7fbcc71a0db2fc11` |
| `readme/geometry.png` | PNG | `1920×1080`, `1 f` | `951,408` (`0.907`) | `PASS` | `1011bf3416e16d4612a4fe8b44134d5a765e111b93e35401b6170f397270491f` |
| `readme/editor.png` | PNG | `1920×1080`, `1 f` | `960,222` (`0.916`) | `PASS` | `6619f106141aa8751c1034af7cbe561c3ed6e97a5663a9321cde8510e35feaac` |
| `readme/profiles.png` | PNG | `1920×1080`, `1 f` | `915,588` (`0.873`) | `PASS` | `8a345be1b761b9dc3c6308f77e81bc1ebac8f44e6cbca9d635c9a040661525c2` |
| `readme/crawler-ceiling.png` | PNG | `1920×1080`, `1 f` | `339,255` (`0.324`) | `PASS` | `972ad9bc64b4ce30f72a74588fa667118a16d618f2b75b2a874dcb13d97b3b54` |
| `readme/traversal.png` | PNG | `1920×1080`, `1 f` | `910,356` (`0.868`) | `PASS` | `701377af862b04fb5694a92ed89624006d350722371d9707de2e292c4c2e8411` |
| `readme/dynamic-platform.png` | PNG | `1920×1080`, `1 f` | `642,820` (`0.613`) | `PASS` | `e38e0b94f55a9fc9035fb6bd056c2847be68edd81adfad9f4f57b61c5ebeacf9` |
| `readme/benchmark.png` | PNG | `1920×1080`, `1 f` | `1,743,018` (`1.662`) | `PASS` | `0aca33fb0f44dcb327e6b2972e021cad404791e774869116739ab8238900e9ed` |

- **README Media Total (`13` files):** **`18,062,784 B` (`17.226 MiB` / `20.0 MiB` budget — PASS)**.

---

## 3. Independent Visual QA Inspection (§15.2 — All 11 Checklist Items)

**Inspected Sprint 10 JPEG Previews (all `<= 179.2 KB`, compliant with `24 MiB` guard):**
- `qa/contact-sheet.jpg` (`179.2 KB`)
- Updated segment strips: `qa/segment-strips/{crawler,moving-platform,profiles,dynamic-door}.jpg` (`32.5–56.4 KB`)
- Updated README PNG previews: `qa/readme-previews/{crawler-ceiling,dynamic-platform}.jpg` (`17.7–29.6 KB`)
- `4` independent 6-frame GIF contact strips rendered via FFmpeg in `sandbox/qa/` (`crawler.gif`, `moving-platform.gif`, `profiles.gif`, `dynamic-door.gif`, `41.2–93.1 KB`, removed after review)

| # | §15.2 Checklist Criterion | Status | Sprint 10 Visual Verification Notes |
|---|---|---|---|
| 1 | Clear understanding without audio | **PASS** | All 9 burnt-in captions, top-left section headers, colored `LineRenderer` paths, and world-space agent badges communicate every feature clearly in silent playback. |
| 2 | Real agent, goal, path, obstacle, and outcome visible | **PASS** | Real Unity agents, arched crawler path, tunnel/door obstacles, jump/ladder links, and live moving-platform rider transport are clearly visible. |
| 3 | Subtitle/title panels do not occlude paths, agents, or HUD | **PASS** | `ShowcaseHudCanvas` hidden in all captures; bottom subtitle pill sits cleanly in lower dark cavern margin; top-left title sits in empty cavern sky. |
| 4 | Visuals match captions (no claims of unseen actions) | **PASS** | 1:1 alignment across all 9 segments. |
| 5 | `WallCeilingCrawler` transition (`Floor → Wall 90° → Ceiling 180°`) hugs visible underside arch | **PASS** | Verified in `contact-sheet.jpg`, `segment-strips/crawler.jpg`, `readme-previews/crawler-ceiling.jpg`, and `crawler.gif`: magenta path follows the glowing turquoise crystal arch tightly (`0` empty-air cavity), with smooth `Walk → Wall 90 deg → Ceiling 180 deg → Wall 90 deg → Walk` loop. |
| 6 | Dynamic door & moving platform show real runtime adaptation | **PASS** | `Door_LowerGate` invalidates & restores path on a static camera (`dynamic-door.gif` now `5.40 s`, showing full pass-through after reopen); `MovingPlatform_DynamicIsland` visibly carries `GroundWalker` mid-chasm before disembarking onto `DockLedge_Right` (`moving-platform.gif` `5.54 s`, `dynamic-platform.jpg`). |
| 7 | Benchmark figures qualified as release report (not live capture) | **PASS** | `BenchmarkCard` explicitly states `RELEASE BENCHMARK (V0.1.0)`, `p50` / `p95`, `steady-state`, `Unity 6000.3.10f1 · Windows Editor / Mono · i7-14700KF`, and `Source: v0.1.0 release benchmark (Benchmarks/results/M5_Scaling_2026-12-16.md, 4c0b5f6)`. |
| 8 | Overlay legible at phone-scale (`360p` equivalent) | **PASS** | Verified in `contact-sheet.jpg` (`~384×216` per tile) and `benchmark.jpg`: headline numbers, qualifiers, captions, and `github.com/TonyZub/NavMesh2D` remain cleanly readable. |
| 9 | No clipped text, stretched geometry, unnatural speed, stray cursors/OS windows | **PASS** | `0` clipped text/characters, `0` stretched geometry, `speed = 1.0×`, `0` OS windows/cursors/notifications. |
| 10 | No black frames, frozen frames, resolution shifts, or audio glitches | **PASS** | Confirmed by `ffmpeg blackdetect/freezedetect = NONE`, constant `1920×1080` `30/1` CFR, `0` audio streams. |
| 11 | GIF loops work with sufficient time to read the action | **PASS** | All 6 README GIFs (`4.54–8.00 s`) complete their full action cleanly before looping. |

### Resolution of Prior `#67` Minor Framing Notes (`0` blockers, `0` majors, `0` minors remaining)
1. **`profiles` / `profiles.gif` left-edge margin:** **RESOLVED** (`#68` camera framing shift keeps `HeavyBrute` cleanly inside the left frame margin over `Slope_Gentle20_Left`).
2. **`crawler` / `crawler.gif` bottom-right `GroundWalker` peek:** **RESOLVED** (`#68` cleanly keeps `GroundWalker` out of the isolated crawler close-up frame).
3. **`readme/dynamic-door.gif` post-reopen window:** **RESOLVED** (`#69` extended trim from `4.54 s` to `5.40 s` / `81 frames`, showing `GroundWalker` walking cleanly through the reopened doorway before loop reset).

---

## 4. Sprint 10 Automated Regression Tests & CI Verification

### New Automated Regression Tests Added in `#70`
1. `InteractiveShowcaseScene_BlockCrawlerCeilingLoop_BottomArchColliderMatchesVisibleArtWithinTolerance` (`Tests/EditMode/Traversal/ShowcaseArtPackAndSceneAuditTests.cs`): verifies per-column underside arch collider vs visible pixels (`alpha > 32`) median delta `<= 0.085 m` in central arch band (`45%..55%`), zero empty-air cavity below visible art across `15%..85%`, and arch curvature `>= 0.50 m`.
2. `InteractiveShowcaseScene_PlayerIdleOnMovingPlatform_RidesFromDockAToDockBWithoutSlipping` (`Tests/PlayMode/InteractiveShowcasePlayModeTests.cs`): places `Player` (`Idle`, zero horizontal input) on `MovingPlatform_DynamicIsland` at Dock A, verifies platform travel `> 1.2 m`, relative X drift `<= 0.15 m`, and `IsGrounded == true` across every fixed physics step.
3. `InteractiveShowcaseScene_NavigationAgentOnMovingPlatform_RidesZeroGcAndExitsAtDockB` (`Tests/PlayMode/InteractiveShowcasePlayModeTests.cs`): verifies `NavigationAgent2D` locks onto `MovingPlatform_DynamicIsland` (`RidingSurface`), rides across the chasm and disembarks onto `DockLedge_Right` after docking, and executes `60` deterministic riding ticks with **`0 B GC`** and `<= 0.01 m` displacement error.

### Full Suite & Hygiene Results

| Suite / Audit | Scope | Result | Details |
|---|---|---|---|
| **Node / TypeScript (`npm test`)** | `MediaProduction/` (`vitest run`) | **PASS (`20/20`)** | `5/5` files (`frameMath`, `pathsAndSpawn`, `evidenceAndApproval`, `schemaValidator`, `syntheticE2E`), `32.60 s` |
| **Unity 6 EditMode** | `PlatformNavigation2D.Tests.EditMode` + `PlatformNavigation2D.MediaProduction.Tests` | **PASS (`115/115`)** | `110` package tests + `5` MediaProduction capture tests (`0` failed, `0` skipped, `11.28 s`) |
| **Unity 6 PlayMode** | `PlatformNavigation2D.Tests.PlayMode` | **PASS (`27/27`)** | Full runtime/traversal/dynamic/scheduled/showcase suite incl. Player & NPC moving-platform riding (`0` failed, `0` skipped, `29.01 s`) |
| **Unity 6 Combined & Console** | `read_console` (`error`, `warning`) | **PASS (`142/142`)** | **`0` C#/Unity errors or warnings**, `SampleScene.unity` active, `is_playing: false`, `crew release unity` executed |
| **Package Integrity Audit** | `python .github/scripts/verify_package.py` | **PASS (`0` errors)** | `package.json`, `7` `.asmdef` DAG, `198` `.cs` files, `201` `.meta`/GUIDs, `16` synced `Samples~`, `48` PNGs |
| **Secret Scan** | `crew scan-secrets` | **PASS (`0` findings)** | `960` files scanned |
