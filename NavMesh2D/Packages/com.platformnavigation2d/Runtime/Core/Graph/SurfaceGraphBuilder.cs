// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Builds a deterministic CSR SurfaceGraph with clearance intervals, corners, steps, and spatial grid.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Serialization;

namespace PlatformNavigation2D.Core.Graph
{
    /// <summary>
    /// Deterministic pure-C# builder converting normalized <see cref="DirectedSurfaceSpan"/> records
    /// into a per-profile CSR <see cref="SurfaceGraph"/> with interval clearance, corner transitions,
    /// step links, and a <see cref="UniformGrid2D"/> spatial index (see ADR-005 section 3.2 and 3.3).
    /// </summary>
    public sealed class SurfaceGraphBuilder
    {
        /// <summary>
        /// Vertical skin offset along the outward normal preventing self-contact with the supporting floor.
        /// </summary>
        public const float ClearanceSkinEpsilon = 0.02f;

        /// <summary>
        /// Minimum world-space length required to emit a <see cref="WalkableSubspan"/>.
        /// </summary>
        public const float MinWalkableSubspanLength = 0.01f;

        /// <summary>
        /// Upper clamp in world units for <see cref="WalkableSubspan.MeasuredClearance"/> when unobstructed.
        /// </summary>
        public const float MaxMeasuredClearance = 100f;

        private const float CornerJoinEpsilon = 1e-3f;
        private const float AnchorNodeReuseEpsilon = 1e-3f;
        private const float DegenerateLinkDistanceSquared = 1e-6f;
        private const float EndpointTolerance = 1e-4f;
        private const float SolidProbeMaxOffset = 0.05f;
        private const float StepHorizontalMargin = 0.05f;
        private const float CollinearCrossEpsilon = 1e-4f;
        private const float SegmentIntersectEpsilon = 1e-6f;

        private static readonly Comparison<FloatInterval> IntervalComparison = CompareIntervals;
        private static readonly Comparison<GraphEdge> EdgeComparison = CompareEdges;
        private static readonly Comparison<IndexedRawLink> RawLinkComparison = CompareRawLinks;

        /// <summary>
        /// Builds a <see cref="SurfaceGraph"/> from span-backed geometry using default global gravity.
        /// </summary>
        /// <param name="spans">Normalized spans in canonical order.</param>
        /// <param name="profile">Agent profile governing inclination, clearance, attachment, and step height.</param>
        /// <returns>Constructed <see cref="SurfaceGraph"/>.</returns>
        public SurfaceGraph Build(ReadOnlySpan<DirectedSurfaceSpan> spans, in AgentProfile profile)
        {
            return Build(spans, profile, SurfaceOrientationMath.DefaultGravityDirection);
        }

        /// <summary>
        /// Builds a <see cref="SurfaceGraph"/> from span-backed geometry using an explicit gravity vector.
        /// </summary>
        /// <param name="spans">Normalized spans in canonical order.</param>
        /// <param name="profile">Agent profile governing inclination, clearance, attachment, and step height.</param>
        /// <param name="gravityDirection">Global gravity vector in world space (normalized internally).</param>
        /// <returns>Constructed <see cref="SurfaceGraph"/>.</returns>
        public SurfaceGraph Build(
            ReadOnlySpan<DirectedSurfaceSpan> spans,
            in AgentProfile profile,
            Vector2 gravityDirection)
        {
            return Build(spans, ReadOnlySpan<RawOffMeshLink2D>.Empty, profile, gravityDirection);
        }

        /// <summary>
        /// Builds a <see cref="SurfaceGraph"/> from span-backed geometry and off-mesh traversal links.
        /// </summary>
        /// <param name="spans">Normalized spans in canonical order.</param>
        /// <param name="links">Optional raw off-mesh traversal links to snap and inject into the CSR graph.</param>
        /// <param name="profile">Agent profile governing inclination, clearance, attachment, and step height.</param>
        /// <param name="gravityDirection">Global gravity vector in world space (normalized internally).</param>
        /// <param name="linkValidationResults">
        /// Optional output list cleared and filled with one <see cref="OffMeshLinkValidationCode"/> per input link.
        /// </param>
        /// <returns>Constructed <see cref="SurfaceGraph"/>.</returns>
        public SurfaceGraph Build(
            ReadOnlySpan<DirectedSurfaceSpan> spans,
            ReadOnlySpan<RawOffMeshLink2D> links,
            in AgentProfile profile,
            Vector2 gravityDirection,
            List<OffMeshLinkValidationCode> linkValidationResults = null)
        {
            DirectedSurfaceSpan[] spanCopy = spans.Length > 0
                ? spans.ToArray()
                : Array.Empty<DirectedSurfaceSpan>();

            RawOffMeshLink2D[] linkCopy = links.Length > 0
                ? links.ToArray()
                : Array.Empty<RawOffMeshLink2D>();

            return BuildInternal(spanCopy, linkCopy, profile, gravityDirection, linkValidationResults);
        }

        /// <summary>
        /// Builds a <see cref="SurfaceGraph"/> from a list of spans using default global gravity.
        /// </summary>
        /// <param name="spans">Optional list of normalized spans.</param>
        /// <param name="profile">Agent profile governing inclination, clearance, attachment, and step height.</param>
        /// <returns>Constructed <see cref="SurfaceGraph"/>.</returns>
        public SurfaceGraph BuildFromList(IReadOnlyList<DirectedSurfaceSpan> spans, in AgentProfile profile)
        {
            return BuildFromList(spans, profile, SurfaceOrientationMath.DefaultGravityDirection);
        }

        /// <summary>
        /// Builds a <see cref="SurfaceGraph"/> from a list of spans using an explicit gravity vector.
        /// </summary>
        /// <param name="spans">Optional list of normalized spans.</param>
        /// <param name="profile">Agent profile governing inclination, clearance, attachment, and step height.</param>
        /// <param name="gravityDirection">Global gravity vector in world space (normalized internally).</param>
        /// <returns>Constructed <see cref="SurfaceGraph"/>.</returns>
        public SurfaceGraph BuildFromList(
            IReadOnlyList<DirectedSurfaceSpan> spans,
            in AgentProfile profile,
            Vector2 gravityDirection)
        {
            return BuildFromLists(spans, links: null, profile, gravityDirection);
        }

