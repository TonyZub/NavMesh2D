// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: PlayMode tests for NavigationAgent2D lifecycle, debounce, links, cancellation, crawler, and 0 B GC/frame.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Core.Traversal;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification suite for <see cref="NavigationAgent2D"/> and
    /// <see cref="KinematicSurfaceAdapter2D"/> covering Rigidbody2D-free locomotion,
    /// repath debouncing, jump/one-way-drop traversals, mid-jump cancellation, failure recovery,
    /// wall/ceiling crawling, and 0 B GC/frame steady-state path following (see ADR-006).
    /// </summary>
    [TestFixture]
    public sealed class NavigationAgent2DPlayModeTests
    {
        private const int WarmupFrames = 120;
        private const int MeasuredFrames = 300;
        private const float SimulatedDeltaTime = 1f / 60f;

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
        public IEnumerator NavigationAgent2D_SpawnWithoutRigidbody2D_ReachesGoalAndUnregistersOnDespawn()
        {
            NavigationWorld2D world = CreateSinglePlatformWorld(width: 12f, out NavigationAgentType2D agentType);

            GameObject agentObj = CreateTracked("KinematicWalkerAgent");
            agentObj.transform.position = new Vector3(-4f, 0f, 0f);
            KinematicSurfaceAdapter2D adapter = agentObj.AddComponent<KinematicSurfaceAdapter2D>();
            adapter.MoveSpeed = 12f;

            NavigationAgent2D agent = agentObj.AddComponent<NavigationAgent2D>();
            agent.World = world;
            agent.AgentType = agentType;

            Assert.That(agentObj.GetComponent<Rigidbody2D>(), Is.Null, "Agent must operate without Rigidbody2D.");

            yield return null;

            Assert.That(ContainsAgent(agent), Is.True);

            agent.SetDestination(new Vector2(4f, 0f));

            bool arrived = false;
            float elapsed = 0f;
            while (elapsed < 3.0f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                if (agent.HasPath && agent.RemainingDistance <= 0.15f && Vector2.Distance(agentObj.transform.position, new Vector2(4f, 0f)) <= 0.25f)
                {
                    arrived = true;
                    break;
                }
            }

            Assert.That(arrived, Is.True, "Kinematic agent without Rigidbody2D should reach destination.");
            Assert.That(agent.PathStatus, Is.EqualTo(PathStatus.Complete));

            UnityEngine.Object.Destroy(agentObj);
            yield return null;

            Assert.That(ContainsAgent(agent), Is.False, "Despawned agent must unregister from ActiveAgents.");
        }

        [UnityTest]
        public IEnumerator NavigationAgent2D_FrequentSetDestinationEveryFrame_DebouncesAStarQueries()
        {
            NavigationWorld2D world = CreateSinglePlatformWorld(width: 20f, out NavigationAgentType2D agentType);

            GameObject agentObj = CreateTracked("DebounceAgent");
            agentObj.transform.position = new Vector3(-6f, 0f, 0f);
            KinematicSurfaceAdapter2D adapter = agentObj.AddComponent<KinematicSurfaceAdapter2D>();
            adapter.MoveSpeed = 2f;

            NavigationAgent2D agent = agentObj.AddComponent<NavigationAgent2D>();
            agent.World = world;
            agent.AgentType = agentType;
            agent.RepathPolicy = new RepathPolicy(
                minRepathIntervalSeconds: 0.30f,
                destinationChangeThreshold: 0.25f,
                deferDuringActiveTraversal: true);

            int pathCalculatedCount = 0;
            agent.PathCalculated += (_, __) => pathCalculatedCount++;

            yield return null;

            // Call SetDestination every frame for 18 frames (~0.3s total) with a moving target.
            for (int frame = 0; frame < 18; frame++)
            {
                agent.SetDestination(new Vector2(1f + (frame * 0.4f), 0f));
                yield return null;
            }

            Assert.That(pathCalculatedCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(
                pathCalculatedCount,
                Is.LessThanOrEqualTo(5),
                "Frequent SetDestination calls must be debounced rather than running A* every frame.");
        }

        [UnityTest]
        public IEnumerator NavigationAgent2D_JumpAndOneWayDrop_TraversesForwardAndRejectsReverseDrop()
        {
            NavigationWorld2D world = CreateJumpAndOneWayDropWorld(out NavigationAgentType2D jumperType);

            GameObject agentObj = CreateTracked("JumperAgent");
            agentObj.transform.position = new Vector3(-4f, 0f, 0f);
            KinematicSurfaceAdapter2D adapter = agentObj.AddComponent<KinematicSurfaceAdapter2D>();
            adapter.MoveSpeed = 14f;
            adapter.JumpSpeed = 14f;
            adapter.DropGravity = 40f;

            NavigationAgent2D agent = agentObj.AddComponent<NavigationAgent2D>();
            agent.World = world;
            agent.AgentType = jumperType;

            int jumpStarted = 0;
            int jumpCompleted = 0;
            int dropStarted = 0;
            int dropCompleted = 0;

            agent.TraversalStarted += (_, info) =>
            {
                if (info.Segment.Kind == TraversalKind.Jump)
                {
                    jumpStarted++;
                }
                else if (info.Segment.Kind == TraversalKind.Drop)
                {
                    dropStarted++;
                }
            };

            agent.TraversalFinished += (_, info, outcome) =>
            {
                if (outcome != TraversalOutcome.Completed)
                {
                    return;
                }

                if (info.Segment.Kind == TraversalKind.Jump)
                {
                    jumpCompleted++;
                }
                else if (info.Segment.Kind == TraversalKind.Drop)
                {
                    dropCompleted++;
                }
            };

            yield return null;

            // Route: Left (-4,0) --[Jump]--> Center (2,2) --[OneWay Drop]--> Right (8,0).
            agent.SetDestination(new Vector2(9f, 0f));

            bool reachedRight = false;
            float elapsed = 0f;
            while (elapsed < 4.0f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                if (Vector2.Distance(agentObj.transform.position, new Vector2(9f, 0f)) <= 0.35f)
                {
                    reachedRight = true;
                    break;
                }
            }

            Assert.That(reachedRight, Is.True, "Agent should complete Jump + OneWay Drop to reach right platform.");
            Assert.That(jumpStarted, Is.EqualTo(1));
            Assert.That(jumpCompleted, Is.EqualTo(1));
            Assert.That(dropStarted, Is.EqualTo(1));
            Assert.That(dropCompleted, Is.EqualTo(1));

            // Reverse path from Right (9,0) back up to Center (2,2) must be Unreachable because Drop is one-way.
            agent.SetDestination(new Vector2(2f, 2f));
            agent.ForceRepath();
            yield return null;
            yield return null;

            Assert.That(agent.PathStatus, Is.EqualTo(PathStatus.Unreachable));
        }

        [UnityTest]
        public IEnumerator NavigationAgent2D_CancelMidJumpAndReportFailure_NoDoubleFinishAndRecoversViaReplan()
        {
            NavigationWorld2D world = CreateJumpAndOneWayDropWorld(out NavigationAgentType2D jumperType);

            GameObject agentObj = CreateTracked("CancelRecoverAgent");
            agentObj.transform.position = new Vector3(-3f, 0f, 0f);
            KinematicSurfaceAdapter2D adapter = agentObj.AddComponent<KinematicSurfaceAdapter2D>();
            adapter.MoveSpeed = 12f;
            adapter.JumpSpeed = 4f;

            NavigationAgent2D agent = agentObj.AddComponent<NavigationAgent2D>();
            agent.World = world;
            agent.AgentType = jumperType;
            agent.FailurePolicy = TraversalFailurePolicy.ReplanImmediately;

            int cancelledCount = 0;
            int failedCount = 0;
            int completedCount = 0;
            int pathCalculatedCount = 0;
            bool triggerCancelOnNextStart = true;
            bool triggerFailOnNextStart = false;

            agent.PathCalculated += (_, __) => pathCalculatedCount++;
            agent.TraversalStarted += (a, info) =>
            {
                if (triggerCancelOnNextStart && info.Segment.Kind == TraversalKind.Jump)
                {
                    triggerCancelOnNextStart = false;
                    a.CancelTraversal();
                    // Calling CancelTraversal a second time must be a safe no-op without duplicate event.
                    a.CancelTraversal();
                }
                else if (triggerFailOnNextStart && info.Segment.Kind == TraversalKind.Jump)
                {
                    triggerFailOnNextStart = false;
                    a.ReportTraversalFailed();
                    // Duplicate failure report must be ignored.
                    a.ReportTraversalFailed();
                }
            };

            agent.TraversalFinished += (_, __, outcome) =>
            {
                if (outcome == TraversalOutcome.Cancelled)
                {
                    cancelledCount++;
                }
                else if (outcome == TraversalOutcome.Failed)
                {
                    failedCount++;
                }
                else if (outcome == TraversalOutcome.Completed)
                {
                    completedCount++;
                }
            };

            yield return null;

            // Phase 1: mid-jump cancellation.
            agent.SetDestination(new Vector2(3f, 2f));
            float phase1Elapsed = 0f;
            while (phase1Elapsed < 2.0f && cancelledCount == 0)
            {
                yield return null;
                phase1Elapsed += Time.deltaTime;
            }

            // Advance extra frames to confirm no late/double TraversalFinished fires.
            for (int frame = 0; frame < 10; frame++)
            {
                yield return null;
            }

            Assert.That(cancelledCount, Is.EqualTo(1), "Mid-jump cancel must emit exactly one Cancelled event.");
            Assert.That(completedCount, Is.EqualTo(0), "Cancelled jump must never emit Completed.");
            Assert.That(adapter.IsExecutingTraversal, Is.False, "Adapter must not keep executing a cancelled traversal.");
            Assert.That(agentObj.transform.position.x, Is.LessThan(-0.5f), "Cancelled jump must not launch agent onto target platform.");

            // Phase 2: failure recovery triggers automatic replan.
            int pathsBeforeFail = pathCalculatedCount;
            triggerFailOnNextStart = true;
            agent.SetDestination(new Vector2(3f, 2f));
            agent.ForceRepath();

            float phase2Elapsed = 0f;
            while (phase2Elapsed < 2.5f && (failedCount == 0 || pathCalculatedCount <= pathsBeforeFail + 1))
            {
                yield return null;
                phase2Elapsed += Time.deltaTime;
            }

            Assert.That(failedCount, Is.EqualTo(1), "Failed traversal must emit exactly one Failed event.");
            Assert.That(
                pathCalculatedCount,
                Is.GreaterThan(pathsBeforeFail + 1),
                "Failure recovery must trigger an automatic replan.");
        }

        [UnityTest]
        public IEnumerator NavigationAgent2D_WallCeilingCrawlerInPlayMode_TraversesWallAndCeiling()
        {
            NavigationWorld2D world = CreateCrawlerBlockWorld(out NavigationAgentType2D crawlerType);

            GameObject agentObj = CreateTracked("CrawlerAgent");
            agentObj.transform.position = new Vector3(0.5f, 2f, 0f);
            KinematicSurfaceAdapter2D adapter = agentObj.AddComponent<KinematicSurfaceAdapter2D>();
            adapter.MoveSpeed = 12f;
            adapter.AlignUpToSurfaceNormal = true;

            NavigationAgent2D agent = agentObj.AddComponent<NavigationAgent2D>();
            agent.World = world;
            agent.AgentType = crawlerType;

            yield return null;

            // Travel from top floor (0.5, 2) around right wall (2, y) onto bottom ceiling (0.5, -2).
            agent.SetDestination(new Vector2(0.5f, -2f));

            bool visitedWall = false;
            bool reachedCeiling = false;
            float elapsed = 0f;

            while (elapsed < 4.0f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                Vector2 pos = agentObj.transform.position;
                if (pos.x >= 1.85f && pos.y > -1.5f && pos.y < 1.5f)
                {
                    visitedWall = true;
                }

                if (pos.y <= -1.85f && Vector2.Distance(pos, new Vector2(0.5f, -2f)) <= 0.35f)
                {
                    reachedCeiling = true;
                    break;
                }
            }

            Assert.That(visitedWall, Is.True, "Crawler should climb along the vertical wall.");
            Assert.That(reachedCeiling, Is.True, "Crawler should arrive on the inverted ceiling.");
        }

        [UnityTest]
        [Category("Benchmark")]
        public IEnumerator Benchmark_M3SteadyStatePathFollowing_10And100Agents_ZeroGcBytesPerFrame()
        {
            yield return RunAgentScalingBenchmark(agentCount: 10);
            yield return RunAgentScalingBenchmark(agentCount: 100);
        }

        private IEnumerator RunAgentScalingBenchmark(int agentCount)
        {
            NavigationWorld2D world = CreateSinglePlatformWorld(width: 80f, out NavigationAgentType2D agentType);
            NavigationAgent2D[] agents = new NavigationAgent2D[agentCount];

            for (int i = 0; i < agentCount; i++)
            {
                GameObject obj = CreateTracked("BenchAgent_" + agentCount + "_" + i);
                float startX = -35f + ((i % 20) * 0.5f);
                obj.transform.position = new Vector3(startX, 0f, 0f);

                KinematicSurfaceAdapter2D adapter = obj.AddComponent<KinematicSurfaceAdapter2D>();
                adapter.MoveSpeed = 0.5f;

                NavigationAgent2D agent = obj.AddComponent<NavigationAgent2D>();
                agent.World = world;
                agent.AgentType = agentType;
                // Disable Update auto-tick during controlled ManualTick benchmark so timing & GC isolate agent ticks cleanly.
                agent.enabled = false;
                agents[i] = agent;
            }

            yield return null;

            world.Warmup(agentType);

            for (int i = 0; i < agentCount; i++)
            {
                agents[i].SetDestination(new Vector2(35f, 0f));
            }

            // Warmup ticks: compute initial paths and stabilize JIT/buffers before measuring.
            for (int frame = 0; frame < WarmupFrames; frame++)
            {
                for (int i = 0; i < agentCount; i++)
                {
                    agents[i].ManualTick(SimulatedDeltaTime);
                }
            }

            for (int i = 0; i < agentCount; i++)
            {
                Assert.That(agents[i].HasPath, Is.True, "All benchmark agents must be actively following a path.");
                Assert.That(agents[i].RemainingDistance, Is.GreaterThan(5f));
            }

            double[] frameMilliseconds = new double[MeasuredFrames];
            double ticksToMs = 1000.0 / Stopwatch.Frequency;

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int frame = 0; frame < MeasuredFrames; frame++)
            {
                long startTimestamp = Stopwatch.GetTimestamp();
                for (int i = 0; i < agentCount; i++)
                {
                    agents[i].ManualTick(SimulatedDeltaTime);
                }

                long endTimestamp = Stopwatch.GetTimestamp();
                frameMilliseconds[frame] = (endTimestamp - startTimestamp) * ticksToMs;
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalGcBytes = Math.Max(0L, gcAfter - gcBefore);
            long gcBytesPerFrame = totalGcBytes / MeasuredFrames;

            Array.Sort(frameMilliseconds);
            double p50Ms = GetPercentile(frameMilliseconds, 0.50);
            double p95Ms = GetPercentile(frameMilliseconds, 0.95);
            double p99Ms = GetPercentile(frameMilliseconds, 0.99);

            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "[M3_BENCHMARK] SteadyStateFollowing (agents={0}, warmup={1}, frames={2}): "
                + "p50={3:F4} ms/frame, p95={4:F4} ms/frame, p99={5:F4} ms/frame, totalGC={6} B, gcPerFrame={7} B",
                agentCount,
                WarmupFrames,
                MeasuredFrames,
                p50Ms,
                p95Ms,
                p99Ms,
                totalGcBytes,
                gcBytesPerFrame);

            TestContext.Out.WriteLine(summary);

            Assert.That(totalGcBytes, Is.EqualTo(0L), summary);

            // Clean up between 10-agent and 100-agent runs.
            TearDown();
            yield return null;
        }

        private NavigationWorld2D CreateSinglePlatformWorld(float width, out NavigationAgentType2D agentType)
        {
            agentType = CreateAgentTypeAsset(AgentProfile.DefaultGroundWalker);

            GameObject surfaceRoot = CreateTracked("SinglePlatformSurface");
            NavigationSurface2D surface = surfaceRoot.AddComponent<NavigationSurface2D>();
            surface.SetAgentTypes(new[] { agentType });

            GameObject floor = CreateTracked("Floor", surfaceRoot.transform);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(width, 1f);

            BakeSurface(surface);

            GameObject worldObj = CreateTracked("NavWorld");
            NavigationWorld2D world = worldObj.AddComponent<NavigationWorld2D>();
            world.SetSurfaces(new[] { surface });
            return world;
        }

        private NavigationWorld2D CreateJumpAndOneWayDropWorld(out NavigationAgentType2D jumperType)
        {
            AgentProfile jumperProfile = new AgentProfile(
                radius: 0.25f,
                height: 0.80f,
                maxGroundSlopeDegrees: 50f,
                orientationMode: AgentOrientationMode.GroundOnly,
                attachmentMode: SurfaceAttachmentMode.GravityBound,
                maxStepHeight: 0.45f,
                traversalCapabilityMask: (uint)(TraversalCapabilities.Jump | TraversalCapabilities.Drop));
            jumperType = CreateAgentTypeAsset(jumperProfile);

            GameObject surfaceRoot = CreateTracked("JumpDropSurface");
            NavigationSurface2D surface = surfaceRoot.AddComponent<NavigationSurface2D>();
            surface.SetAgentTypes(new[] { jumperType });

            // Left platform: x in [-6, -2], top y = 0.
            GameObject left = CreateTracked("LeftPlatform", surfaceRoot.transform);
            left.transform.position = new Vector3(-4f, -0.5f, 0f);
            left.AddComponent<BoxCollider2D>().size = new Vector2(4f, 1f);

            // Center elevated platform: x in [0, 4], top y = 2.
            GameObject center = CreateTracked("CenterPlatform", surfaceRoot.transform);
            center.transform.position = new Vector3(2f, 1.5f, 0f);
            center.AddComponent<BoxCollider2D>().size = new Vector2(4f, 1f);

            // Right lower platform: x in [7, 11], top y = 0.
            GameObject right = CreateTracked("RightPlatform", surfaceRoot.transform);
            right.transform.position = new Vector3(9f, -0.5f, 0f);
            right.AddComponent<BoxCollider2D>().size = new Vector2(4f, 1f);

            // Bidirectional Jump: Left (-2.2, 0) <-> Center (0.3, 2).
            GameObject jumpObj = CreateTracked("Link_Jump", surfaceRoot.transform);
            NavigationLink2D jumpLink = jumpObj.AddComponent<NavigationLink2D>();
            jumpLink.StartOffset = new Vector2(-2.2f, 0f);
            jumpLink.EndOffset = new Vector2(0.3f, 2f);
            jumpLink.TraversalKind = TraversalKind.Jump;
            jumpLink.IsBidirectional = true;

            // One-way Drop: Center (3.7, 2) -> Right (7.4, 0).
            GameObject dropObj = CreateTracked("Link_Drop", surfaceRoot.transform);
            NavigationLink2D dropLink = dropObj.AddComponent<NavigationLink2D>();
            dropLink.StartOffset = new Vector2(3.7f, 2f);
            dropLink.EndOffset = new Vector2(7.4f, 0f);
            dropLink.TraversalKind = TraversalKind.Drop;
            dropLink.IsBidirectional = false;

            BakeSurface(surface);

            GameObject worldObj = CreateTracked("JumpDropWorld");
            NavigationWorld2D world = worldObj.AddComponent<NavigationWorld2D>();
            world.SetSurfaces(new[] { surface });
            return world;
        }

        private NavigationWorld2D CreateCrawlerBlockWorld(out NavigationAgentType2D crawlerType)
        {
            crawlerType = CreateAgentTypeAsset(AgentProfile.DefaultWallCeilingCrawler);

            GameObject surfaceRoot = CreateTracked("CrawlerSurface");
            NavigationSurface2D surface = surfaceRoot.AddComponent<NavigationSurface2D>();
            surface.SetAgentTypes(new[] { crawlerType });

            GameObject block = CreateTracked("CrawlerBlock", surfaceRoot.transform);
            block.transform.position = Vector3.zero;
            block.AddComponent<BoxCollider2D>().size = new Vector2(4f, 4f);

            BakeSurface(surface);

            GameObject worldObj = CreateTracked("CrawlerWorld");
            NavigationWorld2D world = worldObj.AddComponent<NavigationWorld2D>();
            world.SetSurfaces(new[] { surface });
            return world;
        }

        private NavigationAgentType2D CreateAgentTypeAsset(in AgentProfile profile)
        {
            NavigationAgentType2D asset = ScriptableObject.CreateInstance<NavigationAgentType2D>();
            asset.ApplyPreset(profile);
            _createdObjects.Add(asset);
            return asset;
        }

        private void BakeSurface(NavigationSurface2D surface)
        {
            NavigationBakeAsset2D bakeAsset = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
            _createdObjects.Add(bakeAsset);
            BakedSurfaceData data = surface.BuildBakedData();
            bakeAsset.SetBakedData(data);
            surface.BakedAsset = bakeAsset;
        }

        private GameObject CreateTracked(string name, Transform parent = null)
        {
            var obj = new GameObject(name);
            if (parent != null)
            {
                obj.transform.SetParent(parent, false);
            }

            _createdObjects.Add(obj);
            return obj;
        }

        private static bool ContainsAgent(NavigationAgent2D target)
        {
            IReadOnlyList<NavigationAgent2D> active = NavigationAgent2D.ActiveAgents;
            for (int i = 0; i < active.Count; i++)
            {
                if (ReferenceEquals(active[i], target))
                {
                    return true;
                }
            }

            return false;
        }

        private static double GetPercentile(double[] sortedValues, double percentile)
        {
            int index = (int)Math.Ceiling(percentile * sortedValues.Length) - 1;
            int clampedIndex = Math.Max(0, Math.Min(sortedValues.Length - 1, index));
            return sortedValues[clampedIndex];
        }
    }
}
