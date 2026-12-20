import fs from "node:fs";
import path from "node:path";
import { bundle } from "@remotion/bundler";
import { renderMedia, selectComposition } from "@remotion/renderer";
import type { SmokeRenderProps } from "../../remotion/src/types.js";
import { loadLocalToolchainConfig } from "../config/localConfig.js";
import { getProjectPaths, toPosixPath } from "../config/paths.js";
import {
  encodeSilentDeliveryMp4,
  exportTwoPassGif,
  extractExactFramePng,
  generateContactSheetJpg,
  generateSyntheticTestFixture,
  probeMedia,
  verifyDecodeIntegrity,
  type MediaProbeSummary,
} from "../ffmpeg/ffmpegTools.js";
import { SchemaRegistry } from "../schemas/validator.js";
import { convertDurationFrames } from "../timeline/frameMath.js";

export interface SmokeArtifactVerification {
  path: string;
  bytes: number;
  probe: MediaProbeSummary;
  decodeOk: boolean;
  decodeStderr: string;
  assertions: string[];
}

export interface SmokeReport {
  ok: boolean;
  timestampUtc: string;
  workDir: string;
  propsPath: string;
  artifacts: {
    fixtureMp4: SmokeArtifactVerification;
    remotionMasterMp4: SmokeArtifactVerification;
    deliveryMp4: SmokeArtifactVerification;
    previewGif: SmokeArtifactVerification;
    exactFramePng: SmokeArtifactVerification;
    contactSheetJpg: {
      path: string;
      bytes: number;
      quality: number;
      within350KbLimit: boolean;
      decodeOk: boolean;
      probe: MediaProbeSummary;
    };
  };
  errors: string[];
}

