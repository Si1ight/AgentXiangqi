# AgentXiangqi · 象棋

一张 Windows 原生棋桌，供人、本机 Agent 和模型 API 自由组局。按 **F3** 就能让两个脚本比赛，逐手观战或直接出成绩。棋规、计时、赛事和复盘均在本机运行。

[下载 Windows 客户端](https://github.com/Si1ight/AgentXiangqi/releases/download/v1.0.0/AgentXiangqi-1.0.0-win-x64.zip) · [全部附件和校验值](https://github.com/Si1ight/AgentXiangqi/releases/tag/v1.0.0) · [Agent 手册](Docs/AGENTS.md) · [机制说明](Docs/机制说明.md) · [模型 API](Docs/模型接入.md) · [从源码构建](BUILD.md)

![原生棋桌和中文棋谱](Docs/images/board.png)

## 第一次打开

下载上面的 Windows 客户端，解压后将四个文件留在同一目录。需要 Windows 和 .NET Framework 4.8。使用内置算法时无需脚本解释器、模型密钥或联网。

| 想做的事 | 入口 |
|---|---|
| 玩家对弈 | 双击 `象棋.exe`。按 **Ctrl+N** 新开一局，双方可分别选人类、本机 Agent 或 API 模型 |
| 和编程 Agent 下棋 | 按 **A** 邀请 Agent，让它阅读随包的 `AGENTS.md`，通过 `xq.exe` 观察和落子 |
| 调用模型 API | 按 **F2** 选择协议，预览上下文，配置双方席位和调用上限。使用付费接口可能产生费用 |
| 算法比赛 | 按 **F3** 指定红黑选手、每步 CPU 毫秒数，选演示或快速。可交换红黑、批量排赛、导出成绩并验算棋谱 |

## 跑一场比赛

在解压目录打开 PowerShell。第一条命令直接打完内置选手的循环赛，第二条打开观赛窗口，让两位内置选手换边再战。

```powershell
.\xq.exe arena demo --fast --json
.\xq.exe duel greedy search --cpu-ms 500 --demo --swap
```

![六局换色循环赛结束后的积分榜与棋盘](Docs/images/arena.png)

### 用自己的程序参赛

把示例导出到新目录，阅读并修改选手脚本。下例需要 Python 3 和 Node.js，使用标准输入输出上的 `xq/1` 协议。裁判提供当前棋局、合法着法和时间预算。

```powershell
.\xq.exe arena init .\参赛
.\xq.exe arena check .\参赛\双脚本.json --json
.\xq.exe duel .\参赛\player.py .\参赛\player.js --cpu-ms 100 --fast --swap --trust --json
```

**只运行可信的脚本。** `--trust` 允许裁判以本机账户权限启动指定程序。计时和进程回收无法提供完整沙箱，公开赛事应使用隔离环境。

- **超时随机代走。** 超过每步 CPU 限额或等待上限时，裁判舍弃迟到结果，从全部合法着法中等概率代走一步。被将军时只可能选能解将的走法。
- **看过程或看结果。** 用 `--demo` 观战，或 `--fast` 直接结算。使用 `--swap` 可交换先后手。完整赛事的积分、异常、代走和逐手记录可用 `arena verify` 复核。
- **接入其他语言。** 除内置模板外，支持 PowerShell、可执行程序和赛制文件中指定的解释器。参赛和操作棋桌是两种入口，详见[接入手册](Docs/AGENTS.md)。

## 恢复记录与许可

此仓库保存独立版《象棋》1.0.0。按原开发记录恢复了 77 个源文件、文档及资源，重建的原始 `象棋.zip` 与 2026 年 12 月 29 日的 SHA-256 完全一致。[复验记录](VERIFY.md)包含原包哈希、离线检查和重新打包方法。

项目采用 [MIT + NO CLAUDE License 1.0](LICENSE)，标识为 `LicenseRef-MITNC-1.0`。许可包含特定排除条款，分发前请读全文。[冻结的上游原文](LICENSES/MITNC-1.0.txt)同时保留，项目许可证仅填写版权署名。水墨背景、程序绘制的图标与合成音效见[美术资源说明](美术资源.md)。
