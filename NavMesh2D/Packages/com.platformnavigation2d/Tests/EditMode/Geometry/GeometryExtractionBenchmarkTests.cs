// Copyright (c) 2026 Tony. Licensed under the MIT License.
// Package: com.platformnavigation2d
// Purpose: Reproducible M0 baseline benchmark measuring latency and GC allocations of geometry extraction.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using PlatformNavigation2D.Core.Geometry;

namespace PlatformNavigation2D.Tests.EditMode.Geometry
{
    /// <summary>
    /// Reproducible M0 benchmark scenarios following <c>docs/qa/BenchmarkMethodology.md</c>
    /// (fixed seed, warmup pass, median/p95/p99 latency, and per-run GC allocation measurement).
    /// </summary>
    [TestFixture]
    [Category("Benchmark")]
    public sealed class GeometryExtractionBenchmarkTests
    {
        private const int BenchmarkSeed = 20260001;
        private const int OuterVertexCount = 160;
        private const int HoleVertexCount = 64;
        private const int WarmupIterations = 60;
        private const int MeasuredIterations = 500;
        private const long MaxSteadyStateBytesPerRun = 0L;

        [Test]
        public void Benchmark_ComplexPolygon224VerticesWithHole_RecordsLatencyAndZeroSteadyStateGc()
        {
            RawContourSource2D[] contours = BuildComplexPolygonWithHole(BenchmarkSeed);
            var extractor = new GeometryExtractor2D();
            var spans = new List<DirectedSurfaceSpan>(OuterVertexCount + HoleVertexCount);
            var diagnostics = new List<GeometryDiagnostic>(16);

            // Warmup: stabilize JIT and grow reusable scratch buffers before timing or GC capture.
            for (int i = 0; i < WarmupIterations; i++)
            {
                extractor.Extract(
                    ReadOnlySpan<RawBoxSource2D>.Empty,
                    contours,
                    GeometryExtractionFilter.Default,
                    ContourNormalizationOptions.Default,
                    spans,
                    diagnostics);
            }

            Assert.That(diagnostics.Count, Is.EqualTo(0));
            Assert.That(spans.Count, Is.GreaterThanOrEqualTo(100));
            GeometryInvariantAssertions.AssertAllAdr002Invariants(spans);
            GeometryInvariantAssertions.AssertClosedContourWindingAndHoleNormals(spans);

            double[] sampleMilliseconds = new double[MeasuredIterations];
            double ticksToMilliseconds = 1000.0 / Stopwatch.Frequency;

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long gcBytesBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < MeasuredIterations; i++)
            {
                long startTimestamp = Stopwatch.GetTimestamp();
                extractor.Extract(
                    ReadOnlySpan<RawBoxSource2D>.Empty,
                    contours,
                    GeometryExtractionFilter.Default,
                    ContourNormalizationOptions.Default,
                    spans,
                    diagnostics);
                long endTimestamp = Stopwatch.GetTimestamp();
                sampleMilliseconds[i] = (endTimestamp - startTimestamp) * ticksToMilliseconds;
            }

            long gcBytesAfter = GC.GetAllocatedBytesForCurrentThread();
            long totalAllocatedBytes = Math.Max(0L, gcBytesAfter - gcBytesBefore);
            long bytesPerRun = totalAllocatedBytes / MeasuredIterations;

            Array.Sort(sampleMilliseconds);
            double p50Ms = GetPercentile(sampleMilliseconds, 0.50);
            double p95Ms = GetPercentile(sampleMilliseconds, 0.95);
            double p99Ms = GetPercentile(sampleMilliseconds, 0.99);

            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "[M0_BENCHMARK] ComplexPolygon224v (seed={0}, warmup={1}, samples={2}, spans={3}): "
                + "p50={4:F4} ms, p95={5:F4} ms, p99={6:F4} ms, totalGC={7} B, gcPerRun={8} B",
                BenchmarkSeed,
                WarmupIterations,
                MeasuredIterations,
                spans.Count,
                p50Ms,
                p95Ms,
                p99Ms,
                totalAllocatedBytes,
                bytesPerRun);

            TestContext.Out.WriteLine(summary);

            Assert.That(bytesPerRun, Is.LessThanOrEqualTo(MaxSteadyStateBytesPerRun), summary);
        }

        private static RawContourSource2D[] BuildComplexPolygonWithHole(int seed)
        {
            var random = new System.Random(seed);
            Vector2[] outer = GenerateStarRing(random, OuterVertexCount, minRadius: 14f, maxRadius: 22f);
            Vector2[] hole = GenerateStarRing(random, HoleVertexCount, minRadius: 4f, maxRadius: 8f);

            Matrix4x4 transform = Matrix4x4.TRS(
                new Vector3(5f, -3f, 0f),
                Quaternion.Euler(0f, 0f, 12.5f),
                new Vector3(-1.2f, 1.1f, 1f));

            return new[]
            {
                new RawContourSource2D(sourceId: 1000, localVertices: outer, offset: new Vector2(0.5f, -0.25f), localToWorld: transform),
                new RawContourSource2D(sourceId: 1000, localVertices: hole, offset: new Vector2(0.5f, -0.25f), localToWorld: transform)
            };
        }

        private static Vector2[] GenerateStarRing(
            System.Random random,
            int vertexCount,
            float minRadius,
            float maxRadius)
        {
            Vector2[] vertices = new Vector2[vertexCount];
            double angleStep = (Math.PI * 2.0) / vertexCount;
            double radiusSpan = maxRadius - minRadius;

            for (int i = 0; i < vertexCount; i++)
            {
                double angle = i * angleStep;
                double wave = 0.5 + (0.5 * Math.Sin(angle * 7.0));
                double jitter = random.NextDouble() * 0.35;
                double radius = minRadius + (radiusSpan * Math.Min(1.0, (wave * 0.65) + jitter));
                vertices[i] = new Vector2(
                    (float)(Math.Cos(angle) * radius),
                    (float)(Math.Sin(angle) * radius));
            }

            return vertices;
        }

        private static double GetPercentile(double[] sortedValues, double percentile)
        {
            int index = (int)Math.Ceiling(percentile * sortedValues.Length) - 1;
            int clampedIndex = Math.Max(0, Math.Min(sortedValues.Length - 1, index));
            return sortedValues[clampedIndex];
        }
    }
}
