import fs from "node:fs";
import path from "node:path";
import { loadLocalToolchainConfig } from "../config/localConfig.js";
import {
  convertImageToPreviewJpg,
  generateContactSheetJpg,
  generateSegmentStripJpg,
  probeMedia,
  verifyDecodeIntegrity,
} from "../ffmpeg/ffmpegTools.js";
import type { EvidenceManifest } from "../manifest/evidence.js";
import {
  getRunOutputDir,
  getRunWorkDir,
  loadRunManifest,
  saveRunManifest,
  sha256File,
  writeJsonAtomic,
  type RunManifestOutputEntry,
} from "../manifest/runManifest.js";
import type { ResolvedTimeline } from "../timeline/compiler.js";

export interface QaGateCheck {
  id: string;
  gate: string;
  status: "pass" | "fail" | "warn";
  summary: string;
  details?: Record<string, unknown>;
}

export interface QaReport {
  schemaVersion: 1;
  runId: string;
  commit: string;
  generatedAtUtc: string;
  technical: "pass" | "fail";
  visual: "pending" | "pass" | "fail";
  humanApproval: "pending";
  checks: QaGateCheck[];
  previews: {
    contactSheetJpg: string;
    contactSheetBytes: number;
    segmentStrips: Array<{ segmentId: string; path: string; bytes: number }>;
    readmePreviews: Array<{ fileName: string; path: string; bytes: number }>;
  };
  issues: Array<{ severity: "blocker" | "major" | "minor"; artifact: string; message: string }>;
  reportJsonPath: string;
  reportMdPath: string;
}

