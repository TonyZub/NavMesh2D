# Media Production Pipeline — Independent Technical & Visual QA Gate Report (`launch-001`)

- **Issue / Milestone:** `#67` (`P4` — Technical & Visual QA Gate)
- **Date:** `2026-12-20`
- **Audited Repository Commit:** `392620d` (`#64` `db07707`, `#65` `ac01c8c`, `#66` `392620d`)
- **Output Directory:** `MediaProduction/output/launch-001/` *(gitignored build candidate)*
- **Toolchain Verified:** Unity `6000.3.10f1` (`com.unity.recorder@5.1.8` dev-only), Node `20.17.0`, Remotion `4.0.550`, FFmpeg/FFprobe `9.1-full_build-www.gyan.dev`
- **Related Specs:** [NavMesh2D_Automated_Media_Production_Plan.md](../media-pipeline/NavMesh2D_Automated_Media_Production_Plan.md) (§15), [Decisions.md](../media-pipeline/Decisions.md)

```yaml
run: launch-001
commit: "392620d"
provenanceCaptureCommit: "ac01c8c0908c6759d13b8b16d4e29ea5dbc58b47"
technical: pass
visual: pass
humanApproval: pending
blockers: 0
majors: 0
minors: 3
```

> **Human Approval Policy (§15.3):** `humanApproval` remains strictly **`pending`**. Automated machine gates and AI visual inspection do **not** replace final owner review of the full MP4, README GIFs/PNGs, and manual GitHub/LinkedIn publishing.

---

## 1. Independent Machine Gates (§15.1)

| Gate | Tool / Command | Result | Evidence |
|---|---|---|---|
| **Master MP4 Codec & CFR** | `ffprobe -v error -count_frames -show_streams -show_format` | **PASS** | `NavMesh2D_LinkedIn_EN_Silent.mp4`: `1920×1080` (`16:9`, `SAR 1:1`), `H.264 High@4.0 (avc1)`, `yuv420p`, `bt709`, `progressive`, `r_frame_rate = 30/1`, `avg_frame_rate = 30/1` (true CFR), `nb_frames = nb_read_frames = 1740`, `duration = 58.000000 s` (`0` frame drift vs `timeline.resolved.json` `totalFrames = 1740`), `nb_streams = 1` (**`0` audio streams**), `20,354,777 B` (`19.41 MiB`, `2.81 Mbps`) |
| **Master MP4 Full Decode** | `ffmpeg -v error -xerror -i ... -f null -` | **PASS** | Exit code `0`, `0` decode errors |
| **Black / Freeze Detection** | `ffmpeg -vf blackdetect=d=0.1:pix_th=0.05,freezedetect=n=0.0005:d=1.5` | **PASS** | `NONE` (`0` black segments, `0` frozen segments) |
| **Subtitles (`captions.en.srt`)** | UTF-8 & monotonic timing check vs `timeline.resolved.json` | **PASS** | `9` cues (`00:00:00,200` → `00:00:57,800`), valid UTF-8 (`1,061 B`), `start < end`, strictly monotonic with `0.400 s` inter-cue gaps, `<= 2` lines/cue, aligned with all 9 segments |
| **README GIF/PNG Decode & Budget** | `ffprobe -count_frames` + `ffmpeg -v error -xerror -f null -` on all `13` files | **PASS** | `13/13` files decode with `exit=0`; thematic GIFs `0.951–2.079 MiB` (all `<= 4.0 MiB`); `overview.gif` `4.176 MiB` (`<= 6.0 MiB`); **total `17,770,334 B` (`16.947 MiB` <= `20.0 MiB` budget)** |
| **Provenance SHA-256 Integrity** | `Get-FileHash -Algorithm SHA256` across all `15` outputs in `provenance.json` | **PASS** | `15/15` byte sizes and SHA-256 hashes match disk (`0` mismatches). *Note: `provenance.json` records `gitCommit = ac01c8c...`, `dirty = true` because `launch-001` was rendered immediately prior to `#66` commit `392620d`.* |
| **Evidence & Claims Audit** | Cross-check vs [M5_Scaling_2026-12-16.md](../../Benchmarks/results/M5_Scaling_2026-12-16.md) & [Decisions.md](../media-pipeline/Decisions.md) | **PASS** | Exact match to 4 decimals: `1,000` agents `0.7329 ms` p50 / `0.8405 ms` p95 / `1.0531 ms` p99 / `0 B GC/frame` (`4c0b5f6`, `v0.1.0`, `i7-14700KF`, `KinematicSurfaceAdapter2D`); `500`-query Scheduled burst `1.1693 ms` peak vs `14.87 ms` Immediate (`12.71×`); `134` automated tests (`109` EditMode + `25` PlayMode, `e1d4a4b`) |
| **UPM Isolation (`package.json`)** | Inspect `NavMesh2D/Packages/com.platformnavigation2d/package.json` | **PASS** | `com.unity.recorder` absent (`0` third-party runtime dependencies) |

