import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { afterAll, describe, expect, it } from "vitest";
import { loadLocalToolchainConfig } from "../src/config/localConfig.js";
import { getProjectPaths } from "../src/config/paths.js";
import { probeMedia, verifyDecodeIntegrity } from "../src/ffmpeg/ffmpegTools.js";
import {
  getRunOutputDir,
  getRunWorkDir,
  loadRunManifest,
  saveRunManifest,
  writeJsonAtomic,
} from "../src/manifest/runManifest.js";
import { runProcess } from "../src/process/spawnRunner.js";
import { buildReadmeMediaSnippet, runExportReadmeStage } from "../src/stages/exportReadme.js";
import { runIngest } from "../src/stages/ingest.js";

const TEST_RUN_ID = "vitest-inspector-stills";
const TEST_STORYBOARD_ID = "vitest-inspector-stills";

async function createSyntheticPng(
  ffmpegPath: string,
  outPath: string,
  width: number,
  height: number,
  color: string,
): Promise<void> {
  fs.mkdirSync(path.dirname(outPath), { recursive: true });
  const res = await runProcess(ffmpegPath, [
    "-hide_banner",
    "-y",
    "-f",
    "lavfi",
    "-i",
    `color=c=${color}:s=${width}x${height}:d=0.1`,
    "-frames:v",
    "1",
    outPath,
  ]);
  if (res.exitCode !== 0) {
    throw new Error(`Synthetic PNG gen failed: ${res.stderr}`);
  }
}

