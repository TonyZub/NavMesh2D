import { describe, expect, it } from "vitest";
import {
  buildBenchmarkCardPropsFromEvidence,
  buildVerifiedEvidenceManifest,
  type EvidenceManifest,
} from "../src/manifest/evidence.js";
import {
  computeOutputsDigest,
  invalidateApprovalIfChanged,
  type RunManifest,
} from "../src/manifest/runManifest.js";
import { validateSrtContent } from "../src/stages/qa.js";
import { validateTimelineInvariants, type ResolvedTimeline } from "../src/timeline/compiler.js";

describe("EvidenceReader, Approval Invalidation, SRT & Timeline Invariants", () => {
  it("parses real verified benchmark and test claims from Benchmarks/ and Decisions.md", () => {
    const manifest = buildVerifiedEvidenceManifest();
    expect(manifest.claims.length).toBeGreaterThanOrEqual(2);

    const bench = manifest.claims.find((c) => c.id === "bench-1000-agents");
    const tests = manifest.claims.find((c) => c.id === "qa-automated-tests");
    expect(bench?.verificationStatus).toBe("verified");
    expect(tests?.verificationStatus).toBe("verified");

    const card = buildBenchmarkCardPropsFromEvidence(manifest);
    expect(card.verified).toBe(true);
    expect(card.primaryMetric).toContain("0.73 ms/frame");
    expect(card.secondaryMetric).toContain("0.84 ms");
    expect(card.secondaryMetric).toContain("0 B GC/frame");
    expect(card.tertiaryMetric).toContain("1.17 ms");
    expect(card.testsLine).toContain("134 automated EditMode + PlayMode tests passing");
  });

  it("refuses to expose numeric benchmark metrics when verificationStatus is not verified", () => {
    const unverifiedManifest: EvidenceManifest = {
      schemaVersion: 1,
      generatedAtUtc: new Date().toISOString(),
      claims: [
        {
          id: "bench-1000-agents",
          category: "benchmark",
          headline: "Unverified claim",
          sourceReportPath: "Benchmarks/results/M5_Scaling_2026-12-16.md",
          sourceCommit: "4c0b5f6",
          packageVersion: "0.1.0",
          unityVersion: "6000.3.10f1",
          environment: "Windows",
          scenario: "test",
          metrics: [{ key: "agents_1000_p50_ms", label: "p50", value: 0.7329, unit: "ms/frame" }],
          verificationStatus: "unverified",
        },
      ],
    };

    const card = buildBenchmarkCardPropsFromEvidence(unverifiedManifest);
    expect(card.verified).toBe(false);
    expect(card.primaryMetric).toBe("");
    expect(card.secondaryMetric).toBe("");
    expect(card.warnings.length).toBeGreaterThan(0);
  });

  it("resets human approval automatically whenever outputs digest changes", () => {
    const outputs = [
      {
        id: "linkedin-silent",
        kind: "mp4" as const,
        root: "output" as const,
        path: "NavMesh2D_LinkedIn_EN_Silent.mp4",
        sha256: "a".repeat(64),
        bytes: 1000,
      },
    ];
    const digest = computeOutputsDigest(outputs);

    const manifest: RunManifest = {
      schemaVersion: 1,
      runId: "test-run",
      createdAtUtc: "2026-12-20T00:00:00Z",
      updatedAtUtc: "2026-12-20T00:00:00Z",
      status: "approved",
      project: { gitCommit: "abcdef1", dirty: false, packageVersion: "0.1.0", unityVersion: "6000.3.10f1" },
      toolchain: { node: "20.17.0", remotion: "4.0.550", ffmpeg: "9.1", ffprobe: "9.1" },
      captures: [],
      outputs,
      qa: { status: "pass", root: "output", reportPath: "qa/report.json" },
      approval: {
        status: "approved",
        reviewer: "TonyZub",
        approvedAtUtc: "2026-12-20T00:00:00Z",
        outputsDigestSha256: digest,
      },
    };

    // Unchanged outputs -> approval remains valid
    expect(invalidateApprovalIfChanged(manifest)).toBe(false);
    expect(manifest.approval.status).toBe("approved");

    // Mutate output hash -> approval must reset to pending
    manifest.outputs[0]!.sha256 = "b".repeat(64);
    expect(invalidateApprovalIfChanged(manifest)).toBe(true);
    expect(manifest.approval.status).toBe("pending");
    expect(manifest.approval.reviewer).toBe("");
    expect(manifest.status).toBe("qa_pending");
  });

  it("validates SRT ordering and rejects overlapping cues or >2 caption lines", () => {
    const goodSrt = `1
00:00:00,200 --> 00:00:03,800
I built a navigation framework
for 2D platformers in Unity.

2
00:00:04,200 --> 00:00:10,800
It turns collider geometry into a baked graph.
`;
    expect(validateSrtContent(goodSrt).ok).toBe(true);

    const overlappingSrt = `1
00:00:00,200 --> 00:00:05,000
First cue

2
00:00:04,000 --> 00:00:08,000
Overlapping cue
`;
    expect(validateSrtContent(overlappingSrt).ok).toBe(false);

    const threeLineSrt = `1
00:00:00,200 --> 00:00:03,000
Line one
Line two
Line three
`;
    expect(validateSrtContent(threeLineSrt).ok).toBe(false);
  });

  it("detects gaps and overlaps in ResolvedTimeline segments", () => {
    const validTimeline: ResolvedTimeline = {
      schemaVersion: 1,
      runId: "tl-test",
      storyboardId: "launch.en",
      fps: 30,
      width: 1920,
      height: 1080,
      totalFrames: 180,
      voiceMode: "none",
      segments: [
        {
          id: "s1",
          demoId: "hook",
          startFrame: 0,
          endFrame: 90,
          sourcePath: "_staging/tl-test/hook.mp4",
          sourceKind: "video",
          sourceFps: 60,
          sourceInFrame: 0,
          sourceOutFrame: 180,
          speed: 1,
          speedLabel: "",
          holdEndFrames: 0,
          title: "Hook",
          layout: "full-bleed",
          captionPosition: "bottom",
          evidenceIds: [],
        },
        {
          id: "s2",
          demoId: "crawler",
          startFrame: 90,
          endFrame: 180,
          sourcePath: "_staging/tl-test/crawler.mp4",
          sourceKind: "video",
          sourceFps: 60,
          sourceInFrame: 0,
          sourceOutFrame: 180,
          speed: 1,
          speedLabel: "",
          holdEndFrames: 0,
          title: "Crawler",
          layout: "full-bleed",
          captionPosition: "bottom",
          evidenceIds: [],
        },
      ],
      captions: [
        { id: "c1", segmentId: "s1", startFrame: 6, endFrame: 84, startMs: 200, endMs: 2800, text: "Hook" },
        { id: "c2", segmentId: "s2", startFrame: 96, endFrame: 174, startMs: 3200, endMs: 5800, text: "Crawler" },
      ],
      audioTracks: [],
      evidence: [],
    };

    expect(validateTimelineInvariants(validTimeline)).toEqual([]);

    const gapped: ResolvedTimeline = {
      ...validTimeline,
      segments: [
        validTimeline.segments[0]!,
        { ...validTimeline.segments[1]!, startFrame: 95 },
      ],
    };
    expect(validateTimelineInvariants(gapped).length).toBeGreaterThan(0);
  });
});