        /// <summary>
        /// Builds a <see cref="SurfaceGraph"/> from list-backed spans and optional off-mesh traversal links.
        /// </summary>
        /// <param name="spans">Optional list of normalized spans.</param>
        /// <param name="links">Optional list of raw off-mesh traversal links.</param>
        /// <param name="profile">Agent profile governing inclination, clearance, attachment, and step height.</param>
        /// <param name="gravityDirection">Global gravity vector in world space (normalized internally).</param>
        /// <param name="linkValidationResults">
        /// Optional output list cleared and filled with one <see cref="OffMeshLinkValidationCode"/> per input link.
        /// </param>
        /// <returns>Constructed <see cref="SurfaceGraph"/>.</returns>
        public SurfaceGraph BuildFromLists(
            IReadOnlyList<DirectedSurfaceSpan> spans,
            IReadOnlyList<RawOffMeshLink2D> links,
            in AgentProfile profile,
            Vector2 gravityDirection,
            List<OffMeshLinkValidationCode> linkValidationResults = null)
        {
            DirectedSurfaceSpan[] spanCopy;
            if (spans == null || spans.Count == 0)
            {
                spanCopy = Array.Empty<DirectedSurfaceSpan>();
            }
            else
            {
                spanCopy = new DirectedSurfaceSpan[spans.Count];
                for (int i = 0; i < spans.Count; i++)
                {
                    spanCopy[i] = spans[i];
                }
            }

            RawOffMeshLink2D[] linkCopy;
            if (links == null || links.Count == 0)
            {
                linkCopy = Array.Empty<RawOffMeshLink2D>();
            }
            else
            {
                linkCopy = new RawOffMeshLink2D[links.Count];
                for (int i = 0; i < links.Count; i++)
                {
                    linkCopy[i] = links[i];
                }
            }

            return BuildInternal(spanCopy, linkCopy, profile, gravityDirection, linkValidationResults);
        }

        private static SurfaceGraph BuildInternal(
            DirectedSurfaceSpan[] spans,
            RawOffMeshLink2D[] rawLinks,
            in AgentProfile profile,
            Vector2 gravityDirection,
            List<OffMeshLinkValidationCode> linkValidationResults)
        {
            Vector2 unitGravity = NormalizeGravityOrDefault(gravityDirection);
            var profileHash = profile.ComputeBakeProfileHash();

            if (linkValidationResults != null)
            {
                linkValidationResults.Clear();
                for (int i = 0; i < rawLinks.Length; i++)
                {
                    linkValidationResults.Add(OffMeshLinkValidationCode.StartAnchorUnresolved);
                }
            }

            if (spans.Length == 0)
            {
                return new SurfaceGraph(
                    profileHash,
                    unitGravity,
                    Rect.zero,
                    hasNonMetricEdges: false,
                    spans,
                    Array.Empty<WalkableSubspan>(),
                    Array.Empty<SurfaceNode>(),
                    new int[] { 0 },
                    Array.Empty<GraphEdge>(),
                    UniformGrid2D.CreateEmpty(),
                    Array.Empty<OffMeshLink2D>());
            }

            var context = new BuildContext(spans, profile, unitGravity);
            ClassifySpans(context);
            BuildClosedSolidContours(context);
            BuildWalkableSubspans(context);
            ConnectContourCorners(context);
            ConnectSteps(context);

            WalkableSubspan[] subspans = context.Subspans.ToArray();
            float desiredCellSize = Mathf.Max(context.Profile.Height, context.Profile.Radius * 2f) * 2f;
            UniformGrid2D spatialIndex = UniformGrid2D.Build(context.Spans, subspans, desiredCellSize);

            InjectOffMeshLinks(context, subspans, spatialIndex, rawLinks, linkValidationResults);
            EmitSubspanWalkChains(context);
            return FinalizeGraph(context, subspans, spatialIndex, profileHash);
        }

        private static void ClassifySpans(BuildContext context)
        {
            DirectedSurfaceSpan[] spans = context.Spans;
            AgentProfile profile = context.Profile;

            for (int i = 0; i < spans.Length; i++)
            {
                DirectedSurfaceSpan span = spans[i];
                float angle = span.ComputeSurfaceAngleDegrees(context.UnitGravity);
                context.SpanAngles[i] = angle;
                context.IsSpanWalkable[i] = profile.CanStandOnSurfaceAngle(angle);
                context.IsSpanGround[i] = angle <= profile.MaxGroundSlopeDegrees + AgentProfile.AngleToleranceDegrees;

                // One-way platforms never block overhead clearance or movement from below (ADR-005).
                if ((span.Flags & SurfaceSpanFlags.IsOneWayPlatform) == 0)
                {
                    context.BlockingSpanIds.Add(i);
                }
            }
        }

        private static void BuildClosedSolidContours(BuildContext context)
        {
            DirectedSurfaceSpan[] spans = context.Spans;
            int index = 0;

            while (index < spans.Length)
            {
                int contourIndex = spans[index].ContourIndex;
                int start = index;
                while (index < spans.Length && spans[index].ContourIndex == contourIndex)
                {
                    index++;
                }

                int count = index - start;
                if (count < 3)
                {
                    continue;
                }

                SurfaceSpanFlags flags = spans[start].Flags;
                if ((flags & SurfaceSpanFlags.IsOpenEdge) != 0
                    || (flags & SurfaceSpanFlags.IsOneWayPlatform) != 0)
                {
                    continue;
                }

                if (Vector2.Distance(spans[index - 1].End, spans[start].Start) > CornerJoinEpsilon)
                {
                    continue;
                }

                Vector2[] vertices = new Vector2[count];
                Rect bounds = spans[start].Bounds;

                for (int i = 0; i < count; i++)
                {
                    DirectedSurfaceSpan span = spans[start + i];
                    vertices[i] = span.Start;
                    if (i > 0)
                    {
                        bounds = Encapsulate(bounds, span.Bounds);
                    }
                }

                context.ClosedSolidContours.Add(new SolidContourLoop(spans[start].SourceId, bounds, vertices));
            }
        }

        private static void BuildWalkableSubspans(BuildContext context)
        {
            DirectedSurfaceSpan[] spans = context.Spans;
            AgentProfile profile = context.Profile;
            float effectiveRadius = Mathf.Max(profile.Radius - ClearanceSkinEpsilon, 0f);
            float vMin = ClearanceSkinEpsilon;
            float vMax = Mathf.Max(ClearanceSkinEpsilon + 1e-4f, profile.Height - ClearanceSkinEpsilon);
            float solidProbeHeight = Mathf.Min(SolidProbeMaxOffset, profile.Height * 0.25f);

            var blockedIntervals = new List<FloatInterval>();
            var freeIntervals = new List<FloatInterval>();

            for (int spanIndex = 0; spanIndex < spans.Length; spanIndex++)
            {
                context.FirstSubspanOfSpan[spanIndex] = -1;
                context.LastSubspanOfSpan[spanIndex] = -1;

                if (!context.IsSpanWalkable[spanIndex])
                {
                    continue;
                }

                DirectedSurfaceSpan span = spans[spanIndex];
                CollectBlockedIntervals(context, spanIndex, effectiveRadius, vMin, vMax, blockedIntervals);
                SubtractBlockedIntervals(span.Length, blockedIntervals, freeIntervals);

                for (int k = 0; k < freeIntervals.Count; k++)
                {
                    FloatInterval interval = freeIntervals[k];
                    if (interval.End - interval.Start < MinWalkableSubspanLength)
                    {
                        continue;
                    }

                    Vector2 probePoint = span.Start
                        + (span.Tangent * ((interval.Start + interval.End) * 0.5f))
                        + (span.OutwardNormal * solidProbeHeight);

                    if (IsPointInsideOtherSolidSource(context, probePoint, span.SourceId))
                    {
                        continue;
                    }

                    float measuredClearance = MeasureIntervalClearance(
                        context,
                        spanIndex,
                        interval.Start - effectiveRadius,
                        interval.End + effectiveRadius);

                    EmitWalkableSubspan(context, spanIndex, interval, measuredClearance);
                }
            }
        }

