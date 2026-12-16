// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Caches extracted surface spans and diagnostics per NavigationSurface2D for Scene View drawing.

using System.Collections.Generic;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;
using PlatformNavigation2D.Unity.Components;

namespace PlatformNavigation2D.Editor.Debug
{
    /// <summary>
    /// Reusable per-surface extraction cache that avoids redundant collider scanning on Scene View repaints.
    /// </summary>
    internal sealed class SurfaceDebugGeometryCache
    {
        private readonly Dictionary<int, CacheEntry> _entries = new Dictionary<int, CacheEntry>();
        private readonly List<int> _staleKeys = new List<int>();
        private int _version = 1;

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

            int instanceId = surface.GetInstanceID();
            if (!_entries.TryGetValue(instanceId, out CacheEntry entry))
            {
                entry = new CacheEntry(surface);
                _entries.Add(instanceId, entry);
            }

            if (ShouldRefreshEntry(entry, surface))
            {
                entry.Surface = surface;
                surface.ExtractSpans(entry.Spans, entry.Diagnostics);
                entry.Version = _version;
                entry.LastPosition = surface.transform.position;
                entry.LastRotation = surface.transform.rotation;
                entry.LastScale = surface.transform.lossyScale;
                entry.LastGravity = surface.EffectiveGravityDirection;
                entry.IsPopulated = true;
            }

            spans = entry.Spans;
            diagnostics = entry.Diagnostics;
            return true;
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

            return new SurfaceDebugSummary(
                totalSpans,
                floorCount,
                wallCount,
                ceilingCount,
                holeCount,
                diagnosticCount);
        }

        private bool ShouldRefreshEntry(CacheEntry entry, NavigationSurface2D surface)
        {
            if (!entry.IsPopulated || entry.Version != _version)
            {
                return true;
            }

            Transform surfaceTransform = surface.transform;
            if (entry.LastPosition != surfaceTransform.position
                || entry.LastRotation != surfaceTransform.rotation
                || entry.LastScale != surfaceTransform.lossyScale)
            {
                return true;
            }

            return entry.LastGravity != surface.EffectiveGravityDirection;
        }

        private sealed class CacheEntry
        {
            public NavigationSurface2D Surface;
            public readonly List<DirectedSurfaceSpan> Spans = new List<DirectedSurfaceSpan>(64);
            public readonly List<GeometryDiagnostic> Diagnostics = new List<GeometryDiagnostic>(8);
            public int Version;
            public bool IsPopulated;
            public Vector3 LastPosition;
            public Quaternion LastRotation;
            public Vector3 LastScale;
            public Vector2 LastGravity;

            public CacheEntry(NavigationSurface2D surface)
            {
                Surface = surface;
            }
        }
    }
}
