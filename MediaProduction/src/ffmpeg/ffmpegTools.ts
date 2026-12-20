import fs from "node:fs";
import path from "node:path";
import { runProcess } from "../process/spawnRunner.js";
import { parseFractionRate } from "../timeline/frameMath.js";

export interface ProbeStreamInfo {
  index: number;
  codecType: string;
  codecName: string;
  width?: number;
  height?: number;
  pixFmt?: string;
  rFrameRate?: string;
  avgFrameRate?: string;
  nbFrames?: number;
  nbReadFrames?: number;
  durationSec?: number;
}

export interface MediaProbeSummary {
  filePath: string;
  fileBytes: number;
  formatName: string;
  durationSec: number | null;
  bitRate: number | null;
  video: {
    codecName: string;
    width: number;
    height: number;
    pixFmt: string | null;
    rFps: number | null;
    avgFps: number | null;
    isCfr: boolean;
    nbReadFrames: number | null;
    nbContainerFrames: number | null;
  } | null;
  hasAudio: boolean;
  streams: ProbeStreamInfo[];
}

export interface DecodeCheckResult {
  ok: boolean;
  stderr: string;
  durationMs: number;
}

export async function probeMedia(ffprobePath: string, filePath: string): Promise<MediaProbeSummary> {
  const res = await runProcess(ffprobePath, [
    "-v",
    "error",
    "-show_format",
    "-show_streams",
    "-count_frames",
    "-of",
    "json",
    filePath,
  ]);

  if (res.exitCode !== 0) {
    throw new Error(`ffprobe failed (code ${res.exitCode}) on ${filePath}: ${res.stderr.trim()}`);
  }

  const parsed = JSON.parse(res.stdout) as {
    format?: { format_name?: string; duration?: string; bit_rate?: string };
    streams?: Array<Record<string, unknown>>;
  };

  const streams: ProbeStreamInfo[] = (parsed.streams ?? []).map((s) => ({
    index: Number(s.index ?? 0),
    codecType: String(s.codec_type ?? ""),
    codecName: String(s.codec_name ?? ""),
    width: s.width !== undefined ? Number(s.width) : undefined,
    height: s.height !== undefined ? Number(s.height) : undefined,
    pixFmt: typeof s.pix_fmt === "string" ? s.pix_fmt : undefined,
    rFrameRate: typeof s.r_frame_rate === "string" ? s.r_frame_rate : undefined,
    avgFrameRate: typeof s.avg_frame_rate === "string" ? s.avg_frame_rate : undefined,
    nbFrames: s.nb_frames !== undefined && s.nb_frames !== "N/A" ? Number(s.nb_frames) : undefined,
    nbReadFrames:
      s.nb_read_frames !== undefined && s.nb_read_frames !== "N/A" ? Number(s.nb_read_frames) : undefined,
    durationSec: s.duration !== undefined && s.duration !== "N/A" ? Number(s.duration) : undefined,
  }));

  const videoStream = streams.find((s) => s.codecType === "video");
  const hasAudio = streams.some((s) => s.codecType === "audio");

  let video: MediaProbeSummary["video"] = null;
  if (videoStream) {
    const rFps = parseFractionRate(videoStream.rFrameRate);
    const avgFps = parseFractionRate(videoStream.avgFrameRate);
    const isCfr = rFps !== null && avgFps !== null && Math.abs(rFps - avgFps) <= 0.05;
    video = {
      codecName: videoStream.codecName,
      width: videoStream.width ?? 0,
      height: videoStream.height ?? 0,
      pixFmt: videoStream.pixFmt ?? null,
      rFps,
      avgFps,
      isCfr,
      nbReadFrames: videoStream.nbReadFrames ?? null,
      nbContainerFrames: videoStream.nbFrames ?? null,
    };
  }

  const stat = fs.statSync(filePath);
  const formatDur = parsed.format?.duration ? Number(parsed.format.duration) : null;
  const bitRate = parsed.format?.bit_rate ? Number(parsed.format.bit_rate) : null;

  return {
    filePath,
    fileBytes: stat.size,
    formatName: parsed.format?.format_name ?? "unknown",
    durationSec: formatDur !== null && Number.isFinite(formatDur) ? formatDur : null,
    bitRate: bitRate !== null && Number.isFinite(bitRate) ? bitRate : null,
    video,
    hasAudio,
    streams,
  };
}

