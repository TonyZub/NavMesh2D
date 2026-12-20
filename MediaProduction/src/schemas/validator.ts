import fs from "node:fs";
import path from "node:path";
import Ajv, { type ValidateFunction } from "ajv";
import addFormats from "ajv-formats";
import { getProjectPaths } from "../config/paths.js";

export interface SchemaValidationResult {
  valid: boolean;
  schemaFile: string;
  errors: string[];
}

export interface SchemaRegistryReport {
  ok: boolean;
  schemasDir: string;
  loadedSchemas: string[];
  errors: string[];
}

export class SchemaRegistry {
  private readonly ajv: Ajv;
  private readonly validators = new Map<string, ValidateFunction>();
  private readonly schemasDir: string;

  constructor(schemasDir?: string) {
    this.schemasDir = schemasDir ?? getProjectPaths().schemasDir;
    this.ajv = new Ajv({
      allErrors: true,
      strict: true,
      allowUnionTypes: false,
    });
    addFormats(this.ajv);
  }

  public loadAll(): SchemaRegistryReport {
    const errors: string[] = [];
    const loadedSchemas: string[] = [];

    if (!fs.existsSync(this.schemasDir)) {
      return {
        ok: false,
        schemasDir: this.schemasDir,
        loadedSchemas,
        errors: [`Schemas directory not found: ${this.schemasDir}`],
      };
    }

    const entries = fs
      .readdirSync(this.schemasDir)
      .filter((name) => name.endsWith(".schema.json"))
      .sort();

    if (entries.length === 0) {
      return {
        ok: false,
        schemasDir: this.schemasDir,
        loadedSchemas,
        errors: [`No *.schema.json files found in ${this.schemasDir}`],
      };
    }

    for (const fileName of entries) {
      const fullPath = path.join(this.schemasDir, fileName);
      try {
        const raw = fs.readFileSync(fullPath, "utf-8");
        const schemaObj = JSON.parse(raw) as Record<string, unknown>;
        const validate = this.ajv.compile(schemaObj);
        this.validators.set(fileName, validate);
        loadedSchemas.push(fileName);
      } catch (err) {
        const msg = err instanceof Error ? err.message : String(err);
        errors.push(`${fileName}: ${msg}`);
      }
    }

    return {
      ok: errors.length === 0,
      schemasDir: this.schemasDir,
      loadedSchemas,
      errors,
    };
  }

  public validate(schemaFile: string, data: unknown): SchemaValidationResult {
    let validator = this.validators.get(schemaFile);
    if (!validator) {
      const report = this.loadAll();
      if (!report.ok) {
        return { valid: false, schemaFile, errors: report.errors };
      }
      validator = this.validators.get(schemaFile);
    }

    if (!validator) {
      return {
        valid: false,
        schemaFile,
        errors: [`Schema not found: ${schemaFile}`],
      };
    }

    const valid = Boolean(validator(data));
    const errors = (validator.errors ?? []).map((e) => {
      const loc = e.instancePath || "/";
      return `${loc} ${e.message ?? "validation error"}`.trim();
    });

    return { valid, schemaFile, errors };
  }
}
