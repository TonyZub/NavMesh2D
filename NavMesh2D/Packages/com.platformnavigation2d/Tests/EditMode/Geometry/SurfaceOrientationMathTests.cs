// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Verifies ADR-003 surface inclination angle math (0..180 deg) and orientation band classification.

using System;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Tests.EditMode.Geometry
{
    /// <summary>
    /// EditMode tests covering <see cref="SurfaceOrientationMath"/> reference angles,
    /// custom gravity directions, numerical edge cases, and <see cref="SurfaceBand"/> thresholds.
    /// </summary>
    [TestFixture]
    public sealed class SurfaceOrientationMathTests
    {
        private const float AngleToleranceDegrees = 1e-3f;

        [Test]
        public void ComputeSurfaceAngleDegrees_ReferenceAngles_Returns0_20_45_90_135_180Degrees()
        {
            Vector2 gravity = SurfaceOrientationMath.DefaultGravityDirection;
            float rad20 = 20f * Mathf.Deg2Rad;
            float rad45 = 45f * Mathf.Deg2Rad;
            float rad135 = 135f * Mathf.Deg2Rad;

            float floorAngle = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.up, gravity);
            float slope20Right = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(
                new Vector2(Mathf.Sin(rad20), Mathf.Cos(rad20)),
                gravity);
            float slope20Left = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(
                new Vector2(-Mathf.Sin(rad20), Mathf.Cos(rad20)),
                gravity);
            float slope45 = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(
                new Vector2(Mathf.Sin(rad45), Mathf.Cos(rad45)),
                gravity);
            float rightWallAngle = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.right, gravity);
            float leftWallAngle = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.left, gravity);
            float overhang135 = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(
                new Vector2(Mathf.Sin(rad135), Mathf.Cos(rad135)),
                gravity);
            float ceilingAngle = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.down, gravity);

            Assert.That(floorAngle, Is.EqualTo(0f).Within(AngleToleranceDegrees));
            Assert.That(slope20Right, Is.EqualTo(20f).Within(AngleToleranceDegrees));
            Assert.That(slope20Left, Is.EqualTo(20f).Within(AngleToleranceDegrees));
            Assert.That(slope45, Is.EqualTo(45f).Within(AngleToleranceDegrees));
            Assert.That(rightWallAngle, Is.EqualTo(90f).Within(AngleToleranceDegrees));
            Assert.That(leftWallAngle, Is.EqualTo(90f).Within(AngleToleranceDegrees));
            Assert.That(overhang135, Is.EqualTo(135f).Within(AngleToleranceDegrees));
            Assert.That(ceilingAngle, Is.EqualTo(180f).Within(AngleToleranceDegrees));
        }

        [Test]
        public void ComputeSurfaceAngleDegrees_CustomAndUnnormalizedGravity_ComputesRelativeAngles()
        {
            Vector2 invertedGravity = new Vector2(0f, 9.81f);
            Vector2 sidewaysGravity = new Vector2(15f, 0f);

            float downNormalInInvertedGravity =
                SurfaceOrientationMath.ComputeSurfaceAngleDegrees(new Vector2(0f, -5f), invertedGravity);
            float upNormalInInvertedGravity =
                SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.up, invertedGravity);
            float leftNormalInRightGravity =
                SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.left, sidewaysGravity);
            float upNormalInRightGravity =
                SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.up, sidewaysGravity);

            Assert.That(downNormalInInvertedGravity, Is.EqualTo(0f).Within(AngleToleranceDegrees));
            Assert.That(upNormalInInvertedGravity, Is.EqualTo(180f).Within(AngleToleranceDegrees));
            Assert.That(leftNormalInRightGravity, Is.EqualTo(0f).Within(AngleToleranceDegrees));
            Assert.That(upNormalInRightGravity, Is.EqualTo(90f).Within(AngleToleranceDegrees));
        }

        [Test]
        public void ComputeSurfaceAngleDegrees_ExtremeMagnitudesNearCollinearDot_NeverReturnsNaN()
        {
            Vector2 tinyNormal = new Vector2(0f, 1e-5f);
            Vector2 hugeNormal = new Vector2(0f, -1e5f);
            Vector2 nonUnitGravity = new Vector2(0f, -9.80665f);

            float angleZero = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(tinyNormal, nonUnitGravity);
            float angleInverted = SurfaceOrientationMath.ComputeSurfaceAngleDegrees(hugeNormal, nonUnitGravity);

            Assert.That(float.IsNaN(angleZero), Is.False);
            Assert.That(float.IsNaN(angleInverted), Is.False);
            Assert.That(angleZero, Is.InRange(0f, 180f));
            Assert.That(angleInverted, Is.InRange(0f, 180f));
            Assert.That(angleZero, Is.EqualTo(0f).Within(AngleToleranceDegrees));
            Assert.That(angleInverted, Is.EqualTo(180f).Within(AngleToleranceDegrees));
        }

        [Test]
        public void ComputeSurfaceAngleDegrees_ZeroOrNonFiniteVectors_ThrowsArgumentException()
        {
            Vector2 gravity = SurfaceOrientationMath.DefaultGravityDirection;

            Assert.Throws<ArgumentException>(() =>
                SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.zero, gravity));
            Assert.Throws<ArgumentException>(() =>
                SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.up, Vector2.zero));
            Assert.Throws<ArgumentException>(() =>
                SurfaceOrientationMath.ComputeSurfaceAngleDegrees(new Vector2(float.NaN, 1f), gravity));
            Assert.Throws<ArgumentException>(() =>
                SurfaceOrientationMath.ComputeSurfaceAngleDegrees(Vector2.up, new Vector2(0f, float.NegativeInfinity)));
        }

        [Test]
        public void ClassifySurfaceBand_DefaultAndCustomThresholds_ReturnsExpectedBands()
        {
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(0f), Is.EqualTo(SurfaceBand.Floor));
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(20f), Is.EqualTo(SurfaceBand.Floor));
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(45f), Is.EqualTo(SurfaceBand.Floor));
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(45.1f), Is.EqualTo(SurfaceBand.Wall));
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(90f), Is.EqualTo(SurfaceBand.Wall));
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(134.9f), Is.EqualTo(SurfaceBand.Wall));
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(135f), Is.EqualTo(SurfaceBand.Ceiling));
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(180f), Is.EqualTo(SurfaceBand.Ceiling));

            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(25f, 20f, 140f), Is.EqualTo(SurfaceBand.Wall));
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(20f, 20f, 140f), Is.EqualTo(SurfaceBand.Floor));
            Assert.That(SurfaceOrientationMath.ClassifySurfaceBand(140f, 20f, 140f), Is.EqualTo(SurfaceBand.Ceiling));
        }

        [Test]
        public void ClassifySurfaceBand_InvalidThresholdsOrNaN_ThrowsArgumentOutOfRangeException()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                SurfaceOrientationMath.ClassifySurfaceBand(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                SurfaceOrientationMath.ClassifySurfaceBand(45f, -1f, 135f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                SurfaceOrientationMath.ClassifySurfaceBand(45f, 120f, 100f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                SurfaceOrientationMath.ClassifySurfaceBand(45f, 45f, 181f));
        }
    }
}
