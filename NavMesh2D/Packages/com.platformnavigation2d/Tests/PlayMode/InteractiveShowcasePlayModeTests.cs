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
