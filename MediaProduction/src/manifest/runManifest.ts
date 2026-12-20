import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import { getProjectPaths, resolveSafeChildPath } from "../config/paths.js";
import { runProcess } from "../process/spawnRunner.js";
import { SchemaRegistry } from "../schemas/validator.js";

export type RunStatus =
  | "planned"
  | "capturing"
  | "captured"
  | "waiting_for_import"
  | "rendered"
  | "qa_failed"
  | "qa_pending"
  | "approved"
  | "interrupted"
  | "failed";

export interface RunManifestCaptureEntry {
  demoId: string;
  path: string;
  sha256: string;
  source: string;
  width: number;
  height: number;
  fps: number;
  frameCount: number;
  eventsPath?: string;
  resultPath?: string;
  status: "pass" | "failed" | "pending";
}

export interface RunManifestOutputEntry {
  id: string;
  kind: "mp4" | "srt" | "gif" | "png" | "contact-sheet";
  root: "work" | "output";
  path: string;
  sha256: string;
  bytes: number;
  width?: number;
  height?: number;
  fps?: number;
  frameCount?: number;
  durationSec?: number;
}

export interface RunManifest {
  schemaVersion: 1;
  runId: string;
  createdAtUtc: string;
  updatedAtUtc: string;
  status: RunStatus;
  project: {
    gitCommit: string;
    dirty: boolean;
    packageVersion: string;
    unityVersion: string;
  };
  toolchain: {
    node: string;
    recorder?: string;
    remotion: string;
    ffmpeg: string;
    ffprobe: string;
  };
  configHashes?: {
    storyboard?: string;
    narration?: string;
    evidence?: string;
  };
  captures: RunManifestCaptureEntry[];
  evidencePath?: string;
  timelinePath?: string;
  outputs: RunManifestOutputEntry[];
  qa: {
    status: "pending" | "pass" | "fail";
    root: "work" | "output";
    reportPath: string;
    contactSheetPath?: string;
  };
  approval: {
    status: "pending" | "approved" | "rejected";
    reviewer: string;
    approvedAtUtc: string;
    outputsDigestSha256: string;
  };
}

export function sha256String(input: string): string {
  return crypto.createHash("sha256").update(input, "utf-8").digest("hex");
}

export function sha256File(filePath: string): string {
  const hash = crypto.createHash("sha256");
  const data = fs.readFileSync(filePath);
  hash.update(data);
  return hash.digest("hex");
}

export function writeJsonAtomic(filePath: string, data: unknown): void {
  fs.mkdirSync(path.dirname(filePath), { recursive: true });
  const tmpPath = `${filePath}.${process.pid}.tmp`;
  fs.writeFileSync(tmpPath, JSON.stringify(data, null, 2) + "\n", "utf-8");
  fs.renameSync(tmpPath, filePath);
}

export function computeOutputsDigest(outputs: RunManifestOutputEntry[]): string {
  const normalized = [...outputs]
    .map((o) => `${o.id}|${o.kind}|${o.root}|${o.path}|${o.sha256}|${o.bytes}`)
    .sort()
    .join("\n");
  return sha256String(normalized);
}

export function invalidateApprovalIfChanged(manifest: RunManifest): boolean {
  if (manifest.approval.status !== "approved") {
    return false;
  }
  const currentDigest = computeOutputsDigest(manifest.outputs);
  if (manifest.approval.outputsDigestSha256 !== currentDigest) {
    manifest.approval = {
      status: "pending",
      reviewer: "",
      approvedAtUtc: "",
      outputsDigestSha256: "",
    };
    if (manifest.status === "approved") {
      manifest.status = "qa_pending";
    }
    return true;
  }
  return false;
}

export function getRunWorkDir(runId: string, mediaRootOverride?: string): string {
  const paths = getProjectPaths(mediaRootOverride);
  return resolveSafeChildPath(paths.workDir, runId);
}

export function getRunOutputDir(runId: string, mediaRootOverride?: string): string {
  const paths = getProjectPaths(mediaRootOverride);
  return resolveSafeChildPath(paths.outputDir, runId);
}

export function getRunManifestPath(runId: string, mediaRootOverride?: string): string {
  return path.join(getRunWorkDir(runId, mediaRootOverride), "run-manifest.json");
}

export function loadRunManifest(runId: string, mediaRootOverride?: string): RunManifest | null {
  const manifestPath = getRunManifestPath(runId, mediaRootOverride);
  if (!fs.existsSync(manifestPath)) {
    return null;
  }
  const parsed = JSON.parse(fs.readFileSync(manifestPath, "utf-8")) as RunManifest;
  return parsed;
}

export function saveRunManifest(manifest: RunManifest, mediaRootOverride?: string): string {
  const paths = getProjectPaths(mediaRootOverride);
  manifest.updatedAtUtc = new Date().toISOString();
  invalidateApprovalIfChanged(manifest);

  const registry = new SchemaRegistry(paths.schemasDir);
  const check = registry.validate("run-manifest.schema.json", manifest);
  if (!check.valid) {
    throw new Error(`RunManifest schema validation failed: ${check.errors.join("; ")}`);
  }

  const manifestPath = getRunManifestPath(manifest.runId, mediaRootOverride);
  writeJsonAtomic(manifestPath, manifest);
  return manifestPath;
}

