using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Xiangqi;

static partial class Cli
{
    const string ArenaHelp=@"象棋  /  算法赛    xq/1
  xq arena open                            打开算法赛窗口
  xq arena demo --open                     内置算法循环赛，交换红黑
  xq arena init 参赛                       生成可修改的报名表和脚本
  xq arena check 参赛\赛制.json              只查赛制，输出赛程，不执行程序
  xq arena run 参赛\赛制.json --out 比赛一   新比赛使用空目录
  xq arena run 参赛\赛制.json --out 比赛一 --resume   从首个未完成对局继续
  xq arena status 比赛一 --json             棋盘、积分榜、对局进度
  xq arena status 比赛一 --after AT --timeout 30 --json  等待观赛信息变化
  xq arena open 比赛一                      观战、回看已完成的棋谱
  xq arena stop 比赛一                      保留已完赛局，未完一局续赛时重开
  xq arena verify 比赛一                    离线复核每步走法、成绩、校验值与 CSV
  xq arena replay 比赛一 --game 1 --json    读取第 1 局，支持 --ply N
选项  demo / run / check
  --cpu-ms 500   每步 CPU 毫秒     --startup-ms 10000   启动毫秒
  --wall-ms 0      防卡死毫秒，0 自动。每步 CPU 超限或等待超时均由裁判随机代走合法棋。
  --max-ply 240    和棋步限     --cycles 1   循环数     --seed 2026   种子
运行时可加 --demo 打开观赛窗口，--delay 150 放慢演示（毫秒，不计入选手时间）。
--games 2 表示本次最多完成两局后暂停。--json 输出一行结果。--compact 省略逐局明细。
外部选手按当前 Windows 账户运行。核实程序和配置后才能用 --trust，这不是安全沙箱。
协议  双方各自一个进程。stdin / stdout 每行一份 UTF-8 JSON，回复后立即刷新。
  start 回复 {""id"":""原编号"",""ready"":true}
  turn  回复 {""id"":""原编号"",""move"":""h2e2""}   从 legal 中选一步或用 resign
内置程序可单独按这一协议运行  xq bot random | greedy | search
详细格式、赛制、积分、接入示例见《机制说明.md》和 AGENTS.md。";

    static void LaunchArena(string folder,bool synchronize=false)
    {
        string home=AppDomain.CurrentDomain.BaseDirectory;
        string path=Path.Combine(home,"象棋.exe");
        if(!File.Exists(path))throw new GameError("no_client","请将象棋.exe 和 xq.exe 放在同一目录。");
        string args="--arena"+(folder==null?"":" "+ScriptAgent.Quote(Path.GetFullPath(folder)));
        string signal=Guid.NewGuid().ToString("N");
        using var ready=synchronize?new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\Xiangqi.ArenaReady."+signal):null;
        if(synchronize)args+=" --signal "+signal;
        using var client=Process.Start(new ProcessStartInfo(path,args){WorkingDirectory=home,UseShellExecute=true});
        if(ready!=null)
        {
            var timer=Stopwatch.StartNew();
            while(!ready.WaitOne(80)&&timer.ElapsedMilliseconds<20000)
                if(client!=null&&client.HasExited)break;
        }
    }
    static void PrintRank(System.Collections.Generic.List<Standing> rows)
    {
        Console.WriteLine("名次   积分      SB     胜   和   负   代走   违规   选手");
        foreach(var row in rows)Console.WriteLine($"{row.rank,3}  {row.points,6:0.#}  {row.sb,7:0.##}  {row.wins,4} {row.draws,4} {row.losses,4} {row.substitutions,4} {row.faults,4}   {row.name}");
    }
    static void StandingReport(string folder,ScoreBook book,string ev)
    {
        if(asJson)Emit(new{ok=true,ev,state=book.completed==book.total?"finished":"paused",folder,book.title,
            book.total,book.completed,book.standings,games=options.Has("compact")?null:book.games,book.fingerprint});
        else
        {
            Console.WriteLine((ev=="verified"?"验算通过  ":"")+book.title+"  "+book.completed+" / "+book.total+" 局");
            PrintRank(book.standings);
            Console.WriteLine("结果目录  "+folder);
        }
    }
    static Contest ReadContest(string file,Args a,bool run)
    {
        // Parse without launching or examining executables until local execution is approved.
        var c=file==null?Contest.Demo():Contest.Read(file,false);
        c.cpuMs=a.Number("cpu-ms",c.cpuMs,1,600000);
        c.wallMs=a.Number("wall-ms",c.wallMs,0,3600000);
        c.startupMs=a.Number("startup-ms",c.startupMs,100,120000);
        c.maxPly=a.Number("max-ply",c.maxPly,1,2000);
        c.seed=a.Number("seed",c.seed,int.MinValue,int.MaxValue);
        c.cycles=a.Number("cycles",c.cycles,1,100);
        if(run&&c.External&&!a.Has("trust"))
            throw new GameError("trust_required","报名表中有外部程序，请先检查 program、args 和脚本。确认可信后再加 --trust。");
        c.Validate(file==null?Environment.CurrentDirectory:Path.GetDirectoryName(Path.GetFullPath(file)),run);
        return c;
    }
    static bool WatchMode(Args a)
    {
        bool watch=a.Has("open")||a.Has("demo");
        if(a.Has("fast")&&(watch||a.Has("delay")))throw new GameError("arguments","--fast 与 --demo、--open 或 --delay 不可同时使用。");
        return watch;
    }

