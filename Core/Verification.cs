using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Xiangqi;

public static class Review
{
    static void Require(bool ok,string message)
    {
        if(!ok)throw new GameError("verification_failed",message);
    }
    static bool KnownFault(string s)=>s is "start_failed" or "timeout" or "bad_output" or "wrong_id" or "no_response" or "protocol";
    public static Match Game(string dir,EventInfo info,Pairing pair,out GameLine line)
    {
        string file=Path.Combine(dir,ArenaFiles.GamePath(pair.number));
        string text=Room.ReadText(file);
        var source=Room.Json.Deserialize<Match>(text);
        var a=source?.arena;
        void Test(bool ok,string why)=>Require(ok,"第 "+pair.number+" 局"+why);
        Test(a!=null&&source.schema==1&&source.agent=="both"&&!source.HasApi&&!string.IsNullOrEmpty(source.id)
            &&source.apiSession==null&&source.apiTicket==null&&source.chat!=null&&source.chat.Count==0,"缺少裁判数据或有多余的对局内容。");
        var g=pair.Begin(info);
        Test(a.game==pair.number&&a.round==pair.round&&a.cycle==pair.cycle&&a.opening==pair.opening+1&&a.seed==pair.seed&&a.leg==pair.leg
            &&g.start==source.start&&g.redName==source.redName&&g.blackName==source.blackName,"与赛程不符。");
        Test(source.moves!=null&&source.moves.Count<=info.maxPly&&a.elapsedMs!=null&&a.elapsedMs.Count==source.moves.Count
             &&a.cpuTicks!=null&&a.cpuTicks.Count==source.moves.Count&&a.cpuTicks.All(t=>t>=0)&&a.faultCpuTicks>=0
             &&a.elapsedMs.All(ms=>ms>=0)&&a.redStartMs>=0&&a.blackStartMs>=0&&a.faultMs>=0,"步数或用时有误。");
        for(int i=0;i<source.moves.Count;i++)
        {
            var p=source.moves[i];
            Test(p!=null&&!g.Ended&&p.side==g.Position.Side&&p.say==null,"第 "+(i+1)+" 步顺序有误。");
            var cpu=a.cpuTicks[i];int wall=a.elapsedMs[i];
            string expectedAuto=cpu>info.cpuMs*10000L?"cpu_timeout":wall>info.wallMs?"wall_timeout":null;
            Test(p.autoReason==expectedAuto,"第 "+(i+1)+" 步的代走与计时不符。");
            var played=g.PlayRecord(p);
            Test(p.ucci==played.ucci&&p.han==played.han&&p.fen==played.fen&&p.piece==played.piece&&p.taken==played.taken&&p.check==played.check,
                "第 "+(i+1)+" 步与重放结果不一致。");
        }
        if(a.stage=="start")
        {
            Test(source.moves.Count==0&&a.faultMs==0&&(a.redFault!=null||a.blackFault!=null),"启动判罚不一致。");
            void Start(string fault,int ms)
            {
                Test(fault==null?ms<=info.startupMs:KnownFault(fault),"启动回执有误。");
            }
            Start(a.redFault,a.redStartMs);Start(a.blackFault,a.blackStartMs);
            if(a.redFault!=null&&a.blackFault!=null)g.Award("draw","double_fault");
            else g.Award(a.redFault!=null?"black":"red",a.redFault??a.blackFault);
        }
        else
        {
            Test(a.redStartMs<=info.startupMs&&a.blackStartMs<=info.startupMs,"启动时间超限。");
            if(a.stage=="turn")
            {
                Test(!g.Ended&&g.moves.Count<info.maxPly,"终局后仍有裁定。");
                string side=g.Position.Side;
                string own=side=="red"?a.redFault:a.blackFault;
                string opp=side=="red"?a.blackFault:a.redFault;
                Test(opp==null,"将违规记在非行动方。");
                if(own==null)
                {
                    Test(a.faultMs<=info.wallMs&&a.faultCpuTicks<=info.cpuMs*10000L,"认输超时。");
                    g.Resign(side);
                }
                else
                {
                    Test((KnownFault(own)||own=="invalid_move"),"判罚类型有误。");
                    if(own is "timeout" or "start_failed")
                        Test(g.moves.Any(p=>p.side==side&&p.autoReason!=null),"选手重启前缺少代走记录。");
                    g.Award(Match.Other(side),own);
                }
            }
            else
            {
                Test(a.stage==null&&a.faultMs==0&&a.redFault==null&&a.blackFault==null,"判罚字段有误。");
                if(!g.Ended&&g.moves.Count==info.maxPly)g.Award("draw","move_limit");
            }
        }
        Test(g.Ended&&g.result==source.result&&g.reason==source.reason&&g.action==source.action,"终局或胜负与重放不一致。");
        line=GameLine.From(source,Contest.Digest(Room.Utf8.GetBytes(text)));
        return source;
    }
    internal static List<GameLine> Restore(string directory,EventInfo info,List<Pairing> schedule,out Match last)
    {
        var files=Directory.GetFiles(Path.Combine(directory,"games"),"*.json");
        Require(files.Length<=schedule.Count,"棋谱多于计划局数。");
        var lines=new List<GameLine>();
        last=null;
        for(int i=0;i<files.Length;i++)
        {
            Require(File.Exists(Path.Combine(directory,ArenaFiles.GamePath(i+1))),"棋谱编号缺失，不能继续。");
            last=Game(directory,info,schedule[i],out var line);lines.Add(line);
        }
        return lines;
    }
    public static ScoreBook Verify(string directory)
    {
        if(ArenaFiles.Active(directory))throw new GameError("busy","请在暂停或结束后验算整场。");
        var info=ArenaFiles.Read<EventInfo>(directory,"event.json");info.Check();
        var schedule=info.Schedule();
        var games=Restore(directory,info,schedule,out _);
        var book=ScoreBook.Build(info,games,schedule.Count);
        var claimed=ArenaFiles.Read<ScoreBook>(directory,"results.json");
        Require(Room.Json.Serialize(claimed)==Room.Json.Serialize(book),"比赛成绩或棋谱校验值与重放结果不一致。");
        Require(Room.ReadText(Path.Combine(directory,"standings.csv"))==book.RankingCsv()&&
            Room.ReadText(Path.Combine(directory,"games.csv"))==book.GamesCsv(),"CSV 与重算结果不一致。");
        var s=ArenaFiles.Status(directory);
        Require(s.total==schedule.Count&&s.completed==games.Count&&s.title==info.title&&
            Room.Json.Serialize(s.standings)==Room.Json.Serialize(book.standings)&&
            (s.state=="finished"&&book.total==games.Count||s.state=="paused"&&book.total>games.Count),"观赛信息和结算不一致。");
        return book;
    }
}
