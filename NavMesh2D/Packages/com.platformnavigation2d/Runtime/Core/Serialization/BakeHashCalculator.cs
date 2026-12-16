// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Computes deterministic, culture-independent 128-bit source and content bake hashes.

using System;
using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Deterministic 128-bit hash calculator (dual-lane 64-bit FNV-1a + MurmurHash3 <c>fmix64</c> finalizer)
    /// used for stale-bake detection and payload integrity checks (see ADR-004 section 3.2.2).
    /// </summary>
    /// <remarks>
    /// Produces identical digests across Unity restarts, object hierarchy reorderings, <c>GetInstanceID()</c>
    /// changes, cultures, and operating systems. Negative zero (<c>-0.0f</c>) is canonicalized to <c>+0.0f</c>.
    /// </remarks>
    public static class BakeHashCalculator
    {
        private const int StackSourceHashLimit = 128;
        private const int StackProfileHashLimit = 64;

        private const byte SourceTagBox = 1;
        private const byte SourceTagContour = 2;
        private const byte SourceTagEdge = 3;
        private const byte SourceTagOffMeshLink = 4;
        private const uint OffMeshLinkBlockMagic = 0x4C494E4BU;
        private const uint LocalSpaceBlockMagic = 0x4C4F434CU;

        /// <summary>
        /// Computes a deterministic 128-bit input hash for span-backed geometry sources and bake settings.
        /// </summary>
        /// <param name="boxes">Raw box sources (filtered internally by <paramref name="filter"/>).</param>
        /// <param name="contours">Raw contour paths (filtered internally by <paramref name="filter"/>).</param>
        /// <param name="edges">Raw open edge sources (filtered internally by <paramref name="filter"/>).</param>
        /// <param name="filter">Source inclusion filter.</param>
        /// <param name="normalizationOptions">Contour normalization tolerances.</param>
        /// <param name="gravityDirection">Global gravity vector in world space (normalized internally).</param>
        /// <param name="profileHashes">Optional agent profile digests (order-independent).</param>
        /// <param name="isLocalSpace">Whether sources were extracted in island-local space (<c>false</c> preserves Sprint 2-3 hashes bitwise).</param>
        /// <returns>Deterministic 128-bit <see cref="BakeHash128"/> independent of <c>SourceId</c> and input order.</returns>
        public static BakeHash128 ComputeSourceInputHash(
            ReadOnlySpan<RawBoxSource2D> boxes,
            ReadOnlySpan<RawContourSource2D> contours,
            ReadOnlySpan<RawEdgeSource2D> edges,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            Vector2 gravityDirection,
            ReadOnlySpan<BakeHash128> profileHashes = default,
            bool isLocalSpace = false)
        {
            return ComputeSourceInputHash(
                boxes,
                contours,
                edges,
                ReadOnlySpan<RawOffMeshLink2D>.Empty,
                filter,
                normalizationOptions,
                gravityDirection,
                profileHashes,
                isLocalSpace);
        }

        /// <summary>
        /// Computes a deterministic 128-bit input hash for span-backed geometry sources, off-mesh links, and bake settings.
        /// </summary>
        /// <param name="boxes">Raw box sources (filtered internally by <paramref name="filter"/>).</param>
        /// <param name="contours">Raw contour paths (filtered internally by <paramref name="filter"/>).</param>
        /// <param name="edges">Raw open edge sources (filtered internally by <paramref name="filter"/>).</param>
        /// <param name="links">Raw off-mesh traversal links (order-independent, excluding <c>SourceId</c>).</param>
        /// <param name="filter">Source inclusion filter.</param>
        /// <param name="normalizationOptions">Contour normalization tolerances.</param>
        /// <param name="gravityDirection">Global gravity vector in world space (normalized internally).</param>
        /// <param name="profileHashes">Optional agent profile digests (order-independent).</param>
        /// <param name="isLocalSpace">Whether sources were extracted in island-local space (<c>false</c> preserves Sprint 2-3 hashes bitwise).</param>
        /// <returns>
        /// Deterministic 128-bit <see cref="BakeHash128"/> independent of <c>SourceId</c> and input order;
        /// bitwise identical to Sprint 2-3 hashes when <paramref name="links"/> is empty and <paramref name="isLocalSpace"/> is <c>false</c> (see ADR-006, ADR-007).
        /// </returns>
        public static BakeHash128 ComputeSourceInputHash(
            ReadOnlySpan<RawBoxSource2D> boxes,
            ReadOnlySpan<RawContourSource2D> contours,
            ReadOnlySpan<RawEdgeSource2D> edges,
            ReadOnlySpan<RawOffMeshLink2D> links,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            Vector2 gravityDirection,
            ReadOnlySpan<BakeHash128> profileHashes = default,
            bool isLocalSpace = false)
        {
            HashStream128 stream = HashStream128.Create();
            WriteSourceHeader(ref stream, filter, normalizationOptions, gravityDirection, profileHashes);

            int maxSources = boxes.Length + contours.Length + edges.Length;
            if (maxSources == 0)
            {
                stream.WriteInt32(0);
            }
            else if (maxSources <= StackSourceHashLimit)
            {
                Span<BakeHash128> sourceHashes = stackalloc BakeHash128[maxSources];
                int includedCount = CollectSourceHashes(boxes, contours, edges, filter, sourceHashes);
                WriteSortedHashes(ref stream, sourceHashes.Slice(0, includedCount));
            }
            else
            {
                BakeHash128[] heapHashes = new BakeHash128[maxSources];
                int count = CollectSourceHashes(boxes, contours, edges, filter, heapHashes);
                WriteSortedHashes(ref stream, heapHashes.AsSpan(0, count));
            }

            // Preserve bitwise Sprint 2 hash compatibility when no off-mesh links are present (ADR-006).
            if (links.Length > 0)
            {
                WriteOffMeshLinkSourceHashes(ref stream, links);
            }

            // Append local-space tag only when true so Sprint 2-3 static hashes remain bitwise identical (ADR-007).
            if (isLocalSpace)
            {
                stream.WriteUInt32(LocalSpaceBlockMagic);
                stream.WriteBool(true);
            }

            return stream.FinalizeHash();
        }

        /// <summary>
        /// Computes a deterministic 128-bit input hash for list-backed geometry sources and bake settings.
        /// Any source list may be <c>null</c>.
        /// </summary>
        /// <param name="boxes">Optional list of raw box sources.</param>
        /// <param name="contours">Optional list of raw contour paths.</param>
        /// <param name="edges">Optional list of raw open edge sources.</param>
        /// <param name="filter">Source inclusion filter.</param>
        /// <param name="normalizationOptions">Contour normalization tolerances.</param>
        /// <param name="gravityDirection">Global gravity vector in world space (normalized internally).</param>
        /// <param name="profileHashes">Optional agent profile digests (order-independent).</param>
        /// <param name="isLocalSpace">Whether sources were extracted in island-local space (<c>false</c> preserves Sprint 2-3 hashes bitwise).</param>
        /// <returns>Deterministic 128-bit <see cref="BakeHash128"/> independent of <c>SourceId</c> and input order.</returns>
        public static BakeHash128 ComputeSourceInputHashFromLists(
            IReadOnlyList<RawBoxSource2D> boxes,
            IReadOnlyList<RawContourSource2D> contours,
            IReadOnlyList<RawEdgeSource2D> edges,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            Vector2 gravityDirection,
            ReadOnlySpan<BakeHash128> profileHashes = default,
            bool isLocalSpace = false)
        {
            return ComputeSourceInputHashFromLists(
                boxes,
                contours,
                edges,
                links: null,
                filter,
                normalizationOptions,
                gravityDirection,
                profileHashes,
                isLocalSpace);
        }

        /// <summary>
        /// Computes a deterministic 128-bit input hash for list-backed geometry sources, off-mesh links, and bake settings.
        /// Any source list may be <c>null</c>.
        /// </summary>
        /// <param name="boxes">Optional list of raw box sources.</param>
        /// <param name="contours">Optional list of raw contour paths.</param>
        /// <param name="edges">Optional list of raw open edge sources.</param>
        /// <param name="links">Optional list of raw off-mesh traversal links.</param>
        /// <param name="filter">Source inclusion filter.</param>
        /// <param name="normalizationOptions">Contour normalization tolerances.</param>
        /// <param name="gravityDirection">Global gravity vector in world space (normalized internally).</param>
        /// <param name="profileHashes">Optional agent profile digests (order-independent).</param>
        /// <param name="isLocalSpace">Whether sources were extracted in island-local space (<c>false</c> preserves Sprint 2-3 hashes bitwise).</param>
        /// <returns>
        /// Deterministic 128-bit <see cref="BakeHash128"/> independent of <c>SourceId</c> and input order;
        /// bitwise identical to Sprint 2-3 hashes when <paramref name="links"/> is null or empty and <paramref name="isLocalSpace"/> is <c>false</c> (see ADR-006, ADR-007).
        /// </returns>
        public static BakeHash128 ComputeSourceInputHashFromLists(
            IReadOnlyList<RawBoxSource2D> boxes,
            IReadOnlyList<RawContourSource2D> contours,
            IReadOnlyList<RawEdgeSource2D> edges,
            IReadOnlyList<RawOffMeshLink2D> links,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            Vector2 gravityDirection,
            ReadOnlySpan<BakeHash128> profileHashes = default,
            bool isLocalSpace = false)
        {
            HashStream128 stream = HashStream128.Create();
            WriteSourceHeader(ref stream, filter, normalizationOptions, gravityDirection, profileHashes);

            int boxCount = boxes != null ? boxes.Count : 0;
            int contourCount = contours != null ? contours.Count : 0;
            int edgeCount = edges != null ? edges.Count : 0;
            int maxSources = boxCount + contourCount + edgeCount;

            if (maxSources == 0)
            {
                stream.WriteInt32(0);
            }
            else if (maxSources <= StackSourceHashLimit)
            {
                Span<BakeHash128> sourceHashes = stackalloc BakeHash128[maxSources];
                int includedCount = CollectListSourceHashes(boxes, contours, edges, filter, sourceHashes);
                WriteSortedHashes(ref stream, sourceHashes.Slice(0, includedCount));
            }
            else
            {
                BakeHash128[] heapHashes = new BakeHash128[maxSources];
                int count = CollectListSourceHashes(boxes, contours, edges, filter, heapHashes);
                WriteSortedHashes(ref stream, heapHashes.AsSpan(0, count));
            }

            if (links != null && links.Count > 0)
            {
                WriteOffMeshLinkListHashes(ref stream, links);
            }

            if (isLocalSpace)
            {
                stream.WriteUInt32(LocalSpaceBlockMagic);
                stream.WriteBool(true);
            }

            return stream.FinalizeHash();
        }

        /// <summary>
        /// Computes a deterministic 128-bit structural hash for an agent profile's bake-affecting parameters.
        /// </summary>
        /// <param name="radius">Agent half-width in world units.</param>
        /// <param name="height">Agent clearance height in world units.</param>
        /// <param name="maxGroundSlopeDegrees">Maximum ground slope in degrees.</param>
        /// <param name="minWallAngleDegrees">Minimum wall angle in degrees.</param>
        /// <param name="maxWallAngleDegrees">Maximum wall angle in degrees.</param>
        /// <param name="minCeilingAngleDegrees">Minimum ceiling angle in degrees.</param>
        /// <param name="orientationMode">Encoded orientation mode value.</param>
        /// <param name="attachmentMode">Encoded attachment mode value.</param>
        /// <param name="canWalkGround">Ground capability flag.</param>
        /// <param name="canClimbWalls">Wall capability flag.</param>
        /// <param name="canTraverseCeilings">Ceiling capability flag.</param>
        /// <param name="maxStepHeight">Maximum step height in world units.</param>
        /// <returns>Deterministic 128-bit digest uniquely identifying the structural profile variant.</returns>
        public static BakeHash128 ComputeAgentProfileHash(
            float radius,
            float height,
            float maxGroundSlopeDegrees,
            float minWallAngleDegrees,
            float maxWallAngleDegrees,
            float minCeilingAngleDegrees,
            byte orientationMode,
            byte attachmentMode,
            bool canWalkGround,
            bool canClimbWalls,
            bool canTraverseCeilings,
            float maxStepHeight)
        {
            HashStream128 stream = HashStream128.Create();
            stream.WriteInt32(BakeFormatVersion.Current);
            stream.WriteFloat(radius);
            stream.WriteFloat(height);
            stream.WriteFloat(maxGroundSlopeDegrees);
            stream.WriteFloat(minWallAngleDegrees);
            stream.WriteFloat(maxWallAngleDegrees);
            stream.WriteFloat(minCeilingAngleDegrees);
            stream.WriteByte(orientationMode);
            stream.WriteByte(attachmentMode);
            stream.WriteBool(canWalkGround);
            stream.WriteBool(canClimbWalls);
            stream.WriteBool(canTraverseCeilings);
            stream.WriteFloat(maxStepHeight);
            return stream.FinalizeHash();
        }

        /// <summary>
        /// Computes the deterministic content integrity digest of a <see cref="BakedSurfaceData"/> payload.
        /// </summary>
        /// <param name="data">Baked surface data payload.</param>
        /// <returns>128-bit content hash, or <see cref="BakeHash128.Empty"/> if <paramref name="data"/> is <c>null</c>.</returns>
        public static BakeHash128 ComputeContentHash(BakedSurfaceData data)
        {
            if (data == null)
            {
                return BakeHash128.Empty;
            }

            BakedSurfaceHeader header = data.Header;
            ReadOnlySpan<SerializedSurfaceSpan> spans = data.GetSpansSpan();
            BakedGraphVariantData[] variants = data.RawGraphVariantsArray ?? Array.Empty<BakedGraphVariantData>();

            return ComputeContentHash(
                header.FormatVersion,
                header.GravityDirection,
                header.NormalizationOptions,
                spans,
                variants,
                header.IsLocalSpace);
        }

        internal static BakeHash128 ComputeContentHash(
            int formatVersion,
            Vector2 gravityDirection,
            in SerializedNormalizationOptions normalizationOptions,
            ReadOnlySpan<SerializedSurfaceSpan> spans,
            ReadOnlySpan<BakedGraphVariantData> graphVariants,
            bool isLocalSpace = false)
        {
            HashStream128 stream = HashStream128.Create();
            stream.WriteInt32(formatVersion);
            WriteVector2(ref stream, NormalizeGravityOrDefault(gravityDirection));
            WriteSerializedOptions(ref stream, normalizationOptions);

            // Deliberately exclude SourceId (Unity GetInstanceID) so content hash stays
            // reproducible across editor restarts (see ADR-004 section 3.2.2).
            stream.WriteInt32(spans.Length);
            for (int i = 0; i < spans.Length; i++)
            {
                SerializedSurfaceSpan span = spans[i];
                stream.WriteInt32(span.Id);
                stream.WriteInt32(span.ContourIndex);
                stream.WriteInt32(span.SegmentIndex);
                WriteVector2(ref stream, span.Start);
                WriteVector2(ref stream, span.End);
                WriteVector2(ref stream, span.OutwardNormal);
                stream.WriteFloat(span.Length);
                WriteRect(ref stream, span.Bounds);
                stream.WriteByte(span.AreaId);
                stream.WriteUInt16((ushort)span.Flags);
            }

            stream.WriteInt32(graphVariants.Length);
            for (int i = 0; i < graphVariants.Length; i++)
            {
                BakedGraphVariantData variant = graphVariants[i];
                if (variant == null)
                {
                    stream.WriteByte(0);
                    continue;
                }

                stream.WriteByte(1);
                stream.WriteHash(variant.ProfileHash);
                stream.WriteString(variant.ProfileName);
                WriteGraphVariantPayload(ref stream, variant);
            }

            if (isLocalSpace)
            {
                stream.WriteUInt32(LocalSpaceBlockMagic);
                stream.WriteBool(true);
            }

            return stream.FinalizeHash();
        }

        private static void WriteGraphVariantPayload(ref HashStream128 stream, BakedGraphVariantData variant)
        {
            WriteRect(ref stream, variant.WorldBounds);
            stream.WriteBool(variant.HasNonMetricEdges);

            SerializedWalkableSubspan[] subspans = variant.RawSubspans ?? Array.Empty<SerializedWalkableSubspan>();
            stream.WriteInt32(subspans.Length);
            for (int i = 0; i < subspans.Length; i++)
            {
                SerializedWalkableSubspan s = subspans[i];
                stream.WriteInt32(s.Id);
                stream.WriteInt32(s.SpanId);
                stream.WriteFloat(s.StartT);
                stream.WriteFloat(s.EndT);
                stream.WriteInt32(s.StartNodeId);
                stream.WriteInt32(s.EndNodeId);
                stream.WriteFloat(s.MeasuredClearance);
                stream.WriteByte(s.AreaId);
                stream.WriteUInt16((ushort)s.Flags);
            }

            SerializedSurfaceNode[] nodes = variant.RawNodes ?? Array.Empty<SerializedSurfaceNode>();
            stream.WriteInt32(nodes.Length);
            for (int i = 0; i < nodes.Length; i++)
            {
                SerializedSurfaceNode n = nodes[i];
                stream.WriteInt32(n.Id);
                stream.WriteInt32(n.SpanId);
                stream.WriteInt32(n.SubspanId);
                stream.WriteFloat(n.ParametricT);
                WriteVector2(ref stream, n.Position);
                WriteVector2(ref stream, n.OutwardNormal);
                stream.WriteByte(n.AreaId);
            }

            SerializedGraphEdge[] edges = variant.RawEdges ?? Array.Empty<SerializedGraphEdge>();
            stream.WriteInt32(edges.Length);
            for (int i = 0; i < edges.Length; i++)
            {
                SerializedGraphEdge e = edges[i];
                stream.WriteInt32(e.FromNodeId);
                stream.WriteInt32(e.ToNodeId);
                stream.WriteInt32(e.SpanId);
                stream.WriteFloat(e.BaseDistance);
                stream.WriteFloat(e.CostMultiplier);
                stream.WriteByte((byte)e.Kind);
                stream.WriteUInt32(e.CapabilityMask);
                stream.WriteByte(e.AreaId);
                stream.WriteBool(e.IsOneWay);
                stream.WriteBool(e.IsEnabled);
            }

            // Append tagged off-mesh links block only when links are present to keep Sprint 2
            // bake assets (such as Golden_06_BakeAsset.asset) bitwise valid (see ADR-006).
            SerializedOffMeshLink2D[] links = variant.RawLinks;
            if (links != null && links.Length > 0)
            {
                stream.WriteUInt32(OffMeshLinkBlockMagic);
                stream.WriteInt32(links.Length);
                for (int i = 0; i < links.Length; i++)
                {
                    SerializedOffMeshLink2D link = links[i];
                    stream.WriteInt32(link.Id);
                    stream.WriteInt32(link.StartNodeId);
                    stream.WriteInt32(link.EndNodeId);
                    WriteVector2(ref stream, link.StartPosition);
                    WriteVector2(ref stream, link.EndPosition);
                    stream.WriteByte((byte)link.Kind);
                    stream.WriteBool(link.IsBidirectional);
                    stream.WriteByte(link.AreaId);
                    stream.WriteFloat(link.BaseDistance);
                    stream.WriteFloat(link.CostMultiplier);
                    stream.WriteBool(link.IsNonMetric);
                    stream.WriteBool(link.DefaultEnabled);
                    stream.WriteUInt32(link.RequiredCapabilityMask);
                    stream.WriteInt32(link.ExecutorId);
                }

                for (int i = 0; i < edges.Length; i++)
                {
                    if (edges[i].LinkId >= 0)
                    {
                        stream.WriteInt32(i);
                        stream.WriteInt32(edges[i].LinkId);
                    }
                }
            }
        }

        private static void WriteSourceHeader(
            ref HashStream128 stream,
            in GeometryExtractionFilter filter,
            in ContourNormalizationOptions normalizationOptions,
            Vector2 gravityDirection,
            ReadOnlySpan<BakeHash128> profileHashes)
        {
            stream.WriteInt32(BakeFormatVersion.Current);
            stream.WriteInt32(filter.LayerMaskBits);
            stream.WriteBool(filter.IncludeTriggers);
            stream.WriteBool(filter.IncludeDisabled);
            WriteSerializedOptions(ref stream, SerializedNormalizationOptions.FromOptions(normalizationOptions));
            WriteVector2(ref stream, NormalizeGravityOrDefault(gravityDirection));

            if (profileHashes.Length == 0)
            {
                stream.WriteInt32(0);
                return;
            }

            if (profileHashes.Length <= StackProfileHashLimit)
            {
                Span<BakeHash128> sortedProfiles = stackalloc BakeHash128[profileHashes.Length];
                profileHashes.CopyTo(sortedProfiles);
                WriteSortedHashes(ref stream, sortedProfiles);
                return;
            }

            BakeHash128[] heapProfiles = profileHashes.ToArray();
            WriteSortedHashes(ref stream, heapProfiles);
        }

        private static int CollectSourceHashes(
            ReadOnlySpan<RawBoxSource2D> boxes,
            ReadOnlySpan<RawContourSource2D> contours,
            ReadOnlySpan<RawEdgeSource2D> edges,
            in GeometryExtractionFilter filter,
            Span<BakeHash128> destination)
        {
            int count = 0;

            for (int i = 0; i < boxes.Length; i++)
            {
                RawBoxSource2D box = boxes[i];
                if (filter.ShouldInclude(box.IsEnabled, box.IsTrigger, box.Layer))
                {
                    destination[count++] = HashBoxSource(box);
                }
            }

            for (int i = 0; i < contours.Length; i++)
            {
                RawContourSource2D contour = contours[i];
                if (filter.ShouldInclude(contour.IsEnabled, contour.IsTrigger, contour.Layer))
                {
                    destination[count++] = HashContourSource(contour);
                }
            }

            for (int i = 0; i < edges.Length; i++)
            {
                RawEdgeSource2D edge = edges[i];
                if (filter.ShouldInclude(edge.IsEnabled, edge.IsTrigger, edge.Layer))
                {
                    destination[count++] = HashEdgeSource(edge);
                }
            }

            return count;
        }

        private static int CollectListSourceHashes(
            IReadOnlyList<RawBoxSource2D> boxes,
            IReadOnlyList<RawContourSource2D> contours,
            IReadOnlyList<RawEdgeSource2D> edges,
            in GeometryExtractionFilter filter,
            Span<BakeHash128> destination)
        {
            int count = 0;

            if (boxes != null)
            {
                for (int i = 0; i < boxes.Count; i++)
                {
                    RawBoxSource2D box = boxes[i];
                    if (filter.ShouldInclude(box.IsEnabled, box.IsTrigger, box.Layer))
                    {
                        destination[count++] = HashBoxSource(box);
                    }
                }
            }

            if (contours != null)
            {
                for (int i = 0; i < contours.Count; i++)
                {
                    RawContourSource2D contour = contours[i];
                    if (filter.ShouldInclude(contour.IsEnabled, contour.IsTrigger, contour.Layer))
                    {
                        destination[count++] = HashContourSource(contour);
                    }
                }
            }

            if (edges != null)
            {
                for (int i = 0; i < edges.Count; i++)
                {
                    RawEdgeSource2D edge = edges[i];
                    if (filter.ShouldInclude(edge.IsEnabled, edge.IsTrigger, edge.Layer))
                    {
                        destination[count++] = HashEdgeSource(edge);
                    }
                }
            }

            return count;
        }

        private static BakeHash128 HashBoxSource(in RawBoxSource2D box)
        {
            HashStream128 stream = HashStream128.Create();
            stream.WriteByte(SourceTagBox);
            stream.WriteByte(box.AreaId);
            stream.WriteByte((byte)ContourKind.ClosedSolid);
            stream.WriteByte((byte)EdgeSurfacePolicy.BothSides);
            stream.WriteUInt16((ushort)box.BaseFlags);
            WriteEffector(ref stream, box.Effector);
            stream.WriteFloat(box.EdgeRadius);
            stream.WriteBool(false);

            float halfWidth = box.Size.x * 0.5f;
            float halfHeight = box.Size.y * 0.5f;
            Vector2 c0 = GeometryExtractor2D.TransformLocalPoint2D(new Vector2(-halfWidth, -halfHeight), box.Offset, box.LocalToWorld);
            Vector2 c1 = GeometryExtractor2D.TransformLocalPoint2D(new Vector2(halfWidth, -halfHeight), box.Offset, box.LocalToWorld);
            Vector2 c2 = GeometryExtractor2D.TransformLocalPoint2D(new Vector2(halfWidth, halfHeight), box.Offset, box.LocalToWorld);
            Vector2 c3 = GeometryExtractor2D.TransformLocalPoint2D(new Vector2(-halfWidth, halfHeight), box.Offset, box.LocalToWorld);

            stream.WriteInt32(4);
            WriteVector2(ref stream, c0);
            WriteVector2(ref stream, c1);
            WriteVector2(ref stream, c2);
            WriteVector2(ref stream, c3);
            return stream.FinalizeHash();
        }

        private static BakeHash128 HashContourSource(in RawContourSource2D contour)
        {
            HashStream128 stream = HashStream128.Create();
            stream.WriteByte(SourceTagContour);
            stream.WriteByte(contour.AreaId);
            stream.WriteByte((byte)contour.Kind);
            stream.WriteByte((byte)contour.EdgePolicy);
            stream.WriteUInt16((ushort)contour.BaseFlags);
            WriteEffector(ref stream, contour.Effector);
            stream.WriteFloat(0f);
            stream.WriteBool(contour.CancelSharedInternalEdges);

            ReadOnlySpan<Vector2> localVertices = contour.LocalVertices.Span;
            stream.WriteInt32(localVertices.Length);

            for (int i = 0; i < localVertices.Length; i++)
            {
                Vector2 worldPoint = GeometryExtractor2D.TransformLocalPoint2D(
                    localVertices[i],
                    contour.Offset,
                    contour.LocalToWorld);
                WriteVector2(ref stream, worldPoint);
            }

            return stream.FinalizeHash();
        }

        private static BakeHash128 HashEdgeSource(in RawEdgeSource2D edge)
        {
            HashStream128 stream = HashStream128.Create();
            stream.WriteByte(SourceTagEdge);
            stream.WriteByte(edge.AreaId);
            stream.WriteByte((byte)ContourKind.OpenChain);
            stream.WriteByte((byte)edge.EdgePolicy);
            stream.WriteUInt16((ushort)edge.BaseFlags);
            WriteEffector(ref stream, edge.Effector);
            stream.WriteFloat(edge.EdgeRadius);
            stream.WriteBool(false);

            ReadOnlySpan<Vector2> localPoints = edge.LocalPoints.Span;
            stream.WriteInt32(localPoints.Length);

            for (int i = 0; i < localPoints.Length; i++)
            {
                Vector2 worldPoint = GeometryExtractor2D.TransformLocalPoint2D(
                    localPoints[i],
                    edge.Offset,
                    edge.LocalToWorld);
                WriteVector2(ref stream, worldPoint);
            }

            return stream.FinalizeHash();
        }

        private static void WriteOffMeshLinkSourceHashes(
            ref HashStream128 stream,
            ReadOnlySpan<RawOffMeshLink2D> links)
        {
            stream.WriteUInt32(OffMeshLinkBlockMagic);
            if (links.Length <= StackSourceHashLimit)
            {
                Span<BakeHash128> hashes = stackalloc BakeHash128[links.Length];
                for (int i = 0; i < links.Length; i++)
                {
                    hashes[i] = HashOffMeshLinkSource(links[i]);
                }

                WriteSortedHashes(ref stream, hashes);
                return;
            }

            BakeHash128[] heapHashes = new BakeHash128[links.Length];
            for (int i = 0; i < links.Length; i++)
            {
                heapHashes[i] = HashOffMeshLinkSource(links[i]);
            }

            WriteSortedHashes(ref stream, heapHashes);
        }

        private static void WriteOffMeshLinkListHashes(
            ref HashStream128 stream,
            IReadOnlyList<RawOffMeshLink2D> links)
        {
            stream.WriteUInt32(OffMeshLinkBlockMagic);
            int count = links.Count;
            if (count <= StackSourceHashLimit)
            {
                Span<BakeHash128> hashes = stackalloc BakeHash128[count];
                for (int i = 0; i < count; i++)
                {
                    hashes[i] = HashOffMeshLinkSource(links[i]);
                }

                WriteSortedHashes(ref stream, hashes);
                return;
            }

            BakeHash128[] heapHashes = new BakeHash128[count];
            for (int i = 0; i < count; i++)
            {
                heapHashes[i] = HashOffMeshLinkSource(links[i]);
            }

            WriteSortedHashes(ref stream, heapHashes);
        }

        private static BakeHash128 HashOffMeshLinkSource(in RawOffMeshLink2D link)
        {
            HashStream128 stream = HashStream128.Create();
            stream.WriteByte(SourceTagOffMeshLink);
            WriteVector2(ref stream, link.StartPosition);
            WriteVector2(ref stream, link.EndPosition);
            stream.WriteByte((byte)link.Kind);
            stream.WriteBool(link.IsBidirectional);
            stream.WriteByte(link.AreaId);
            stream.WriteFloat(link.CostMultiplier);
            stream.WriteFloat(link.ExplicitCost);
            stream.WriteBool(link.IsNonMetric);
            stream.WriteBool(link.IsEnabled);
            stream.WriteFloat(link.MaxAnchorSnapDistance);
            stream.WriteFloat(link.MaxAllowedAgentRadius);
            stream.WriteFloat(link.MaxAllowedAgentHeight);
            stream.WriteUInt32(link.RequiredCapabilityMask);
            stream.WriteInt32(link.ExecutorId);
            return stream.FinalizeHash();
        }

        private static void WriteSortedHashes(ref HashStream128 stream, Span<BakeHash128> hashes)
        {
            SortHashes(hashes);
            stream.WriteInt32(hashes.Length);
            for (int i = 0; i < hashes.Length; i++)
            {
                stream.WriteHash(hashes[i]);
            }
        }

        private static void SortHashes(Span<BakeHash128> hashes)
        {
            // Insertion sort avoids delegate/IComparer boxing and runs in-place on Span<BakeHash128>.
            for (int i = 1; i < hashes.Length; i++)
            {
                BakeHash128 key = hashes[i];
                int j = i - 1;
                while (j >= 0 && hashes[j].CompareTo(key) > 0)
                {
                    hashes[j + 1] = hashes[j];
                    j--;
                }

                hashes[j + 1] = key;
            }
        }

        private static void WriteSerializedOptions(
            ref HashStream128 stream,
            in SerializedNormalizationOptions options)
        {
            stream.WriteFloat(options.VertexMergeEpsilon);
            stream.WriteFloat(options.MinEdgeLength);
            stream.WriteFloat(options.MinContourArea);
            stream.WriteFloat(options.MaxCollinearDeviation);
            stream.WriteBool(options.DetectSelfIntersections);
        }

        private static void WriteEffector(ref HashStream128 stream, in OneWayEffectorInfo effector)
        {
            stream.WriteBool(effector.IsOneWay);
            if (!effector.IsOneWay)
            {
                return;
            }

            Vector2 allowed = effector.AllowedNormalWorld;
            float lengthSquared = allowed.sqrMagnitude;
            Vector2 normalizedAllowed = lengthSquared > SurfaceOrientationMath.MinVectorLengthSquared
                ? allowed / Mathf.Sqrt(lengthSquared)
                : Vector2.zero;

            WriteVector2(ref stream, normalizedAllowed);
            stream.WriteFloat(Mathf.Clamp(effector.SurfaceArcDegrees, 0f, 360f));
        }

        private static void WriteVector2(ref HashStream128 stream, Vector2 value)
        {
            stream.WriteFloat(value.x);
            stream.WriteFloat(value.y);
        }

        private static void WriteRect(ref HashStream128 stream, Rect value)
        {
            stream.WriteFloat(value.xMin);
            stream.WriteFloat(value.yMin);
            stream.WriteFloat(value.xMax);
            stream.WriteFloat(value.yMax);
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
            return new Vector2(gravityDirection.x * inverseLength, gravityDirection.y * inverseLength);
        }

        private struct HashStream128
        {
            private const ulong OffsetBasisLow = 0xcbf29ce484222325UL;
            private const ulong OffsetBasisHigh = 0x84222325cbf29ce4UL;
            private const ulong FnvPrime = 0x100000001b3UL;
            private const ulong HighLaneSalt = 0x9e3779b97f4a7c15UL;
            private const uint CanonicalNaNBits = 0x7fc00000U;

            private ulong _low;
            private ulong _high;

            public static HashStream128 Create()
            {
                return new HashStream128
                {
                    _low = OffsetBasisLow,
                    _high = OffsetBasisHigh
                };
            }

            public void WriteByte(byte value)
            {
                _low ^= value;
                _low *= FnvPrime;

                _high ^= (ulong)value ^ HighLaneSalt;
                _high *= FnvPrime;
            }

            public void WriteBool(bool value)
            {
                WriteByte(value ? (byte)1 : (byte)0);
            }

            public void WriteUInt16(ushort value)
            {
                WriteByte((byte)value);
                WriteByte((byte)(value >> 8));
            }

            public void WriteInt32(int value)
            {
                WriteUInt32(unchecked((uint)value));
            }

            public void WriteUInt32(uint value)
            {
                WriteByte((byte)value);
                WriteByte((byte)(value >> 8));
                WriteByte((byte)(value >> 16));
                WriteByte((byte)(value >> 24));
            }

            public void WriteUInt64(ulong value)
            {
                WriteUInt32((uint)value);
                WriteUInt32((uint)(value >> 32));
            }

            public void WriteFloat(float value)
            {
                // Canonicalize -0.0f -> +0.0f and all NaN payloads to a single bit pattern (ADR-004).
                uint bits;
                if (float.IsNaN(value))
                {
                    bits = CanonicalNaNBits;
                }
                else
                {
                    float canonical = value == 0f ? 0f : value;
                    bits = unchecked((uint)BitConverter.SingleToInt32Bits(canonical));
                }

                WriteUInt32(bits);
            }

            public void WriteHash(BakeHash128 value)
            {
                WriteUInt64(value.Low);
                WriteUInt64(value.High);
            }

            public void WriteString(string value)
            {
                if (string.IsNullOrEmpty(value))
                {
                    WriteInt32(0);
                    return;
                }

                WriteInt32(value.Length);
                for (int i = 0; i < value.Length; i++)
                {
                    WriteUInt16(value[i]);
                }
            }

            public BakeHash128 FinalizeHash()
            {
                ulong mixedLow = Mix64(_low ^ (_high * HighLaneSalt));
                ulong mixedHigh = Mix64(_high ^ (mixedLow * 0xbf58476d1ce4e5b9UL));
                return new BakeHash128(mixedLow, mixedHigh);
            }

            private static ulong Mix64(ulong value)
            {
                value ^= value >> 33;
                value *= 0xff51afd7ed558ccdUL;
                value ^= value >> 33;
                value *= 0xc4ceb9fe1a85ec53UL;
                value ^= value >> 33;
                return value;
            }
        }
    }
}