        private static void CollectBlockedIntervals(
            BuildContext context,
            int spanIndex,
            float effectiveRadius,
            float vMin,
            float vMax,
            List<FloatInterval> blockedIntervals)
        {
            blockedIntervals.Clear();
            DirectedSurfaceSpan span = context.Spans[spanIndex];
            Vector2 origin = span.Start;
            Vector2 tangent = span.Tangent;
            Vector2 normal = span.OutwardNormal;
            float length = span.Length;
            Rect sweptBounds = ComputeSweptBounds(span, effectiveRadius, context.Profile.Height);

            List<int> blockers = context.BlockingSpanIds;
            for (int i = 0; i < blockers.Count; i++)
            {
                int blockerId = blockers[i];
                if (blockerId == spanIndex)
                {
                    continue;
                }

                DirectedSurfaceSpan obstacle = context.Spans[blockerId];
                if (!BoundsOverlap(sweptBounds, obstacle.Bounds))
                {
                    continue;
                }

                Vector2 relStart = obstacle.Start - origin;
                Vector2 relEnd = obstacle.End - origin;
                float u0 = Vector2.Dot(relStart, tangent);
                float v0 = Vector2.Dot(relStart, normal);
                float u1 = Vector2.Dot(relEnd, tangent);
                float v1 = Vector2.Dot(relEnd, normal);

                if (!TryClipSegmentToVerticalBand(u0, v0, u1, v1, vMin, vMax, out float uMin, out float uMax))
                {
                    continue;
                }

                float blockedStart = Mathf.Max(0f, uMin - effectiveRadius);
                float blockedEnd = Mathf.Min(length, uMax + effectiveRadius);
                if (blockedEnd > blockedStart)
                {
                    blockedIntervals.Add(new FloatInterval(blockedStart, blockedEnd));
                }
            }
        }

        private static void SubtractBlockedIntervals(
            float spanLength,
            List<FloatInterval> blockedIntervals,
            List<FloatInterval> freeIntervals)
        {
            freeIntervals.Clear();

            if (blockedIntervals.Count == 0)
            {
                freeIntervals.Add(new FloatInterval(0f, spanLength));
                return;
            }

            blockedIntervals.Sort(IntervalComparison);
            float cursor = 0f;

            for (int i = 0; i < blockedIntervals.Count; i++)
            {
                FloatInterval blocked = blockedIntervals[i];
                if (blocked.Start > cursor)
                {
                    freeIntervals.Add(new FloatInterval(cursor, blocked.Start));
                }

                if (blocked.End > cursor)
                {
                    cursor = blocked.End;
                }
            }

            if (cursor < spanLength)
            {
                freeIntervals.Add(new FloatInterval(cursor, spanLength));
            }
        }

        private static float MeasureIntervalClearance(
            BuildContext context,
            int spanIndex,
            float uMinQuery,
            float uMaxQuery)
        {
            DirectedSurfaceSpan span = context.Spans[spanIndex];
            Vector2 origin = span.Start;
            Vector2 tangent = span.Tangent;
            Vector2 normal = span.OutwardNormal;
            float minClearance = MaxMeasuredClearance;

            List<int> blockers = context.BlockingSpanIds;
            for (int i = 0; i < blockers.Count; i++)
            {
                int blockerId = blockers[i];
                if (blockerId == spanIndex)
                {
                    continue;
                }

                DirectedSurfaceSpan obstacle = context.Spans[blockerId];
                Vector2 relStart = obstacle.Start - origin;
                Vector2 relEnd = obstacle.End - origin;
                float u0 = Vector2.Dot(relStart, tangent);
                float v0 = Vector2.Dot(relStart, normal);
                float u1 = Vector2.Dot(relEnd, tangent);
                float v1 = Vector2.Dot(relEnd, normal);

                if (TryClipSegmentToHorizontalBand(u0, v0, u1, v1, uMinQuery, uMaxQuery, out float vLow, out float vHigh))
                {
                    if (vHigh <= ClearanceSkinEpsilon)
                    {
                        continue;
                    }

                    float candidateClearance = vLow > ClearanceSkinEpsilon ? vLow : ClearanceSkinEpsilon;
                    if (candidateClearance < minClearance)
                    {
                        minClearance = candidateClearance;
                    }
                }
            }

            return minClearance;
        }

        private static void EmitWalkableSubspan(
            BuildContext context,
            int spanIndex,
            in FloatInterval interval,
            float measuredClearance)
        {
            DirectedSurfaceSpan span = context.Spans[spanIndex];
            float startT = Mathf.Clamp01(interval.Start / span.Length);
            float endT = Mathf.Clamp01(interval.End / span.Length);

            int subspanId = context.Subspans.Count;
            int startNodeId = context.Nodes.Count;
            int endNodeId = startNodeId + 1;

            Vector2 startPosition = span.EvaluatePoint(startT);
            Vector2 endPosition = span.EvaluatePoint(endT);

            context.Nodes.Add(new SurfaceNode(
                startNodeId,
                span.Id,
                subspanId,
                startT,
                startPosition,
                span.OutwardNormal,
                span.AreaId));

            context.Nodes.Add(new SurfaceNode(
                endNodeId,
                span.Id,
                subspanId,
                endT,
                endPosition,
                span.OutwardNormal,
                span.AreaId));

            context.Subspans.Add(new WalkableSubspan(
                subspanId,
                span.Id,
                startT,
                endT,
                startNodeId,
                endNodeId,
                measuredClearance,
                span.AreaId,
                span.Flags));

            if (context.FirstSubspanOfSpan[spanIndex] < 0)
            {
                context.FirstSubspanOfSpan[spanIndex] = subspanId;
            }

            context.LastSubspanOfSpan[spanIndex] = subspanId;
            context.SubspanNodeChains.Add(new List<int>(2) { startNodeId, endNodeId });
        }

        private static void ConnectContourCorners(BuildContext context)
        {
            DirectedSurfaceSpan[] spans = context.Spans;
            int index = 0;

            while (index < spans.Length)
            {
                int contourIndex = spans[index].ContourIndex;
                int start = index;
                while (index < spans.Length && spans[index].ContourIndex == contourIndex)
                {
                    index++;
                }

                int count = index - start;
                if (count < 2)
                {
                    continue;
                }

                for (int i = 0; i < count; i++)
                {
                    int firstSpanIndex = start + i;
                    int secondSpanIndex = start + ((i + 1) % count);
                    if (firstSpanIndex == secondSpanIndex)
                    {
                        continue;
                    }

                    TryConnectAdjacentSpans(context, firstSpanIndex, secondSpanIndex);
                }
            }
        }

