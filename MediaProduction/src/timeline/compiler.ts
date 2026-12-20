import fs from "node:fs";
import path from "node:path";
import type {
  BenchmarkStillProps,
  DiagnosticSlide,
  LaunchCaptionRenderProp,
  LaunchRenderProps,
  LaunchSegmentRenderProp,
} from "../../remotion/src/launchTypes.js";
import { getProjectPaths, toPosixPath } from "../config/paths.js";
import {
  buildBenchmarkCardPropsFromEvidence,
  buildVerifiedEvidenceManifest,
  type EvidenceManifest,
} from "../manifest/evidence.js";
import {
  getRunWorkDir,
  loadRunManifest,
  saveRunManifest,
  writeJsonAtomic,
  type RunManifestCaptureEntry,
} from "../manifest/runManifest.js";
import { SchemaRegistry } from "../schemas/validator.js";
import { loadStoryboard } from "../stages/ingest.js";
import {
  formatSrtTimestamp,
  framesToMilliseconds,
  validateHalfOpenFrameRange,
} from "./frameMath.js";

export interface NarrationFile {
  schemaVersion: 1;
  id: string;
  language: string;
  cues: Record<string, { text: string; lines?: string[] }>;
}

export interface EventSidecarItem {
  event?: string;
  type?: string;
  captureFrame: number;
  actor?: string;
}

export interface CompiledTimelineSegment {
  id: string;
  demoId: string;
  startFrame: number;
  endFrame: number;
  sourcePath: string;
  sourceKind: "video" | "image";
  sourceFps: number;
  sourceInFrame: number;
  sourceOutFrame: number;
  speed: number;
  speedLabel: string;
  holdEndFrames: number;
  title: string;
  layout: "full-bleed" | "editor-inset" | "split-screen" | "benchmark-card" | "outro-card";
  captionPosition: "bottom" | "top";
  evidenceIds: string[];
}

export interface CompiledCaption {
  id: string;
  segmentId: string;
  startFrame: number;
  endFrame: number;
  startMs: number;
  endMs: number;
  text: string;
}

export interface ResolvedTimeline {
  schemaVersion: 1;
  runId: string;
  storyboardId: string;
  fps: 30 | 60;
  width: number;
  height: number;
  totalFrames: number;
  voiceMode: "none" | "elevenlabs" | "local";
  segments: CompiledTimelineSegment[];
  captions: CompiledCaption[];
  audioTracks: Array<{ id: string; path: string; startFrame: number; durationFrames: number }>;
  evidence: unknown[];
}

export interface TimelineCompileReport {
  ok: boolean;
  runId: string;
  storyboardId: string;
  totalFrames: number;
  durationSec: number;
  timelinePath: string;
  srtPath: string;
  renderPropsPath: string;
  benchmarkStillPropsPath: string;
  warnings: string[];
}

export function loadNarration(storyboardId: string, mediaRootOverride?: string): NarrationFile {
  const paths = getProjectPaths(mediaRootOverride);
  const narrationPath = path.join(paths.configDir, "narration", `${storyboardId}.json`);
  if (!fs.existsSync(narrationPath)) {
    throw new Error(`Narration file not found: ${narrationPath}`);
  }
  return JSON.parse(fs.readFileSync(narrationPath, "utf-8")) as NarrationFile;
}

export function readEventsSidecar(workDir: string, capture: RunManifestCaptureEntry): EventSidecarItem[] {
  if (!capture.eventsPath) {
    return [];
  }
  const abs = path.join(workDir, capture.eventsPath);
  if (!fs.existsSync(abs)) {
    return [];
  }
  try {
    const parsed = JSON.parse(fs.readFileSync(abs, "utf-8")) as { events?: EventSidecarItem[] };
    return Array.isArray(parsed.events) ? parsed.events : [];
  } catch {
    return [];
  }
}

export function generateSrtContent(captions: LaunchCaptionRenderProp[], fps: number): string {
  const blocks: string[] = [];
  captions.forEach((cue, idx) => {
    const startTs = formatSrtTimestamp(cue.startFrame, fps);
    const endTs = formatSrtTimestamp(cue.endFrame, fps);
    const body = cue.lines.length > 0 ? cue.lines.slice(0, 2).join("\n") : cue.text;
    blocks.push(`${idx + 1}\n${startTs} --> ${endTs}\n${body}`);
  });
  return blocks.join("\n\n") + "\n";
}

