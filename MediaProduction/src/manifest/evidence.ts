import fs from "node:fs";
import path from "node:path";
import { getProjectPaths } from "../config/paths.js";
import { SchemaRegistry } from "../schemas/validator.js";

export interface EvidenceMetric {
  key: string;
  label: string;
  value: number;
  unit: string;
  qualifier?: string;
}

export interface EvidenceClaim {
  id: string;
  category: "benchmark" | "tests" | "feature" | "memory";
  headline: string;
  sourceReportPath: string;
  sourceCommit: string;
  packageVersion: string;
  unityVersion: string;
  environment: string;
  scenario: string;
  metrics: EvidenceMetric[];
  verificationStatus: "verified" | "stale" | "unverified";
}

export interface EvidenceManifest {
  schemaVersion: 1;
  generatedAtUtc: string;
  claims: EvidenceClaim[];
}

export interface ResolvedBenchmarkCardData {
  verified: boolean;
  heading: string;
  primaryMetric: string;
  secondaryMetric: string;
  tertiaryMetric: string;
  testsLine: string;
  environment: string;
  sourceNote: string;
  warnings: string[];
}

function parseNumberMatch(text: string, regex: RegExp): number | null {
  const match = text.match(regex);
  if (!match?.[1]) {
    return null;
  }
  const value = Number(match[1].replace(/,/g, ""));
  return Number.isFinite(value) ? value : null;
}

function parseStringMatch(text: string, regex: RegExp): string | null {
  const match = text.match(regex);
  return match?.[1]?.trim() || null;
}

/**
 * Reads and verifies benchmark & QA evidence directly from repository reports:
 * - Benchmarks/results/M5_Scaling_2026-12-16.md
 * - docs/media-pipeline/Decisions.md
 * Never fabricates metrics: missing or unparseable values produce verificationStatus = "unverified".
 */