        private static void TryConnectAdjacentSpans(
            BuildContext context,
            int firstSpanIndex,
            int secondSpanIndex)
        {
            int firstSubspanId = context.LastSubspanOfSpan[firstSpanIndex];
            int secondSubspanId = context.FirstSubspanOfSpan[secondSpanIndex];
            if (firstSubspanId < 0 || secondSubspanId < 0)
            {
                return;
            }

            DirectedSurfaceSpan firstSpan = context.Spans[firstSpanIndex];
            DirectedSurfaceSpan secondSpan = context.Spans[secondSpanIndex];
            if (Vector2.Distance(firstSpan.End, secondSpan.Start) > CornerJoinEpsilon)
            {
                return;
            }

            if (!CanTransitionAcrossCorner(
                context.Profile,
                context.SpanAngles[firstSpanIndex],
                context.SpanAngles[secondSpanIndex]))
            {
                return;
            }

            WalkableSubspan sub1 = context.Subspans[firstSubspanId];
            WalkableSubspan sub2 = context.Subspans[secondSubspanId];
            SurfaceNode endNode = context.Nodes[sub1.EndNodeId];
            SurfaceNode startNode = context.Nodes[sub2.StartNodeId];

            Vector2 corner = firstSpan.End;
            float cross = Cross(firstSpan.Tangent, secondSpan.Tangent);

            if (cross >= -CollinearCrossEpsilon)
            {
                TryConnectConvexCorner(context, firstSpan, secondSpan, sub1, sub2, endNode, startNode, corner);
            }
            else
            {
                TryConnectConcaveCorner(context, firstSpan, secondSpan, endNode, startNode, corner, Mathf.Abs(cross));
            }
        }

        private static void TryConnectConvexCorner(
            BuildContext context,
            in DirectedSurfaceSpan firstSpan,
            in DirectedSurfaceSpan secondSpan,
            in WalkableSubspan sub1,
            in WalkableSubspan sub2,
            in SurfaceNode endNode,
            in SurfaceNode startNode,
            Vector2 corner)
        {
            if (sub1.EndT < 1f - EndpointTolerance || sub2.StartT > EndpointTolerance)
            {
                return;
            }

            Vector2 bisector = firstSpan.OutwardNormal + secondSpan.OutwardNormal;
            if (bisector.sqrMagnitude <= SurfaceOrientationMath.MinVectorLengthSquared)
            {
                bisector = firstSpan.Tangent;
            }
            else
            {
                bisector.Normalize();
            }

            float effectiveRadius = Mathf.Max(context.Profile.Radius - ClearanceSkinEpsilon, 0f);
            float probeHeight = Mathf.Max(ClearanceSkinEpsilon, context.Profile.Height - ClearanceSkinEpsilon);
            Vector2 cornerProbeStart = corner + (bisector * ClearanceSkinEpsilon);
            Vector2 cornerProbeEnd = corner + (bisector * probeHeight);

            if (IntersectsForeignBlocker(context, cornerProbeStart, cornerProbeEnd, firstSpan.Id, secondSpan.Id))
            {
                return;
            }

            Vector2 bodyCenter = corner + (bisector * effectiveRadius);
            if (IsNearForeignBlocker(context, bodyCenter, effectiveRadius, firstSpan.Id, secondSpan.Id))
            {
                return;
            }

            float distance = Vector2.Distance(endNode.Position, startNode.Position);
            AddBidirectionalEdge(
                context,
                endNode.Id,
                startNode.Id,
                DirectedSurfaceSpan.InvalidId,
                distance,
                TraversalKind.Walk,
                endNode.AreaId,
                startNode.AreaId);
        }

        private static void TryConnectConcaveCorner(
            BuildContext context,
            in DirectedSurfaceSpan firstSpan,
            in DirectedSurfaceSpan secondSpan,
            in SurfaceNode endNode,
            in SurfaceNode startNode,
            Vector2 corner,
            float sinTurnAngle)
        {
            float maxPivotDistance = context.Profile.Radius
                + (context.Profile.Height * sinTurnAngle)
                + ClearanceSkinEpsilon;

            if (Vector2.Distance(endNode.Position, corner) > maxPivotDistance + CornerJoinEpsilon
                || Vector2.Distance(startNode.Position, corner) > maxPivotDistance + CornerJoinEpsilon)
            {
                return;
            }

            Vector2 liftedP1 = endNode.Position + (firstSpan.OutwardNormal * ClearanceSkinEpsilon);
            Vector2 liftedP2 = startNode.Position + (secondSpan.OutwardNormal * ClearanceSkinEpsilon);
            if (IntersectsForeignBlocker(context, liftedP1, liftedP2, firstSpan.Id, secondSpan.Id))
            {
                return;
            }

            Vector2 liftedCorner1 = corner + (firstSpan.OutwardNormal * ClearanceSkinEpsilon);
            Vector2 liftedCorner2 = corner + (secondSpan.OutwardNormal * ClearanceSkinEpsilon);
            if (IntersectsForeignBlocker(context, liftedP1, liftedCorner1, firstSpan.Id, secondSpan.Id)
                || IntersectsForeignBlocker(context, liftedCorner2, liftedP2, firstSpan.Id, secondSpan.Id))
            {
                return;
            }

            float distance = Vector2.Distance(endNode.Position, startNode.Position);
            AddBidirectionalEdge(
                context,
                endNode.Id,
                startNode.Id,
                DirectedSurfaceSpan.InvalidId,
                distance,
                TraversalKind.Walk,
                endNode.AreaId,
                startNode.AreaId);
        }

