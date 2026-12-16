// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: PlayMode integration tests for NavigationSettings2D, PathExecutionMode.Scheduled, and NavigationDebug2D.

using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Unity.Adapters;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.PlayMode
{
    /// <summary>
    /// End-to-end PlayMode tests validating <see cref="PathExecutionMode.Scheduled"/> budgeting in
    /// <see cref="NavigationWorld2D"/>, priority delivery and double-buffered <see cref="NavigationAgent2D.IsPathPending"/>,
    /// cancellation on <see cref="NavigationAgent2D.Stop"/> / <c>Destroy</c>, and <see cref="NavigationDebug2D"/>
    /// telemetry snapshots (see ADR-008 section 3.2).
    /// </summary>
    [TestFixture]
    public sealed class ScheduledPathfindingPlayModeTests
    {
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
        public IEnumerator NavigationWorld2D_ScheduledModeWithBudget_SpreadsBurstAcrossFramesAndRespectsPriority()
        {
            const int totalAgents = 40;
            const int budgetPerFrame = 8;

            NavigationSettings2D settings = CreateSettings(
                PathExecutionMode.Scheduled,
                maxRequestsPerFrame: budgetPerFrame,
                maxBudgetMs: 0f,
                initialCapacity: 64);

            NavigationWorld2D world = CreateBakedFloorWorld(width: 60f, settings, out NavigationAgentType2D agentType);

            var agents = new NavigationAgent2D[totalAgents];
            var completionFrames = new int[totalAgents];
            int completedCount = 0;

            for (int i = 0; i < totalAgents; i++)
            {
                int index = i;
                NavigationAgent2D agent = SpawnAgent("ScheduledAgent_" + i, world, agentType, new Vector2(-24f + (i * 0.25f), 0f));

                if (i < 10)
                {
                    agent.PathPriority = PathRequestPriority.Low;
                }
                else if (i < 30)
                {
                    agent.PathPriority = PathRequestPriority.Normal;
                }
                else
                {
                    agent.PathPriority = PathRequestPriority.High;
                }

                agent.PathCalculated += (_, status) =>
                {
                    if (status == PathStatus.Complete && completionFrames[index] == 0)
                    {
                        completionFrames[index] = Time.frameCount;
                        completedCount++;
                    }
                };

                agents[i] = agent;
            }

            yield return null;

            world.Warmup(agentType);

            // Assign destinations simultaneously in one frame -> all 40 queue into PathRequestScheduler.
            for (int i = 0; i < totalAgents; i++)
            {
                agents[i].SetDestination(new Vector2(24f, 0f));
            }

            // Wait 1 frame so every agent's Update enqueues its scheduled ticket (or processes first batch).
            yield return null;

            int framesElapsed = 1;
            int maxProcessedSingleFrame = world.SchedulerTelemetry.ProcessedInLastBatch;
            Assert.That(maxProcessedSingleFrame, Is.LessThanOrEqualTo(budgetPerFrame));

            while (completedCount < totalAgents && framesElapsed < 25)
            {
                yield return null;
                framesElapsed++;
                int processedThisFrame = world.SchedulerTelemetry.ProcessedInLastBatch;
                if (processedThisFrame > maxProcessedSingleFrame)
                {
                    maxProcessedSingleFrame = processedThisFrame;
                }
            }

            Assert.That(completedCount, Is.EqualTo(totalAgents), "All 40 scheduled agents must receive Complete paths without drops.");
            Assert.That(maxProcessedSingleFrame, Is.LessThanOrEqualTo(budgetPerFrame), "Per-frame budget limit must never be exceeded.");
            Assert.That(framesElapsed, Is.GreaterThanOrEqualTo(totalAgents / budgetPerFrame), "Burst must be spread across multiple frames.");
            Assert.That(world.SchedulerTelemetry.PendingCount, Is.EqualTo(0));

            int maxHighFrame = 0;
            int minLowFrame = int.MaxValue;
            for (int i = 0; i < totalAgents; i++)
            {
                Assert.That(agents[i].IsPathPending, Is.False);
                Assert.That(agents[i].PathStatus, Is.EqualTo(PathStatus.Complete));

                if (i >= 30 && completionFrames[i] > maxHighFrame)
                {
                    maxHighFrame = completionFrames[i];
                }

                if (i < 10 && completionFrames[i] < minLowFrame)
                {
                    minLowFrame = completionFrames[i];
                }
            }

            Assert.That(
                maxHighFrame,
                Is.LessThanOrEqualTo(minLowFrame),
                "High-priority agents must complete before Low-priority agents.");
        }

        [UnityTest]
        public IEnumerator NavigationAgent2D_StopAndDestroyWhilePending_CancelsScheduledTicketsSafely()
        {
            NavigationSettings2D settings = CreateSettings(
                PathExecutionMode.Scheduled,
                maxRequestsPerFrame: 1,
                maxBudgetMs: 0f,
                initialCapacity: 32);

            NavigationWorld2D world = CreateBakedFloorWorld(width: 40f, settings, out NavigationAgentType2D agentType);

            var agents = new NavigationAgent2D[8];
            for (int i = 0; i < agents.Length; i++)
            {
                agents[i] = SpawnAgent("CancelAgent_" + i, world, agentType, new Vector2(-12f + i, 0f));
                agents[i].PathPriority = i < 6 ? PathRequestPriority.High : PathRequestPriority.Low;
            }

            yield return null;

            world.Warmup(agentType);

            for (int i = 0; i < agents.Length; i++)
            {
                agents[i].SetDestination(new Vector2(12f, 0f));
            }

            // Let agents enqueue; with budget 1, Low-priority agents 6 and 7 remain pending.
            yield return null;

            Assert.That(agents[6].IsPathPending, Is.True, "Low-priority agent 6 must still be pending.");
            Assert.That(agents[7].IsPathPending, Is.True, "Low-priority agent 7 must still be pending.");

            long cancelledBefore = world.SchedulerTelemetry.CancelledCount;

            agents[6].Stop();
            Assert.That(agents[6].IsPathPending, Is.False, "Stop() must immediately cancel pending ticket.");

            GameObject destroyedObj = agents[7].gameObject;
            UnityEngine.Object.DestroyImmediate(destroyedObj);
            agents[7] = null;

            Assert.That(
                world.SchedulerTelemetry.CancelledCount,
                Is.GreaterThanOrEqualTo(cancelledBefore + 2L),
                "Stop() and Destroy() must both cancel their pending tickets in PathRequestScheduler.");

            // Drain remaining 6 High-priority agents cleanly with zero exceptions.
            for (int frame = 0; frame < 12; frame++)
            {
                yield return null;
            }

            Assert.That(world.SchedulerTelemetry.PendingCount, Is.EqualTo(0));
            for (int i = 0; i < 6; i++)
            {
                Assert.That(agents[i].PathStatus, Is.EqualTo(PathStatus.Complete));
            }
        }

        [UnityTest]
        public IEnumerator NavigationDebug2D_PlayModeTelemetrySnapshot_ReportsLiveMetricsAndVersion()
        {
            NavigationSettings2D settings = CreateSettings(
                PathExecutionMode.Scheduled,
                maxRequestsPerFrame: 16,
                maxBudgetMs: 1.5f,
                initialCapacity: 32);

            NavigationWorld2D world = CreateBakedFloorWorld(width: 30f, settings, out NavigationAgentType2D agentType);
            for (int i = 0; i < 3; i++)
            {
                NavigationAgent2D agent = SpawnAgent("TelemetryAgent_" + i, world, agentType, new Vector2(-8f + (i * 2f), 0f));
                agent.SetDestination(new Vector2(8f, 0f));
            }

            GameObject debugObj = CreateTracked("RuntimeTelemetryOverlay");
            NavigationDebug2D debug = debugObj.AddComponent<NavigationDebug2D>();
            debug.World = world;
            debug.ShowOverlay = false;

            yield return null;
            yield return null;

            debug.RefreshTelemetryTextNow();
            NavigationWorldTelemetrySnapshot snapshot = debug.LastSnapshot;

            Assert.That(snapshot.ExecutionMode, Is.EqualTo(PathExecutionMode.Scheduled));
            Assert.That(snapshot.ActiveAgents, Is.GreaterThanOrEqualTo(3));
            Assert.That(snapshot.Islands, Is.GreaterThanOrEqualTo(1));
            Assert.That(snapshot.EstimatedMemoryBytes, Is.GreaterThan(0L));
            Assert.That(debug.CachedOverlayText.Contains("0.1.0"), Is.True);
            Assert.That(debug.CachedOverlayText.Contains("Scheduled"), Is.True);
        }

        private NavigationSettings2D CreateSettings(
            PathExecutionMode mode,
            int maxRequestsPerFrame,
            float maxBudgetMs,
            int initialCapacity)
        {
            NavigationSettings2D settings = ScriptableObject.CreateInstance<NavigationSettings2D>();
            settings.ExecutionMode = mode;
            settings.MaxPathRequestsPerFrame = maxRequestsPerFrame;
            settings.MaxPathBudgetMillisecondsPerFrame = maxBudgetMs;
            settings.InitialSchedulerCapacity = initialCapacity;
            _createdObjects.Add(settings);
            return settings;
        }

        private NavigationWorld2D CreateBakedFloorWorld(
            float width,
            NavigationSettings2D settings,
            out NavigationAgentType2D agentType)
        {
            agentType = ScriptableObject.CreateInstance<NavigationAgentType2D>();
            agentType.ApplyPreset(AgentProfile.DefaultGroundWalker);
            _createdObjects.Add(agentType);

            GameObject surfaceRoot = CreateTracked("ScheduledSurface");
            NavigationSurface2D surface = surfaceRoot.AddComponent<NavigationSurface2D>();
            surface.SetAgentTypes(new[] { agentType });

            GameObject floor = CreateTracked("Floor", surfaceRoot.transform);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.AddComponent<BoxCollider2D>().size = new Vector2(width, 1f);

            NavigationBakeAsset2D bakeAsset = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
            _createdObjects.Add(bakeAsset);
            bakeAsset.SetBakedData(surface.BuildBakedData());
            surface.BakedAsset = bakeAsset;

            GameObject worldObj = CreateTracked("ScheduledWorld");
            NavigationWorld2D world = worldObj.AddComponent<NavigationWorld2D>();
            world.Settings = settings;
            world.SetSurfaces(new[] { surface });
            return world;
        }

        private NavigationAgent2D SpawnAgent(
            string name,
            NavigationWorld2D world,
            NavigationAgentType2D agentType,
            Vector2 startPosition)
        {
            GameObject obj = CreateTracked(name);
            obj.transform.position = new Vector3(startPosition.x, startPosition.y, 0f);

            KinematicSurfaceAdapter2D adapter = obj.AddComponent<KinematicSurfaceAdapter2D>();
            adapter.MoveSpeed = 6f;

            NavigationAgent2D agent = obj.AddComponent<NavigationAgent2D>();
            agent.World = world;
            agent.AgentType = agentType;
            return agent;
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
    }
}
