import fs from "node:fs";
import path from "node:path";
import { bundle } from "@remotion/bundler";
import { renderStill, selectComposition } from "@remotion/renderer";
import type {
  BenchmarkStillProps,
  EditorWorkflowStillProps,
  InspectorShowcaseStillProps,
} from "../../remotion/src/launchTypes.js";
import { loadLocalToolchainConfig } from "../config/localConfig.js";
import { getProjectPaths, toPosixPath } from "../config/paths.js";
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

function stagePngForRemotion(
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

export const LAUNCH_YOUTUBE_URL = "https://www.youtube.com/watch?v=K8b09WHN63s";

export function buildReadmeMediaSnippet(includeInspectors = true): string {
  const editorSection = includeInspectors
    ? `### Collider-to-graph editor workflow

| Navigation 2D window & Surface Inspector | Custom Unity 6 Component Inspectors |
| --- | --- |
| ![Unity 6 Editor workflow: baked CSR SurfaceGraph, Navigation 2D window, and NavigationSurface2D Inspector](docs/media/editor.png) | ![Unity 6 Custom Inspectors for NavigationAgentType2D, NavigationAgent2D, and NavigationLink2D](docs/media/inspectors.png) |

### Verified 1,000-agent scaling (v0.1.0)

![Verified v0.1.0 steady-state 1,000-agent benchmark: 0.73 ms/frame p50, 0 B GC/frame](docs/media/benchmark.png)`
    : `### Collider-to-graph editor workflow & scaling

| Navigation 2D editor diagnostics | 1,000-agent scaling benchmark (v0.1.0) |
| --- | --- |
| ![Baked walkability, clearance, and CSR SurfaceGraph overlay in InteractiveShowcase](docs/media/editor.png) | ![Verified v0.1.0 steady-state 1,000-agent benchmark: 0.73 ms/frame p50, 0 B GC/frame](docs/media/benchmark.png) |`;

  return `<!-- media-pipeline:start -->
## Platform Navigation 2D

Open-source surface-based navigation for 2D platformers in Unity 6.

[![Agents navigating platforms, slopes, walls, ceilings, and dynamic surfaces in InteractiveShowcase](docs/media/overview.gif)](${LAUNCH_YOUTUBE_URL})

> ▶ **[Watch the Full 1080p Showcase Video on YouTube (0:58)](${LAUNCH_YOUTUBE_URL})**

### Features in action

| Agent-specific clearance | Wall and ceiling traversal |
| --- | --- |
| ![Small GroundWalker taking a narrow tunnel while HeavyBrute takes an alternate route](docs/media/profiles.gif) | ![WallCeilingCrawler smoothly transitioning across floor, vertical wall, and ceiling](docs/media/crawler.gif) |

| Dynamic doors & instant replanning | Dynamic moving platforms (docking & rider carrying) |
| --- | --- |
| ![Runic gate blocking and reopening a route with instant zero-rebake path replanning](docs/media/dynamic-door.gif) | ![GroundWalker riding a moving platform that dynamically bridges navigation islands without rebaking](docs/media/moving-platform.gif) |

#### Custom traversal links (Jump / Drop / Ladder)

![AgileJumper executing a NavigationLink2D parabolic jump across upper platforms](docs/media/traversal.gif)

${editorSection}
<!-- media-pipeline:end -->
`;
}

/**
 * Exports README GIFs and 1080p PNGs directly from original 60 FPS captures and offscreen 1080p PNGs
 * (never from the re-encoded LinkedIn MP4), renders Remotion Stills (EditorWorkflowStill,
 * InspectorShowcaseStill, BenchmarkStill), and writes README_media_snippet.md + provenance.json.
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
  const runStagingDir = path.join(paths.remotionStagingDir, runId);
  fs.mkdirSync(readmeDir, { recursive: true });
  fs.mkdirSync(palettesDir, { recursive: true });
  fs.mkdirSync(runStagingDir, { recursive: true });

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

  // Lazy-initialized Remotion bundle reused across all Still renders
  let cachedServeUrl: string | null = null;
  const getServeUrl = async (): Promise<string> => {
    if (!cachedServeUrl) {
      cachedServeUrl = await bundle({
        entryPoint: paths.remotionEntry,
        publicDir: paths.remotionPublicDir,
      });
    }
    return cachedServeUrl;
  };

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
      maxBytes: 4_800_000,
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

  // 2. Export geometry.png from Variant A diagnostic capture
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

  // Pre-stage all diagnostic and inspector PNGs into remotion/public/_staging/<runId>/ BEFORE calling bundle(),
  // because Remotion snapshots publicDir at bundle() time!
  const inspectorsDir = path.join(workDir, "png", "inspectors");
  const editorGraphPng = path.join(workDir, "png", "editor-graph.png");
  const editorWalkPng = path.join(workDir, "png", "editor-walkability.png");
  const chosenSceneGraphSrc = fs.existsSync(editorGraphPng)
    ? editorGraphPng
    : fs.existsSync(editorWalkPng)
      ? editorWalkPng
      : fs.existsSync(geometrySrcPng)
        ? geometrySrcPng
        : fs.existsSync(geometryOutPng)
          ? geometryOutPng
          : null;

  const stagedSceneGraphPublicPath = chosenSceneGraphSrc
    ? stagePngForRemotion(chosenSceneGraphSrc, runStagingDir, paths.remotionPublicDir, "png/editor-graph.png")
    : "";

  const stagedInspectorPaths = new Map<string, string>();
  if (fs.existsSync(inspectorsDir) && fs.statSync(inspectorsDir).isDirectory()) {
    for (const file of fs.readdirSync(inspectorsDir).sort()) {
      if (!file.toLowerCase().endsWith(".png")) continue;
      const abs = path.join(inspectorsDir, file);
      if (!fs.statSync(abs).isFile()) continue;
      stagedInspectorPaths.set(
        file,
        stagePngForRemotion(abs, runStagingDir, paths.remotionPublicDir, `png/inspectors/${file}`),
      );
    }
  }

  // 3. Export editor.png (Remotion EditorWorkflowStill if Unity inspector captures exist, else fallback to editor-graph.png)
  const navWindowPublic = stagedInspectorPaths.get("window-navigation2d.png");
  const surfaceInspectorPublic = stagedInspectorPaths.get("inspector-surface.png");
  const editorOutPng = path.join(readmeDir, "editor.png");

  if (stagedSceneGraphPublicPath && navWindowPublic && surfaceInspectorPublic) {
    const editorWorkflowProps: EditorWorkflowStillProps = {
      schemaVersion: 1,
      title: "Platform Navigation 2D — Unity 6 Editor Workflow",
      subtitle: "Collider-to-graph baking, validation & live Scene View diagnostics",
      unityBadge: `Unity ${manifest.project.unityVersion} · Dark Skin`,
      sceneGraphPublicPath: stagedSceneGraphPublicPath,
      sceneCaption: "Scene View — Baked CSR SurfaceGraph & Links",
      navigationWindowPublicPath: navWindowPublic,
      surfaceInspectorPublicPath: surfaceInspectorPublic,
    };

    writeJsonAtomic(path.join(workDir, "editor-workflow-still-props.json"), editorWorkflowProps);
    const serveUrl = await getServeUrl();
    const comp = await selectComposition({
      serveUrl,
      id: "EditorWorkflowStill",
      inputProps: editorWorkflowProps as unknown as Record<string, unknown>,
    });
    await renderStill({
      composition: comp,
      serveUrl,
      output: editorOutPng,
      inputProps: editorWorkflowProps as unknown as Record<string, unknown>,
      imageFormat: "png",
      overwrite: true,
    });
    await registerItem("readme-editor-png", "editor.png", "png", editorOutPng, "geometry");
  } else if (chosenSceneGraphSrc) {
    fs.copyFileSync(chosenSceneGraphSrc, editorOutPng);
    await registerItem("readme-editor-png", "editor.png", "png", editorOutPng, "geometry");
  }

  // 4. Export inspectors.png (3-column InspectorShowcaseStill when inspector captures exist)
  const agentTypePublic = stagedInspectorPaths.get("inspector-agent-type.png");
  const agentPublic = stagedInspectorPaths.get("inspector-agent.png");
  const linkPublic = stagedInspectorPaths.get("inspector-link.png");
  let exportedInspectors = false;

  if (agentTypePublic && agentPublic && linkPublic) {
    const inspectorShowcaseProps: InspectorShowcaseStillProps = {
      schemaVersion: 1,
      title: "Platform Navigation 2D — Unity 6 Custom Inspectors",
      subtitle: "Agent profiles, runtime path following & explicit traversal links",
      unityBadge: `Unity ${manifest.project.unityVersion} · UPM Package`,
      columns: [
        {
          badge: "01 · AGENT PROFILE",
          title: "NavigationAgentType2D",
          subtitle: "Clearance, slopes & FullSurfaceWrap (0°..180°)",
          accentColor: "#38BDF8",
          imagePublicPath: agentTypePublic,
        },
        {
          badge: "02 · RUNTIME AGENT",
          title: "NavigationAgent2D",
          subtitle: "Profile binding, repath & Ride Dynamic Islands",
          accentColor: "#34D399",
          imagePublicPath: agentPublic,
        },
        {
          badge: "03 · TRAVERSAL LINK",
          title: "NavigationLink2D",
          subtitle: "Jump / Drop / Ladder links & cost modifiers",
          accentColor: "#FBBF24",
          imagePublicPath: linkPublic,
        },
      ],
    };

    const inspectorsOutPng = path.join(readmeDir, "inspectors.png");
    writeJsonAtomic(path.join(workDir, "inspector-showcase-still-props.json"), inspectorShowcaseProps);
    const serveUrl = await getServeUrl();
    const comp = await selectComposition({
      serveUrl,
      id: "InspectorShowcaseStill",
      inputProps: inspectorShowcaseProps as unknown as Record<string, unknown>,
    });
    await renderStill({
      composition: comp,
      serveUrl,
      output: inspectorsOutPng,
      inputProps: inspectorShowcaseProps as unknown as Record<string, unknown>,
      imageFormat: "png",
      overwrite: true,
    });
    await registerItem("readme-inspectors-png", "inspectors.png", "png", inspectorsOutPng, "geometry");
    exportedInspectors = true;
  }

  // 5. Export exact-frame 1080p action PNGs from original 60 FPS clips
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

  // 6. Render crisp 1080p BenchmarkStill PNG via Remotion Still composition
  const benchmarkStillPropsPath = path.join(workDir, "benchmark-still-props.json");
  if (fs.existsSync(benchmarkStillPropsPath)) {
    const stillProps = JSON.parse(fs.readFileSync(benchmarkStillPropsPath, "utf-8")) as BenchmarkStillProps;
    const benchmarkOutPng = path.join(readmeDir, "benchmark.png");

    const serveUrl = await getServeUrl();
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

  // 7. Write README_media_snippet.md
  const snippetPath = path.join(outputDir, "README_media_snippet.md");
  fs.writeFileSync(snippetPath, buildReadmeMediaSnippet(exportedInspectors), "utf-8");

  // 8. Update run-manifest.json with README outputs (preserving linkedin-silent MP4 & captions.en.srt!)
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
