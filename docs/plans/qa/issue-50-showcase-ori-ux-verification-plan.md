# Execution Plan — Issue #50: Sprint 6 Final QA Gate (Ori-Style Art Pack & Showcase UX)

- **Role:** `qa`
- **Issue:** `#50` (`[S6-P3] Финальный QA Gate Спринта 6: аудит ассет-пака, навигации по лестницам/склонам и нового UX витрины`)
- **Specifications:** `docs/architecture/ShowcaseArtAndUxSpec.md` (section 5), `docs/art/InteractiveShowcase_ArtPack.md`, `docs/architecture/CodingStandards.md`, `docs/adr/ADR-006`, `docs/adr/ADR-007`.
- **Dependencies:** `#45` (`art` role & limits), `#46` (Spec), `#47` (Characters art), `#48` (Environment & UI art), `#49` (`unity` InteractiveShowcase scene & UX rebuild).

---

## 1. Test Implementation Scope (Strictly in `qa` Zone)

### 1.1. EditMode Art Pack, Mirroring & Scene Integrity Audit
- Create `NavMesh2D/Packages/com.platformnavigation2d/Tests/EditMode/Traversal/ShowcaseArtPackAndSceneAuditTests.cs`:
  1. `ShowcaseArtPack_All24Textures_Have128PpuBilinearNoMipmapsAndWithinSizeBudget`:
     - Scans all `.png` files under `Assets/Samples/PlatformNavigation2D/Art/` (`Characters/`, `Environment/`, `UI/`):
       - Asserts exact count `>= 24` (4 character sheets + 20 environment/UI textures).
       - Via `AssetImporter.GetAtPath(assetPath) as TextureImporter`:
         - `textureType == TextureImporterType.Sprite`
         - `spritePixelsPerUnit == 128f`
         - `filterMode == FilterMode.Bilinear` (strictly NOT `Point` / pixel art!)
         - `mipmapEnabled == false`
         - `alphaIsTransparency == true`
       - Checks file size budgets per `ShowcaseArtAndUxSpec.md` section 1.3:
         - Character sheets (`Art/Characters/`): `<= 350 KB` each
         - Backgrounds (`BG_Cavern_*`): `<= 250 KB` each
         - Single sprites/platforms/UI: `<= 150 KB` each
         - Total `Art/` directory weight: `<= 6.0 MB` (hard ceiling; target `<= 3.0 MB`).
       - Verifies character sprite sheets load their expected sub-sprites (`Char_Spirit_Body_Sheet` >= 18, `Char_Spirit_EyesGlow_Sheet` >= 18, `Char_HeavyBrute_Sheet` >= 8, `Char_Crawler_Sheet` >= 8).
  2. `ShowcaseArtPack_UpmSamplesMirror_MatchesAssetsByteForByteAndGuidForGuid`:
     - Verifies 1:1 file-list parity between `Assets/Samples/PlatformNavigation2D/Art/` and `Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/Art/` for both `.png` and `.png.meta` files:
       - Identical relative paths, identical PNG byte lengths/hashes, and identical `.meta` GUIDs (regex `^guid:\s*([0-9a-fA-F]{32})$`).
  3. `InteractiveShowcaseScene_EditModeAudit_HasValidNonStalePolygonBakeAndZeroMissingSprites`:
     - Opens `Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity` (restores original active scene in `[OneTimeTearDown]`):
       - Asserts `NavigationWorld2D`, static `NavigationSurface2D` (`HasValidBake == true`, `IsBakeStale == false`, `0` extraction diagnostics, contains `PolygonCollider2D` organic slopes/platforms), and `MovingPlatform_DynamicIsland` (`SurfaceMobility.DynamicIsland`, `HasValidBake == true`, `IsBakeStale == false`).
       - Scans EVERY `SpriteRenderer` and `UnityEngine.UI.Image` (where sprite is assigned/required on scene objects) in the scene and verifies **0 `null` / Missing Sprite** references!
       - Scans all `NavigationLink2D` in the scene and asserts at least one bidirectional `TraversalKind.Ladder` link exists.
       - Verifies `PlatformNavigation2D.Samples` remains strictly isolated (no reverse refs from Core/Unity/Editor).

