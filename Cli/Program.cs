using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace Xiangqi;

static partial class Cli
{
    static Room room;
    static Args options;
    const string Help=@"象棋  /  xq 1.0     本机命令行
  xq duel A.py B.js --cpu-ms 100 --demo --trust  两个可信脚本开窗演示
  xq duel A.py B.js --cpu-ms 100 --fast --trust --json  直接出结果
  xq arena                          算法赛命令与脚本约定（只读帮助）
  xq arena demo --open              三个内置算法双循环赛，打开现场观战
  xq arena init 参赛                 导出赛制与 Python、JavaScript 参赛模板
  xq arena run 参赛\赛制.json         按配置自动裁判，外部脚本需核实后加 --trust
  xq drive 赛制.json --player 名字 --side black --once   用一个算法代行受邀的 Agent 席位
  xq position [着法...] --fen FEN   无状态分析，适合编程试走，省去 --fen 用开局
  xq open                            打开桌面棋盘，保留现有对局
  xq see                             看局面、版本、合法着法、吃子和将军
  xq wait --name Codex               等到轮到 Agent、收到消息或对局结束
  xq play h7e7 --at 版本 --wait      走棋并等用户回棋，也可用 炮8平5
  xq try h7e7 b0c2                   在内存试走一条变化，不修改实战
  xq moves [h7] [--captures] [--checks]  合法着法和中文记谱
  xq scan                            查受威胁棋子、一步胜负与可回吃着法
  xq image [棋盘.png] [--from h7]    生成带坐标的 PNG，可标记合法落点
  xq history [--last 10]             查看棋谱和消息
  xq say ""轮到你啦""                  在棋桌留言
  xq draw offer|accept|decline       提和、同意或拒绝
  xq resign --at 版本                认输
  xq new --agent black --open        新局，可选 red / black / none / both
  xq new --red human --black api1    指定 human、agent、api1 至 api6，默认暂停模型
  xq seats --black api1 --at 版本    保留棋局换人，模型需要重新启用
  xq context --json                  查看提供给模型的棋局上下文，不发请求
  xq api list                        查看模型槽位（隐藏密钥），更多用法见 xq api
  xq api pause --at 版本             暂停模型，丢弃未完成的回复
  xq host --allow-api [--once]       前台托管模型，默认最多 300 秒，可设 --timeout
  xq load 棋谱.json --open           新局导入象棋棋谱
  xq save 棋谱.json                  导出棋谱，支持 .txt
  xq undo 1 --at 版本                撤回指定半回合数
  xq fen                             当前 FEN
常用选项
  --json  机器可读输出    --compact  精简输出    --ascii  纯 ASCII JSON
  --room main  独立房间    --side red|black  双 Agent 各自指定执子方
  --timeout 60  等待秒数，默认 60，0 一直等     --after 版本  等任意变化
  --png  附带棋盘图片路径    --flip  图片黑方在下    --say ""...""  随棋留言
  --scan  附加短线检查    --ply N  回看第 N 步后的局面（see / image）
  --at 版本  局面变动时拒绝写入    --fen ""...""  指定新局起始位置
红方在下，左下 a0、右上 i9。红大写，黑小写。+ 将军，x 吃子。
超时返回 ev=timeout，可安全续等。先读 at 再落子。";
    [STAThread] public static int Main(string[] args)
    {
        Console.OutputEncoding=new UTF8Encoding(false);
        ascii=args.Contains("--ascii");
        asJson=ascii||args.Contains("--json")||args.Contains("-j");
        try
        {
            options=new Args(args);
            asJson=options.Has("json")||options.Has("ascii"); ascii=options.Has("ascii");
            Run();
            return 0;
        }
        catch(Exception e)
        {
            var err=e as GameError;
            string code=err?.Code??"io_error";
            if (asJson) Emit(new {ok=false,error=code,message=e.Message});
            else Console.Error.WriteLine(code+"  "+e.Message);
            return err==null?1:code=="stale"?3:2;
        }
    }
    static void Open()
    {
        string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"象棋.exe");
        if (!File.Exists(exe)) throw new GameError("no_client","请将象棋.exe 与 xq.exe 放在同一文件夹内。");
        // Shell launches the GUI with its own handles. Inheriting the agent's stdout
        // would hold the JSON pipe open until the desktop client closes.
        using var client=Process.Start(new ProcessStartInfo(exe,"--room "+room.Name) {
            UseShellExecute=true,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory
        });
    }

    static void Run()
    {
        var a=options; string token=a["at"];
        const string visual="png flip scan";
        if(a.verb=="help"&&a.words.Count==0&&a.Has("help")&&a.FirstWord=="arena")
        {
            if(asJson)Emit(new{ok=true,protocol=Contest.Protocol,help=ArenaHelp});else Console.WriteLine(ArenaHelp);return;
        }
        if(a.verb=="help") { if(asJson) Emit(new{ok=true,help=Help}); else Console.WriteLine(Help); return; }
        if(a.verb=="arena"){Arena();return;}
        if(a.verb=="duel"){Duel();return;}
        if(a.verb=="bot"){ServeBot();return;}
        if(a.verb=="position"){Position();return;}
        if(a.verb=="drive"){Drive();return;}
        if(a.verb=="api"&&a.words.FirstOrDefault()!="pause"){ApiConfig();return;}
        room=new Room(a["room"]);
        Match g;
        string actor=null;
        int timeout=a.Number("timeout",60,0,86400);
        switch(a.verb)
        {
            case "api":
                a.Check("at",1,1);
                NeedAt(token);
                g=room.Change(token,m=>m.PauseModels());
                Show(g,"api_paused");break;
            case "host": Host();break;
            case "seats":
                a.Check("red black at");
                NeedAt(token);
                if(!a.Has("red")&&!a.Has("black"))throw new GameError("arguments","至少指定 --red 或 --black。");
                g=room.Change(token,m=>m.Switch(a["red"]??m.Role("red"),a["black"]??m.Role("black")));
                Show(g,"seats");break;
            case "context":
                a.Check("share-chat no-scan at");
                g=room.Read();g.Require(token);
                var question=ModelQuestion.Create(g,a["side"]??g.ApiTurn??g.Position.Side,
                    new Profile{ShareChat=a.Has("share-chat"),Scan=!a.Has("no-scan")});
                if(asJson)Emit(new{ok=true,at=g.Token,system=question.SystemText,context=question.State});else Console.WriteLine(question.Preview());
                break;
            case "open":
                a.Check(visual); g=room.Read(); Open(); Show(g,"open"); break;
            case "new": case "load":
                if (a.verb=="new")
                {
                    a.Check(visual+" at force open agent name fen red black");
                    if(a.Has("red")||a.Has("black"))
                    {
                        if(a.Has("agent"))throw new GameError("arguments","指定 --red 或 --black 时请省略 --agent。");
                        g=Match.WithSeats(a["red"]??"human",a["black"]??"human",a["fen"],a["name"]);
                    }
                    else g=Match.Create(a["agent"]??"black",a["name"],a["fen"]);
                }
                else
                {
                    a.Check(visual+" at force open",1,1);
                    g=Match.Replay(Room.Parse(a.words[0]));
                }
                g=room.Replace(g,token,a.Has("force"));
                if (a.Has("open")) Open();
                Show(g,a.verb); break;
            case "see": case "moves": case "image": case "scan":
                if(a.verb=="moves") a.Check("captures checks",0,1);
                else if (a.verb=="image") a.Check("flip from ply",0,1);
                else a.Check(visual+" ply");
                g=room.Read();
                if (a.Has("ply"))
                {
                    string original=g.Token;
                    int count=a.Number("ply",0,0,g.moves.Count);
                    if (count<g.moves.Count) g.Undo(g.moves.Count-count);
                    // Review uses the live version as a return address only.
                    Show(g,"review",trialAt:original);
                }
                else Show(g,a.verb);
                break;
            case "fen":
                a.Check(); g=room.Read();
                if(asJson) Emit(new{ok=true,at=g.Token,fen=g.Fen}); else Console.WriteLine(g.Fen);
                break;
            case "wait": case "join":
                a.Check(visual+(a.verb=="wait"?" name after timeout":" name"));
                if (a.Has("name"))
                    g=room.Change(null,m=>m.Rename(m.Actor(a["side"]),a["name"]));
                else g=room.Read();
                if(a.verb=="join") { Show(g,"join"); return; }
                if(!a.Has("after")) actor=g.Actor(a["side"]);
                g=room.Wait(g,actor,a["after"],timeout,out string ev);
                Show(g,ev); break;
            case "play":
                a.Check(visual+" at say wait timeout",1,2);
                if (a.Has("timeout") && !a.Has("wait")) throw new GameError("arguments","--timeout 需与 --wait 一起使用。");
                Ply ply=null;
                string previous=null;
                g=room.Change(token,m=>{
                    previous=m.Token;
                    actor=m.Actor(a["side"]);
                    ply=m.Play(string.Concat(a.words),actor,a["say"]);
                });
                string evt="played";
                if (a.Has("wait")) g=room.Wait(g,actor,null,timeout,out evt);
                Show(g,evt,previous,ply); break;
            case "try":
                a.Check(visual+" at",1,50);
                g=room.Read(); g.Require(token);
                string at=g.Token;
                foreach (string move in a.words) g.Play(move,g.Position.Side);
                Show(g,"preview",trialAt:at); break;
            case "say": case "draw": case "undo": case "resign":
                int n=a.verb=="resign"?0:1;
                a.Check("at",n,n);
                if (token==null && (a.verb=="undo"||a.verb=="resign"))
                    throw new GameError("need_version","此操作需要 --at 当前版本，请先 xq see。");
                g=room.Change(token,m=>{
                    actor=m.Actor(a["side"]);
                    switch(a.verb)
                    {
                        case "say": m.Say(actor,a.words[0]); break;
                        case "draw": m.Draw(actor,a.words[0]); break;
                        case "resign": m.Resign(actor); break;
                        case "undo":
                            if(!int.TryParse(a.words[0],out int count)) throw new GameError("bad_count","请输入悔棋步数。");
                            m.Undo(count); break;
                    }
                });
                Show(g,a.verb); break;
            case "history":
                a.Check("last");
                g=room.Read();
                var list=g.moves.Skip(Math.Max(0,g.moves.Count-a.Number("last",g.moves.Count,1,10000))).ToList();
                if(asJson) Emit(new{ok=true,at=g.Token,start=g.start,ply=g.moves.Count,moves=list,chat=g.chat,result=g.result,reason=g.reason});
                else
                {
                    int i=g.moves.Count-list.Count;
                    foreach (var m in list) Console.WriteLine($"{++i,3}  {m.side,-5}  {Summary(m)}  {m.say}");
                    foreach (var msg in g.chat) Console.WriteLine($"msg @{msg.ply} {msg.from}  {msg.text}");
                    Console.WriteLine(g.ResultText()+"  "+Match.ReasonCn(g.reason)+"  at="+g.Token);
                }
                break;
            case "save":
                a.Check("force",1,1);
                string path=Path.GetFullPath(a.words[0]);
                string ext=Path.GetExtension(path).ToLowerInvariant();
                if (ext!=".json" && ext!=".txt") throw new GameError("bad_path","请使用 .json 或 .txt 后缀。");
                if (File.Exists(path) && !a.Has("force")) throw new GameError("exists","文件已存在，请换一个文件名。");
                if (path.StartsWith(Room.Base+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new GameError("bad_path","请导出到对局数据文件夹以外的位置。");
                g=room.Read();
                File.WriteAllText(path,ext==".txt"?g.Score():Room.Json.Serialize(g.Record()),Room.Utf8);
                if(asJson) Emit(new{ok=true,at=g.Token,path}); else Console.WriteLine(path);
                break;
            default: throw new GameError("unknown_command","未知命令。输入 xq help 查看用法。");
        }
    }
}