export function validateTimelineInvariants(timeline: ResolvedTimeline): string[] {
  const errors: string[] = [];
  if (timeline.segments.length === 0) {
    errors.push("ResolvedTimeline has 0 segments.");
    return errors;
  }

  let expectedStart = 0;
  for (const seg of timeline.segments) {
    if (seg.startFrame !== expectedStart) {
      errors.push(
        `Timeline gap/overlap at segment '${seg.id}': expected startFrame=${expectedStart}, got ${seg.startFrame}`,
      );
    }
    const rangeCheck = validateHalfOpenFrameRange(seg.startFrame, seg.endFrame, timeline.totalFrames);
    if (!rangeCheck.ok) {
      errors.push(`Segment '${seg.id}' invalid range: ${rangeCheck.error}`);
    }
    if (seg.sourceInFrame < 0 || seg.sourceOutFrame <= seg.sourceInFrame) {
      errors.push(
        `Segment '${seg.id}' invalid source bounds: [${seg.sourceInFrame}, ${seg.sourceOutFrame})`,
      );
    }
    expectedStart = seg.endFrame;
  }

  if (expectedStart !== timeline.totalFrames) {
    errors.push(`Segments end at frame ${expectedStart}, expected totalFrames=${timeline.totalFrames}`);
  }

  let prevCaptionEnd = 0;
  for (const cap of timeline.captions) {
    if (cap.startFrame >= cap.endFrame) {
      errors.push(`Caption '${cap.id}' invalid bounds: startFrame=${cap.startFrame} >= endFrame=${cap.endFrame}`);
    }
    if (cap.startFrame < prevCaptionEnd) {
      errors.push(`Caption '${cap.id}' overlaps previous caption (${cap.startFrame} < ${prevCaptionEnd})`);
    }
    if (cap.endFrame > timeline.totalFrames) {
      errors.push(`Caption '${cap.id}' exceeds totalFrames (${cap.endFrame} > ${timeline.totalFrames})`);
    }
    prevCaptionEnd = cap.endFrame;
  }

  return errors;
}

function stageAssetToPublic(
  absSourcePath: string,
  runStagingDir: string,
  remotionPublicDir: string,
  targetSubPath: string,
): string {
  const destAbs = path.join(runStagingDir, targetSubPath);
  fs.mkdirSync(path.dirname(destAbs), { recursive: true });
  fs.copyFileSync(absSourcePath, destAbs);
  return toPosixPath(path.relative(remotionPublicDir, destAbs));
}

