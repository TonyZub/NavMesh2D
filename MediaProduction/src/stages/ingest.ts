import fs from "node:fs";
import path from "node:path";
import { loadLocalToolchainConfig } from "../config/localConfig.js";
import { getProjectPaths, toPosixPath } from "../config/paths.js";
import { probeMedia, verifyDecodeIntegrity } from "../ffmpeg/ffmpegTools.js";
import { buildVerifiedEvidenceManifest } from "../manifest/evidence.js";
import {
  createOrLoadRunManifest,
  detectProjectMetadata,
  getRunWorkDir,
  saveRunManifest,
  sha256File,
  writeJsonAtomic,
  type RunManifest,
  type RunManifestCaptureEntry,
} from "../manifest/runManifest.js";

export interface IngestReport {
  ok: boolean;
  waitingForImport: boolean;
  runId: string;
  sourceDir: string;
  workDir: string;
  ingestedDemos: string[];
  ingestedPngs: string[];
  ingestedInspectors: string[];
  missingDemos: string[];
  errors: string[];
  manifestPath: string;
}

export interface StoryboardFile {
  schemaVersion: 1;
  id: string;
  language: string;
  fps: 30 | 60;
  width: number;
  height: number;
  voiceModeDefault?: "none" | "elevenlabs" | "local";
  segments: Array<{
    id: string;
    demoId: string;
    sourceRange?: {
      startFrame?: number;
      startEvent?: string;
      offsetFrames?: number;
      durationSeconds?: number;
    };
    timelineFrames: number;
    title: string;
    narrationId?: string;
    evidenceIds?: string[];
    layout: "full-bleed" | "editor-inset" | "split-screen" | "benchmark-card" | "outro-card";
    captionPosition?: "bottom" | "top";
    speed?: number;
    speedLabel?: string;
    holdEndFrames?: number;
  }>;
}

export function loadStoryboard(storyboardId: string, mediaRootOverride?: string): StoryboardFile {
  const paths = getProjectPaths(mediaRootOverride);
  const filePath = path.join(paths.configDir, "storyboards", `${storyboardId}.json`);
  if (!fs.existsSync(filePath)) {
    throw new Error(`Storyboard not found: ${filePath}`);
  }
  return JSON.parse(fs.readFileSync(filePath, "utf-8")) as StoryboardFile;
}

function findFirstExisting(candidates: string[]): string | null {
  for (const c of candidates) {
    if (fs.existsSync(c) && fs.statSync(c).isFile()) {
      return c;
    }
  }
  return null;
}

/**
 * Ingests Unity captures, event sidecars, and offscreen 1080p diagnostic PNGs from
 * NavMesh2D/Recordings/<runId>/ (or a custom sourceDir) into MediaProduction/work/<runId>/,
 * verifies every file via ffprobe + decode integrity, computes SHA-256 hashes, and updates run-manifest.json.
 * Returns waitingForImport=true (exit code 6) if any required demo is absent.
 */
