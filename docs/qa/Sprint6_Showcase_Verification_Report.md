# Sprint 6 Verification Report — Ori-Style 2D Art Pack (`128 PPU`) & Interactive Showcase UX

- **Issue:** `#50` (`[S6-P3] Финальный QA Gate Спринта 6: аудит ассет-пака, навигации по лестницам/склонам и нового UX витрины`)
- **Date:** `2026-12-16`
- **Verified Commit SHA:** `20a8a99` (all Sprint 6 deliverables `#45..#49`)
- **Unity Version:** `6000.3.10f1` (`WindowsEditor`, `Mono`)
- **Verdict:** **PASS (`125/125` Unity tests green, `0` errors/warnings, `verify_package.py` PASS, `crew scan-secrets` PASS)**

---

## 1. Automated Verification Summary

| Check | Result | Details |
|---|---:|---|
| `PlatformNavigation2D.Tests.EditMode` | **103 / 103 PASS** | `19.98 s`, `0` failed, `0` skipped |
| `PlatformNavigation2D.Tests.PlayMode` | **22 / 22 PASS** | `18.30 s`, `0` failed, `0` skipped |
| **Combined Unity 6 Test Runner** | **125 / 125 PASS** | `38.28 s`, `read_console`: **`0 errors, 0 warnings`** |
| `python .github/scripts/verify_package.py` | **PASSED (`0 errors`)** | `package.json@0.1.0`, `7` `.asmdef` (DAG), `198` `.cs`, `201/201` `.meta` GUIDs, `16` synced `Samples~` scripts, `48` PNGs / `51` synced `Art/` files |
| `crew scan-secrets` | **PASSED (`0 findings`)** | `824` files scanned |

---

## 2. Sprint 6 Acceptance Criteria Coverage (`ShowcaseArtAndUxSpec.md` Section 5)

| Criterion | Automated Test / Audit | Status |
|---|---|---|
| All 24 Ori-style textures (`4` character sheets + `20` env/UI): `128 PPU`, `Bilinear`, `mipmapEnabled=false`, `alphaIsTransparency=true`, per-file limits (`<= 150/250/350 KB`) & total `Art/` weight `<= 6.0 MB` (`1.40 MB` actual) | `ShowcaseArtPackAndSceneAuditTests.ShowcaseArtPack_All24Textures_Have128PpuBilinearAndWithinWeightBudget` | **PASS** |
| Character sprite-sheet slicing (`Spirit Body >= 18`, `Spirit EyesGlow >= 18`, `HeavyBrute >= 8`, `Crawler >= 8` = `52` sub-sprites) | `ShowcaseArtPackAndSceneAuditTests.ShowcaseArtPack_All24Textures_Have128PpuBilinearAndWithinWeightBudget` | **PASS** |
| 1:1 byte-for-byte PNG & GUID-for-GUID `.meta` mirror between `Assets/Samples/PlatformNavigation2D/Art/` and `Samples~/InteractiveShowcase/Art/` | `ShowcaseArtPackAndSceneAuditTests.ShowcaseArtPack_UpmSamplesMirror_MatchesAssetsByteForByteAndGuidForGuid` + `verify_package.py` | **PASS** |
| Clean organic `PolygonCollider2D` bake (`HasValidBake == true`, `IsBakeStale == false`, `0` diagnostics) & `0` missing scripts / `0` missing sprites across `InteractiveShowcase.unity` | `ShowcaseArtPackAndSceneAuditTests.InteractiveShowcaseScene_EditModeAudit_HasCleanPolygonBakeLadderAndZeroMissingAssets` | **PASS** |
| Modular bidirectional ladder (`Ladder_MainVertical`, `TraversalKind.Ladder`): agent plans path, ascends and descends firing `TraversalStarted(Ladder)` and `TraversalFinished(Ladder, Completed)` | `InteractiveShowcasePlayModeTests.InteractiveShowcaseScene_LadderLink_AgentPlansAndClimbsUpAndDownViaTraversalKindLadder` | **PASS** |
| Organic slopes (`Slope_Gentle20_Left` for `HeavyBrute`, `Slope_Steep45_Right` for `GroundWalker`), `TargetBeacon` (`MoveToBeacon`), uGUI Screen-Space Overlay `ShowcaseHudCanvas`, dual-layer `Visual_Body`/`Visual_EyesGlow`, 4 `WorldBadge` Canvases, `Door_LowerGate`, `MovingPlatform_DynamicIsland` & all 4 NPCs active | `InteractiveShowcasePlayModeTests.InteractiveShowcaseScene_LoadsAndSimulatesAllFourNpcArchetypesWithoutErrors` + `InteractiveShowcaseScene_OrganicSlopesTargetBeaconAndCoreFlushZeroGc` | **PASS** |
| Zero steady-state GC in core runtime (`InteractiveShowcase` idle `FlushDynamicUpdates` + stationary `Door_LowerGate` toggle, plus `M3`/`M5` regressions) | `InteractiveShowcasePlayModeTests.InteractiveShowcaseScene_OrganicSlopesTargetBeaconAndCoreFlushZeroGc` + `M5ScalingBenchmarkTests` (`10/100/500/1000` agents = **`0 B GC/frame`**) | **PASS** |

---

## 3. Artifacts Added / Updated

- `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/Traversal/ShowcaseArtPackAndSceneAuditTests.cs`
- `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/InteractiveShowcasePlayModeTests.cs`
- `docs/qa/Sprint6_Showcase_Verification_Report.md`
- `docs/qa/README.md`
