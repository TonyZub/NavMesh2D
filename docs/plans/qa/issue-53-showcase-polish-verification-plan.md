# Execution Plan — Issue #53: Sprint 7 Final QA Gate (Showcase Polish, Alpha Halos, Foot Grounding & Ladder Hatch)

- **Role:** `qa`
- **Issue:** `#53` (`[S7-P3] QA Gate Спринта 7: автотесты альфа-ореолов, прилегания ног к арту, плавности игрока и люка лестницы`)
- **Dependencies:** `#51` (`art` — alpha halo decontamination, panoramic background, platform trim & zero-gap character pivots), `#52` (`unity` — collider-to-art alignment, smooth `SamplePlayerController2D` + clean `Idle`, modular ladder with one-way `PlatformEffector2D` top hatch).

---

## 1. EditMode Audits (`Tests/EditMode/Traversal/ShowcaseArtPackAndSceneAuditTests.cs`)

1. **`ShowcaseArtPack_AlphaEdgePixels_HaveZeroBrightWhiteHaloArtifacts`:**
   - Decodes all 24 PNG files in `Assets/Samples/PlatformNavigation2D/Art/` directly via `Texture2D.LoadImage` (RGBA32, destroyed in `finally`).
   - For all non-white-body / non-additive-glow environment & character assets (`Env_*`, `BG_Cavern_Mid`, `Char_HeavyBrute_Sheet`, `Char_Crawler_Sheet`), inspects every semi-transparent boundary pixel (`8 <= alpha <= 200`, covering both outer edges and internal cutouts of ladders, gates, one-way bridges, arches, and golems).
   - Flags bright desaturated white/light-grey fringe pixels (`r > 215 && g > 215 && b > 215 && (max - min) < 25`) and asserts `0` bright white halo artifacts (allowing tiny highlight tolerance only if explicitly documented, targeting strict `<= 8` on `Char_Crawler_Sheet` and `0` on all `Env_*` / `BG_Cavern_Mid` / `Char_HeavyBrute_Sheet`).
2. **`InteractiveShowcaseScene_BackgroundComposition_MatchesPanoramicFarMidAndSubtleMist`:**
   - Opens `InteractiveShowcase.unity` (restores active scene in `[OneTimeTearDown]`).
   - Verifies `BG_Cavern_Far` and `BG_Cavern_Mid` have `SpriteRenderer.drawMode != SpriteDrawMode.Tiled`.
   - Verifies `BG_Cavern_NearMist` has `SpriteRenderer.drawMode == SpriteDrawMode.Tiled` and `color.a <= 0.22f`.
3. **`InteractiveShowcaseScene_PlatformColliders_AlignWithVisibleTopArtEdge`:**
   - Opens `InteractiveShowcase.unity`.
   - For all major playable platforms (`Floor_LowerMain`, `Island_JumpLeft`, `Island_JumpCenter`, `Island_JumpRight`, `DockLedge_Left`, `DockLedge_Right`, `OneWay_StepUp`, `MovingPlatform_DynamicIsland`), computes the world-space visible top opaque pixel Y (`alpha > 32`) from each platform's `SpriteRenderer` PNG texture + sprite rect/pivot/PPU/transform and compares against the collider's walkable top surface Y at the corresponding X.
   - Asserts `|colliderTopY - artTopY| <= 0.08f` (~10 px at `128 PPU`, zero levitation gap).

---

## 2. PlayMode Verification (`Tests/PlayMode/InteractiveShowcasePlayModeTests.cs`)

1. **`InteractiveShowcaseScene_PlayerIdleFootGroundingAndSmoothHorizontalRun_NoJitterOrLevitation`:**
   - Loads `InteractiveShowcase.unity` in PlayMode.
   - **Idle & Foot Grounding:** waits for player to settle with zero input -> asserts `SamplePlayerController2D` `IsGrounded == true`, velocity `~0`, active sprites are `Spirit_Body_Idle_*` + `Spirit_Glow_Idle_*`, and visible foot bottom Y of `Player` and all 4 NPCs rests cleanly on their supporting surface (no levitation).
   - **Smooth Horizontal Traversal (Flat + `20°` Slope):** drives horizontal input across the flat lower plateau and up/across `Slope_Gentle20_Left` using the public/test input hook exposed by `#52` -> asserts monotonic X progression without velocity dropping to `0` and without `IsGrounded` chatter/jitter.
2. **`InteractiveShowcaseScene_ModularLadderOneWayHatch_WalkOverClimbUpAndClimbDown`:**
   - Loads `InteractiveShowcase.unity` in PlayMode.
   - Locates `Ladder_MainVertical` (`SampleLadder2D` + top one-way hatch `PlatformEffector2D`) and `Player`:
     1. **Walk across top hatch without pressing `S`:** horizontal walk over the ladder opening keeps player on the upper floor (`y >= topSurfaceY - 0.15f`) — never falls into the shaft.
     2. **Climb UP from bottom to top:** upward input at the base of `Ladder_MainVertical` climbs cleanly through the one-way hatch and exits onto the upper platform (`y >= topSurfaceY - 0.10f`).
     3. **Climb DOWN from top hatch:** downward input (`S`) over the top hatch drops through the one-way hatch onto the ladder and smoothly descends to the lower floor (`y <= ladderBottomY + 0.35f`).
   - Companion test `InteractiveShowcaseScene_LadderLink_AgentPlansAndClimbsUpAndDownViaTraversalKindLadder` continues verifying NPC `TraversalKind.Ladder` ascent and descent.

---

## 3. Full Regression, Audit & Reporting
1. Inspect exact `#52` component APIs (`SamplePlayerController2D` test input hook, top hatch object name, collider layout) once `unity` finishes `#52`.
2. Implement tests, compile via `refresh_unity`, run full EditMode + PlayMode suites (`125+` tests, 100% PASS, `read_console` = `0 errors, 0 warnings`), restore `SampleScene.unity`, and release `unity` lock.
3. Run `python .github/scripts/verify_package.py` and `crew scan-secrets` (`0` errors).
4. Write `docs/qa/Sprint7_Polish_Verification_Report.md`, update `docs/qa/README.md`, comment on `#53`, commit via `crew commit 53`, move `#53` to `In review`, send `[DONE] #53` to `manager`, and resume background `crew wait`.
