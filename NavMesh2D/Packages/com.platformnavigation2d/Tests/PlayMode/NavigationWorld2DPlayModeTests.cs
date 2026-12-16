// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Verifies NavigationWorld2D runtime sampling, path calculation, and zero-GC queries in PlayMode.

using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.PlayMode
{
    /// <summary>
    /// PlayMode tests validating <see cref="NavigationWorld2D"/> runtime lifecycle, baked graph
    /// queries (<see cref="NavigationWorld2D.TrySamplePosition"/> and
    /// <see cref="NavigationWorld2D.TryCalculatePath"/>), and 0 B steady-state GC allocations.
    /// </summary>
    [TestFixture]
    public sealed class NavigationWorld2DPlayModeTests
    {
        private const int WarmupIterations = 25;
        private const int MeasuredIterations = 200;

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
        public IEnumerator NavigationWorld2D_BakedSurfaceInPlayMode_SamplesAndCalculatesPathsWithZeroGc()
        {
            NavigationWorld2D world = CreateBakedTwoPlatformWorld(out NavigationSurface2D surface);
            AgentProfile profile = AgentProfile.DefaultGroundWalker;
            var pathBuffer = new NavigationPathBuffer2D(64);

            // Let Unity execute OnEnable/Start lifecycle across a real PlayMode frame.
            yield return null;

            Assert.That(surface.HasValidBake, Is.True);
            Assert.That(world.TryGetGraph(profile, out SurfaceGraph graph), Is.True);
            Assert.That(graph, Is.Not.Null);
            Assert.That(graph.NodeCount, Is.GreaterThan(0));

            world.Warmup(profile);

            // Sample point above left platform (top surface at y = 0, x in [-5, 5]).
            bool sampled = world.TrySamplePosition(new Vector2(-2f, 0.3f), profile, maxDistance: 2f, out SurfaceSample2D sample);
            Assert.That(sampled, Is.True);
            Assert.That(sample.IsValid, Is.True);
            Assert.That(sample.Position.y, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(Vector2.Distance(sample.OutwardNormal, Vector2.up), Is.LessThanOrEqualTo(1e-3f));

            // Complete path along left platform.
            bool foundComplete = world.TryCalculatePath(
                new Vector2(-4f, 0.1f),
                new Vector2(4f, 0.1f),
                profile,
                pathBuffer,
                allowPartialPath: false,
                maxProjectionDistance: 2f);

            Assert.That(foundComplete, Is.True);
            Assert.That(pathBuffer.IsComplete, Is.True);
            Assert.That(pathBuffer.WaypointCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(pathBuffer.TotalDistance, Is.EqualTo(8f).Within(0.1f));

            // Unreachable disconnected right platform at x in [20, 26]; allowPartialPath returns Partial.
            bool foundStrict = world.TryCalculatePath(
                new Vector2(-4f, 0.1f),
                new Vector2(23f, 0.1f),
                profile,
                pathBuffer,
                allowPartialPath: false,
                maxProjectionDistance: 2f);
            Assert.That(foundStrict, Is.False);
            Assert.That(pathBuffer.Status, Is.EqualTo(PathStatus.Unreachable));

            bool foundPartial = world.TryCalculatePath(
                new Vector2(-4f, 0.1f),
                new Vector2(23f, 0.1f),
                profile,
                pathBuffer,
                allowPartialPath: true,
                maxProjectionDistance: 2f);
            Assert.That(foundPartial, Is.True);
            Assert.That(pathBuffer.Status, Is.EqualTo(PathStatus.Partial));

            // Warmup & verify strictly 0 B GC allocations across repeated PlayMode queries.
            for (int i = 0; i < WarmupIterations; i++)
            {
                world.TrySamplePosition(new Vector2(-2f, 0.2f), profile, 2f, out _);
                world.TryCalculatePath(new Vector2(-4f, 0.1f), new Vector2(4f, 0.1f), profile, pathBuffer);
            }

            yield return null;

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < MeasuredIterations; i++)
            {
                world.TrySamplePosition(new Vector2(-2f, 0.2f), profile, 2f, out _);
                world.TryCalculatePath(new Vector2(-4f, 0.1f), new Vector2(4f, 0.1f), profile, pathBuffer);
            }

            long allocatedBytes = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - bytesBefore);
            Assert.That(allocatedBytes, Is.EqualTo(0L), "PlayMode steady-state queries must allocate 0 B GC.");
        }

        private NavigationWorld2D CreateBakedTwoPlatformWorld(out NavigationSurface2D surface)
        {
            GameObject surfaceRoot = CreateTrackedGameObject("PlayModeNavSurface");
            surface = surfaceRoot.AddComponent<NavigationSurface2D>();

            GameObject mainPlatform = CreateTrackedGameObject("MainPlatform", surfaceRoot.transform);
            mainPlatform.transform.position = new Vector3(0f, -0.5f, 0f);
            BoxCollider2D mainBox = mainPlatform.AddComponent<BoxCollider2D>();
            mainBox.size = new Vector2(10f, 1f);

            GameObject distantIsland = CreateTrackedGameObject("DistantIsland", surfaceRoot.transform);
            distantIsland.transform.position = new Vector3(23f, -0.5f, 0f);
            BoxCollider2D distantBox = distantIsland.AddComponent<BoxCollider2D>();
            distantBox.size = new Vector2(6f, 1f);

            NavigationBakeAsset2D bakeAsset = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
            _createdObjects.Add(bakeAsset);

            BakedSurfaceData bakedData = surface.BuildBakedData();
            bakeAsset.SetBakedData(bakedData);
            surface.BakedAsset = bakeAsset;

            GameObject worldObject = CreateTrackedGameObject("PlayModeNavWorld");
            NavigationWorld2D world = worldObject.AddComponent<NavigationWorld2D>();
            world.SetSurfaces(new[] { surface });
            return world;
        }

        private GameObject CreateTrackedGameObject(string name, Transform parent = null)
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
