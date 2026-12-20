import fs from "node:fs";
import path from "node:path";
import { bundle } from "@remotion/bundler";
import { renderMedia, selectComposition } from "@remotion/renderer";
import type { LaunchRenderProps } from "../../remotion/src/launchTypes.js";
import { loadLocalToolchainConfig } from "../config/localConfig.js";
import { getProjectPaths } from "../config/paths.js";
import { encodeSilentDeliveryMp4, probeMedia } from "../ffmpeg/ffmpegTools.js";
import {
  getRunOutputDir,
  getRunWorkDir,
  loadRunManifest,
  saveRunManifest,
  sha256File,
  sha256String,
  writeJsonAtomic,
  type RunManifestOutputEntry,
} from "../manifest/runManifest.js";

export interface RenderStageReport {
  ok: boolean;
  runId: string;
  cached: boolean;
  cacheKey: string;
  masterPath: string;
  deliveryMp4Path: string;
  srtPath: string;
  bytes: number;
  frameCount: number;
  durationSec: number;
}

export function computeRenderCacheKey(
  renderPropsPath: string,
  remotionVersion: string,
  voiceMode: string,
): string {
  const propsHash = sha256File(renderPropsPath);
  return sha256String(`${propsHash}|remotion:${remotionVersion}|voice:${voiceMode}|target:linkedin-1080p30`);
}

export async function runRenderStage(options: {
  runId: string;
  target?: "linkedin";
  voiceMode?: "none" | "elevenlabs" | "local";
  resume?: boolean;
  force?: boolean;
  mediaRootOverride?: string;
}): Promise<RenderStageReport> {
  const { runId, voiceMode = "none", resume = false, force = false, mediaRootOverride } = options;

  if (voiceMode !== "none") {
    throw new Error(
      `Voice render mode '${voiceMode}' is not enabled in v1. Use '--voice none'.`,
    );
  }

  const paths = getProjectPaths(mediaRootOverride);
  const toolchain = loadLocalToolchainConfig(mediaRootOverride);
  const workDir = getRunWorkDir(runId, mediaRootOverride);
  const outputDir = getRunOutputDir(runId, mediaRootOverride);
  fs.mkdirSync(outputDir, { recursive: true });

  const manifest = loadRunManifest(runId, mediaRootOverride);
  if (!manifest) {
    throw new Error(`Run manifest not found for '${runId}'. Run ingest and timeline first.`);
  }

  const renderPropsPath = path.join(workDir, "render-props.json");
  const workSrtPath = path.join(workDir, "captions.en.srt");
  if (!fs.existsSync(renderPropsPath)) {
    throw new Error(`render-props.json not found at ${renderPropsPath}. Run timeline first.`);
  }

  const renderProps = JSON.parse(fs.readFileSync(renderPropsPath, "utf-8")) as LaunchRenderProps;
  const masterPath = path.join(workDir, "remotion-master.mp4");
  const deliveryMp4Path = path.join(outputDir, "NavMesh2D_LinkedIn_EN_Silent.mp4");
  const outSrtPath = path.join(outputDir, "captions.en.srt");
  const cacheMetaPath = path.join(workDir, "render-cache.json");

  const cacheKey = computeRenderCacheKey(renderPropsPath, manifest.toolchain.remotion, voiceMode);
  let cached = false;

  if (resume && !force && fs.existsSync(cacheMetaPath) && fs.existsSync(masterPath) && fs.existsSync(deliveryMp4Path)) {
    try {
      const prev = JSON.parse(fs.readFileSync(cacheMetaPath, "utf-8")) as { cacheKey?: string };
      if (prev.cacheKey === cacheKey) {
        cached = true;
      }
    } catch {
      cached = false;
    }
  }

  if (!cached) {
    const serveUrl = await bundle({
      entryPoint: paths.remotionEntry,
      publicDir: paths.remotionPublicDir,
    });

    const composition = await selectComposition({
      serveUrl,
      id: "Launch16x9",
      inputProps: renderProps as unknown as Record<string, unknown>,
    });

    // Render with bounded concurrency=2, retrying once with concurrency=1 on transient browser/FFmpeg failure
    try {
      await renderMedia({
        composition,
        serveUrl,
        codec: "h264",
        pixelFormat: "yuv420p",
        outputLocation: masterPath,
        inputProps: renderProps as unknown as Record<string, unknown>,
        muted: true,
        overwrite: true,
        concurrency: 2,
      });
    } catch (firstErr) {
      console.warn(
        `[render] Concurrency=2 failed (${firstErr instanceof Error ? firstErr.message : String(firstErr)}); retrying with concurrency=1...`,
      );
      await renderMedia({
        composition,
        serveUrl,
        codec: "h264",
        pixelFormat: "yuv420p",
        outputLocation: masterPath,
        inputProps: renderProps as unknown as Record<string, unknown>,
        muted: true,
        overwrite: true,
        concurrency: 1,
      });
    }

    await encodeSilentDeliveryMp4(toolchain.ffmpegPath, masterPath, deliveryMp4Path, {
      fps: renderProps.fps,
      crf: 19,
      preset: "medium",
    });

    writeJsonAtomic(cacheMetaPath, {
      cacheKey,
      renderedAtUtc: new Date().toISOString(),
      masterSha256: sha256File(masterPath),
      deliverySha256: sha256File(deliveryMp4Path),
    });
  }

  if (fs.existsSync(workSrtPath)) {
    fs.copyFileSync(workSrtPath, outSrtPath);
  }

  const probe = await probeMedia(toolchain.ffprobePath, deliveryMp4Path);
  const mp4Entry: RunManifestOutputEntry = {
    id: "linkedin-silent",
    kind: "mp4",
    root: "output",
    path: "NavMesh2D_LinkedIn_EN_Silent.mp4",
    sha256: sha256File(deliveryMp4Path),
    bytes: probe.fileBytes,
    width: probe.video?.width ?? renderProps.width,
    height: probe.video?.height ?? renderProps.height,
    fps: Math.round(probe.video?.avgFps ?? renderProps.fps),
    frameCount: probe.video?.nbReadFrames ?? renderProps.totalFrames,
    durationSec: probe.durationSec ?? Number((renderProps.totalFrames / renderProps.fps).toFixed(2)),
  };

  const srtEntry: RunManifestOutputEntry = {
    id: "captions-en",
    kind: "srt",
    root: "output",
    path: "captions.en.srt",
    sha256: sha256File(outSrtPath),
    bytes: fs.statSync(outSrtPath).size,
  };

  manifest.outputs = manifest.outputs.filter((o) => o.id !== mp4Entry.id && o.id !== srtEntry.id);
  manifest.outputs.push(mp4Entry, srtEntry);
  manifest.status = "rendered";
  saveRunManifest(manifest, mediaRootOverride);

  return {
    ok: true,
    runId,
    cached,
    cacheKey,
    masterPath,
    deliveryMp4Path,
    srtPath: outSrtPath,
    bytes: mp4Entry.bytes,
    frameCount: mp4Entry.frameCount ?? renderProps.totalFrames,
    durationSec: mp4Entry.durationSec ?? 0,
  };
}
