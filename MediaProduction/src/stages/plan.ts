import fs from "node:fs";
import { getProjectPaths } from "../config/paths.js";
import { SchemaRegistry } from "../schemas/validator.js";

export interface PlanPreviewReport {
  ok: boolean;
  pipelineConfigPath: string;
  schemasLoaded: string[];
  message: string;
  errors: string[];
}

export function runPlanPreview(mediaRootOverride?: string): PlanPreviewReport {
  const paths = getProjectPaths(mediaRootOverride);
  const errors: string[] = [];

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

  return {
    ok: errors.length === 0,
    pipelineConfigPath: paths.pipelineConfigFile,
    schemasLoaded: schemaReport.loadedSchemas,
    message:
      errors.length === 0
        ? "P0 plan preflight passed: pipeline.json and v1 JSON schemas are valid (full storyboard/demo resolution arrives in P1)."
        : "Plan preflight failed.",
    errors,
  };
}
