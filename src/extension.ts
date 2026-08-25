import * as vscode from "vscode";
import { fetchBalance, formatMoney, getPeakState, type BalanceInfo } from "./balanceFetcher";
import { maskKey, resolveApiKey, type KeySource } from "./keyResolver";
import { UsageTracker } from "./usageTracker";
import { OverlayHost } from "./overlayHost";

export interface PopupData {
  ok: boolean;
  balance?: BalanceInfo;
  todayUsage: number;
  peak: boolean;
  error?: string;
  keySource: KeySource;
  keyMasked?: string;
}

let statusBar: vscode.StatusBarItem;
let usage: UsageTracker;
let timer: NodeJS.Timeout | undefined;
let overlay: OverlayHost | undefined;
let lastPayload: PopupData | undefined;

export function activate(context: vscode.ExtensionContext): void {
  usage = new UsageTracker(context);

  const deps = {
    getPayload: () => lastPayload,
    onRefresh: () => void refresh(context),
  };
  overlay = new OverlayHost(context, deps);

  statusBar = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Right, 100);
  statusBar.text = "🐋 …";
  statusBar.command = "deepseekWhale.show";
  statusBar.tooltip = "小鲸鱼：显示/隐藏鲸鱼娘挂件";
  statusBar.show();
  context.subscriptions.push(statusBar);

  context.subscriptions.push(
    vscode.commands.registerCommand("deepseekWhale.show", () => {
      void toggleWidget(context);
    }),
    vscode.commands.registerCommand("deepseekWhale.refresh", () => {
      void refresh(context);
    }),
    vscode.commands.registerCommand("deepseekWhale.setKey", async () => {
      const key = await vscode.window.showInputBox({
        prompt: "输入 DeepSeek API Key（一般无需设置，会自动读取 Cline 的 Key）",
        password: true,
        ignoreFocusOut: true,
      });
      if (key !== undefined && key.trim().length > 0) {
        await context.secrets.store("deepseekWhale.apiKey", key.trim());
        void vscode.window.showInformationMessage("🐋 API Key 已保存");
        void refresh(context);
      }
    }),
    vscode.commands.registerCommand("deepseekWhale.clearKey", async () => {
      await context.secrets.delete("deepseekWhale.apiKey");
      void vscode.window.showInformationMessage("🐋 手动 Key 已清除（仍会自动读取 Cline 的 Key）");
      void refresh(context);
    })
  );

  const refreshInterval = vscode.workspace.getConfiguration("deepseekWhale").get<number>("refreshIntervalSeconds", 60);
  schedule(refreshInterval, context);

  context.subscriptions.push(
    vscode.workspace.onDidChangeConfiguration((e) => {
      if (e.affectsConfiguration("deepseekWhale.refreshIntervalSeconds")) {
        const seconds = vscode.workspace.getConfiguration("deepseekWhale").get<number>("refreshIntervalSeconds", 60);
        schedule(seconds, context);
      }
    })
  );

  void refresh(context);
}

function schedule(seconds: number, context: vscode.ExtensionContext): void {
  if (timer) {
    clearInterval(timer);
  }
  timer = setInterval(() => void refresh(context), Math.max(10, seconds) * 1000);
}

async function collectPayload(context: vscode.ExtensionContext): Promise<PopupData> {
  const { key, source } = await resolveApiKey(context);
  const peak = getPeakState().peak;

  if (!key) {
    return {
      ok: false,
      todayUsage: 0,
      peak,
      keySource: source,
      error: "未找到 API Key（已检查 Cline ~/.cline/data/secrets.json）",
    };
  }

  const result = await fetchBalance(key);
  const payload: PopupData = {
    ok: result.ok,
    balance: result.balance,
    todayUsage: result.ok && result.balance ? usage.getTodayUsage() : 0,
    peak,
    error: result.error,
    keySource: source,
    keyMasked: maskKey(key),
  };

  if (result.ok && result.balance) {
    usage.observe(result.balance.totalBalance);
    payload.todayUsage = usage.getTodayUsage();
  }
  return payload;
}

function updateStatusBar(p: PopupData): void {
  if (p.ok && p.balance) {
    statusBar.text = `🐋 ${formatMoney(p.balance.totalBalance, p.balance.currency)}`;
    statusBar.color = undefined;
    const lowThreshold = vscode.workspace.getConfiguration("deepseekWhale").get<number>("lowBalanceWarning", 5);
    if (lowThreshold > 0 && p.balance.totalBalance < lowThreshold) {
      statusBar.color = new vscode.ThemeColor("statusBarItem.warningForeground");
    }
    statusBar.tooltip = buildTooltip(p);
  } else {
    statusBar.text = "🐋 余额获取失败";
    statusBar.color = new vscode.ThemeColor("statusBarItem.errorForeground");
    statusBar.tooltip = `小鲸鱼：${p.error ?? "未知错误"}\n点击查看详情`;
  }
}

async function refresh(context: vscode.ExtensionContext): Promise<void> {
  lastPayload = await collectPayload(context);
  updateStatusBar(lastPayload);
  overlay?.pushPayload(lastPayload);
}

async function toggleWidget(context: vscode.ExtensionContext): Promise<void> {
  if (overlay?.running) {
    overlay.stop();
    return;
  }
  const ok = await overlay!.start();
  if (!ok) {
    void vscode.window.showWarningMessage("小鲸鱼悬浮窗启动失败");
  }
}

function buildTooltip(p: PopupData): string {
  const b = p.balance;
  if (!b) {
    return "小鲸鱼：无余额数据";
  }
  const lines = [
    `总余额：${formatMoney(b.totalBalance, b.currency)}`,
    `充值：${formatMoney(b.toppedUpBalance, b.currency)} · 赠金：${formatMoney(b.grantedBalance, b.currency)}`,
    `今日已用：${formatMoney(p.todayUsage, b.currency)}`,
    `时段：${p.peak ? "⛰️ 高峰（价格较高）" : "🌙 空闲"}`,
    `Key 来源：${p.keySource === "cline" ? "Cline（自动读取）" : p.keySource}${p.keyMasked ? ` ${p.keyMasked}` : ""}`,
  ];
  return lines.join("\n");
}

export function deactivate(): void {
  if (timer) {
    clearInterval(timer);
  }
  overlay?.stop();
}