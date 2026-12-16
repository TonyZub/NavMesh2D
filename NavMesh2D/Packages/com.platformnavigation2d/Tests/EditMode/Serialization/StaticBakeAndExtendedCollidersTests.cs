// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Verifies M1.2 colliders, C# 9.0 overloads, NavigationBakeAsset2D serialization, and IsBakeStale.

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Tests.EditMode.Geometry;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Tests.EditMode.Serialization
{
    /// <summary>
    /// EditMode tests verifying M1.2 contracts from ADR-004: C# 9.0 array overloads without CS0121,
    /// <see cref="EdgeCollider2D"/>, <see cref="CompositeCollider2D"/> deduplication,
    /// <see cref="PlatformEffector2D"/> one-way filtering, <see cref="NavigationBakeAsset2D"/>
    /// serialization, <see cref="BakeFormatVersion"/> validation, and <see cref="NavigationSurface2D.IsBakeStale"/>.
    /// </summary>
    [TestFixture]
    public sealed class StaticBakeAndExtendedCollidersTests
    {
        private const string Golden06ScenePath = "Assets/Scenes/Golden/Golden_06_CompositeTilemapAndOneWay.unity";
        private const string Golden06BakeAssetPath = "Assets/Scenes/Golden/Golden_06_BakeAsset.asset";
        private const float NormalTolerance = 1e-3f;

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
        public void CoreOverloads_DirectArrayArgumentsInCSharp9_CompileAndExecuteWithoutAmbiguity()
        {
            // ADR-004 section 3.3: passing T[] directly must resolve unambiguously without .AsSpan() casts.
            Vector2[] square =
            {
                new Vector2(0f, 0f),
                new Vector2(2f, 0f),
                new Vector2(2f, 2f),
                new Vector2(0f, 2f)
            };

            ContourInput2D[] contourInputs = { new ContourInput2D(sourceId: 1, vertices: square) };
            RawBoxSource2D[] boxSources = { new RawBoxSource2D(sourceId: 2, size: new Vector2(2f, 1f), offset: Vector2.zero, localToWorld: Matrix4x4.identity) };
            RawContourSource2D[] contourSources = { new RawContourSource2D(sourceId: 3, localVertices: square, offset: Vector2.zero, localToWorld: Matrix4x4.Translate(new Vector3(5f, 0f, 0f))) };
            RawEdgeSource2D[] edgeSources = { new RawEdgeSource2D(sourceId: 4, localPoints: new[] { new Vector2(-3f, 0f), new Vector2(-1f, 0f) }, offset: Vector2.zero, localToWorld: Matrix4x4.identity) };

            var normalizer = new ContourNormalizer();
            var extractor = new GeometryExtractor2D();
            var spans = new List<DirectedSurfaceSpan>();

            normalizer.Normalize(contourInputs, ContourNormalizationOptions.Default, spans);
            Assert.That(spans.Count, Is.EqualTo(4));

            extractor.Extract(boxSources, contourSources, GeometryExtractionFilter.Default, ContourNormalizationOptions.Default, spans);
            Assert.That(spans.Count, Is.EqualTo(8));

            extractor.Extract(boxSources, contourSources, edgeSources, GeometryExtractionFilter.Default, ContourNormalizationOptions.Default, spans);
            Assert.That(spans.Count, Is.EqualTo(10));
        }

        [Test]
        public void EdgeCollider2D_BothSidesOneWayAndEdgeRadius_FollowsAdr004Semantics()
        {
            GameObject root = CreateTrackedGameObject("EdgeTestRoot");
            NavigationSurface2D surface = root.AddComponent<NavigationSurface2D>();

            GameObject edgeObject = CreateTrackedGameObject("EdgePlatform", root.transform);
            EdgeCollider2D edge = edgeObject.AddComponent<EdgeCollider2D>();
            edge.points = new[] { new Vector2(-3f, 0f), new Vector2(3f, 0f) };
            edge.edgeRadius = 0.1f;

            var spans = new List<DirectedSurfaceSpan>();
            var diagnostics = new List<GeometryDiagnostic>();

            surface.ExtractSpans(spans, diagnostics);

            Assert.That(spans.Count, Is.EqualTo(2), "BothSides open edge must emit 2 opposite directed spans.");
            Assert.That((spans[0].Flags & SurfaceSpanFlags.IsOpenEdge) != 0, Is.True);
            Assert.That((spans[1].Flags & SurfaceSpanFlags.IsOpenEdge) != 0, Is.True);
            Assert.That(HasDiagnostic(diagnostics, GeometryDiagnosticCode.UnsupportedEdgeRadius), Is.True);

            // Adding PlatformEffector2D retains only the upward-facing one-way span.
            edge.edgeRadius = 0f;
            edge.usedByEffector = true;
            PlatformEffector2D effector = edgeObject.AddComponent<PlatformEffector2D>();
            effector.useOneWay = true;
            effector.surfaceArc = 160f;

            surface.ExtractSpans(spans, diagnostics);

            Assert.That(diagnostics.Count, Is.EqualTo(0));
            Assert.That(spans.Count, Is.EqualTo(1));
            Assert.That((spans[0].Flags & SurfaceSpanFlags.IsOpenEdge) != 0, Is.True);
            Assert.That((spans[0].Flags & SurfaceSpanFlags.IsOneWayPlatform) != 0, Is.True);
            Assert.That(Vector2.Distance(spans[0].OutwardNormal, Vector2.up), Is.LessThanOrEqualTo(NormalTolerance));
        }

        [Test]
        public void CompositeCollider2D_AbsorbedChildren_DoesNotDuplicateContoursAndCancelsInternalSeams()
        {
            GameObject root = CreateTrackedGameObject("CompositeRoot");
            NavigationSurface2D surface = root.AddComponent<NavigationSurface2D>();

            GameObject compositeHost = CreateTrackedGameObject("CompositeHost", root.transform);
            Rigidbody2D body = compositeHost.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Static;
            CompositeCollider2D composite = compositeHost.AddComponent<CompositeCollider2D>();
            composite.geometryType = CompositeCollider2D.GeometryType.Polygons;

            GameObject leftBoxObj = CreateTrackedGameObject("LeftHalf", compositeHost.transform);
            leftBoxObj.transform.localPosition = new Vector3(-1f, 0f, 0f);
            BoxCollider2D leftBox = leftBoxObj.AddComponent<BoxCollider2D>();
            leftBox.size = new Vector2(2f, 2f);
            leftBox.compositeOperation = Collider2D.CompositeOperation.Merge;

            GameObject rightBoxObj = CreateTrackedGameObject("RightHalf", compositeHost.transform);
            rightBoxObj.transform.localPosition = new Vector3(1f, 0f, 0f);
            BoxCollider2D rightBox = rightBoxObj.AddComponent<BoxCollider2D>();
            rightBox.size = new Vector2(2f, 2f);
            rightBox.compositeOperation = Collider2D.CompositeOperation.Merge;

            composite.GenerateGeometry();

            var spans = new List<DirectedSurfaceSpan>();
            var diagnostics = new List<GeometryDiagnostic>();
            surface.ExtractSpans(spans, diagnostics);

            Assert.That(diagnostics.Count, Is.EqualTo(0));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(spans);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(spans);

            // Two adjacent 2x2 boxes merged into one 4x2 rectangle must emit exactly 4 outer spans
            // (no duplicated child boxes and no internal shared seam at x = 0).
            Assert.That(spans.Count, Is.EqualTo(4), "Merged 2x2 + 2x2 composite must produce 4 outer spans without seam.");
            for (int i = 0; i < spans.Count; i++)
            {
                Assert.That(spans[i].ContourIndex, Is.EqualTo(0));
            }
        }

        [Test]
        public void NavigationBakeAsset2D_RoundTripSerializationStaleDetectionAndVersionValidation()
        {
            GameObject root = CreateTrackedGameObject("BakeRoot");
            NavigationSurface2D surface = root.AddComponent<NavigationSurface2D>();

            GameObject platformA = CreateTrackedGameObject("PlatformA", root.transform);
            platformA.transform.position = new Vector3(-3f, 0f, 0f);
            platformA.AddComponent<BoxCollider2D>().size = new Vector2(3f, 1f);

            GameObject platformB = CreateTrackedGameObject("PlatformB", root.transform);
            platformB.transform.position = new Vector3(3f, 0f, 0f);
            platformB.AddComponent<BoxCollider2D>().size = new Vector2(3f, 1f);

            NavigationBakeAsset2D bakeAsset = ScriptableObject.CreateInstance<NavigationBakeAsset2D>();
            _createdObjects.Add(bakeAsset);

            var diagnostics = new List<GeometryDiagnostic>();
            BakedSurfaceData bakedData = surface.BuildBakedData(diagnostics);
            Assert.That(diagnostics.Count, Is.EqualTo(0));
            Assert.That(BakeDataValidator.Validate(bakedData, verifyContentHash: true), Is.EqualTo(BakeValidationStatus.Valid));

            // Round-trip through Unity JsonUtility to verify [SerializeField] fidelity.
            string json = JsonUtility.ToJson(bakedData);
            BakedSurfaceData roundTripped = JsonUtility.FromJson<BakedSurfaceData>(json);
            Assert.That(BakeDataValidator.Validate(roundTripped, verifyContentHash: true), Is.EqualTo(BakeValidationStatus.Valid));
            Assert.That(roundTripped.Header.Equals(bakedData.Header), Is.True);
            Assert.That(roundTripped.SpanCount, Is.EqualTo(bakedData.SpanCount));

            bakeAsset.SetBakedData(roundTripped);
            surface.BakedAsset = bakeAsset;

            Assert.That(surface.HasValidBake, Is.True);
            Assert.That(surface.IsBakeStale, Is.False);

            // Reordering sibling GameObjects must NOT trigger IsBakeStale (order-independent hash).
            platformA.transform.SetAsLastSibling();
            Assert.That(surface.IsBakeStale, Is.False);

            // Moving a collider MUST trigger IsBakeStale.
            platformA.transform.position = new Vector3(-2.5f, 0f, 0f);
            Assert.That(surface.IsBakeStale, Is.True);

            // Moving it back restores exact match.
            platformA.transform.position = new Vector3(-3f, 0f, 0f);
            Assert.That(surface.IsBakeStale, Is.False);

            // Schema format version mismatch must be rejected cleanly without throwing.
            BakedSurfaceHeader oldHeader = ReplaceVersion(roundTripped.Header, BakeFormatVersion.MinSupported - 1);
            var tooOldData = new BakedSurfaceData(oldHeader, CopySerializedSpans(roundTripped), CopySources(roundTripped));
            Assert.That(BakeDataValidator.Validate(tooOldData), Is.EqualTo(BakeValidationStatus.UnsupportedVersionTooOld));

            BakedSurfaceHeader futureHeader = ReplaceVersion(roundTripped.Header, BakeFormatVersion.Current + 1);
            var tooNewData = new BakedSurfaceData(futureHeader, CopySerializedSpans(roundTripped), CopySources(roundTripped));
            Assert.That(BakeDataValidator.Validate(tooNewData), Is.EqualTo(BakeValidationStatus.UnsupportedVersionTooNew));

            // Corrupting content hash must report CorruptedData.
            BakedSurfaceHeader tamperedHeader = new BakedSurfaceHeader(
                roundTripped.Header.FormatVersion,
                roundTripped.Header.SourceInputHash,
                new BakeHash128(12345UL, 67890UL),
                roundTripped.Header.GravityDirection,
                roundTripped.Header.NormalizationOptions,
                roundTripped.Header.SourceCount,
                roundTripped.Header.ContourCount,
                roundTripped.Header.SpanCount,
                roundTripped.Header.DiagnosticCount,
                roundTripped.Header.WorldBounds);
            var corruptedData = new BakedSurfaceData(tamperedHeader, CopySerializedSpans(roundTripped), CopySources(roundTripped));
            Assert.That(BakeDataValidator.Validate(corruptedData, verifyContentHash: true), Is.EqualTo(BakeValidationStatus.CorruptedData));

            bakeAsset.SetBakedData(tooNewData);
            Assert.That(surface.HasValidBake, Is.False);
            Assert.That(surface.IsBakeStale, Is.True);
        }

        [Test]
        public void Golden06_CompositeTilemapAndOneWay_HasValidFourVariantBakeAndAllColliderKinds()
        {
            EditorSceneManager.OpenScene(Golden06ScenePath, OpenSceneMode.Single);

            NavigationSurface2D[] surfaces = UnityEngine.Object.FindObjectsByType<NavigationSurface2D>(FindObjectsSortMode.None);
            Assert.That(surfaces.Length, Is.GreaterThanOrEqualTo(1));

            NavigationSurface2D surface = surfaces[0];
            NavigationBakeAsset2D asset = AssetDatabase.LoadAssetAtPath<NavigationBakeAsset2D>(Golden06BakeAssetPath);
            Assert.That(asset, Is.Not.Null, "Golden_06_BakeAsset.asset must exist.");
            Assert.That(asset.Validate(verifyContentHash: true), Is.EqualTo(BakeValidationStatus.Valid));
            Assert.That(asset.Data.GraphVariants.Count, Is.EqualTo(4), "Golden_06_BakeAsset must store all 4 agent presets.");
            Assert.That(surface.HasValidBake, Is.True);
            Assert.That(surface.IsBakeStale, Is.False, "Golden_06 bake asset must be up to date with scene geometry.");

            var spans = new List<DirectedSurfaceSpan>();
            var diagnostics = new List<GeometryDiagnostic>();
            surface.ExtractSpans(spans, diagnostics);

            Assert.That(diagnostics.Count, Is.EqualTo(0));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(spans, surface.NormalizationOptions.MinEdgeLength, Golden06ScenePath);

            bool hasOpenEdge = false;
            bool hasOneWay = false;
            for (int i = 0; i < spans.Count; i++)
            {
                if ((spans[i].Flags & SurfaceSpanFlags.IsOpenEdge) != 0)
                {
                    hasOpenEdge = true;
                }

                if ((spans[i].Flags & SurfaceSpanFlags.IsOneWayPlatform) != 0)
                {
                    hasOneWay = true;
                }
            }

            Assert.That(hasOpenEdge, Is.True, "Golden_06 must contain EdgeCollider2D open spans.");
            Assert.That(hasOneWay, Is.True, "Golden_06 must contain PlatformEffector2D one-way spans.");
        }

        private GameObject CreateTrackedGameObject(string name, Transform parent = null)
        {
            var gameObject = new GameObject(name);
            if (parent != null)
            {
                gameObject.transform.SetParent(parent, false);
            }

            _createdObjects.Add(gameObject);
            return gameObject;
        }

        private static bool HasDiagnostic(List<GeometryDiagnostic> diagnostics, GeometryDiagnosticCode code)
        {
            for (int i = 0; i < diagnostics.Count; i++)
            {
                if (diagnostics[i].Code == code)
                {
                    return true;
                }
            }

            return false;
        }

        private static BakedSurfaceHeader ReplaceVersion(in BakedSurfaceHeader source, int version)
        {
            return new BakedSurfaceHeader(
                version,
                source.SourceInputHash,
                source.ContentHash,
                source.GravityDirection,
                source.NormalizationOptions,
                source.SourceCount,
                source.ContourCount,
                source.SpanCount,
                source.DiagnosticCount,
                source.WorldBounds);
        }

        private static SerializedSurfaceSpan[] CopySerializedSpans(BakedSurfaceData data)
        {
            SerializedSurfaceSpan[] copy = new SerializedSurfaceSpan[data.Spans.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = data.Spans[i];
            }

            return copy;
        }

        private static BakedSourceRecord[] CopySources(BakedSurfaceData data)
        {
            BakedSourceRecord[] copy = new BakedSourceRecord[data.Sources.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = data.Sources[i];
            }

            return copy;
        }
    }
}
