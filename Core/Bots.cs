using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Xiangqi;

// Fixed, deterministic baselines. The search is deliberately small enough for
// an offline demonstrator; it is not used for adjudication.
public static class Bots
{
    public static bool Known(string key)=>key is "random" or "greedy" or "search";
    static int Worth(char p)=>Board.Type(p) switch {'R'=>900,'N'=>407,'C'=>432,'B'=>205,'A'=>205,'P'=>95,'K'=>15000,_=>0};
    static int Position(Board board)
    {
        int score=0;
        for(int i=0;i<90;i++)
        {
            char p=board.Cells[i];if(p==0)continue;
            bool red=Board.IsRed(p);
            int y=red?i/9:9-i/9;
            int center=4-Math.Abs(4-i%9);
            int bonus=Board.Type(p) switch {
                'P'=>y>=5?82+center*8+(y==9?-44:0):y*3,
                'N'=>center*6+Math.Min(y,9-y)*7,'C'=>center*3,
                'R'=>center*2+Math.Min(y,5)*5,'K'=>y==0?8:0,_=>0};
            score+=(red?1:-1)*(Worth(p)+bonus);
        }
        return board.Red?score:-score;
    }
    static int CaptureValue(Board b,Move m)=>b.Cells[m.To]==0?0:Worth(b.Cells[m.To])*16-Worth(b.Cells[m.From]);
    static void Unmake(Board b,Move m,char old,int quiet,int round)
    {
        b.Red=!b.Red;b.Cells[m.From]=b.Cells[m.To];b.Cells[m.To]=old;b.Quiet=quiet;b.Round=round;
    }
    static int Eval(Board b,int depth,int alpha,int beta,Action guard)
    {
        if(depth==0)return Position(b);
        guard();
        var moves=b.Legal();
        if(moves.Count==0)return -100000-depth;
        if(b.Quiet>=120)return 0;
        int best=int.MinValue;
        moves.Sort((x,y)=>CaptureValue(b,y).CompareTo(CaptureValue(b,x)));
        foreach(var m in moves)
        {
            int quiet=b.Quiet,round=b.Round;
            char target=b.Make(m);
            int score;
            try{score=-Eval(b,depth-1,-beta,-alpha,guard);}
            finally{Unmake(b,m,target,quiet,round);}
            if(score>best)best=score;
            if(score>alpha)alpha=score;
            if(alpha>=beta)break;
        }
        return best;
    }

    public static string Pick(string strategy,Board b,int seed,int ply,Action guard)
    {
        var moves=b.Legal();
        if(moves.Count==0)throw new GameError("game_over","没有合法着法。");
        var random=new Random(unchecked(seed+ply*16777619));
        if(strategy=="random")return moves[random.Next(moves.Count)].ToString();
        int best=int.MinValue;
        Move selected=moves[0];
        foreach(var m in moves.OrderByDescending(x=>CaptureValue(b,x)))
        {
            guard();
            int quiet=b.Quiet,round=b.Round;
            char target=b.Make(m);
            int score;
            try
            {
                bool check=b.Check(b.Red);
                // Greedy values immediate material. Search also examines the rival's reply.
                score=strategy=="search"?-Eval(b,1,-200000,200000,guard):
                    (b.Legal().Count==0?100001:-Position(b));
                score=score*8+(check?22:0)+random.Next(16);
            }
            finally{Unmake(b,m,target,quiet,round);}
            if(score>best){best=score;selected=m;}
        }
        return selected.ToString();
    }

    public static string[] Rows(Board b)=>Enumerable.Range(0,10).Select(y=>new string(
        b.Cells.Skip(9*(9-y)).Take(9).Select(c=>c==0?'.':c).ToArray())).ToArray();

    public static object Turn(Match game,string key,int number,int seed,int limit,int wall,int cap)
    {
        var b=game.Position;
        var legal=b.Legal();
        return new{protocol=Contest.Protocol,type="turn",id=key,game=number,side=b.Side,turn=b.Side,
            ply=game.moves.Count,seed,cpuMs=limit,wallMs=wall,maxPly=cap,fen=game.Fen,start=game.start,
            board=Rows(b),inCheck=b.Check(b.Red),last=game.Last?.ucci,
            substitutions=game.moves.Select((m,i)=>new {ply=i+1,reason=m.autoReason}).Where(x=>x.reason!=null).ToArray(),
            history=game.moves.Select(p=>p.ucci).ToArray(),
            legal=legal.Select(m=>m.ToString()).ToArray(),
            captures=legal.Where(m=>b.Cells[m.To]!=0).ToDictionary(m=>m.ToString(),m=>b.Cells[m.To].ToString()),
            checks=legal.Where(m=>b.GivesCheck(m)).Select(m=>m.ToString()).ToArray()};
    }
}