export function compileTimeline(options: {
  runId: string;
  storyboardId?: string;
  voiceMode?: "none" | "elevenlabs" | "local";
  mediaRootOverride?: string;
  allowShortSourceHold?: boolean;
}): TimelineCompileReport {
  const { runId, storyboardId = "launch.en", voiceMode = "none", mediaRootOverride } = options;
  const allowShortSourceHold = options.allowShortSourceHold ?? true;
  const paths = getProjectPaths(mediaRootOverride);
  const workDir = getRunWorkDir(runId, mediaRootOverride);
  const runStagingDir = path.join(paths.remotionStagingDir, runId);
  fs.mkdirSync(runStagingDir, { recursive: true });

  const manifest = loadRunManifest(runId, mediaRootOverride);
  if (!manifest) {
    throw new Error(`Run manifest not found for run '${runId}'. Run 'media ingest --run ${runId}' first.`);
  }

  const storyboard = loadStoryboard(storyboardId, mediaRootOverride);
  const narration = loadNarration(storyboardId, mediaRootOverride);
  const warnings: string[] = [];

  // Load or build verified evidence
  let evidenceManifest: EvidenceManifest;
  if (manifest.evidencePath && fs.existsSync(path.join(workDir, manifest.evidencePath))) {
    evidenceManifest = JSON.parse(
      fs.readFileSync(path.join(workDir, manifest.evidencePath), "utf-8"),
    ) as EvidenceManifest;
  } else {
    evidenceManifest = buildVerifiedEvidenceManifest(mediaRootOverride);
  }
  const benchmarkCardData = buildBenchmarkCardPropsFromEvidence(evidenceManifest);
  warnings.push(...benchmarkCardData.warnings);

  const captureByDemo = new Map<string, RunManifestCaptureEntry>();
  for (const cap of manifest.captures) {
    captureByDemo.set(cap.demoId, cap);
  }

  // Discover optional Variant A diagnostic PNGs for geometry segment
  const diagnosticPngCandidates: Array<{ file: string; label: string }> = [
    { file: "geometry.png", label: "1. Collider Contours (DirectedSurfaceSpan)" },
    { file: "editor-walkability.png", label: "2. Walkability & Clearance Classification" },
    { file: "editor-graph.png", label: "3. Baked CSR SurfaceGraph & Links" },
  ];
  const stagedDiagnosticSlides: DiagnosticSlide[] = [];
  for (const cand of diagnosticPngCandidates) {
    const absPng = path.join(workDir, "png", cand.file);
    if (fs.existsSync(absPng)) {
      const publicPath = stageAssetToPublic(absPng, runStagingDir, paths.remotionPublicDir, `png/${cand.file}`);
      stagedDiagnosticSlides.push({ label: cand.label, publicPath });
    }
  }

  const timelineSegments: CompiledTimelineSegment[] = [];
  const renderSegments: LaunchSegmentRenderProp[] = [];
  const timelineCaptions: CompiledCaption[] = [];
  const renderCaptions: LaunchCaptionRenderProp[] = [];

  let cursorFrame = 0;
  let benchmarkStillBgPath = "";
  let benchmarkStillBgKind: "video" | "image" = "video";

  for (const seg of storyboard.segments) {
    const capture = captureByDemo.get(seg.demoId);
    if (!capture || capture.status !== "pass") {
      throw new Error(`Missing or failed capture for demo '${seg.demoId}' required by segment '${seg.id}'.`);
    }

    const absCapturePath = path.join(workDir, capture.path);
    if (!fs.existsSync(absCapturePath)) {
      throw new Error(`Capture file does not exist: ${absCapturePath}`);
    }

    const isImage = capture.path.toLowerCase().endsWith(".png") || capture.path.toLowerCase().endsWith(".jpg");
    const stagedPublicPath = stageAssetToPublic(
      absCapturePath,
      runStagingDir,
      paths.remotionPublicDir,
      capture.path,
    );

    const startFrame = cursorFrame;
    const endFrame = cursorFrame + seg.timelineFrames;
    cursorFrame = endFrame;

    const speed = seg.speed ?? 1.0;
    const speedLabel = seg.speedLabel ?? "";
    let holdEndFrames = seg.holdEndFrames ?? 0;

    let sourceInFrame = 0;
    let sourceOutFrame = 1;

    if (isImage) {
      sourceInFrame = 0;
      sourceOutFrame = 1;
    } else {
      const events = readEventsSidecar(workDir, capture);
      const neededSourceFrames = Math.max(
        1,
        Math.round((seg.timelineFrames / storyboard.fps) * capture.fps * speed),
      );

      let desiredStart = seg.sourceRange?.startFrame ?? 0;
      if (seg.sourceRange?.startEvent) {
        const match = events.find(
          (e) => (e.event ?? e.type) === seg.sourceRange?.startEvent,
        );
        if (match) {
          desiredStart = Math.max(0, match.captureFrame + (seg.sourceRange.offsetFrames ?? 0));
        } else {
          warnings.push(
            `Segment '${seg.id}': event '${seg.sourceRange.startEvent}' not found in ${capture.eventsPath ?? "sidecar"}; falling back to frame 0.`,
          );
          desiredStart = 0;
        }
      }

      if (capture.frameCount >= neededSourceFrames) {
        const maxStart = capture.frameCount - neededSourceFrames;
        sourceInFrame = Math.min(Math.max(0, desiredStart), maxStart);
        sourceOutFrame = sourceInFrame + neededSourceFrames;
      } else if (allowShortSourceHold) {
        sourceInFrame = 0;
        sourceOutFrame = Math.max(1, capture.frameCount);
        const coveredOutputFrames = Math.floor((capture.frameCount / capture.fps) * storyboard.fps);
        holdEndFrames = Math.max(holdEndFrames, Math.max(0, seg.timelineFrames - coveredOutputFrames));
        warnings.push(
          `Segment '${seg.id}': source clip '${capture.demoId}' has ${capture.frameCount} frames (< ${neededSourceFrames} needed); holding final frame for ${holdEndFrames} output frames (no speed distortion).`,
        );
      } else {
        throw new Error(
          `Segment '${seg.id}' requires ${neededSourceFrames} source frames, but '${capture.demoId}' only has ${capture.frameCount} frames.`,
        );
      }
    }

    if (seg.id === "scaling") {
      benchmarkStillBgPath = stagedPublicPath;
      benchmarkStillBgKind = isImage ? "image" : "video";
    }

    const compiledSeg: CompiledTimelineSegment = {
      id: seg.id,
      demoId: seg.demoId,
      startFrame,
      endFrame,
      sourcePath: stagedPublicPath,
      sourceKind: isImage ? "image" : "video",
      sourceFps: capture.fps,
      sourceInFrame,
      sourceOutFrame,
      speed,
      speedLabel,
      holdEndFrames,
      title: seg.title,
      layout: seg.layout,
      captionPosition: seg.captionPosition ?? "bottom",
      evidenceIds: seg.evidenceIds ?? [],
    };
    timelineSegments.push(compiledSeg);

    const renderSeg: LaunchSegmentRenderProp = {
      ...compiledSeg,
      diagnosticSlides:
        seg.id === "geometry" && stagedDiagnosticSlides.length >= 2 ? stagedDiagnosticSlides : undefined,
    };
    renderSegments.push(renderSeg);

    // Build caption cue with 6-frame padding inside segment so cuts feel crisp and never overlap
    if (seg.narrationId) {
      const cue = narration.cues[seg.narrationId];
      if (!cue) {
        throw new Error(`Missing narration cue '${seg.narrationId}' for segment '${seg.id}'`);
      }
      const pad = seg.timelineFrames >= 24 ? 6 : 1;
      const capStart = startFrame + pad;
      const capEnd = endFrame - pad;
      const startMs = framesToMilliseconds(capStart, storyboard.fps);
      const endMs = framesToMilliseconds(capEnd, storyboard.fps);
      const lines = cue.lines && cue.lines.length > 0 ? cue.lines.slice(0, 2) : [cue.text];

      timelineCaptions.push({
        id: `${seg.id}-1`,
        segmentId: seg.id,
        startFrame: capStart,
        endFrame: capEnd,
        startMs,
        endMs,
        text: cue.text,
      });

      renderCaptions.push({
        id: `${seg.id}-1`,
        segmentId: seg.id,
        startFrame: capStart,
        endFrame: capEnd,
        startMs,
        endMs,
        text: cue.text,
        lines,
        position: seg.captionPosition ?? "bottom",
      });
    }
  }

  const totalFrames = cursorFrame;

  const resolvedTimeline: ResolvedTimeline = {
    schemaVersion: 1,
    runId,
    storyboardId,
    fps: storyboard.fps,
    width: storyboard.width,
    height: storyboard.height,
    totalFrames,
    voiceMode,
    segments: timelineSegments,
    captions: timelineCaptions,
    audioTracks: [],
    evidence: evidenceManifest.claims,
  };

  // Validate invariants + schema
  const invariantErrors = validateTimelineInvariants(resolvedTimeline);
  if (invariantErrors.length > 0) {
    throw new Error(`ResolvedTimeline invariant violation: ${invariantErrors.join("; ")}`);
  }

  const registry = new SchemaRegistry(paths.schemasDir);
  const schemaCheck = registry.validate("resolved-timeline.schema.json", resolvedTimeline);
  if (!schemaCheck.valid) {
    throw new Error(`ResolvedTimeline failed schema validation: ${schemaCheck.errors.join("; ")}`);
  }

  const renderProps: LaunchRenderProps = {
    schemaVersion: 1,
    runId,
    storyboardId,
    fps: storyboard.fps,
    width: storyboard.width,
    height: storyboard.height,
    totalFrames,
    voiceMode,
    segments: renderSegments,
    captions: renderCaptions,
    benchmarkCard: {
      verified: benchmarkCardData.verified,
      heading: benchmarkCardData.heading,
      primaryMetric: benchmarkCardData.primaryMetric,
      secondaryMetric: benchmarkCardData.secondaryMetric,
      tertiaryMetric: benchmarkCardData.tertiaryMetric,
      testsLine: benchmarkCardData.testsLine,
      environment: benchmarkCardData.environment,
      sourceNote: benchmarkCardData.sourceNote,
    },
    outro: {
      projectName: "Platform Navigation 2D",
      tagline: "Open-source surface-based navigation for 2D platformers in Unity 6",
      license: "MIT License · Zero third-party runtime dependencies",
      repoUrl: "github.com/TonyZub/NavMesh2D",
      unityBadge: "Unity 6 (6000.3.10f1) · UPM Package",
    },
    showSafeAreaDebug: false,
  };

  const benchmarkStillProps: BenchmarkStillProps = {
    schemaVersion: 1,
    backgroundPublicPath: benchmarkStillBgPath,
    backgroundKind: benchmarkStillBgKind,
    backgroundFrame: 90,
    benchmarkCard: renderProps.benchmarkCard,
    title: "Platform Navigation 2D — Scaling Benchmark",
    subtitle: "Steady-state agent scaling & scheduled burst throughput (v0.1.0 release report)",
  };

  const timelinePath = path.join(workDir, "timeline.resolved.json");
  const srtPath = path.join(workDir, "captions.en.srt");
  const renderPropsPath = path.join(workDir, "render-props.json");
  const benchmarkStillPropsPath = path.join(workDir, "benchmark-still-props.json");

  writeJsonAtomic(timelinePath, resolvedTimeline);
  writeJsonAtomic(renderPropsPath, renderProps);
  writeJsonAtomic(benchmarkStillPropsPath, benchmarkStillProps);
  fs.writeFileSync(srtPath, generateSrtContent(renderCaptions, storyboard.fps), "utf-8");

  manifest.timelinePath = "timeline.resolved.json";
  saveRunManifest(manifest, mediaRootOverride);

  return {
    ok: true,
    runId,
    storyboardId,
    totalFrames,
    durationSec: Number((totalFrames / storyboard.fps).toFixed(2)),
    timelinePath,
    srtPath,
    renderPropsPath,
    benchmarkStillPropsPath,
    warnings,
  };
}
