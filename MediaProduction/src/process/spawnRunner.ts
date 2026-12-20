import { spawn, type ChildProcess } from "node:child_process";

export interface SpawnResult {
  executable: string;
  args: string[];
  exitCode: number | null;
  signal: NodeJS.Signals | null;
  stdout: string;
  stderr: string;
  timedOut: boolean;
  durationMs: number;
}

export interface SpawnOptions {
  cwd?: string;
  env?: NodeJS.ProcessEnv;
  timeoutMs?: number;
  signal?: AbortSignal;
}

const activeChildren = new Set<ChildProcess>();
let shutdownHooksInstalled = false;

export function installProcessShutdownHooks(): void {
  if (shutdownHooksInstalled) {
    return;
  }
  shutdownHooksInstalled = true;

  const terminateAll = (sig: NodeJS.Signals) => {
    for (const child of activeChildren) {
      try {
        child.kill(sig);
      } catch {
        // Ignore already exited child
      }
    }
  };

  process.once("SIGINT", () => {
    terminateAll("SIGINT");
    process.exit(130);
  });

  process.once("SIGTERM", () => {
    terminateAll("SIGTERM");
    process.exit(143);
  });
}

/**
 * Executes a child process strictly via spawn(executable, args, { shell: false }).
 * Never interpolates arguments through a shell, preserving Windows paths with spaces and Unicode.
 */
export function runProcess(
  executable: string,
  args: string[],
  options: SpawnOptions = {},
): Promise<SpawnResult> {
  installProcessShutdownHooks();

  return new Promise((resolve, reject) => {
    const startTime = Date.now();
    let stdout = "";
    let stderr = "";
    let timedOut = false;
    let settled = false;

    const child = spawn(executable, args, {
      cwd: options.cwd,
      env: options.env ?? process.env,
      shell: false,
      windowsHide: true,
      stdio: ["ignore", "pipe", "pipe"],
    });

    activeChildren.add(child);

    let timeoutHandle: NodeJS.Timeout | undefined;
    if (options.timeoutMs && options.timeoutMs > 0) {
      timeoutHandle = setTimeout(() => {
        timedOut = true;
        try {
          child.kill("SIGTERM");
        } catch {
          // Ignore
        }
      }, options.timeoutMs);
    }

    const onAbort = () => {
      try {
        child.kill("SIGTERM");
      } catch {
        // Ignore
      }
    };

    if (options.signal) {
      if (options.signal.aborted) {
        onAbort();
      } else {
        options.signal.addEventListener("abort", onAbort, { once: true });
      }
    }

    const cleanup = () => {
      activeChildren.delete(child);
      if (timeoutHandle) {
        clearTimeout(timeoutHandle);
      }
      if (options.signal) {
        options.signal.removeEventListener("abort", onAbort);
      }
    };

    child.stdout?.on("data", (chunk: Buffer) => {
      stdout += chunk.toString("utf-8");
    });

    child.stderr?.on("data", (chunk: Buffer) => {
      stderr += chunk.toString("utf-8");
    });

    child.on("error", (err) => {
      if (settled) {
        return;
      }
      settled = true;
      cleanup();
      reject(err);
    });

    child.on("close", (exitCode, signal) => {
      if (settled) {
        return;
      }
      settled = true;
      cleanup();
      resolve({
        executable,
        args,
        exitCode,
        signal,
        stdout,
        stderr,
        timedOut,
        durationMs: Date.now() - startTime,
      });
    });
  });
}
