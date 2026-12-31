using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Globalization;

namespace Xiangqi;

public sealed class Standing
{
    public int rank,played,wins,draws,losses,faults,asRed,asBlack,substitutions;
    public string name;
    public double points,sb;
    public long totalMs;
    public double totalCpuMs;
}

public sealed class GameLine
{
    public int number,round,leg,opening,cycle,ply;
    public long redMs,blackMs;
    public double redCpuMs,blackCpuMs;
    public int redAuto,blackAuto;
    public string red,black,result,reason,redFault,blackFault,record,sha256;
    public string Decision()=>reason=="double_fault"?"双方判负":(result=="draw"?"和棋":Match.SideCn(result)+"胜");
    internal static GameLine From(Match g,string hash)
    {
        var a=g.arena;
        var s=new GameLine{number=a.game,round=a.round,leg=a.leg,opening=a.opening,cycle=a.cycle,
            red=g.redName,black=g.blackName,ply=g.moves.Count,result=g.result,reason=g.reason,
            redFault=a.redFault,blackFault=a.blackFault,record=ArenaFiles.GamePath(a.game),sha256=hash};
        for(int i=0;i<g.moves.Count;i++)
        {
            if(g.moves[i].side=="red"){s.redMs+=a.elapsedMs[i];s.redCpuMs+=a.cpuTicks[i];if(g.moves[i].autoReason!=null)s.redAuto++;}
            else{s.blackMs+=a.elapsedMs[i];s.blackCpuMs+=a.cpuTicks[i];if(g.moves[i].autoReason!=null)s.blackAuto++;}
        }
        if(a.stage=="turn")
        {
            if(g.Position.Side=="red"){s.redMs+=a.faultMs;s.redCpuMs+=a.faultCpuTicks;}
            else{s.blackMs+=a.faultMs;s.blackCpuMs+=a.faultCpuTicks;}
        }
        s.redCpuMs/=10000;s.blackCpuMs/=10000;
        return s;
    }
}

public sealed class ScoreBook
{
    public int schema=1;
    public string title,fingerprint;
    public int total,completed;
    public List<Standing> standings;
    public List<GameLine> games;
    public static List<Standing> Rank(EventInfo info,List<GameLine> games)
    {
        var rows=info.names.ToDictionary(n=>n,n=>new Standing{name=n});
        foreach(var g in games)
        {
            var r=rows[g.red];var b=rows[g.black];
            r.played++;b.played++;r.asRed++;b.asBlack++;
            r.totalMs+=g.redMs;b.totalMs+=g.blackMs;r.substitutions+=g.redAuto;b.substitutions+=g.blackAuto;
            r.totalCpuMs=Math.Round(r.totalCpuMs+g.redCpuMs,4);b.totalCpuMs=Math.Round(b.totalCpuMs+g.blackCpuMs,4);
            if(g.redFault!=null)r.faults++;
            if(g.blackFault!=null)b.faults++;
            if(g.reason=="double_fault"){r.losses++;b.losses++;}
            else if(g.result=="draw"){r.draws++;b.draws++;r.points+=.5;b.points+=.5;}
            else
            {
                var w=g.result=="red"?r:b;
                w.points++;w.wins++;(g.result=="red"?b:r).losses++;
            }
        }
        foreach(var g in games)
        {
            if(g.reason=="double_fault")continue;
            var r=rows[g.red];var b=rows[g.black];
            r.sb+=b.points*(g.result=="red"?1:g.result=="draw"?.5:0);
            b.sb+=r.points*(g.result=="black"?1:g.result=="draw"?.5:0);
        }
        var list=rows.Values.OrderByDescending(x=>x.points).ThenByDescending(x=>x.sb)
            .ThenByDescending(x=>x.wins).ThenBy(x=>x.name,StringComparer.Ordinal).ToList();
        for(int i=0;i<list.Count;i++)
        {
            var a=list[i];
            var b=i==0?null:list[i-1];
            a.rank=b!=null&&b.points==a.points&&b.sb==a.sb&&b.wins==a.wins?b.rank:i+1;
        }
        return list;
    }
    internal static ScoreBook Build(EventInfo info,List<GameLine> games,int total)=>
        new ScoreBook {title=info.title,fingerprint=info.fingerprint,total=total,completed=games.Count,
            games=games,standings=Rank(info,games)};
    static string Field(object x)
    {
        var value=Convert.ToString(x,CultureInfo.InvariantCulture);
        if(value.IndexOfAny(new[]{',','"','\n','\r'})<0)return value;
        return "\""+value.Replace("\"","\"\"")+"\"";
    }
    static string Line(params object[] data)=>string.Join(",",data.Select(Field));
    public string RankingCsv()
    {
        var s=new StringBuilder("名次,选手,局数,胜,和,负,积分,SB,红方局数,黑方局数,违规判负,代走,CPU毫秒,响应毫秒\r\n");
        foreach(var x in standings)s.AppendLine(Line(x.rank,x.name,x.played,x.wins,x.draws,x.losses,x.points,x.sb,x.asRed,x.asBlack,x.faults,x.substitutions,x.totalCpuMs,x.totalMs));
        return s.ToString();
    }
    public string GamesCsv()
    {
        var s=new StringBuilder("局号,轮次,循环,开局,换边序号,红方,黑方,结果,原因,步数,红方CPU毫秒,黑方CPU毫秒,红方响应毫秒,黑方响应毫秒,红方代走,黑方代走,红方违规,黑方违规,棋谱\r\n");
        foreach(var g in games)s.AppendLine(Line(g.number,g.round,g.cycle,g.opening,g.leg,g.red,g.black,g.Decision(),
            Match.ReasonCn(g.reason),g.ply,g.redCpuMs,g.blackCpuMs,g.redMs,g.blackMs,g.redAuto,g.blackAuto,g.redFault,g.blackFault,g.record));
        return s.ToString();
    }
}

