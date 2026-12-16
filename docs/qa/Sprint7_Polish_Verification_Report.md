# Sprint 7 Verification Report — Showcase Polish, Alpha Halos, Foot Grounding & Modular Ladder Hatch

- **Issue:** `#53` (`[S7-P3] QA Gate Спринта 7: автотесты альфа-ореолов, прилегания ног к арту, плавности игрока и люка лестницы`)
- **Date:** `2026-12-16`
- **Verified Commit SHA:** `6ed47dd` (`#51` art polish `f0aef49`, `#52` scene/controller/hatch polish `d1778cf`, + slope-grounding fix `6ed47dd`)
- **Unity Version:** `6000.3.10f1` (`WindowsEditor`, `Mono`)
- **Verdict:** **PASS (`130/130` Unity tests green, `0` errors/warnings, `verify_package.py` PASS, `crew scan-secrets` PASS)**

---

## 1. Automated Verification Summary

| Check | Result | Details |
|---|---:|---|
| `PlatformNavigation2D.Tests.EditMode` | **106 / 106 PASS** | `12.21 s`, `0` failed, `0` skipped |
| `PlatformNavigation2D.Tests.PlayMode` | **24 / 24 PASS** | `24.42 s`, `0` failed, `0` skipped |
| **Combined Unity 6 Test Runner** | **130 / 130 PASS** | `36.63 s`, `read_console`: **`0 errors, 0 warnings`** |
| `python .github/scripts/verify_package.py` | **PASSED (`0 errors`)** | `package.json@0.1.0`, `7` `.asmdef` (DAG), `198` `.cs`, `201/201` `.meta` GUIDs, `16` synced `Samples~` scripts, `48` PNGs / `51` synced `Art/` files |
| `crew scan-secrets` | **PASSED (`0 findings`)** | `832` files scanned |

---

## 2. Sprint 7 User Feedback & Regression Coverage Matrix

| User Feedback Item / Requirement (`#53`) | Automated Test | Status |
|---|---|---|
| **Alpha Halo / Fringe Audit:** semi-transparent boundary pixels (`8 <= a <= 200`, outer + internal cutouts of ladders, gates, one-way bridge, platforms, HeavyBrute, Crawler, BG_Cavern_Mid) free of bright white/light-grey halos | `ShowcaseArtPackAndSceneAuditTests.ShowcaseArtPack_AlphaEdgePixels_HaveNoBrightWhiteHaloArtifacts` | **PASS** |
| **Panoramic Background Composition:** `BG_Cavern_Far` & `BG_Cavern_Mid` non-tiled (`drawMode != Tiled`), `BG_Cavern_NearMist` `Tiled` with subtle `color.a <= 0.22f` | `ShowcaseArtPackAndSceneAuditTests.InteractiveShowcaseScene_BackgroundComposition_UsesPanoramicFarMidAndSubtleTiledMist` | **PASS** |
| **Zero-Levitation Platform Collider-to-Art Alignment:** all 9 playable platforms (`Island_JumpLeft_West/East`, `Island_JumpCenter`, `Island_JumpRight`, `DockLedge_Left/Right`, `OneWay_StepUp`, `MovingPlatform_DynamicIsland`, `Floor_LowerMain`) collider top Y matches visible opaque top art Y (`alpha > 32`) within `<= 0.085 m` | `ShowcaseArtPackAndSceneAuditTests.InteractiveShowcaseScene_PlatformColliders_AlignWithVisibleTopArtEdgeWithinTolerance` | **PASS** |
| **Player Idle & Foot Grounding:** stationary player has `IsGrounded == true`, `~0` velocity, active `Spirit_Body_Idle_*` + `Spirit_Glow_Idle_*`, and visible foot bottom Y of Player & grounded NPCs rests cleanly on navigable surface | `InteractiveShowcasePlayModeTests.InteractiveShowcaseScene_PlayerIdleFootGroundingAndSmoothRun_NoLevitationOrGroundedJitter` | **PASS** |
| **Smooth Flat + `20°` Slope Traversal:** continuous run across `Slope_Gentle20_Left` + `Floor_LowerMain` (`> 5 m` travel), monotonic X progression, `0` velocity stalls, `0` `IsVisuallyGrounded` drops | `InteractiveShowcasePlayModeTests.InteractiveShowcaseScene_PlayerIdleFootGroundingAndSmoothRun_NoLevitationOrGroundedJitter` | **PASS** |
| **Modular Ladder with One-Way `PlatformEffector2D` Top Hatch (`Ladder_TopHatch`):** (1) horizontal walk over top hatch stays on upper floor without falling in shaft; (2) climbing UP from bottom passes through one-way hatch onto upper platform; (3) holding Down (`S`) over top hatch drops cleanly onto ladder and descends to lower floor | `InteractiveShowcasePlayModeTests.InteractiveShowcaseScene_ModularLadderOneWayTopHatch_WalkOverClimbUpAndClimbDown` | **PASS** |
| **NPC `TraversalKind.Ladder` Bidirectional Ascent & Descent** | `InteractiveShowcasePlayModeTests.InteractiveShowcaseScene_LadderLink_AgentPlansAndClimbsUpAndDownViaTraversalKindLadder` | **PASS** |

---

## 3. Defect Caught & Resolved During QA Gate

1. **Bug (Fixed in `6ed47dd` by `unity`):** `SamplePlayerController2D.UpdateGroundState` (`Assets/Samples/PlatformNavigation2D/Scripts/Player/SamplePlayerController2D.cs:524`) checked `if (foundGround && verticalVel <= 1.2f)`. When running uphill on `Slope_Gentle20_Left` at `6.5 m/s`, tangent velocity produced `slopeVelocity.y ≈ +1.56 m/s > 1.2f`, immediately resetting `_isGrounded = false`, disabling slope-tangent motion, and causing `149` frames of `IsVisuallyGrounded` chatter/flicker over the hill crest.
   - **Resolution:** `unity` replaced the vertical velocity check with normal-projected velocity `Vector2.Dot(velocity, bestNormal) <= 1.2f`, added `_jumpUngroundedRemaining`, and applied `-_groundNormal` slope adhesion (`6ed47dd`, synced to `Samples~/InteractiveShowcase/`). Re-verified in Unity 6: **`130/130 PASS`**, `0` grounded drops, `0` velocity stalls.

---

## 4. Artifacts Added / Updated

- `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/Traversal/ShowcaseArtPackAndSceneAuditTests.cs`
- `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/InteractiveShowcasePlayModeTests.cs`
- `docs/qa/Sprint7_Polish_Verification_Report.md`
- `docs/qa/README.md`
