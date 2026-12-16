// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Merges abutting CompositeCollider2D Polygons sub-paths by cancelling opposing shared half-edges.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlatformNavigation2D.Core.Geometry
{
    /// <summary>
    /// Internal deterministic half-edge cancellation pass for <c>CompositeCollider2D.GeometryType.Polygons</c>
    /// sub-polygons sharing the same <c>SourceId</c> (see ADR-004 section 3.1.2).
    /// </summary>
    internal sealed class CompositeEdgeCanceller
    {
        private const int MinLoopVertices = 3;
        private const float DirectionEpsilonSquared = 1e-12f;

        private static readonly Comparison<Vector2> VectorComparison = CompareVector2;
        private static readonly Comparison<SplitCandidate> SplitComparison = CompareSplitCandidate;
        private static readonly Comparison<DirectedHalfEdge> HalfEdgeComparison = CompareHalfEdge;

        private readonly List<Vector2> _rawVertices = new List<Vector2>();
        private readonly List<Vector2> _canonicalVertices = new List<Vector2>();
        private readonly List<SplitCandidate> _splitCandidates = new List<SplitCandidate>();
        private readonly List<DirectedHalfEdge> _halfEdges = new List<DirectedHalfEdge>();
        private readonly List<bool> _edgeCancelled = new List<bool>();
        private readonly List<bool> _edgeUsed = new List<bool>();
        private readonly List<int> _inDegrees = new List<int>();
        private readonly List<int> _outDegrees = new List<int>();
        private readonly List<int> _loopVertexIds = new List<int>();

        internal void CancelAndStitchLoops(
            IReadOnlyList<List<Vector2>> subPolygons,
            float vertexMergeEpsilon,
            int sourceId,
            List<List<Vector2>> stitchedLoops,
            List<GeometryDiagnostic> diagnostics)
        {
            ResetScratch();

            float epsilon = Mathf.Max(vertexMergeEpsilon, 1e-5f);
            float epsilonSquared = epsilon * epsilon;

            BuildCanonicalVertexTable(subPolygons, epsilonSquared);
            if (_canonicalVertices.Count < MinLoopVertices)
            {
                return;
            }

            BuildSplitHalfEdges(subPolygons, epsilonSquared);
            CancelOpposingHalfEdges();
            StitchBoundaryLoops(sourceId, stitchedLoops, diagnostics);
        }

        private void ResetScratch()
        {
            _rawVertices.Clear();
            _canonicalVertices.Clear();
            _splitCandidates.Clear();
            _halfEdges.Clear();
            _edgeCancelled.Clear();
            _edgeUsed.Clear();
            _inDegrees.Clear();
            _outDegrees.Clear();
            _loopVertexIds.Clear();
        }

        private void BuildCanonicalVertexTable(
            IReadOnlyList<List<Vector2>> subPolygons,
            float epsilonSquared)
        {
            for (int p = 0; p < subPolygons.Count; p++)
            {
                List<Vector2> polygon = subPolygons[p];
                for (int i = 0; i < polygon.Count; i++)
                {
                    _rawVertices.Add(polygon[i]);
                }
            }

            // Sort raw vertices lexicographically prior to clustering so canonical vertex ids
            // are independent of sub-polygon ordering.
            _rawVertices.Sort(VectorComparison);

            for (int i = 0; i < _rawVertices.Count; i++)
            {
                Vector2 candidate = _rawVertices[i];
                if (FindCanonicalVertexId(candidate, epsilonSquared) < 0)
                {
                    _canonicalVertices.Add(candidate);
                }
            }
        }

        private int FindCanonicalVertexId(Vector2 point, float epsilonSquared)
        {
            int bestIndex = -1;
            float bestDistanceSquared = epsilonSquared;

            for (int i = 0; i < _canonicalVertices.Count; i++)
            {
                float distanceSquared = (_canonicalVertices[i] - point).sqrMagnitude;
                if (distanceSquared <= bestDistanceSquared)
                {
                    bestDistanceSquared = distanceSquared;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private void BuildSplitHalfEdges(
            IReadOnlyList<List<Vector2>> subPolygons,
            float epsilonSquared)
        {
            for (int p = 0; p < subPolygons.Count; p++)
            {
                List<Vector2> polygon = subPolygons[p];
                if (polygon.Count < MinLoopVertices)
                {
                    continue;
                }

                // Orient every convex sub-polygon CCW so shared interior seams always appear
                // as opposite half-edges (u -> v) and (v -> u).
                bool isClockwise = ComputeSignedArea(polygon) < 0f;
                int count = polygon.Count;

                for (int i = 0; i < count; i++)
                {
                    int startIndex = isClockwise ? (count - 1 - i) : i;
                    int endIndex = isClockwise
                        ? (startIndex - 1 + count) % count
                        : (startIndex + 1) % count;

                    int startVid = FindCanonicalVertexId(polygon[startIndex], epsilonSquared);
                    int endVid = FindCanonicalVertexId(polygon[endIndex], epsilonSquared);
                    if (startVid < 0 || endVid < 0 || startVid == endVid)
                    {
                        continue;
                    }

                    EmitSplitHalfEdges(startVid, endVid, epsilonSquared);
                }
            }

            _halfEdges.Sort(HalfEdgeComparison);
        }

        private void EmitSplitHalfEdges(int startVid, int endVid, float epsilonSquared)
        {
            Vector2 startPoint = _canonicalVertices[startVid];
            Vector2 endPoint = _canonicalVertices[endVid];
            Vector2 delta = endPoint - startPoint;
            float lengthSquared = delta.sqrMagnitude;
            if (lengthSquared <= DirectionEpsilonSquared)
            {
                return;
            }

            // Insert any canonical vertex lying strictly on this edge to resolve T-junctions
            // between differently sized convex sub-polygons (see ADR-004 section 3.1.2).
            _splitCandidates.Clear();

            for (int vid = 0; vid < _canonicalVertices.Count; vid++)
            {
                if (vid == startVid || vid == endVid)
                {
                    continue;
                }

                Vector2 point = _canonicalVertices[vid];
                float t = Vector2.Dot(point - startPoint, delta) / lengthSquared;
                if (t <= 0f || t >= 1f)
                {
                    continue;
                }

                Vector2 projected = new Vector2(
                    startPoint.x + (delta.x * t),
                    startPoint.y + (delta.y * t));
                if ((point - projected).sqrMagnitude <= epsilonSquared)
                {
                    _splitCandidates.Add(new SplitCandidate(vid, t));
                }
            }

            if (_splitCandidates.Count == 0)
            {
                _halfEdges.Add(new DirectedHalfEdge(startVid, endVid));
                return;
            }

            _splitCandidates.Sort(SplitComparison);
            int previousVid = startVid;

            for (int i = 0; i < _splitCandidates.Count; i++)
            {
                int currentVid = _splitCandidates[i].VertexId;
                if (currentVid != previousVid)
                {
                    _halfEdges.Add(new DirectedHalfEdge(previousVid, currentVid));
                    previousVid = currentVid;
                }
            }

            if (previousVid != endVid)
            {
                _halfEdges.Add(new DirectedHalfEdge(previousVid, endVid));
            }
        }

        private void CancelOpposingHalfEdges()
        {
            int count = _halfEdges.Count;
            for (int i = 0; i < count; i++)
            {
                _edgeCancelled.Add(false);
            }

            for (int i = 0; i < count; i++)
            {
                if (_edgeCancelled[i])
                {
                    continue;
                }

                DirectedHalfEdge edge = _halfEdges[i];
                for (int j = i + 1; j < count; j++)
                {
                    if (_edgeCancelled[j])
                    {
                        continue;
                    }

                    DirectedHalfEdge candidate = _halfEdges[j];
                    if (candidate.StartVid == edge.EndVid && candidate.EndVid == edge.StartVid)
                    {
                        _edgeCancelled[i] = true;
                        _edgeCancelled[j] = true;
                        break;
                    }
                }
            }
        }

        private void StitchBoundaryLoops(
            int sourceId,
            List<List<Vector2>> stitchedLoops,
            List<GeometryDiagnostic> diagnostics)
        {
            int vertexCount = _canonicalVertices.Count;
            for (int i = 0; i < vertexCount; i++)
            {
                _inDegrees.Add(0);
                _outDegrees.Add(0);
            }

            int edgeCount = _halfEdges.Count;
            for (int i = 0; i < edgeCount; i++)
            {
                bool cancelled = _edgeCancelled[i];
                _edgeUsed.Add(cancelled);
                if (!cancelled)
                {
                    DirectedHalfEdge edge = _halfEdges[i];
                    _outDegrees[edge.StartVid]++;
                    _inDegrees[edge.EndVid]++;
                }
            }

            bool hasUnresolvedSeam = false;
            Vector2 seamPosition = Vector2.zero;

            for (int v = 0; v < vertexCount; v++)
            {
                if (_inDegrees[v] != _outDegrees[v])
                {
                    hasUnresolvedSeam = true;
                    seamPosition = _canonicalVertices[v];
                    break;
                }
            }

            for (int i = 0; i < edgeCount; i++)
            {
                if (_edgeUsed[i])
                {
                    continue;
                }

                if (TryTraceLoop(i, out Vector2 stuckPosition))
                {
                    var loop = new List<Vector2>(_loopVertexIds.Count);
                    for (int k = 0; k < _loopVertexIds.Count; k++)
                    {
                        loop.Add(_canonicalVertices[_loopVertexIds[k]]);
                    }

                    stitchedLoops.Add(loop);
                }
                else
                {
                    hasUnresolvedSeam = true;
                    seamPosition = stuckPosition;
                }
            }

            if (hasUnresolvedSeam && diagnostics != null)
            {
                diagnostics.Add(new GeometryDiagnostic(
                    GeometryDiagnosticCode.UnresolvedCompositeSeam,
                    GeometryDiagnosticSeverity.Warning,
                    sourceId,
                    seamPosition,
                    "Composite Polygons mode left unresolved seam(s); prefer CompositeCollider2D.GeometryType.Outlines."));
            }
        }

        private bool TryTraceLoop(int startEdgeIndex, out Vector2 stuckPosition)
        {
            _loopVertexIds.Clear();
            DirectedHalfEdge firstEdge = _halfEdges[startEdgeIndex];
            _edgeUsed[startEdgeIndex] = true;

            int loopStartVid = firstEdge.StartVid;
            int previousVid = firstEdge.StartVid;
            int currentVid = firstEdge.EndVid;
            _loopVertexIds.Add(loopStartVid);

            int maxSteps = _halfEdges.Count + 1;
            int steps = 0;

            while (currentVid != loopStartVid && steps < maxSteps)
            {
                _loopVertexIds.Add(currentVid);
                int nextEdgeIndex = SelectNextOutgoingEdge(previousVid, currentVid);
                if (nextEdgeIndex < 0)
                {
                    stuckPosition = _canonicalVertices[currentVid];
                    return false;
                }

                _edgeUsed[nextEdgeIndex] = true;
                previousVid = currentVid;
                currentVid = _halfEdges[nextEdgeIndex].EndVid;
                steps++;
            }

            stuckPosition = _canonicalVertices[currentVid];
            return currentVid == loopStartVid && _loopVertexIds.Count >= MinLoopVertices;
        }

        private int SelectNextOutgoingEdge(int previousVid, int currentVid)
        {
            Vector2 currentPoint = _canonicalVertices[currentVid];
            Vector2 reverseIncoming = _canonicalVertices[previousVid] - currentPoint;
            float incomingAngle = Mathf.Atan2(reverseIncoming.y, reverseIncoming.x);

            int bestEdgeIndex = -1;
            float smallestClockwiseSweep = float.MaxValue;

            for (int i = 0; i < _halfEdges.Count; i++)
            {
                if (_edgeUsed[i] || _halfEdges[i].StartVid != currentVid)
                {
                    continue;
                }

                Vector2 outgoing = _canonicalVertices[_halfEdges[i].EndVid] - currentPoint;
                float outgoingAngle = Mathf.Atan2(outgoing.y, outgoing.x);

                // Smallest clockwise sweep from -incomingDir hugs the solid on the left,
                // cleanly separating loops that meet at a pinch corner without self-crossing.
                float clockwiseSweep = incomingAngle - outgoingAngle;
                if (clockwiseSweep <= 0f)
                {
                    clockwiseSweep += Mathf.PI * 2f;
                }

                if (clockwiseSweep < smallestClockwiseSweep)
                {
                    smallestClockwiseSweep = clockwiseSweep;
                    bestEdgeIndex = i;
                }
            }

            return bestEdgeIndex;
        }

        private static float ComputeSignedArea(List<Vector2> vertices)
        {
            double doubledArea = 0.0;
            int count = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                Vector2 current = vertices[i];
                Vector2 next = vertices[(i + 1) % count];
                doubledArea += ((double)current.x * next.y) - ((double)next.x * current.y);
            }

            return (float)(doubledArea * 0.5);
        }

        private static int CompareVector2(Vector2 a, Vector2 b)
        {
            int cmp = a.x.CompareTo(b.x);
            return cmp != 0 ? cmp : a.y.CompareTo(b.y);
        }

        private static int CompareSplitCandidate(SplitCandidate a, SplitCandidate b)
        {
            int cmp = a.ParameterT.CompareTo(b.ParameterT);
            return cmp != 0 ? cmp : a.VertexId.CompareTo(b.VertexId);
        }

        private static int CompareHalfEdge(DirectedHalfEdge a, DirectedHalfEdge b)
        {
            int cmp = a.StartVid.CompareTo(b.StartVid);
            return cmp != 0 ? cmp : a.EndVid.CompareTo(b.EndVid);
        }

        private readonly struct SplitCandidate
        {
            public int VertexId { get; }
            public float ParameterT { get; }

            public SplitCandidate(int vertexId, float parameterT)
            {
                VertexId = vertexId;
                ParameterT = parameterT;
            }
        }

        private readonly struct DirectedHalfEdge
        {
            public int StartVid { get; }
            public int EndVid { get; }

            public DirectedHalfEdge(int startVid, int endVid)
            {
                StartVid = startVid;
                EndVid = endVid;
            }
        }
    }
}