### 1.2. PlayMode Verification of New Showcase UX, Ladder Traversal & Organic Slopes
- Extend `NavMesh2D/Packages/com.platformnavigation2d/Tests/PlayMode/InteractiveShowcasePlayModeTests.cs`:
  - **Note on Assembly Boundaries:** `Tests/PlayMode` cannot directly reference `PlatformNavigation2D.Samples` (keeps package tests clean if Samples aren't imported, OR check `PlatformNavigation2D.Tests.PlayMode.asmdef` — inspect `.asmdef` once `#49` finishes; we can test all core/public `NavigationAgent2D` / `NavigationLink2D` / `NavigationWorld2D` / `NavigationObstacle2D` / `SpriteRenderer` / `Canvas` behaviors directly using public `PlatformNavigation2D.Unity` + `UnityEngine.UI` / `MonoBehaviour` inspection!).
  - Test 1 (`InteractiveShowcaseScene_LoadsAndSimulatesAllFourNpcArchetypesWithoutErrors` — updated for Sprint 6):
    - Loads `InteractiveShowcase.unity` in PlayMode;
    - Asserts `HasValidBake == true`, `IsBakeStale == false` on static + dynamic surfaces;
    - Asserts `Player`, `NPC_GroundWalker`, `NPC_AgileJumper`, `NPC_HeavyBrute`, `NPC_WallCeilingCrawler`, `Door_LowerGate`, `MovingPlatform_DynamicIsland`, at least one `PolygonCollider2D`, at least one `NavigationLink2D` with `TraversalKind.Ladder`, at least one Screen-Space Overlay `Canvas` (uGUI HUD), and World-Space `Canvas` badges over the 4 NPCs;
    - Asserts 0 `null` `SpriteRenderer.sprite` across active visual renderers;
    - Simulates `2.8s`: verifies `MovingPlatform_DynamicIsland` moves, `Door_LowerGate` toggles cleanly, all 4 NPC archetypes navigate actively with finite coordinates and valid `PathStatus`.
  - Test 2 (`InteractiveShowcaseScene_LadderLink_AgentPlansAndClimbsViaTraversalKindLadder`):
    - Loads `InteractiveShowcase.unity` in PlayMode;
    - Locates the scene's `NavigationLink2D` with `TraversalKind == TraversalKind.Ladder`;
    - Spawns a `NavigationAgent2D` + `KinematicSurfaceAdapter2D` (or uses `NPC_GroundWalker` / fresh agent with `Showcase_Agent_GroundWalker` asset) near `ladderLink.WorldStart`, subscribes to `TraversalStarted` & `TraversalFinished`, calls `SetDestination(ladderLink.WorldEnd)` -> asserts:
      - Path is `Complete` and contains a `TraversalKind.Ladder` waypoint;
      - Agent fires `TraversalStarted` with `Kind == TraversalKind.Ladder` and `TraversalFinished` with `TraversalOutcome.Completed`;
      - Agent arrives at `ladderLink.WorldEnd` (vertical ascent/descent verified!).
    - Also tests reverse direction (`WorldEnd -> WorldStart`) since ladder is bidirectional!
  - Test 3 (`InteractiveShowcaseScene_OrganicSlopesTargetBeaconAndCoreZeroGc`):
    - Loads `InteractiveShowcase.unity` in PlayMode;
    - Verifies `PolygonCollider2D` organic slopes (`~20°` and `~45°`) are traversable in the baked `DynamicNavigationWorld`: `HeavyBrute` traverses `20°` slope, `GroundWalker`/`AgileJumper` traverse `45°` slope, `WallCeilingCrawler` has valid ceiling/wall pathing;
    - Verifies `TargetBeacon` object / `MoveToBeacon` mode triggers path recalculation to a target world point on the arena (inspect exact public API or component name after `#49` finishes);
    - Verifies `NavigationWorld2D.FlushDynamicUpdates()` idle + stationary `Door_LowerGate` toggle allocates **`0 B GC`** in the rebuilt `InteractiveShowcase.unity`!

---

## 2. Verification & CI Audit Steps
1. Inspect `#49` scene hierarchy and `Samples` component names (`SampleLadder2D`, `SampleTargetBeacon2D`, `SampleShowcaseHud`, `SampleNpcWorldBadge2D`, `SampleCharacterAnimator2D`, `SampleShowcaseCamera2D`).
2. Write `ShowcaseArtPackAndSceneAuditTests.cs` and update `InteractiveShowcasePlayModeTests.cs`.
3. `refresh_unity` (`force`, `compile: request`) -> `read_console` = `0 errors`, `0 warnings`.
4. Run full `PlatformNavigation2D.Tests.EditMode` + `PlatformNavigation2D.Tests.PlayMode` (`120+` tests, 100% PASS, `0` console errors/warnings).
5. Verify `SampleScene.unity`, EditMode, and release `unity` (`crew release unity`).
6. Run `python .github/scripts/verify_package.py` and `crew scan-secrets` (`0` errors).

---

## 3. Report & Submission
1. Write `docs/qa/Sprint6_Showcase_Verification_Report.md` and link it in `docs/qa/README.md`.
2. Post summary comment on `#50` (`crew board comment 50`), commit via `crew commit 50`, move `#50` to `In review`, send `[DONE] #50` to `manager`, and return to background `crew wait`.