---

## 2. Verified Deliverable Inventory & SHA-256 Hashes

| Artifact (`MediaProduction/output/launch-001/`) | Kind | Resolution / FPS / Frames | Size (`B` / `MiB`) | Decode (`-xerror`) | SHA-256 |
|---|---|---|---:|---|---|
| `NavMesh2D_LinkedIn_EN_Silent.mp4` | MP4 | `1920×1080`, `30/1` CFR, `1740 f` (`58.00 s`) | `20,354,777` (`19.412`) | `PASS` | `4ac6cee007bd46a567e8349ba2ceb2d973c3142668843443fa77dfc247efad0b` |
| `captions.en.srt` | SRT | UTF-8, `9` cues | `1,061` (`0.001`) | `PASS` | `1371261977e22725d690b9d8f327f8945331675c7b5caabc892302e0f9a3f108` |
| `readme/overview.gif` | GIF | `960×540`, `15 fps`, `120 f` (`8.00 s`) | `4,378,550` (`4.176`) | `PASS` | `df8002aeaeec69ec60c851368d87ca9148f1d6cec9e0f7afff2f6387f4b4698f` |
| `readme/profiles.gif` | GIF | `760×428`, `15 fps`, `75 f` (`5.00 s`) | `1,752,896` (`1.672`) | `PASS` | `cb431865c02992293eab3b768d4230c6044897899ddd9c369f1616585920322b` |
| `readme/crawler.gif` | GIF | `760×428`, `15 fps`, `83 f` (`5.54 s`) | `997,046` (`0.951`) | `PASS` | `c1ffe3c6a335b732f69396caa1204f5fce91d473a067014978a1feefe1be8b0f` |
| `readme/traversal.gif` | GIF | `760×428`, `15 fps`, `68 f` (`4.54 s`) | `2,180,031` (`2.079`) | `PASS` | `ca207e822932d74681fbcc4939cafeeeb411d58d40448c31fa80253cae2524bc` |
| `readme/dynamic-door.gif` | GIF | `760×428`, `15 fps`, `68 f` (`4.54 s`) | `1,012,309` (`0.965`) | `PASS` | `adf8749e3e82e6fda106e8e50f934cc873e8d292ebc2431ae4c378943b4b0c54` |
| `readme/moving-platform.gif` | GIF | `760×428`, `15 fps`, `75 f` (`5.00 s`) | `1,074,833` (`1.025`) | `PASS` | `273134bd0e4e39e488fffa14acfe2e8e67bf891e8708295ab169fa5303120b43` |
| `readme/benchmark.png` | PNG | `1920×1080`, `1 f` | `1,727,866` (`1.648`) | `PASS` | `cecb7a0e1f0bfbe610761dc966d6d77ae1dceaa4b715ce2e845cde4ad0b38376` |
| `readme/crawler-ceiling.png` | PNG | `1920×1080`, `1 f` | `301,482` (`0.288`) | `PASS` | `5d66059fdb76d23df987af7790b19f4bbce3af0ebae15aa37ba1e272406bb9fb` |
| `readme/dynamic-platform.png` | PNG | `1920×1080`, `1 f` | `582,623` (`0.556`) | `PASS` | `8646949213d8c2dc51c04f87bea621110404c6099222cee0e5a7c7cf734d20d8` |
| `readme/editor.png` | PNG | `1920×1080`, `1 f` | `953,538` (`0.909`) | `PASS` | `0275bf2d4529df67c7a1fdbce463302d03d6d1ad423c19e72ada36f74699679f` |
| `readme/geometry.png` | PNG | `1920×1080`, `1 f` | `946,018` (`0.902`) | `PASS` | `8f713ca07fcfd1c5af1c605a8318ae8aaa8ddbe69d50ca60304196c4f1ea8de9` |
| `readme/profiles.png` | PNG | `1920×1080`, `1 f` | `935,568` (`0.892`) | `PASS` | `a4a67864556a2b7a7a96d0b06d15799b243f24ddd228a509652f5f452e214ba9` |
| `readme/traversal.png` | PNG | `1920×1080`, `1 f` | `927,574` (`0.885`) | `PASS` | `66fa26a1fa101ec53eeebf570e3ce554c80464ddc7c559071187b1d15ec7abea` |

