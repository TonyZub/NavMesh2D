import path from "node:path";
import { getRunWorkDir, loadRunManifest, saveRunManifest, writeJsonAtomic } from "../manifest/runManifest.js";

export type VoiceProviderName = "none" | "elevenlabs" | "local";

export interface VoiceSynthesisRequest {
  segmentId: string;
  text: string;
  language: string;
  voiceId?: string;
}

export interface VoiceSynthesisResult {
  segmentId: string;
  audioPath: string;
  durationSec: number;
  provider: VoiceProviderName;
}

export interface VoiceProvider {
  readonly name: VoiceProviderName;
  synthesize(request: VoiceSynthesisRequest): Promise<VoiceSynthesisResult>;
}

export interface VoiceStageReport {
  ok: boolean;
  runId: string;
  provider: VoiceProviderName;
  voiceManifestPath: string;
  tracks: VoiceSynthesisResult[];
  message: string;
}

/**
 * Prepares audio voice tracks for a run.
 * v1 defaults to --provider none (silent delivery with readable burned-in captions + SRT).
 * Paid/external providers (elevenlabs, local) fail explicitly when not configured instead of silently downgrading.
 */
export async function runVoiceStage(options: {
  runId: string;
  provider: VoiceProviderName;
  mediaRootOverride?: string;
}): Promise<VoiceStageReport> {
  const { runId, provider, mediaRootOverride } = options;

  if (provider !== "none") {
    throw new Error(
      `Voice provider '${provider}' is not configured in v1. Re-run with '--voice none' (or configure TTS credentials in P5).`,
    );
  }

  const workDir = getRunWorkDir(runId, mediaRootOverride);
  const voiceManifestPath = path.join(workDir, "voice-manifest.json");
  writeJsonAtomic(voiceManifestPath, {
    schemaVersion: 1,
    runId,
    provider: "none",
    generatedAtUtc: new Date().toISOString(),
    tracks: [],
  });

  const manifest = loadRunManifest(runId, mediaRootOverride);
  if (manifest) {
    saveRunManifest(manifest, mediaRootOverride);
  }

  return {
    ok: true,
    runId,
    provider: "none",
    voiceManifestPath,
    tracks: [],
    message: "Voice stage complete: silent mode (--provider none, 0 audio tracks).",
  };
}
