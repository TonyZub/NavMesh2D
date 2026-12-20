import { installProcessShutdownHooks } from "./process/spawnRunner.js";
import { formatDoctorReportText, runDoctor } from "./stages/doctor.js";
import { runPlanPreview } from "./stages/plan.js";
import { runP0Smoke } from "./stages/smoke.js";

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
  json: boolean;
  dryRun: boolean;
  help: boolean;
}

function parseCliArgs(argv: string[]): ParsedArgs {
  const positionals: string[] = [];
  let json = false;
  let dryRun = false;
  let help = false;

  for (const arg of argv) {
    if (arg === "--json") {
      json = true;
    } else if (arg === "--dry-run") {
      dryRun = true;
    } else if (arg === "--help" || arg === "-h") {
      help = true;
    } else if (!arg.startsWith("-")) {
      positionals.push(arg);
    }
  }

  return {
    command: positionals[0] ?? "help",
    json,
    dryRun,
    help,
  };
}

function printUsage(): void {
  console.log(`Platform Navigation 2D — Media Production CLI (P0)

Usage:
  npm run media -- <command> [options]

Commands:
  doctor      Verify Node, FFmpeg/FFprobe (libx264, palettegen, paletteuse), Unity, disk space, schemas, and Remotion
  plan        Validate pipeline config and v1 JSON schemas (dry-run preview)
  smoke       Run P0 Remotion + FFmpeg smoke spike (synthetic 60 FPS clip -> 30 FPS MP4, GIF, PNG, contact-sheet.jpg)

Options:
  --json      Output machine-readable JSON
  --dry-run   Preview without side effects (where supported)
  --help, -h  Show this help message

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
  const parsed = parseCliArgs(process.argv.slice(2));

  if (parsed.help || parsed.command === "help") {
    printUsage();
    return EXIT_CODES.OK;
  }

  switch (parsed.command) {
    case "doctor": {
      const report = await runDoctor();
      if (parsed.json) {
        console.log(JSON.stringify(report, null, 2));
      } else {
        console.log(formatDoctorReportText(report));
      }
      return report.ok ? EXIT_CODES.OK : EXIT_CODES.CONFIG_PREFLIGHT;
    }

    case "plan": {
      const report = runPlanPreview();
      if (parsed.json) {
        console.log(JSON.stringify(report, null, 2));
      } else {
        console.log(report.message);
        console.log(`Schemas loaded (${report.schemasLoaded.length}): ${report.schemasLoaded.join(", ")}`);
        if (report.errors.length > 0) {
          for (const err of report.errors) {
            console.error(`  - ${err}`);
          }
        }
      }
      return report.ok ? EXIT_CODES.OK : EXIT_CODES.CONFIG_PREFLIGHT;
    }

    case "smoke": {
      try {
        const report = await runP0Smoke();
        if (parsed.json) {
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
          if (report.errors.length > 0) {
            console.error("Errors:");
            for (const err of report.errors) {
              console.error(`  - ${err}`);
            }
          }
        }
        return report.ok ? EXIT_CODES.OK : EXIT_CODES.QA_REJECTED;
      } catch (err) {
        const msg = err instanceof Error ? err.message : String(err);
        if (parsed.json) {
          console.log(JSON.stringify({ ok: false, error: msg }, null, 2));
        } else {
          console.error(`P0 Smoke Spike failed: ${msg}`);
        }
        return EXIT_CODES.DEPENDENCY_OR_RENDER_FAILED;
      }
    }

    default: {
      console.error(`Unknown command: '${parsed.command}'. Run 'npm run media -- --help' for available commands.`);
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
