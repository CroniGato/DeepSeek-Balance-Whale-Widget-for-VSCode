import { spawn, type ChildProcess } from "child_process";
import * as path from "path";
import * as readline from "readline";
import * as vscode from "vscode";
import type { PopupData } from "./extension";

export interface WidgetConfig {
  scale: number;
  sound: boolean;
  vol: number;
  soundSet: string;
  peakMode: string;
  bubbleOn: boolean;
}

export interface WidgetPos {
  v: number;
  hAnchor: string;
  hDist: number;
  vAnchor: string;
  vDist: number;
}

export const WIDGET_CONFIG_KEY = "deepseekWhale.widgetConfig";
export const WIDGET_POS_KEY = "deepseekWhale.widgetPos";

interface OverlayHostDeps {
  getPayload: () => PopupData | undefined;
  onRefresh: () => void;
}

const READY_TIMEOUT_MS = 10000;

export class OverlayHost {
  private proc: ChildProcess | undefined;
  private stdin: NodeJS.WritableStream | undefined;
  private ready = false;
  private queued: unknown[] = [];

  constructor(
    private context: vscode.ExtensionContext,
    private deps: OverlayHostDeps
  ) {}

  get running(): boolean {
    return !!this.proc;
  }

  start(): Promise<boolean> {
    if (this.proc) {
      return Promise.resolve(true);
    }
    if (process.platform !== "win32") {
      return Promise.resolve(false);
    }
    return new Promise<boolean>((resolve) => {
      const mediaDir = path.join(this.context.extensionUri.fsPath, "media");
      const exe = path.join(mediaDir, "overlay", "whale-overlay.exe");
      let child: ChildProcess;
      try {
        child = spawn(exe, [mediaDir], { stdio: ["pipe", "pipe", "ignore"] });
      } catch {
        resolve(false);
        return;
      }
      this.proc = child;
      this.stdin = child.stdin ?? undefined;
      this.ready = false;
      this.queued = [];

      const timer = setTimeout(() => {
        this.stop();
        resolve(false);
      }, READY_TIMEOUT_MS);

      const rl = readline.createInterface({ input: child.stdout as NodeJS.ReadableStream });
      rl.on("line", (line) => {
        const trimmed = line.trim();
        if (!trimmed) {
          return;
        }
        let msg: { type?: string; payload?: PopupData; config?: WidgetConfig; pos?: WidgetPos; error?: string } | undefined;
        try {
          msg = JSON.parse(trimmed);
        } catch {
          return;
        }
        if (!msg || typeof msg !== "object") {
          return;
        }
        switch (msg.type) {
          case "ready": {
            this.ready = true;
            clearTimeout(timer);
            this.post({
              type: "init",
              payload: this.deps.getPayload(),
              config: this.readConfig(),
              pos: this.readPos(),
            });
            for (const m of this.queued) {
              this.write(m);
            }
            this.queued = [];
            resolve(true);
            break;
          }
          case "error": {
            // 宿主上报失败（如 WebView2 初始化超时）：快速回退
            clearTimeout(timer);
            this.stop();
            resolve(false);
            break;
          }
          case "refresh":
            this.deps.onRefresh();
            break;
          case "saveConfig":
            if (msg.config) {
              void this.context.globalState.update(WIDGET_CONFIG_KEY, msg.config);
            }
            break;
          case "savePos":
            if (msg.pos) {
              void this.context.globalState.update(WIDGET_POS_KEY, msg.pos);
            }
            break;
          case "hide":
            this.stop();
            break;
        }
      });

      child.on("error", () => {
        clearTimeout(timer);
        this.stop();
        resolve(false);
      });
      child.on("exit", () => {
        clearTimeout(timer);
        this.proc = undefined;
        this.stdin = undefined;
        this.ready = false;
      });
    });
  }

  pushPayload(payload: PopupData): void {
    this.post({ type: "payload", payload });
  }

  stop(): void {
    const child = this.proc;
    if (!child) {
      return;
    }
    this.ready = false;
    this.queued = [];
    try {
      this.stdin?.write('{"type":"quit"}\n');
    } catch {
      // ignore
    }
    const killTimer = setTimeout(() => {
      try {
        child.kill();
      } catch {
        // ignore
      }
    }, 800);
    child.on("exit", () => clearTimeout(killTimer));
    this.proc = undefined;
  }

  private post(msg: unknown): void {
    if (!this.proc) {
      return;
    }
    if (!this.ready) {
      this.queued.push(msg);
      return;
    }
    this.write(msg);
  }

  private write(msg: unknown): void {
    if (!this.stdin) {
      return;
    }
    try {
      this.stdin.write(JSON.stringify(msg) + "\n");
    } catch {
      // ignore
    }
  }

  private readConfig(): WidgetConfig {
    const stored = this.context.globalState.get<Partial<WidgetConfig>>(WIDGET_CONFIG_KEY);
    return {
      scale: 1.0,
      sound: true,
      vol: 0.9,
      soundSet: "duck",
      peakMode: "default",
      bubbleOn: true,
      ...(stored ?? {}),
    };
  }

  private readPos(): WidgetPos | undefined {
    return this.context.globalState.get<WidgetPos>(WIDGET_POS_KEY);
  }
}