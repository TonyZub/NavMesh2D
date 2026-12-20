import fs from "node:fs";
import path from "node:path";
import { bundle } from "@remotion/bundler";
import { renderStill, selectComposition } from "@remotion/renderer";
import type { BenchmarkStillProps } from "../../remotion/src/launchTypes.js";
import { loadLocalToolchainConfig } from "../config/localConfig.js";
import { getProjectPaths } from "../config/paths.js";
import { exportTwoPassGif, extractExactFramePng, probeMedia } from "../ffmpeg/ffmpegTools.js";
import {
  getRunOutputDir,
  getRunWorkDir,
  loadRunManifest,
  saveRunManifest,
  sha256File,
  writeJsonAtomic,
  type RunManifestCaptureEntry,
  type RunManifestOutputEntry,
} from "../manifest/runManifest.js";
import { readEventsSidecar } from "../timeline/compiler.js";

export interface ReadmeExportItem {
  id: string;
  fileName: string;
  kind: "gif" | "png";
  bytes: number;
  width: number;
  height: number;
  sourceDemoId: string;
}

export interface ExportReadmeReport {
  ok: boolean;
  runId: string;
  readmeDir: string;
  snippetPath: string;
  provenancePath: string;
  items: ReadmeExportItem[];
  totalBytes: number;
  totalMiB: number;
  within20MiBBudget: boolean;
}

function pickEventFrame(
  workDir: string,
  capture: RunManifestCaptureEntry,
  preferredEvents: string[],
  offsetFrames: number,
  fallbackRatio = 0.5,
): number {
  const events = readEventsSidecar(workDir, capture);
  for (const name of preferredEvents) {
    const found = events.find((e) => (e.event ?? e.type) === name);
    if (found) {
      const target = found.captureFrame + offsetFrames;
      return Math.max(0, Math.min(Math.max(0, capture.frameCount - 1), target));
    }
  }
  return Math.max(0, Math.min(Math.max(0, capture.frameCount - 1), Math.floor(capture.frameCount * fallbackRatio)));
}

function computeGifWindowSec(
  capture: RunManifestCaptureEntry,
  anchorFrame: number,
  desiredDurationSec: number,
  leadSec = 0.75,
): { startSec: number; durationSec: number } {
  const clipDurationSec = capture.frameCount / Math.max(1, capture.fps);
  const durationSec = Math.min(desiredDurationSec, clipDurationSec);
  const anchorSec = anchorFrame / Math.max(1, capture.fps);
  const maxStart = Math.max(0, clipDurationSec - durationSec);
  const startSec = Math.min(maxStart, Math.max(0, anchorSec - leadSec));
  return { startSec, durationSec };
}

function buildReadmeMediaSnippet(): string {
  return `<!-- media-pipeline:start -->
## Platform Navigation 2D

Open-source surface-based navigation for 2D platformers in Unity 6.

![Agents navigating platforms, slopes, walls, ceilings, and dynamic surfaces in InteractiveShowcase](docs/media/overview.gif)

### Features in action

| Agent-specific clearance | Wall and ceiling traversal |
| --- | --- |
| ![Small GroundWalker taking a narrow tunnel while HeavyBrute takes an alternate route](docs/media/profiles.gif) | ![WallCeilingCrawler smoothly transitioning across floor, vertical wall, and ceiling](docs/media/crawler.gif) |

| Custom traversal links | Dynamic doors & moving platforms |
| --- | --- |
| ![AgileJumper executing a NavigationLink2D parabolic jump across upper platforms](docs/media/traversal.gif) | ![Moving platform docking dynamically to bridge navigation islands without rebaking](docs/media/moving-platform.gif) |

### Collider-to-graph editor workflow & scaling

| Navigation 2D editor diagnostics | 1,000-agent scaling benchmark (v0.1.0) |
| --- | --- |
| ![Baked walkability, clearance, and CSR SurfaceGraph overlay in InteractiveShowcase](docs/media/editor.png) | ![Verified v0.1.0 steady-state 1,000-agent benchmark: 0.73 ms/frame p50, 0 B GC/frame](docs/media/benchmark.png) |
<!-- media-pipeline:end -->
`;
}

