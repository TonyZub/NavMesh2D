import fs from "node:fs";
import path from "node:path";
import { getProjectPaths } from "../config/paths.js";
import { buildVerifiedEvidenceManifest } from "../manifest/evidence.js";
import { SchemaRegistry } from "../schemas/validator.js";
import type { StoryboardFile } from "./ingest.js";

export interface PlanPreviewReport {
  ok: boolean;
  storyboardId: string;
  pipelineConfigPath: string;
  schemasLoaded: string[];
  demosValidated: string[];
  totalTimelineFrames: number;
  durationSec: number;
  expectedOutputs: string[];
  verifiedEvidenceClaims: string[];
  message: string;
  errors: string[];
}

export function runPlanPreview(
  options: { storyboardId?: string; mediaRootOverride?: string } = {},
): PlanPreviewReport {
  const storyboardId = options.storyboardId ?? "launch.en";
  const paths = getProjectPaths(options.mediaRootOverride);
  const errors: string[] = [];
  const demosValidated: string[] = [];
  let totalTimelineFrames = 0;
  let durationSec = 0;

  const registry = new SchemaRegistry(paths.schemasDir);
  const schemaReport = registry.loadAll();
  if (!schemaReport.ok) {
    errors.push(...schemaReport.errors);
  }

  if (!fs.existsSync(paths.pipelineConfigFile)) {
    errors.push(`Missing pipeline config: ${paths.pipelineConfigFile}`);
  } else {
    try {
      JSON.parse(fs.readFileSync(paths.pipelineConfigFile, "utf-8"));
    } catch (err) {
      errors.push(`Invalid pipeline.json: ${err instanceof Error ? err.message : String(err)}`);
    }
  }

  // Validate storyboard
  const storyboardPath = path.join(paths.configDir, "storyboards", `${storyboardId}.json`);
  let storyboard: StoryboardFile | null = null;
  if (!fs.existsSync(storyboardPath)) {
    errors.push(`Storyboard not found: ${storyboardPath}`);
  } else {
    try {
      storyboard = JSON.parse(fs.readFileSync(storyboardPath, "utf-8")) as StoryboardFile;
      const sbCheck = registry.validate("storyboard.schema.json", storyboard);
      if (!sbCheck.valid) {
        errors.push(`Storyboard '${storyboardId}' schema errors: ${sbCheck.errors.join("; ")}`);
      } else {
        totalTimelineFrames = storyboard.segments.reduce((acc, seg) => acc + seg.timelineFrames, 0);
        durationSec = Number((totalTimelineFrames / storyboard.fps).toFixed(2));
      }
    } catch (err) {
      errors.push(`Failed parsing storyboard '${storyboardId}': ${err instanceof Error ? err.message : String(err)}`);
    }
  }

  // Validate narration cues referenced by storyboard
  const narrationPath = path.join(paths.configDir, "narration", `${storyboardId}.json`);
  if (!fs.existsSync(narrationPath)) {
    errors.push(`Narration file not found: ${narrationPath}`);
  } else if (storyboard) {
    try {
      const narration = JSON.parse(fs.readFileSync(narrationPath, "utf-8")) as {
        cues?: Record<string, { text?: string; lines?: string[] }>;
      };
      for (const seg of storyboard.segments) {
        if (seg.narrationId) {
          const cue = narration.cues?.[seg.narrationId];
          if (!cue || !cue.text) {
            errors.push(`Segment '${seg.id}' references missing narration cue '${seg.narrationId}'`);
          } else if (cue.lines && cue.lines.length > 2) {
            errors.push(`Narration cue '${seg.narrationId}' exceeds max 2 lines (${cue.lines.length})`);
          }
        }
      }
    } catch (err) {
      errors.push(`Invalid narration JSON: ${err instanceof Error ? err.message : String(err)}`);
    }
  }

  // Validate every demo config referenced by storyboard
  if (storyboard) {
    const uniqueDemoIds = [...new Set(storyboard.segments.map((s) => s.demoId))];
    for (const demoId of uniqueDemoIds) {
      const demoPath = path.join(paths.configDir, "demos", `${demoId}.json`);
      if (!fs.existsSync(demoPath)) {
        errors.push(`Missing demo config: ${demoPath}`);
        continue;
      }
      try {
        const demoObj = JSON.parse(fs.readFileSync(demoPath, "utf-8"));
        const res = registry.validate("capture-demo.schema.json", demoObj);
        if (!res.valid) {
          errors.push(`Demo '${demoId}' schema errors: ${res.errors.join("; ")}`);
        } else {
          demosValidated.push(demoId);
        }
      } catch (err) {
        errors.push(`Invalid demo JSON '${demoId}': ${err instanceof Error ? err.message : String(err)}`);
      }
    }
  }

  // Verify evidence manifest from Benchmarks/ & Decisions.md
  let verifiedEvidenceClaims: string[] = [];
  try {
    const evidence = buildVerifiedEvidenceManifest(options.mediaRootOverride);
    verifiedEvidenceClaims = evidence.claims
      .filter((c) => c.verificationStatus === "verified")
      .map((c) => `${c.id}: ${c.headline}`);
    const unverified = evidence.claims.filter((c) => c.verificationStatus !== "verified");
    for (const u of unverified) {
      errors.push(`Evidence claim '${u.id}' is not verified (${u.verificationStatus})`);
    }
  } catch (err) {
    errors.push(`Evidence verification error: ${err instanceof Error ? err.message : String(err)}`);
  }

  const expectedOutputs = [
    "NavMesh2D_LinkedIn_EN_Silent.mp4",
    "captions.en.srt",
    "readme/overview.gif",
    "readme/profiles.gif",
    "readme/crawler.gif",
    "readme/traversal.gif",
    "readme/dynamic-door.gif",
    "readme/moving-platform.gif",
    "readme/geometry.png",
    "readme/editor.png",
    "readme/profiles.png",
    "readme/crawler-ceiling.png",
    "readme/traversal.png",
    "readme/dynamic-platform.png",
    "readme/benchmark.png",
    "README_media_snippet.md",
    "provenance.json",
    "qa/report.json",
    "qa/report.md",
    "qa/contact-sheet.jpg",
  ];

  return {
    ok: errors.length === 0,
    storyboardId,
    pipelineConfigPath: paths.pipelineConfigFile,
    schemasLoaded: schemaReport.loadedSchemas,
    demosValidated,
    totalTimelineFrames,
    durationSec,
    expectedOutputs,
    verifiedEvidenceClaims,
    message:
      errors.length === 0
        ? `Plan '${storyboardId}' validated: ${demosValidated.length} demos, ${totalTimelineFrames} frames (${durationSec}s @ 30 FPS), ${verifiedEvidenceClaims.length} verified evidence claims.`
        : "Plan validation failed.",
    errors,
  };
}
