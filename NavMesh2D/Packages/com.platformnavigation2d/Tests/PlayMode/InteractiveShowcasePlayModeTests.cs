// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: PlayMode integration tests for Ori-style InteractiveShowcase UX, ladders, slopes, and Golden_07.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace PlatformNavigation2D.Tests.PlayMode
{
    /// <summary>
    /// End-to-end PlayMode integration tests verifying <c>InteractiveShowcase.unity</c>
    /// (Ori-style 128 PPU visuals, uGUI Canvas HUD, World-Space badges, modular <see cref="TraversalKind.Ladder"/>
    /// traversal, organic <see cref="PolygonCollider2D"/> slopes, <c>TargetBeacon</c> Click-to-Move,
    /// dynamic door/platform, 0 B GC core flush, and all 4 NPC archetypes) plus
    /// <c>Golden_07_TraversalLinksAndDrops.unity</c>.
    /// </summary>
    [TestFixture]
    public sealed class InteractiveShowcasePlayModeTests
    {
        private const string ShowcaseScenePath = "Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity";
        private const string Golden07ScenePath = "Assets/Scenes/Golden/Golden_07_TraversalLinksAndDrops.unity";
        private const float SimulationDurationSeconds = 2.8f;

        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
        }

        [UnityTest]
        public IEnumerator InteractiveShowcaseScene_LoadsAndSimulatesAllFourNpcArchetypesWithoutErrors()
        {
#if UNITY_EDITOR
            yield return LoadSceneAsync(ShowcaseScenePath);

            GameObject player = GameObject.Find("Player");
            GameObject groundWalkerObj = GameObject.Find("NPC_GroundWalker");
            GameObject agileJumperObj = GameObject.Find("NPC_AgileJumper");
            GameObject heavyBruteObj = GameObject.Find("NPC_HeavyBrute");
            GameObject crawlerObj = GameObject.Find("NPC_WallCeilingCrawler");

            Assert.That(player, Is.Not.Null, "InteractiveShowcase must contain Player.");
            Assert.That(groundWalkerObj, Is.Not.Null, "InteractiveShowcase must contain NPC_GroundWalker.");
            Assert.That(agileJumperObj, Is.Not.Null, "InteractiveShowcase must contain NPC_AgileJumper.");
            Assert.That(heavyBruteObj, Is.Not.Null, "InteractiveShowcase must contain NPC_HeavyBrute.");
            Assert.That(crawlerObj, Is.Not.Null, "InteractiveShowcase must contain NPC_WallCeilingCrawler.");

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            NavigationSurface2D[] surfaces = UnityEngine.Object.FindObjectsByType<NavigationSurface2D>(FindObjectsSortMode.None);
            Assert.That(world, Is.Not.Null, "InteractiveShowcase must contain NavigationWorld2D.");
            Assert.That(surfaces.Length, Is.GreaterThanOrEqualTo(2), "InteractiveShowcase must have static + dynamic surfaces.");

            for (int i = 0; i < surfaces.Length; i++)
            {
                Assert.That(surfaces[i].HasValidBake, Is.True, surfaces[i].name + " must have valid bake.");
                Assert.That(surfaces[i].IsBakeStale, Is.False, surfaces[i].name + " bake must not be stale.");
            }

            GameObject doorObj = GameObject.Find("Door_LowerGate");
            GameObject movingPlatformObj = GameObject.Find("MovingPlatform_DynamicIsland");
            GameObject ladderObj = GameObject.Find("Ladder_MainVertical");
            GameObject hudCanvasObj = GameObject.Find("ShowcaseHudCanvas");
            GameObject beaconObj = GameObject.Find("TargetBeacon");

            Assert.That(doorObj, Is.Not.Null, "InteractiveShowcase must contain Door_LowerGate.");
            Assert.That(movingPlatformObj, Is.Not.Null, "InteractiveShowcase must contain MovingPlatform_DynamicIsland.");
            Assert.That(ladderObj, Is.Not.Null, "InteractiveShowcase must contain Ladder_MainVertical.");
            Assert.That(hudCanvasObj, Is.Not.Null, "InteractiveShowcase must contain ShowcaseHudCanvas (uGUI HUD).");
            Assert.That(beaconObj, Is.Not.Null, "InteractiveShowcase must contain TargetBeacon.");

            Canvas hudCanvas = hudCanvasObj.GetComponent<Canvas>();
            Assert.That(hudCanvas, Is.Not.Null);
            Assert.That(hudCanvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));

            // Verify every active SpriteRenderer has a valid non-null sprite and dual-layer spirit visuals exist.
            SpriteRenderer[] renderers = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
            Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(20));
            for (int i = 0; i < renderers.Length; i++)
            {
                Assert.That(renderers[i].sprite, Is.Not.Null, "Missing sprite on " + renderers[i].gameObject.name);
            }

            Assert.That(player.transform.Find("Visual_Body"), Is.Not.Null, "Player must have Visual_Body layer.");
            Assert.That(player.transform.Find("Visual_EyesGlow"), Is.Not.Null, "Player must have Visual_EyesGlow layer.");

            NavigationObstacle2D doorObstacle = doorObj.GetComponent<NavigationObstacle2D>();
            NavigationSurface2D movingSurface = movingPlatformObj.GetComponent<NavigationSurface2D>();
            Assert.That(doorObstacle, Is.Not.Null);
            Assert.That(movingSurface, Is.Not.Null);
            Assert.That(movingSurface.Mobility, Is.EqualTo(SurfaceMobility.DynamicIsland));
            Vector3 initialPlatformPos = movingPlatformObj.transform.position;

            NavigationAgent2D[] agents =
            {
                groundWalkerObj.GetComponent<NavigationAgent2D>(),
                agileJumperObj.GetComponent<NavigationAgent2D>(),
                heavyBruteObj.GetComponent<NavigationAgent2D>(),
                crawlerObj.GetComponent<NavigationAgent2D>()
            };

            Vector2[] initialPositions = new Vector2[agents.Length];
            float[] maxDisplacements = new float[agents.Length];
            for (int i = 0; i < agents.Length; i++)
            {
                Assert.That(agents[i], Is.Not.Null, "NPC #" + i + " must have NavigationAgent2D.");
                Assert.That(
                    agents[i].transform.Find("WorldBadge"),
                    Is.Not.Null,
                    agents[i].name + " must have WorldBadge World-Space Canvas.");
                initialPositions[i] = agents[i].transform.position;
            }

            float elapsed = 0f;
            bool toggledDoorClosed = false;
            bool toggledDoorRestored = false;
            bool platformMoved = false;
            bool initialDoorState = doorObstacle.IsBlocking;
            while (elapsed < SimulationDurationSeconds)
            {
                yield return null;
                elapsed += Time.deltaTime;

                if (!toggledDoorClosed && elapsed >= 0.6f)
                {
                    doorObstacle.IsBlocking = !initialDoorState;
                    toggledDoorClosed = true;
                }
                else if (!toggledDoorRestored && elapsed >= 1.2f)
                {
                    doorObstacle.IsBlocking = initialDoorState;
                    toggledDoorRestored = true;
                }

                if (!platformMoved && Vector3.Distance(movingPlatformObj.transform.position, initialPlatformPos) > 0.05f)
                {
                    platformMoved = true;
                }

                for (int i = 0; i < agents.Length; i++)
                {
                    float displacement = Vector2.Distance(agents[i].transform.position, initialPositions[i]);
                    if (displacement > maxDisplacements[i])
                    {
                        maxDisplacements[i] = displacement;
                    }
                }
            }

            Assert.That(platformMoved, Is.True, "MovingPlatform_DynamicIsland should move during InteractiveShowcase PlayMode.");

            int movingAgentCount = 0;
            for (int i = 0; i < agents.Length; i++)
            {
                NavigationAgent2D agent = agents[i];
                Vector2 pos = agent.transform.position;

                Assert.That(float.IsNaN(pos.x) || float.IsInfinity(pos.x), Is.False, agent.name + " x is non-finite.");
                Assert.That(float.IsNaN(pos.y) || float.IsInfinity(pos.y), Is.False, agent.name + " y is non-finite.");
                Assert.That(
                    agent.HasPath || agent.PathStatus == PathStatus.Complete || agent.PathStatus == PathStatus.Partial,
                    Is.True,
                    agent.name + " failed to compute a valid path in InteractiveShowcase (status=" + agent.PathStatus + ").");

                if (maxDisplacements[i] > 0.1f)
                {
                    movingAgentCount++;
                }
            }

            Assert.That(
                movingAgentCount,
                Is.EqualTo(agents.Length),
                "All 4 NPC archetypes should actively navigate and move during InteractiveShowcase simulation.");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator InteractiveShowcaseScene_LadderLink_AgentPlansAndClimbsUpAndDownViaTraversalKindLadder()
        {
#if UNITY_EDITOR
            yield return LoadSceneAsync(ShowcaseScenePath);

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            GameObject ladderObj = GameObject.Find("Ladder_MainVertical");
            GameObject groundWalkerObj = GameObject.Find("NPC_GroundWalker");
            Assert.That(world, Is.Not.Null);
            Assert.That(ladderObj, Is.Not.Null, "InteractiveShowcase must contain Ladder_MainVertical.");
            Assert.That(groundWalkerObj, Is.Not.Null);

            NavigationLink2D ladderLink = ladderObj.GetComponentInChildren<NavigationLink2D>();
            Assert.That(ladderLink, Is.Not.Null, "Ladder_MainVertical must contain a NavigationLink2D.");
            Assert.That(ladderLink.TraversalKind, Is.EqualTo(TraversalKind.Ladder));
            Assert.That(ladderLink.IsBidirectional, Is.True);

            NavigationAgentType2D walkerType = groundWalkerObj.GetComponent<NavigationAgent2D>().AgentType;
            Assert.That(walkerType, Is.Not.Null, "NPC_GroundWalker must reference Showcase_Agent_GroundWalker.");

            Vector2 ladderBottom = ladderLink.WorldStart.y <= ladderLink.WorldEnd.y
                ? ladderLink.WorldStart
                : ladderLink.WorldEnd;
            Vector2 ladderTop = ladderLink.WorldStart.y <= ladderLink.WorldEnd.y
                ? ladderLink.WorldEnd
                : ladderLink.WorldStart;
            Assert.That(ladderTop.y - ladderBottom.y, Is.GreaterThan(1.5f), "Ladder must span vertical height.");

            // Spawn a dedicated kinematic test climber using the showcase GroundWalker profile.
            GameObject climberObj = new GameObject("LadderVerificationClimber");
            climberObj.transform.position = new Vector3(ladderBottom.x, ladderBottom.y, 0f);
            _createdObjects.Add(climberObj);

            KinematicSurfaceAdapter2D adapter = climberObj.AddComponent<KinematicSurfaceAdapter2D>();
            adapter.MoveSpeed = 8f;
            adapter.ClimbSpeed = 6f;

            NavigationAgent2D climber = climberObj.AddComponent<NavigationAgent2D>();
            climber.World = world;
            climber.AgentType = walkerType;

            int ladderStarts = 0;
            int ladderCompletions = 0;
            climber.TraversalStarted += (_, info) =>
            {
                if (info.Segment.Kind == TraversalKind.Ladder)
                {
                    ladderStarts++;
                }
            };
            climber.TraversalFinished += (_, info, outcome) =>
            {
                if (info.Segment.Kind == TraversalKind.Ladder && outcome == TraversalOutcome.Completed)
                {
                    ladderCompletions++;
                }
            };

            yield return null;

            // 1. Ascend ladder from bottom to top and wait for TraversalFinished(Ladder, Completed).
            climber.SetDestination(ladderTop);
            bool reachedTop = false;
            float elapsed = 0f;
            while (elapsed < 4.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                if (ladderCompletions >= 1 && Vector2.Distance(climberObj.transform.position, ladderTop) <= 0.45f)
                {
                    reachedTop = true;
                    break;
                }
            }

            Assert.That(reachedTop, Is.True, "Climber must ascend Ladder_MainVertical and complete TraversalKind.Ladder (pos=" + climberObj.transform.position + ", completions=" + ladderCompletions + ").");
            Assert.That(ladderStarts, Is.GreaterThanOrEqualTo(1), "Ascending ladder must trigger TraversalStarted(Ladder).");
            Assert.That(ladderCompletions, Is.GreaterThanOrEqualTo(1), "Ascending ladder must complete with TraversalOutcome.Completed.");

            // 2. Descend bidirectional ladder from top back to bottom.
            int completionsBeforeDescent = ladderCompletions;
            climber.SetDestination(ladderBottom);
            bool reachedBottom = false;
            elapsed = 0f;
            while (elapsed < 4.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                if (ladderCompletions > completionsBeforeDescent
                    && Vector2.Distance(climberObj.transform.position, ladderBottom) <= 0.45f)
                {
                    reachedBottom = true;
                    break;
                }
            }

            Assert.That(reachedBottom, Is.True, "Climber must descend bidirectional Ladder_MainVertical and complete TraversalKind.Ladder (pos=" + climberObj.transform.position + ", completions=" + ladderCompletions + ").");
            Assert.That(ladderCompletions, Is.GreaterThan(completionsBeforeDescent), "Descending ladder must complete TraversalKind.Ladder.");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator InteractiveShowcaseScene_OrganicSlopesTargetBeaconAndCoreFlushZeroGc()
        {
#if UNITY_EDITOR
            yield return LoadSceneAsync(ShowcaseScenePath);

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            GameObject gentleSlope = GameObject.Find("Slope_Gentle20_Left");
            GameObject steepSlope = GameObject.Find("Slope_Steep45_Right");
            GameObject beaconObj = GameObject.Find("TargetBeacon");
            GameObject doorObj = GameObject.Find("Door_LowerGate");
            GameObject walkerObj = GameObject.Find("NPC_GroundWalker");
            GameObject bruteObj = GameObject.Find("NPC_HeavyBrute");

            Assert.That(world, Is.Not.Null);
            Assert.That(gentleSlope, Is.Not.Null, "InteractiveShowcase must contain Slope_Gentle20_Left.");
            Assert.That(steepSlope, Is.Not.Null, "InteractiveShowcase must contain Slope_Steep45_Right.");
            Assert.That(beaconObj, Is.Not.Null, "InteractiveShowcase must contain TargetBeacon.");
            Assert.That(doorObj, Is.Not.Null);

            PolygonCollider2D[] organicPolygons = UnityEngine.Object.FindObjectsByType<PolygonCollider2D>(FindObjectsSortMode.None);
            Assert.That(organicPolygons.Length, Is.GreaterThanOrEqualTo(6), "InteractiveShowcase must contain organic PolygonCollider2D platforms.");

            GameObject mainFloor = GameObject.Find("Floor_LowerMain");
            Assert.That(mainFloor, Is.Not.Null);
            Assert.That(mainFloor.GetComponent<PolygonCollider2D>(), Is.Not.Null, "Floor_LowerMain must use organic PolygonCollider2D.");

            NavigationAgent2D walkerAgent = walkerObj.GetComponent<NavigationAgent2D>();
            NavigationAgent2D bruteAgent = bruteObj.GetComponent<NavigationAgent2D>();

            // 1. Verify organic slopes are sampled cleanly in the baked world (HeavyBrute on ~20 deg, GroundWalker on ~45 deg).
            Vector2 gentleProbe = (Vector2)gentleSlope.transform.position + new Vector2(0f, 1.0f);
            Vector2 steepProbe = (Vector2)steepSlope.transform.position + new Vector2(0f, 1.0f);

            Assert.That(
                world.TrySamplePosition(gentleProbe, bruteAgent.AgentType, 2.5f, out SurfaceSample2D gentleSample),
                Is.True,
                "HeavyBrute must sample walkable surface on organic Slope_Gentle20_Left.");
            Assert.That(gentleSample.IsValid, Is.True);

            Assert.That(
                world.TrySamplePosition(steepProbe, walkerAgent.AgentType, 2.5f, out SurfaceSample2D steepSample),
                Is.True,
                "GroundWalker must sample walkable surface on organic Slope_Steep45_Right.");
            Assert.That(steepSample.IsValid, Is.True);

            // 2. Activate TargetBeacon (MoveToBeacon) via public PlaceBeacon method without referencing Samples asmdef.
            Component beaconComponent = FindComponentByTypeName(beaconObj, "SampleTargetBeacon2D");
            Assert.That(beaconComponent, Is.Not.Null, "TargetBeacon must have SampleTargetBeacon2D component.");

            MethodInfo placeMethod = beaconComponent.GetType().GetMethod("PlaceBeacon", BindingFlags.Instance | BindingFlags.Public);
            Assert.That(placeMethod, Is.Not.Null, "SampleTargetBeacon2D must expose public PlaceBeacon(Vector2, bool).");
            placeMethod.Invoke(beaconComponent, new object[] { gentleSample.Position, true });

            PropertyInfo isActiveProp = beaconComponent.GetType().GetProperty("IsActive", BindingFlags.Instance | BindingFlags.Public);
            Assert.That(isActiveProp, Is.Not.Null);
            Assert.That((bool)isActiveProp.GetValue(beaconComponent), Is.True, "TargetBeacon must become active after PlaceBeacon.");

            float elapsed = 0f;
            while (elapsed < 0.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }

            Assert.That(
                Vector2.Distance(walkerAgent.Destination, gentleSample.Position),
                Is.LessThan(2.5f),
                "Placing TargetBeacon must redirect GroundWalker toward the beacon target.");

            // 3. Verify 0 B GC on core NavigationWorld2D.FlushDynamicUpdates() (idle + stationary Door_LowerGate toggle).
            NavigationObstacle2D door = doorObj.GetComponent<NavigationObstacle2D>();
            for (int i = 0; i < 20; i++)
            {
                door.IsBlocking = (i & 1) == 0;
                world.FlushDynamicUpdates();
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long idleBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                world.FlushDynamicUpdates();
            }

            long idleGc = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - idleBefore);
            Assert.That(idleGc, Is.EqualTo(0L), "InteractiveShowcase idle FlushDynamicUpdates must allocate 0 B GC.");

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long doorBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                door.IsBlocking = (i & 1) == 0;
                world.FlushDynamicUpdates();
            }

            long doorGc = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - doorBefore);
            Assert.That(doorGc, Is.EqualTo(0L), "InteractiveShowcase stationary Door_LowerGate toggle must allocate 0 B GC.");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator InteractiveShowcaseScene_PlayerIdleFootGroundingAndSmoothRun_NoLevitationOrGroundedJitter()
        {
#if UNITY_EDITOR
            yield return LoadSceneAsync(ShowcaseScenePath);

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            GameObject playerObj = GameObject.Find("Player");
            Assert.That(world, Is.Not.Null);
            Assert.That(playerObj, Is.Not.Null);

            Component controller = FindComponentByTypeName(playerObj, "SamplePlayerController2D");
            Rigidbody2D body = playerObj.GetComponent<Rigidbody2D>();
            Assert.That(controller, Is.Not.Null, "Player must have SamplePlayerController2D.");
            Assert.That(body, Is.Not.Null, "Player must have Rigidbody2D.");

            // Let Player and all 4 NPCs settle on their starting surfaces.
            float settleElapsed = 0f;
            while (settleElapsed < 0.45f)
            {
                yield return null;
                settleElapsed += Time.deltaTime;
            }

            Type ctrlType = controller.GetType();
            PropertyInfo isGroundedProp = ctrlType.GetProperty("IsGrounded", BindingFlags.Instance | BindingFlags.Public);
            PropertyInfo isVisuallyGroundedProp = ctrlType.GetProperty("IsVisuallyGrounded", BindingFlags.Instance | BindingFlags.Public);
            FieldInfo horizField = ctrlType.GetField("_horizontalInput", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo vertField = ctrlType.GetField("_verticalInput", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo downField = ctrlType.GetField("_holdingDown", BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.That(isGroundedProp, Is.Not.Null);
            Assert.That(isVisuallyGroundedProp, Is.Not.Null);
            Assert.That(horizField, Is.Not.Null);
            Assert.That(vertField, Is.Not.Null);
            Assert.That(downField, Is.Not.Null);

            // 1. Verify Idle stability: IsGrounded == true, near-zero velocity, and Spirit Idle sprites active.
            Assert.That((bool)isGroundedProp.GetValue(controller), Is.True, "Idle player on floor must have IsGrounded == true.");
            Assert.That(Mathf.Abs(body.linearVelocity.x), Is.LessThan(0.1f), "Idle player must have ~0 horizontal velocity.");
            Assert.That(Mathf.Abs(body.linearVelocity.y), Is.LessThan(0.1f), "Idle player must have ~0 vertical velocity.");

            Transform bodyVisual = playerObj.transform.Find("Visual_Body");
            Transform glowVisual = playerObj.transform.Find("Visual_EyesGlow");
            Assert.That(bodyVisual, Is.Not.Null);
            Assert.That(glowVisual, Is.Not.Null);

            SpriteRenderer bodyRenderer = bodyVisual.GetComponent<SpriteRenderer>();
            SpriteRenderer glowRenderer = glowVisual.GetComponent<SpriteRenderer>();
            Assert.That(bodyRenderer.sprite.name.StartsWith("Spirit_Body_Idle_", StringComparison.Ordinal), Is.True, "Idle player must show Spirit_Body_Idle_* (was " + bodyRenderer.sprite.name + ").");
            Assert.That(glowRenderer.sprite.name.StartsWith("Spirit_Glow_Idle_", StringComparison.Ordinal), Is.True, "Idle player must show Spirit_Glow_Idle_* (was " + glowRenderer.sprite.name + ").");

            // 2. Verify zero-levitation foot contact for Player and grounded NPCs.
            AssertFootNearSurface(world, playerObj, null, maxGap: 0.14f);
            string[] groundedNpcNames = { "NPC_GroundWalker", "NPC_AgileJumper", "NPC_HeavyBrute" };
            for (int i = 0; i < groundedNpcNames.Length; i++)
            {
                GameObject npc = GameObject.Find(groundedNpcNames[i]);
                Assert.That(npc, Is.Not.Null);
                NavigationAgent2D agent = npc.GetComponent<NavigationAgent2D>();
                AssertFootNearSurface(world, npc, agent.AgentType, maxGap: 0.18f);
            }

            // 3. Drive smooth horizontal run rightward from spawn (-12.5) across the 20 deg Slope_Gentle20_Left
            // (-12.8 -> -9.6 -> -6.4) and onto the flat Floor_LowerMain plateau (-6.4 -> +8.8).
            // Yielding null executes right after Update() and right before the next FixedUpdate(), so setting
            // the input fields after every yield ensures 100% of FixedUpdate steps receive steady synthetic input.
            float startX = playerObj.transform.position.x;
            float previousX = startX;
            int groundedDrops = 0;
            int velocityStalls = 0;
            float runElapsed = 0f;

            while (runElapsed < 1.35f)
            {
                horizField.SetValue(controller, 1.0f);
                vertField.SetValue(controller, 0.0f);
                downField.SetValue(controller, false);

                yield return null;
                runElapsed += Time.deltaTime;

                float currentX = playerObj.transform.position.x;
                if (runElapsed > 0.25f)
                {
                    if (!(bool)isVisuallyGroundedProp.GetValue(controller))
                    {
                        groundedDrops++;
                    }

                    if (body.linearVelocity.x < 1.0f)
                    {
                        velocityStalls++;
                    }

                    Assert.That(
                        currentX,
                        Is.GreaterThanOrEqualTo(previousX - 0.02f),
                        "Player X must progress smoothly rightward without snagging backward.");
                }

                previousX = currentX;
            }

            float totalTravelX = playerObj.transform.position.x - startX;
            Assert.That(totalTravelX, Is.GreaterThan(5.0f), "Player should travel smoothly across 20 deg slope + flat plateau (travel=" + totalTravelX + ").");
            Assert.That(groundedDrops, Is.EqualTo(0), "Player must not chatter/drop IsVisuallyGrounded during 20 deg slope + flat run.");
            Assert.That(velocityStalls, Is.EqualTo(0), "Player horizontal velocity must not stall to 0 during 20 deg slope + flat run.");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator InteractiveShowcaseScene_ModularLadderOneWayTopHatch_WalkOverClimbUpAndClimbDown()
        {
#if UNITY_EDITOR
            yield return LoadSceneAsync(ShowcaseScenePath);

            GameObject playerObj = GameObject.Find("Player");
            GameObject ladderObj = GameObject.Find("Ladder_MainVertical");
            GameObject hatchObj = GameObject.Find("Ladder_TopHatch");

            Assert.That(playerObj, Is.Not.Null);
            Assert.That(ladderObj, Is.Not.Null, "InteractiveShowcase must contain Ladder_MainVertical.");
            Assert.That(hatchObj, Is.Not.Null, "InteractiveShowcase must contain Ladder_TopHatch.");

            Collider2D hatchCollider = hatchObj.GetComponent<Collider2D>();
            PlatformEffector2D hatchEffector = hatchObj.GetComponent<PlatformEffector2D>();
            Assert.That(hatchCollider, Is.Not.Null, "Ladder_TopHatch must have a Collider2D.");
            Assert.That(hatchEffector, Is.Not.Null, "Ladder_TopHatch must use PlatformEffector2D.");
            Assert.That(hatchEffector.useOneWay, Is.True, "Ladder_TopHatch PlatformEffector2D must be one-way.");

            Component controller = FindComponentByTypeName(playerObj, "SamplePlayerController2D");
            Component ladderComp = FindComponentByTypeName(ladderObj, "SampleLadder2D");
            Rigidbody2D body = playerObj.GetComponent<Rigidbody2D>();
            Assert.That(controller, Is.Not.Null);
            Assert.That(ladderComp, Is.Not.Null);
            Assert.That(body, Is.Not.Null);

            Type ctrlType = controller.GetType();
            PropertyInfo isClimbingProp = ctrlType.GetProperty("IsClimbingLadder", BindingFlags.Instance | BindingFlags.Public);
            FieldInfo horizField = ctrlType.GetField("_horizontalInput", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo vertField = ctrlType.GetField("_verticalInput", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo downField = ctrlType.GetField("_holdingDown", BindingFlags.Instance | BindingFlags.NonPublic);

            Type ladderType = ladderComp.GetType();
            float centerX = (float)ladderType.GetProperty("CenterX", BindingFlags.Instance | BindingFlags.Public).GetValue(ladderComp);
            float bottomY = (float)ladderType.GetProperty("BottomY", BindingFlags.Instance | BindingFlags.Public).GetValue(ladderComp);
            float topSurfaceY = hatchCollider.bounds.max.y;

            // 1. Walk horizontally OVER Ladder_TopHatch without pressing S: player must NOT fall into the shaft.
            TeleportPlayer(playerObj, body, new Vector2(centerX - 1.4f, topSurfaceY + 0.04f));
            yield return WaitFixedSteps(4);

            float minYDuringWalkOver = float.MaxValue;
            float elapsed = 0f;
            while (elapsed < 1.5f && playerObj.transform.position.x < centerX + 1.2f)
            {
                horizField.SetValue(controller, 1.0f);
                vertField.SetValue(controller, 0.0f);
                downField.SetValue(controller, false);

                yield return null;
                elapsed += Time.deltaTime;
                if (playerObj.transform.position.y < minYDuringWalkOver)
                {
                    minYDuringWalkOver = playerObj.transform.position.y;
                }
            }

            Assert.That(
                playerObj.transform.position.x,
                Is.GreaterThanOrEqualTo(centerX + 0.9f),
                "Player must walk smoothly across Ladder_TopHatch onto the opposite ledge.");
            Assert.That(
                minYDuringWalkOver,
                Is.GreaterThanOrEqualTo(topSurfaceY - 0.18f),
                "Walking across Ladder_TopHatch without pressing S must NOT fall into the ladder shaft (minY=" + minYDuringWalkOver + ", topY=" + topSurfaceY + ").");

            // 2. Climb UP from the bottom of Ladder_MainVertical all the way through the one-way hatch onto upper platform.
            TeleportPlayer(playerObj, body, new Vector2(centerX, bottomY + 0.08f));
            yield return WaitFixedSteps(4);

            bool enteredClimbUp = false;
            bool reachedTopPlatform = false;
            elapsed = 0f;
            while (elapsed < 3.5f)
            {
                horizField.SetValue(controller, 0.0f);
                vertField.SetValue(controller, 1.0f);
                downField.SetValue(controller, false);

                yield return null;
                elapsed += Time.deltaTime;

                bool climbing = (bool)isClimbingProp.GetValue(controller);
                if (climbing)
                {
                    enteredClimbUp = true;
                }

                if (playerObj.transform.position.y >= topSurfaceY - 0.04f && !climbing)
                {
                    reachedTopPlatform = true;
                    break;
                }
            }

            Assert.That(enteredClimbUp, Is.True, "Holding Up at bottom of Ladder_MainVertical must enter climbing mode.");
            Assert.That(
                reachedTopPlatform || playerObj.transform.position.y >= topSurfaceY - 0.04f,
                Is.True,
                "Player climbing up must pass through one-way Ladder_TopHatch and step onto top platform (y=" + playerObj.transform.position.y + ", topY=" + topSurfaceY + ").");

            // 3. Climb DOWN from upper platform through Ladder_TopHatch by holding S (Down).
            TeleportPlayer(playerObj, body, new Vector2(centerX, topSurfaceY + 0.04f));
            yield return WaitFixedSteps(4);

            bool enteredClimbDown = false;
            bool reachedBottomFloor = false;
            elapsed = 0f;
            while (elapsed < 3.5f)
            {
                horizField.SetValue(controller, 0.0f);
                vertField.SetValue(controller, -1.0f);
                downField.SetValue(controller, true);

                yield return null;
                elapsed += Time.deltaTime;

                if ((bool)isClimbingProp.GetValue(controller))
                {
                    enteredClimbDown = true;
                }

                if (playerObj.transform.position.y <= bottomY + 0.35f)
                {
                    reachedBottomFloor = true;
                    break;
                }
            }

            Assert.That(enteredClimbDown, Is.True, "Holding Down over Ladder_TopHatch must enter ladder descent through one-way hatch.");
            Assert.That(
                reachedBottomFloor,
                Is.True,
                "Player must pass through Ladder_TopHatch and descend smoothly to the lower floor (y=" + playerObj.transform.position.y + ", bottomY=" + bottomY + ").");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        private static void AssertFootNearSurface(
            NavigationWorld2D world,
            GameObject character,
            NavigationAgentType2D agentType,
            float maxGap)
        {
            Vector2 rootPos = character.transform.position;
            Assert.That(
                world.TrySamplePosition(rootPos, agentType, 1.5f, out SurfaceSample2D sample),
                Is.True,
                character.name + " must have a navigable surface directly underneath.");

            Transform visualBody = character.transform.Find("Visual_Body");
            SpriteRenderer renderer = visualBody != null
                ? visualBody.GetComponent<SpriteRenderer>()
                : character.GetComponentInChildren<SpriteRenderer>();
            Assert.That(renderer, Is.Not.Null);

            float footWorldY = renderer.bounds.min.y;
            float gap = Mathf.Abs(footWorldY - sample.Position.y);
            Assert.That(
                gap,
                Is.LessThanOrEqualTo(maxGap),
                character.name + " visible foot Y (" + footWorldY.ToString("F3")
                + ") must rest cleanly on surface Y (" + sample.Position.y.ToString("F3")
                + "), gap=" + gap.ToString("F3") + "m.");
        }

        private static void TeleportPlayer(GameObject playerObj, Rigidbody2D body, Vector2 targetPos)
        {
            body.linearVelocity = Vector2.zero;
            body.position = targetPos;
            playerObj.transform.position = new Vector3(targetPos.x, targetPos.y, playerObj.transform.position.z);
            Physics2D.SyncTransforms();
        }

        private static IEnumerator WaitFixedSteps(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return new WaitForFixedUpdate();
            }
        }

        [UnityTest]
        public IEnumerator InteractiveShowcaseScene_PlayerIdleOnMovingPlatform_RidesFromDockAToDockBWithoutSlipping()
        {
#if UNITY_EDITOR
            yield return LoadSceneAsync(ShowcaseScenePath);

            GameObject playerObj = GameObject.Find("Player");
            GameObject platformObj = GameObject.Find("MovingPlatform_DynamicIsland");
            Assert.That(playerObj, Is.Not.Null, "InteractiveShowcase must contain Player.");
            Assert.That(platformObj, Is.Not.Null, "InteractiveShowcase must contain MovingPlatform_DynamicIsland.");

            Component controller = FindComponentByTypeName(playerObj, "SamplePlayerController2D");
            Component shuttle = FindComponentByTypeName(platformObj, "SampleMovingPlatform2D");
            Rigidbody2D playerBody = playerObj.GetComponent<Rigidbody2D>();
            Collider2D platformCollider = platformObj.GetComponent<Collider2D>();

            Assert.That(controller, Is.Not.Null, "Player must have SamplePlayerController2D.");
            Assert.That(shuttle, Is.Not.Null, "MovingPlatform_DynamicIsland must have SampleMovingPlatform2D.");
            Assert.That(playerBody, Is.Not.Null, "Player must have Rigidbody2D.");
            Assert.That(platformCollider, Is.Not.Null, "MovingPlatform_DynamicIsland must have Collider2D.");

            // Snap shuttle to Dock A with a brief dwell so transit begins deterministically.
            Type shuttleType = shuttle.GetType();
            FieldInfo dockAField = shuttleType.GetField("_dockPositionA", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dockBField = shuttleType.GetField("_dockPositionB", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo speedField = shuttleType.GetField("_moveSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo configureMethod = shuttleType.GetMethod("Configure", BindingFlags.Instance | BindingFlags.Public);
            MethodInfo snapMethod = shuttleType.GetMethod("SnapToDock", BindingFlags.Instance | BindingFlags.Public);
            Assert.That(dockAField, Is.Not.Null);
            Assert.That(dockBField, Is.Not.Null);
            Assert.That(speedField, Is.Not.Null);
            Assert.That(configureMethod, Is.Not.Null);
            Assert.That(snapMethod, Is.Not.Null);

            Vector2 dockA = (Vector2)dockAField.GetValue(shuttle);
            Vector2 dockB = (Vector2)dockBField.GetValue(shuttle);
            float moveSpeed = (float)speedField.GetValue(shuttle);
            configureMethod.Invoke(shuttle, new object[] { dockA, dockB, moveSpeed, 0.15f });
            snapMethod.Invoke(shuttle, new object[] { true });
            Physics2D.SyncTransforms();

            Type ctrlType = controller.GetType();
            PropertyInfo isGroundedProp = ctrlType.GetProperty("IsGrounded", BindingFlags.Instance | BindingFlags.Public);
            FieldInfo horizField = ctrlType.GetField("_horizontalInput", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo vertField = ctrlType.GetField("_verticalInput", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(isGroundedProp, Is.Not.Null);
            Assert.That(horizField, Is.Not.Null);

            // Place Player idle on top of MovingPlatform_DynamicIsland at Dock A.
            Bounds platBounds = platformCollider.bounds;
            TeleportPlayer(playerObj, playerBody, new Vector2(platBounds.center.x, platBounds.max.y + 0.04f));
            horizField.SetValue(controller, 0f);
            if (vertField != null)
            {
                vertField.SetValue(controller, 0f);
            }

            // Let Player settle on the platform while still docked.
            yield return WaitFixedSteps(8);

            Assert.That((bool)isGroundedProp.GetValue(controller), Is.True, "Player must be grounded on MovingPlatform_DynamicIsland at Dock A.");
            float startPlatformX = platformObj.transform.position.x;
            float initialRelativeOffsetX = playerObj.transform.position.x - startPlatformX;
            float maxRelativeDriftX = 0f;
            int ungroundedFrames = 0;

            float elapsed = 0f;
            while (elapsed < 4.0f)
            {
                horizField.SetValue(controller, 0f);
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;

                float currentPlatformX = platformObj.transform.position.x;
                float currentRelativeX = playerObj.transform.position.x - currentPlatformX;
                float driftX = Mathf.Abs(currentRelativeX - initialRelativeOffsetX);
                if (driftX > maxRelativeDriftX)
                {
                    maxRelativeDriftX = driftX;
                }

                if (!(bool)isGroundedProp.GetValue(controller))
                {
                    ungroundedFrames++;
                }

                if (Mathf.Abs(currentPlatformX - startPlatformX) >= 1.5f)
                {
                    break;
                }
            }

            float platformTravelX = Mathf.Abs(platformObj.transform.position.x - startPlatformX);
            Assert.That(
                platformTravelX,
                Is.GreaterThan(1.2f),
                "MovingPlatform_DynamicIsland must travel > 1.2m toward Dock B (traveled " + platformTravelX.ToString("F2") + "m).");
            Assert.That(
                maxRelativeDriftX,
                Is.LessThanOrEqualTo(0.15f),
                "Idle Player must ride MovingPlatform_DynamicIsland without slipping (max X drift=" + maxRelativeDriftX.ToString("F3") + "m).");
            Assert.That(
                ungroundedFrames,
                Is.EqualTo(0),
                "Idle Player riding MovingPlatform_DynamicIsland must remain IsGrounded == true throughout transit.");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator InteractiveShowcaseScene_NavigationAgentOnMovingPlatform_RidesZeroGcAndExitsAtDockB()
        {
#if UNITY_EDITOR
            yield return LoadSceneAsync(ShowcaseScenePath);

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            GameObject platformObj = GameObject.Find("MovingPlatform_DynamicIsland");
            GameObject dockRightObj = GameObject.Find("DockLedge_Right");
            GameObject walkerObj = GameObject.Find("NPC_GroundWalker");

            Assert.That(world, Is.Not.Null, "InteractiveShowcase must contain NavigationWorld2D.");
            Assert.That(platformObj, Is.Not.Null, "InteractiveShowcase must contain MovingPlatform_DynamicIsland.");
            Assert.That(dockRightObj, Is.Not.Null, "InteractiveShowcase must contain DockLedge_Right.");
            Assert.That(walkerObj, Is.Not.Null, "InteractiveShowcase must contain NPC_GroundWalker.");

            NavigationSurface2D platformSurface = platformObj.GetComponent<NavigationSurface2D>();
            Collider2D platformCollider = platformObj.GetComponent<Collider2D>();
            Collider2D dockRightCollider = dockRightObj.GetComponent<Collider2D>();
            NavigationAgent2D agent = walkerObj.GetComponent<NavigationAgent2D>();
            Component shuttle = FindComponentByTypeName(platformObj, "SampleMovingPlatform2D");
            Component brain = FindComponentByTypeName(walkerObj, "SampleNpcBrain2D");

            Assert.That(platformSurface, Is.Not.Null);
            Assert.That(platformSurface.IsDynamicIsland, Is.True);
            Assert.That(platformCollider, Is.Not.Null);
            Assert.That(dockRightCollider, Is.Not.Null);
            Assert.That(agent, Is.Not.Null);
            Assert.That(shuttle, Is.Not.Null);

            if (brain is Behaviour brainBehaviour)
            {
                brainBehaviour.enabled = false;
            }

            // Configure shuttle with short dwell from Dock A to Dock B.
            Type shuttleType = shuttle.GetType();
            FieldInfo dockAField = shuttleType.GetField("_dockPositionA", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo dockBField = shuttleType.GetField("_dockPositionB", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo speedField = shuttleType.GetField("_moveSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo configureMethod = shuttleType.GetMethod("Configure", BindingFlags.Instance | BindingFlags.Public);
            MethodInfo snapMethod = shuttleType.GetMethod("SnapToDock", BindingFlags.Instance | BindingFlags.Public);
            PropertyInfo isDockedProp = shuttleType.GetProperty("IsDocked", BindingFlags.Instance | BindingFlags.Public);

            Vector2 dockA = (Vector2)dockAField.GetValue(shuttle);
            Vector2 dockB = (Vector2)dockBField.GetValue(shuttle);
            float moveSpeed = (float)speedField.GetValue(shuttle);
            configureMethod.Invoke(shuttle, new object[] { dockA, dockB, moveSpeed, 0.12f });
            snapMethod.Invoke(shuttle, new object[] { true });
            Physics2D.SyncTransforms();
            world.FlushDynamicUpdates();

            // Place NPC_GroundWalker on MovingPlatform_DynamicIsland and assign destination on DockLedge_Right.
            Bounds platBounds = platformCollider.bounds;
            walkerObj.transform.position = new Vector3(platBounds.center.x, platBounds.max.y, walkerObj.transform.position.z);
            agent.Stop();
            agent.Resume();

            Bounds dockRightBounds = dockRightCollider.bounds;
            Vector2 rightBankGoal = new Vector2(dockRightBounds.center.x, dockRightBounds.max.y);
            agent.SetDestination(rightBankGoal);

            yield return null;
            yield return null;

            Assert.That(
                agent.RidingSurface,
                Is.EqualTo(platformSurface),
                "NavigationAgent2D standing on MovingPlatform_DynamicIsland must lock onto its DynamicIsland surface.");

            float startPlatformX = platformObj.transform.position.x;
            bool observedTransitCarry = false;
            bool reachedRightBank = false;
            float elapsed = 0f;

            while (elapsed < 6.0f)
            {
                yield return null;
                elapsed += Time.deltaTime;

                bool docked = (bool)isDockedProp.GetValue(shuttle);
                float platformTravel = Mathf.Abs(platformObj.transform.position.x - startPlatformX);
                if (!docked && platformTravel > 0.6f && ReferenceEquals(agent.RidingSurface, platformSurface))
                {
                    float offsetFromPlatformCenter = Mathf.Abs(walkerObj.transform.position.x - platformObj.transform.position.x);
                    if (offsetFromPlatformCenter <= platBounds.extents.x + 0.15f)
                    {
                        observedTransitCarry = true;
                    }
                }

                if (Vector2.Distance((Vector2)walkerObj.transform.position, rightBankGoal) <= 0.45f)
                {
                    reachedRightBank = true;
                    break;
                }
            }

            Assert.That(
                observedTransitCarry,
                Is.True,
                "NavigationAgent2D must be carried along with MovingPlatform_DynamicIsland during transit.");
            Assert.That(
                reachedRightBank,
                Is.True,
                "NavigationAgent2D must disembark onto DockLedge_Right after docking at Dock B (pos="
                + walkerObj.transform.position + ", goal=" + rightBankGoal + ", status=" + agent.PathStatus + ").");

            // Part 2: Deterministic 0 B GC audit for DynamicIsland riding ticks after warmup.
            if (shuttle is Behaviour shuttleBehaviour)
            {
                shuttleBehaviour.enabled = false;
            }

            agent.enabled = false;
            snapMethod.Invoke(shuttle, new object[] { true });
            world.FlushDynamicUpdates();
            Bounds settledBounds = platformCollider.bounds;
            walkerObj.transform.position = new Vector3(settledBounds.center.x, settledBounds.max.y, walkerObj.transform.position.z);
            agent.SetDestination(new Vector2(settledBounds.center.x, settledBounds.max.y));

            const float stepDx = 0.03f;
            for (int i = 0; i < 10; i++)
            {
                Vector3 p = platformObj.transform.position;
                platformObj.transform.position = new Vector3(p.x + stepDx, p.y, p.z);
                world.FlushDynamicUpdates();
                agent.ManualTick(0.016f);
            }

            Assert.That(agent.RidingSurface, Is.EqualTo(platformSurface), "Agent must remain latched to DynamicIsland during warmup ticks.");

            float xBeforeMeasure = walkerObj.transform.position.x;
            float platBeforeMeasure = platformObj.transform.position.x;

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

            const int measuredTicks = 60;
            for (int i = 0; i < measuredTicks; i++)
            {
                Vector3 p = platformObj.transform.position;
                platformObj.transform.position = new Vector3(p.x + stepDx, p.y, p.z);
                world.FlushDynamicUpdates();
                agent.ManualTick(0.016f);
            }

            long allocatedBytes = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - bytesBefore);
            float agentTravel = walkerObj.transform.position.x - xBeforeMeasure;
            float platformTravelMeasured = platformObj.transform.position.x - platBeforeMeasure;

            Assert.That(
                allocatedBytes,
                Is.EqualTo(0L),
                "NavigationAgent2D riding on MovingPlatform_DynamicIsland must allocate 0 B GC after warmup.");
            Assert.That(
                Mathf.Abs(agentTravel - platformTravelMeasured),
                Is.LessThanOrEqualTo(0.01f),
                "NavigationAgent2D must match DynamicIsland displacement exactly during deterministic riding ticks.");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Golden07Scene_InPlayMode_LoadsNavigationWorldWithActiveLinks()
        {
#if UNITY_EDITOR
            yield return LoadSceneAsync(Golden07ScenePath);

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            NavigationSurface2D surface = UnityEngine.Object.FindFirstObjectByType<NavigationSurface2D>();
            NavigationLink2D[] links = UnityEngine.Object.FindObjectsByType<NavigationLink2D>(FindObjectsSortMode.None);

            Assert.That(world, Is.Not.Null);
            Assert.That(surface, Is.Not.Null);
            Assert.That(links.Length, Is.GreaterThanOrEqualTo(4));
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        private static Component FindComponentByTypeName(GameObject target, string typeName)
        {
            Component[] components = target.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i] != null && string.Equals(components[i].GetType().Name, typeName, StringComparison.Ordinal))
                {
                    return components[i];
                }
            }

            return null;
        }

#if UNITY_EDITOR
        private static IEnumerator LoadSceneAsync(string scenePath)
        {
            AsyncOperation loadOperation = EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOperation, Is.Not.Null, "Failed to start loading " + scenePath);

            while (!loadOperation.isDone)
            {
                yield return null;
            }

            yield return null;
        }
#endif
    }
}
