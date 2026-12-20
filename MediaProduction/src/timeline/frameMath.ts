/**
 * Deterministic integer-frame timeline math helpers.
 * All timeline ranges use half-open integer intervals [startFrame, endFrame).
 */

export function convertFrameIndex(sourceFrame: number, sourceFps: number, targetFps: number): number {
  if (!Number.isInteger(sourceFrame) || sourceFrame < 0) {
    throw new RangeError(`sourceFrame must be a non-negative integer, got ${sourceFrame}`);
  }
  if (!Number.isFinite(sourceFps) || sourceFps <= 0) {
    throw new RangeError(`sourceFps must be positive, got ${sourceFps}`);
  }
  if (!Number.isFinite(targetFps) || targetFps <= 0) {
    throw new RangeError(`targetFps must be positive, got ${targetFps}`);
  }

  return Math.floor((sourceFrame * targetFps) / sourceFps);
}

export function convertDurationFrames(sourceFrames: number, sourceFps: number, targetFps: number): number {
  if (!Number.isInteger(sourceFrames) || sourceFrames < 0) {
    throw new RangeError(`sourceFrames must be a non-negative integer, got ${sourceFrames}`);
  }
  if (!Number.isFinite(sourceFps) || sourceFps <= 0 || !Number.isFinite(targetFps) || targetFps <= 0) {
    throw new RangeError(`FPS values must be positive (source=${sourceFps}, target=${targetFps})`);
  }

  const scaled = (sourceFrames * targetFps) / sourceFps;
  return Math.round(scaled);
}

export function secondsToFrames(seconds: number, fps: number): number {
  if (!Number.isFinite(seconds) || seconds < 0) {
    throw new RangeError(`seconds must be non-negative, got ${seconds}`);
  }
  if (!Number.isFinite(fps) || fps <= 0) {
    throw new RangeError(`fps must be positive, got ${fps}`);
  }
  return Math.round(seconds * fps);
}

export function framesToMilliseconds(frames: number, fps: number): number {
  if (!Number.isInteger(frames) || frames < 0) {
    throw new RangeError(`frames must be a non-negative integer, got ${frames}`);
  }
  if (!Number.isFinite(fps) || fps <= 0) {
    throw new RangeError(`fps must be positive, got ${fps}`);
  }
  return Math.round((frames * 1000) / fps);
}

export function formatSrtTimestamp(frames: number, fps: number): string {
  const totalMs = framesToMilliseconds(frames, fps);
  const ms = totalMs % 1000;
  const totalSec = Math.floor(totalMs / 1000);
  const sec = totalSec % 60;
  const totalMin = Math.floor(totalSec / 60);
  const min = totalMin % 60;
  const hours = Math.floor(totalMin / 60);

  const pad2 = (n: number) => String(n).padStart(2, "0");
  const pad3 = (n: number) => String(n).padStart(3, "0");
  return `${pad2(hours)}:${pad2(min)}:${pad2(sec)},${pad3(ms)}`;
}

export function parseFractionRate(rate: string | undefined): number | null {
  if (!rate) {
    return null;
  }
  const trimmed = rate.trim();
  if (!trimmed || trimmed === "0/0") {
    return null;
  }
  const parts = trimmed.split("/");
  if (parts.length === 1) {
    const val = Number(parts[0]);
    return Number.isFinite(val) && val > 0 ? val : null;
  }
  if (parts.length === 2) {
    const num = Number(parts[0]);
    const den = Number(parts[1]);
    if (Number.isFinite(num) && Number.isFinite(den) && den > 0) {
      const val = num / den;
      return val > 0 ? val : null;
    }
  }
  return null;
}

export function validateHalfOpenFrameRange(
  startFrame: number,
  endFrame: number,
  totalFrames: number,
): { ok: boolean; error?: string } {
  if (!Number.isInteger(startFrame) || !Number.isInteger(endFrame) || !Number.isInteger(totalFrames)) {
    return { ok: false, error: "Frame boundaries must be integers." };
  }
  if (startFrame < 0) {
    return { ok: false, error: `startFrame (${startFrame}) must be >= 0.` };
  }
  if (endFrame <= startFrame) {
    return { ok: false, error: `endFrame (${endFrame}) must be > startFrame (${startFrame}).` };
  }
  if (endFrame > totalFrames) {
    return { ok: false, error: `endFrame (${endFrame}) exceeds totalFrames (${totalFrames}).` };
  }
  return { ok: true };
}
