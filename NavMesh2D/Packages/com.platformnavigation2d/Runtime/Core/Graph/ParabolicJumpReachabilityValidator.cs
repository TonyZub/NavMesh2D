// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Conservative zero-GC ballistic parabolic jump validator against solid 2D surface spans.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Profiles;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Conservative zero-GC implementation of <see cref="IJumpReachabilityValidator"/> modeling
    /// constant-gravity parabolic motion (no air drag, single impulse takeoff) and sweeping the agent's
    /// body center along the arc against non-one-way blocking spans (see ADR-006 section 3.1.3).
    /// </summary>
    public sealed class ParabolicJumpReachabilityValidator : IJumpReachabilityValidator
    {
        private const float ClearanceSkin = 0.02f;

        /// <summary>
        /// Shared stateless instance of <see cref="ParabolicJumpReachabilityValidator"/>.
        /// </summary>
        public static readonly ParabolicJumpReachabilityValidator Shared = new ParabolicJumpReachabilityValidator();

        /// <inheritdoc />
        public JumpValidationResult ValidateJump(
            Vector2 start,
            Vector2 end,
            ReadOnlySpan<DirectedSurfaceSpan> blockingSpans,
            in AgentProfile profile,
            in JumpReachabilityParams parameters)
        {
            float dx = end.x - start.x;
            float dy = end.y - start.y;
            float g = parameters.GravityMagnitude;
            float maxVy = parameters.MaxJumpSpeed;

            // Maximum ballistic apex height above takeoff under constant downward gravity g.
            float maxJumpHeight = (maxVy * maxVy) / (2f * g);
            if (dy > maxJumpHeight + parameters.LandingTolerance)
            {
                return new JumpValidationResult(false, 0f, start, end);
            }

            float targetDy = Mathf.Min(dy, maxJumpHeight);
            float discriminant = (maxVy * maxVy) - (2f * g * targetDy);
            if (discriminant < 0f)
            {
                discriminant = 0f;
            }

            // Descending root gives maximum available airtime at max vertical impulse.
            float maxAirTime = (maxVy + Mathf.Sqrt(discriminant)) / g;
            float minHorizontalTime = Mathf.Abs(dx) / parameters.MaxHorizontalSpeed;

            if (minHorizontalTime > maxAirTime + 1e-4f)
            {
                return new JumpValidationResult(false, 0f, start, end);
            }

            float airTime = Mathf.Max(minHorizontalTime, Mathf.Sqrt(Mathf.Max(0.04f, (2f * Mathf.Max(0.25f, targetDy + 0.25f)) / g)));
            if (airTime > maxAirTime)
            {
                airTime = maxAirTime;
            }

            float vx = dx / airTime;
            float vy = (dy + (0.5f * g * airTime * airTime)) / airTime;
            if (vy > maxVy + 1e-3f)
            {
                vy = maxVy;
            }

            float apexTime = Mathf.Clamp(vy / g, 0f, airTime);
            Vector2 apexPoint = EvaluateArc(start, vx, vy, g, apexTime);

            float bodyHalfHeight = profile.Height * 0.5f;
            float sweepRadius = Mathf.Max(Mathf.Min(profile.Radius, bodyHalfHeight) - ClearanceSkin, 0.01f);
            float sweepRadiusSq = sweepRadius * sweepRadius;

            int samples = parameters.TrajectorySampleCount;
            Vector2 previousCenter = start + new Vector2(0f, bodyHalfHeight);

            for (int i = 1; i <= samples; i++)
            {
                float t = (airTime * i) / samples;
                Vector2 sampleFoot = EvaluateArc(start, vx, vy, g, t);
                Vector2 sampleCenter = sampleFoot + new Vector2(0f, bodyHalfHeight);

                // Skip takeoff and landing boundary touches where the agent contacts the start/end floor.
                if (i > 1 && i < samples
                    && IsSweepSegmentBlocked(previousCenter, sampleCenter, sweepRadiusSq, blockingSpans))
                {
                    return new JumpValidationResult(false, 0f, apexPoint, sampleFoot);
                }

                previousCenter = sampleCenter;
            }

            return new JumpValidationResult(true, airTime, apexPoint, Vector2.zero);
        }

        private static Vector2 EvaluateArc(Vector2 start, float vx, float vy, float g, float time)
        {
            return new Vector2(
                start.x + (vx * time),
                start.y + (vy * time) - (0.5f * g * time * time));
        }

        private static bool IsSweepSegmentBlocked(
            Vector2 segStart,
            Vector2 segEnd,
            float sweepRadiusSq,
            ReadOnlySpan<DirectedSurfaceSpan> spans)
        {
            for (int i = 0; i < spans.Length; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                if ((span.Flags & SurfaceSpanFlags.IsOneWayPlatform) != 0)
                {
                    continue;
                }

                float distSq = SegmentToSegmentDistanceSquared(segStart, segEnd, span.Start, span.End);
                if (distSq < sweepRadiusSq)
                {
                    return true;
                }
            }

            return false;
        }

        private static float SegmentToSegmentDistanceSquared(
            Vector2 a1,
            Vector2 a2,
            Vector2 b1,
            Vector2 b2)
        {
            if (SegmentsIntersect(a1, a2, b1, b2))
            {
                return 0f;
            }

            float d1 = DistancePointToSegmentSquared(a1, b1, b2);
            float d2 = DistancePointToSegmentSquared(a2, b1, b2);
            float d3 = DistancePointToSegmentSquared(b1, a1, a2);
            float d4 = DistancePointToSegmentSquared(b2, a1, a2);
            return Mathf.Min(Mathf.Min(d1, d2), Mathf.Min(d3, d4));
        }

        private static bool SegmentsIntersect(Vector2 a1, Vector2 a2, Vector2 b1, Vector2 b2)
        {
            float d1 = Cross(b2 - b1, a1 - b1);
            float d2 = Cross(b2 - b1, a2 - b1);
            float d3 = Cross(a2 - a1, b1 - a1);
            float d4 = Cross(a2 - a1, b2 - a1);

            bool straddlesB = (d1 > 1e-6f && d2 < -1e-6f) || (d1 < -1e-6f && d2 > 1e-6f);
            bool straddlesA = (d3 > 1e-6f && d4 < -1e-6f) || (d3 < -1e-6f && d4 > 1e-6f);
            return straddlesA && straddlesB;
        }

        private static float DistancePointToSegmentSquared(Vector2 point, Vector2 segStart, Vector2 segEnd)
        {
            Vector2 ab = segEnd - segStart;
            float lenSq = ab.sqrMagnitude;
            if (lenSq <= DirectedSurfaceSpan.MinLengthSquared)
            {
                return (point - segStart).sqrMagnitude;
            }

            float t = Mathf.Clamp01(Vector2.Dot(point - segStart, ab) / lenSq);
            Vector2 closest = new Vector2(segStart.x + (ab.x * t), segStart.y + (ab.y * t));
            return (point - closest).sqrMagnitude;
        }

        private static float Cross(Vector2 a, Vector2 b)
        {
            return (a.x * b.y) - (a.y * b.x);
        }
    }
}
