import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

export interface ProjectPaths {
  mediaRoot: string;
  repoRoot: string;
  configDir: string;
  schemasDir: string;
  workDir: string;
  outputDir: string;
  remotionDir: string;
  remotionEntry: string;
  remotionPublicDir: string;
  remotionFontsDir: string;
  remotionStagingDir: string;
  localConfigFile: string;
  pipelineConfigFile: string;
  unityProjectDir: string;
  unityProjectVersionFile: string;
}

export function getProjectPaths(mediaRootOverride?: string): ProjectPaths {
  const mediaRoot = path.resolve(mediaRootOverride ?? path.resolve(__dirname, "..", ".."));
  const repoRoot = path.resolve(mediaRoot, "..");
  const configDir = path.join(mediaRoot, "config");
  const remotionDir = path.join(mediaRoot, "remotion");
  const remotionPublicDir = path.join(remotionDir, "public");
  const unityProjectDir = path.join(repoRoot, "NavMesh2D");

  return {
    mediaRoot,
    repoRoot,
    configDir,
    schemasDir: path.join(configDir, "schemas"),
    workDir: path.join(mediaRoot, "work"),
    outputDir: path.join(mediaRoot, "output"),
    remotionDir,
    remotionEntry: path.join(remotionDir, "src", "index.ts"),
    remotionPublicDir,
    remotionFontsDir: path.join(remotionPublicDir, "fonts"),
    remotionStagingDir: path.join(remotionPublicDir, "_staging"),
    localConfigFile: path.join(mediaRoot, "media.local.json"),
    pipelineConfigFile: path.join(configDir, "pipeline.json"),
    unityProjectDir,
    unityProjectVersionFile: path.join(unityProjectDir, "ProjectSettings", "ProjectVersion.txt"),
  };
}

/**
 * Resolves a relative path inside baseDir and rejects any traversal, absolute escape,
 * null bytes, or symlink escape outside baseDir.
 */
export function resolveSafeChildPath(baseDir: string, relativePath: string): string {
  if (!relativePath || relativePath.includes("\0")) {
    throw new Error(`Invalid relative path: ${JSON.stringify(relativePath)}`);
  }

  if (path.isAbsolute(relativePath) || /^[a-zA-Z]:/.test(relativePath)) {
    throw new Error(`Absolute paths are not allowed here: ${relativePath}`);
  }

  const normalizedBase = path.resolve(baseDir);
  const candidate = path.resolve(normalizedBase, relativePath);
  const rel = path.relative(normalizedBase, candidate);

  if (rel === "" || rel.startsWith("..") || path.isAbsolute(rel)) {
    throw new Error(`Path escapes base directory (${normalizedBase}): ${relativePath}`);
  }

  // If the target already exists, verify realpath as well to block symlink escapes.
  if (fs.existsSync(candidate) && fs.existsSync(normalizedBase)) {
    const realBase = fs.realpathSync(normalizedBase);
    const realCandidate = fs.realpathSync(candidate);
    const realRel = path.relative(realBase, realCandidate);
    if (realRel.startsWith("..") || path.isAbsolute(realRel)) {
      throw new Error(`Resolved symlink escapes base directory (${realBase}): ${relativePath}`);
    }
  }

  return candidate;
}

export function toPosixPath(p: string): string {
  return p.split(path.sep).join("/");
}