        private static void ConnectSteps(BuildContext context)
        {
            float maxStepHeight = context.Profile.MaxStepHeight;
            if (maxStepHeight <= 0f || context.Nodes.Count < 2)
            {
                return;
            }

            Vector2 antiGravity = -context.UnitGravity;
            Vector2 horizontalAxis = new Vector2(-antiGravity.y, antiGravity.x);

            // Allow horizontal clearance up to Radius + margin so a lower floor trimmed by R_eff
            // against a vertical step riser connects cleanly to the step's top edge (ADR-005).
            float maxHorizontalGap = Mathf.Max(StepHorizontalMargin, context.Profile.Radius + StepHorizontalMargin);
            float bodyHeadOffset = Mathf.Max(ClearanceSkinEpsilon, context.Profile.Height - ClearanceSkinEpsilon);

            List<SurfaceNode> nodes = context.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                SurfaceNode lowerNode = nodes[i];
                if (!context.IsSpanGround[lowerNode.SpanId])
                {
                    continue;
                }

                for (int j = 0; j < nodes.Count; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }

                    SurfaceNode upperNode = nodes[j];
                    if (upperNode.SpanId == lowerNode.SpanId || !context.IsSpanGround[upperNode.SpanId])
                    {
                        continue;
                    }

                    Vector2 delta = upperNode.Position - lowerNode.Position;
                    float deltaHeight = Vector2.Dot(delta, antiGravity);
                    if (deltaHeight <= EndpointTolerance || deltaHeight > maxStepHeight + EndpointTolerance)
                    {
                        continue;
                    }

                    float absHorizontal = Mathf.Abs(Vector2.Dot(delta, horizontalAxis));
                    if (absHorizontal > maxHorizontalGap)
                    {
                        continue;
                    }

                    if (HasExistingEdge(context, lowerNode.Id, upperNode.Id))
                    {
                        continue;
                    }

                    if (!IsStepTrajectoryClear(context, lowerNode, upperNode, antiGravity, deltaHeight, bodyHeadOffset))
                    {
                        continue;
                    }

                    float distance = Vector2.Distance(lowerNode.Position, upperNode.Position);
                    AddBidirectionalEdge(
                        context,
                        lowerNode.Id,
                        upperNode.Id,
                        DirectedSurfaceSpan.InvalidId,
                        distance,
                        TraversalKind.Step,
                        lowerNode.AreaId,
                        upperNode.AreaId);
                }
            }
        }

        private static bool IsStepTrajectoryClear(
            BuildContext context,
            in SurfaceNode lowerNode,
            in SurfaceNode upperNode,
            Vector2 antiGravity,
            float deltaHeight,
            float bodyHeadOffset)
        {
            Vector2 startLifted = lowerNode.Position + (antiGravity * ClearanceSkinEpsilon);
            Vector2 stepApex = lowerNode.Position + (antiGravity * (deltaHeight + ClearanceSkinEpsilon));
            Vector2 upperLifted = upperNode.Position + (antiGravity * ClearanceSkinEpsilon);
            Vector2 upperHead = upperNode.Position + (antiGravity * bodyHeadOffset);

            if (IntersectsForeignBlocker(context, startLifted, stepApex, lowerNode.SpanId, upperNode.SpanId))
            {
                return false;
            }

            if (IntersectsForeignBlocker(context, stepApex, upperLifted, lowerNode.SpanId, upperNode.SpanId))
            {
                return false;
            }

            return !IntersectsForeignBlocker(context, upperLifted, upperHead, lowerNode.SpanId, upperNode.SpanId);
        }

        private static void InjectOffMeshLinks(
            BuildContext context,
            WalkableSubspan[] subspans,
            UniformGrid2D spatialIndex,
            RawOffMeshLink2D[] rawLinks,
            List<OffMeshLinkValidationCode> linkValidationResults)
        {
            if (rawLinks.Length == 0 || subspans.Length == 0)
            {
                return;
            }

            // Canonical geometric sorting guarantees deterministic LinkIds regardless of Unity
            // object hierarchy ordering or GetInstanceID() (see ADR-006 section 3.1.3).
            IndexedRawLink[] sortedLinks = new IndexedRawLink[rawLinks.Length];
            for (int i = 0; i < rawLinks.Length; i++)
            {
                sortedLinks[i] = new IndexedRawLink(rawLinks[i], i);
            }

            Array.Sort(sortedLinks, RawLinkComparison);

            for (int i = 0; i < sortedLinks.Length; i++)
            {
                RawOffMeshLink2D raw = sortedLinks[i].Link;
                int originalIndex = sortedLinks[i].OriginalIndex;
                OffMeshLinkValidationCode validation = TryInjectSingleLink(context, subspans, spatialIndex, raw);
                if (linkValidationResults != null)
                {
                    linkValidationResults[originalIndex] = validation;
                }
            }
        }

        private static OffMeshLinkValidationCode TryInjectSingleLink(
            BuildContext context,
            WalkableSubspan[] subspans,
            UniformGrid2D spatialIndex,
            in RawOffMeshLink2D raw)
        {
            if (!IsFinite(raw.StartPosition) || !IsFinite(raw.EndPosition)
                || !IsFinite(raw.MaxAnchorSnapDistance) || raw.MaxAnchorSnapDistance <= 0f
                || !IsFinite(raw.CostMultiplier) || !IsFinite(raw.ExplicitCost))
            {
                return OffMeshLinkValidationCode.InvalidCoordinates;
            }

            if ((raw.MaxAllowedAgentRadius > 0f && context.Profile.Radius > raw.MaxAllowedAgentRadius)
                || (raw.MaxAllowedAgentHeight > 0f && context.Profile.Height > raw.MaxAllowedAgentHeight))
            {
                return OffMeshLinkValidationCode.AgentExceedsSizeLimits;
            }

            if (!spatialIndex.TryFindNearestSurfacePoint(
                context.Spans,
                subspans,
                raw.StartPosition,
                raw.MaxAnchorSnapDistance,
                AgentProfile.AllAreasMask,
                out SurfacePoint startSurface))
            {
                return OffMeshLinkValidationCode.StartAnchorUnresolved;
            }

            if (!spatialIndex.TryFindNearestSurfacePoint(
                context.Spans,
                subspans,
                raw.EndPosition,
                raw.MaxAnchorSnapDistance,
                AgentProfile.AllAreasMask,
                out SurfacePoint endSurface))
            {
                return OffMeshLinkValidationCode.EndAnchorUnresolved;
            }

            float euclideanDistance = Vector2.Distance(startSurface.Position, endSurface.Position);
            if (raw.Kind != TraversalKind.Teleport
                && (startSurface.Position - endSurface.Position).sqrMagnitude <= DegenerateLinkDistanceSquared)
            {
                return OffMeshLinkValidationCode.DegenerateLink;
            }

            int startNodeId = ResolveOrInsertAnchorNode(context, startSurface);
            int endNodeId = ResolveOrInsertAnchorNode(context, endSurface);

            float baseDistance;
            float costMultiplier;
            bool isNonMetric;

            if (raw.ExplicitCost > 0f)
            {
                baseDistance = raw.ExplicitCost;
                costMultiplier = 1f;
                isNonMetric = raw.IsNonMetric
                    || raw.Kind == TraversalKind.Teleport
                    || raw.ExplicitCost < euclideanDistance;
            }
            else
            {
                baseDistance = euclideanDistance;
                costMultiplier = Mathf.Max(1f, raw.CostMultiplier);
                isNonMetric = raw.IsNonMetric || raw.Kind == TraversalKind.Teleport;
            }

            int linkId = context.Links.Count;
            context.Links.Add(new OffMeshLink2D(
                linkId,
                raw.SourceId,
                startNodeId,
                endNodeId,
                startSurface,
                endSurface,
                raw.Kind,
                raw.IsBidirectional,
                raw.AreaId,
                baseDistance,
                costMultiplier,
                isNonMetric,
                raw.IsEnabled,
                raw.RequiredCapabilityMask,
                raw.ExecutorId));

            // Edges stay statically enabled; runtime active state is controlled O(1) via SurfaceGraph._linkEnabledStates.
            context.Edges.Add(new GraphEdge(
                startNodeId,
                endNodeId,
                DirectedSurfaceSpan.InvalidId,
                baseDistance,
                costMultiplier,
                raw.Kind,
                raw.RequiredCapabilityMask,
                raw.AreaId,
                isOneWay: !raw.IsBidirectional,
                isEnabled: true,
                linkId: linkId));

            if (raw.IsBidirectional)
            {
                context.Edges.Add(new GraphEdge(
                    endNodeId,
                    startNodeId,
                    DirectedSurfaceSpan.InvalidId,
                    baseDistance,
                    costMultiplier,
                    raw.Kind,
                    raw.RequiredCapabilityMask,
                    raw.AreaId,
                    isOneWay: false,
                    isEnabled: true,
                    linkId: linkId));
            }

            return OffMeshLinkValidationCode.Valid;
        }

        private static int ResolveOrInsertAnchorNode(BuildContext context, in SurfacePoint anchorSurface)
        {
            List<int> chain = context.SubspanNodeChains[anchorSurface.SubspanId];
            for (int i = 0; i < chain.Count; i++)
            {
                int existingNodeId = chain[i];
                if (Vector2.Distance(context.Nodes[existingNodeId].Position, anchorSurface.Position)
                    <= AnchorNodeReuseEpsilon)
                {
                    return existingNodeId;
                }
            }

            int newNodeId = context.Nodes.Count;
            context.Nodes.Add(new SurfaceNode(
                newNodeId,
                anchorSurface.SpanId,
                anchorSurface.SubspanId,
                anchorSurface.ParametricT,
                anchorSurface.Position,
                anchorSurface.OutwardNormal,
                anchorSurface.AreaId));

            chain.Add(newNodeId);
            return newNodeId;
        }

        private static void EmitSubspanWalkChains(BuildContext context)
        {
            for (int subspanId = 0; subspanId < context.Subspans.Count; subspanId++)
            {
                WalkableSubspan subspan = context.Subspans[subspanId];
                List<int> chain = context.SubspanNodeChains[subspanId];
                SortNodeChainByParametricT(context.Nodes, chain);

                for (int i = 0; i < chain.Count - 1; i++)
                {
                    int nodeA = chain[i];
                    int nodeB = chain[i + 1];
                    float distance = Vector2.Distance(
                        context.Nodes[nodeA].Position,
                        context.Nodes[nodeB].Position);

                    AddBidirectionalEdge(
                        context,
                        nodeA,
                        nodeB,
                        subspan.SpanId,
                        distance,
                        TraversalKind.Walk,
                        subspan.AreaId,
                        subspan.AreaId);
                }
            }
        }

        private static void SortNodeChainByParametricT(List<SurfaceNode> nodes, List<int> chain)
        {
            for (int i = 1; i < chain.Count; i++)
            {
                int keyNodeId = chain[i];
                float keyT = nodes[keyNodeId].ParametricT;
                int j = i - 1;
                while (j >= 0 && nodes[chain[j]].ParametricT > keyT)
                {
                    chain[j + 1] = chain[j];
                    j--;
                }

                chain[j + 1] = keyNodeId;
            }
        }

        private static SurfaceGraph FinalizeGraph(
            BuildContext context,
            WalkableSubspan[] subspans,
            UniformGrid2D spatialIndex,
            BakeHash128 profileHash)
        {
            SurfaceNode[] nodes = context.Nodes.ToArray();

            context.Edges.Sort(EdgeComparison);
            List<GraphEdge> deduplicated = DeduplicateSortedEdges(context.Edges);

            int nodeCount = nodes.Length;
            int[] nodeEdgeOffsets = new int[nodeCount + 1];
            for (int i = 0; i < deduplicated.Count; i++)
            {
                nodeEdgeOffsets[deduplicated[i].FromNodeId + 1]++;
            }

            for (int n = 0; n < nodeCount; n++)
            {
                nodeEdgeOffsets[n + 1] += nodeEdgeOffsets[n];
            }

            GraphEdge[] edges = deduplicated.Count > 0 ? deduplicated.ToArray() : Array.Empty<GraphEdge>();
            OffMeshLink2D[] links = context.Links.Count > 0 ? context.Links.ToArray() : Array.Empty<OffMeshLink2D>();
            Rect worldBounds = subspans.Length > 0 ? spatialIndex.Bounds : Rect.zero;

            return new SurfaceGraph(
                profileHash,
                context.UnitGravity,
                worldBounds,
                hasNonMetricEdges: false,
                context.Spans,
                subspans,
                nodes,
                nodeEdgeOffsets,
                edges,
                spatialIndex,
                links);
        }

        private static List<GraphEdge> DeduplicateSortedEdges(List<GraphEdge> sortedEdges)
        {
            var result = new List<GraphEdge>(sortedEdges.Count);
            for (int i = 0; i < sortedEdges.Count; i++)
            {
                GraphEdge current = sortedEdges[i];
                if (result.Count > 0)
                {
                    GraphEdge previous = result[result.Count - 1];
                    if (previous.FromNodeId == current.FromNodeId
                        && previous.ToNodeId == current.ToNodeId
                        && previous.Kind == current.Kind
                        && previous.LinkId == current.LinkId)
                    {
                        continue;
                    }
                }

                result.Add(current);
            }

            return result;
        }

        private static void AddBidirectionalEdge(
            BuildContext context,
            int nodeA,
            int nodeB,
            int spanId,
            float baseDistance,
            TraversalKind kind,
            byte areaA,
            byte areaB)
        {
            float safeDistance = Mathf.Max(0f, baseDistance);
            context.Edges.Add(new GraphEdge(
                nodeA,
                nodeB,
                spanId,
                safeDistance,
                costMultiplier: 1f,
                kind,
                capabilityMask: 0U,
                areaB,
                isOneWay: false,
                isEnabled: true));

            context.Edges.Add(new GraphEdge(
                nodeB,
                nodeA,
                spanId,
                safeDistance,
                costMultiplier: 1f,
                kind,
                capabilityMask: 0U,
                areaA,
                isOneWay: false,
                isEnabled: true));

            context.ConnectedPairs.Add(PackNodePair(nodeA, nodeB));
            context.ConnectedPairs.Add(PackNodePair(nodeB, nodeA));
        }

        private static bool HasExistingEdge(BuildContext context, int nodeA, int nodeB)
        {
            return context.ConnectedPairs.Contains(PackNodePair(nodeA, nodeB));
        }

        private static ulong PackNodePair(int a, int b)
        {
            return ((ulong)(uint)a << 32) | (uint)b;
        }

        private static bool CanTransitionAcrossCorner(
            in AgentProfile profile,
            float angle1,
            float angle2)
        {
            switch (profile.AttachmentMode)
            {
                case SurfaceAttachmentMode.GravityBound:
                    float maxGround = profile.MaxGroundSlopeDegrees + AgentProfile.AngleToleranceDegrees;
                    return angle1 <= maxGround && angle2 <= maxGround;

                case SurfaceAttachmentMode.WallAdhesion:
                    float maxWall = profile.MaxWallAngleDegrees + AgentProfile.AngleToleranceDegrees;
                    return angle1 <= maxWall && angle2 <= maxWall;

                case SurfaceAttachmentMode.FullSurfaceAdhesion:
                    return true;

                default:
                    return false;
            }
        }

        private static bool IsPointInsideOtherSolidSource(
            BuildContext context,
            Vector2 point,
            int selfSourceId)
        {
            List<SolidContourLoop> loops = context.ClosedSolidContours;
            if (loops.Count == 0)
            {
                return false;
            }

            // Evaluate even-odd parity per foreign SourceId so platforms inside a concave cave
            // (inside both outer boundary and inner hole of another source) remain free space.
            for (int i = 0; i < loops.Count; i++)
            {
                int otherSourceId = loops[i].SourceId;
                if (otherSourceId == selfSourceId)
                {
                    continue;
                }

                if (AlreadyCheckedSource(loops, i, otherSourceId))
                {
                    continue;
                }

                int containCount = 0;
                for (int j = i; j < loops.Count; j++)
                {
                    SolidContourLoop loop = loops[j];
                    if (loop.SourceId != otherSourceId || !loop.Bounds.Contains(point))
                    {
                        continue;
                    }

                    if (ContourNormalizer.IsPointStrictlyInsidePolygon(point, loop.Vertices))
                    {
                        containCount++;
                    }
                }

                if ((containCount & 1) == 1)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool AlreadyCheckedSource(List<SolidContourLoop> loops, int currentIndex, int sourceId)
        {
            for (int k = 0; k < currentIndex; k++)
            {
                if (loops[k].SourceId == sourceId)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IntersectsForeignBlocker(
            BuildContext context,
            Vector2 segStart,
            Vector2 segEnd,
            int ignoreSpanId1,
            int ignoreSpanId2)
        {
            Rect segBounds = Rect.MinMaxRect(
                Mathf.Min(segStart.x, segEnd.x),
                Mathf.Min(segStart.y, segEnd.y),
                Mathf.Max(segStart.x, segEnd.x),
                Mathf.Max(segStart.y, segEnd.y));

            List<int> blockers = context.BlockingSpanIds;
            for (int i = 0; i < blockers.Count; i++)
            {
                int blockerId = blockers[i];
                if (blockerId == ignoreSpanId1 || blockerId == ignoreSpanId2)
                {
                    continue;
                }

                DirectedSurfaceSpan obstacle = context.Spans[blockerId];
                if (!BoundsOverlap(segBounds, obstacle.Bounds))
                {
                    continue;
                }

                if (SegmentsIntersect(segStart, segEnd, obstacle.Start, obstacle.End))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsNearForeignBlocker(
            BuildContext context,
            Vector2 center,
            float radius,
            int ignoreSpanId1,
            int ignoreSpanId2)
        {
            if (radius <= 0f)
            {
                return false;
            }

            float radiusSquared = radius * radius;
            Rect queryBounds = Rect.MinMaxRect(
                center.x - radius,
                center.y - radius,
                center.x + radius,
                center.y + radius);

            List<int> blockers = context.BlockingSpanIds;
            for (int i = 0; i < blockers.Count; i++)
            {
                int blockerId = blockers[i];
                if (blockerId == ignoreSpanId1 || blockerId == ignoreSpanId2)
                {
                    continue;
                }

                DirectedSurfaceSpan obstacle = context.Spans[blockerId];
                if (!BoundsOverlap(queryBounds, obstacle.Bounds))
                {
                    continue;
                }

                if (DistancePointToSegmentSquared(center, obstacle.Start, obstacle.End) < radiusSquared)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryClipSegmentToVerticalBand(
            float u0,
            float v0,
            float u1,
            float v1,
            float vMin,
            float vMax,
            out float uMin,
            out float uMax)
        {
            float dv = v1 - v0;
            float tEnter = 0f;
            float tExit = 1f;

            if (Mathf.Abs(dv) <= 1e-7f)
            {
                if (v0 < vMin || v0 > vMax)
                {
                    uMin = 0f;
                    uMax = 0f;
                    return false;
                }
            }
            else
            {
                float tLow = (vMin - v0) / dv;
                float tHigh = (vMax - v0) / dv;
                if (tLow > tHigh)
                {
                    float swap = tLow;
                    tLow = tHigh;
                    tHigh = swap;
                }

                tEnter = Mathf.Max(tEnter, tLow);
                tExit = Mathf.Min(tExit, tHigh);
                if (tEnter > tExit)
                {
                    uMin = 0f;
                    uMax = 0f;
                    return false;
                }
            }

            float clippedU0 = u0 + ((u1 - u0) * tEnter);
            float clippedU1 = u0 + ((u1 - u0) * tExit);
            uMin = Mathf.Min(clippedU0, clippedU1);
            uMax = Mathf.Max(clippedU0, clippedU1);
            return true;
        }

        private static bool TryClipSegmentToHorizontalBand(
            float u0,
            float v0,
            float u1,
            float v1,
            float uMin,
            float uMax,
            out float vLow,
            out float vHigh)
        {
            float du = u1 - u0;
            float tEnter = 0f;
            float tExit = 1f;

            if (Mathf.Abs(du) <= 1e-7f)
            {
                if (u0 < uMin || u0 > uMax)
                {
                    vLow = 0f;
                    vHigh = 0f;
                    return false;
                }
            }
            else
            {
                float tLow = (uMin - u0) / du;
                float tHigh = (uMax - u0) / du;
                if (tLow > tHigh)
                {
                    float swap = tLow;
                    tLow = tHigh;
                    tHigh = swap;
                }

                tEnter = Mathf.Max(tEnter, tLow);
                tExit = Mathf.Min(tExit, tHigh);
                if (tEnter > tExit)
                {
                    vLow = 0f;
                    vHigh = 0f;
                    return false;
                }
            }

            float clippedV0 = v0 + ((v1 - v0) * tEnter);
            float clippedV1 = v0 + ((v1 - v0) * tExit);
            vLow = Mathf.Min(clippedV0, clippedV1);
            vHigh = Mathf.Max(clippedV0, clippedV1);
            return true;
        }

        private static Rect ComputeSweptBounds(in DirectedSurfaceSpan span, float effectiveRadius, float height)
        {
            Vector2 tOffset = span.Tangent * effectiveRadius;
            Vector2 nOffset = span.OutwardNormal * height;

            Vector2 p0 = span.Start - tOffset;
            Vector2 p1 = span.End + tOffset;
            Vector2 p2 = p0 + nOffset;
            Vector2 p3 = p1 + nOffset;

            float minX = Mathf.Min(Mathf.Min(p0.x, p1.x), Mathf.Min(p2.x, p3.x));
            float minY = Mathf.Min(Mathf.Min(p0.y, p1.y), Mathf.Min(p2.y, p3.y));
            float maxX = Mathf.Max(Mathf.Max(p0.x, p1.x), Mathf.Max(p2.x, p3.x));
            float maxY = Mathf.Max(Mathf.Max(p0.y, p1.y), Mathf.Max(p2.y, p3.y));
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        private static bool BoundsOverlap(Rect a, Rect b)
        {
            return a.xMax >= b.xMin - 1e-5f
                && a.xMin <= b.xMax + 1e-5f
                && a.yMax >= b.yMin - 1e-5f
                && a.yMin <= b.yMax + 1e-5f;
        }

        private static Rect Encapsulate(Rect a, Rect b)
        {
            return Rect.MinMaxRect(
                Mathf.Min(a.xMin, b.xMin),
                Mathf.Min(a.yMin, b.yMin),
                Mathf.Max(a.xMax, b.xMax),
                Mathf.Max(a.yMax, b.yMax));
        }

        private static bool SegmentsIntersect(Vector2 a1, Vector2 a2, Vector2 b1, Vector2 b2)
        {
            float d1 = Cross(b2 - b1, a1 - b1);
            float d2 = Cross(b2 - b1, a2 - b1);
            float d3 = Cross(a2 - a1, b1 - a1);
            float d4 = Cross(a2 - a1, b2 - a1);

            bool straddlesB = (d1 > SegmentIntersectEpsilon && d2 < -SegmentIntersectEpsilon)
                || (d1 < -SegmentIntersectEpsilon && d2 > SegmentIntersectEpsilon);
            bool straddlesA = (d3 > SegmentIntersectEpsilon && d4 < -SegmentIntersectEpsilon)
                || (d3 < -SegmentIntersectEpsilon && d4 > SegmentIntersectEpsilon);

            if (straddlesA && straddlesB)
            {
                return true;
            }

            float epsSq = SegmentIntersectEpsilon * SegmentIntersectEpsilon;
            return DistancePointToSegmentSquared(a1, b1, b2) <= epsSq
                || DistancePointToSegmentSquared(a2, b1, b2) <= epsSq
                || DistancePointToSegmentSquared(b1, a1, a2) <= epsSq
                || DistancePointToSegmentSquared(b2, a1, a2) <= epsSq;
        }

        private static float DistancePointToSegmentSquared(Vector2 point, Vector2 segStart, Vector2 segEnd)
        {
            Vector2 ab = segEnd - segStart;
            float lengthSquared = ab.sqrMagnitude;
            if (lengthSquared <= DirectedSurfaceSpan.MinLengthSquared)
            {
                return (point - segStart).sqrMagnitude;
            }

            float t = Mathf.Clamp01(Vector2.Dot(point - segStart, ab) / lengthSquared);
            Vector2 closest = new Vector2(segStart.x + (ab.x * t), segStart.y + (ab.y * t));
            return (point - closest).sqrMagnitude;
        }

        private static float Cross(Vector2 a, Vector2 b)
        {
            return (a.x * b.y) - (a.y * b.x);
        }

        private static Vector2 NormalizeGravityOrDefault(Vector2 gravityDirection)
        {
            if (float.IsNaN(gravityDirection.x) || float.IsInfinity(gravityDirection.x)
                || float.IsNaN(gravityDirection.y) || float.IsInfinity(gravityDirection.y))
            {
                return SurfaceOrientationMath.DefaultGravityDirection;
            }

            float lengthSquared = gravityDirection.sqrMagnitude;
            if (lengthSquared <= SurfaceOrientationMath.MinVectorLengthSquared)
            {
                return SurfaceOrientationMath.DefaultGravityDirection;
            }

            float inverseLength = 1f / Mathf.Sqrt(lengthSquared);
            float x = gravityDirection.x * inverseLength;
            float y = gravityDirection.y * inverseLength;
            return new Vector2(x == 0f ? 0f : x, y == 0f ? 0f : y);
        }

        private static int CompareIntervals(FloatInterval a, FloatInterval b)
        {
            int cmp = a.Start.CompareTo(b.Start);
            return cmp != 0 ? cmp : a.End.CompareTo(b.End);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector2 value)
        {
            return IsFinite(value.x) && IsFinite(value.y);
        }

        private static int CompareEdges(GraphEdge a, GraphEdge b)
        {
            int cmp = a.FromNodeId.CompareTo(b.FromNodeId);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.ToNodeId.CompareTo(b.ToNodeId);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = ((byte)a.Kind).CompareTo((byte)b.Kind);
            if (cmp != 0)
            {
                return cmp;
            }

            cmp = a.LinkId.CompareTo(b.LinkId);
            if (cmp != 0)
            {
                return cmp;
            }

            return a.BaseDistance.CompareTo(b.BaseDistance);
        }

        private static int CompareRawLinks(IndexedRawLink a, IndexedRawLink b)
        {
            RawOffMeshLink2D x = a.Link;
            RawOffMeshLink2D y = b.Link;

            int cmp = x.StartPosition.x.CompareTo(y.StartPosition.x);
            if (cmp != 0) return cmp;
            cmp = x.StartPosition.y.CompareTo(y.StartPosition.y);
            if (cmp != 0) return cmp;
            cmp = x.EndPosition.x.CompareTo(y.EndPosition.x);
            if (cmp != 0) return cmp;
            cmp = x.EndPosition.y.CompareTo(y.EndPosition.y);
            if (cmp != 0) return cmp;
            cmp = ((byte)x.Kind).CompareTo((byte)y.Kind);
            if (cmp != 0) return cmp;
            cmp = x.IsBidirectional.CompareTo(y.IsBidirectional);
            if (cmp != 0) return cmp;
            cmp = x.AreaId.CompareTo(y.AreaId);
            if (cmp != 0) return cmp;
            cmp = x.CostMultiplier.CompareTo(y.CostMultiplier);
            if (cmp != 0) return cmp;
            cmp = x.ExplicitCost.CompareTo(y.ExplicitCost);
            if (cmp != 0) return cmp;
            cmp = x.RequiredCapabilityMask.CompareTo(y.RequiredCapabilityMask);
            if (cmp != 0) return cmp;
            return x.ExecutorId.CompareTo(y.ExecutorId);
        }

        private readonly struct IndexedRawLink
        {
            public RawOffMeshLink2D Link { get; }
            public int OriginalIndex { get; }

            public IndexedRawLink(RawOffMeshLink2D link, int originalIndex)
            {
                Link = link;
                OriginalIndex = originalIndex;
            }
        }

        private readonly struct FloatInterval
        {
            public float Start { get; }
            public float End { get; }

            public FloatInterval(float start, float end)
            {
                Start = start;
                End = end;
            }
        }

        private readonly struct SolidContourLoop
        {
            public int SourceId { get; }
            public Rect Bounds { get; }
            public Vector2[] Vertices { get; }

            public SolidContourLoop(int sourceId, Rect bounds, Vector2[] vertices)
            {
                SourceId = sourceId;
                Bounds = bounds;
                Vertices = vertices;
            }
        }

        private sealed class BuildContext
        {
            public readonly DirectedSurfaceSpan[] Spans;
            public readonly AgentProfile Profile;
            public readonly Vector2 UnitGravity;
            public readonly float[] SpanAngles;
            public readonly bool[] IsSpanWalkable;
            public readonly bool[] IsSpanGround;
            public readonly int[] FirstSubspanOfSpan;
            public readonly int[] LastSubspanOfSpan;
            public readonly List<int> BlockingSpanIds = new List<int>();
            public readonly List<SolidContourLoop> ClosedSolidContours = new List<SolidContourLoop>();
            public readonly List<WalkableSubspan> Subspans = new List<WalkableSubspan>();
            public readonly List<List<int>> SubspanNodeChains = new List<List<int>>();
            public readonly List<SurfaceNode> Nodes = new List<SurfaceNode>();
            public readonly List<GraphEdge> Edges = new List<GraphEdge>();
            public readonly List<OffMeshLink2D> Links = new List<OffMeshLink2D>();
            public readonly HashSet<ulong> ConnectedPairs = new HashSet<ulong>();

            public BuildContext(DirectedSurfaceSpan[] spans, in AgentProfile profile, Vector2 unitGravity)
            {
                Spans = spans;
                Profile = profile;
                UnitGravity = unitGravity;
                SpanAngles = new float[spans.Length];
                IsSpanWalkable = new bool[spans.Length];
                IsSpanGround = new bool[spans.Length];
                FirstSubspanOfSpan = new int[spans.Length];
                LastSubspanOfSpan = new int[spans.Length];
            }
        }
    }
}