export async function verifyDecodeIntegrity(ffmpegPath: string, filePath: string): Promise<DecodeCheckResult> {
  const res = await runProcess(ffmpegPath, [
    "-v",
    "error",
    "-xerror",
    "-i",
    filePath,
    "-f",
    "null",
    "-",
  ]);
  return {
    ok: res.exitCode === 0 && res.stderr.trim().length === 0,
    stderr: res.stderr.trim(),
    durationMs: res.durationMs,
  };
}

export async function generateSyntheticTestFixture(
  ffmpegPath: string,
  outputPath: string,
  options: { width?: number; height?: number; fps?: number; durationSec?: number } = {},
): Promise<void> {
  const width = options.width ?? 1920;
  const height = options.height ?? 1080;
  const fps = options.fps ?? 60;
  const durationSec = options.durationSec ?? 3;

  fs.mkdirSync(path.dirname(outputPath), { recursive: true });

  const args = [
    "-hide_banner",
    "-y",
    "-f",
    "lavfi",
    "-i",
    `testsrc2=size=${width}x${height}:rate=${fps}:duration=${durationSec}`,
    "-an",
    "-vf",
    "format=yuv420p",
    "-c:v",
    "libx264",
    "-preset",
    "fast",
    "-crf",
    "18",
    "-movflags",
    "+faststart",
    outputPath,
  ];

  const res = await runProcess(ffmpegPath, args);
  if (res.exitCode !== 0) {
    throw new Error(`Failed to generate synthetic fixture (code ${res.exitCode}): ${res.stderr.trim()}`);
  }
}

export async function encodeSilentDeliveryMp4(
  ffmpegPath: string,
  inputPath: string,
  outputPath: string,
  options: { fps?: number; crf?: number; preset?: string } = {},
): Promise<void> {
  const fps = options.fps ?? 30;
  const crf = options.crf ?? 19;
  const preset = options.preset ?? "medium";

  fs.mkdirSync(path.dirname(outputPath), { recursive: true });

  const args = [
    "-hide_banner",
    "-y",
    "-i",
    inputPath,
    "-map",
    "0:v:0",
    "-an",
    "-vf",
    `fps=${fps},scale=out_range=tv:out_color_matrix=bt709,format=yuv420p`,
    "-pix_fmt",
    "yuv420p",
    "-color_range",
    "tv",
    "-colorspace",
    "bt709",
    "-color_primaries",
    "bt709",
    "-color_trc",
    "bt709",
    "-c:v",
    "libx264",
    "-preset",
    preset,
    "-crf",
    String(crf),
    "-movflags",
    "+faststart",
    outputPath,
  ];

  const res = await runProcess(ffmpegPath, args);
  if (res.exitCode !== 0) {
    throw new Error(`Silent MP4 encode failed (code ${res.exitCode}): ${res.stderr.trim()}`);
  }
}