    static void Duel()
    {
        var a=options;
        a.Check("trust fast demo open out delay cpu-ms wall-ms startup-ms max-ply seed fen red black swap",2,2);
        if(a.Has("room")||a.Has("side"))throw new GameError("arguments","快速比赛不使用普通棋局房间。");
        bool watch=WatchMode(a);
        var c=Contest.Duel(a.words[0],a.words[1],a.Has("swap"));
        if(c.External&&!a.Has("trust"))throw new GameError("trust_required","请先确认参赛脚本可信。它们拥有当前账户权限，核实后加 --trust。");
        if(a.Has("red"))c.players[0].name=a["red"];
        if(a.Has("black"))c.players[1].name=a["black"];
        if(a.Has("fen"))c.openings=new[]{a["fen"]};
        c.cpuMs=a.Number("cpu-ms",c.cpuMs,1,600000);
        c.wallMs=a.Number("wall-ms",0,0,3600000);
        c.maxPly=a.Number("max-ply",c.maxPly,1,2000);
        c.startupMs=a.Number("startup-ms",c.startupMs,100,120000);
        c.seed=a.Number("seed",c.seed,int.MinValue,int.MaxValue);
        c.Validate(Environment.CurrentDirectory);
        string folder=a.Has("out")?Path.GetFullPath(a["out"]):ArenaFiles.DefaultOutput();
        var t=new Tournament(c,folder,a.Has("trust")){DelayMs=a.Number("delay",watch?420:0,0,10000)};
        t.Started=dir=>{
            if(!asJson)Console.WriteLine("赛事目录  "+dir);
            if(watch)LaunchArena(dir,true);
        };
        using var stop=new CancellationTokenSource();
        ConsoleCancelEventHandler handler=(_,e)=>{e.Cancel=true;stop.Cancel();};
        Console.CancelKeyPress+=handler;
        try
        {
            var book=t.Run(false,0,stop.Token);
            var g=book.games.Count==1&&c.single?book.games[0]:null;
            if(asJson)
            {
                Emit(new{ok=true,ev=book.total==book.completed?"finished":"paused",folder,c.cpuMs,wallMs=c.Wall,
                    book.completed,book.total,result=g?.result,reason=g?.reason,
                    winner=g?.result=="red"?g.red:g?.result=="black"?g.black:null,book.standings,book.games});
            }
            else
            {
                foreach(var m in book.games)
                    Console.WriteLine($"{m.red} 对 {m.black}   {m.Decision()} · {Match.ReasonCn(m.reason)}   {m.ply} 步 · 代走 {m.redAuto} / {m.blackAuto}");
                PrintRank(book.standings);
            }
        }
        finally{Console.CancelKeyPress-=handler;}
    }

