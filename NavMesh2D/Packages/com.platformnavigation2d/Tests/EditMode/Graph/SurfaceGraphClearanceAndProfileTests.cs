// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Verifies clearance filtering, agent profiles, step transitions, and A* routing on Golden_01..06.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Search;
using PlatformNavigation2D.Tests.EditMode.Search;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.EditMode.Graph
{
    /// <summary>
    /// EditMode integration tests verifying <see cref="SurfaceGraphBuilder"/> clearance rules,
    /// the four calibrated <see cref="NavigationAgentType2D"/> presets, and <see cref="SurfacePathfinder"/>
    /// routing across Golden Scenes <c>Golden_01..06</c> (see ADR-005).
    /// </summary>
    [TestFixture]
    public sealed class SurfaceGraphClearanceAndProfileTests
    {
        private const string GoldenFolder = "Assets/Scenes/Golden/";
        private const string Golden01Path = GoldenFolder + "Golden_01_SlopeRamp.unity";
        private const string Golden02Path = GoldenFolder + "Golden_02_ConcaveCave.unity";
        private const string Golden03Path = GoldenFolder + "Golden_03_CeilingLoop.unity";
        private const string Golden04Path = GoldenFolder + "Golden_04_NarrowPassage.unity";
        private const string Golden05Path = GoldenFolder + "Golden_05_DisconnectedPlatforms.unity";
        private const string Golden06Path = GoldenFolder + "Golden_06_CompositeTilemapAndOneWay.unity";

        private const string SettingsFolder = "Assets/Settings/Navigation/";
        private const string GroundWalkerAssetPath = SettingsFolder + "Agent_GroundWalker.asset";
        private const string AgileJumperAssetPath = SettingsFolder + "Agent_AgileJumper.asset";
        private const string HeavyBruteAssetPath = SettingsFolder + "Agent_HeavyBrute.asset";
        private const string WallCeilingCrawlerAssetPath = SettingsFolder + "Agent_WallCeilingCrawler.asset";

        private const float AngleToleranceDegrees = 1.0f;
        private const float OracleCostTolerance = 1e-3f;

        private string _initialScenePath;
        private SurfaceGraphBuilder _graphBuilder;
        private SurfacePathfinder _pathfinder;
        private PathQueryContext _queryContext;
        private NavigationPathResult _pathResult;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            _initialScenePath = EditorSceneManager.GetActiveScene().path;
        }

        [SetUp]
        public void SetUp()
        {
            _graphBuilder = new SurfaceGraphBuilder();
            _pathfinder = new SurfacePathfinder();
            _queryContext = new PathQueryContext();
            _pathResult = new NavigationPathResult();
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
        public void AgentPresetAssets_AllFourPresets_ExistAndMatchAdr005Calibration()
        {
            NavigationAgentType2D groundWalker = LoadRequiredPreset(GroundWalkerAssetPath);
            NavigationAgentType2D agileJumper = LoadRequiredPreset(AgileJumperAssetPath);
            NavigationAgentType2D heavyBrute = LoadRequiredPreset(HeavyBruteAssetPath);
            NavigationAgentType2D crawler = LoadRequiredPreset(WallCeilingCrawlerAssetPath);

            Assert.That(groundWalker.MaxGroundSlopeDegrees, Is.EqualTo(45f).Within(0.01f));
            Assert.That(groundWalker.Height, Is.LessThan(1.0f));
            Assert.That(groundWalker.OrientationMode, Is.EqualTo(AgentOrientationMode.GroundOnly));

            Assert.That(agileJumper.OrientationMode, Is.EqualTo(AgentOrientationMode.GroundOnly));
            Assert.That(agileJumper.MaxGroundSlopeDegrees, Is.EqualTo(50f).Within(0.01f));

            Assert.That(heavyBrute.MaxGroundSlopeDegrees, Is.EqualTo(30f).Within(0.01f));
            Assert.That(heavyBrute.Height, Is.GreaterThan(1.0f));
            Assert.That(heavyBrute.OrientationMode, Is.EqualTo(AgentOrientationMode.GroundOnly));

            Assert.That(crawler.OrientationMode, Is.EqualTo(AgentOrientationMode.FullSurfaceWrap));
            Assert.That(crawler.AttachmentMode, Is.EqualTo(SurfaceAttachmentMode.FullSurfaceAdhesion));
        }

        [Test]
        public void Golden01_SlopeRamp_Filters20_45_And90DegreesByAgentMaxGroundSlope()
        {
            List<DirectedSurfaceSpan> spans = ExtractPrimarySpans(Golden01Path, out Vector2 gravity);
            AgentProfile groundWalker = LoadRequiredPreset(GroundWalkerAssetPath).ToCoreProfile();
            AgentProfile heavyBrute = LoadRequiredPreset(HeavyBruteAssetPath).ToCoreProfile();

            SurfaceGraph walkerGraph = _graphBuilder.BuildFromList(spans, groundWalker, gravity);
            SurfaceGraph bruteGraph = _graphBuilder.BuildFromList(spans, heavyBrute, gravity);

            SurfaceGraphInvariantAssertions.AssertCsrAndTopologyInvariants(walkerGraph, "Golden01/GroundWalker");
            SurfaceGraphInvariantAssertions.AssertCsrAndTopologyInvariants(bruteGraph, "Golden01/HeavyBrute");

            // GroundWalker (MaxGroundSlope = 45 deg): allows 0, 20, 45; rejects 90 deg vertical walls.
            Assert.That(HasWalkableAngle(walkerGraph, 0f, AngleToleranceDegrees), Is.True);
            Assert.That(HasWalkableAngle(walkerGraph, 20f, AngleToleranceDegrees), Is.True);
            Assert.That(HasWalkableAngle(walkerGraph, 45f, AngleToleranceDegrees), Is.True);
            Assert.That(HasWalkableAngle(walkerGraph, 90f, AngleToleranceDegrees), Is.False);

            // HeavyBrute (MaxGroundSlope = 30 deg): allows 0 and 20; rejects 45 and 90.
            Assert.That(HasWalkableAngle(bruteGraph, 0f, AngleToleranceDegrees), Is.True);
            Assert.That(HasWalkableAngle(bruteGraph, 20f, AngleToleranceDegrees), Is.True);
            Assert.That(HasWalkableAngle(bruteGraph, 45f, AngleToleranceDegrees), Is.False);
            Assert.That(HasWalkableAngle(bruteGraph, 90f, AngleToleranceDegrees), Is.False);
        }

        [Test]
        public void Golden03_CeilingLoop_CrawlerReachesCeilingWhileGroundWalkerIsRestrictedToFloor()
        {
            List<DirectedSurfaceSpan> spans = ExtractPrimarySpans(Golden03Path, out Vector2 gravity);
            AgentProfile crawler = LoadRequiredPreset(WallCeilingCrawlerAssetPath).ToCoreProfile();
            AgentProfile groundWalker = LoadRequiredPreset(GroundWalkerAssetPath).ToCoreProfile();

            SurfaceGraph crawlerGraph = _graphBuilder.BuildFromList(spans, crawler, gravity);
            SurfaceGraph walkerGraph = _graphBuilder.BuildFromList(spans, groundWalker, gravity);

            SurfaceGraphInvariantAssertions.AssertCsrAndTopologyInvariants(crawlerGraph, "Golden03/Crawler");
            SurfaceGraphInvariantAssertions.AssertCsrAndTopologyInvariants(walkerGraph, "Golden03/GroundWalker");

            Assert.That(HasWalkableAngle(crawlerGraph, 0f, AngleToleranceDegrees), Is.True);
            Assert.That(HasWalkableAngle(crawlerGraph, 90f, AngleToleranceDegrees), Is.True);
            Assert.That(HasWalkableAngle(crawlerGraph, 180f, AngleToleranceDegrees), Is.True);

            Assert.That(HasWalkableAngle(walkerGraph, 0f, AngleToleranceDegrees), Is.True);
            Assert.That(HasWalkableAngle(walkerGraph, 90f, AngleToleranceDegrees), Is.False);
            Assert.That(HasWalkableAngle(walkerGraph, 180f, AngleToleranceDegrees), Is.False);

            // Find a connected floor->ceiling pair on the same contour in crawlerGraph and verify
            // crawler builds a Complete optimal path across walls (90 deg) onto the ceiling (180 deg).
            bool foundFloorCeilingPair = TryFindSameContourFloorAndCeilingPoints(
                crawlerGraph,
                out Vector2 floorPoint,
                out Vector2 ceilingPoint);

            Assert.That(foundFloorCeilingPair, Is.True, "Golden_03_CeilingLoop must contain a floor/ceiling contour loop.");

            PathRequest crawlerRequest = new PathRequest(floorPoint, ceilingPoint, crawler, maxProjectionDistance: 1.5f);
            DijkstraOracle.Outcome oracle = DijkstraOracle.Solve(crawlerGraph, crawlerRequest);
            PathStatus crawlerStatus = _pathfinder.FindPath(crawlerGraph, crawlerRequest, _queryContext, _pathResult);

            Assert.That(crawlerStatus, Is.EqualTo(PathStatus.Complete));
            Assert.That(_pathResult.TotalCost, Is.EqualTo(oracle.OptimalCost).Within(OracleCostTolerance));
            Assert.That(PathContainsWallOrCeilingWaypoint(_pathResult, gravity), Is.True);

            // GroundWalker cannot reach that ceiling point (no ceiling subspans exist in walkerGraph).
            PathRequest walkerRequest = new PathRequest(floorPoint, ceilingPoint, groundWalker, maxProjectionDistance: 0.4f);
            PathStatus walkerStatus = _pathfinder.FindPath(walkerGraph, walkerRequest, _queryContext, _pathResult);
            Assert.That(walkerStatus, Is.Not.EqualTo(PathStatus.Complete));
        }

        [Test]
        public void Golden04_NarrowPassage_GroundWalkerTraversesTunnelWhileHeavyBruteIsBlockedByClearance()
        {
            List<DirectedSurfaceSpan> spans = ExtractPrimarySpans(Golden04Path, out Vector2 gravity);
            AgentProfile groundWalker = LoadRequiredPreset(GroundWalkerAssetPath).ToCoreProfile();
            AgentProfile heavyBrute = LoadRequiredPreset(HeavyBruteAssetPath).ToCoreProfile();

            SurfaceGraph walkerGraph = _graphBuilder.BuildFromList(spans, groundWalker, gravity);
            SurfaceGraph bruteGraph = _graphBuilder.BuildFromList(spans, heavyBrute, gravity);

            SurfaceGraphInvariantAssertions.AssertCsrAndTopologyInvariants(walkerGraph, "Golden04/GroundWalker");
            SurfaceGraphInvariantAssertions.AssertCsrAndTopologyInvariants(bruteGraph, "Golden04/HeavyBrute");

            // Locate the longest horizontal floor span (LowerFloorPlatform) and query from its far-left
            // wide room section to its right section past the low 1.0-unit ceiling overhang.
            DirectedSurfaceSpan mainFloorSpan = FindLongestFloorSpan(spans, gravity);
            float minX = Mathf.Min(mainFloorSpan.Start.x, mainFloorSpan.End.x);
            float maxX = Mathf.Max(mainFloorSpan.Start.x, mainFloorSpan.End.x);
            float floorY = mainFloorSpan.Midpoint.y;

            // Left side (wide hall) and right exit beyond the narrow tunnel (still clear of the chimney wall).
            Vector2 leftWideRoom = new Vector2(minX + 1.5f, floorY);
            Vector2 rightPastTunnel = new Vector2(Mathf.Lerp(minX, maxX, 0.72f), floorY);

            // Ensure both points project onto the floor for GroundWalker; pick the rightmost walkable floor point
            // before RightChimneyWall if needed.
            if (!walkerGraph.TryFindNearestSurfacePoint(rightPastTunnel, 0.5f, groundWalker, out SurfacePoint rightHit))
            {
                rightPastTunnel = FindRightmostFloorPointOnSpan(walkerGraph, mainFloorSpan.Id);
            }
            else
            {
                rightPastTunnel = rightHit.Position;
            }

            PathRequest walkerRequest = new PathRequest(leftWideRoom, rightPastTunnel, groundWalker, maxProjectionDistance: 0.75f);
            DijkstraOracle.Outcome walkerOracle = DijkstraOracle.Solve(walkerGraph, walkerRequest);
            PathStatus walkerStatus = _pathfinder.FindPath(walkerGraph, walkerRequest, _queryContext, _pathResult);

            Assert.That(walkerStatus, Is.EqualTo(PathStatus.Complete), "GroundWalker (Height 0.85) must pass the 1.0 tunnel.");
            Assert.That(_pathResult.TotalCost, Is.EqualTo(walkerOracle.OptimalCost).Within(OracleCostTolerance));

            // HeavyBrute (Height 1.80) must NOT have a Complete path through the narrow 1.0 tunnel.
            PathRequest bruteRequest = new PathRequest(leftWideRoom, rightPastTunnel, heavyBrute, maxProjectionDistance: 0.75f);
            PathStatus bruteStatus = _pathfinder.FindPath(bruteGraph, bruteRequest, _queryContext, _pathResult);

            Assert.That(
                bruteStatus,
                Is.EqualTo(PathStatus.Unreachable).Or.EqualTo(PathStatus.InvalidGoal),
                "HeavyBrute (Height 1.80) must be blocked by clearance in the 1.0 narrow tunnel.");
        }

        [TestCase(Golden01Path)]
        [TestCase(Golden02Path)]
        [TestCase(Golden03Path)]
        [TestCase(Golden04Path)]
        [TestCase(Golden05Path)]
        [TestCase(Golden06Path)]
        public void GoldenScenes_AllFourProfiles_SatisfyCsrInvariantsAndSpatialGridAccuracy(string scenePath)
        {
            List<DirectedSurfaceSpan> spans = ExtractPrimarySpans(scenePath, out Vector2 gravity);
            AgentProfile[] profiles =
            {
                LoadRequiredPreset(GroundWalkerAssetPath).ToCoreProfile(),
                LoadRequiredPreset(AgileJumperAssetPath).ToCoreProfile(),
                LoadRequiredPreset(HeavyBruteAssetPath).ToCoreProfile(),
                LoadRequiredPreset(WallCeilingCrawlerAssetPath).ToCoreProfile()
            };

            for (int p = 0; p < profiles.Length; p++)
            {
                string context = scenePath + " / profile#" + p;
                SurfaceGraph graph = _graphBuilder.BuildFromList(spans, profiles[p], gravity);
                SurfaceGraphInvariantAssertions.AssertCsrAndTopologyInvariants(graph, context);
                SurfaceGraphInvariantAssertions.AssertSpatialIndexMatchesBruteForce(
                    graph,
                    seed: 20260600 + p,
                    queryCount: 20,
                    maxDistance: 5f,
                    context: context);
            }
        }

        [Test]
        public void SurfaceGraphBuilder_MaxStepHeight_ConnectsTraversableStepAndRejectsHighLedge()
        {
            // Two adjacent boxes: left top at y=0, right top at y=0.35 (step delta = 0.35).
            RawBoxSource2D[] boxes =
            {
                new RawBoxSource2D(1, new Vector2(4f, 1f), Vector2.zero, Matrix4x4.Translate(new Vector3(0f, -0.5f, 0f))),
                new RawBoxSource2D(2, new Vector2(4f, 1.35f), Vector2.zero, Matrix4x4.Translate(new Vector3(4.02f, -0.325f, 0f)))
            };

            var extractor = new GeometryExtractor2D();
            var spans = new List<DirectedSurfaceSpan>();
            extractor.Extract(
                boxes,
                Array.Empty<RawContourSource2D>(),
                GeometryExtractionFilter.Default,
                ContourNormalizationOptions.Default,
                spans);

            AgentProfile canStepProfile = new AgentProfile(radius: 0.30f, height: 0.85f, maxStepHeight: 0.40f);
            AgentProfile lowStepProfile = new AgentProfile(radius: 0.30f, height: 0.85f, maxStepHeight: 0.20f);

            SurfaceGraph stepGraph = _graphBuilder.BuildFromList(spans, canStepProfile);
            SurfaceGraph blockedGraph = _graphBuilder.BuildFromList(spans, lowStepProfile);

            PathRequest canStepRequest = new PathRequest(new Vector2(-1f, 0f), new Vector2(5f, 0.35f), canStepProfile, maxProjectionDistance: 1f);
            PathStatus canStepStatus = _pathfinder.FindPath(stepGraph, canStepRequest, _queryContext, _pathResult);
            Assert.That(canStepStatus, Is.EqualTo(PathStatus.Complete));

            PathRequest blockedRequest = new PathRequest(new Vector2(-1f, 0f), new Vector2(5f, 0.35f), lowStepProfile, maxProjectionDistance: 1f);
            PathStatus blockedStatus = _pathfinder.FindPath(blockedGraph, blockedRequest, _queryContext, _pathResult);
            Assert.That(blockedStatus, Is.EqualTo(PathStatus.Unreachable));
        }

        private static NavigationAgentType2D LoadRequiredPreset(string assetPath)
        {
            NavigationAgentType2D preset = AssetDatabase.LoadAssetAtPath<NavigationAgentType2D>(assetPath);
            Assert.That(preset, Is.Not.Null, "Missing required preset asset: " + assetPath);
            return preset;
        }

        private static List<DirectedSurfaceSpan> ExtractPrimarySpans(string scenePath, out Vector2 gravity)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            NavigationSurface2D[] surfaces = UnityEngine.Object.FindObjectsByType<NavigationSurface2D>(FindObjectsSortMode.None);
            Assert.That(surfaces.Length, Is.GreaterThanOrEqualTo(1), scenePath);

            NavigationSurface2D primary = surfaces[0];
            gravity = primary.EffectiveGravityDirection;

            var spans = new List<DirectedSurfaceSpan>();
            var diagnostics = new List<GeometryDiagnostic>();
            primary.ExtractSpans(spans, diagnostics);

            Assert.That(diagnostics.Count, Is.EqualTo(0), scenePath + ": expected 0 extraction diagnostics.");
            Assert.That(spans.Count, Is.GreaterThan(0), scenePath + ": expected non-empty spans.");
            return spans;
        }

        private static bool HasWalkableAngle(SurfaceGraph graph, float targetDegrees, float toleranceDegrees)
        {
            for (int i = 0; i < graph.SubspanCount; i++)
            {
                DirectedSurfaceSpan span = graph.GetSpan(graph.GetSubspan(i).SpanId);
                float angle = span.ComputeSurfaceAngleDegrees(graph.GravityDirection);
                if (Mathf.Abs(angle - targetDegrees) <= toleranceDegrees)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryFindSameContourFloorAndCeilingPoints(
            SurfaceGraph graph,
            out Vector2 floorPoint,
            out Vector2 ceilingPoint)
        {
            var floorByContour = new Dictionary<int, Vector2>();
            var ceilingByContour = new Dictionary<int, Vector2>();

            for (int i = 0; i < graph.SubspanCount; i++)
            {
                WalkableSubspan subspan = graph.GetSubspan(i);
                DirectedSurfaceSpan span = graph.GetSpan(subspan.SpanId);
                float angle = span.ComputeSurfaceAngleDegrees(graph.GravityDirection);
                Vector2 midpoint = span.EvaluatePoint((subspan.StartT + subspan.EndT) * 0.5f);

                if (angle <= 5f && !floorByContour.ContainsKey(span.ContourIndex))
                {
                    floorByContour.Add(span.ContourIndex, midpoint);
                }

                if (angle >= 175f && !ceilingByContour.ContainsKey(span.ContourIndex))
                {
                    ceilingByContour.Add(span.ContourIndex, midpoint);
                }
            }

            foreach (KeyValuePair<int, Vector2> pair in floorByContour)
            {
                if (ceilingByContour.TryGetValue(pair.Key, out Vector2 ceiling))
                {
                    floorPoint = pair.Value;
                    ceilingPoint = ceiling;
                    return true;
                }
            }

            floorPoint = Vector2.zero;
            ceilingPoint = Vector2.zero;
            return false;
        }

        private static bool PathContainsWallOrCeilingWaypoint(NavigationPathResult result, Vector2 gravity)
        {
            for (int i = 0; i < result.WaypointCount; i++)
            {
                float angle = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(
                    result.GetWaypoint(i).OutwardNormal,
                    gravity);
                if (angle >= 80f)
                {
                    return true;
                }
            }

            return false;
        }

        private static DirectedSurfaceSpan FindLongestFloorSpan(List<DirectedSurfaceSpan> spans, Vector2 gravity)
        {
            DirectedSurfaceSpan best = default;
            float bestLength = -1f;

            for (int i = 0; i < spans.Count; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                if (span.ComputeSurfaceAngleDegrees(gravity) <= 5f && span.Length > bestLength)
                {
                    best = span;
                    bestLength = span.Length;
                }
            }

            Assert.That(bestLength, Is.GreaterThan(0f), "Expected at least one horizontal floor span.");
            return best;
        }

        private static Vector2 FindRightmostFloorPointOnSpan(SurfaceGraph graph, int spanId)
        {
            Vector2 bestPoint = Vector2.zero;
            float bestX = float.NegativeInfinity;

            for (int i = 0; i < graph.SubspanCount; i++)
            {
                WalkableSubspan subspan = graph.GetSubspan(i);
                if (subspan.SpanId != spanId)
                {
                    continue;
                }

                DirectedSurfaceSpan span = graph.GetSpan(spanId);
                Vector2 candidate = span.EvaluatePoint((subspan.StartT + subspan.EndT) * 0.5f);
                if (candidate.x > bestX)
                {
                    bestX = candidate.x;
                    bestPoint = candidate;
                }
            }

            Assert.That(bestX, Is.GreaterThan(float.NegativeInfinity));
            return bestPoint;
        }
    }
}
