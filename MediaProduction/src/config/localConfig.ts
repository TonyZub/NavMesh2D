import fs from "node:fs";
import { getProjectPaths } from "./paths.js";

export interface LocalToolchainConfig {
  unityEditorPath?: string;
  ffmpegPath?: string;
  ffprobePath?: string;
}

export interface ResolvedToolchainPaths {
  unityEditorPath: string | null;
  ffmpegPath: string;
  ffprobePath: string;
  sources: {
    unityEditorPath: "env" | "media.local.json" | "unset";
    ffmpegPath: "env" | "media.local.json" | "path-default";
    ffprobePath: "env" | "media.local.json" | "path-default";
  };
  localConfigLoaded: boolean;
  localConfigPath: string;
}

export function loadLocalToolchainConfig(
  mediaRootOverride?: string,
  env: NodeJS.ProcessEnv = process.env,
): ResolvedToolchainPaths {
  const paths = getProjectPaths(mediaRootOverride);
  let fileConfig: LocalToolchainConfig = {};
  let localConfigLoaded = false;

  if (fs.existsSync(paths.localConfigFile)) {
    const raw = fs.readFileSync(paths.localConfigFile, "utf-8");
    const parsed = JSON.parse(raw) as Record<string, unknown>;
    fileConfig = {
      unityEditorPath: typeof parsed.unityEditorPath === "string" ? parsed.unityEditorPath.trim() : undefined,
      ffmpegPath: typeof parsed.ffmpegPath === "string" ? parsed.ffmpegPath.trim() : undefined,
      ffprobePath: typeof parsed.ffprobePath === "string" ? parsed.ffprobePath.trim() : undefined,
    };
    localConfigLoaded = true;
  }

  const envUnity = env.UNITY_EDITOR_PATH?.trim();
  const envFfmpeg = env.FFMPEG_PATH?.trim();
  const envFfprobe = env.FFPROBE_PATH?.trim();

  const unityEditorPath = envUnity || fileConfig.unityEditorPath || null;
  const ffmpegPath = envFfmpeg || fileConfig.ffmpegPath || "ffmpeg";
  const ffprobePath = envFfprobe || fileConfig.ffprobePath || "ffprobe";

  return {
    unityEditorPath,
    ffmpegPath,
    ffprobePath,
    sources: {
      unityEditorPath: envUnity ? "env" : fileConfig.unityEditorPath ? "media.local.json" : "unset",
      ffmpegPath: envFfmpeg ? "env" : fileConfig.ffmpegPath ? "media.local.json" : "path-default",
      ffprobePath: envFfprobe ? "env" : fileConfig.ffprobePath ? "media.local.json" : "path-default",
    },
    localConfigLoaded,
    localConfigPath: paths.localConfigFile,
  };
}