export async function exportTwoPassGif(
  ffmpegPath: string,
  inputPath: string,
  palettePath: string,
  outputPath: string,
  options: {
    width?: number;
    fps?: number;
    dither?: string;
    startSec?: number;
    durationSec?: number;
    maxBytes?: number;
  } = {},
): Promise<{ bytes: number; width: number; fps: number }> {
  const baseWidth = options.width ?? 800;
  const baseFps = options.fps ?? 15;
  const dither = options.dither ?? "sierra2_4a";
  const startSec = options.startSec ?? 0;
  const durationSec = options.durationSec;
  const maxBytes = options.maxBytes;

  fs.mkdirSync(path.dirname(palettePath), { recursive: true });
  fs.mkdirSync(path.dirname(outputPath), { recursive: true });

  // Adaptive quality ladder to respect README size budgets without crushing readability
  const attempts: Array<{ width: number; fps: number; dither: string }> = [
    { width: baseWidth, fps: baseFps, dither },
    { width: Math.round((baseWidth * 0.85) / 2) * 2, fps: Math.min(baseFps, 12), dither: "bayer:bayer_scale=3" },
    { width: Math.round((baseWidth * 0.72) / 2) * 2, fps: Math.min(baseFps, 10), dither: "bayer:bayer_scale=5" },
    { width: 640, fps: 10, dither: "none" },
  ];

  let lastBytes = 0;
  let lastWidth = baseWidth;
  let lastFps = baseFps;

  for (const attempt of attempts) {
    const trimArgs: string[] = [];
    if (startSec > 0) {
      trimArgs.push("-ss", startSec.toFixed(3));
    }
    if (durationSec !== undefined && durationSec > 0) {
      trimArgs.push("-t", durationSec.toFixed(3));
    }

    const pass1Args = [
      "-hide_banner",
      "-y",
      ...trimArgs,
      "-i",
      inputPath,
      "-vf",
      `fps=${attempt.fps},scale=${attempt.width}:-2:flags=lanczos,palettegen=stats_mode=diff`,
      "-frames:v",
      "1",
      palettePath,
    ];
    const res1 = await runProcess(ffmpegPath, pass1Args);
    if (res1.exitCode !== 0) {
      throw new Error(`GIF palettegen failed (code ${res1.exitCode}): ${res1.stderr.trim()}`);
    }

    const pass2Args = [
      "-hide_banner",
      "-y",
      ...trimArgs,
      "-i",
      inputPath,
      "-i",
      palettePath,
      "-filter_complex",
      `[0:v]fps=${attempt.fps},scale=${attempt.width}:-2:flags=lanczos[v];[v][1:v]paletteuse=dither=${attempt.dither}`,
      "-loop",
      "0",
      outputPath,
    ];
    const res2 = await runProcess(ffmpegPath, pass2Args);
    if (res2.exitCode !== 0) {
      throw new Error(`GIF paletteuse failed (code ${res2.exitCode}): ${res2.stderr.trim()}`);
    }

    lastBytes = fs.statSync(outputPath).size;
    lastWidth = attempt.width;
    lastFps = attempt.fps;

    if (!maxBytes || lastBytes <= maxBytes) {
      return { bytes: lastBytes, width: lastWidth, fps: lastFps };
    }
  }

  return { bytes: lastBytes, width: lastWidth, fps: lastFps };
}

export async function generateSegmentStripJpg(
  ffmpegPath: string,
  inputPath: string,
  outputPath: string,
  frameIndices: number[],
  options: { tileWidth?: number; maxBytes?: number } = {},
): Promise<{ bytes: number; quality: number }> {
  const tileWidth = options.tileWidth ?? 480;
  const maxBytes = options.maxBytes ?? 250 * 1024;
  fs.mkdirSync(path.dirname(outputPath), { recursive: true });

  const selectExpr = frameIndices.map((f) => `eq(n\\,${f})`).join("+");
  const cols = frameIndices.length;
  const qualityLadder = [5, 7, 10, 14, 18];
  let lastSize = 0;

  for (const q of qualityLadder) {
    const args = [
      "-hide_banner",
      "-y",
      "-i",
      inputPath,
      "-vf",
      `select='${selectExpr}',scale=${tileWidth}:-2:flags=lanczos,tile=${cols}x1`,
      "-fps_mode",
      "vfr",
      "-frames:v",
      "1",
      "-q:v",
      String(q),
      outputPath,
    ];
    const res = await runProcess(ffmpegPath, args);
    if (res.exitCode !== 0) {
      throw new Error(`Segment strip generation failed (code ${res.exitCode}): ${res.stderr.trim()}`);
    }
    lastSize = fs.statSync(outputPath).size;
    if (lastSize <= maxBytes) {
      return { bytes: lastSize, quality: q };
    }
  }

  return { bytes: lastSize, quality: 18 };
}

