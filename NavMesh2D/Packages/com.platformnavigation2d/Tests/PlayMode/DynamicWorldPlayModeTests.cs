// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: PlayMode integration tests for Golden_08_DynamicPlatformsAndDoors dynamic islands, doors, and GC.

using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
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
    /// End-to-end PlayMode verification suite for <c>Golden_08_DynamicPlatformsAndDoors.unity</c>
    /// covering dynamic island docking without rebake, selective invalidation on door close/open,
    /// mid-walk island deactivation safety, and 0 B GC runtime flushes (see ADR-007).
    /// </summary>
    [TestFixture]
    public sealed class DynamicWorldPlayModeTests
    {
        private const string Golden08ScenePath = "Assets/Scenes/Golden/Golden_08_DynamicPlatformsAndDoors.unity";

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
        public IEnumerator Golden08_MovingPlatformDocks_OpensPathAndAgentCrossesWithoutRebake()
        {
#if UNITY_EDITOR
            yield return LoadGolden08Scene();

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            GameObject movingPlatform = GameObject.Find("MovingPlatform");
            GameObject doorObj = GameObject.Find("Door_CorridorGate");

            Assert.That(world, Is.Not.Null, "Golden_08 must contain NavigationWorld2D.");
            Assert.That(movingPlatform, Is.Not.Null, "Golden_08 must contain MovingPlatform.");
            Assert.That(doorObj, Is.Not.Null, "Golden_08 must contain Door_CorridorGate.");

            NavigationObstacle2D door = doorObj.GetComponent<NavigationObstacle2D>();
            door.IsBlocking = false;

            // Start undocked so LeftShore and RightShore_Corridor are disconnected.
            Vector3 dockedPosition = movingPlatform.transform.position;
            movingPlatform.transform.position = new Vector3(dockedPosition.x, -6f, dockedPosition.z);
            world.FlushDynamicUpdates();

            Vector2 startPos = new Vector2(-7.5f, 0f);
            Vector2 goalPos = new Vector2(5.5f, 0f);
            NavigationAgent2D agent = SpawnKinematicAgent("DockingTestAgent", world, startPos, moveSpeed: 14f);

            yield return null;

            agent.SetDestination(goalPos);
            yield return WaitSimulatedSeconds(0.15f);

            Assert.That(
                agent.PathStatus,
                Is.EqualTo(PathStatus.Unreachable),
                "Path across chasm must be Unreachable while MovingPlatform is undocked.");

            // Move MovingPlatform into dock without calling any Bake API.
            movingPlatform.transform.position = dockedPosition;

            bool arrived = false;
            float elapsed = 0f;
            while (elapsed < 3.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                if (agent.PathStatus == PathStatus.Complete
                    && Vector2.Distance(agent.transform.position, goalPos) <= 0.35f)
                {
                    arrived = true;
                    break;
                }
            }

            Assert.That(
                arrived,
                Is.True,
                "Agent should automatically replan and cross MovingPlatform into RightShore_Corridor once docked (pos="
                + agent.transform.position + ", status=" + agent.PathStatus + ").");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Golden08_DoorClosedAndOpened_InvalidatesAffectedAgentOnlyAndResumesOrBypasses()
        {
#if UNITY_EDITOR
            yield return LoadGolden08Scene();

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            GameObject doorObj = GameObject.Find("Door_CorridorGate");
            Assert.That(world, Is.Not.Null);
            Assert.That(doorObj, Is.Not.Null);

            NavigationObstacle2D door = doorObj.GetComponent<NavigationObstacle2D>();
            door.IsBlocking = false;
            world.FlushDynamicUpdates();

            // Agent A walks across RightShore_Corridor (through door at x=7.5); Agent B walks on DistantIsolatedPlatform.
            Vector2 goalA = new Vector2(11.0f, 0f);
            Vector2 goalB = new Vector2(-19.0f, 0f);
            NavigationAgent2D agentA = SpawnKinematicAgent("CorridorAgentA", world, new Vector2(3.8f, 0f), moveSpeed: 2.2f);
            NavigationAgent2D agentB = SpawnKinematicAgent("DistantAgentB", world, new Vector2(-25.0f, 0f), moveSpeed: 3.0f);

            int invalidationsA = 0;
            int invalidationsB = 0;
            agentA.PathInvalidated += _ => invalidationsA++;
            agentB.PathInvalidated += _ => invalidationsB++;

            yield return null;

            agentA.SetDestination(goalA);
            agentB.SetDestination(goalB);

            yield return WaitSimulatedSeconds(0.15f);

            Assert.That(agentA.PathStatus, Is.EqualTo(PathStatus.Complete), "Agent A must start with a valid open corridor path.");
            Assert.That(agentB.PathStatus, Is.EqualTo(PathStatus.Complete), "Agent B must start with a valid path on DistantIsolatedPlatform.");
            Assert.That(agentA.transform.position.x, Is.LessThan(6.5f), "Agent A must still be ahead of the door before closing.");

            // Close Door_CorridorGate in front of running Agent A (capable of Jump/Drop -> must replan via UpperBypass).
            door.IsBlocking = true;
            yield return WaitSimulatedSeconds(0.25f);

            Assert.That(
                invalidationsA,
                Is.GreaterThanOrEqualTo(1),
                "Closing Door_CorridorGate in front of Agent A must fire PathInvalidated.");
            Assert.That(
                invalidationsB,
                Is.EqualTo(0),
                "Distant Agent B on DistantIsolatedPlatform must receive 0 PathInvalidated events.");
            Assert.That(
                agentA.PathStatus,
                Is.EqualTo(PathStatus.Complete),
                "Default agent with Jump capability should replan via RightShore_UpperBypass when corridor door closes.");

            // Also verify a ground-only agent without Jump capability becomes Unreachable when closed and resumes on open.
            NavigationAgentType2D groundOnlyType = ScriptableObject.CreateInstance<NavigationAgentType2D>();
            _createdObjects.Add(groundOnlyType);
            groundOnlyType.TraversalCapabilities = TraversalCapabilities.None;

            NavigationAgent2D groundOnlyAgent = SpawnKinematicAgent("GroundOnlyAgentC", world, new Vector2(3.8f, 0f), moveSpeed: 10.0f);
            groundOnlyAgent.AgentType = groundOnlyType;
            yield return null;

            groundOnlyAgent.SetDestination(goalA);
            yield return WaitSimulatedSeconds(0.15f);
            Assert.That(
                groundOnlyAgent.PathStatus,
                Is.EqualTo(PathStatus.Unreachable),
                "Ground-only agent without Jump capability must become Unreachable while Door_CorridorGate is closed.");

            // Re-open the door -> GroundOnlyAgentC must detect ObstacleOpened, resume, and reach goalA; Agent B undisturbed.
            door.IsBlocking = false;

            bool arrivedC = false;
            bool arrivedB = false;
            float elapsed = 0f;
            while (elapsed < 4.0f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                if (!arrivedC && Vector2.Distance(groundOnlyAgent.transform.position, goalA) <= 0.35f)
                {
                    arrivedC = true;
                }

                if (!arrivedB && Vector2.Distance(agentB.transform.position, goalB) <= 0.35f)
                {
                    arrivedB = true;
                }

                if (arrivedC && arrivedB)
                {
                    break;
                }
            }

            Assert.That(arrivedC, Is.True, "Ground-only agent must resume after door opens and reach goalA (pos=" + groundOnlyAgent.transform.position + ").");
            Assert.That(arrivedB, Is.True, "Agent B must reach goalB undisturbed on DistantIsolatedPlatform.");
            Assert.That(invalidationsB, Is.EqualTo(0), "Agent B must never have been invalidated by corridor door toggles.");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Golden08_RetractableBridgeDeactivatedMidWalk_SafelyRecoversWithoutExceptions()
        {
#if UNITY_EDITOR
            yield return LoadGolden08Scene();

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            GameObject bridgeObj = GameObject.Find("RetractableBridge");
            GameObject doorObj = GameObject.Find("Door_CorridorGate");

            Assert.That(world, Is.Not.Null);
            Assert.That(bridgeObj, Is.Not.Null);
            Assert.That(doorObj, Is.Not.Null);

            doorObj.GetComponent<NavigationObstacle2D>().IsBlocking = false;
            bridgeObj.SetActive(true);
            world.FlushDynamicUpdates();

            Vector2 goalOutpost = new Vector2(19.5f, 0f);
            NavigationAgent2D agent = SpawnKinematicAgent("BridgeWalker", world, new Vector2(10.5f, 0f), moveSpeed: 6.0f);
            int invalidationCount = 0;
            agent.PathInvalidated += _ => invalidationCount++;

            yield return null;

            agent.SetDestination(goalOutpost);

            // Walk until agent steps onto RetractableBridge (x in [12.3, 16.7]).
            bool steppedOnBridge = false;
            float elapsed = 0f;
            while (elapsed < 2.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                if (agent.transform.position.x > 12.6f && agent.transform.position.x < 16.2f)
                {
                    steppedOnBridge = true;
                    break;
                }
            }

            Assert.That(steppedOnBridge, Is.True, "Agent must step onto RetractableBridge before retraction (pos=" + agent.transform.position + ").");

            // Deactivate RetractableBridge mid-walk!
            bridgeObj.SetActive(false);
            yield return WaitSimulatedSeconds(0.35f);

            Vector2 posAfterRetract = agent.transform.position;
            Assert.That(float.IsNaN(posAfterRetract.x) || float.IsInfinity(posAfterRetract.x), Is.False);
            Assert.That(float.IsNaN(posAfterRetract.y) || float.IsInfinity(posAfterRetract.y), Is.False);
            Assert.That(
                invalidationCount,
                Is.GreaterThanOrEqualTo(1),
                "Deactivating RetractableBridge mid-walk must trigger PathInvalidated.");
            Assert.That(
                agent.PathStatus,
                Is.Not.EqualTo(PathStatus.Complete),
                "Path across deactivated RetractableBridge must not remain Complete.");

            // Reactivate bridge and verify world stays healthy without exceptions.
            bridgeObj.SetActive(true);
            yield return WaitSimulatedSeconds(0.2f);
            Assert.That(world.TryGetDynamicWorld((NavigationAgentType2D)null, out DynamicNavigationWorld dynWorld), Is.True);
            Assert.That(dynWorld.IslandCount, Is.GreaterThanOrEqualTo(3));
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Golden08_PlayModeFlushDynamicUpdates_IdleAndStationaryDoorToggleAllocateZeroGc()
        {
#if UNITY_EDITOR
            yield return LoadGolden08Scene();

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            GameObject doorObj = GameObject.Find("Door_CorridorGate");
            Assert.That(world, Is.Not.Null);
            Assert.That(doorObj, Is.Not.Null);

            NavigationObstacle2D door = doorObj.GetComponent<NavigationObstacle2D>();

            // Warmup dynamic world creation and internal caches.
            Assert.That(world.TryGetDynamicWorld((NavigationAgentType2D)null, out _), Is.True);
            for (int i = 0; i < 30; i++)
            {
                door.IsBlocking = (i & 1) == 0;
                world.FlushDynamicUpdates();
            }

            // 1. Measure idle FlushDynamicUpdates() GC over 100 calls.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long idleBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 100; i++)
            {
                bool changed = world.FlushDynamicUpdates();
                Assert.That(changed, Is.False);
            }

            long idleGc = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - idleBefore);
            Assert.That(idleGc, Is.EqualTo(0L), "PlayMode idle NavigationWorld2D.FlushDynamicUpdates must allocate 0 B GC.");

            // 2. Measure stationary NavigationObstacle2D.IsBlocking toggle + FlushDynamicUpdates() GC over 100 calls.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long toggleBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 100; i++)
            {
                door.IsBlocking = (i & 1) == 0;
                world.FlushDynamicUpdates();
            }

            long toggleGc = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - toggleBefore);
            Assert.That(toggleGc, Is.EqualTo(0L), "PlayMode stationary door toggle + FlushDynamicUpdates must allocate 0 B GC.");
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Golden08_UnreachableAgent_WaitingForUnblockDuringBridgeChurn_ObeysDebounceWithoutInvalidationStorm()
        {
#if UNITY_EDITOR
            yield return LoadGolden08Scene();

            NavigationWorld2D world = UnityEngine.Object.FindFirstObjectByType<NavigationWorld2D>();
            GameObject movingPlatform = GameObject.Find("MovingPlatform");
            Assert.That(world, Is.Not.Null, "Golden_08 must contain NavigationWorld2D.");
            Assert.That(movingPlatform, Is.Not.Null, "Golden_08 must contain MovingPlatform.");

            Vector3 dockedPosition = movingPlatform.transform.position;
            Vector3 undockedPosition = new Vector3(dockedPosition.x, -3.5f, dockedPosition.z);
            movingPlatform.transform.position = undockedPosition;
            world.FlushDynamicUpdates();

            NavigationAgent2D agent = SpawnKinematicAgent("WaitingUnblockAgent", world, new Vector2(-7.5f, 0f), moveSpeed: 6f);
            agent.RepathPolicy = new RepathPolicy(
                minRepathIntervalSeconds: 0.25f,
                destinationChangeThreshold: 0.25f,
                deferDuringActiveTraversal: true,
                maxConsecutiveFailureRetries: 3,
                failureRetryCooldownSeconds: 0.25f);
            agent.enabled = false;

            // Target on DistantIsolatedPlatform is permanently unreachable from LeftShore regardless of MovingPlatform.
            Vector2 unreachableGoal = new Vector2(-19.0f, 0f);
            agent.SetDestination(unreachableGoal);
            agent.ManualTick(0.02f);
            Assert.That(
                agent.PathStatus,
                Is.EqualTo(PathStatus.Unreachable),
                "Agent targeting DistantIsolatedPlatform from LeftShore must start Unreachable.");

            int pathCalculations = 0;
            int pathInvalidations = 0;
            agent.PathCalculated += (_, __) => pathCalculations++;
            agent.PathInvalidated += _ => pathInvalidations++;

            // Churn MovingPlatform bridges every tick for 0.60 s (30 ticks * 0.02 s) while calling SetDestination(sameGoal).
            // Without debounced waitingForUnblock, BridgesChanged would trigger ~30 ForceRepath() queries.
            for (int tick = 0; tick < 30; tick++)
            {
                movingPlatform.transform.position = (tick & 1) == 0 ? dockedPosition : undockedPosition;
                world.FlushDynamicUpdates();
                agent.SetDestination(unreachableGoal);
                agent.ManualTick(0.02f);
            }

            Assert.That(
                pathInvalidations,
                Is.EqualTo(0),
                "An already-Unreachable agent waiting for unblock must not spam PathInvalidated on BridgesChanged churn.");
            Assert.That(
                pathCalculations,
                Is.InRange(2, 3),
                "Waiting-for-unblock bridge churn over 0.60 s with MinRepathIntervalSeconds=0.25 s must execute 2..3 debounced retries, not a per-tick storm.");

            yield return null;
#else
            Assert.Ignore("EditorSceneManager.LoadSceneAsyncInPlayMode is Editor PlayMode only.");
            yield break;
#endif
        }

        private NavigationAgent2D SpawnKinematicAgent(
            string name,
            NavigationWorld2D world,
            Vector2 startPosition,
            float moveSpeed)
        {
            var agentObj = new GameObject(name);
            agentObj.transform.position = new Vector3(startPosition.x, startPosition.y, 0f);
            _createdObjects.Add(agentObj);

            KinematicSurfaceAdapter2D adapter = agentObj.AddComponent<KinematicSurfaceAdapter2D>();
            adapter.MoveSpeed = moveSpeed;

            NavigationAgent2D agent = agentObj.AddComponent<NavigationAgent2D>();
            agent.World = world;
            return agent;
        }

        private static IEnumerator WaitSimulatedSeconds(float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
        }

#if UNITY_EDITOR
        private static IEnumerator LoadGolden08Scene()
        {
            AsyncOperation loadOperation = EditorSceneManager.LoadSceneAsyncInPlayMode(
                Golden08ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOperation, Is.Not.Null, "Failed to start loading Golden_08_DynamicPlatformsAndDoors.unity.");

            while (!loadOperation.isDone)
            {
                yield return null;
            }

            yield return null;
        }
#endif
    }
}