public sealed class ArenaStatus
{
    public string title,state,at,updatedUtc,lastAuto;
    public int cpuMs,wallMs,delayMs,redAuto,blackAuto;
    public double lastCpuMs;
    public int total,completed,number,round,ply,leg,opening;
    public string red,black,fen,last,han,turn,result,reason;
    public bool inCheck;
    public List<Standing> standings;
    public GameLine recent;
}

public static class ArenaFiles
{
    public static string GamePath(int n)=>"games/"+n.ToString("D5")+".json";
    public static string DefaultOutput()=>Path.Combine(Room.Base,"events",DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,5));
    public static void Atomic(string file,string text,bool csv=false,bool fresh=false)
    {
        var path=Path.GetFullPath(file);
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(tmp,text,csv?new UTF8Encoding(true):Room.Utf8);
            if(!fresh&&File.Exists(path))Room.ReplaceSnapshot(tmp,path,null);
            else File.Move(tmp,path);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static void Save(string dir,string name,object data,bool fresh=false)=>
        Atomic(Path.Combine(dir,name),Room.Json.Serialize(data),false,fresh);
    public static T Read<T>(string dir,string name) where T:class
    {
        var text=Room.ReadText(Path.Combine(dir,name));
        try{return Room.Json.Deserialize<T>(text)??throw Contest.Invalid("空的赛事文件。");}
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {throw Contest.Invalid("赛事文件格式无效。");}
    }
    public static ArenaStatus Status(string dir)
    {
        var s=Read<ArenaStatus>(dir,"status.json");
        if(s.state=="running"&&!Active(dir))s.state="interrupted";
        return s;
    }
    public static bool Active(string dir)
    {
        try{using var f=new FileStream(Path.Combine(dir,"referee.lock"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite);return false;}
        catch(IOException e) when((e.HResult&65535) is 32 or 33){return true;}
        catch(FileNotFoundException){return false;}
    }
    public static void Stop(string dir)
    {
        if(!Active(dir)||Status(dir).state!="running")throw new GameError("idle","这里没有正在运行的赛事。");
        Atomic(Path.Combine(dir,"stop.request"),"pause");
    }
    public static void Export(string dir,ScoreBook book)
    {
        Atomic(Path.Combine(dir,"standings.csv"),book.RankingCsv(),true);
        Atomic(Path.Combine(dir,"games.csv"),book.GamesCsv(),true);
        Save(dir,"results.json",book);
    }
}
