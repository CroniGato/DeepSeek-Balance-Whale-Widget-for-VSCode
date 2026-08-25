# DeepSeek-Balance-Whale-Widget-for-VSCode

一只住在 VS Code 里的 DeepSeek 小鲸鱼娘，帮你盯着账户余额。本项目是 [DeepSeek-Balance-Whale-Widget](https://github.com/MeteorNOX/DeepSeek-Balance-Whale-Widget) 的 VS Code 移植版。

## 与 DeepSeek-Balance-Whale-Widget 的关系

[DeepSeek-Balance-Whale-Widget](https://github.com/MeteorNOX/DeepSeek-Balance-Whale-Widget) 是运行在 DSH（DeepSeek Harness）Web 界面右下角的常驻余额挂件（标准 DSH 插件）。本项目是它的 **VS Code 移植版**，关系如下：

- **沿用**：小鲸鱼娘形象（`DSniang1.png` / `DSniang02.png` / `rua.gif`）、按压音效（`Ya1/Ya2/D1/D2`）、随机台词，以及「峰谷定价」文案（含「梁文峰 / 梁文谷」「!?强强?!」模式）。
- **峰谷时段一致**：工作日 9:00–12:00 与 14:00–18:00（北京时间）为高峰时段，其余为空闲时段。
- **平台差异**：原项目是 Web 插件，挂在 DSH 网页右下角，通过页面会话令牌查询用量；本项目是 VS Code 扩展，形态为「状态栏 + Windows 独立透明悬浮窗」，通过 DeepSeek 官方 `user/balance` 接口查余额，并自动复用 Cline 的 API Key（零重复配置）。
- **独立实现**：二者均非 DeepSeek 官方产品；本项目仅借用其创意与素材，代码为独立移植，无代码从属关系。

## 特性

- 🐋 状态栏常驻显示余额（`🐋 ¥2.87`），60 秒自动刷新
- 🖼️ **编辑器内分栏挂件**（默认，PetCode 式 webview）：点击状态栏 → 编辑区右侧弹出小鲸鱼，可拖拽、自动吸附右下角；不依赖系统 WebView2 运行时
- 🪟 **独立透明悬浮窗**（可选，仅 Windows）：设置 `deepseekWhale.useFloatingOverlay: true` 后，点击状态栏 → 无边框透明置顶小鲸鱼悬浮在 VS Code 之上（独立进程 + WebView2，需系统 WebView2 运行时正常）；WebView2 不可用时自动回退为编辑区 tab
- 💬 点击鲸鱼 → 余额气泡（总余额/今日已用/高峰时段），带按压音效与随机台词，菜单可调大小/音效/音量/峰谷文案，可一键刷新或隐藏
- 📊 今日已用（余额差值记账，跨天自动归零）
- 🔑 **零重复配置**：自动读取 Cline 的 `~/.cline/data/secrets.json` 中的 `deepSeekApiKey`
  - 兜底顺序：Cline Key → 环境变量 `DEEPSEEK_API_KEY` → 手动设置（`小鲸鱼：设置 API Key`）
- ⚠️ 余额低于阈值状态栏变黄；API Key 无效变红

## 安装

1. 命令行执行 `vsce package` 生成 `deepseek-balance-whale-widget-for-vscode-0.1.0.vsix`
2. VS Code 扩展面板 → `...` → 从 VSIX 安装
3. 重启 VS Code，右下角状态栏出现 `🐋`

## 使用

- 点击状态栏 `🐋` → 编辑区右侧分栏唤出鲸鱼娘挂件；再点一次、关 tab 或点挂件菜单「隐藏挂件」关闭
- 点击鲸鱼娘 → 弹出余额气泡（点击气泡可切随机台词，再点关闭）；按住可拖拽，松手自动吸附边缘；把分栏拖窄鲸鱼就贴在窗口右下角
- 命令面板运行「小鲸鱼：显示/隐藏鲸鱼娘挂件」「小鲸鱼：刷新余额」「小鲸鱼：设置 API Key」

## 配置（settings.json）

| 键 | 默认 | 说明 |
|---|---|---|
| `deepseekWhale.refreshIntervalSeconds` | 60 | 自动刷新间隔（秒） |
| `deepseekWhale.lowBalanceWarning` | 5 | 低于该余额时状态栏变黄（0 关闭） |
| `deepseekWhale.useFloatingOverlay` | false | 使用独立透明悬浮窗（仅 Windows，需 WebView2 运行时） |

## 开发

```powershell
npm install
npm run compile        # 编译 TS 到 out/
npm run build:overlay  # 编译 media/overlay/whale-overlay.cs → whale-overlay.exe（需 .NET Framework）
```

F5 以 Extension Development Host 调试；`npm run package` 打包（会自动先执行上面的编译）。

## 隐私

- 请求只发往 DeepSeek 官方 `api.deepseek.com/user/balance`
- 读取 Cline 的 Key 仅用于余额查询，不写入、不上传、不记录
- 手动 Key 存于 VS Code SecretStorage