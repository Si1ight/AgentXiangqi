using System;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;

namespace Xiangqi;

partial class Checks
{
    static int passed=0;
    static void Ok(bool condition,string label)
    {
        if (!condition) throw new Exception("FAIL "+label);
        passed++;
    }
    static void Error(string code,Action a)
    {
        try { a(); }
        catch(GameError e) { Ok(e.Code==code,"wrong error "+e.Code+" expected "+code); return; }
        throw new Exception("Expected "+code);
    }
    static long Count(Board b,int depth)
    {
        var legal=b.Legal();
        if (depth==1) return legal.Count;
        long total=0;
        foreach (var m in legal)
        {
            int quiet=b.Quiet,round=b.Round;
            char q=b.Make(m);
            total+=Count(b,depth-1);
            b.Cells[m.From]=b.Cells[m.To]; b.Cells[m.To]=q;
            b.Red=!b.Red; b.Quiet=quiet; b.Round=round;
        }
        return total;
    }

    static void Rules()
    {
        var b=Board.Read(Board.Initial);
        Ok(b.Fen==Board.Initial,"fen");
        Ok(b.Resolve("炮二平五").ToString()=="h2e2","red notation");
        Ok(b.Resolve("俥九進一").ToString()=="a0a1","traditional");
        Error("illegal_move",()=>b.Resolve("b0d1"));
        Error("illegal_move",()=>b.Resolve("a0a3"));
        Error("illegal_move",()=>b.Resolve("b2b7"));
        Error("illegal_move",()=>b.Resolve("c3d3"));
        Ok(b.Resolve("b2b9").ToString()=="b2b9","cannon");
        Error("bad_fen",()=>Board.Read("4k4/9/9/9/9/9/9/9/9/4K4 w"));
        Error("bad_fen",()=>Board.Read("4k4/9/9/9/9/9/9/9/9/9 w"));
        Error("bad_fen",()=>Board.Read("4k4/9/9/9/9/9/9/9/1A7/3K5 w"));
        var shield=Board.Read("4k4/9/9/9/9/4R4/9/9/9/4K4 b",false);
        Ok(shield.Check(false),"rook gives check");
        shield.Red=true;
        Error("illegal_move",()=>shield.Resolve("e4f4"));
        var eye=Board.Read("4k4/9/9/9/9/9/9/9/3R5/2B2K3 w");
        Error("illegal_move",()=>eye.Resolve("c0e2"));
        var across=Board.Read("4k4/9/9/9/2P6/2B6/9/9/9/5K3 w");
        Error("illegal_move",()=>across.Resolve("c4e6"));
        across.Resolve("c5d5");
        Error("illegal_move",()=>across.Resolve("c5c4"));
        var leg=Board.Read("5k3/9/9/9/9/9/9/3n5/3R5/4K4 w");
        Ok(!leg.Check(true),"blocked horse");
        leg.Cells[Board.Index("d1")]=(char)0;
        Ok(leg.Check(true),"horse checks");
        var cannon=Board.Read("3k5/9/9/4c4/9/9/4P4/9/9/4K4 w");
        Ok(cannon.Check(true),"cannon check");
        cannon.Cells[Board.Index("e2")]='N';
        Ok(!cannon.Check(true),"two screens");
        var stacked=Board.Read("4k4/9/9/9/9/2R6/9/2R6/9/5K3 w");
        Ok(stacked.Resolve("前车平九").ToString()=="c4a4","front rook");
        Ok(stacked.Resolve("后车退一").ToString()=="c2c1","rear rook");
        for (int i=0;i<90;i++) Ok(Board.Index(Board.Sq(i))==i,"coordinate");
    }