export async function detectProjectMetadata(mediaRootOverride?: string): Promise<RunManifest["project"]> {
  const paths = getProjectPaths(mediaRootOverride);

  let gitCommit = "0000000";
  let dirty = false;
  try {
    const rev = await runProcess("git", ["rev-parse", "HEAD"], { cwd: paths.repoRoot, timeoutMs: 5000 });
    if (rev.exitCode === 0 && rev.stdout.trim().length >= 7) {
      gitCommit = rev.stdout.trim();
    }
    const st = await runProcess("git", ["status", "--porcelain"], { cwd: paths.repoRoot, timeoutMs: 5000 });
    if (st.exitCode === 0) {
      dirty = st.stdout.trim().length > 0;
    }
  } catch {
    // Fallback to defaults if git unavailable
  }

  let unityVersion = "6000.3.10f1";
  if (fs.existsSync(paths.unityProjectVersionFile)) {
    const verText = fs.readFileSync(paths.unityProjectVersionFile, "utf-8");
    const m = verText.match(/^m_EditorVersion:\s*(\S+)/m);
    if (m?.[1]) {
      unityVersion = m[1];
    }
  }

  let packageVersion = "0.1.0";
  const upmPkgPath = path.join(paths.unityProjectDir, "Packages", "com.platformnavigation2d", "package.json");
  if (fs.existsSync(upmPkgPath)) {
    try {
      const upmPkg = JSON.parse(fs.readFileSync(upmPkgPath, "utf-8")) as { version?: string };
      if (upmPkg.version) {
        packageVersion = upmPkg.version;
      }
    } catch {
      // Ignore
    }
  }

  return { gitCommit, dirty, packageVersion, unityVersion };
}

export async function detectToolchainMetadata(
  ffmpegPath: string,
  ffprobePath: string,
  mediaRootOverride?: string,
): Promise<RunManifest["toolchain"]> {
  const paths = getProjectPaths(mediaRootOverride);
  let remotion = "4.0.550";
  const mediaPkgPath = path.join(paths.mediaRoot, "package.json");
  if (fs.existsSync(mediaPkgPath)) {
    try {
      const pkg = JSON.parse(fs.readFileSync(mediaPkgPath, "utf-8")) as {
        dependencies?: Record<string, string>;
      };
      if (pkg.dependencies?.remotion) {
        remotion = pkg.dependencies.remotion;
      }
    } catch {
      // Ignore
    }
  }

  let recorder = "5.1.8";
  const unityManifestPath = path.join(paths.unityProjectDir, "Packages", "manifest.json");
  if (fs.existsSync(unityManifestPath)) {
    try {
      const um = JSON.parse(fs.readFileSync(unityManifestPath, "utf-8")) as {
        dependencies?: Record<string, string>;
      };
      if (um.dependencies?.["com.unity.recorder"]) {
        recorder = um.dependencies["com.unity.recorder"];
      }
    } catch {
      // Ignore
    }
  }

  let ffmpegVer = "unknown";
  try {
    const res = await runProcess(ffmpegPath, ["-version"], { timeoutMs: 5000 });
    const m = res.stdout.match(/ffmpeg version (\S+)/i);
    if (m?.[1]) {
      ffmpegVer = m[1];
    }
  } catch {
    // Ignore
  }

  let ffprobeVer = "unknown";
  try {
    const res = await runProcess(ffprobePath, ["-version"], { timeoutMs: 5000 });
    const m = res.stdout.match(/ffprobe version (\S+)/i);
    if (m?.[1]) {
      ffprobeVer = m[1];
    }
  } catch {
    // Ignore
  }

  return {
    node: process.versions.node,
    recorder,
    remotion,
    ffmpeg: ffmpegVer,
    ffprobe: ffprobeVer,
  };
}

export async function createOrLoadRunManifest(
  runId: string,
  ffmpegPath: string,
  ffprobePath: string,
  mediaRootOverride?: string,
): Promise<RunManifest> {
  const existing = loadRunManifest(runId, mediaRootOverride);
  if (existing) {
    return existing;
  }

  const now = new Date().toISOString();
  const [project, toolchain] = await Promise.all([
    detectProjectMetadata(mediaRootOverride),
    detectToolchainMetadata(ffmpegPath, ffprobePath, mediaRootOverride),
  ]);

  const manifest: RunManifest = {
    schemaVersion: 1,
    runId,
    createdAtUtc: now,
    updatedAtUtc: now,
    status: "planned",
    project,
    toolchain,
    configHashes: {},
    captures: [],
    outputs: [],
    qa: {
      status: "pending",
      root: "output",
      reportPath: "qa/report.json",
      contactSheetPath: "qa/contact-sheet.jpg",
    },
    approval: {
      status: "pending",
      reviewer: "",
      approvedAtUtc: "",
      outputsDigestSha256: "",
    },
  };

  saveRunManifest(manifest, mediaRootOverride);
  return manifest;
}