- **README Media Total (`13` files):** **`17,770,334 B` (`16.947 MiB` / `20.0 MiB` budget — PASS)**.

---

## 3. Independent Visual QA Inspection (§15.2 — All 11 Checklist Items)

**Inspected JPEG Previews (all `<= 179 KB`, compliant with `24 MiB` guard):**
- `qa/contact-sheet.jpg` (`178.6 KB`)
- All `9` segment strips (`qa/segment-strips/{hook,geometry,profiles,crawler,traversal,dynamic-door,moving-platform,scaling,outro}.jpg`, `31.0–76.4 KB`)
- All `7` README PNG previews (`qa/readme-previews/{benchmark,crawler-ceiling,dynamic-platform,editor,geometry,profiles,traversal}.jpg`, `17.3–53.5 KB`)
- `6` independent 6-frame GIF contact strips generated via FFmpeg in `sandbox/qa/` (`42.3–94.6 KB`, plus tail frames `56..67` of `dynamic-door.gif`, cleaned up after review)

| # | §15.2 Checklist Criterion | Status | Visual Verification Notes |
|---|---|---|---|
| 1 | Clear understanding without audio | **PASS** | All 9 burnt-in captions, top-left section headers, colored `LineRenderer` paths, and world-space agent badges (`Walk`, `Jump`, `Wall 90 deg`, `Ceiling 180 deg`, `Blocked / Reroute`) communicate every feature clearly in silent playback. |
| 2 | Real agent, goal, path, obstacle, and outcome visible | **PASS** | Real Unity agents, baked paths, tunnel/door obstacles, jump/ladder links, and moving platform docking are clearly visible across all 9 segments and all 13 README assets. |
| 3 | Subtitle/title panels do not occlude paths, agents, or HUD | **PASS** | Top-left `ShowcaseHudCanvas` is hidden in all captures; bottom subtitle pill rests cleanly in the lower dark cavern margin below `Floor_LowerMain`; top-left title pill sits in open cavern sky clear of `Block_CrawlerCeilingLoop` and jump arcs. |
| 4 | Visuals match captions (no claims of unseen actions) | **PASS** | 1:1 alignment across all 9 segments (`hook`, `geometry`, `profiles`, `crawler`, `traversal`, `dynamic-door`, `moving-platform`, `scaling`, `outro`). |
| 5 | `WallCeilingCrawler` transition (`Floor → Wall 90° → Ceiling 180°`) visible, not static | **PASS** | Verified in `contact-sheet.jpg`, `segment-strips/crawler.jpg`, and `crawler.gif` strip: agent walks top floor → turns vertically down right wall (`Wall 90 deg`) → traverses underside (`Ceiling 180 deg`) → climbs back up wall to top floor. |
| 6 | Dynamic door causes genuine route invalidation/replan (static camera) | **PASS** | Camera is fixed; at `captureFrame 32` (`0.53 s`), `Door_LowerGate` turns red/blocked, green path clears (`path-invalidated`, `Unreachable`), agent halts (`Blocked / Reroute`); at `captureFrame 230` (`3.83 s`) door reopens, green path immediately reappears (`Complete`), and agent walks through. |
| 7 | Benchmark figures qualified as release report (not live capture) | **PASS** | `BenchmarkCard` explicitly states `RELEASE BENCHMARK (V0.1.0)`, `p50` / `p95`, `steady-state`, `Unity 6000.3.10f1 · Windows Editor / Mono · i7-14700KF`, and `Source: v0.1.0 release benchmark (Benchmarks/results/M5_Scaling_2026-12-16.md, 4c0b5f6)`, with `134 automated EditMode + PlayMode tests passing` separated in its own pill. |
| 8 | Overlay legible at phone-scale (`360p` equivalent) | **PASS** | Verified directly in `contact-sheet.jpg` (`~384×216` per tile, smaller than `360p`) and `readme-previews/benchmark.jpg`: headline numbers, qualifiers, captions, and `github.com/TonyZub/NavMesh2D` remain cleanly readable. |
| 9 | No clipped text, stretched geometry, unnatural speed, stray cursors/OS windows | **PASS** | `0` clipped text, `0` stretched geometry, `speed = 1.0×` throughout, `0` OS windows/cursors/notifications. *(See 2 minor framing notes below.)* |
| 10 | No black frames, frozen frames, resolution shifts, or audio glitches | **PASS** | Confirmed by `ffmpeg blackdetect/freezedetect = NONE`, constant `1920×1080` `30/1` CFR, `0` audio streams. |
| 11 | GIF loops work with sufficient time to read the action | **PASS** | All 6 README GIFs (`4.54–8.00 s`) complete their core demonstration cleanly within file size budgets. *(See 1 minor polish note below.)* |

