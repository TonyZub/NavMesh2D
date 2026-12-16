// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Validates schema version, invariants, and content integrity of BakedSurfaceData payloads.

using System;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Core.Serialization
{
    /// <summary>
    /// Validates <see cref="BakedSurfaceData"/> schema version, structural integrity, geometric invariants,
    /// and deterministic content hash (see ADR-004 section 3.2.1 and 3.2.3).
    /// </summary>
    public static class BakeDataValidator
    {
        private const byte MaxAreaId = 31;
        private const float NormalUnitTolerance = 1e-3f;

        /// <summary>
        /// Validates a deserialized <see cref="BakedSurfaceData"/> payload without throwing exceptions.
        /// </summary>
        /// <param name="data">Baked payload to validate (may be <c>null</c>).</param>
        /// <param name="verifyContentHash">
        /// When <c>true</c>, recomputes <see cref="BakeHashCalculator.ComputeContentHash"/> and verifies
        /// it matches <see cref="BakedSurfaceHeader.ContentHash"/>.
        /// </param>
        /// <returns>Validation status indicating whether the bake is safe to load at runtime.</returns>
        public static BakeValidationStatus Validate(BakedSurfaceData data, bool verifyContentHash = true)
        {
            if (data == null)
            {
                return BakeValidationStatus.NullData;
            }

            BakedSurfaceHeader header = data.Header;
            if (header.FormatVersion < BakeFormatVersion.MinSupported)
            {
                return BakeValidationStatus.UnsupportedVersionTooOld;
            }

            if (header.FormatVersion > BakeFormatVersion.Current)
            {
                return BakeValidationStatus.UnsupportedVersionTooNew;
            }

            if (!ValidateStructureAndHeader(data, header))
            {
                return BakeValidationStatus.CorruptedData;
            }

            if (!ValidateSpans(data.GetSpansSpan()))
            {
                return BakeValidationStatus.CorruptedData;
            }

            if (!ValidateGraphVariants(data.RawGraphVariantsArray, data.SpanCount))
            {
                return BakeValidationStatus.CorruptedData;
            }

            if (verifyContentHash)
            {
                BakeHash128 expectedHash = BakeHashCalculator.ComputeContentHash(data);
                if (!expectedHash.Equals(header.ContentHash))
                {
                    return BakeValidationStatus.CorruptedData;
                }
            }

            return BakeValidationStatus.Valid;
        }

        private static bool ValidateGraphVariants(BakedGraphVariantData[] variants, int spanCount)
        {
            if (variants == null)
            {
                return false;
            }

            for (int v = 0; v < variants.Length; v++)
            {
                BakedGraphVariantData variant = variants[v];
                if (variant == null)
                {
                    return false;
                }

                if (!ValidateGraphVariant(variant, spanCount))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ValidateGraphVariant(BakedGraphVariantData variant, int spanCount)
        {
            SerializedWalkableSubspan[] subspans = variant.RawSubspans;
            SerializedSurfaceNode[] nodes = variant.RawNodes;
            int[] offsets = variant.RawNodeEdgeOffsets;
            SerializedGraphEdge[] edges = variant.RawEdges;

            if (subspans == null || nodes == null || offsets == null || edges == null)
            {
                return false;
            }

            // CSR invariant (ADR-002 #8): offsets length == nodeCount + 1, starts at 0,
            // monotonically non-decreasing, and ends at edges.Length.
            if (offsets.Length != nodes.Length + 1
                || offsets[0] != 0
                || offsets[nodes.Length] != edges.Length)
            {
                return false;
            }

            for (int i = 0; i < nodes.Length; i++)
            {
                if (offsets[i] > offsets[i + 1])
                {
                    return false;
                }

                SerializedSurfaceNode node = nodes[i];
                if (node.Id != i
                    || node.SpanId < 0 || node.SpanId >= spanCount
                    || node.SubspanId < 0 || node.SubspanId >= subspans.Length
                    || !IsFinite(node.Position)
                    || !IsFinite(node.OutwardNormal))
                {
                    return false;
                }
            }

            for (int i = 0; i < subspans.Length; i++)
            {
                SerializedWalkableSubspan subspan = subspans[i];
                if (subspan.Id != i
                    || subspan.SpanId < 0 || subspan.SpanId >= spanCount
                    || subspan.StartNodeId < 0 || subspan.StartNodeId >= nodes.Length
                    || subspan.EndNodeId < 0 || subspan.EndNodeId >= nodes.Length
                    || !IsFinite(subspan.StartT) || !IsFinite(subspan.EndT)
                    || subspan.StartT < 0f || subspan.EndT > 1f || subspan.StartT > subspan.EndT)
                {
                    return false;
                }
            }

            SerializedOffMeshLink2D[] links = variant.RawLinks;
            int linkCount = links != null ? links.Length : 0;

            for (int i = 0; i < linkCount; i++)
            {
                SerializedOffMeshLink2D link = links[i];
                if (link.Id != i
                    || link.StartNodeId < 0 || link.StartNodeId >= nodes.Length
                    || link.EndNodeId < 0 || link.EndNodeId >= nodes.Length
                    || !IsFinite(link.StartPosition) || !IsFinite(link.EndPosition)
                    || !IsFinite(link.BaseDistance) || link.BaseDistance < 0f
                    || !IsFinite(link.CostMultiplier) || link.CostMultiplier <= 0f
                    || link.AreaId > MaxAreaId)
                {
                    return false;
                }
            }

            for (int i = 0; i < edges.Length; i++)
            {
                SerializedGraphEdge edge = edges[i];
                if (edge.FromNodeId < 0 || edge.FromNodeId >= nodes.Length
                    || edge.ToNodeId < 0 || edge.ToNodeId >= nodes.Length
                    || !IsFinite(edge.BaseDistance) || edge.BaseDistance < 0f
                    || !IsFinite(edge.CostMultiplier) || edge.CostMultiplier <= 0f
                    || edge.AreaId > MaxAreaId
                    || edge.LinkId < -1 || edge.LinkId >= linkCount)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ValidateStructureAndHeader(BakedSurfaceData data, in BakedSurfaceHeader header)
        {
            SerializedSurfaceSpan[] spans = data.RawSpansArray;
            BakedSourceRecord[] sources = data.RawSourcesArray;
            BakedGraphVariantData[] graphVariants = data.RawGraphVariantsArray;

            if (spans == null || sources == null || graphVariants == null)
            {
                return false;
            }

            if (spans.Length != header.SpanCount || sources.Length != header.SourceCount)
            {
                return false;
            }

            if (header.ContourCount < 0 || header.DiagnosticCount < 0)
            {
                return false;
            }

            if (!header.NormalizationOptions.IsValid())
            {
                return false;
            }

            if (!IsFinite(header.GravityDirection)
                || header.GravityDirection.sqrMagnitude <= SurfaceOrientationMath.MinVectorLengthSquared)
            {
                return false;
            }

            return IsFinite(header.WorldBounds);
        }

        private static bool ValidateSpans(ReadOnlySpan<SerializedSurfaceSpan> spans)
        {
            for (int i = 0; i < spans.Length; i++)
            {
                SerializedSurfaceSpan span = spans[i];
                if (span.Id != i || span.ContourIndex < 0 || span.SegmentIndex < 0)
                {
                    return false;
                }

                if (span.AreaId > MaxAreaId)
                {
                    return false;
                }

                if (!IsFinite(span.Start)
                    || !IsFinite(span.End)
                    || !IsFinite(span.OutwardNormal)
                    || !IsFinite(span.Length)
                    || !IsFinite(span.Bounds))
                {
                    return false;
                }

                if (span.Length <= 0f)
                {
                    return false;
                }

                if (Mathf.Abs(span.OutwardNormal.magnitude - 1f) > NormalUnitTolerance)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector2 value)
        {
            return IsFinite(value.x) && IsFinite(value.y);
        }

        private static bool IsFinite(Rect value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.width) && IsFinite(value.height);
        }
    }
}