export async function convertImageToPreviewJpg(
  ffmpegPath: string,
  inputPath: string,
  outputPath: string,
  options: { maxWidth?: number; maxBytes?: number } = {},
): Promise<{ bytes: number; quality: number }> {
  const maxWidth = options.maxWidth ?? 768;
  const maxBytes = options.maxBytes ?? 220 * 1024;
  fs.mkdirSync(path.dirname(outputPath), { recursive: true });

  const qualityLadder = [5, 7, 10, 14];
  let lastSize = 0;

  for (const q of qualityLadder) {
    const args = [
      "-hide_banner",
      "-y",
      "-i",
      inputPath,
      "-vf",
      `scale='min(${maxWidth},iw)':-2:flags=lanczos`,
      "-frames:v",
      "1",
      "-q:v",
      String(q),
      outputPath,
    ];
    const res = await runProcess(ffmpegPath, args);
    if (res.exitCode !== 0) {
      throw new Error(`Preview JPEG conversion failed (code ${res.exitCode}): ${res.stderr.trim()}`);
    }
    lastSize = fs.statSync(outputPath).size;
    if (lastSize <= maxBytes) {
      return { bytes: lastSize, quality: q };
    }
  }

  return { bytes: lastSize, quality: 14 };
}

export async function extractExactFramePng(
  ffmpegPath: string,
  inputPath: string,
  outputPath: string,
  frameIndex: number,
): Promise<void> {
  if (!Number.isInteger(frameIndex) || frameIndex < 0) {
    throw new RangeError(`frameIndex must be a non-negative integer, got ${frameIndex}`);
  }

  fs.mkdirSync(path.dirname(outputPath), { recursive: true });

  const args = [
    "-hide_banner",
    "-y",
    "-i",
    inputPath,
    "-vf",
    `select=eq(n\\,${frameIndex})`,
    "-fps_mode",
    "vfr",
    "-frames:v",
    "1",
    outputPath,
  ];

  const res = await runProcess(ffmpegPath, args);
  if (res.exitCode !== 0) {
    throw new Error(`Exact frame PNG extraction failed (code ${res.exitCode}): ${res.stderr.trim()}`);
  }
}

export async function generateContactSheetJpg(
  ffmpegPath: string,
  inputPath: string,
  outputPath: string,
  options: {
    fps?: number;
    tileWidth?: number;
    cols?: number;
    rows?: number;
    maxBytes?: number;
  } = {},
): Promise<{ bytes: number; quality: number }> {
  const fps = options.fps ?? 2;
  const tileWidth = options.tileWidth ?? 480;
  const cols = options.cols ?? 3;
  const rows = options.rows ?? 2;
  const maxBytes = options.maxBytes ?? 350 * 1024;

  fs.mkdirSync(path.dirname(outputPath), { recursive: true });

  const qualityLadder = [5, 7, 10, 14, 18];
  let lastSize = 0;

  for (const q of qualityLadder) {
    const args = [
      "-hide_banner",
      "-y",
      "-i",
      inputPath,
      "-vf",
      `fps=${fps},scale=${tileWidth}:-2:flags=lanczos,tile=${cols}x${rows}`,
      "-frames:v",
      "1",
      "-q:v",
      String(q),
      outputPath,
    ];
    const res = await runProcess(ffmpegPath, args);
    if (res.exitCode !== 0) {
      throw new Error(`Contact sheet generation failed (code ${res.exitCode}): ${res.stderr.trim()}`);
    }

    lastSize = fs.statSync(outputPath).size;
    if (lastSize <= maxBytes) {
      return { bytes: lastSize, quality: q };
    }
  }

  throw new Error(
    `Generated contact-sheet.jpg (${lastSize} bytes) exceeded budget (${maxBytes} bytes) even at lowest quality`,
  );
}
