using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Xiangqi;

// No command line is copied into the public event files. Programs are read only
// from the original local entry list, including on a resumed event.
public sealed class Entrant
{
    public string name, builtin, program;
    public string[] args=Array.Empty<string>(), files=Array.Empty<string>();
    [ScriptIgnore] public string Working,Exect,ScriptDirectory;
    [ScriptIgnore] public bool External=>builtin==null;

    internal void Prepare(string directory,bool resolve)
    {
        name=Contest.Title(name,18);
        if((builtin==null)==(program==null)) throw Contest.Invalid("选手 "+name+" 应当只指定 builtin 或 program 其中一项。");
        if(args==null||args.Length>64||args.Any(x=>x==null||x.Length>2048||x.Any(char.IsControl))||
            files==null||files.Length>64||files.Any(x=>string.IsNullOrWhiteSpace(x)||x.Any(char.IsControl)))
            throw Contest.Invalid(name+" 的参数或参赛文件列表有误。");
        if(!External)
        {
            if(!Bots.Known(builtin)||args.Length!=0||files.Length!=0)throw Contest.Invalid("内置策略可选 random、greedy、search，不接受附加参数。");
            return;
        }
        if(string.IsNullOrWhiteSpace(program)||program.Length>1024||program.Any(char.IsControl)||program.Contains("\""))
            throw Contest.Invalid("program 应为程序名或可执行文件路径，其他参数请写入 args 数组。");
        Working=ScriptDirectory??directory;
        if(!resolve)return;
        Exect=Executable(program,Working);
        foreach(string path in files) if(!File.Exists(Absolute(path)))
            throw Contest.Invalid("选手 "+name+" 声明的文件不存在。请核对 files。");
    }
    public string Absolute(string p)=>Path.GetFullPath(Path.Combine(Working,p));
    static string Executable(string name,string directory)
    {
        if(Path.GetExtension(name)=="")name+=".exe";
        if(!name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
            throw Contest.Invalid("请指定 .exe 解释器，脚本路径放在 args 数组中。");
        if(name.Contains("/")||name.Contains("\\")||name.Contains(":"))
        {
            var path=Path.GetFullPath(Path.Combine(directory,name));
            if(File.Exists(path))return path;
        }
        else
        {
            var found=OnPath(name);
            if(found!=null)return found;
        }
        throw Contest.Invalid("找不到 "+name+"。请在 program 填写解释器或选手程序的路径。");
    }

    // Choose a single host before consent. No retry in a different host when
    // a policy disallows the file. A tournament can pin the exact interpreter.
    internal static string PowerShellName()=>OnPath("pwsh.exe")!=null?"pwsh.exe":"powershell.exe";
    static string OnPath(string name)
    {
        string fallback=null;
        // Bare program names use PATH, never an implicit search of the entrant folder.
        foreach(var part in (Environment.GetEnvironmentVariable("PATH")??"").Split(';'))
        {
            var dir=part.Trim().Trim('"');
            if(!Path.IsPathRooted(dir))continue;
            var path=Path.Combine(dir,name);
            if(File.Exists(path))
            {
                // Store app-execution aliases sometimes point to an installer.
                // Prefer a real Python binary further along PATH in that case.
                if(name.Equals("python.exe",StringComparison.OrdinalIgnoreCase)&&dir.TrimEnd('\\').EndsWith(@"\Microsoft\WindowsApps",StringComparison.OrdinalIgnoreCase))
                {if(fallback==null)fallback=path;continue;}
                return Path.GetFullPath(path);
            }
        }
        return fallback;
    }
}

public sealed class Contest
{
    public const string Protocol="xq/1";
    public string title="象棋算法赛";
    public int schema=1,cpuMs=500,wallMs=0,startupMs=10000,maxPly=240,cycles=1,seed=2026;
    public bool single;
    [ScriptIgnore] public int Wall=>wallMs>0?wallMs:Math.Max(5000,cpuMs*6);
    public string[] openings=new[]{Board.Initial};
    public Entrant[] players;
    [ScriptIgnore] public bool External=>players.Any(p=>p.External);
    internal static GameError Invalid(string text)=>new GameError("bad_contest",text);
    internal static string Title(string value,int max)
    {
        value=Match.Clean(value,max);
        if(value.Length==0||"=+-@".Contains(value[0])||value.Contains('\uFEFF')||value.Any(char.IsSurrogate))
            throw Invalid("赛事或选手名称不能为空，不能以 = + - @ 开头，请使用普通文字。");
        return value;
    }
    public static Entrant FilePlayer(string filename,string fallback)
    {
        if(Bots.Known(filename))return new Entrant{name=filename,builtin=filename};
        string path=Path.GetFullPath(filename);
        if(!File.Exists(path))throw Invalid("找不到参赛文件 "+filename);
        string title=Path.GetFileNameWithoutExtension(path);
        try{title=Title(title,18);}catch(GameError){title=fallback;}
        var p=new Entrant{name=title,ScriptDirectory=Path.GetDirectoryName(path)};
        switch(Path.GetExtension(path).ToLowerInvariant())
        {
            case ".py":p.program="python.exe";p.args=new[]{"-u",path};break;
            case ".js":case ".mjs":case ".cjs":p.program="node.exe";p.args=new[]{path};break;
            case ".ps1":p.program=Entrant.PowerShellName();p.args=new[]{"-NoLogo","-NoProfile","-NonInteractive","-File",path};break;
            case ".exe":p.program=path;break;
            default:throw Invalid("快速对战支持 .py、.js、.mjs、.cjs、.ps1、.exe。其他语言请在赛制中指定解释器。");
        }
        return p;
    }
    public static Contest Duel(string red,string black,bool swap)
    {
        var a=FilePlayer(red,"甲方");var b=FilePlayer(black,"乙方");
        if(string.Equals(a.name,b.name,StringComparison.OrdinalIgnoreCase))
        {
            a.name=a.name.Substring(0,Math.Min(15,a.name.Length))+" A";
            b.name=b.name.Substring(0,Math.Min(15,b.name.Length))+" B";
        }
        return new Contest{title="双人挑战赛",players=new[]{a,b},single=!swap};
    }
    public static Contest Demo()=>new Contest{
        title="弈林杯",maxPly=100,cpuMs=500,players=new[]{
            new Entrant{name="听雨",builtin="random"},
            new Entrant{name="破阵",builtin="greedy"},
            new Entrant{name="藏锋",builtin="search"}
        }};
    public void Validate(string directory,bool resolve=true)
    {
        title=Title(title,30);
        if(schema!=1)throw Invalid("仅支持赛制版本 1。");
        if(wallMs<0||wallMs>3600000)throw Invalid("wallMs 为 0 时自动计算，或指定不超过 3600000 的正整数。");
        if(cpuMs<1||cpuMs>600000||startupMs<100||startupMs>120000)throw Invalid("cpuMs 范围 1 到 600000，startupMs 范围 100 到 120000。");
        if(maxPly<1||maxPly>2000||cycles<1||cycles>100)throw Invalid("maxPly 范围 1 到 2000，cycles 范围 1 到 100。");
        if(players==null||players.Length<2||players.Length>64||players.Any(p=>p==null))
            throw Invalid("请填写 2 到 64 名选手。");
        foreach(var p in players)p.Prepare(directory,resolve);
        if(players.Select(p=>p.name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=players.Length)
            throw Invalid("选手名不能重复。");
        if(openings==null||openings.Length<1||openings.Length>100||openings.Any(string.IsNullOrWhiteSpace))
            throw Invalid("请提供 1 到 100 个有效开局。");
        if(single&&(players.Length!=2||openings.Length!=1||cycles!=1))throw Invalid("单局只能有两名选手、一个开局和一个循环。");
        if((long)cycles*players.Length*(players.Length-1)*openings.Length>10000)throw Invalid("单场赛事上限为 10000 局。");
        for(int i=0;i<openings.Length;i++)
        {
            var g=Match.Create("both",null,openings[i]);
            if(g.Ended)throw Invalid("第 "+(i+1)+" 个开局已终局。");
            openings[i]=g.start;
        }
    }
    static void Keys(object value,string exact,string numbers,string strings,string arrays)
    {
        if(!(value is Dictionary<string,object> d))throw Invalid("配置需要 JSON 对象。");
        foreach(var kv in d)
        {
            bool Has(string s)=>s.Split(' ').Contains(kv.Key);
            if(!Has(exact))throw Invalid("未知配置项 "+kv.Key+"。请核对大小写和拼写。");
            if(Has(numbers)&&kv.Value is not int||Has(strings)&&kv.Value is not string||
                Has(arrays)&&(kv.Value is not object[] list||list.Any(item=>item is not string)))
                throw Invalid(kv.Key+" 的类型有误。");
        }
    }
    public static Contest Read(string file,bool resolve=true)
    {
        file=Path.GetFullPath(file);
        try
        {
            string text=Room.ReadText(file);
            var j=Room.Json;
            var root=j.DeserializeObject(text);
            const string nums="schema cpuMs wallMs startupMs maxPly cycles seed";
            Keys(root,"title players openings single "+nums,nums,"title","openings");
            var d=(Dictionary<string,object>)root;
            if(d.TryGetValue("single",out var value)&&value is not bool)throw Invalid("single 需要布尔值。");
            if(!d.TryGetValue("players",out object array)||array is not object[] bots)throw Invalid("缺少选手数组 players。");
            foreach(var bot in bots)Keys(bot,"name builtin program args files","","name builtin program","args files");
            var c=j.Deserialize<Contest>(text);
            c.Validate(Path.GetDirectoryName(file),resolve);
            return c;
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {throw Invalid("无法解析赛制 JSON，请检查语法、类型和字段。");}
    }

    internal static string Digest(byte[] bytes)
    {
        using var sha=SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    static string FileDigest(string path)
    {
        using var f=File.OpenRead(path);
        using var sha=SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    public EventInfo Public()
    {
        var builder=new StringBuilder(Room.Json.Serialize(this));
        var hashes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in players.Where(p=>p.External))
        {
            var paths=new List<string>{p.Exect};
            paths.AddRange(p.files.Select(p.Absolute));
            foreach(string arg in p.args)
            {
                if(string.IsNullOrWhiteSpace(arg)||arg[0]=='-'||arg.IndexOfAny(Path.GetInvalidPathChars())>=0)continue;
                try{string path=p.Absolute(arg);if(File.Exists(path))paths.Add(path);}
                catch(Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException) {}
            }
            foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if(!hashes.TryGetValue(path,out var hash)) hashes.Add(path,hash=FileDigest(path));
                builder.Append('\n').Append(hash);
            }
        }
        return new EventInfo {schema=1,title=title,protocol=Protocol,names=players.Select(p=>p.name).ToArray(),
            cpuMs=cpuMs,wallMs=Wall,single=single,startupMs=startupMs,maxPly=maxPly,cycles=cycles,openings=openings,seed=seed,
            fingerprint=Digest(Room.Utf8.GetBytes(builder.ToString()))};
    }
}

public sealed class EventInfo
{
    public bool single;
    public int schema,cpuMs,wallMs,startupMs,maxPly,cycles,seed;
    public string title,protocol,fingerprint;
    public string[] names,openings;
    public void Check()
    {
        if(wallMs<=0||names==null||openings==null||fingerprint==null||fingerprint.Length!=64||protocol!=Contest.Protocol)
            throw Contest.Invalid("赛事摘要无效。");
        var test=new Contest {schema=schema,cpuMs=cpuMs,wallMs=wallMs,single=single,startupMs=startupMs,maxPly=maxPly,cycles=cycles,title=title,
            players=names.Select(n=>new Entrant{name=n,builtin="random"}).ToArray(),openings=(string[])openings.Clone()};
        test.Validate("",false);
        if(!test.openings.SequenceEqual(openings)||!names.SequenceEqual(test.players.Select(x=>x.name)))throw Contest.Invalid("赛事摘要有误。");
    }
    // Circle rotation. Every pair is assigned both colours on the same position
    // and seed. Byes are implicit; no points are awarded for sitting out a round.
    public List<Pairing> Schedule()
    {
        var games=new List<Pairing>();
        int n=names.Length+(names.Length%2);
        int round=0;
        for(int cycle=0;cycle<cycles;cycle++)
        for(int position=0;position<openings.Length;position++)
        {
            var ring=Enumerable.Range(0,n).ToArray();
            for(int r=0;r<n-1;r++)
            {
                for(int leg=0;leg<(single?1:2);leg++)
                {
                    round++;
                    for(int i=0;i<n/2;i++)
                    {
                        int a=ring[i],b=ring[n-1-i];
                        if(a>=names.Length||b>=names.Length)continue;
                        int salt=unchecked(seed+cycle*1000003+position*49999+Math.Min(a,b)*521+Math.Max(a,b)*1009);
                        bool swap=((r+i+leg+cycle)&1)!=0;
                        games.Add(new Pairing{number=games.Count+1,red=swap?b:a,black=swap?a:b,opening=position,cycle=cycle+1,leg=leg+1,round=round,seed=salt});
                    }
                }
                int end=ring[n-1];Array.Copy(ring,1,ring,2,n-2);ring[1]=end;
            }
        }
        return games;
    }
}

public sealed class Pairing
{
    public int number,red,black,opening,round,leg,cycle,seed;
    public Match Begin(EventInfo info)
    {
        var g=Match.Create("both",null,info.openings[opening]);
        g.redName=info.names[red];g.blackName=info.names[black];
        g.arena=new AuditTrail {game=number,round=round,opening=opening+1,leg=leg,cycle=cycle,seed=seed};
        return g;
    }
}
public sealed partial class Match
{
    // Self-contained replay. The room importer intentionally does not restore commands.
    public AuditTrail arena;
}
public sealed class AuditTrail
{
    public int game,round,leg,opening,cycle,seed;
    public int redStartMs,blackStartMs,faultMs;
    public string redFault,blackFault,stage;
    public List<int> elapsedMs=new List<int>();
    public List<long> cpuTicks=new List<long>();
    public long faultCpuTicks;
}
