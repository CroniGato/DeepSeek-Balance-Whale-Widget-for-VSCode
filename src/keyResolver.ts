import * as fs from "fs";
import * as os from "os";
import * as path from "path";
import * as vscode from "vscode";

export type KeySource = "cline" | "env" | "manual" | "none";

export interface ResolvedKey {
  key: string | undefined;
  source: KeySource;
}

export function resolveClineDir(): string {
  return process.env.CLINE_DIR || path.join(os.homedir(), ".cline");
}

function readJsonFile(file: string): Record<string, unknown> | undefined {
  try {
    const raw = fs.readFileSync(file, "utf8");
    const parsed = JSON.parse(raw);
    if (parsed && typeof parsed === "object") {
      return parsed as Record<string, unknown>;
    }
  } catch {
    // file missing or invalid JSON
  }
  return undefined;
}

export async function resolveApiKey(context: vscode.ExtensionContext): Promise<ResolvedKey> {
  const clineSecretsPath = path.join(resolveClineDir(), "data", "secrets.json");
  const clineSecrets = readJsonFile(clineSecretsPath);
  const clineKey = clineSecrets?.["deepSeekApiKey"];
  if (typeof clineKey === "string" && clineKey.trim().length > 0) {
    return { key: clineKey.trim(), source: "cline" };
  }

  const envKey = process.env.DEEPSEEK_API_KEY;
  if (envKey && envKey.trim().length > 0) {
    return { key: envKey.trim(), source: "env" };
  }

  const manualKey = await context.secrets.get("deepseekWhale.apiKey");
  if (manualKey && manualKey.trim().length > 0) {
    return { key: manualKey.trim(), source: "manual" };
  }

  return { key: undefined, source: "none" };
}

export function maskKey(key: string): string {
  if (key.length <= 8) {
    return "****";
  }
  return `${key.slice(0, 4)}****${key.slice(-4)}`;
}