export function buildVerifiedEvidenceManifest(mediaRootOverride?: string): EvidenceManifest {
  const paths = getProjectPaths(mediaRootOverride);
  const benchmarkRel = "Benchmarks/results/M5_Scaling_2026-12-16.md";
  const decisionsRel = "docs/media-pipeline/Decisions.md";
  const benchmarkAbs = path.join(paths.repoRoot, benchmarkRel);
  const decisionsAbs = path.join(paths.repoRoot, decisionsRel);

  const claims: EvidenceClaim[] = [];

  // 1. Parse M5 Scaling Benchmark Report
  if (fs.existsSync(benchmarkAbs)) {
    const md = fs.readFileSync(benchmarkAbs, "utf-8");

    const commit = parseStringMatch(md, /Base Commit SHA[^`]*`([0-9a-f]{7,40})`/i);
    const unityVersion = parseStringMatch(md, /Unity Version:\*\*\s*`([^`]+)`/i);
    const hardware = parseStringMatch(md, /Hardware:\*\*\s*`([^`]+)`/i);

    // Table row: | **1000** | `0.7329` | `0.8405` | `1.0531` | `0.73 µs` | **`0 B` (`0 B/frame`)** | `4.40%` |
    const scalingRow = md.match(
      /\|\s*\*\*1000\*\*\s*\|\s*`([\d.]+)`\s*\|\s*`([\d.]+)`\s*\|\s*`([\d.]+)`\s*\|\s*`[^`]+`\s*\|\s*\*\*`(\d+)\s*B`/,
    );
    const p50 = scalingRow?.[1] ? Number(scalingRow[1]) : null;
    const p95 = scalingRow?.[2] ? Number(scalingRow[2]) : null;
    const p99 = scalingRow?.[3] ? Number(scalingRow[3]) : null;
    const gcBytes = scalingRow?.[4] ? Number(scalingRow[4]) : null;

    // Burst row: Scheduled peak and Immediate peak
    const burstScheduledPeak = parseNumberMatch(
      md,
      /\*\*`Scheduled`\*\*[^\n]*\*\*`([\d.]+)`\*\*\s*\|\s*\*\*`([\d.]+)×`\*\*/,
    );
    const burstImmediatePeak = parseNumberMatch(md, /\*\*`Immediate`\*\*[^\n]*\*\*`([\d.]+)`\*\*/);
    const spikeReduction = parseNumberMatch(md, /spikeReduction=([\d.]+)x/);

    const allParsed =
      commit !== null &&
      unityVersion !== null &&
      hardware !== null &&
      p50 !== null &&
      p95 !== null &&
      p99 !== null &&
      gcBytes !== null &&
      burstScheduledPeak !== null &&
      burstImmediatePeak !== null;

    const metrics: EvidenceMetric[] = [];
    if (p50 !== null) {
      metrics.push({
        key: "agents_1000_p50_ms",
        label: "1,000 agents p50",
        value: p50,
        unit: "ms/frame",
        qualifier: "steady-state",
      });
    }
    if (p95 !== null) {
      metrics.push({
        key: "agents_1000_p95_ms",
        label: "1,000 agents p95",
        value: p95,
        unit: "ms/frame",
        qualifier: "steady-state",
      });
    }
    if (p99 !== null) {
      metrics.push({
        key: "agents_1000_p99_ms",
        label: "1,000 agents p99",
        value: p99,
        unit: "ms/frame",
        qualifier: "steady-state",
      });
    }
    if (gcBytes !== null) {
      metrics.push({
        key: "agents_1000_gc_bytes",
        label: "Steady-state GC Alloc",
        value: gcBytes,
        unit: "B/frame",
        qualifier: "steady-state",
      });
    }
    if (burstScheduledPeak !== null) {
      metrics.push({
        key: "burst_500_scheduled_peak_ms",
        label: "500-query Scheduled burst peak",
        value: burstScheduledPeak,
        unit: "ms",
        qualifier:
          burstImmediatePeak !== null && spikeReduction !== null
            ? `vs ${burstImmediatePeak.toFixed(2)} ms Immediate (${spikeReduction.toFixed(2)}x)`
            : "Scheduled mode (32/frame)",
      });
    }

    const shortCpu = hardware?.includes("i7-14700KF") ? "i7-14700KF" : (hardware ?? "unknown");
    claims.push({
      id: "bench-1000-agents",
      category: "benchmark",
      headline:
        p50 !== null ? `1,000 agents — ${p50.toFixed(2)} ms/frame (p50)` : "1,000-agent benchmark (unverified)",
      sourceReportPath: benchmarkRel,
      sourceCommit: commit ?? "unknown",
      packageVersion: "0.1.0",
      unityVersion: unityVersion ?? "unknown",
      environment: `Unity ${unityVersion ?? "unknown"} · Windows Editor / Mono · ${shortCpu}`,
      scenario: "Steady-state KinematicSurfaceAdapter2D (no Rigidbody2D), 90 warmup / 180 measured frames",
      metrics,
      verificationStatus: allParsed ? "verified" : "unverified",
    });
  } else {
    claims.push({
      id: "bench-1000-agents",
      category: "benchmark",
      headline: "Benchmark report unavailable",
      sourceReportPath: benchmarkRel,
      sourceCommit: "0000000",
      packageVersion: "0.1.0",
      unityVersion: "unknown",
      environment: "unknown",
      scenario: "Source report missing",
      metrics: [],
      verificationStatus: "unverified",
    });
  }

  // 2. Parse QA automated tests count from Decisions.md
  if (fs.existsSync(decisionsAbs)) {
    const md = fs.readFileSync(decisionsAbs, "utf-8");
    const testMatch = md.match(/`(\d+)\/(\d+)`\s*PASS\s*\(`(\d+)`\s*EditMode\s*\+\s*`(\d+)`\s*PlayMode\)/);
    const totalTests = testMatch?.[1] ? Number(testMatch[1]) : null;
    const editTests = testMatch?.[3] ? Number(testMatch[3]) : null;
    const playTests = testMatch?.[4] ? Number(testMatch[4]) : null;
    const qaCommit = parseStringMatch(md, /Showcase_FPS_Drops_Investigation\.md[^\n]*`([0-9a-f]{7,40})`/);

    const parsedOk =
      totalTests !== null &&
      editTests !== null &&
      playTests !== null &&
      editTests + playTests === totalTests &&
      qaCommit !== null;

    claims.push({
      id: "qa-automated-tests",
      category: "tests",
      headline:
        totalTests !== null
          ? `${totalTests} automated EditMode + PlayMode tests passing`
          : "Automated tests count unverified",
      sourceReportPath: decisionsRel,
      sourceCommit: qaCommit ?? "0000000",
      packageVersion: "0.1.0",
      unityVersion: "6000.3.10f1",
      environment: "Unity 6000.3.10f1 Test Runner (WindowsEditor, Mono)",
      scenario:
        editTests !== null && playTests !== null
          ? `${editTests} EditMode + ${playTests} PlayMode, 0 console errors/warnings`
          : "Unverified test breakdown",
      metrics:
        totalTests !== null
          ? [
              {
                key: "tests_total",
                label: "Automated tests passing",
                value: totalTests,
                unit: "tests",
                qualifier:
                  editTests !== null && playTests !== null ? `${editTests} EditMode + ${playTests} PlayMode` : "",
              },
            ]
          : [],
      verificationStatus: parsedOk ? "verified" : "unverified",
    });
  }

  const manifest: EvidenceManifest = {
    schemaVersion: 1,
    generatedAtUtc: new Date().toISOString(),
    claims,
  };

  const registry = new SchemaRegistry(paths.schemasDir);
  const validation = registry.validate("evidence.schema.json", manifest);
  if (!validation.valid) {
    throw new Error(`Generated EvidenceManifest failed schema validation: ${validation.errors.join("; ")}`);
  }

  return manifest;
}

/**
 * Formats verified EvidenceManifest claims into presentation props for BenchmarkCard.
 * Strictly refuses to expose numeric metrics if verificationStatus !== "verified".
 */
export function buildBenchmarkCardPropsFromEvidence(manifest: EvidenceManifest): ResolvedBenchmarkCardData {
  const warnings: string[] = [];
  const benchClaim = manifest.claims.find((c) => c.id === "bench-1000-agents");
  const testsClaim = manifest.claims.find((c) => c.id === "qa-automated-tests");

  if (!benchClaim || benchClaim.verificationStatus !== "verified") {
    warnings.push("bench-1000-agents claim is missing or not verified; numeric metrics omitted.");
    return {
      verified: false,
      heading: "Release Benchmark",
      primaryMetric: "",
      secondaryMetric: "",
      tertiaryMetric: "",
      testsLine: "",
      environment: "",
      sourceNote: "",
      warnings,
    };
  }

  const metric = (key: string) => benchClaim.metrics.find((m) => m.key === key);
  const p50 = metric("agents_1000_p50_ms")?.value;
  const p95 = metric("agents_1000_p95_ms")?.value;
  const gc = metric("agents_1000_gc_bytes")?.value;
  const burst = metric("burst_500_scheduled_peak_ms")?.value;

  if (p50 === undefined || p95 === undefined || gc === undefined) {
    warnings.push("Incomplete benchmark metrics; omitting numbers.");
    return {
      verified: false,
      heading: "Release Benchmark",
      primaryMetric: "",
      secondaryMetric: "",
      tertiaryMetric: "",
      testsLine: "",
      environment: "",
      sourceNote: "",
      warnings,
    };
  }

  const testsTotal =
    testsClaim?.verificationStatus === "verified"
      ? testsClaim.metrics.find((m) => m.key === "tests_total")?.value
      : undefined;

  return {
    verified: true,
    heading: `Release Benchmark (v${benchClaim.packageVersion})`,
    primaryMetric: `1,000 agents — ${p50.toFixed(2)} ms/frame (p50)`,
    secondaryMetric: `p95: ${p95.toFixed(2)} ms · ${gc} B GC/frame (steady-state)`,
    tertiaryMetric: burst !== undefined ? `500-query Scheduled burst: ${burst.toFixed(2)} ms peak` : "",
    testsLine:
      testsTotal !== undefined ? `${testsTotal} automated EditMode + PlayMode tests passing` : "",
    environment: benchClaim.environment,
    sourceNote: `Source: v${benchClaim.packageVersion} release benchmark (${benchClaim.sourceReportPath}, ${benchClaim.sourceCommit})`,
    warnings,
  };
}