/**
 * Exports README GIFs and 1080p PNGs directly from original 60 FPS captures and offscreen 1080p PNGs
 * (never from the re-encoded LinkedIn MP4), renders BenchmarkStill via Remotion, and writes
 * README_media_snippet.md + provenance.json.
 */
export async function runExportReadmeStage(options: {
  runId: string;
  mediaRootOverride?: string;
}): Promise<ExportReadmeReport> {
  const { runId, mediaRootOverride } = options;
  const paths = getProjectPaths(mediaRootOverride);
  const toolchain = loadLocalToolchainConfig(mediaRootOverride);
  const workDir = getRunWorkDir(runId, mediaRootOverride);
  const outputDir = getRunOutputDir(runId, mediaRootOverride);
  const readmeDir = path.join(outputDir, "readme");
  const palettesDir = path.join(workDir, "palettes");
  fs.mkdirSync(readmeDir, { recursive: true });
  fs.mkdirSync(palettesDir, { recursive: true });

  const manifest = loadRunManifest(runId, mediaRootOverride);
  if (!manifest) {
    throw new Error(`Run manifest not found for '${runId}'.`);
  }

  const captureByDemo = new Map<string, RunManifestCaptureEntry>();
  for (const c of manifest.captures) {
    captureByDemo.set(c.demoId, c);
  }

  const items: ReadmeExportItem[] = [];
  const newOutputs: RunManifestOutputEntry[] = [];

  const registerItem = async (
    id: string,
    fileName: string,
    kind: "gif" | "png",
    absPath: string,
    sourceDemoId: string,
  ) => {
    const probe = await probeMedia(toolchain.ffprobePath, absPath);
    const width = probe.video?.width ?? 0;
    const height = probe.video?.height ?? 0;
    const bytes = probe.fileBytes;
    items.push({ id, fileName, kind, bytes, width, height, sourceDemoId });
    newOutputs.push({
      id,
      kind,
      root: "output",
      path: `readme/${fileName}`,
      sha256: sha256File(absPath),
      bytes,
      width,
      height,
      fps: kind === "gif" ? Math.round(probe.video?.rFps ?? 15) : undefined,
      frameCount: probe.video?.nbReadFrames ?? 1,
      durationSec: probe.durationSec ?? undefined,
    });
  };

  // 1. Export README GIFs directly from original 60 FPS capture MP4s
  const gifSpecs: Array<{
    id: string;
    fileName: string;
    demoId: string;
    width: number;
    fps: number;
    durationSec: number;
    maxBytes: number;
    anchorEvents: string[];
    leadSec: number;
  }> = [
    {
      id: "readme-overview-gif",
      fileName: "overview.gif",
      demoId: "hook",
      width: 960,
      fps: 15,
      durationSec: 8.0,
      maxBytes: 4_800_000, // Keep comfortable margin under 6 MB cap & 20 MB total budget
      anchorEvents: ["path-calculated"],
      leadSec: 0.25,
    },
    {
      id: "readme-profiles-gif",
      fileName: "profiles.gif",
      demoId: "profiles",
      width: 760,
      fps: 15,
      durationSec: 5.0,
      maxBytes: 2_600_000,
      anchorEvents: ["path-calculated"],
      leadSec: 0.25,
    },
    {
      id: "readme-crawler-gif",
      fileName: "crawler.gif",
      demoId: "crawler",
      width: 760,
      fps: 15,
      durationSec: 5.5,
      maxBytes: 2_600_000,
      anchorEvents: ["wall-contact", "ceiling-contact"],
      leadSec: 0.75,
    },
    {
      id: "readme-traversal-gif",
      fileName: "traversal.gif",
      demoId: "traversal",
      width: 760,
      fps: 15,
      durationSec: 4.5,
      maxBytes: 2_400_000,
      anchorEvents: ["traversal-started"],
      leadSec: 0.75,
    },
    {
      id: "readme-dynamic-door-gif",
      fileName: "dynamic-door.gif",
      demoId: "dynamic-door",
      width: 760,
      fps: 15,
      durationSec: 5.4,
      maxBytes: 2_400_000,
      anchorEvents: ["path-invalidated", "obstacle-toggled"],
      leadSec: 0.5,
    },
    {
      id: "readme-moving-platform-gif",
      fileName: "moving-platform.gif",
      demoId: "moving-platform",
      width: 760,
      fps: 15,
      durationSec: 5.5,
      maxBytes: 2_400_000,
      anchorEvents: ["platform-undocked", "platform-docked"],
      leadSec: 1.85,
    },
  ];

  for (const spec of gifSpecs) {
    const cap = captureByDemo.get(spec.demoId);
    if (!cap || cap.status !== "pass" || !cap.path.toLowerCase().endsWith(".mp4")) {
      continue;
    }
    const srcMp4 = path.join(workDir, cap.path);
    const outGif = path.join(readmeDir, spec.fileName);
    const palettePng = path.join(palettesDir, `${spec.demoId}.palette.png`);
    const anchorFrame = pickEventFrame(workDir, cap, spec.anchorEvents, 0, 0.2);
    const win = computeGifWindowSec(cap, anchorFrame, spec.durationSec, spec.leadSec);

    await exportTwoPassGif(toolchain.ffmpegPath, srcMp4, palettePng, outGif, {
      width: spec.width,
      fps: spec.fps,
      dither: "sierra2_4a",
      startSec: win.startSec,
      durationSec: win.durationSec,
      maxBytes: spec.maxBytes,
    });
    await registerItem(spec.id, spec.fileName, "gif", outGif, spec.demoId);
  }

  // 2. Export crisp 1080p diagnostic PNGs (geometry.png, editor.png) from Variant A captures
  const geometrySrcPng = path.join(workDir, "png", "geometry.png");
  const geometryOutPng = path.join(readmeDir, "geometry.png");
  if (fs.existsSync(geometrySrcPng)) {
    fs.copyFileSync(geometrySrcPng, geometryOutPng);
    await registerItem("readme-geometry-png", "geometry.png", "png", geometryOutPng, "geometry");
  } else {
    const geomCap = captureByDemo.get("geometry");
    if (geomCap && geomCap.path.toLowerCase().endsWith(".mp4")) {
      await extractExactFramePng(
        toolchain.ffmpegPath,
        path.join(workDir, geomCap.path),
        geometryOutPng,
        Math.floor(geomCap.frameCount * 0.25),
      );
      await registerItem("readme-geometry-png", "geometry.png", "png", geometryOutPng, "geometry");
    }
  }

  const editorGraphPng = path.join(workDir, "png", "editor-graph.png");
  const editorWalkPng = path.join(workDir, "png", "editor-walkability.png");
  const editorOutPng = path.join(readmeDir, "editor.png");
  const chosenEditorSrc = fs.existsSync(editorGraphPng)
    ? editorGraphPng
    : fs.existsSync(editorWalkPng)
      ? editorWalkPng
      : fs.existsSync(geometrySrcPng)
        ? geometrySrcPng
        : null;
  if (chosenEditorSrc) {
    fs.copyFileSync(chosenEditorSrc, editorOutPng);
    await registerItem("readme-editor-png", "editor.png", "png", editorOutPng, "geometry");
  } else if (fs.existsSync(geometryOutPng)) {
    fs.copyFileSync(geometryOutPng, editorOutPng);
    await registerItem("readme-editor-png", "editor.png", "png", editorOutPng, "geometry");
  }

  // 3. Export exact-frame 1080p action PNGs from original 60 FPS clips
  const pngSpecs: Array<{
    id: string;
    fileName: string;
    demoId: string;
    events: string[];
    offsetFrames: number;
    fallbackRatio: number;
  }> = [
    {
      id: "readme-profiles-png",
      fileName: "profiles.png",
      demoId: "profiles",
      events: ["path-calculated"],
      offsetFrames: 90,
      fallbackRatio: 0.45,
    },
    {
      id: "readme-crawler-png",
      fileName: "crawler-ceiling.png",
      demoId: "crawler",
      events: ["ceiling-contact", "wall-contact"],
      offsetFrames: 18,
      fallbackRatio: 0.55,
    },
    {
      id: "readme-traversal-png",
      fileName: "traversal.png",
      demoId: "traversal",
      events: ["traversal-started"],
      offsetFrames: 15,
      fallbackRatio: 0.45,
    },
    {
      id: "readme-dynamic-platform-png",
      fileName: "dynamic-platform.png",
      demoId: "moving-platform",
      events: ["platform-undocked", "platform-docked"],
      offsetFrames: 35,
      fallbackRatio: 0.3,
    },
  ];

  for (const spec of pngSpecs) {
    const cap = captureByDemo.get(spec.demoId);
    if (!cap || cap.status !== "pass" || !cap.path.toLowerCase().endsWith(".mp4")) {
      continue;
    }
    const frameIdx = pickEventFrame(workDir, cap, spec.events, spec.offsetFrames, spec.fallbackRatio);
    const outPng = path.join(readmeDir, spec.fileName);
    await extractExactFramePng(toolchain.ffmpegPath, path.join(workDir, cap.path), outPng, frameIdx);
    await registerItem(spec.id, spec.fileName, "png", outPng, spec.demoId);
  }

  // 4. Render crisp 1080p BenchmarkStill PNG via Remotion Still composition
  const benchmarkStillPropsPath = path.join(workDir, "benchmark-still-props.json");
  if (fs.existsSync(benchmarkStillPropsPath)) {
    const stillProps = JSON.parse(fs.readFileSync(benchmarkStillPropsPath, "utf-8")) as BenchmarkStillProps;
    const benchmarkOutPng = path.join(readmeDir, "benchmark.png");

    const serveUrl = await bundle({
      entryPoint: paths.remotionEntry,
      publicDir: paths.remotionPublicDir,
    });
    const comp = await selectComposition({
      serveUrl,
      id: "BenchmarkStill",
      inputProps: stillProps as unknown as Record<string, unknown>,
    });
    await renderStill({
      composition: comp,
      serveUrl,
      output: benchmarkOutPng,
      inputProps: stillProps as unknown as Record<string, unknown>,
      imageFormat: "png",
      overwrite: true,
    });

    await registerItem("readme-benchmark-png", "benchmark.png", "png", benchmarkOutPng, "scaling");
  }

  // 5. Write README_media_snippet.md
  const snippetPath = path.join(outputDir, "README_media_snippet.md");
  fs.writeFileSync(snippetPath, buildReadmeMediaSnippet(), "utf-8");

  // 6. Update run-manifest.json with README outputs & write provenance.json
  const newIds = new Set(newOutputs.map((o) => o.id));
  manifest.outputs = manifest.outputs.filter((o) => !newIds.has(o.id));
  manifest.outputs.push(...newOutputs);
  saveRunManifest(manifest, mediaRootOverride);

  const provenancePath = path.join(outputDir, "provenance.json");
  const evidenceAbs = manifest.evidencePath ? path.join(workDir, manifest.evidencePath) : null;
  const evidenceData = evidenceAbs && fs.existsSync(evidenceAbs)
    ? JSON.parse(fs.readFileSync(evidenceAbs, "utf-8"))
    : null;

  writeJsonAtomic(provenancePath, {
    schemaVersion: 1,
    runId,
    exportedAtUtc: new Date().toISOString(),
    project: manifest.project,
    toolchain: manifest.toolchain,
    configHashes: manifest.configHashes,
    captures: manifest.captures,
    outputs: manifest.outputs,
    evidence: evidenceData,
  });

  const totalBytes = items.reduce((sum, i) => sum + i.bytes, 0);
  const totalMiB = Number((totalBytes / (1024 * 1024)).toFixed(2));
  const within20MiBBudget = totalBytes <= 20 * 1024 * 1024;

  return {
    ok: within20MiBBudget && items.length > 0,
    runId,
    readmeDir,
    snippetPath,
    provenancePath,
    items,
    totalBytes,
    totalMiB,
    within20MiBBudget,
  };
}
