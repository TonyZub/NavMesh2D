// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Verifies Editor Scene View debug settings clamping and label distance culling logic.

using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Editor.Debug;

namespace PlatformNavigation2D.Tests.EditMode.Debug
{
    /// <summary>
    /// EditMode tests validating <see cref="SurfaceDebugSettings"/> bounds enforcement and
    /// <see cref="SurfaceSpanGizmoRenderer"/> distance culling helpers.
    /// </summary>
    [TestFixture]
    public sealed class SurfaceDebugGizmoTests
    {
        private const float DistanceTolerance = 1e-3f;

        private GameObject _cameraObject;
        private float _savedNormalLength;
        private float _savedMaxLabelDistance;
        private float _savedMaxFloorAngle;
        private float _savedMinCeilingAngle;

        [SetUp]
        public void SetUp()
        {
            _savedNormalLength = SurfaceDebugSettings.NormalLength;
            _savedMaxLabelDistance = SurfaceDebugSettings.MaxLabelDistance;
            _savedMaxFloorAngle = SurfaceDebugSettings.MaxFloorAngleDegrees;
            _savedMinCeilingAngle = SurfaceDebugSettings.MinCeilingAngleDegrees;
        }

        [TearDown]
        public void TearDown()
        {
            if (_cameraObject != null)
            {
                Object.DestroyImmediate(_cameraObject);
                _cameraObject = null;
            }

            SurfaceDebugSettings.NormalLength = _savedNormalLength;
            SurfaceDebugSettings.MaxLabelDistance = _savedMaxLabelDistance;
            SurfaceDebugSettings.MinCeilingAngleDegrees = 180f;
            SurfaceDebugSettings.MaxFloorAngleDegrees = _savedMaxFloorAngle;
            SurfaceDebugSettings.MinCeilingAngleDegrees = _savedMinCeilingAngle;
        }

        [Test]
        public void SurfaceDebugSettings_OutOfRangeAndNaNValues_ClampsSafely()
        {
            SurfaceDebugSettings.NormalLength = -10f;
            Assert.That(SurfaceDebugSettings.NormalLength, Is.EqualTo(SurfaceDebugSettings.MinNormalLength));

            SurfaceDebugSettings.NormalLength = 999f;
            Assert.That(SurfaceDebugSettings.NormalLength, Is.EqualTo(SurfaceDebugSettings.MaxNormalLength));

            SurfaceDebugSettings.NormalLength = float.NaN;
            Assert.That(SurfaceDebugSettings.NormalLength, Is.EqualTo(SurfaceDebugSettings.DefaultNormalLength));

            SurfaceDebugSettings.MaxLabelDistance = 0f;
            Assert.That(SurfaceDebugSettings.MaxLabelDistance, Is.EqualTo(SurfaceDebugSettings.MinLabelDistanceLimit));

            SurfaceDebugSettings.MaxLabelDistance = 5000f;
            Assert.That(SurfaceDebugSettings.MaxLabelDistance, Is.EqualTo(SurfaceDebugSettings.MaxLabelDistanceLimit));
        }

        [Test]
        public void SurfaceSpanGizmoRenderer_OrthographicCameraZoomAndOffset_AppliesDistanceCulling()
        {
            _cameraObject = new GameObject("TestOrthoCamera");
            _cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            Camera camera = _cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            camera.pixelRect = new Rect(0f, 0f, 1920f, 1080f);

            float closeDistance = SurfaceSpanGizmoRenderer.ComputeEffectiveViewDistance(
                camera,
                new Vector2(1f, 0f),
                planeZ: 0f);
            float farDistance = SurfaceSpanGizmoRenderer.ComputeEffectiveViewDistance(
                camera,
                new Vector2(40f, 0f),
                planeZ: 0f);

            bool shouldDrawClose = SurfaceSpanGizmoRenderer.ShouldDrawLabel(
                camera,
                new Vector2(-2f, 0f),
                new Vector2(2f, 0f),
                new Vector2(0f, 0.25f),
                planeZ: 0f,
                maxDistance: 25f);
            bool shouldDrawFar = SurfaceSpanGizmoRenderer.ShouldDrawLabel(
                camera,
                new Vector2(38f, 0f),
                new Vector2(42f, 0f),
                new Vector2(40f, 0.25f),
                planeZ: 0f,
                maxDistance: 25f);

            Assert.That(closeDistance, Is.EqualTo(10f).Within(DistanceTolerance));
            Assert.That(farDistance, Is.EqualTo(40f).Within(DistanceTolerance));
            Assert.That(shouldDrawClose, Is.True);
            Assert.That(shouldDrawFar, Is.False);
            Assert.That(
                SurfaceSpanGizmoRenderer.ShouldDrawLabel(null, Vector2.zero, Vector2.right, Vector2.zero, 0f, 25f),
                Is.False);
        }
    }
}