const SECRET_PATTERNS: RegExp[] = [
  /sk-[A-Za-z0-9]{20,}/,
  /ghp_[A-Za-z0-9]{30,}/,
  /github_pat_[A-Za-z0-9_]{30,}/,
  /AKIA[0-9A-Z]{16}/,
  /-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----/,
  /xi-api-key["'\s:=]+[A-Za-z0-9_-]{16,}/i,
];

function parseSrtTimestampMs(ts: string): number {
  const m = ts.trim().match(/^(\d{2}):(\d{2}):(\d{2}),(\d{3})$/);
  if (!m) {
    return -1;
  }
  return (Number(m[1]) * 3600 + Number(m[2]) * 60 + Number(m[3])) * 1000 + Number(m[4]);
}

export function validateSrtContent(content: string): { ok: boolean; cueCount: number; errors: string[] } {
  const errors: string[] = [];
  const blocks = content
    .replace(/\r\n/g, "\n")
    .trim()
    .split(/\n\n+/)
    .filter((b) => b.trim().length > 0);

  if (blocks.length === 0) {
    return { ok: false, cueCount: 0, errors: ["SRT file is empty"] };
  }

  let prevEndMs = 0;
  blocks.forEach((block, idx) => {
    const lines = block.split("\n");
    if (lines.length < 3) {
      errors.push(`SRT cue #${idx + 1} has fewer than 3 lines`);
      return;
    }
    const num = Number(lines[0]?.trim());
    if (num !== idx + 1) {
      errors.push(`SRT cue #${idx + 1} has out-of-order index '${lines[0]}'`);
    }
    const timeParts = lines[1]?.split("-->");
    if (!timeParts || timeParts.length !== 2) {
      errors.push(`SRT cue #${idx + 1} has malformed time range '${lines[1]}'`);
      return;
    }
    const startMs = parseSrtTimestampMs(timeParts[0] ?? "");
    const endMs = parseSrtTimestampMs(timeParts[1] ?? "");
    if (startMs < 0 || endMs < 0 || startMs >= endMs) {
      errors.push(`SRT cue #${idx + 1} invalid timestamps (${lines[1]})`);
    }
    if (startMs < prevEndMs) {
      errors.push(`SRT cue #${idx + 1} overlaps previous cue (${startMs} < ${prevEndMs})`);
    }
    prevEndMs = endMs;

    const textLines = lines.slice(2);
    if (textLines.length > 2) {
      errors.push(`SRT cue #${idx + 1} has ${textLines.length} lines (max 2 allowed)`);
    }
  });

  return { ok: errors.length === 0, cueCount: blocks.length, errors };
}

function buildQaReportMarkdown(report: QaReport): string {
  const lines: string[] = [];
  lines.push(`# Media QA Report — \`${report.runId}\``);
  lines.push("");
  lines.push(`- **Commit:** \`${report.commit}\``);
  lines.push(`- **Generated (UTC):** \`${report.generatedAtUtc}\``);
  lines.push(`- **Technical Gate:** \`${report.technical}\``);
  lines.push(`- **Visual Review (Agent):** \`${report.visual}\``);
  lines.push(`- **Human Approval:** \`${report.humanApproval}\` *(never set automatically by AI)*`);
  lines.push("");
  lines.push("## Automated Machine Gates");
  lines.push("");
  lines.push("| Gate | Status | Summary |");
  lines.push("|---|---|---|");
  for (const c of report.checks) {
    lines.push(`| ${c.gate} | \`${c.status.toUpperCase()}\` | ${c.summary.replace(/\|/g, "\\|")} |`);
  }
  lines.push("");
  lines.push("## Visual QA Previews (all <= 300 KB)");
  lines.push("");
  lines.push(`- Contact sheet: \`qa/contact-sheet.jpg\` (${report.previews.contactSheetBytes} B)`);
  for (const strip of report.previews.segmentStrips) {
    lines.push(`- Segment \`${strip.segmentId}\`: \`qa/segment-strips/${strip.segmentId}.jpg\` (${strip.bytes} B)`);
  }
  for (const prev of report.previews.readmePreviews) {
    lines.push(`- README PNG preview \`${prev.fileName}\`: \`qa/readme-previews/${path.basename(prev.path)}\` (${prev.bytes} B)`);
  }
  if (report.issues.length > 0) {
    lines.push("");
    lines.push("## Detected Issues");
    lines.push("");
    for (const issue of report.issues) {
      lines.push(`- **[${issue.severity.toUpperCase()}]** \`${issue.artifact}\`: ${issue.message}`);
    }
  }
  lines.push("");
  return lines.join("\n");
}

export async function runQaStage(options: {
  runId: string;
  mediaRootOverride?: string;
}): Promise<QaReport> {
  const { runId, mediaRootOverride } = options;
  const toolchain = loadLocalToolchainConfig(mediaRootOverride);
  const workDir = getRunWorkDir(runId, mediaRootOverride);
  const outputDir = getRunOutputDir(runId, mediaRootOverride);
  const qaDir = path.join(outputDir, "qa");
  const stripsDir = path.join(qaDir, "segment-strips");
  const readmePreviewsDir = path.join(qaDir, "readme-previews");
  fs.mkdirSync(stripsDir, { recursive: true });
  fs.mkdirSync(readmePreviewsDir, { recursive: true });

  const manifest = loadRunManifest(runId, mediaRootOverride);
  if (!manifest) {
    throw new Error(`Run manifest not found for '${runId}'.`);
  }

  const timelinePath = path.join(workDir, "timeline.resolved.json");
  const timeline = fs.existsSync(timelinePath)
    ? (JSON.parse(fs.readFileSync(timelinePath, "utf-8")) as ResolvedTimeline)
    : null;

  const checks: QaGateCheck[] = [];
  const issues: QaReport["issues"] = [];

  // 1. LinkedIn Silent MP4 verification
  const mp4Path = path.join(outputDir, "NavMesh2D_LinkedIn_EN_Silent.mp4");
  if (!fs.existsSync(mp4Path)) {
    checks.push({
      id: "video-mp4",
      gate: "LinkedIn Silent MP4",
      status: "fail",
      summary: "NavMesh2D_LinkedIn_EN_Silent.mp4 missing",
    });
    issues.push({ severity: "blocker", artifact: "NavMesh2D_LinkedIn_EN_Silent.mp4", message: "Output MP4 missing" });
  } else {
    const probe = await probeMedia(toolchain.ffprobePath, mp4Path);
    const dec = await verifyDecodeIntegrity(toolchain.ffmpegPath, mp4Path);
    const mp4Errors: string[] = [];

    if (!dec.ok) mp4Errors.push(`decode error: ${dec.stderr}`);
    if (probe.video?.codecName !== "h264") mp4Errors.push(`codec=${probe.video?.codecName} (expected h264)`);
    if (probe.video?.pixFmt !== "yuv420p") mp4Errors.push(`pix_fmt=${probe.video?.pixFmt} (expected yuv420p)`);
    if (probe.video?.width !== 1920 || probe.video?.height !== 1080) {
      mp4Errors.push(`resolution=${probe.video?.width}x${probe.video?.height} (expected 1920x1080)`);
    }
    if (!probe.video?.isCfr || Math.abs((probe.video?.avgFps ?? 0) - 30) > 0.05) {
      mp4Errors.push(`not 30 fps CFR (rFps=${probe.video?.rFps}, avgFps=${probe.video?.avgFps})`);
    }
    if (probe.hasAudio) mp4Errors.push("unexpected audio stream in silent MP4");
    if (timeline && probe.video?.nbReadFrames !== null) {
      if (Math.abs((probe.video?.nbReadFrames ?? 0) - timeline.totalFrames) > 1) {
        mp4Errors.push(
          `frame count ${probe.video?.nbReadFrames} differs from timeline.totalFrames=${timeline.totalFrames}`,
        );
      }
    }

    const ok = mp4Errors.length === 0;
    checks.push({
      id: "video-mp4",
      gate: "LinkedIn Silent MP4",
      status: ok ? "pass" : "fail",
      summary: ok
        ? `1920x1080 h264 yuv420p 30fps CFR silent, ${probe.video?.nbReadFrames} read frames (${(probe.fileBytes / (1024 * 1024)).toFixed(2)} MiB)`
        : mp4Errors.join("; "),
      details: {
        bytes: probe.fileBytes,
        nbReadFrames: probe.video?.nbReadFrames,
        durationSec: probe.durationSec,
      },
    });
    for (const e of mp4Errors) {
      issues.push({ severity: "blocker", artifact: "NavMesh2D_LinkedIn_EN_Silent.mp4", message: e });
    }
  }

  // 2. SRT captions validation
  const srtPath = path.join(outputDir, "captions.en.srt");
  if (!fs.existsSync(srtPath)) {
    checks.push({ id: "captions-srt", gate: "Captions SRT", status: "fail", summary: "captions.en.srt missing" });
    issues.push({ severity: "blocker", artifact: "captions.en.srt", message: "SRT missing" });
  } else {
    const srtRes = validateSrtContent(fs.readFileSync(srtPath, "utf-8"));
    checks.push({
      id: "captions-srt",
      gate: "Captions SRT",
      status: srtRes.ok ? "pass" : "fail",
      summary: srtRes.ok ? `${srtRes.cueCount} valid UTF-8 cues (<= 2 lines each, ordered)` : srtRes.errors.join("; "),
    });
    for (const e of srtRes.errors) {
      issues.push({ severity: "major", artifact: "captions.en.srt", message: e });
    }
  }

  // 3. README GIF/PNG decode & size budget verification
  const readmeDir = path.join(outputDir, "readme");
  const readmeErrors: string[] = [];
  let totalReadmeBytes = 0;
  let checkedReadmeFiles = 0;
  const readmePreviews: Array<{ fileName: string; path: string; bytes: number }> = [];

  if (fs.existsSync(readmeDir)) {
    const files = fs.readdirSync(readmeDir).sort();
    for (const file of files) {
      const abs = path.join(readmeDir, file);
      if (!fs.statSync(abs).isFile()) continue;
      const ext = path.extname(file).toLowerCase();
      if (ext !== ".gif" && ext !== ".png") continue;

      checkedReadmeFiles++;
      const bytes = fs.statSync(abs).size;
      totalReadmeBytes += bytes;

      const dec = await verifyDecodeIntegrity(toolchain.ffmpegPath, abs);
      if (!dec.ok) {
        readmeErrors.push(`${file} failed decode: ${dec.stderr}`);
        issues.push({ severity: "blocker", artifact: `readme/${file}`, message: `Decode failed: ${dec.stderr}` });
      }

      if (ext === ".gif") {
        const capBytes = file === "overview.gif" ? 6 * 1024 * 1024 : 4 * 1024 * 1024;
        if (bytes > capBytes) {
          const msg = `${file} (${(bytes / (1024 * 1024)).toFixed(2)} MiB) exceeds ${(capBytes / (1024 * 1024)).toFixed(0)} MiB cap`;
          readmeErrors.push(msg);
          issues.push({ severity: "major", artifact: `readme/${file}`, message: msg });
        }
      } else if (ext === ".png") {
        // Create lightweight <= 220 KB JPEG preview for visual inspection
        const previewOut = path.join(readmePreviewsDir, `${path.parse(file).name}.jpg`);
        const prevMeta = await convertImageToPreviewJpg(toolchain.ffmpegPath, abs, previewOut, {
          maxWidth: 768,
          maxBytes: 220 * 1024,
        });
        readmePreviews.push({ fileName: file, path: previewOut, bytes: prevMeta.bytes });
      }
    }

    if (totalReadmeBytes > 20 * 1024 * 1024) {
      const msg = `Total README media size ${(totalReadmeBytes / (1024 * 1024)).toFixed(2)} MiB exceeds 20 MiB budget`;
      readmeErrors.push(msg);
      issues.push({ severity: "blocker", artifact: "readme/", message: msg });
    }
  } else {
    readmeErrors.push("output/<runId>/readme/ directory missing");
  }

  checks.push({
    id: "readme-media",
    gate: "README GIF/PNG & Budget",
    status: readmeErrors.length === 0 && checkedReadmeFiles > 0 ? "pass" : "fail",
    summary:
      readmeErrors.length === 0 && checkedReadmeFiles > 0
        ? `${checkedReadmeFiles} README media files decoded cleanly, total ${(totalReadmeBytes / (1024 * 1024)).toFixed(2)} MiB (<= 20 MiB budget)`
        : readmeErrors.join("; ") || "No README media files found",
    details: { checkedReadmeFiles, totalReadmeBytes },
  });

  // 4. Evidence verification check
  const evidenceAbs = manifest.evidencePath ? path.join(workDir, manifest.evidencePath) : null;
  if (!evidenceAbs || !fs.existsSync(evidenceAbs)) {
    checks.push({ id: "evidence", gate: "Evidence Verification", status: "fail", summary: "Evidence manifest missing" });
    issues.push({ severity: "blocker", artifact: "evidence", message: "Evidence manifest missing" });
  } else {
    const ev = JSON.parse(fs.readFileSync(evidenceAbs, "utf-8")) as EvidenceManifest;
    const unverified = ev.claims.filter((c) => c.verificationStatus !== "verified");
    checks.push({
      id: "evidence",
      gate: "Evidence Verification",
      status: unverified.length === 0 && ev.claims.length > 0 ? "pass" : "fail",
      summary:
        unverified.length === 0 && ev.claims.length > 0
          ? `${ev.claims.length}/${ev.claims.length} claims verified against repo reports`
          : `Unverified claims: ${unverified.map((u) => u.id).join(", ")}`,
    });
  }

  // 5. Privacy / Secret scan over generated text artifacts
  const textArtifacts = [
    path.join(outputDir, "provenance.json"),
    path.join(outputDir, "captions.en.srt"),
    path.join(outputDir, "README_media_snippet.md"),
    path.join(workDir, "run-manifest.json"),
  ];
  const secretHits: string[] = [];
  for (const tf of textArtifacts) {
    if (!fs.existsSync(tf)) continue;
    const body = fs.readFileSync(tf, "utf-8");
    for (const pat of SECRET_PATTERNS) {
      if (pat.test(body)) {
        secretHits.push(`${path.basename(tf)} matched ${pat.source}`);
      }
    }
  }
  checks.push({
    id: "privacy-secrets",
    gate: "Privacy & Secret Scan",
    status: secretHits.length === 0 ? "pass" : "fail",
    summary: secretHits.length === 0 ? "0 secret patterns found in output manifests/SRT/snippets" : secretHits.join("; "),
  });

  // 6. Generate compact <= 300 KB contact-sheet.jpg and per-segment strips for visual QA
  const contactSheetPath = path.join(qaDir, "contact-sheet.jpg");
  let contactSheetBytes = 0;
  const segmentStrips: Array<{ segmentId: string; path: string; bytes: number }> = [];

  if (fs.existsSync(mp4Path)) {
    const mp4Probe = await probeMedia(toolchain.ffprobePath, mp4Path);
    const dur = Math.max(1, mp4Probe.durationSec ?? 58);
    // Target ~18-24 tiles across the video at 5x4 or 3x2 depending on duration
    const isShort = dur <= 12;
    const cols = isShort ? 3 : 5;
    const rows = isShort ? 2 : 4;
    const tileCount = cols * rows;
    const sampleFps = Number(Math.max(0.1, tileCount / dur).toFixed(4));
    const csMeta = await generateContactSheetJpg(toolchain.ffmpegPath, mp4Path, contactSheetPath, {
      fps: sampleFps,
      tileWidth: isShort ? 420 : 320,
      cols,
      rows,
      maxBytes: 300 * 1024,
    });
    contactSheetBytes = csMeta.bytes;

    if (timeline) {
      const totalRead = mp4Probe.video?.nbReadFrames ?? timeline.totalFrames;
      for (const seg of timeline.segments) {
        const len = Math.max(1, seg.endFrame - seg.startFrame);
        const f1 = Math.min(totalRead - 1, seg.startFrame + Math.min(10, Math.floor(len * 0.15)));
        const f2 = Math.min(totalRead - 1, seg.startFrame + Math.floor(len * 0.5));
        const f3 = Math.min(totalRead - 1, seg.endFrame - Math.min(10, Math.max(1, Math.floor(len * 0.15))));
        const uniqueFrames = [...new Set([f1, f2, f3])].sort((a, b) => a - b);
        const stripPath = path.join(stripsDir, `${seg.id}.jpg`);
        const stripMeta = await generateSegmentStripJpg(toolchain.ffmpegPath, mp4Path, stripPath, uniqueFrames, {
          tileWidth: 480,
          maxBytes: 250 * 1024,
        });
        segmentStrips.push({ segmentId: seg.id, path: stripPath, bytes: stripMeta.bytes });
      }
    }
  }

  const technical: "pass" | "fail" = checks.every((c) => c.status !== "fail") ? "pass" : "fail";
  const reportJsonPath = path.join(qaDir, "report.json");
  const reportMdPath = path.join(qaDir, "report.md");

  const report: QaReport = {
    schemaVersion: 1,
    runId,
    commit: manifest.project.gitCommit,
    generatedAtUtc: new Date().toISOString(),
    technical,
    visual: "pending",
    humanApproval: "pending",
    checks,
    previews: {
      contactSheetJpg: contactSheetPath,
      contactSheetBytes,
      segmentStrips,
      readmePreviews,
    },
    issues,
    reportJsonPath,
    reportMdPath,
  };

  writeJsonAtomic(reportJsonPath, report);
  fs.writeFileSync(reportMdPath, buildQaReportMarkdown(report), "utf-8");

  // Register contact sheet in manifest outputs & update QA status (approval stays strictly pending!)
  if (fs.existsSync(contactSheetPath)) {
    const csEntry: RunManifestOutputEntry = {
      id: "qa-contact-sheet",
      kind: "contact-sheet",
      root: "output",
      path: "qa/contact-sheet.jpg",
      sha256: sha256File(contactSheetPath),
      bytes: contactSheetBytes,
    };
    manifest.outputs = manifest.outputs.filter((o) => o.id !== csEntry.id);
    manifest.outputs.push(csEntry);
  }

  manifest.qa = {
    status: technical,
    root: "output",
    reportPath: "qa/report.json",
    contactSheetPath: "qa/contact-sheet.jpg",
  };
  manifest.status = technical === "pass" ? "qa_pending" : "qa_failed";
  // NEVER auto-approve!
  manifest.approval = {
    status: "pending",
    reviewer: "",
    approvedAtUtc: "",
    outputsDigestSha256: "",
  };
  saveRunManifest(manifest, mediaRootOverride);

  return report;
}