internal sealed class PlayerFault:Exception
{
    public readonly string Code;
    public int Elapsed;
    public long CpuTicks;
    public PlayerFault(string code):base(Match.ReasonCn(code)){Code=code;}
}

// A timeout invalidates the whole runner. Only a fresh process receives a
// later turn, with the current FEN and complete history including substituted moves.
internal sealed class Contestant:IDisposable
{
    readonly Entrant player;
    readonly int seed,game,limit,wall,maxPly;
    public long LastCpu {get;private set;}
    string seat,startFen;
    int startMs;
    long accounted;
    readonly CancellationToken cancel;
    ScriptAgent worker;
    public Contestant(Entrant p,int seed,int game,int limit,int wall,int maxPly,CancellationToken cancel)
    {player=p;this.seed=seed;this.game=game;this.limit=limit;this.wall=wall;this.maxPly=maxPly;this.cancel=cancel;}
    static string Ticket()=>Guid.NewGuid().ToString("N");
    static int Time(Stopwatch clock)=>(int)Math.Min(int.MaxValue,Math.Ceiling(clock.Elapsed.TotalMilliseconds));
    public int Start(string side,string fen,int milliseconds)
    {
        cancel.ThrowIfCancellationRequested();
        if(!player.External)return 0;
        seat=side;startFen=fen;startMs=milliseconds;
        var id=Ticket();
        string prompt=Room.Json.Serialize(new {protocol=Contest.Protocol,type="start",id,game,seed,side,fen,cpuMs=limit,wallMs=wall,startupMs=milliseconds,maxPly});
        var watch=Stopwatch.StartNew();
        try
        {
            worker=new ScriptAgent(player);
            var reply=worker.Exchange(prompt,id,watch,milliseconds,cancel);
            if(reply.Count!=2||!reply.TryGetValue("ready",out var value)||!true.Equals(value))throw new PlayerFault("bad_output");
            accounted=worker.CpuTicks();
            watch.Stop();
            if(watch.Elapsed.TotalMilliseconds>milliseconds)throw new PlayerFault("timeout");
            return Time(watch);
        }
        catch(PlayerFault e){e.Elapsed=Time(watch);throw;}
        catch(OperationCanceledException){throw;}
        catch(Exception){throw new PlayerFault("start_failed"){Elapsed=Time(watch)};}
    }
    public string Think(Match m,out int cost)
    {
        cancel.ThrowIfCancellationRequested();
        string id=Ticket();
        if(player.External&&worker==null)Start(seat,startFen,startMs);
        var board=m.Position;
        string prompt=worker==null?null:Room.Json.Serialize(Bots.Turn(m,id,game,seed,limit,wall,maxPly));
        var valid=new HashSet<string>(board.Legal().Select(x=>x.ToString()),StringComparer.Ordinal);
        var clock=new TurnClock(worker,limit,wall,cancel,accounted);
        try
        {
            string move;
            if(player.External)
            {
                clock.Check();
                var reply=worker.Exchange(prompt,id,null,wall,cancel,clock);
                if(reply.Count!=2||!reply.TryGetValue("move",out var proposed)||proposed is not string code)
                    throw new PlayerFault("bad_output");
                move=code;
            }
            else
            {
                move=Bots.Pick(player.builtin,board,seed,m.moves.Count,clock.Check);
                clock.Finish();
            }
            cost=clock.Elapsed;LastCpu=clock.Ticks;accounted=clock.Total;
            if(move!="resign"&&!valid.Contains(move))throw new PlayerFault("invalid_move");
            return move;
        }
        catch(PlayerFault ex)
        {
            ex.Elapsed=clock.Elapsed;ex.CpuTicks=clock.Ticks;
            if(ex.Code is "cpu_timeout" or "wall_timeout")Dispose();
            throw;
        }
    }
    public void Dispose(){worker?.Dispose();worker=null;}
}