### Minor Non-Blocking Observations (`0` blockers, `0` majors, `3` minors)

```yaml
issues:
  - severity: minor
    artifact: "NavMesh2D_LinkedIn_EN_Silent.mp4 / readme/profiles.gif"
    frame: "330..570 (profiles segment ~2.5-3.5s)"
    message: "When HeavyBrute turns left over Slope_Gentle20_Left after Blocked / Reroute, its left shoulder briefly clips the far-left edge of the camera frame."
    fix: "Optional v2 polish: shift profiles camera posX slightly left (-0.8) or widen orthographicSize by +0.4."
  - severity: minor
    artifact: "NavMesh2D_LinkedIn_EN_Silent.mp4 / readme/crawler.gif"
    frame: "570..780 (crawler segment ~3-4s)"
    message: "GroundWalker's sprite/badge briefly enters the extreme bottom-right corner while patrolling below Block_CrawlerCeilingLoop."
    fix: "Optional v2 polish: pause or park GroundWalker off-frame during the isolated crawler close-up."
  - severity: minor
    artifact: "readme/dynamic-door.gif"
    frame: "frames 57..67 (t=3.83-4.54s)"
    message: "Door reopens at t=3.83s and GroundWalker resumes walking cleanly, leaving ~0.7s before the 4.54s loop restarts (whereas the 5.0s MP4 segment shows the full doorway pass-through)."
    fix: "Optional v2 polish: extend dynamic-door.gif trim from 4.54s to 5.0s (still ~1.1 MiB, well under 4 MiB budget)."
```

---

## 4. Package & Pipeline Regression Verification

| Suite / Audit | Scope | Result | Details |
|---|---|---|---|
| **Node / TypeScript (`npm test`)** | `MediaProduction/` (`vitest run`) | **PASS (`20/20`)** | `5/5` files (`frameMath`, `pathsAndSpawn`, `evidenceAndApproval`, `schemaValidator`, `syntheticE2E` including `--resume` cache hit), `22.19 s` |
| **Unity 6 EditMode** | `PlatformNavigation2D.Tests.EditMode` + `PlatformNavigation2D.MediaProduction.Tests` | **PASS (`114/114`)** | `109` package tests + `5` MediaProduction capture tests (`0` failed, `0` skipped, `17.59 s`) |
| **Unity 6 PlayMode** | `PlatformNavigation2D.Tests.PlayMode` | **PASS (`25/25`)** | Full runtime/traversal/dynamic/scheduled/showcase suite (`0` failed, `0` skipped, `23.00 s`) |
| **Unity 6 Combined & Console** | `read_console` (`error`, `warning`) | **PASS (`139/139`)** | **`0` errors, `0` warnings**, `SampleScene.unity` active, `is_playing: false`, `crew release unity` executed |
| **Package Integrity Audit** | `python .github/scripts/verify_package.py` | **PASS (`0` errors)** | `package.json`, `7` `.asmdef` DAG, `198` `.cs` files, `201` `.meta`/GUIDs, `16` synced `Samples~`, `48` PNGs |
| **Secret Scan** | `crew scan-secrets` | **PASS (`0` findings)** | `958` files scanned (`0` secrets in manifests, SRT, snippets, reports, or commits) |