    static void Game()
    {
        var g=Match.Create();
        string t=g.Token;
        Error("not_your_turn",()=>g.Play("h7e7","black"));
        Error("not_agent",()=>g.Actor("red"));
        g.Play("h2e2","red");
        Error("stale",()=>g.Require(t));
        Ok(g.Play("馬８進７","black").ucci=="h9g7","black notation");
        Ok(g.HumanUndo()==2,"undo pair");
        var r=Match.Replay(Room.Json.Deserialize<Match>(Room.Json.Serialize(g)));
        Ok(r.Fen==g.Fen && r.Token!=g.Token,"replay");
        g.Say("red","test");
        g.Undo(2);
        Ok(g.chat.Count==1 && g.chat[0].ply==0,"ordinary messages persist after undo");
        Ok(g.Fen==Board.Initial && g.Token!=t,"undo");
        g.Draw("red","offer");
        Error("no_offer",()=>g.Draw("red","accept"));
        g.Draw("black","accept");
        Ok(g.result=="draw","agreement");
        Error("game_over",()=>g.Play("h2e2","red"));
        var stuck=Match.Create(fen:"4k4/3R1R3/9/9/9/9/9/9/9/3K5 b");
        Ok(stuck.result=="red" && stuck.reason=="stalemate","stalemate");
        var mate=Match.Create(fen:"4k4/3RR4/9/9/9/9/9/9/9/5K3 b");
        Ok(mate.result=="red" && mate.reason=="checkmate","mate");
        var repeat=Match.Create();
        for(int j=0;j<2;j++) foreach (var s in new[]{"b0c2","b9c7","c2b0","c7b9"}) repeat.Play(s,repeat.Position.Side);
        Ok(repeat.reason=="repetition","repetition");
        var chase=Match.Create(fen:"4k4/3R5/9/9/9/9/9/9/9/5K3 w");
        for(int j=0;j<2;j++) foreach (var s in new[]{"d8e8","e9d9","e8d8","d9e9"}) chase.Play(s,chase.Position.Side);
        Ok(chase.reason=="perpetual_check" && chase.result=="black","one-sided checks");
        var quiet=Match.Create(fen:Board.Initial.Replace(" - 0 1"," - 119 1"));
        quiet.Play("b0c2","red");
        Ok(quiet.reason=="no_capture","quiet draw");
        var other=Match.Create(mode:"both");
        Error("side_required",()=>other.Actor());
        other.Resign("black");
        Ok(other.result=="red","resign");
    }
    static void RandomGames()
    {
        var rng=new Random(313);
        for (int trial=0;trial<20;trial++)
        {
            var b=Board.Read(Board.Initial);
            for(int n=0;n<160;n++)
            {
                var legal=b.Legal();
                if(legal.Count==0) break;
                var m=legal[rng.Next(legal.Count)];
                string fen=b.Fen;
                Ok(b.Resolve(b.Notation(m)).Equals(m),"notation "+b.Notation(m));
                bool predicted=b.GivesCheck(m);
                Ok(b.Fen==fen,"temporary moves");
                b.Make(m);
                Ok(b.Check(b.Red)==predicted,"check");
                Ok(Board.Read(b.Fen).Fen==b.Fen,"roundtrip");
            }
        }
    }

    [STAThread] static void Main(string[] args)
    {
        Console.OutputEncoding=new UTF8Encoding(false);
        try
        {
            using var isolated=new DataScope();
            if(args.Contains("--stress"))
            {
                for(int i=0;i<4;i++)ConcurrentReads();
                Console.WriteLine("PASS concurrent room readers");return;
            }
            if(args.Contains("--window"))
            {
                WindowChecks();Console.WriteLine("PASS · "+passed+" window checks");return;
            }
            if(args.Contains("--models"))
            {
                ModelChecks();
                int at=Array.IndexOf(args,"--cli");
                if(at>=0)ModelCli(args[at+1]);
                WindowChecks();
                Console.WriteLine("PASS · "+passed+" model checks");return;
            }
            Rules(); Game();
            var b=Board.Read(Board.Initial);
            var expected=new long[]{1,44,1920,79666,3290240,133312995};
            for (int i=1;i<=(args.Contains("--deep")?5:4);i++)
            {
                var timer=Stopwatch.StartNew();
                long count=Count(b,i);
                Console.WriteLine($"perft {i}: {count} ({timer.ElapsedMilliseconds} ms)");
                Ok(count==expected[i],"perft "+i);
            }
            RandomGames();
            var game=Match.Create();
            var scan=Tactics.Inspect(game);
            Ok(scan.canBeTaken["b2b9"].Contains("a9b9") && scan.threatsIfPassed.Contains("b7b0xN"),"capture map");
            Ok(game.moves.Count==0 && game.Fen==Board.Initial,"analysis is read only");
            Ok(Tactics.Inspect(Match.Create(fen:"4k4/3R5/9/9/9/9/9/9/9/5K2R w")).wins.Contains("i0i9"),"direct win");
            for(int i=0;i<90;i++) foreach (bool flip in new[]{true,false})
                Ok(BoardArt.Hit(BoardArt.PointOf(i,flip),flip)==i,"grid roundtrip");
            int cli=Array.IndexOf(args,"--cli");
            ConcurrentReads();
            ModelChecks();
            if (cli>=0){Integration(args[cli+1]);ModelCli(args[cli+1]);}
            WindowChecks();
            Console.WriteLine("PASS · "+passed+" checks");
        }
        catch(Exception e) { Console.Error.WriteLine(e); Environment.ExitCode=1; }
    }
}
