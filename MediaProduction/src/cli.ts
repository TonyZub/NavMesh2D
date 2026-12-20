import { installProcessShutdownHooks } from "./process/spawnRunner.js";
import { formatDoctorReportText, runDoctor } from "./stages/doctor.js";
import { runExportReadmeStage } from "./stages/exportReadme.js";
import { runImport, runIngest } from "./stages/ingest.js";
import { runPlanPreview } from "./stages/plan.js";
import { runApprove, runPublishReadme } from "./stages/publishReadme.js";
import { runQaStage } from "./stages/qa.js";
import { runRenderStage } from "./stages/render.js";
import { runP0Smoke } from "./stages/smoke.js";
import { runVoiceStage, type VoiceProviderName } from "./stages/voice.js";
import { compileTimeline } from "./timeline/compiler.js";

export const EXIT_CODES = {
  OK: 0,
  CONFIG_PREFLIGHT: 2,
  CAPTURE_FAILED: 3,
  DEPENDENCY_OR_RENDER_FAILED: 4,
  QA_REJECTED: 5,
  WAITING_FOR_IMPORT: 6,
} as const;

interface ParsedArgs {
  command: string;
  flags: Record<string, string | boolean>;
}

function parseCliArgs(argv: string[]): ParsedArgs {
  let command = "help";
  const flags: Record<string, string | boolean> = {};

  let i = 0;
  while (i < argv.length) {
    const token = argv[i] ?? "";
    if (!token.startsWith("-") && command === "help") {
      command = token;
      i++;
      continue;
    }

    if (token === "-h" || token === "--help") {
      flags.help = true;
      i++;
      continue;
    }

    if (token.startsWith("--")) {
      const eqIdx = token.indexOf("=");
      if (eqIdx !== -1) {
        flags[token.slice(2, eqIdx)] = token.slice(eqIdx + 1);
        i++;
      } else {
        const key = token.slice(2);
        const next = argv[i + 1];
        if (next !== undefined && !next.startsWith("--")) {
          flags[key] = next;
          i += 2;
        } else {
          flags[key] = true;
          i++;
        }
      }
      continue;
    }

    i++;
  }

  return { command, flags };
}

function strFlag(flags: Record<string, string | boolean>, name: string, fallback?: string): string | undefined {
  const val = flags[name];
  if (typeof val === "string") return val;
  return fallback;
}

function boolFlag(flags: Record<string, string | boolean>, name: string, fallback = false): boolean {
  const val = flags[name];
  if (typeof val === "boolean") return val;
  if (typeof val === "string") return val === "true" || val === "1";
  return fallback;
}

function printUsage(): void {
  console.log(`Platform Navigation 2D — Media Production CLI (P0–P4)

Usage:
  npm run media -- <command> [options]

Commands:
  doctor          Verify Node, FFmpeg/FFprobe (libx264, palettegen, paletteuse), Unity, disk, schemas, Remotion
  plan            Validate storyboard, demo configs, narration cues, and verified benchmark evidence
  ingest|capture  Ingest & verify Unity captures/PNGs/events from NavMesh2D/Recordings/<runId>/ (or --source)
  import          Import a manual clip or PNG (--run <id> --demo <demoId> --file <path>)
  voice           Prepare voice stage (--run <id> --provider none)
  timeline        Compile 60->30 FPS resolved timeline, captions.en.srt, and render-props.json
  render          Render Launch16x9 via Remotion and encode silent H.264 yuv420p CFR MP4
  export          Export README GIFs (2-pass palette), 1080p PNGs, BenchmarkStill, snippet, and provenance.json
  qa              Run automated QA gates and generate <=300 KB contact-sheet.jpg + segment strips
  build           Full pipeline: plan -> ingest -> voice -> timeline -> render -> export -> qa
  approve         Record human approval bound to current outputs SHA-256 (--run <id> --reviewer <name>)
  publish-readme  Verify/stage approved README media into docs/media/ (defaults to --dry-run)
  smoke           Run P0 synthetic Remotion + FFmpeg smoke verification

Exit codes:
  0  Success
  2  Config or preflight error
  3  Capture failure
  4  Dependency or render failure
  5  QA rejected
  6  Waiting for manual user input/import`);
}

