// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Validates NavigationModifier2D, Golden_07_TraversalLinksAndDrops, and Samples isolation.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Editor;
using PlatformNavigation2D.Tests.EditMode.Geometry;
using PlatformNavigation2D.Tests.EditMode.Graph;
using PlatformNavigation2D.Tests.EditMode.Search;
using PlatformNavigation2D.Unity;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.EditMode.Traversal
{
    /// <summary>
    /// EditMode tests verifying <see cref="NavigationModifier2D"/> area overrides and bake hashing,
    /// <c>Golden_07_TraversalLinksAndDrops.unity</c>, and strict UPM <c>Samples~</c> isolation
    /// for <c>#13 Interactive Example Showcase</c>.
    /// </summary>
    [TestFixture]
    public sealed class NavigationModifierAndShowcaseIsolationTests
    {
        private const string Golden07Path = "Assets/Scenes/Golden/Golden_07_TraversalLinksAndDrops.unity";
        private const string SamplesAssemblyName = "PlatformNavigation2D.Samples";
        private const string PackageJsonRelativePath = "Packages/com.platformnavigation2d/package.json";
        private const string ExportedSamplesRelativePath = "Packages/com.platformnavigation2d/Samples~/InteractiveShowcase";

        private string _initialScenePath;
        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _initialScenePath = EditorSceneManager.GetActiveScene().path;
        }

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

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            if (!string.IsNullOrEmpty(_initialScenePath))
            {
                EditorSceneManager.OpenScene(_initialScenePath, OpenSceneMode.Single);
            }
        }

        [Test]
        public void NavigationModifier2D_AreaOverrideAndIgnore_UpdatesPathCostAndBakeHash()
        {
            GameObject root = CreateTracked("ModifierRoot");
            NavigationSurface2D surface = root.AddComponent<NavigationSurface2D>();

            GameObject floorObj = CreateTracked("HazardPlatform", root.transform);
            floorObj.AddComponent<BoxCollider2D>().size = new Vector2(6f, 1f);
            NavigationModifier2D modifier = floorObj.AddComponent<NavigationModifier2D>();
            modifier.OverrideArea = true;
            modifier.AreaId = 2;

            GameObject ignoredObj = CreateTracked("IgnoredProp", root.transform);
            ignoredObj.transform.position = new Vector3(12f, 0f, 0f);
            ignoredObj.AddComponent<BoxCollider2D>().size = new Vector2(2f, 1f);
            NavigationModifier2D ignoreMod = ignoredObj.AddComponent<NavigationModifier2D>();
            ignoreMod.IgnoreFromNavigation = true;

            NavigationBakeAsset2D bakeAsset = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
            _createdObjects.Add(bakeAsset);
            bakeAsset.SetBakedData(surface.BuildBakedData());
            surface.BakedAsset = bakeAsset;

            Assert.That(surface.IsBakeStale, Is.False);

            var spans = new List<DirectedSurfaceSpan>();
            surface.ExtractSpans(spans);

            // Only the 4 spans from HazardPlatform exist (IgnoredProp is excluded), all carrying AreaId = 2.
            Assert.That(spans.Count, Is.EqualTo(4));
            for (int i = 0; i < spans.Count; i++)
            {
                Assert.That(spans[i].AreaId, Is.EqualTo(2));
            }

            // Area cost multiplier 4.0 on AreaId 2 quadruples A* path cost.
            AreaCostTable expensiveHazard = AreaCostTable.Default.WithAreaCost(2, 4f);
            AgentProfile profile = new AgentProfile(0.3f, 0.85f, areaCosts: expensiveHazard);
            SurfaceGraph graph = new SurfaceGraphBuilder().BuildFromList(spans, profile);

            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult();
            PathRequest request = new PathRequest(new Vector2(-2f, 0.5f), new Vector2(2f, 0.5f), profile, maxProjectionDistance: 1f);

            Assert.That(pathfinder.FindPath(graph, request, context, result), Is.EqualTo(PathStatus.Complete));
            Assert.That(result.TotalCost, Is.EqualTo(16f).Within(0.05f));

            // Changing modifier AreaId invalidates the bake hash (IsBakeStale == true).
            modifier.AreaId = 3;
            Assert.That(surface.IsBakeStale, Is.True);
        }

        [Test]
        public void Golden07_TraversalLinksAndDrops_ExtractsCleanlyAndMatchesDijkstraAcrossLinks()
        {
            EditorSceneManager.OpenScene(Golden07Path, OpenSceneMode.Single);

            NavigationSurface2D[] surfaces = UnityEngine.Object.FindObjectsByType<NavigationSurface2D>(FindObjectsSortMode.None);
            NavigationLink2D[] sceneLinks = UnityEngine.Object.FindObjectsByType<NavigationLink2D>(FindObjectsSortMode.None);
            Assert.That(surfaces.Length, Is.GreaterThanOrEqualTo(1));
            Assert.That(sceneLinks.Length, Is.GreaterThanOrEqualTo(4));

            NavigationSurface2D surface = surfaces[0];
            var spans = new List<DirectedSurfaceSpan>();
            var diagnostics = new List<GeometryDiagnostic>();
            surface.ExtractSpans(spans, diagnostics);

            Assert.That(diagnostics.Count, Is.EqualTo(0), "Golden_07 must extract with 0 diagnostics.");
            GeometryInvariantAssertions.AssertAllAdr002Invariants(spans, surface.NormalizationOptions.MinEdgeLength, Golden07Path);

            // Build graph for AgileJumper with all scene links and verify CSR invariants + Dijkstra optimality.
            var rawLinks = new List<RawOffMeshLink2D>(sceneLinks.Length);
            for (int i = 0; i < sceneLinks.Length; i++)
            {
                rawLinks.Add(sceneLinks[i].ToRawLink());
            }

            AgentProfile jumper = new AgentProfile(
                radius: 0.25f,
                height: 0.80f,
                maxGroundSlopeDegrees: 50f,
                traversalCapabilityMask: (uint)(TraversalCapabilities.Jump | TraversalCapabilities.Drop | TraversalCapabilities.Teleport));

            SurfaceGraph graph = new SurfaceGraphBuilder().BuildFromLists(spans, rawLinks, jumper, surface.EffectiveGravityDirection);
            SurfaceGraphInvariantAssertions.AssertCsrAndTopologyInvariants(graph, Golden07Path);
            Assert.That(graph.LinkCount, Is.EqualTo(sceneLinks.Length));

            // Verify every pair of link start/end anchors produces identical A* and Dijkstra optimal cost.
            var pathfinder = new SurfacePathfinder();
            var context = new PathQueryContext();
            var result = new NavigationPathResult();

            for (int i = 0; i < sceneLinks.Length; i++)
            {
                PathRequest forward = new PathRequest(sceneLinks[i].WorldStart, sceneLinks[i].WorldEnd, jumper, maxProjectionDistance: 2f);
                DijkstraOracle.Outcome oracle = DijkstraOracle.Solve(graph, forward);
                PathStatus status = pathfinder.FindPath(graph, forward, context, result);

                Assert.That(status, Is.EqualTo(oracle.Status), "Golden_07 link #" + i);
                if (status == PathStatus.Complete)
                {
                    Assert.That(result.TotalCost, Is.EqualTo(oracle.OptimalCost).Within(1e-3f), "Golden_07 link #" + i);
                }
            }
        }

        [Test]
        public void ShowcasePackageIsolation_LibraryHasZeroSampleReferencesAndUpmExportIsValid()
        {
            // Verify strict one-way dependency: Core, Unity, Editor never reference PlatformNavigation2D.Samples.
            AssertDoesNotReference(typeof(NavigationCoreInfo).Assembly, SamplesAssemblyName);
            AssertDoesNotReference(typeof(NavigationUnityInfo).Assembly, SamplesAssemblyName);
            AssertDoesNotReference(typeof(NavigationEditorInfo).Assembly, SamplesAssemblyName);

            // Verify Samples~/InteractiveShowcase export and package.json registration.
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string exportedDir = Path.Combine(projectRoot, ExportedSamplesRelativePath);
            string packageJsonPath = Path.Combine(projectRoot, PackageJsonRelativePath);

            Assert.That(Directory.Exists(exportedDir), Is.True, "Missing exported UPM folder: " + exportedDir);
            string exportedScenePath = Path.Combine(exportedDir, "Scenes", "InteractiveShowcase.unity");
            Assert.That(File.Exists(exportedScenePath), Is.True);
            Assert.That(File.Exists(packageJsonPath), Is.True);

            // Verify exported Samples~/InteractiveShowcase scene is synced with M4 dynamic elements.
            string exportedSceneContent = File.ReadAllText(exportedScenePath);
            Assert.That(
                exportedSceneContent.Contains("Door_LowerGate"),
                Is.True,
                "Exported Samples~/InteractiveShowcase scene must contain M4 Door_LowerGate.");
            Assert.That(
                exportedSceneContent.Contains("MovingPlatform_DynamicIsland"),
                Is.True,
                "Exported Samples~/InteractiveShowcase scene must contain M4 MovingPlatform_DynamicIsland.");

            string packageJson = File.ReadAllText(packageJsonPath);
            Assert.That(packageJson.Contains("\"samples\""), Is.True, "package.json must register samples.");
            Assert.That(packageJson.Contains("Samples~/InteractiveShowcase"), Is.True, "package.json must point to Samples~/InteractiveShowcase.");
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

        private static void AssertDoesNotReference(Assembly assembly, string forbiddenName)
        {
            AssemblyName[] references = assembly.GetReferencedAssemblies();
            for (int i = 0; i < references.Length; i++)
            {
                Assert.That(
                    string.Equals(references[i].Name, forbiddenName, StringComparison.Ordinal),
                    Is.False,
                    assembly.GetName().Name + " must never reference " + forbiddenName + ".");
            }
        }
    }
}