export async function runP0Smoke(mediaRootOverride?: string): Promise<SmokeReport> {
  const paths = getProjectPaths(mediaRootOverride);
  const toolchain = loadLocalToolchainConfig(mediaRootOverride);
  const errors: string[] = [];

  const smokeWorkDir = path.join(paths.workDir, "p0-smoke");
  const stagingSmokeDir = path.join(paths.remotionStagingDir, "p0-smoke");
  fs.mkdirSync(smokeWorkDir, { recursive: true });
  fs.mkdirSync(stagingSmokeDir, { recursive: true });

  const fixturePath = path.join(smokeWorkDir, "fixture_60fps.mp4");
  const stagedFixturePath = path.join(stagingSmokeDir, "fixture_60fps.mp4");
  const propsPath = path.join(smokeWorkDir, "render-props.json");
  const remotionMasterPath = path.join(smokeWorkDir, "remotion-master.mp4");
  const deliveryMp4Path = path.join(smokeWorkDir, "smoke-silent-delivery.mp4");
  const palettePath = path.join(smokeWorkDir, "palette.png");
  const previewGifPath = path.join(smokeWorkDir, "smoke-preview.gif");
  const exactFramePngPath = path.join(smokeWorkDir, "smoke-frame-045.png");
  const contactSheetPath = path.join(smokeWorkDir, "contact-sheet.jpg");
  const reportPath = path.join(smokeWorkDir, "smoke-report.json");

  const sourceFps = 60 as const;
  const outputFps = 30 as const;
  const durationSec = 3;
  const sourceFrames = sourceFps * durationSec;
  const outputFrames = convertDurationFrames(sourceFrames, sourceFps, outputFps);

  // 1. Generate 3s 60 FPS 1920x1080 synthetic TEST FIXTURE clip
  await generateSyntheticTestFixture(toolchain.ffmpegPath, fixturePath, {
    width: 1920,
    height: 1080,
    fps: sourceFps,
    durationSec,
  });

  const fixtureProbe = await probeMedia(toolchain.ffprobePath, fixturePath);
  const fixtureDecode = await verifyDecodeIntegrity(toolchain.ffmpegPath, fixturePath);
  const fixtureAssertions: string[] = [];
  if (!fixtureDecode.ok) {
    errors.push(`Fixture decode failed: ${fixtureDecode.stderr}`);
  }
  if (fixtureProbe.video?.width !== 1920 || fixtureProbe.video?.height !== 1080) {
    errors.push(`Fixture resolution mismatch: ${fixtureProbe.video?.width}x${fixtureProbe.video?.height}`);
  } else {
    fixtureAssertions.push("1920x1080");
  }
  if (fixtureProbe.video?.nbReadFrames !== sourceFrames) {
    errors.push(`Fixture frame count mismatch: expected ${sourceFrames}, got ${fixtureProbe.video?.nbReadFrames}`);
  } else {
    fixtureAssertions.push(`${sourceFrames} read frames @ 60 fps`);
  }

  // Stage fixture under remotion/public/_staging/ (gitignored) for Remotion staticFile()
  fs.copyFileSync(fixturePath, stagedFixturePath);
  const publicClipPath = toPosixPath(path.relative(paths.remotionPublicDir, stagedFixturePath));

  // 2. Build & schema-validate SmokeRenderProps JSON
  const renderProps: SmokeRenderProps = {
    schemaVersion: 1,
    fixtureLabel: "TEST FIXTURE · P0 SMOKE",
    sourceClipPublicPath: publicClipPath,
    sourceFps,
    outputFps,
    durationInFrames: outputFrames,
    title: "Platform Navigation 2D",
    subtitle: "P0 Remotion + FFmpeg Pipeline Smoke Verification",
    captionLines: [
      "Surface-based 2D navigation for platformers in Unity 6.",
      "Synthetic TEST FIXTURE (60 FPS) rendered at 1080p 30 FPS CFR.",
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

  const registry = new SchemaRegistry(paths.schemasDir);
  const propsCheck = registry.validate("smoke-props.schema.json", renderProps);
  if (!propsCheck.valid) {
    throw new Error(`SmokeRenderProps failed schema validation: ${propsCheck.errors.join("; ")}`);
  }

  fs.writeFileSync(propsPath, JSON.stringify(renderProps, null, 2) + "\n", "utf-8");

  // 3. Bundle & Render Remotion composition (30 FPS 1920x1080)
  const serveUrl = await bundle({
    entryPoint: paths.remotionEntry,
    publicDir: paths.remotionPublicDir,
  });

  const composition = await selectComposition({
    serveUrl,
    id: "P0Smoke16x9",
    inputProps: renderProps as unknown as Record<string, unknown>,
  });

  await renderMedia({
    composition,
    serveUrl,
    codec: "h264",
    pixelFormat: "yuv420p",
    outputLocation: remotionMasterPath,
    inputProps: renderProps as unknown as Record<string, unknown>,
    muted: true,
    overwrite: true,
    concurrency: 2,
  });

  const masterProbe = await probeMedia(toolchain.ffprobePath, remotionMasterPath);
  const masterDecode = await verifyDecodeIntegrity(toolchain.ffmpegPath, remotionMasterPath);
  const masterAssertions: string[] = [];
  if (!masterDecode.ok) {
    errors.push(`Remotion master decode failed: ${masterDecode.stderr}`);
  }
  if (masterProbe.video?.nbReadFrames !== outputFrames) {
    errors.push(`Remotion master frame count mismatch: expected ${outputFrames}, got ${masterProbe.video?.nbReadFrames}`);
  } else {
    masterAssertions.push(`${outputFrames} read frames @ 30 fps`);
  }

  // 4. FFmpeg delivery outputs:
  // (a) Silent delivery MP4: H.264, yuv420p, 30 fps CFR, -an, -movflags +faststart
  await encodeSilentDeliveryMp4(toolchain.ffmpegPath, remotionMasterPath, deliveryMp4Path, {
    fps: outputFps,
    crf: 19,
    preset: "medium",
  });

  const deliveryProbe = await probeMedia(toolchain.ffprobePath, deliveryMp4Path);
  const deliveryDecode = await verifyDecodeIntegrity(toolchain.ffmpegPath, deliveryMp4Path);
  const deliveryAssertions: string[] = [];
  if (!deliveryDecode.ok) {
    errors.push(`Delivery MP4 decode failed: ${deliveryDecode.stderr}`);
  }
  if (deliveryProbe.video?.codecName !== "h264") {
    errors.push(`Delivery MP4 codec expected h264, got ${deliveryProbe.video?.codecName}`);
  } else {
    deliveryAssertions.push("h264");
  }
  if (deliveryProbe.video?.pixFmt !== "yuv420p") {
    errors.push(`Delivery MP4 pix_fmt expected yuv420p, got ${deliveryProbe.video?.pixFmt}`);
  } else {
    deliveryAssertions.push("yuv420p");
  }
  if (!deliveryProbe.video?.isCfr || Math.abs((deliveryProbe.video?.avgFps ?? 0) - 30) > 0.05) {
    errors.push(
      `Delivery MP4 CFR check failed: rFps=${deliveryProbe.video?.rFps}, avgFps=${deliveryProbe.video?.avgFps}`,
    );
  } else {
    deliveryAssertions.push("30 fps CFR");
  }
  if (deliveryProbe.hasAudio) {
    errors.push("Delivery MP4 must be silent (no audio stream), but audio stream was detected");
  } else {
    deliveryAssertions.push("silent (-an)");
  }
  if (deliveryProbe.video?.nbReadFrames !== outputFrames) {
    errors.push(
      `Delivery MP4 frame count mismatch: expected ${outputFrames}, got ${deliveryProbe.video?.nbReadFrames}`,
    );
  } else {
    deliveryAssertions.push(`${outputFrames} read frames`);
  }

  // (b) Two-pass GIF from remotion master (palettegen=stats_mode=diff + paletteuse=dither=sierra2_4a, 800px, 15fps)
  await exportTwoPassGif(toolchain.ffmpegPath, remotionMasterPath, palettePath, previewGifPath, {
    width: 800,
    fps: 15,
    dither: "sierra2_4a",
  });

  const gifProbe = await probeMedia(toolchain.ffprobePath, previewGifPath);
  const gifDecode = await verifyDecodeIntegrity(toolchain.ffmpegPath, previewGifPath);
  const gifAssertions: string[] = [];
  if (!gifDecode.ok) {
    errors.push(`GIF decode failed: ${gifDecode.stderr}`);
  }
  if (gifProbe.video?.width !== 800 || gifProbe.video?.height !== 450) {
    errors.push(`GIF resolution expected 800x450, got ${gifProbe.video?.width}x${gifProbe.video?.height}`);
  } else {
    gifAssertions.push("800x450");
  }
  if ((gifProbe.video?.nbReadFrames ?? 0) < 40) {
    errors.push(`GIF frame count too low: ${gifProbe.video?.nbReadFrames}`);
  } else {
    gifAssertions.push(`${gifProbe.video?.nbReadFrames} frames @ ~15 fps`);
  }

  // (c) Exact-frame PNG (frame 45 = midpoint of 90-frame output)
  await extractExactFramePng(toolchain.ffmpegPath, deliveryMp4Path, exactFramePngPath, 45);
  const pngProbe = await probeMedia(toolchain.ffprobePath, exactFramePngPath);
  const pngDecode = await verifyDecodeIntegrity(toolchain.ffmpegPath, exactFramePngPath);
  const pngAssertions: string[] = [];
  if (!pngDecode.ok) {
    errors.push(`Exact-frame PNG decode failed: ${pngDecode.stderr}`);
  }
  if (pngProbe.video?.width !== 1920 || pngProbe.video?.height !== 1080) {
    errors.push(`PNG resolution expected 1920x1080, got ${pngProbe.video?.width}x${pngProbe.video?.height}`);
  } else {
    pngAssertions.push("1920x1080 exact frame #45");
  }

  // (d) Contact sheet JPEG <= 350 KB (safe for visual QA via read_file)
  const maxContactBytes = 350 * 1024;
  const contactMeta = await generateContactSheetJpg(toolchain.ffmpegPath, deliveryMp4Path, contactSheetPath, {
    fps: 2,
    tileWidth: 480,
    cols: 3,
    rows: 2,
    maxBytes: maxContactBytes,
  });
  const contactProbe = await probeMedia(toolchain.ffprobePath, contactSheetPath);
  const contactDecode = await verifyDecodeIntegrity(toolchain.ffmpegPath, contactSheetPath);
  const within350KbLimit = contactMeta.bytes <= maxContactBytes;
  if (!contactDecode.ok) {
    errors.push(`Contact sheet decode failed: ${contactDecode.stderr}`);
  }
  if (!within350KbLimit) {
    errors.push(`Contact sheet exceeds 350 KB limit: ${contactMeta.bytes} bytes`);
  }

  const report: SmokeReport = {
    ok: errors.length === 0,
    timestampUtc: new Date().toISOString(),
    workDir: smokeWorkDir,
    propsPath,
    artifacts: {
      fixtureMp4: {
        path: fixturePath,
        bytes: fixtureProbe.fileBytes,
        probe: fixtureProbe,
        decodeOk: fixtureDecode.ok,
        decodeStderr: fixtureDecode.stderr,
        assertions: fixtureAssertions,
      },
      remotionMasterMp4: {
        path: remotionMasterPath,
        bytes: masterProbe.fileBytes,
        probe: masterProbe,
        decodeOk: masterDecode.ok,
        decodeStderr: masterDecode.stderr,
        assertions: masterAssertions,
      },
      deliveryMp4: {
        path: deliveryMp4Path,
        bytes: deliveryProbe.fileBytes,
        probe: deliveryProbe,
        decodeOk: deliveryDecode.ok,
        decodeStderr: deliveryDecode.stderr,
        assertions: deliveryAssertions,
      },
      previewGif: {
        path: previewGifPath,
        bytes: gifProbe.fileBytes,
        probe: gifProbe,
        decodeOk: gifDecode.ok,
        decodeStderr: gifDecode.stderr,
        assertions: gifAssertions,
      },
      exactFramePng: {
        path: exactFramePngPath,
        bytes: pngProbe.fileBytes,
        probe: pngProbe,
        decodeOk: pngDecode.ok,
        decodeStderr: pngDecode.stderr,
        assertions: pngAssertions,
      },
      contactSheetJpg: {
        path: contactSheetPath,
        bytes: contactMeta.bytes,
        quality: contactMeta.quality,
        within350KbLimit,
        decodeOk: contactDecode.ok,
        probe: contactProbe,
      },
    },
    errors,
  };

  fs.writeFileSync(reportPath, JSON.stringify(report, null, 2) + "\n", "utf-8");
  return report;
}
