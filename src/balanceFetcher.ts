export interface BalanceInfo {
  currency: string;
  totalBalance: number;
  grantedBalance: number;
  toppedUpBalance: number;
}

export interface BalanceResult {
  ok: boolean;
  balance?: BalanceInfo;
  error?: string;
}

const BALANCE_URL = "https://api.deepseek.com/user/balance";

export async function fetchBalance(apiKey: string): Promise<BalanceResult> {
  const attempts = [0, 1000, 3000];
  let lastError = "unknown error";

  for (const delay of attempts) {
    if (delay > 0) {
      await new Promise((r) => setTimeout(r, delay));
    }
    try {
      const controller = new AbortController();
      const timer = setTimeout(() => controller.abort(), 15000);
      const res = await fetch(BALANCE_URL, {
        method: "GET",
        headers: {
          Authorization: `Bearer ${apiKey}`,
          Accept: "application/json",
        },
        signal: controller.signal,
      });
      clearTimeout(timer);

      if (res.status === 401) {
        return { ok: false, error: "API Key 无效（401）" };
      }
      if (!res.ok) {
        lastError = `HTTP ${res.status}`;
        continue;
      }

      const data = (await res.json()) as {
        is_available?: boolean;
        balance_infos?: Array<{
          currency?: string;
          total_balance?: string | number;
          granted_balance?: string | number;
          topped_up_balance?: string | number;
        }>;
      };

      const info = data.balance_infos?.[0];
      if (info) {
        return {
          ok: true,
          balance: {
            currency: info.currency ?? "CNY",
            totalBalance: Number(info.total_balance ?? 0),
            grantedBalance: Number(info.granted_balance ?? 0),
            toppedUpBalance: Number(info.topped_up_balance ?? 0),
          },
        };
      }
      lastError = "响应中无余额数据";
    } catch (e) {
      lastError = e instanceof Error ? e.message : String(e);
    }
  }

  return { ok: false, error: lastError };
}

export interface PeakState {
  peak: boolean;
  timezone: string;
}

export function getPeakState(): PeakState {
  const now = new Date();
  const parts = new Intl.DateTimeFormat("en-US", {
    timeZone: "Asia/Shanghai",
    hour: "numeric",
    minute: "numeric",
    hourCycle: "h23",
  }).formatToParts(now);
  const hour = Number(parts.find((p) => p.type === "hour")?.value ?? 0);
  const minute = Number(parts.find((p) => p.type === "minute")?.value ?? 0);
  const minutes = hour * 60 + minute;
  const peak = (minutes >= 540 && minutes < 720) || (minutes >= 840 && minutes < 1080);
  return { peak, timezone: "Asia/Shanghai" };
}

export function formatMoney(value: number, currency: string): string {
  const symbol = currency === "CNY" ? "¥" : `${currency} `;
  const digits = currency === "CNY" ? 2 : 2;
  return `${symbol}${value.toFixed(digits)}`;
}