import { describe, expect, it } from "vitest";
import { SchemaRegistry } from "../src/schemas/validator.js";

describe("SchemaRegistry (v1 JSON Schemas)", () => {
  it("loads and compiles all schemas under config/schemas/", () => {
    const registry = new SchemaRegistry();
    const report = registry.loadAll();

    expect(report.ok).toBe(true);
    expect(report.errors).toEqual([]);
    expect(report.loadedSchemas).toContain("capture-demo.schema.json");
    expect(report.loadedSchemas).toContain("capture-result.schema.json");
    expect(report.loadedSchemas).toContain("storyboard.schema.json");
    expect(report.loadedSchemas).toContain("evidence.schema.json");
    expect(report.loadedSchemas).toContain("run-manifest.schema.json");
    expect(report.loadedSchemas).toContain("smoke-props.schema.json");
  });

  it("validates a valid CaptureDemoConfig and rejects wrong schemaVersion or disallowed action", () => {
    const registry = new SchemaRegistry();
    const validDemo = {
      schemaVersion: 1,
      id: "crawler",
      sceneAsset: "Assets/Samples/PlatformNavigation2D/Scenes/InteractiveShowcase.unity",
      source: "unity-gameview",
      seed: 42,
      capture: {
        width: 1920,
        height: 1080,
        fps: 60,
        frames: 600,
        warmupFrames: 120,
        audio: false,
      },
      actions: [{ atFrame: 0, type: "setDestination", actor: "crawler", target: "ceiling-goal" }],
      expectations: [{ event: "ceiling-contact", beforeFrame: 500 }],
    };

    expect(registry.validate("capture-demo.schema.json", validDemo).valid).toBe(true);

    const wrongVersion = { ...validDemo, schemaVersion: 2 };
    expect(registry.validate("capture-demo.schema.json", wrongVersion).valid).toBe(false);

    const disallowedAction = {
      ...validDemo,
      actions: [{ atFrame: 0, type: "invokeArbitraryReflectionMethod" }],
    };
    expect(registry.validate("capture-demo.schema.json", disallowedAction).valid).toBe(false);

    const negativeFrames = {
      ...validDemo,
      capture: { ...validDemo.capture, frames: 0 },
    };
    expect(registry.validate("capture-demo.schema.json", negativeFrames).valid).toBe(false);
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

    const threeLines = { ...validProps, captionLines: ["Line 1", "Line 2", "Line 3"] };
    expect(registry.validate("smoke-props.schema.json", threeLines).valid).toBe(false);

    const extraProp = { ...validProps, unexpectedField: true };
    expect(registry.validate("smoke-props.schema.json", extraProp).valid).toBe(false);
  });
});
