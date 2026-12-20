import fs from "node:fs";
import path from "node:path";
import { getProjectPaths } from "../config/paths.js";
import {
  computeOutputsDigest,
  getRunOutputDir,
  loadRunManifest,
  saveRunManifest,
  sha256File,
} from "../manifest/runManifest.js";

export interface ApproveReport {
  ok: boolean;
  runId: string;
  reviewer: string;
  approvedAtUtc: string;
  outputsDigestSha256: string;
  manifestPath: string;
}

export interface PublishReadmeReport {
  ok: boolean;
  dryRun: boolean;
  runId: string;
  approved: boolean;
  targetMediaDir: string;
  readmePath: string;
  filesPlanned: Array<{ fileName: string; src: string; dst: string; bytes: number; sha256: string }>;
  totalBytes: number;
  totalMiB: number;
  within20MiBBudget: boolean;
  snippetContent: string;
  readmeHasMarkers: boolean;
  errors: string[];
  message: string;
}

/**
 * Records explicit human approval bound to the current SHA-256 digest of all outputs.
 * Refuses approval if QA technical gate has not passed or reviewer name is empty.
 */
export function runApprove(options: {
  runId: string;
  reviewer: string;
  mediaRootOverride?: string;
}): ApproveReport {
  const { runId, reviewer, mediaRootOverride } = options;
  const trimmedReviewer = reviewer.trim();
  if (!trimmedReviewer) {
    throw new Error("Approval requires an explicit non-empty --reviewer <name>.");
  }

  const manifest = loadRunManifest(runId, mediaRootOverride);
  if (!manifest) {
    throw new Error(`Run manifest not found for '${runId}'.`);
  }
  if (manifest.qa.status !== "pass") {
    throw new Error(`Cannot approve run '${runId}': QA status is '${manifest.qa.status}' (must be 'pass').`);
  }

  const digest = computeOutputsDigest(manifest.outputs);
  const now = new Date().toISOString();
  manifest.approval = {
    status: "approved",
    reviewer: trimmedReviewer,
    approvedAtUtc: now,
    outputsDigestSha256: digest,
  };
  manifest.status = "approved";

  const manifestPath = saveRunManifest(manifest, mediaRootOverride);
  return {
    ok: true,
    runId,
    reviewer: trimmedReviewer,
    approvedAtUtc: now,
    outputsDigestSha256: digest,
    manifestPath,
  };
}

/**
 * Prepares or executes publication of approved README media from output/<runId>/readme/ to docs/media/.
 * Defaults strictly to dryRun=true. Never edits README.md directly (architect zone) and never commits/pushes.
 */
export function runPublishReadme(options: {
  runId: string;
  dryRun?: boolean;
  mediaRootOverride?: string;
}): PublishReadmeReport {
  const { runId, mediaRootOverride } = options;
  const dryRun = options.dryRun ?? true;
  const paths = getProjectPaths(mediaRootOverride);
  const outputDir = getRunOutputDir(runId, mediaRootOverride);
  const readmeDir = path.join(outputDir, "readme");
  const snippetPath = path.join(outputDir, "README_media_snippet.md");
  const targetMediaDir = path.join(paths.repoRoot, "docs", "media");
  const readmePath = path.join(paths.repoRoot, "README.md");

  const errors: string[] = [];
  const manifest = loadRunManifest(runId, mediaRootOverride);
  if (!manifest) {
    throw new Error(`Run manifest not found for '${runId}'.`);
  }

  const currentDigest = computeOutputsDigest(manifest.outputs);
  const approved =
    manifest.approval.status === "approved" &&
    manifest.approval.outputsDigestSha256 === currentDigest;

  if (!dryRun && !approved) {
    errors.push(
      `Run '${runId}' is not human-approved for the current outputs digest. Run 'npm run media -- approve --run ${runId} --reviewer <name>' after manual review first.`,
    );
  }

  if (!fs.existsSync(snippetPath)) {
    errors.push(`Missing README_media_snippet.md at ${snippetPath}`);
  }
  const snippetContent = fs.existsSync(snippetPath) ? fs.readFileSync(snippetPath, "utf-8") : "";

  const filesPlanned: PublishReadmeReport["filesPlanned"] = [];
  let totalBytes = 0;

  if (!fs.existsSync(readmeDir)) {
    errors.push(`Missing README candidate directory: ${readmeDir}`);
  } else {
    // Only publish files actually referenced in README_media_snippet.md, or all validated gif/png candidates
    const referencedFiles = new Set<string>();
    for (const match of snippetContent.matchAll(/docs\/media\/([A-Za-z0-9._-]+)/g)) {
      if (match[1]) {
        referencedFiles.add(match[1]);
      }
    }

    const candidates = fs
      .readdirSync(readmeDir)
      .filter((f) => {
        const ext = path.extname(f).toLowerCase();
        return (ext === ".gif" || ext === ".png") && (referencedFiles.size === 0 || referencedFiles.has(f));
      })
      .sort();

    for (const ref of referencedFiles) {
      if (!fs.existsSync(path.join(readmeDir, ref))) {
        errors.push(`README_media_snippet.md references missing file 'docs/media/${ref}'`);
      }
    }

    for (const fileName of candidates) {
      const src = path.join(readmeDir, fileName);
      const dst = path.join(targetMediaDir, fileName);
      const bytes = fs.statSync(src).size;
      const sha = sha256File(src);
      totalBytes += bytes;
      filesPlanned.push({ fileName, src, dst, bytes, sha256: sha });

      const manifestRec = manifest.outputs.find((o) => o.path === `readme/${fileName}`);
      if (manifestRec && manifestRec.sha256 !== sha) {
        errors.push(`SHA-256 drift detected on readme/${fileName} vs run-manifest.json`);
      }
    }
  }

  const totalMiB = Number((totalBytes / (1024 * 1024)).toFixed(2));
  const within20MiBBudget = totalBytes <= 20 * 1024 * 1024;
  if (!within20MiBBudget) {
    errors.push(`Planned docs/media/ payload (${totalMiB} MiB) exceeds 20 MiB budget.`);
  }

  const readmeText = fs.existsSync(readmePath) ? fs.readFileSync(readmePath, "utf-8") : "";
  const readmeHasMarkers =
    readmeText.includes("<!-- media-pipeline:start -->") &&
    readmeText.includes("<!-- media-pipeline:end -->");

  if (!dryRun && errors.length === 0) {
    fs.mkdirSync(targetMediaDir, { recursive: true });
    for (const f of filesPlanned) {
      fs.copyFileSync(f.src, f.dst);
    }
  }

  const ok = errors.length === 0;
  return {
    ok,
    dryRun,
    runId,
    approved,
    targetMediaDir,
    readmePath,
    filesPlanned,
    totalBytes,
    totalMiB,
    within20MiBBudget,
    snippetContent,
    readmeHasMarkers,
    errors,
    message: dryRun
      ? `Dry-run complete: ${filesPlanned.length} files (${totalMiB} MiB) verified for docs/media/; README.md untouched (architect review required).`
      : ok
        ? `Copied ${filesPlanned.length} approved media files (${totalMiB} MiB) into docs/media/. README.md untouched (hand off README_media_snippet.md to architect).`
        : "publish-readme blocked due to validation/approval errors.",
  };
}
