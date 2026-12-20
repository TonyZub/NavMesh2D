import fs from "node:fs";
import path from "node:path";
import { loadLocalToolchainConfig } from "../config/localConfig.js";
import { getProjectPaths } from "../config/paths.js";
import { runProcess } from "../process/spawnRunner.js";
import { SchemaRegistry } from "../schemas/validator.js";

export type CheckStatus = "pass" | "warn" | "fail";

export interface DoctorCheck {
  id: string;
  label: string;
  status: CheckStatus;
  summary: string;
  details?: Record<string, unknown>;
}

export interface DoctorReport {
  ok: boolean;
  timestampUtc: string;
  platform: string;
  checks: DoctorCheck[];
}

const REQUIRED_REMOTION_PACKAGES = [
  "remotion",
  "@remotion/cli",
  "@remotion/renderer",
  "@remotion/bundler",
] as const;

const REQUIRED_FONT_FILES = [
  "inter-latin-400-normal.woff2",
  "inter-latin-600-normal.woff2",
  "inter-latin-700-normal.woff2",
  "Inter-OFL-LICENSE.txt",
  "jetbrains-mono-latin-400-normal.woff2",
  "jetbrains-mono-latin-600-normal.woff2",
  "jetbrains-mono-latin-700-normal.woff2",
  "JetBrainsMono-OFL-LICENSE.txt",
] as const;

function parseUnityProjectVersion(projectVersionPath: string): string | null {
  if (!fs.existsSync(projectVersionPath)) {
    return null;
  }
  const text = fs.readFileSync(projectVersionPath, "utf-8");
  const match = text.match(/^m_EditorVersion:\s*(\S+)/m);
  return match?.[1] ?? null;
}

function isPinnedExactSemver(versionSpec: string | undefined): boolean {
  return typeof versionSpec === "string" && /^\d+\.\d+\.\d+$/.test(versionSpec);
}

