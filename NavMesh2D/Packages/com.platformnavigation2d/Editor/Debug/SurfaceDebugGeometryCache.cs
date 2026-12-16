// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Caches extracted spans, diagnostics, and per-profile SurfaceGraph instances for Scene View drawing.

using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Core.Graph;
using PlatformNavigation2D.Core.Profiles;
using PlatformNavigation2D.Core.Serialization;
using PlatformNavigation2D.Unity.Components;
using PlatformNavigation2D.Unity.World;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Reusable per-surface extraction and <see cref="SurfaceGraph"/> cache that eliminates
    /// per-repaint collider scanning and graph rebuilding in the Scene View.
    /// </summary>
    internal sealed class SurfaceDebugGeometryCache
    {
        private readonly Dictionary<int, CacheEntry> _entries = new Dictionary<int, CacheEntry>();
        private readonly List<int> _staleKeys = new List<int>();
        private readonly SurfaceGraphBuilder _graphBuilder = new SurfaceGraphBuilder();
        private readonly List<DirectedSurfaceSpan> _bakedSpanScratch = new List<DirectedSurfaceSpan>(128);
        private readonly List<RawOffMeshLink2D> _rawLinkScratch = new List<RawOffMeshLink2D>(32);
        private int _version = 1;

        public int Version => _version;

        public void InvalidateAll()
        {
            unchecked
            {
                _version++;
            }
        }

        public void Clear()
        {
            _entries.Clear();
            InvalidateAll();
        }

        public bool TryGetGeometry(
            NavigationSurface2D surface,
            out IReadOnlyList<DirectedSurfaceSpan> spans,
            out IReadOnlyList<GeometryDiagnostic> diagnostics)
        {
            if (surface == null)
            {
                spans = null;
                diagnostics = null;
                return false;
            }

            CacheEntry entry = GetOrCreateEntry(surface);
            RefreshLiveGeometryIfNeeded(entry, surface);

            spans = entry.Spans;
            diagnostics = entry.Diagnostics;
            return true;
        }

        public bool TryGetGraph(
            NavigationSurface2D surface,
            in AgentProfile profile,
            bool preferBaked,
            out SurfaceGraph graph,
            out bool isFromBakedGraph)
        {
            if (surface == null)
            {
                graph = null;
                isFromBakedGraph = false;
                return false;
            }

            CacheEntry entry = GetOrCreateEntry(surface);
            BakeHash128 profileHash = profile.ComputeBakeProfileHash();

            if (preferBaked && TryResolveBakedGraph(entry, surface, profileHash, out graph))
            {
                isFromBakedGraph = true;
                return true;
            }

            RefreshLiveGeometryIfNeeded(entry, surface);
            if (!entry.HasGraph
                || entry.GraphIsBaked
                || entry.GraphVersion != entry.GeometryVersion
                || !entry.GraphProfileHash.Equals(profileHash))
            {
                surface.CollectRawLinks(_rawLinkScratch);
                entry.CachedGraph = _graphBuilder.BuildFromLists(
                    entry.Spans,
                    _rawLinkScratch,
                    profile,
                    surface.EffectiveGravityDirection);
                entry.GraphProfileHash = profileHash;
                entry.GraphVersion = entry.GeometryVersion;
                entry.GraphIsBaked = false;
                entry.HasGraph = true;
            }

            graph = entry.CachedGraph;
            isFromBakedGraph = false;
            return graph != null;
        }

        public void PruneDestroyed()
        {
            if (_entries.Count == 0)
            {
                return;
            }

            _staleKeys.Clear();
            foreach (KeyValuePair<int, CacheEntry> pair in _entries)
            {
                if (pair.Value.Surface == null)
                {
                    _staleKeys.Add(pair.Key);
                }
            }

            for (int i = 0; i < _staleKeys.Count; i++)
            {
                _entries.Remove(_staleKeys[i]);
            }

            _staleKeys.Clear();
        }

        public static SurfaceDebugSummary ComputeSummary(
            IReadOnlyList<DirectedSurfaceSpan> spans,
            IReadOnlyList<GeometryDiagnostic> diagnostics,
            SurfaceGraph graph,
            bool isFromBakedGraph,
            Vector2 gravityDirection,
            float maxFloorAngleDegrees,
            float minCeilingAngleDegrees)
        {
            int floorCount = 0;
            int wallCount = 0;
            int ceilingCount = 0;
            int holeCount = 0;

            if (spans != null)
            {
                for (int i = 0; i < spans.Count; i++)
                {
                    DirectedSurfaceSpan span = spans[i];
                    float angle = span.ComputeSurfaceAngleDegrees(gravityDirection);
                    SurfaceBand band = SurfaceOrientationMath.ClassifySurfaceBand(
                        angle,
                        maxFloorAngleDegrees,
                        minCeilingAngleDegrees);

                    if (band == SurfaceBand.Floor)
                    {
                        floorCount++;
                    }
                    else if (band == SurfaceBand.Wall)
                    {
                        wallCount++;
                    }
                    else
                    {
                        ceilingCount++;
                    }

                    if ((span.Flags & SurfaceSpanFlags.IsHoleBoundary) != 0)
                    {
                        holeCount++;
                    }
                }
            }

            int totalSpans = spans != null ? spans.Count : 0;
            int diagnosticCount = diagnostics != null ? diagnostics.Count : 0;
            int subspanCount = graph != null ? graph.SubspanCount : 0;
            int nodeCount = graph != null ? graph.NodeCount : 0;
            int edgeCount = graph != null ? graph.EdgeCount : 0;
            int linkCount = graph != null ? graph.LinkCount : 0;

            return new SurfaceDebugSummary(
                totalSpans,
                floorCount,
                wallCount,
                ceilingCount,
                holeCount,
                diagnosticCount,
                subspanCount,
                nodeCount,
                edgeCount,
                linkCount,
                0,
                0,
                0,
                0,
                0,
                graph != null && isFromBakedGraph,
                graph != null && !isFromBakedGraph);
        }

        private CacheEntry GetOrCreateEntry(NavigationSurface2D surface)
        {
            int instanceId = surface.GetInstanceID();
            if (!_entries.TryGetValue(instanceId, out CacheEntry entry))
            {
                entry = new CacheEntry(surface);
                _entries.Add(instanceId, entry);
            }

            return entry;
        }

        private void RefreshLiveGeometryIfNeeded(CacheEntry entry, NavigationSurface2D surface)
        {
            if (!ShouldRefreshLiveGeometry(entry, surface))
            {
                return;
            }

            entry.Surface = surface;
            surface.ExtractSpans(entry.Spans, entry.Diagnostics);
            entry.GeometryVersion = _version;
            entry.LastMobility = surface.Mobility;
            entry.LastPosition = surface.transform.position;
            entry.LastRotation = surface.transform.rotation;
            entry.LastScale = surface.transform.lossyScale;
            entry.LastGravity = surface.EffectiveGravityDirection;
            entry.IsPopulated = true;

            if (!entry.GraphIsBaked)
            {
                entry.HasGraph = false;
            }
        }

        private bool TryResolveBakedGraph(
            CacheEntry entry,
            NavigationSurface2D surface,
            BakeHash128 profileHash,
            out SurfaceGraph graph)
        {
            NavigationBakeAsset2D asset = surface.BakedAsset;
            if (asset == null || !asset.HasData)
            {
                graph = null;
                return false;
            }

            int assetInstanceId = asset.GetInstanceID();
            int assetRevision = asset.Revision;
            if (entry.HasGraph
                && entry.GraphIsBaked
                && entry.BakedAssetInstanceId == assetInstanceId
                && entry.BakedAssetRevision == assetRevision
                && entry.GraphProfileHash.Equals(profileHash))
            {
                graph = entry.CachedGraph;
                return graph != null;
            }

            if (asset.Validate(verifyContentHash: false) != BakeValidationStatus.Valid)
            {
                graph = null;
                return false;
            }

            BakedSurfaceData data = asset.Data;
            BakedGraphVariantData matchingVariant = FindVariant(data.GraphVariants, profileHash);
            if (matchingVariant == null)
            {
                graph = null;
                return false;
            }

            asset.CopySpansTo(_bakedSpanScratch);
            DirectedSurfaceSpan[] sharedSpans = _bakedSpanScratch.Count > 0
                ? _bakedSpanScratch.ToArray()
                : System.Array.Empty<DirectedSurfaceSpan>();

            entry.CachedGraph = matchingVariant.ToSurfaceGraph(sharedSpans, data.Header.GravityDirection);
            entry.GraphProfileHash = profileHash;
            entry.BakedAssetInstanceId = assetInstanceId;
            entry.BakedAssetRevision = assetRevision;
            entry.GraphIsBaked = true;
            entry.HasGraph = true;

            graph = entry.CachedGraph;
            return graph != null;
        }

        private bool ShouldRefreshLiveGeometry(CacheEntry entry, NavigationSurface2D surface)
        {
            if (!entry.IsPopulated || entry.GeometryVersion != _version || entry.LastMobility != surface.Mobility)
            {
                return true;
            }

            Transform surfaceTransform = surface.transform;
            if (entry.LastScale != surfaceTransform.lossyScale)
            {
                return true;
            }

            // DynamicIsland spans and local graphs live in root-local coordinates (ADR-007);
            // rigid root translation/rotation is applied at draw time via IslandTransform2D without re-extracting.
            if (!surface.IsDynamicIsland)
            {
                if (entry.LastPosition != surfaceTransform.position
                    || entry.LastRotation != surfaceTransform.rotation)
                {
                    return true;
                }
            }

            return entry.LastGravity != surface.EffectiveGravityDirection;
        }

        private static BakedGraphVariantData FindVariant(
            IReadOnlyList<BakedGraphVariantData> variants,
            BakeHash128 profileHash)
        {
            if (variants == null)
            {
                return null;
            }

            for (int i = 0; i < variants.Count; i++)
            {
                BakedGraphVariantData variant = variants[i];
                if (variant != null && variant.ProfileHash.Equals(profileHash))
                {
                    return variant;
                }
            }

            return null;
        }

        private sealed class CacheEntry
        {
            public NavigationSurface2D Surface;
            public readonly List<DirectedSurfaceSpan> Spans = new List<DirectedSurfaceSpan>(64);
            public readonly List<GeometryDiagnostic> Diagnostics = new List<GeometryDiagnostic>(8);
            public int GeometryVersion;
            public bool IsPopulated;
            public SurfaceMobility LastMobility;
            public Vector3 LastPosition;
            public Quaternion LastRotation;
            public Vector3 LastScale;
            public Vector2 LastGravity;

            public SurfaceGraph CachedGraph;
            public BakeHash128 GraphProfileHash;
            public int GraphVersion;
            public int BakedAssetInstanceId;
            public int BakedAssetRevision;
            public bool GraphIsBaked;
            public bool HasGraph;

            public CacheEntry(NavigationSurface2D surface)
            {
                Surface = surface;
            }
        }
    }
}