export async function runIngest(options: {
  runId: string;
  storyboardId?: string;
  sourceDir?: string;
  mediaRootOverride?: string;
}): Promise<IngestReport> {
  const { runId, storyboardId = "launch.en", mediaRootOverride } = options;
  const paths = getProjectPaths(mediaRootOverride);
  const toolchain = loadLocalToolchainConfig(mediaRootOverride);

  const sourceDir = path.resolve(
    options.sourceDir ?? path.join(paths.unityProjectDir, "Recordings", runId),
  );
  const workDir = getRunWorkDir(runId, mediaRootOverride);
  const workCapturesDir = path.join(workDir, "captures");
  const workEventsDir = path.join(workDir, "events");
  const workResultsDir = path.join(workDir, "results");
  const workPngDir = path.join(workDir, "png");
  const workEvidenceDir = path.join(workDir, "evidence");

  fs.mkdirSync(workCapturesDir, { recursive: true });
  fs.mkdirSync(workEventsDir, { recursive: true });
  fs.mkdirSync(workResultsDir, { recursive: true });
  fs.mkdirSync(workPngDir, { recursive: true });
  fs.mkdirSync(workEvidenceDir, { recursive: true });

  const storyboard = loadStoryboard(storyboardId, mediaRootOverride);
  const requiredDemoIds = [...new Set(storyboard.segments.map((s) => s.demoId))];

  const manifest: RunManifest = await createOrLoadRunManifest(
    runId,
    toolchain.ffmpegPath,
    toolchain.ffprobePath,
    mediaRootOverride,
  );
  manifest.project = await detectProjectMetadata(mediaRootOverride);

  // Build & persist verified EvidenceManifest into run work dir
  const evidenceManifest = buildVerifiedEvidenceManifest(mediaRootOverride);
  const evidenceRel = "evidence/v0.1.0.json";
  const evidenceAbs = path.join(workDir, evidenceRel);
  writeJsonAtomic(evidenceAbs, evidenceManifest);
  manifest.evidencePath = evidenceRel;

  const storyboardPath = path.join(paths.configDir, "storyboards", `${storyboardId}.json`);
  const narrationPath = path.join(paths.configDir, "narration", `${storyboardId}.json`);
  manifest.configHashes = {
    storyboard: fs.existsSync(storyboardPath) ? sha256File(storyboardPath) : "",
    narration: fs.existsSync(narrationPath) ? sha256File(narrationPath) : "",
    evidence: sha256File(evidenceAbs),
  };

  const errors: string[] = [];
  const ingestedDemos: string[] = [];
  const ingestedPngs: string[] = [];
  const ingestedInspectors: string[] = [];
  const missingDemos: string[] = [];

  // Copy capture-summary.json if present for provenance
  const summarySrc = path.join(sourceDir, "capture-summary.json");
  if (fs.existsSync(summarySrc)) {
    fs.copyFileSync(summarySrc, path.join(workDir, "capture-summary.json"));
  }

  // Ingest any diagnostic PNGs from sourceDir/png/*.png or sourceDir/*.png
  const pngSearchDirs = [path.join(sourceDir, "png"), path.join(sourceDir, "screenshots"), sourceDir];
  const seenPngNames = new Set<string>();
  for (const dir of pngSearchDirs) {
    if (!fs.existsSync(dir) || !fs.statSync(dir).isDirectory()) {
      continue;
    }
    for (const file of fs.readdirSync(dir)) {
      if (!file.toLowerCase().endsWith(".png") || seenPngNames.has(file)) {
        continue;
      }
      const srcPng = path.join(dir, file);
      if (!fs.statSync(srcPng).isFile()) {
        continue;
      }
      const dstPng = path.join(workPngDir, file);
      fs.copyFileSync(srcPng, dstPng);
      const dec = await verifyDecodeIntegrity(toolchain.ffmpegPath, dstPng);
      if (!dec.ok) {
        errors.push(`Diagnostic PNG '${file}' failed decode integrity: ${dec.stderr}`);
      } else {
        seenPngNames.add(file);
        ingestedPngs.push(file);
      }
    }
  }

  // Ingest Unity Editor inspector captures from sourceDir/inspectors/*.png -> work/<runId>/png/inspectors/
  const inspectorsSrcDir = path.join(sourceDir, "inspectors");
  const workInspectorsDir = path.join(workPngDir, "inspectors");
  if (fs.existsSync(inspectorsSrcDir) && fs.statSync(inspectorsSrcDir).isDirectory()) {
    fs.mkdirSync(workInspectorsDir, { recursive: true });
    for (const file of fs.readdirSync(inspectorsSrcDir).sort()) {
      if (!file.toLowerCase().endsWith(".png")) {
        continue;
      }
      const srcPng = path.join(inspectorsSrcDir, file);
      if (!fs.statSync(srcPng).isFile()) {
        continue;
      }
      const dstPng = path.join(workInspectorsDir, file);
      fs.copyFileSync(srcPng, dstPng);
      const dec = await verifyDecodeIntegrity(toolchain.ffmpegPath, dstPng);
      if (!dec.ok) {
        errors.push(`Inspector PNG 'inspectors/${file}' failed decode integrity: ${dec.stderr}`);
      } else {
        ingestedInspectors.push(file);
      }
    }
  }

  // Keep existing manually imported captures if not overwritten
  const captureMap = new Map<string, RunManifestCaptureEntry>();
  for (const existing of manifest.captures) {
    captureMap.set(existing.demoId, existing);
  }

  // Discover and ingest each required demo
  for (const demoId of requiredDemoIds) {
    const mp4Src = findFirstExisting([
      path.join(sourceDir, "captures", `${demoId}.mp4`),
      path.join(sourceDir, `${demoId}.mp4`),
      path.join(workCapturesDir, `${demoId}.mp4`),
    ]);

    const eventsSrc = findFirstExisting([
      path.join(sourceDir, "events", `${demoId}.events.json`),
      path.join(sourceDir, "events", `${demoId}.json`),
      path.join(workEventsDir, `${demoId}.events.json`),
    ]);

    const resultSrc = findFirstExisting([
      path.join(sourceDir, "results", `${demoId}.result.json`),
      path.join(sourceDir, "results", `${demoId}.json`),
      path.join(workResultsDir, `${demoId}.result.json`),
    ]);

    let eventsRel: string | undefined;
    if (eventsSrc) {
      const dstEvents = path.join(workEventsDir, `${demoId}.events.json`);
      if (path.resolve(eventsSrc) !== path.resolve(dstEvents)) {
        fs.copyFileSync(eventsSrc, dstEvents);
      }
      eventsRel = `events/${demoId}.events.json`;
    }

    let resultRel: string | undefined;
    if (resultSrc) {
      const dstResult = path.join(workResultsDir, `${demoId}.result.json`);
      if (path.resolve(resultSrc) !== path.resolve(dstResult)) {
        fs.copyFileSync(resultSrc, dstResult);
      }
      resultRel = `results/${demoId}.result.json`;
    }

    if (mp4Src) {
      const dstMp4 = path.join(workCapturesDir, `${demoId}.mp4`);
      if (path.resolve(mp4Src) !== path.resolve(dstMp4)) {
        fs.copyFileSync(mp4Src, dstMp4);
      }

      try {
        const probe = await probeMedia(toolchain.ffprobePath, dstMp4);
        const dec = await verifyDecodeIntegrity(toolchain.ffmpegPath, dstMp4);
        if (!dec.ok || !probe.video || (probe.video.nbReadFrames ?? 0) <= 0) {
          errors.push(`Capture '${demoId}.mp4' failed probe/decode verification: ${dec.stderr}`);
          captureMap.set(demoId, {
            demoId,
            path: `captures/${demoId}.mp4`,
            sha256: sha256File(dstMp4),
            source: "unity-gameview",
            width: probe.video?.width ?? 1,
            height: probe.video?.height ?? 1,
            fps: probe.video?.avgFps ?? 60,
            frameCount: probe.video?.nbReadFrames ?? 0,
            eventsPath: eventsRel,
            resultPath: resultRel,
            status: "failed",
          });
        } else {
          captureMap.set(demoId, {
            demoId,
            path: `captures/${demoId}.mp4`,
            sha256: sha256File(dstMp4),
            source: demoId === "geometry" ? "unity-editor-capture" : "unity-gameview",
            width: probe.video.width,
            height: probe.video.height,
            fps: Math.round(probe.video.avgFps ?? probe.video.rFps ?? 60),
            frameCount: probe.video.nbReadFrames ?? probe.video.nbContainerFrames ?? 0,
            eventsPath: eventsRel,
            resultPath: resultRel,
            status: "pass",
          });
          ingestedDemos.push(demoId);
        }
      } catch (err) {
        errors.push(`Failed probing '${demoId}': ${err instanceof Error ? err.message : String(err)}`);
      }
    } else if (demoId === "geometry") {
      // Geometry segment may be delivered via high-res Variant A diagnostic PNGs (geometry.png + editor-*.png)
      const geometryPng = findFirstExisting([
        path.join(workPngDir, "geometry.png"),
        path.join(workPngDir, "editor-graph.png"),
      ]);
      if (geometryPng) {
        const probe = await probeMedia(toolchain.ffprobePath, geometryPng);
        const relPath = toPosixPath(path.relative(workDir, geometryPng));
        captureMap.set(demoId, {
          demoId,
          path: relPath,
          sha256: sha256File(geometryPng),
          source: "unity-editor-capture",
          width: probe.video?.width ?? 1920,
          height: probe.video?.height ?? 1080,
          fps: 30,
          frameCount: 1,
          eventsPath: eventsRel,
          resultPath: resultRel,
          status: "pass",
        });
        ingestedDemos.push(demoId);
      } else {
        missingDemos.push(demoId);
      }
    } else if (captureMap.get(demoId)?.status === "pass") {
      ingestedDemos.push(demoId);
    } else {
      missingDemos.push(demoId);
    }
  }

  manifest.captures = [...captureMap.values()].sort((a, b) => a.demoId.localeCompare(b.demoId));

  const waitingForImport = missingDemos.length > 0;
  if (errors.length > 0) {
    manifest.status = "failed";
  } else if (waitingForImport) {
    manifest.status = "waiting_for_import";
  } else {
    manifest.status = "captured";
  }

  const manifestPath = saveRunManifest(manifest, mediaRootOverride);

  return {
    ok: errors.length === 0 && !waitingForImport,
    waitingForImport,
    runId,
    sourceDir,
    workDir,
    ingestedDemos,
    ingestedPngs,
    ingestedInspectors,
    missingDemos,
    errors,
    manifestPath,
  };
}