describe("Inspector Stills (EditorWorkflowStill & InspectorShowcaseStill)", () => {
  const paths = getProjectPaths();
  const toolchain = loadLocalToolchainConfig();
  const tmpSourceDir = fs.mkdtempSync(path.join(os.tmpdir(), "navmesh-insp-src-"));
  const tmpStoryboardPath = path.join(paths.configDir, "storyboards", `${TEST_STORYBOARD_ID}.json`);

  afterAll(() => {
    fs.rmSync(tmpSourceDir, { recursive: true, force: true });
    fs.rmSync(tmpStoryboardPath, { force: true });
    fs.rmSync(getRunWorkDir(TEST_RUN_ID), { recursive: true, force: true });
    fs.rmSync(getRunOutputDir(TEST_RUN_ID), { recursive: true, force: true });
    fs.rmSync(path.join(paths.remotionStagingDir, TEST_RUN_ID), { recursive: true, force: true });
  });

  it("generates README snippet with YouTube link, all 9 media files, and falls back cleanly", () => {
    const withInspectors = buildReadmeMediaSnippet(true);
    expect(withInspectors).toContain("https://www.youtube.com/watch?v=K8b09WHN63s");
    for (const file of [
      "overview.gif",
      "profiles.gif",
      "crawler.gif",
      "traversal.gif",
      "dynamic-door.gif",
      "moving-platform.gif",
      "editor.png",
      "inspectors.png",
      "benchmark.png",
    ]) {
      expect(withInspectors).toContain(`docs/media/${file}`);
    }
    expect(withInspectors).toContain("### Verified 1,000-agent scaling (v0.1.0)");

    const withoutInspectors = buildReadmeMediaSnippet(false);
    expect(withoutInspectors).toContain("docs/media/editor.png");
    expect(withoutInspectors).not.toContain("docs/media/inspectors.png");
  });

  it("ingests inspectors/*.png, renders 1080p EditorWorkflowStill and InspectorShowcaseStill, and preserves existing MP4 manifest entry", async () => {
    writeJsonAtomic(tmpStoryboardPath, {
      schemaVersion: 1,
      id: TEST_STORYBOARD_ID,
      language: "en-US",
      fps: 30,
      width: 1920,
      height: 1080,
      voiceModeDefault: "none",
      segments: [
        {
          id: "geometry",
          demoId: "geometry",
          sourceRange: { startFrame: 0, durationSeconds: 2.0 },
          timelineFrames: 60,
          title: "Geometry",
          layout: "editor-inset",
        },
      ],
    });

    // Generate synthetic 1080p editor-graph.png + 5 Unity inspector PNGs
    await createSyntheticPng(toolchain.ffmpegPath, path.join(tmpSourceDir, "png", "editor-graph.png"), 1920, 1080, "#0F172A");
    await createSyntheticPng(toolchain.ffmpegPath, path.join(tmpSourceDir, "png", "geometry.png"), 1920, 1080, "#1E293B");

    const inspDir = path.join(tmpSourceDir, "inspectors");
    await createSyntheticPng(toolchain.ffmpegPath, path.join(inspDir, "window-navigation2d.png"), 520, 560, "#2B2B2B");
    await createSyntheticPng(toolchain.ffmpegPath, path.join(inspDir, "inspector-surface.png"), 450, 580, "#333333");
    await createSyntheticPng(toolchain.ffmpegPath, path.join(inspDir, "inspector-agent-type.png"), 440, 520, "#2E3440");
    await createSyntheticPng(toolchain.ffmpegPath, path.join(inspDir, "inspector-agent.png"), 440, 540, "#282C34");
    await createSyntheticPng(toolchain.ffmpegPath, path.join(inspDir, "inspector-link.png"), 440, 440, "#30343F");

    // 1. Ingest
    const ingestRes = await runIngest({
      runId: TEST_RUN_ID,
      storyboardId: TEST_STORYBOARD_ID,
      sourceDir: tmpSourceDir,
    });
    expect(ingestRes.ok).toBe(true);
    expect(ingestRes.ingestedInspectors).toEqual([
      "inspector-agent-type.png",
      "inspector-agent.png",
      "inspector-link.png",
      "inspector-surface.png",
      "window-navigation2d.png",
    ]);

    // Seed an existing linkedin-silent MP4 entry in run-manifest.json to ensure export preserves it
    const seededManifest = loadRunManifest(TEST_RUN_ID)!;
    seededManifest.outputs.push({
      id: "linkedin-silent",
      kind: "mp4",
      root: "output",
      path: "NavMesh2D_LinkedIn_EN_Silent.mp4",
      sha256: "f".repeat(64),
      bytes: 1234567,
      width: 1920,
      height: 1080,
      fps: 30,
      frameCount: 1740,
      durationSec: 58,
    });
    saveRunManifest(seededManifest);

    // 2. Export README stills
    const exportRes = await runExportReadmeStage({ runId: TEST_RUN_ID });
    expect(exportRes.ok).toBe(true);
    expect(exportRes.items.some((i) => i.fileName === "editor.png")).toBe(true);
    expect(exportRes.items.some((i) => i.fileName === "inspectors.png")).toBe(true);

    // 3. Probe & decode-verify both 1920x1080 rendered PNGs
    for (const fileName of ["editor.png", "inspectors.png"]) {
      const abs = path.join(exportRes.readmeDir, fileName);
      const probe = await probeMedia(toolchain.ffprobePath, abs);
      const dec = await verifyDecodeIntegrity(toolchain.ffmpegPath, abs);
      expect(dec.ok).toBe(true);
      expect(probe.video?.width).toBe(1920);
      expect(probe.video?.height).toBe(1080);
    }

    // 4. Confirm snippet mentions inspectors.png and linkedin-silent entry was preserved
    const snippet = fs.readFileSync(exportRes.snippetPath, "utf-8");
    expect(snippet).toContain("docs/media/inspectors.png");
    const updatedManifest = loadRunManifest(TEST_RUN_ID)!;
    expect(updatedManifest.outputs.some((o) => o.id === "linkedin-silent")).toBe(true);
    expect(updatedManifest.outputs.some((o) => o.id === "readme-editor-png")).toBe(true);
    expect(updatedManifest.outputs.some((o) => o.id === "readme-inspectors-png")).toBe(true);
  });
});
