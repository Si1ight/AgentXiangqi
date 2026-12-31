using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Diagnostics;

namespace Xiangqi;

static partial class Cli
{
    static void Position()
    {
        var a=options;
        a.Check("fen scan",0,200);
        if(a.Has("room")||a.Has("side"))throw new GameError("arguments","position 是无状态命令，直接提供 --fen。");
        var g=Match.Create("both",null,a["fen"]);
        foreach(string step in a.words)g.Play(step,g.Position.Side);
        var b=g.Position;
        var legal=g.Ended?new Move[0]:b.Legal().ToArray();
        if(asJson)Emit(new{ok=true,ev="position",readOnly=true,g.start,fen=g.Fen,turn=b.Side,g.result,g.reason,
            inCheck=b.Check(b.Red),last=g.Last,board=Bots.Rows(b),legal=legal.Select(m=>m.ToString()).ToArray(),
            captures=legal.Where(m=>b.Cells[m.To]!=0).ToDictionary(m=>m.ToString(),m=>b.Cells[m.To].ToString()),
            checks=legal.Where(m=>b.GivesCheck(m)).Select(m=>m.ToString()).ToArray(),scan=a.Has("scan")?Tactics.Inspect(g):null});
        else Console.WriteLine(g.Fen+"\n"+string.Join("\n",Bots.Rows(b))+"\n"+string.Join(" ",legal.Select(m=>m.ToString())));
    }

    sealed class Input
    {
#pragma warning disable CS0649
        public string type,id,protocol,fen;
        public int seed,ply;
#pragma warning restore CS0649
    }
    static void ServeBot()
    {
        var a=options;
        a.Check("",1,1);
        string key=a.words[0];
        if(!Bots.Known(key))throw new GameError("arguments","用法  xq bot random | greedy | search");
        Console.InputEncoding=new UTF8Encoding(false);
        string line;
        while((line=Console.ReadLine())!=null)
        {
            var query=Room.Json.Deserialize<Input>(line);
            if(query?.protocol!=Contest.Protocol||query.id==null||query.type is not ("start" or "turn"))
                throw new GameError("bad_request","需要 xq/1 的 start 或 turn。");
            if(query.type=="start")Emit(new{query.id,ready=true});
            else
            {
                var board=Board.Read(query.fen);
                string move=Bots.Pick(key,board,query.seed,query.ply,()=>{});
                Emit(new{query.id,move});
            }
            Console.Out.Flush();
        }
    }

    // Drives only an ordinary, explicitly invited agent seat. Any board change
    // during computation is checked against the original revision by Room.Change.
    static void Drive()
    {
        var a=options;a.Check("player at once timeout trust cpu-ms wall-ms startup-ms seed",1,1);
        if(!a.Has("side")||!a.Has("player"))throw new GameError("arguments","用法  xq drive 赛制.json --player 选手名 --side black [--room main] [--once]");
        string file=Path.GetFullPath(a.words[0]);
        var contest=Contest.Read(file,false);
        var entry=contest.players.FirstOrDefault(p=>p.name==a["player"])??throw new GameError("no_player","报名表中没有该选手。");
        if(entry.External&&!a.Has("trust"))throw new GameError("trust_required","外部选手拥有本机权限。确认可信后再加 --trust。");
        entry.Prepare(Path.GetDirectoryName(file),true);
        room=new Room(a["room"]);
        var first=room.Read();
        first.Require(a["at"]);
        string side=first.Actor(a["side"]);
        if(first.Ended){Show(first,"game_over");return;}
        contest.cpuMs=a.Number("cpu-ms",contest.cpuMs,1,600000);
        contest.wallMs=a.Number("wall-ms",contest.wallMs,0,3600000);
        int seconds=a.Number("timeout",300,0,86400);
        var clock=Stopwatch.StartNew();
        using var stop=new CancellationTokenSource();
        using var player=new Contestant(entry,a.Number("seed",contest.seed,int.MinValue,int.MaxValue),1,
            contest.cpuMs,contest.Wall,0,stop.Token);
        int startup=a.Number("startup-ms",contest.startupMs,100,120000);
        int played=0;
        string ev="waiting";
        Match g=first;
        ConsoleCancelEventHandler halt=(_,e)=>{e.Cancel=true;stop.Cancel();};
        Console.CancelKeyPress+=halt;
        try
        {
            player.Start(side,g.start,startup);
            while(!stop.IsCancellationRequested)
            {
                if(g.id!=first.id||g.agent!=first.agent||g.redApi!=first.redApi||g.blackApi!=first.blackApi||g.action=="undo"&&g.Token!=first.Token)
                {ev="changed";break;}
                if(g.Ended){ev="game_over";break;}
                if(g.offer==Match.Other(side)){ev="draw_offer";break;}
                if(seconds>0&&clock.Elapsed.TotalSeconds>=seconds){ev="timeout";break;}
                if(g.Position.Side!=side)
                {
                    g=room.Wait(g,side,null,1,out ev);
                    if(ev is "api_paused" or "new_game" or "undo" or "message" or "draw_offer" or "draw_declined")break;
                    continue;
                }
                string code=null,automatic=null;
                int used;
                try {code=player.Think(g,out used);}
                catch(PlayerFault e)when(e.Code is "cpu_timeout" or "wall_timeout"){automatic=e.Code;used=e.Elapsed;}
                if(seconds>0&&clock.Elapsed.TotalSeconds>=seconds){ev="timeout";break;}
                stop.Token.ThrowIfCancellationRequested();
                g=room.Change(g.Token,m=>{
                    m.Actor(side);m.CheckTurn(side);
                    if(automatic!=null)m.Substitute(automatic);else if(code=="resign")m.Resign(side);else m.Play(code,side);
                });
                played++;
                if(!asJson)Console.WriteLine($"{side}  {code??g.Last.ucci}  {used} ms  {Match.ReasonCn(automatic)}");
                ev=g.Ended?"game_over":"played";
                if(g.Ended||a.Has("once"))break;
            }
            if(stop.IsCancellationRequested)ev="stopped";
        }
        catch(OperationCanceledException){ev="stopped";}
        catch(PlayerFault e){throw new GameError(e.Code,e.Message+"。已停止，不修改本局胜负。");}
        finally{Console.CancelKeyPress-=halt;}
        if(asJson)Emit(new{ok=true,ev,room=room.Name,side,player=entry.name,played,at=g.Token,ply=g.moves.Count,
            fen=g.Fen,last=g.Last,turn=g.Position.Side,g.result,g.reason});
        else Console.WriteLine(ev+"  已提交 "+played+" 步");
    }
}