/**
 * Manual fallback import (Variant B): validates a single external clip or PNG via ffprobe,
 * copies it into work/<runId>/captures/ (or png/), computes SHA-256, and registers provenance as "manual-import".
 */
export async function runImport(options: {
  runId: string;
  demoId: string;
  filePath: string;
  mediaRootOverride?: string;
}): Promise<{ ok: boolean; capture: RunManifestCaptureEntry; manifestPath: string }> {
  const { runId, demoId, filePath, mediaRootOverride } = options;
  const toolchain = loadLocalToolchainConfig(mediaRootOverride);

  const absSrc = path.resolve(filePath);
  if (!fs.existsSync(absSrc) || !fs.statSync(absSrc).isFile()) {
    throw new Error(`Import file not found: ${absSrc}`);
  }

  const workDir = getRunWorkDir(runId, mediaRootOverride);
  const ext = path.extname(absSrc).toLowerCase() || ".mp4";
  const isImage = ext === ".png" || ext === ".jpg" || ext === ".jpeg";
  const subDir = isImage ? "png" : "captures";
  const dstDir = path.join(workDir, subDir);
  fs.mkdirSync(dstDir, { recursive: true });

  const dstFile = path.join(dstDir, `${demoId}${ext}`);
  fs.copyFileSync(absSrc, dstFile);

  const probe = await probeMedia(toolchain.ffprobePath, dstFile);
  const dec = await verifyDecodeIntegrity(toolchain.ffmpegPath, dstFile);
  if (!dec.ok || !probe.video) {
    throw new Error(`Imported file failed ffprobe/decode validation: ${dec.stderr}`);
  }

  const manifest = await createOrLoadRunManifest(
    runId,
    toolchain.ffmpegPath,
    toolchain.ffprobePath,
    mediaRootOverride,
  );

  const entry: RunManifestCaptureEntry = {
    demoId,
    path: `${subDir}/${demoId}${ext}`,
    sha256: sha256File(dstFile),
    source: "manual-import",
    width: probe.video.width,
    height: probe.video.height,
    fps: isImage ? 30 : Math.round(probe.video.avgFps ?? probe.video.rFps ?? 30),
    frameCount: isImage ? 1 : (probe.video.nbReadFrames ?? probe.video.nbContainerFrames ?? 1),
    status: "pass",
  };

  manifest.captures = manifest.captures.filter((c) => c.demoId !== demoId);
  manifest.captures.push(entry);
  manifest.captures.sort((a, b) => a.demoId.localeCompare(b.demoId));
  manifest.status = "captured";

  const manifestPath = saveRunManifest(manifest, mediaRootOverride);
  return { ok: true, capture: entry, manifestPath };
}
