import { describe, expect, it } from "vitest";
import { SchemaRegistry } from "../src/schemas/validator.js";

describe("SchemaRegistry (v1 JSON Schemas aligned with docs/media-pipeline/Decisions.md)", () => {
  it("loads and compiles all 8 schemas under config/schemas/", () => {
    const registry = new SchemaRegistry();
    const report = registry.loadAll();

    expect(report.ok).toBe(true);
    expect(report.errors).toEqual([]);
    expect(report.loadedSchemas).toEqual([
      "capture-demo.schema.json",
      "capture-events.schema.json",
      "capture-result.schema.json",
      "evidence.schema.json",
      "resolved-timeline.schema.json",
      "run-manifest.schema.json",
      "smoke-props.schema.json",
      "storyboard.schema.json",
    ]);
  });

  it("validates Decisions.md CaptureDemoConfig and rejects wrong schemaVersion, disallowed action, or traversal", () => {
    const registry = new SchemaRegistry();
    const validDemo = {
      schemaVersion: 1,
      id: "crawler",
      sceneAsset: "Assets/MediaProduction/Scenes/CrawlerCapture.unity",
      source: "unity-gameview",
      seed: 42,
      capture: {
        width: 1920,
        height: 1080,
        fps: 60,
        frames: 600,
        warmupFrames: 120,
        audio: false,
        format: "mp4",
      },
      camera: {
        binding: "main-camera",
        mode: "fixed",
        posX: 7.5,
        posY: 2.2,
        orthographicSize: 4.8,
        disableSampleCamera: true,
      },
      actions: [
        { atFrame: 0, type: "setPathVisualizerVisible", target: "path-visualizer", visible: true },
        { atFrame: 0, type: "setDestination", actor: "crawler", target: "ceiling-goal", disableNpcBrain: true },
      ],
      expectations: [
        { id: "crawler-ceiling", event: "ceiling-contact", actor: "crawler", afterFrame: 0, beforeFrame: 500, required: true },
      ],
      screenshots: [
        { id: "crawler-ceiling", event: "ceiling-contact", atFrame: -1, offsetFrames: 12, filename: "screenshots/crawler-ceiling.png" },
      ],
    };

    expect(registry.validate("capture-demo.schema.json", validDemo).valid).toBe(true);
    expect(registry.validate("capture-demo.schema.json", { ...validDemo, schemaVersion: 2 }).valid).toBe(false);
    expect(
      registry.validate("capture-demo.schema.json", {
        ...validDemo,
        actions: [{ atFrame: 0, type: "invokeArbitraryReflectionMethod" }],
      }).valid,
    ).toBe(false);
    expect(
      registry.validate("capture-demo.schema.json", {
        ...validDemo,
        capture: { ...validDemo.capture, frames: 0 },
      }).valid,
    ).toBe(false);
    expect(
      registry.validate("capture-demo.schema.json", {
        ...validDemo,
        sceneAsset: "../outside/Evil.unity",
      }).valid,
    ).toBe(false);
  });

  it("validates Decisions.md CaptureEventsSidecar, CaptureResult, StoryboardConfig, EvidenceManifest, RunManifest, and ResolvedTimeline", () => {
    const registry = new SchemaRegistry();
    const validSha = "a".repeat(64);

    const eventsSidecar = {
      schemaVersion: 1,
      runId: "launch-001",
      demoId: "crawler",
      sceneAsset: "Assets/MediaProduction/Scenes/CrawlerCapture.unity",
      fps: 60,
      warmupFrames: 120,
      recordedFrames: 600,
      events: [
        {
          seq: 1,
          event: "ceiling-contact",
          captureFrame: 246,
          simulationTime: 4.1,
          actor: "crawler",
          posX: 7.4,
          posY: 3.85,
          normalX: 0.0,
          normalY: -1.0,
          status: "Ceiling",
          detail: "angle=180.0",
        },
      ],
    };
    expect(registry.validate("capture-events.schema.json", eventsSidecar).valid).toBe(true);

    const captureResult = {
      schemaVersion: 1,
      runId: "launch-001",
      demoId: "crawler",
      status: "pass",
      source: "unity-gameview",
      startedAtUtc: "2026-12-20T10:00:00Z",
      finishedAtUtc: "2026-12-20T10:00:14Z",
      unityVersion: "6000.3.10f1",
      recorderVersion: "5.1.8",
      sceneAsset: "Assets/MediaProduction/Scenes/CrawlerCapture.unity",
      gitCommit: "09303de0f759643f3d587de8bd9d41b7b6310232",
      outputPath: "captures/crawler.mp4",
      eventsPath: "events/crawler.events.json",
      width: 1920,
      height: 1080,
      fps: 60,
      warmupFrames: 120,
      recordedFrames: 600,
      consoleErrorsCount: 0,
      screenshots: [{ id: "crawler-ceiling", path: "screenshots/crawler-ceiling.png", captureFrame: 258, width: 1920, height: 1080 }],
      expectations: [{ id: "crawler-ceiling", event: "ceiling-contact", passed: true, actualFrame: 246, message: "" }],
      errorMessage: "",
    };
    expect(registry.validate("capture-result.schema.json", captureResult).valid).toBe(true);

    const storyboard = {
      schemaVersion: 1,
      id: "launch.en",
      language: "en-US",
      fps: 30,
      width: 1920,
      height: 1080,
      voiceModeDefault: "none",
      segments: [
        {
          id: "crawler",
          demoId: "crawler",
          sourceRange: { startEvent: "wall-contact", offsetFrames: -30, durationSeconds: 7.0 },
          timelineFrames: 210,
          title: "Floor · Wall · Ceiling",
          narrationId: "crawler",
          evidenceIds: ["crawler-contact-proof"],
          layout: "full-bleed",
          captionPosition: "bottom",
          speed: 1.0,
          speedLabel: "",
          holdEndFrames: 0,
        },
      ],
    };
    expect(registry.validate("storyboard.schema.json", storyboard).valid).toBe(true);

    const evidence = {
      schemaVersion: 1,
      generatedAtUtc: "2026-12-20T09:30:00Z",
      claims: [
        {
          id: "bench-1000-agents",
          category: "benchmark",
          headline: "1,000 agents — 0.73 ms/frame (p50)",
          sourceReportPath: "Benchmarks/results/M5_Scaling_2026-12-16.md",
          sourceCommit: "4c0b5f6",
          packageVersion: "0.1.0",
          unityVersion: "6000.3.10f1",
          environment: "Windows Editor / Mono · Intel Core i7-14700KF",
          scenario: "Steady-state KinematicSurfaceAdapter2D",
          metrics: [{ key: "agents_1000_p50_ms", label: "1,000 agents p50", value: 0.7329, unit: "ms/frame", qualifier: "steady-state" }],
          verificationStatus: "verified",
        },
      ],
    };
    expect(registry.validate("evidence.schema.json", evidence).valid).toBe(true);

    const runManifest = {
      schemaVersion: 1,
      runId: "launch-001",
      createdAtUtc: "2026-12-20T10:00:00Z",
      updatedAtUtc: "2026-12-20T10:05:12Z",
      status: "qa_pending",
      project: { gitCommit: "09303de0f759643f3d587de8bd9d41b7b6310232", dirty: false, packageVersion: "0.1.0", unityVersion: "6000.3.10f1" },
      toolchain: { node: "20.17.0", recorder: "5.1.8", remotion: "4.0.550", ffmpeg: "9.1", ffprobe: "9.1" },
      configHashes: { storyboard: validSha, narration: validSha, evidence: validSha },
      captures: [
        {
          demoId: "crawler",
          path: "captures/crawler.mp4",
          sha256: validSha,
          source: "unity-gameview",
          width: 1920,
          height: 1080,
          fps: 60,
          frameCount: 600,
          eventsPath: "events/crawler.events.json",
          resultPath: "results/crawler.result.json",
          status: "pass",
        },
      ],
      evidencePath: "evidence/v0.1.0.json",
      timelinePath: "timeline.resolved.json",
      outputs: [
        {
          id: "linkedin-silent",
          kind: "mp4",
          root: "output",
          path: "NavMesh2D_LinkedIn_EN_Silent.mp4",
          sha256: validSha,
          bytes: 18420190,
          width: 1920,
          height: 1080,
          fps: 30,
          frameCount: 1740,
          durationSec: 58.0,
        },
      ],
      qa: { status: "pending", root: "output", reportPath: "qa/report.json", contactSheetPath: "qa/contact-sheet.png" },
      approval: { status: "pending", reviewer: "", approvedAtUtc: "", outputsDigestSha256: "" },
    };
    expect(registry.validate("run-manifest.schema.json", runManifest).valid).toBe(true);

    // Reject path traversal in RunManifest outputs
    const traversalManifest = {
      ...runManifest,
      outputs: [{ ...runManifest.outputs[0], path: "../output/escape.mp4" }],
    };
    expect(registry.validate("run-manifest.schema.json", traversalManifest).valid).toBe(false);

    const resolvedTimeline = {
      schemaVersion: 1,
      runId: "launch-001",
      storyboardId: "launch.en",
      fps: 30,
      width: 1920,
      height: 1080,
      totalFrames: 1740,
      voiceMode: "none",
      segments: [
        {
          id: "crawler",
          demoId: "crawler",
          startFrame: 570,
          endFrame: 780,
          sourcePath: "_staging/launch-001/crawler.mp4",
          sourceKind: "video",
          sourceFps: 60,
          sourceInFrame: 88,
          sourceOutFrame: 508,
          speed: 1.0,
          speedLabel: "",
          holdEndFrames: 0,
          title: "Floor · Wall · Ceiling",
          layout: "full-bleed",
          captionPosition: "bottom",
          evidenceIds: [],
        },
      ],
      captions: [
        {
          id: "crawler-1",
          segmentId: "crawler",
          startFrame: 576,
          endFrame: 774,
          startMs: 19200,
          endMs: 25800,
          text: "Navigation is not limited to the ground.",
        },
      ],
      audioTracks: [],
      evidence: [],
    };
    expect(registry.validate("resolved-timeline.schema.json", resolvedTimeline).valid).toBe(true);
  });

  it("enforces max 2 caption lines and strict props in smoke-props.schema.json", () => {
    const registry = new SchemaRegistry();
    const validProps = {
      schemaVersion: 1,
      fixtureLabel: "TEST FIXTURE",
      sourceClipPublicPath: "_staging/p0-smoke/fixture_60fps.mp4",
      sourceFps: 60,
      outputFps: 30,
      durationInFrames: 90,
      title: "Platform Navigation 2D",
      subtitle: "Smoke test",
      captionLines: ["Line 1", "Line 2"],
      benchmarkCard: {
        verified: true,
        heading: "Release Benchmark",
        primaryMetric: "0.73 ms/frame",
        secondaryMetric: "0 B GC/frame",
        environment: "Unity 6000.3.10f1",
        sourceNote: "Benchmarks/results/M5_Scaling_2026-12-16.md",
      },
    };

    expect(registry.validate("smoke-props.schema.json", validProps).valid).toBe(true);
    expect(registry.validate("smoke-props.schema.json", { ...validProps, captionLines: ["1", "2", "3"] }).valid).toBe(false);
    expect(registry.validate("smoke-props.schema.json", { ...validProps, unexpectedField: true }).valid).toBe(false);
  });
});
