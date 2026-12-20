import React from "react";
import { Composition, Still } from "remotion";
import { BenchmarkStill } from "./compositions/BenchmarkStill";
import { Launch16x9 } from "./compositions/Launch16x9";
import { P0SmokeComposition } from "./compositions/P0SmokeComposition";
import type { BenchmarkStillProps, LaunchRenderProps } from "./launchTypes";
import type { SmokeRenderProps } from "./types";

const DEFAULT_SMOKE_PROPS: SmokeRenderProps = {
  schemaVersion: 1,
  fixtureLabel: "TEST FIXTURE · P0 SMOKE",
  sourceClipPublicPath: "",
  sourceFps: 60,
  outputFps: 30,
  durationInFrames: 90,
  title: "Platform Navigation 2D",
  subtitle: "Automated Media Pipeline — P0 Remotion + FFmpeg Smoke",
  captionLines: [
    "Surface-based 2D navigation for platformers in Unity 6.",
    "Synthetic TEST FIXTURE clip rendered at 1080p 30 FPS CFR.",
  ],
  benchmarkCard: {
    verified: true,
    heading: "Release Benchmark (v0.1.0)",
    primaryMetric: "1,000 agents — 0.73 ms/frame (p50)",
    secondaryMetric: "p95: 0.84 ms · 0 B GC/frame (steady-state)",
    environment: "Unity 6000.3.10f1 · Windows Editor / Mono · i7-14700KF",
    sourceNote: "Source: Benchmarks/results/M5_Scaling_2026-12-16.md (4c0b5f6)",
  },
};

const DEFAULT_LAUNCH_PROPS: LaunchRenderProps = {
  schemaVersion: 1,
  runId: "preview",
  storyboardId: "launch.en",
  fps: 30,
  width: 1920,
  height: 1080,
  totalFrames: 1740,
  voiceMode: "none",
  segments: [],
  captions: [],
  benchmarkCard: {
    verified: false,
    heading: "Release Benchmark",
    primaryMetric: "",
    secondaryMetric: "",
    tertiaryMetric: "",
    testsLine: "",
    environment: "",
    sourceNote: "",
  },
  outro: {
    projectName: "Platform Navigation 2D",
    tagline: "Open-source surface-based navigation for 2D platformers in Unity 6",
    license: "MIT License",
    repoUrl: "github.com/TonyZub/NavMesh2D",
    unityBadge: "Unity 6 (6000.3.10f1)",
  },
  showSafeAreaDebug: false,
};

const DEFAULT_BENCHMARK_STILL_PROPS: BenchmarkStillProps = {
  schemaVersion: 1,
  backgroundPublicPath: "",
  backgroundKind: "video",
  backgroundFrame: 60,
  benchmarkCard: DEFAULT_LAUNCH_PROPS.benchmarkCard,
  title: "Platform Navigation 2D — Scaling Benchmark",
  subtitle: "Steady-state agent scaling & scheduled burst throughput",
};

export const RemotionRoot: React.FC = () => {
  return (
    <>
      <Composition
        id="P0Smoke16x9"
        component={P0SmokeComposition}
        width={1920}
        height={1080}
        fps={30}
        durationInFrames={90}
        defaultProps={DEFAULT_SMOKE_PROPS}
        calculateMetadata={({ props }) => ({
          fps: props.outputFps,
          durationInFrames: props.durationInFrames,
          width: 1920,
          height: 1080,
        })}
      />

      <Composition
        id="Launch16x9"
        component={Launch16x9}
        width={1920}
        height={1080}
        fps={30}
        durationInFrames={1740}
        defaultProps={DEFAULT_LAUNCH_PROPS}
        calculateMetadata={({ props }) => ({
          fps: props.fps,
          durationInFrames: Math.max(1, props.totalFrames),
          width: props.width,
          height: props.height,
        })}
      />

      <Still
        id="BenchmarkStill"
        component={BenchmarkStill}
        width={1920}
        height={1080}
        defaultProps={DEFAULT_BENCHMARK_STILL_PROPS}
      />
    </>
  );
};
