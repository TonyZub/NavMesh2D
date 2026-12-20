import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { describe, expect, it } from "vitest";
import { loadLocalToolchainConfig } from "../src/config/localConfig.js";
import { resolveSafeChildPath } from "../src/config/paths.js";
import { runProcess } from "../src/process/spawnRunner.js";

describe("paths & spawnRunner", () => {
  it("resolves nested Windows paths containing spaces and Unicode safely inside baseDir", () => {
    const tmpBase = fs.mkdtempSync(path.join(os.tmpdir(), "navmesh media test "));
    try {
      const target = resolveSafeChildPath(tmpBase, "clips with spaces/сцена 01/capture.mp4");
      expect(target.startsWith(path.resolve(tmpBase))).toBe(true);
      expect(target).toContain("clips with spaces");
      expect(target).toContain("сцена 01");
    } finally {
      fs.rmSync(tmpBase, { recursive: true, force: true });
    }
  });

  it("rejects path traversal, absolute escapes, and null bytes", () => {
    const tmpBase = fs.mkdtempSync(path.join(os.tmpdir(), "navmesh-safe-"));
    try {
      expect(() => resolveSafeChildPath(tmpBase, "../escape.mp4")).toThrow(/escapes base directory/i);
      expect(() => resolveSafeChildPath(tmpBase, "sub/../../escape.mp4")).toThrow(/escapes base directory/i);
      expect(() => resolveSafeChildPath(tmpBase, "C:\\Program Files\\Unity\\Unity.exe")).toThrow(/Absolute paths/i);
      expect(() => resolveSafeChildPath(tmpBase, "bad\0path.mp4")).toThrow(/Invalid relative path/i);
    } finally {
      fs.rmSync(tmpBase, { recursive: true, force: true });
    }
  });

  it("passes arguments with spaces, quotes, and shell metacharacters literally via spawn(shell: false)", async () => {
    const spacedArg = "C:\\Program Files\\Unity\\Hub\\Editor\\6000.3.10f1\\Editor\\Unity.exe & echo INJECTED";
    const result = await runProcess(process.execPath, ["-e", "process.stdout.write(process.argv[1])", spacedArg]);

    expect(result.exitCode).toBe(0);
    expect(result.stdout).toBe(spacedArg);
    expect(result.timedOut).toBe(false);
  });

  it("prefers env vars over media.local.json", () => {
    const tmpRoot = fs.mkdtempSync(path.join(os.tmpdir(), "navmesh-cfg-"));
    try {
      fs.writeFileSync(
        path.join(tmpRoot, "media.local.json"),
        JSON.stringify({
          unityEditorPath: "C:\\From File\\Unity.exe",
          ffmpegPath: "C:\\From File\\ffmpeg.exe",
          ffprobePath: "C:\\From File\\ffprobe.exe",
        }),
        "utf-8",
      );

      const fromFile = loadLocalToolchainConfig(tmpRoot, {});
      expect(fromFile.unityEditorPath).toBe("C:\\From File\\Unity.exe");
      expect(fromFile.sources.unityEditorPath).toBe("media.local.json");

      const fromEnv = loadLocalToolchainConfig(tmpRoot, {
        UNITY_EDITOR_PATH: "C:\\From Env\\Unity.exe",
        FFMPEG_PATH: "C:\\From Env\\ffmpeg.exe",
      });
      expect(fromEnv.unityEditorPath).toBe("C:\\From Env\\Unity.exe");
      expect(fromEnv.sources.unityEditorPath).toBe("env");
      expect(fromEnv.ffmpegPath).toBe("C:\\From Env\\ffmpeg.exe");
      expect(fromEnv.ffprobePath).toBe("C:\\From File\\ffprobe.exe");
    } finally {
      fs.rmSync(tmpRoot, { recursive: true, force: true });
    }
  });
});