    static void Arena()
    {
        var a=options;
        if(a.Has("room")||a.Has("side"))throw new GameError("arguments","赛事独立于房间，不使用 --room 或 --side。");
        string action=a.words.FirstOrDefault()??"help";
        string dest=a.words.Count>1?Path.GetFullPath(a.words[1]):null;
        const string settings="cpu-ms wall-ms startup-ms max-ply cycles seed";
        switch(action)
        {
            case "help":
                a.Check("",0,1);
                if(asJson)Emit(new{ok=true,protocol=Contest.Protocol,help=ArenaHelp});else Console.WriteLine(ArenaHelp);
                return;
            case "init":
                a.Check("",2,2);
                var files=Starter.Create(dest);
                if(asJson)Emit(new{ok=true,ev="created",folder=dest,files});else Console.WriteLine("已生成参赛模板  "+dest);
                return;
            case "open":
                a.Check("",1,2);
                if(dest!=null)ArenaFiles.Status(dest);
                LaunchArena(dest);
                if(asJson)Emit(new{ok=true,ev="opened",folder=dest});
                return;
            case "check":
                a.Check(settings,2,2);
                var c=ReadContest(dest,a,false);
                var names=c.players.Select(p=>p.name).ToArray();
                var pairs=new EventInfo{names=names,single=c.single,cycles=c.cycles,openings=c.openings,seed=c.seed}.Schedule();
                if(asJson)Emit(new{ok=true,ev="checked",c.title,c.maxPly,c.cpuMs,wallMs=c.Wall,c.startupMs,c.seed,c.cycles,external=c.External,
                    players=names,total=pairs.Count,started=false,schedule=a.Has("compact")?null:
                    pairs.Select(p=>new {p.number,p.round,p.leg,p.cycle,opening=p.opening+1,red=names[p.red],black=names[p.black],p.seed}).ToArray()});
                else
                {
                    Console.WriteLine(c.title+"  "+names.Length+" 名选手 · "+pairs.Count+" 局 · 每步 "+c.cpuMs+" ms");
                    Console.WriteLine(string.Join("  ·  ",names));
                    Console.WriteLine(c.External?"含外部选手，尚未执行或检查其文件。":"全部为内置基准。");
                }
                return;
            case "demo":case "run":
                int count=action=="demo"?1:2;
                a.Check(settings+" out games open delay resume trust demo fast",count,count);
                if(a.Has("resume")&&!a.Has("out"))throw new GameError("arguments","续赛请用 --out 指定原比赛目录。");
                var competition=ReadContest(dest,a,true);
                string folder=a.Has("out")?Path.GetFullPath(a["out"]):ArenaFiles.DefaultOutput();
                bool watch=WatchMode(a);
                var t=new Tournament(competition,folder,a.Has("trust")){DelayMs=a.Number("delay",watch?350:0,0,10000)};
                t.Started=path=>{
                    if(!asJson)Console.WriteLine("赛事目录  "+path);
                    if(watch)LaunchArena(path,true);
                };
                if(!asJson)t.Completed=row=>Console.WriteLine($"{row.number,4}  {row.red} 对 {row.black}  {row.Decision()} · {Match.ReasonCn(row.reason)}  {row.ply} 步");
                using(var cancel=new CancellationTokenSource())
                {
                    ConsoleCancelEventHandler stop=(_,e)=>{e.Cancel=true;cancel.Cancel();};
                    Console.CancelKeyPress+=stop;
                    try
                    {
                        var book=t.Run(a.Has("resume"),a.Number("games",0,1,10000),cancel.Token);
                        StandingReport(folder,book,book.completed==book.total?"finished":"paused");
                    }
                    finally{Console.CancelKeyPress-=stop;}
                }
                return;
            case "verify":
                a.Check("",2,2);
                StandingReport(dest,Review.Verify(dest),"verified");
                return;
            case "stop":
                a.Check("",2,2);
                ArenaFiles.Stop(dest);
                if(asJson)Emit(new {ok=true,ev="stop_requested",folder=dest});else Console.WriteLine("已请求暂停。");
                return;
            case "status":
                a.Check("after timeout",2,2);
                if(a.Has("timeout")&&!a.Has("after"))throw new GameError("arguments","--timeout 请与 --after 一起使用。");
                int timeout=a.Number("timeout",30,0,86400);
                var timer=Stopwatch.StartNew();
                var status=ArenaFiles.Status(dest);
                while(status.state=="running"&&status.at==a["after"]&&(timeout==0||timer.Elapsed.TotalSeconds<timeout))
                {
                    Thread.Sleep(75);status=ArenaFiles.Status(dest);
                }
                string ev=status.state!="running"?status.state:status.at==a["after"]?"timeout":"running";
                if(asJson)Emit(new {ok=true,ev,status.at,status.state,status.title,status.completed,status.total,status.number,
                    status.round,status.leg,status.opening,status.red,status.black,status.fen,status.turn,status.ply,status.last,status.han,
                    status.cpuMs,status.wallMs,status.delayMs,status.lastCpuMs,status.lastAuto,status.redAuto,status.blackAuto,
                    status.result,status.reason,status.standings,status.inCheck,status.recent,status.updatedUtc});
                else
                {
                    Console.WriteLine($"{status.title}  {ev}  {status.completed}/{status.total} 局  at={status.at}");
                    if(status.fen!=null)Console.WriteLine($"{status.red} 对 {status.black} · 第 {status.ply} 步  {status.han}\n{status.fen}");
                    PrintRank(status.standings);
                }
                return;
            case "replay":
                a.Check("game ply",2,2);
                var info=ArenaFiles.Read<EventInfo>(dest,"event.json");info.Check();
                var plan=info.Schedule();
                int game=a.Number("game",1,1,plan.Count);
                var replay=Review.Game(dest,info,plan[game-1],out var summary);
                int ply=a.Number("ply",replay.moves.Count,0,replay.moves.Count);
                var b=Board.Read(replay.FenAt(ply),false);
                if(asJson)Emit(new {ok=true,ev="replay",summary,ply,fen=b.Fen,board=Bots.Rows(b),last=ply>0?replay.moves[ply-1]:null,
                    moves=a.Has("compact")?null:replay.moves,elapsedMs=replay.arena.elapsedMs,cpuMs=replay.arena.cpuTicks.Select(t=>t/10000d).ToArray(),readOnly=true});
                else Console.WriteLine(a.Has("ply")?b.Fen:replay.Score());
                return;
            default:throw new GameError("arguments","输入 xq arena 查看赛事命令。");
        }
    }
}
