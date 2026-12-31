# 象棋源码

《象棋》独立版的发布根目录只有两个程序及两份指南。直接运行 `.\build.ps1 -Deep -ScriptTests` 可执行完整检查。附加脚本检查要求本机 Python 3 和 Node.js 位于 PATH。可用 `-Python 路径` 指定主测试解释器。`duel` 仍依赖 PATH 中的 python.exe 和 node.exe。测试仅运行源码自带的参赛程序，使用独立的临时目录。若本机解释器允许运行本地 PowerShell 脚本，还可以用 `python .\Tests\MatchChecks.py .\dist\xq.exe --powershell` 验证 `.ps1` 对 Python 选手的比赛。

- [Agent 手册](Docs/AGENTS.md)和[机制说明](Docs/机制说明.md)是游戏附带的文档。
- `Client/Arena*.cs` 是原生比赛窗口。`Core/Contest.cs` 编排赛程，`Core/Tournament.cs` 管理逐局提交与续赛。`Core/Verification.cs` 复核成绩。
- `Core/ScriptAgent.cs` 负责 xq/1 进程与有限长度的 JSON 回复。`Core/TurnClock.cs` 统计 Windows 作业对象或搜索线程的 CPU。`Match.Substitute` 在超限时进行无偏随机抽取。
- `Examples` 中的四个示例作为资源编入程序。`xq arena init` 会将它们导出到新目录。`Tests/MatchChecks.py` 和 `Tests/Fixtures` 为进程级检查，`Tests/ArenaUi.cs` 驱动同一套窗口控件。
- 实际参赛环境只适用于可信程序。外部投稿请在隔离环境中审查和运行。

Windows 原生 WPF 客户端和本机命令行。两个程序直接编译同一套 C# 规则，运行时只要求 .NET Framework 4.8 和系统字体。

## 构建

已在 Windows、.NET SDK 10.0.301 和 .NET Framework 4.8 开发者包上验证。使用 SDK 风格项目，NuGet 源已清空，无第三方包。进入这个目录，在 PowerShell 中运行下列命令。

```powershell
.\build.ps1
.\build.ps1 -Deep
```

任选一条即可。两者都构建客户端、CLI、测试，并在临时房间执行跨进程测试。加 `-Deep` 会多做一次开局五层枚举。通过后可在 `dist` 看到发行文件。若本机不支持运行脚本，也可分别使用 `dotnet build Client -c Release` 和 `dotnet build Cli -c Release`，将两个项目 `bin\Release\net48` 中的 EXE 放入同一目录。

## 目录

- `Core/Rules.cs` 负责 FEN、坐标、中文记谱、合法着法和将军判定。红方大写，a0 在红方左下。
- `Core/Match.cs` 管理棋局、玩家身份、胜负、悔棋、聊天、棋谱重放。`Core/Tactics.cs` 穷举短线，标出直接终局和回吃。
- `Core/Controllers.cs` 管理玩家、命令行 Agent 和 API 席位。`Core/Profiles.cs` 用 Windows DPAPI 管理六份接口设置。`Core/ModelQuestion.cs` 构造上下文并校验单步答复。`Core/ModelApi.cs` 实现三种 HTTP 协议，`Core/ModelHost.cs` 负责单房间托管、调用上限和迟到回复作废。
- `Core/Room.cs` 通过独占写锁、临时文件和原子替换实现同一账户多进程同步。等待者不占写锁。版本由游戏 ID 和递增修订号组成。
- `Core/BoardArt.cs`、`Ink.cs`、`Seal.cs` 为两端共用的原生绘制代码。棋子、棋线、木纹、印章、图标、交互提示均由代码绘制。
- `Client` 包含窗口、棋盘输入与走棋动画、对局栏、对话框、导入导出。
- `Cli` 包含参数、输出和命令分派。无参数等价于 `see`。
- `Tests` 验证开局枚举、残局、随机走棋、记谱、规则、共享状态与实际 CLI 并发。
- `Art` 保存嵌入客户端的资源，来源和制作提示见 [美术资源说明](美术资源.md)。`Maker` 可重新合成木制棋子音效与印章图标。素材已经包含，无需在常规构建时重新生成。
- `Docs` 包含 [用户说明](Docs/使用说明.md)、[模型接入](Docs/模型接入.md) 和 [Agent 手册](Docs/AGENTS.md)。

## 验证基准

初始局面每增加一层走法，叶节点分别为 44、1,920、79,666、3,290,240、133,312,995。测试还会让八个 CLI 进程携同一版本同时落子，要求恰好一次成功。集成测试会设置独立的 `XQ_HOME` 临时目录，并在回环地址启动模拟接口。不访问用户的棋局、个人接口或公网模型。界面测试直接驱动原生 WPF 控件和异步回棋流程。

常规构建后可以单独验证接口与界面。

```powershell
.\Tests\bin\Release\net48\Checks.exe --models --cli .\dist\xq.exe
.\Tests\bin\Release\net48\Checks.exe --window
```

## 导出界面预览

仅将 Client 编译为带 `PREVIEW` 常量的测试版本时支持离屏预览，不影响正常发行程序。示例中的对局通过同一套棋规生成，未向实战写入。可将下方命令中的 `sample` 替换为 `long`、`sample,review`、`agent`、`new`、`help`、`profiles,manage`、`profiles,profile`、`profiles,sample,context` 或 `profiles,sample,vsapi`。接口示例只使用独立的模拟配置。

```powershell
dotnet build Client -c Release -p:DefineConstants=PREVIEW
& '.\Client\bin\Release\net48\象棋.exe' --render '.\preview.png' 1590 930 sample
```

正式发布前再次运行常规构建。游戏的休闲判例与兼容范围见 [用户说明](Docs/使用说明.md)。
