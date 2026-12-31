using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Xiangqi;

public sealed class Tournament
{
    readonly Contest rules;
    readonly string output;
    readonly EventInfo info;
    readonly List<Pairing> plan;
    List<GameLine> games;
    List<Standing> ranks;
    Match last;
    readonly string instance=Guid.NewGuid().ToString("N").Substring(0,12);
    int revision;
    public int DelayMs;
    public Action<string> Started;
    public Action<GameLine> Completed;
    public Tournament(Contest rules,string output,bool trusted)
    {
        if(rules.External&&!trusted)throw new GameError("trust_required","参赛程序拥有本机账户权限。请先检查来源和代码，确认可信后再加 --trust。");
        this.rules=rules;this.output=Path.GetFullPath(output);
        info=rules.Public();info.Check();plan=info.Schedule();
    }
    public static void Gate(string dir,bool resume)
    {
        string file=Path.Combine(dir,"event.json");
        if(resume)
        {
            if(!File.Exists(file))throw new GameError("no_event","续赛目录缺少 event.json。");
        }
        else if(Directory.Exists(dir)&&Directory.EnumerateFileSystemEntries(dir).Any())
            throw new GameError("exists","输出目录已有文件。换一个空目录，或用原赛制和 --resume 续赛。");
    }
    public ScoreBook Run(bool resume,int count,CancellationToken cancel)
    {
        Gate(output,resume);
        Directory.CreateDirectory(output);
        FileStream referee;
        try{referee=new FileStream(Path.Combine(output,"referee.lock"),resume?FileMode.OpenOrCreate:FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);}
        catch(IOException){throw new GameError("busy","赛事目录已被占用。");}
        using(referee)
        using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel))
        {
            if(resume)
            {
                var existing=ArenaFiles.Read<EventInfo>(output,"event.json");
                if(Room.Json.Serialize(existing)!=Room.Json.Serialize(info))
                    throw new GameError("changed","赛制、程序或登记文件发生变化。请另开目录，或用原版本续赛。");
                games=Review.Restore(output,info,plan,out last);
                // Never accept replacement of previously checkpointed games even
                // when a different, still-legal line would produce the same result.
                if(File.Exists(Path.Combine(output,"results.json")))
                {
                    var prior=ArenaFiles.Read<ScoreBook>(output,"results.json");
                    if(prior.games==null||prior.games.Count>games.Count||prior.games.Count!=prior.completed||
                       prior.fingerprint!=info.fingerprint||!prior.games.Select(g=>g.sha256).SequenceEqual(games.Take(prior.completed).Select(g=>g.sha256)))
                        throw new GameError("changed","已结算棋谱与上次保存的校验值不相符。");
                }
            }
            else
            {
                Directory.CreateDirectory(Path.Combine(output,"games"));
                ArenaFiles.Save(output,"event.json",info,true);
                games=new List<GameLine>();
            }
            string halt=Path.Combine(output,"stop.request");
            if(File.Exists(halt))File.Delete(halt);
            var book=ScoreBook.Build(info,games,plan.Count);ranks=book.standings;
            ArenaFiles.Export(output,book);
            Announce("running",last);
            Started?.Invoke(output);
            using var timer=new Timer(_=>{
                try{if(File.Exists(halt))stop.Cancel();}
                catch(ObjectDisposedException){}
            },null,80,80);
            int until=count==0?plan.Count:Math.Min(plan.Count,games.Count+count);
            try
            {
                while(games.Count<until&&!stop.IsCancellationRequested)
                {
                    var pairing=plan[games.Count];
                    var g=Play(pairing,stop.Token);
                    stop.Token.ThrowIfCancellationRequested();
                    // One complete JSON replay is the unit of commitment. A power
                    // loss after it is written cannot duplicate the finished game.
                    string text=Room.Json.Serialize(g.Record());
                    ArenaFiles.Atomic(Path.Combine(output,ArenaFiles.GamePath(pairing.number)),text,false,true);
                    var row=GameLine.From(g,Contest.Digest(Room.Utf8.GetBytes(text)));
                    games.Add(row);last=g;
                    book=ScoreBook.Build(info,games,plan.Count);ranks=book.standings;
                    ArenaFiles.Export(output,book);
                    Announce("running",last);
                    Completed?.Invoke(row);
                    if(DelayMs>0&&games.Count<until)stop.Token.WaitHandle.WaitOne(Math.Min(1800,DelayMs*4));
                }
            }
            catch(OperationCanceledException)when(stop.IsCancellationRequested){}
            Announce(games.Count==plan.Count?"finished":"paused",last);
            if(File.Exists(halt))File.Delete(halt);
            return book;
        }
    }
    void Announce(string state,Match match)
    {
        var b=match?.Position;
        var snap=new ArenaStatus{
            title=info.title,state=state,at=instance+"-"+(++revision),updatedUtc=DateTime.UtcNow.ToString("o"),
            completed=games.Count,total=plan.Count,number=match?.arena.game??0,round=match?.arena.round??0,
            ply=match?.moves.Count??0,leg=match?.arena.leg??0,opening=match?.arena.opening??0,
            red=match?.redName,black=match?.blackName,fen=b?.Fen,last=match?.Last?.ucci,han=match?.Last?.han,
            turn=match?.Ended==false?b.Side:null,result=match?.result,reason=match?.reason,
            inCheck=b!=null&&!match.Ended&&b.Check(b.Red),standings=ranks,recent=games.LastOrDefault(),
            cpuMs=info.cpuMs,wallMs=info.wallMs,delayMs=DelayMs,lastAuto=match?.Last?.autoReason,
            lastCpuMs=match==null?0:match.arena.cpuTicks.LastOrDefault()/10000d,
            redAuto=match?.moves.Count(m=>m.side=="red"&&m.autoReason!=null)??0,
            blackAuto=match?.moves.Count(m=>m.side=="black"&&m.autoReason!=null)??0
        };
        ArenaFiles.Save(output,"status.json",snap);
    }
    Match Play(Pairing pair,CancellationToken token)
    {
        var game=pair.Begin(info);
        var a=game.arena;
        Announce("running",game);
        var refresh=System.Diagnostics.Stopwatch.StartNew();
        using var red=new Contestant(rules.players[pair.red],pair.seed,pair.number,info.cpuMs,info.wallMs,info.maxPly,token);
        using var black=new Contestant(rules.players[pair.black],pair.seed,pair.number,info.cpuMs,info.wallMs,info.maxPly,token);
        try{a.redStartMs=red.Start("red",game.start,info.startupMs);}
        catch(PlayerFault ex){a.redFault=ex.Code;a.redStartMs=ex.Elapsed;}
        try{a.blackStartMs=black.Start("black",game.start,info.startupMs);}
        catch(PlayerFault ex){a.blackFault=ex.Code;a.blackStartMs=ex.Elapsed;}
        if(a.redFault!=null||a.blackFault!=null)
        {
            a.stage="start";
            if(a.redFault!=null&&a.blackFault!=null)game.Award("draw","double_fault");
            else game.Award(a.redFault==null?"red":"black",a.redFault??a.blackFault);
            return game;
        }
        while(!game.Ended)
        {
            token.ThrowIfCancellationRequested();
            string side=game.Position.Side;
            var current=side=="red"?red:black;
            try
            {
                string move=current.Think(game,out int used);
                if(move=="resign"){a.stage="turn";a.faultMs=used;a.faultCpuTicks=current.LastCpu;game.Resign(side);break;}
                game.Play(move,side);
                a.elapsedMs.Add(used);a.cpuTicks.Add(current.LastCpu);
            }
            catch(PlayerFault err)when(err.Code is "cpu_timeout" or "wall_timeout")
            {
                game.Substitute(err.Code);
                a.elapsedMs.Add(err.Elapsed);a.cpuTicks.Add(err.CpuTicks);
            }
            catch(PlayerFault err)
            {
                a.stage="turn";a.faultMs=err.Elapsed;a.faultCpuTicks=err.CpuTicks;
                if(side=="red")a.redFault=err.Code;else a.blackFault=err.Code;
                game.Award(Match.Other(side),err.Code);
            }
            if(!game.Ended&&game.moves.Count>=info.maxPly)game.Award("draw","move_limit");
            if(!game.Ended)
            {
                if(DelayMs>0||refresh.ElapsedMilliseconds>=180)
                {
                    Announce("running",game);
                    refresh.Restart();
                }
                if(DelayMs>0)token.WaitHandle.WaitOne(DelayMs);
            }
        }
        return game;
    }
}