async function main(): Promise<number> {
  installProcessShutdownHooks();
  const { command, flags } = parseCliArgs(process.argv.slice(2));
  const asJson = boolFlag(flags, "json", false);

  if (boolFlag(flags, "help", false) || command === "help") {
    printUsage();
    return EXIT_CODES.OK;
  }

  const runId = strFlag(flags, "run", "launch-001")!;
  const storyboardId = strFlag(flags, "storyboard", "launch.en")!;
  const voiceProvider = (strFlag(flags, "provider") ?? strFlag(flags, "voice") ?? "none") as VoiceProviderName;

  switch (command) {
    case "doctor": {
      const report = await runDoctor();
      console.log(asJson ? JSON.stringify(report, null, 2) : formatDoctorReportText(report));
      return report.ok ? EXIT_CODES.OK : EXIT_CODES.CONFIG_PREFLIGHT;
    }

    case "plan": {
      const report = runPlanPreview({ storyboardId });
      if (asJson) {
        console.log(JSON.stringify(report, null, 2));
      } else {
        console.log(report.message);
        console.log(`Schemas (${report.schemasLoaded.length}): ${report.schemasLoaded.join(", ")}`);
        console.log(`Demos (${report.demosValidated.length}): ${report.demosValidated.join(", ")}`);
        console.log(`Verified Evidence: ${report.verifiedEvidenceClaims.join(" | ")}`);
        for (const err of report.errors) {
          console.error(`  - ${err}`);
        }
      }
      return report.ok ? EXIT_CODES.OK : EXIT_CODES.CONFIG_PREFLIGHT;
    }

    case "ingest":
    case "capture": {
      const report = await runIngest({
        runId,
        storyboardId,
        sourceDir: strFlag(flags, "source"),
      });
      if (asJson) {
        console.log(JSON.stringify(report, null, 2));
      } else {
        console.log(`Ingest '${runId}' from ${report.sourceDir}`);
        console.log(`  Ingested demos (${report.ingestedDemos.length}): ${report.ingestedDemos.join(", ") || "none"}`);
        console.log(`  Diagnostic PNGs (${report.ingestedPngs.length}): ${report.ingestedPngs.join(", ") || "none"}`);
        console.log(`  Inspector PNGs (${report.ingestedInspectors.length}): ${report.ingestedInspectors.join(", ") || "none"}`);
        if (report.missingDemos.length > 0) {
          console.log(`  WAITING FOR IMPORT — missing demos: ${report.missingDemos.join(", ")}`);
        }
        for (const err of report.errors) {
          console.error(`  - ${err}`);
        }
      }
      if (report.errors.length > 0) return EXIT_CODES.CAPTURE_FAILED;
      if (report.waitingForImport) return EXIT_CODES.WAITING_FOR_IMPORT;
      return EXIT_CODES.OK;
    }

    case "import": {
      const demoId = strFlag(flags, "demo");
      const filePath = strFlag(flags, "file");
      if (!demoId || !filePath) {
        console.error("Usage: npm run media -- import --run <runId> --demo <demoId> --file <path>");
        return EXIT_CODES.CONFIG_PREFLIGHT;
      }
      const report = await runImport({ runId, demoId, filePath });
      console.log(
        asJson
          ? JSON.stringify(report, null, 2)
          : `Imported '${demoId}' (${report.capture.width}x${report.capture.height}, ${report.capture.frameCount} frames) -> ${report.capture.path}`,
      );
      return EXIT_CODES.OK;
    }

    case "voice": {
      try {
        const report = await runVoiceStage({ runId, provider: voiceProvider });
        console.log(asJson ? JSON.stringify(report, null, 2) : report.message);
        return EXIT_CODES.OK;
      } catch (err) {
        console.error(err instanceof Error ? err.message : String(err));
        return EXIT_CODES.DEPENDENCY_OR_RENDER_FAILED;
      }
    }

    case "timeline": {
      const report = compileTimeline({ runId, storyboardId, voiceMode: voiceProvider });
      if (asJson) {
        console.log(JSON.stringify(report, null, 2));
      } else {
        console.log(
          `Compiled timeline '${storyboardId}' for '${runId}': ${report.totalFrames} frames (${report.durationSec}s)`,
        );
        console.log(`  timeline: ${report.timelinePath}`);
        console.log(`  SRT:      ${report.srtPath}`);
        for (const w of report.warnings) {
          console.warn(`  [WARN] ${w}`);
        }
      }
      return EXIT_CODES.OK;
    }

    case "render": {
      const report = await runRenderStage({
        runId,
        voiceMode: voiceProvider,
        resume: boolFlag(flags, "resume", false),
        force: boolFlag(flags, "force", false),
      });
      console.log(
        asJson
          ? JSON.stringify(report, null, 2)
          : `Rendered ${report.deliveryMp4Path} (${(report.bytes / (1024 * 1024)).toFixed(2)} MiB, ${report.frameCount} frames, cached=${report.cached})`,
      );
      return EXIT_CODES.OK;
    }

    case "export": {
      const report = await runExportReadmeStage({ runId });
      if (asJson) {
        console.log(JSON.stringify(report, null, 2));
      } else {
        console.log(
          `Exported ${report.items.length} README media assets (${report.totalMiB} MiB, <=20 MiB: ${report.within20MiBBudget})`,
        );
        for (const item of report.items) {
          console.log(`  - ${item.fileName}: ${(item.bytes / 1024).toFixed(1)} KB (${item.width}x${item.height})`);
        }
      }
      return report.ok ? EXIT_CODES.OK : EXIT_CODES.QA_REJECTED;
    }

    case "qa": {
      const report = await runQaStage({ runId });
      if (asJson) {
        console.log(JSON.stringify(report, null, 2));
      } else {
        console.log(`QA '${runId}': technical=${report.technical}, visual=${report.visual}, humanApproval=${report.humanApproval}`);
        for (const c of report.checks) {
          console.log(`  [${c.status.toUpperCase()}] ${c.gate}: ${c.summary}`);
        }
        console.log(`  Report: ${report.reportMdPath}`);
      }
      return report.technical === "pass" ? EXIT_CODES.OK : EXIT_CODES.QA_REJECTED;
    }

    case "build": {
      // 1. plan
      const planRes = runPlanPreview({ storyboardId });
      if (!planRes.ok) {
        console.error(`Build stopped at plan: ${planRes.errors.join("; ")}`);
        return EXIT_CODES.CONFIG_PREFLIGHT;
      }

      // 2. ingest
      const ingestRes = await runIngest({
        runId,
        storyboardId,
        sourceDir: strFlag(flags, "source"),
      });
      if (ingestRes.errors.length > 0) {
        console.error(`Build stopped at ingest: ${ingestRes.errors.join("; ")}`);
        return EXIT_CODES.CAPTURE_FAILED;
      }
      if (ingestRes.waitingForImport) {
        const msg = `Build waiting_for_import for '${runId}': missing captures [${ingestRes.missingDemos.join(", ")}]`;
        console.log(asJson ? JSON.stringify({ status: "waiting_for_import", missingDemos: ingestRes.missingDemos }, null, 2) : msg);
        return EXIT_CODES.WAITING_FOR_IMPORT;
      }

      // 3. voice
      await runVoiceStage({ runId, provider: voiceProvider });

      // 4. timeline
      const tlRes = compileTimeline({ runId, storyboardId, voiceMode: voiceProvider });

      // 5. render
      const renderRes = await runRenderStage({
        runId,
        voiceMode: voiceProvider,
        resume: boolFlag(flags, "resume", false),
        force: boolFlag(flags, "force", false),
      });

      // 6. export
      const exportRes = await runExportReadmeStage({ runId });

      // 7. qa
      const qaRes = await runQaStage({ runId });

      const summary = {
        ok: qaRes.technical === "pass" && exportRes.ok,
        runId,
        storyboardId,
        durationSec: tlRes.durationSec,
        deliveryMp4: renderRes.deliveryMp4Path,
        readmeTotalMiB: exportRes.totalMiB,
        qaTechnical: qaRes.technical,
        humanApproval: qaRes.humanApproval,
        reportMd: qaRes.reportMdPath,
      };

      if (asJson) {
        console.log(JSON.stringify(summary, null, 2));
      } else {
        console.log(`\nBuild '${runId}' finished: technical QA=${qaRes.technical}, humanApproval=${qaRes.humanApproval}`);
        console.log(`  LinkedIn MP4: ${renderRes.deliveryMp4Path} (${(renderRes.bytes / (1024 * 1024)).toFixed(2)} MiB)`);
        console.log(`  README set:   ${exportRes.items.length} files, ${exportRes.totalMiB} MiB (<= 20 MiB: ${exportRes.within20MiBBudget})`);
        console.log(`  QA report:    ${qaRes.reportMdPath}`);
      }

      return summary.ok ? EXIT_CODES.OK : EXIT_CODES.QA_REJECTED;
    }

    case "approve": {
      const reviewer = strFlag(flags, "reviewer", "")!;
      const report = runApprove({ runId, reviewer });
      console.log(
        asJson
          ? JSON.stringify(report, null, 2)
          : `Approved '${runId}' by '${report.reviewer}' (digest ${report.outputsDigestSha256.slice(0, 12)}...)`,
      );
      return EXIT_CODES.OK;
    }

    case "publish-readme": {
      const dryRun = flags["apply"] ? false : boolFlag(flags, "dry-run", true);
      const report = runPublishReadme({ runId, dryRun });
      if (asJson) {
        console.log(JSON.stringify(report, null, 2));
      } else {
        console.log(report.message);
        for (const f of report.filesPlanned) {
          console.log(`  ${dryRun ? "[DRY-RUN]" : "[COPIED]"} ${f.fileName} (${(f.bytes / 1024).toFixed(1)} KB)`);
        }
        for (const err of report.errors) {
          console.error(`  - ${err}`);
        }
      }
      return report.ok ? EXIT_CODES.OK : EXIT_CODES.CONFIG_PREFLIGHT;
    }

    case "smoke": {
      try {
        const report = await runP0Smoke();
        if (asJson) {
          console.log(JSON.stringify(report, null, 2));
        } else {
          console.log(`P0 Smoke Spike: ${report.ok ? "PASS" : "FAIL"}`);
          console.log(`Work directory: ${report.workDir}`);
          console.log(
            `  Fixture MP4:    ${report.artifacts.fixtureMp4.bytes} B (${report.artifacts.fixtureMp4.assertions.join(", ")})`,
          );
          console.log(
            `  Remotion MP4:   ${report.artifacts.remotionMasterMp4.bytes} B (${report.artifacts.remotionMasterMp4.assertions.join(", ")})`,
          );
          console.log(
            `  Delivery MP4:   ${report.artifacts.deliveryMp4.bytes} B (${report.artifacts.deliveryMp4.assertions.join(", ")})`,
          );
          console.log(
            `  Preview GIF:    ${report.artifacts.previewGif.bytes} B (${report.artifacts.previewGif.assertions.join(", ")})`,
          );
          console.log(
            `  Exact PNG (#45):${report.artifacts.exactFramePng.bytes} B (${report.artifacts.exactFramePng.assertions.join(", ")})`,
          );
          console.log(
            `  Contact Sheet:  ${report.artifacts.contactSheetJpg.bytes} B (q=${report.artifacts.contactSheetJpg.quality}, <=350KB=${report.artifacts.contactSheetJpg.within350KbLimit})`,
          );
        }
        return report.ok ? EXIT_CODES.OK : EXIT_CODES.QA_REJECTED;
      } catch (err) {
        console.error(`P0 Smoke Spike failed: ${err instanceof Error ? err.message : String(err)}`);
        return EXIT_CODES.DEPENDENCY_OR_RENDER_FAILED;
      }
    }

    default: {
      console.error(`Unknown command: '${command}'. Run 'npm run media -- --help' for available commands.`);
      return EXIT_CODES.CONFIG_PREFLIGHT;
    }
  }
}

main()
  .then((code) => {
    process.exit(code);
  })
  .catch((err) => {
    console.error(err instanceof Error ? err.stack ?? err.message : String(err));
    process.exit(EXIT_CODES.DEPENDENCY_OR_RENDER_FAILED);
  });
