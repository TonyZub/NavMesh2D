import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { afterAll, describe, expect, it } from "vitest";
import { loadLocalToolchainConfig } from "../src/config/localConfig.js";
import { getProjectPaths } from "../src/config/paths.js";
import { generateSyntheticTestFixture } from "../src/ffmpeg/ffmpegTools.js";
import { getRunOutputDir, getRunWorkDir, writeJsonAtomic } from "../src/manifest/runManifest.js";
import { runExportReadmeStage } from "../src/stages/exportReadme.js";
import { runIngest } from "../src/stages/ingest.js";
import { runPublishReadme } from "../src/stages/publishReadme.js";
import { runQaStage } from "../src/stages/qa.js";
import { runRenderStage } from "../src/stages/render.js";
import { runVoiceStage } from "../src/stages/voice.js";
import { compileTimeline } from "../src/timeline/compiler.js";

const SYNTH_RUN_ID = "vitest-synthetic-e2e";
const SYNTH_STORYBOARD_ID = "vitest-synthetic-e2e";

describe("Synthetic E2E Pipeline (ingest -> voice -> timeline -> render -> export -> qa -> publish dry-run)", () => {
  const paths = getProjectPaths();
  const toolchain = loadLocalToolchainConfig();
  const tmpSourceDir = fs.mkdtempSync(path.join(os.tmpdir(), "navmesh-synth-rec-"));
  const tmpStoryboardPath = path.join(paths.configDir, "storyboards", `${SYNTH_STORYBOARD_ID}.json`);
  const tmpNarrationPath = path.join(paths.configDir, "narration", `${SYNTH_STORYBOARD_ID}.json`);

  afterAll(() => {
    fs.rmSync(tmpSourceDir, { recursive: true, force: true });
    fs.rmSync(tmpStoryboardPath, { force: true });
    fs.rmSync(tmpNarrationPath, { force: true });
    fs.rmSync(getRunWorkDir(SYNTH_RUN_ID), { recursive: true, force: true });
    fs.rmSync(getRunOutputDir(SYNTH_RUN_ID), { recursive: true, force: true });
    fs.rmSync(path.join(paths.remotionStagingDir, SYNTH_RUN_ID), { recursive: true, force: true });
  });

  it("returns waiting_for_import when captures are missing, then runs full synthetic E2E and caches render on --resume", async () => {
    // Create temporary 2-segment mini storyboard (4 seconds total = 120 frames @ 30 FPS)
    writeJsonAtomic(tmpStoryboardPath, {
      schemaVersion: 1,
      id: SYNTH_STORYBOARD_ID,
      language: "en-US",
      fps: 30,
      width: 1920,
      height: 1080,
      voiceModeDefault: "none",
      segments: [
        {
          id: "crawler",
          demoId: "crawler",
          sourceRange: { startEvent: "wall-contact", offsetFrames: -10, durationSeconds: 2.0 },
          timelineFrames: 60,
          title: "TEST FIXTURE · Crawler",
          narrationId: "crawler",
          evidenceIds: [],
          layout: "full-bleed",
          captionPosition: "bottom",
          speed: 1.0,
          speedLabel: "",
          holdEndFrames: 0,
        },
        {
          id: "scaling",
          demoId: "scaling",
          sourceRange: { startFrame: 0, durationSeconds: 2.0 },
          timelineFrames: 60,
          title: "TEST FIXTURE · Benchmark",
          narrationId: "benchmark",
          evidenceIds: ["bench-1000-agents", "qa-automated-tests"],
          layout: "benchmark-card",
          captionPosition: "bottom",
          speed: 1.0,
          speedLabel: "",
          holdEndFrames: 0,
        },
      ],
    });

    writeJsonAtomic(tmpNarrationPath, {
      schemaVersion: 1,
      id: SYNTH_STORYBOARD_ID,
      language: "en-US",
      cues: {
        crawler: {
          text: "Synthetic TEST FIXTURE clip verifying 60 to 30 FPS timeline compilation.",
          lines: [
            "Synthetic TEST FIXTURE clip verifying",
            "60 to 30 FPS timeline compilation.",
          ],
        },
        benchmark: {
          text: "Verified v0.1.0 benchmark evidence rendered cleanly via JSON props.",
          lines: [
            "Verified v0.1.0 benchmark evidence",
            "rendered cleanly via JSON props.",
          ],
        },
      },
    });

    // 1. Ingest with empty source dir -> must report waiting_for_import (not false success!)
    const waitingRes = await runIngest({
      runId: SYNTH_RUN_ID,
      storyboardId: SYNTH_STORYBOARD_ID,
      sourceDir: tmpSourceDir,
    });
    expect(waitingRes.waitingForImport).toBe(true);
    expect(waitingRes.missingDemos).toEqual(["crawler", "scaling"]);

    // 2. Generate synthetic 2.5s 60 FPS clips & events sidecar
    const capturesSrc = path.join(tmpSourceDir, "captures");
    const eventsSrc = path.join(tmpSourceDir, "events");
    fs.mkdirSync(capturesSrc, { recursive: true });
    fs.mkdirSync(eventsSrc, { recursive: true });

    const baseClip = path.join(capturesSrc, "crawler.mp4");
    await generateSyntheticTestFixture(toolchain.ffmpegPath, baseClip, {
      width: 1920,
      height: 1080,
      fps: 60,
      durationSec: 2.5,
    });
    fs.copyFileSync(baseClip, path.join(capturesSrc, "scaling.mp4"));

    writeJsonAtomic(path.join(eventsSrc, "crawler.events.json"), {
      schemaVersion: 1,
      runId: SYNTH_RUN_ID,
      demoId: "crawler",
      sceneAsset: "TEST_FIXTURE",
      fps: 60,
      warmupFrames: 0,
      recordedFrames: 150,
      events: [
        { seq: 1, event: "wall-contact", captureFrame: 20, simulationTime: 0.33, actor: "crawler" },
        { seq: 2, event: "ceiling-contact", captureFrame: 70, simulationTime: 1.16, actor: "crawler" },
      ],
    });

    // 3. Ingest -> PASS
    const ingestRes = await runIngest({
      runId: SYNTH_RUN_ID,
      storyboardId: SYNTH_STORYBOARD_ID,
      sourceDir: tmpSourceDir,
    });
    expect(ingestRes.ok).toBe(true);
    expect(ingestRes.waitingForImport).toBe(false);

    // 4. Voice (--provider none)
    const voiceRes = await runVoiceStage({ runId: SYNTH_RUN_ID, provider: "none" });
    expect(voiceRes.ok).toBe(true);

    // 5. Timeline compile
    const tlRes = compileTimeline({
      runId: SYNTH_RUN_ID,
      storyboardId: SYNTH_STORYBOARD_ID,
      voiceMode: "none",
    });
    expect(tlRes.ok).toBe(true);
    expect(tlRes.totalFrames).toBe(120);

    // 6. Render (fresh) + Resume (cache hit)
    const renderFresh = await runRenderStage({ runId: SYNTH_RUN_ID, voiceMode: "none" });
    expect(renderFresh.ok).toBe(true);
    expect(renderFresh.cached).toBe(false);
    expect(renderFresh.frameCount).toBe(120);

    const renderCached = await runRenderStage({ runId: SYNTH_RUN_ID, voiceMode: "none", resume: true });
    expect(renderCached.ok).toBe(true);
    expect(renderCached.cached).toBe(true);

    // 7. Export README deliverables (GIF + PNG + BenchmarkStill PNG)
    const exportRes = await runExportReadmeStage({ runId: SYNTH_RUN_ID });
    expect(exportRes.ok).toBe(true);
    expect(exportRes.within20MiBBudget).toBe(true);
    expect(exportRes.items.some((i) => i.fileName === "crawler.gif")).toBe(true);
    expect(exportRes.items.some((i) => i.fileName === "benchmark.png")).toBe(true);

    // 8. Automated QA gates (must pass technical, keep humanApproval === "pending", previews <= 300 KB)
    const qaRes = await runQaStage({ runId: SYNTH_RUN_ID });
    expect(qaRes.technical).toBe("pass");
    expect(qaRes.humanApproval).toBe("pending");
    expect(qaRes.previews.contactSheetBytes).toBeLessThanOrEqual(300 * 1024);
    expect(qaRes.previews.segmentStrips.length).toBe(2);
    for (const strip of qaRes.previews.segmentStrips) {
      expect(strip.bytes).toBeLessThanOrEqual(250 * 1024);
    }

    // 9. publish-readme --dry-run (verifies without mutating repo)
    const pubDry = runPublishReadme({ runId: SYNTH_RUN_ID, dryRun: true });
    expect(pubDry.dryRun).toBe(true);
    expect(pubDry.approved).toBe(false);
    // Dry-run will flag missing docs/media refs from snippet that weren't in the 2-demo mini storyboard,
    // which verifies the link checker works!
    expect(pubDry.errors.length).toBeGreaterThan(0);
  });
});