export async function runDoctor(mediaRootOverride?: string): Promise<DoctorReport> {
  const paths = getProjectPaths(mediaRootOverride);
  const toolchain = loadLocalToolchainConfig(mediaRootOverride);
  const checks: DoctorCheck[] = [];

  // 1. Node.js version
  const nodeVersion = process.versions.node;
  const nodeMajor = Number(nodeVersion.split(".")[0]);
  const nodeOk = nodeMajor >= 20;
  checks.push({
    id: "node",
    label: "Node.js Runtime",
    status: nodeOk ? "pass" : "fail",
    summary: nodeOk ? `Node v${nodeVersion}` : `Node v${nodeVersion} is below minimum v20.x LTS`,
    details: { version: nodeVersion, execPath: process.execPath },
  });

  // 2. FFmpeg + libx264 + palettegen + paletteuse
  try {
    const verRes = await runProcess(toolchain.ffmpegPath, ["-version"], { timeoutMs: 10_000 });
    if (verRes.exitCode !== 0) {
      checks.push({
        id: "ffmpeg",
        label: "FFmpeg Binary & Codecs",
        status: "fail",
        summary: `ffmpeg exited with code ${verRes.exitCode}`,
        details: { path: toolchain.ffmpegPath, source: toolchain.sources.ffmpegPath, stderr: verRes.stderr.trim() },
      });
    } else {
      const firstLine = verRes.stdout.split(/\r?\n/)[0] ?? "unknown";
      const encRes = await runProcess(toolchain.ffmpegPath, ["-hide_banner", "-encoders"], { timeoutMs: 10_000 });
      const fltRes = await runProcess(toolchain.ffmpegPath, ["-hide_banner", "-filters"], { timeoutMs: 10_000 });

      const hasLibx264 = /\blibx264\b/.test(encRes.stdout);
      const hasPalettegen = /\bpalettegen\b/.test(fltRes.stdout);
      const hasPaletteuse = /\bpaletteuse\b/.test(fltRes.stdout);
      const allCaps = hasLibx264 && hasPalettegen && hasPaletteuse;

      checks.push({
        id: "ffmpeg",
        label: "FFmpeg Binary & Codecs",
        status: allCaps ? "pass" : "fail",
        summary: allCaps
          ? `${firstLine} (libx264, palettegen, paletteuse OK)`
          : `Missing required FFmpeg capabilities (libx264=${hasLibx264}, palettegen=${hasPalettegen}, paletteuse=${hasPaletteuse})`,
        details: {
          path: toolchain.ffmpegPath,
          source: toolchain.sources.ffmpegPath,
          versionLine: firstLine,
          hasLibx264,
          hasPalettegen,
          hasPaletteuse,
        },
      });
    }
  } catch (err) {
    checks.push({
      id: "ffmpeg",
      label: "FFmpeg Binary & Codecs",
      status: "fail",
      summary: `Cannot execute ffmpeg at '${toolchain.ffmpegPath}': ${err instanceof Error ? err.message : String(err)}`,
      details: { path: toolchain.ffmpegPath, source: toolchain.sources.ffmpegPath },
    });
  }

  // 3. FFprobe
  try {
    const probeRes = await runProcess(toolchain.ffprobePath, ["-version"], { timeoutMs: 10_000 });
    const firstLine = probeRes.stdout.split(/\r?\n/)[0] ?? "unknown";
    checks.push({
      id: "ffprobe",
      label: "FFprobe Binary",
      status: probeRes.exitCode === 0 ? "pass" : "fail",
      summary: probeRes.exitCode === 0 ? firstLine : `ffprobe exited with code ${probeRes.exitCode}`,
      details: { path: toolchain.ffprobePath, source: toolchain.sources.ffprobePath },
    });
  } catch (err) {
    checks.push({
      id: "ffprobe",
      label: "FFprobe Binary",
      status: "fail",
      summary: `Cannot execute ffprobe at '${toolchain.ffprobePath}': ${err instanceof Error ? err.message : String(err)}`,
      details: { path: toolchain.ffprobePath, source: toolchain.sources.ffprobePath },
    });
  }

  // 4. Unity Editor path & ProjectVersion.txt
  const projectVersion = parseUnityProjectVersion(paths.unityProjectVersionFile);
  const unityPath = toolchain.unityEditorPath;
  const unityExists = Boolean(unityPath && fs.existsSync(unityPath));
  const versionMatchesPath = Boolean(unityPath && projectVersion && unityPath.includes(projectVersion));

  let unityStatus: CheckStatus = "pass";
  let unitySummary = "";
  if (!unityPath) {
    unityStatus = "fail";
    unitySummary = "UNITY_EDITOR_PATH / media.local.json unityEditorPath is not configured";
  } else if (!unityExists) {
    unityStatus = "fail";
    unitySummary = `Unity.exe not found at '${unityPath}'`;
  } else if (!projectVersion) {
    unityStatus = "warn";
    unitySummary = `Unity.exe exists (${unityPath}), but ProjectVersion.txt not found`;
  } else if (!versionMatchesPath) {
    unityStatus = "warn";
    unitySummary = `Unity.exe exists (${unityPath}), project expects ${projectVersion}`;
  } else {
    unitySummary = `Unity ${projectVersion} ready (${unityPath})`;
  }

  checks.push({
    id: "unity",
    label: "Unity Editor",
    status: unityStatus,
    summary: unitySummary,
    details: {
      unityEditorPath: unityPath,
      source: toolchain.sources.unityEditorPath,
      exists: unityExists,
      projectVersion,
      unityProjectDir: paths.unityProjectDir,
    },
  });

  // 5. Free disk space
  try {
    const stats = fs.statfsSync(paths.mediaRoot);
    const freeBytes = Number(stats.bavail) * Number(stats.bsize);
    const freeGiB = freeBytes / (1024 ** 3);
    const minGiB = 5;
    checks.push({
      id: "disk",
      label: "Disk Space",
      status: freeGiB >= minGiB ? "pass" : "fail",
      summary: `${freeGiB.toFixed(1)} GiB free (minimum ${minGiB} GiB)`,
      details: { freeBytes, freeGiB: Number(freeGiB.toFixed(2)), minGiB },
    });
  } catch (err) {
    checks.push({
      id: "disk",
      label: "Disk Space",
      status: "warn",
      summary: `Could not inspect free disk space: ${err instanceof Error ? err.message : String(err)}`,
    });
  }

  // 6. JSON Schemas in config/schemas/
  const registry = new SchemaRegistry(paths.schemasDir);
  const schemaReport = registry.loadAll();
  checks.push({
    id: "schemas",
    label: "JSON Schemas (v1)",
    status: schemaReport.ok ? "pass" : "fail",
    summary: schemaReport.ok
      ? `${schemaReport.loadedSchemas.length} schemas compiled cleanly`
      : `Schema errors: ${schemaReport.errors.join("; ")}`,
    details: {
      schemasDir: schemaReport.schemasDir,
      loadedSchemas: schemaReport.loadedSchemas,
      errors: schemaReport.errors,
    },
  });

  // 7. Remotion pinned versions + entry point + local OFL fonts
  try {
    const pkgPath = path.join(paths.mediaRoot, "package.json");
    const pkg = JSON.parse(fs.readFileSync(pkgPath, "utf-8")) as {
      dependencies?: Record<string, string>;
    };
    const deps = pkg.dependencies ?? {};
    const versions = REQUIRED_REMOTION_PACKAGES.map((name) => ({
      name,
      spec: deps[name],
      pinned: isPinnedExactSemver(deps[name]),
    }));

    const uniqueVersions = new Set(versions.map((v) => v.spec).filter(Boolean));
    const allPinned = versions.every((v) => v.pinned) && uniqueVersions.size === 1;
    const entryExists = fs.existsSync(paths.remotionEntry);
    const missingFonts = REQUIRED_FONT_FILES.filter(
      (file) => !fs.existsSync(path.join(paths.remotionFontsDir, file)),
    );
    const remotionBin = path.join(
      paths.mediaRoot,
      "node_modules",
      ".bin",
      process.platform === "win32" ? "remotion.cmd" : "remotion",
    );
    const binExists = fs.existsSync(remotionBin);

    const remotionOk = allPinned && entryExists && missingFonts.length === 0 && binExists;
    const pinnedVer = [...uniqueVersions][0] ?? "unknown";

    checks.push({
      id: "remotion",
      label: "Remotion & Local OFL Fonts",
      status: remotionOk ? "pass" : "fail",
      summary: remotionOk
        ? `Remotion ${pinnedVer} pinned across ${REQUIRED_REMOTION_PACKAGES.length} packages, ${REQUIRED_FONT_FILES.length} local OFL font/license files ready`
        : `Remotion check failed (pinned=${allPinned}, bin=${binExists}, entry=${entryExists}, missingFonts=${missingFonts.length})`,
      details: {
        versions,
        entryExists,
        binExists,
        fontsDir: paths.remotionFontsDir,
        missingFonts,
      },
    });
  } catch (err) {
    checks.push({
      id: "remotion",
      label: "Remotion & Local OFL Fonts",
      status: "fail",
      summary: `Failed inspecting Remotion setup: ${err instanceof Error ? err.message : String(err)}`,
    });
  }

  const ok = checks.every((c) => c.status !== "fail");
  return {
    ok,
    timestampUtc: new Date().toISOString(),
    platform: `${process.platform}-${process.arch}`,
    checks,
  };
}

export function formatDoctorReportText(report: DoctorReport): string {
  const lines: string[] = [];
  lines.push(`Platform Navigation 2D — Media Production Doctor (${report.platform})`);
  lines.push(`Timestamp (UTC): ${report.timestampUtc}`);
  lines.push("");

  for (const check of report.checks) {
    const tag = check.status === "pass" ? "[PASS]" : check.status === "warn" ? "[WARN]" : "[FAIL]";
    lines.push(`${tag} ${check.label}: ${check.summary}`);
  }

  lines.push("");
  lines.push(report.ok ? "Doctor result: READY (exit 0)" : "Doctor result: FAILED (exit 2)");
  return lines.join("\n");
}
