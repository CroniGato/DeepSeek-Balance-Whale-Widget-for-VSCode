import * as vscode from "vscode";

interface UsageState {
  lastBalance: number;
  date: string;
  todayUsage: number;
}

const STATE_KEY = "deepseekWhale.usage";

function today(): string {
  return new Date().toISOString().slice(0, 10);
}

export class UsageTracker {
  private state: UsageState;

  constructor(private context: vscode.ExtensionContext) {
    const stored = this.context.globalState.get<UsageState>(STATE_KEY);
    this.state = stored ?? { lastBalance: -1, date: today(), todayUsage: 0 };
    if (this.state.date !== today()) {
      this.state = { lastBalance: -1, date: today(), todayUsage: 0 };
    }
  }

  observe(totalBalance: number): void {
    const currentDate = today();
    if (this.state.date !== currentDate) {
      this.state = { lastBalance: totalBalance, date: currentDate, todayUsage: 0 };
    } else {
      const last = this.state.lastBalance;
      if (last > 0 && totalBalance >= 0 && totalBalance < last) {
        this.state.todayUsage += last - totalBalance;
      }
      this.state.lastBalance = totalBalance;
    }
    void this.context.globalState.update(STATE_KEY, this.state);
  }

  getTodayUsage(): number {
    if (this.state.date !== today()) {
      return 0;
    }
    return this.state.todayUsage;
  }
}