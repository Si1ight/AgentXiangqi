using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Xiangqi;

// The current user owns this directory. A short-lived exclusive file handle serializes
// writers. Waiters do not keep either a lock or an open handle on the state file.
public sealed partial class Room
{
    public readonly string Name, Folder, State, Archive;
    public static readonly UTF8Encoding Utf8=new UTF8Encoding(false);
    public static string Base
    {
        get
        {
            // Optional isolated local data root. Child processes inherit it.
            string root=Environment.GetEnvironmentVariable("XQ_HOME");
            if(string.IsNullOrWhiteSpace(root))return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XiangqiDesk");
            if(!Regex.IsMatch(root,@"^[a-zA-Z]:[\\/]"))throw new GameError("bad_home","XQ_HOME 须为本地绝对路径。");
            return Path.GetFullPath(root);
        }
    }
    public static JavaScriptSerializer Json => new JavaScriptSerializer { MaxJsonLength=8*1024*1024,RecursionLimit=32 };
    public Room(string name=null)
    {
        Name=(name??"main").ToLowerInvariant();
        if (!Regex.IsMatch(Name,@"\A[a-z0-9][a-z0-9_-]{0,31}\z"))
            throw new GameError("bad_room","房间名可用 1 至 32 个英文字母、数字、下划线或短横线，以字母或数字开头。");
        Folder=Path.Combine(Base,"rooms","r-"+Name);
        State=Path.Combine(Folder,"current.json");
        Archive=Path.Combine(Folder,"records");
        Directory.CreateDirectory(Folder);
    }
    FileStream Acquire()
    {
        var timer=Stopwatch.StartNew();
        while(true)
        {
            try { return new FileStream(Path.Combine(Folder,"write.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None); }
            catch(IOException) when(timer.ElapsedMilliseconds<3500) { Thread.Sleep(18); }
        }
    }
    // Saves are replaced as whole files. During ReplaceFile on Windows the
    // destination name can briefly be locked or absent. Reopen a complete
    // snapshot on contention, without holding write.lock or retrying any move.
    internal static FileStream OpenSnapshot(string path)
    {
        for(int n=0;;n++)
        {
            try{return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);}
            catch(IOException ex)when(n<12&&((ex.HResult&0xffff) is 32 or 33||ex is FileNotFoundException&&n<4))
            {Thread.Sleep(1<<Math.Min(n,5));}
        }
    }
    // A reader can still hold the previous backup open during very rapid
    // consecutive writes. Only repeat the file swap on Windows errors that
    // leave both original and replacement in place, never the game action.
    internal static void ReplaceSnapshot(string temp,string target,string backup)
    {
        for(int n=0;;n++)
        {
            try{File.Replace(temp,target,backup,true);return;}
            catch(IOException ex)when(n<14&&((ex.HResult&0xffff) is 32 or 33 or 1175)&&
                File.Exists(temp)&&File.Exists(target))
            {Thread.Sleep(1<<Math.Min(n,5));}
        }
    }
    public static string ReadText(string path)
    {
        using var f=OpenSnapshot(path);
        if (f.Length>8*1024*1024) throw new GameError("too_large","棋谱文件太大。");
        using var r=new StreamReader(f,Utf8,true);
        return r.ReadToEnd();
    }
    public static Match Parse(string path)
    {
        try
        {
            var g=Json.Deserialize<Match>(ReadText(path));
            if (g==null || g.schema!=1 || g.start==null || g.moves==null || g.chat==null)
                throw new GameError("bad_record","无法识别这份棋谱。");
            return g;
        }
        catch(Exception e) when(e is ArgumentException || e is InvalidOperationException || e is FormatException)
        { throw new GameError("bad_record","无法解析棋谱，请检查 JSON 文件。"); }
    }
    static void Write(string path, Match g)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            var bytes=Utf8.GetBytes(Json.Serialize(g));
            using (var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                f.Write(bytes,0,bytes.Length);
                f.Flush(true);
            }
            if (File.Exists(path)) ReplaceSnapshot(tmp,path,path+".bak");
            else File.Move(tmp,path);
        }
        finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
    public Match Read()
    {
        try{return Parse(State);}
        catch(FileNotFoundException){ /* Initialize an empty room under the writer lock. */ }
        using var guard=Acquire();
        if (File.Exists(State)) return Parse(State);
        var g=Match.Create();
        Write(State,g); return g;
    }
    public Match Change(string expected,Action<Match> change)
    {
        using var guard=Acquire();
        var g=File.Exists(State)?Parse(State):Match.Create();
        g.Require(expected);
        string old=g.Token;
        change(g);
        if (g.Token!=old || !File.Exists(State)) Write(State,g);
        return g;
    }
    public Match Replace(Match fresh,string expected,bool force=false)
    {
        using var guard=Acquire();
        if (File.Exists(State))
        {
            var prev=Parse(State);
            prev.Require(expected);
            if (!force && string.IsNullOrEmpty(expected) && !prev.Ended && (prev.moves.Count>0 || prev.chat.Count>0 || prev.HasApi))
                throw new GameError("in_progress","本局尚未结束。要另开新局请用 --room 新房间名，或确认后带 --at 当前版本。");
            if (prev.moves.Count>0 || prev.chat.Count>0 || prev.Ended || prev.HasApi)
            {
                Directory.CreateDirectory(Archive);
                string key=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
                Write(Path.Combine(Archive,key+".json"),prev.Record());
            }
        }
        Write(State,fresh);
        return fresh;
    }

    public DateTime Stamp() => File.GetLastWriteTimeUtc(State);

    // Each process gets its own live marker. Stale files after a killed process are
    // ignored by checking its PID and launch time. The marker has no game authority.
    public IDisposable Presence(string side) => new Marker(Folder,side);
    public bool Waiting(string side)
    {
        try
        {
            foreach(string f in Directory.GetFiles(Folder,"wait-"+side+"-*.live"))
            {
                var parts=Path.GetFileNameWithoutExtension(f).Split('-');
                if (parts.Length<4 || !int.TryParse(parts[2],out int id) || !long.TryParse(parts[3],out long t)) continue;
                try { using var p=Process.GetProcessById(id); if (!p.HasExited && p.StartTime.ToUniversalTime().Ticks==t) return true; }
                catch { }
                try { File.Delete(f); } catch { }
            }
        } catch { }
        return false;
    }

    sealed class Marker : IDisposable
    {
        readonly string path;
        public Marker(string dir,string side)
        {
            using var p=Process.GetCurrentProcess();
            path=Path.Combine(dir,$"wait-{side}-{p.Id}-{p.StartTime.ToUniversalTime().Ticks}.live");
            File.WriteAllText(path,"",Utf8);
        }
        public void Dispose() { try { File.Delete(path); } catch { } }
    }

    public Match Wait(Match first,string actor,string after,int seconds,out string ev)
    {
        var timer=Stopwatch.StartNew();
        using var presence=Presence(actor??"any");
        var g=first;
        DateTime stamp=DateTime.MinValue;
        int refresh=0;
        while (true)
        {
            if (g.Ended) { ev="game_over"; return g; }
            if (after!=null)
            {
                if (g.Token!=after) { ev="changed"; return g; }
            }
            else
            {
                if (first.id!=g.id || first.agent!=g.agent || first.redApi!=g.redApi || first.blackApi!=g.blackApi) { ev="new_game"; return g; }
                if (g.offer==Match.Other(actor)) { ev="draw_offer"; return g; }
                if (g.Position.Side==actor) { ev="turn"; return g; }
                if (g.ApiTurn!=null && (g.apiSession==null || !ApiHosting())) { ev="api_paused"; return g; }
                if (first.offer==actor && g.action=="draw_decline") { ev="draw_declined"; return g; }
                if (g.revision!=first.revision && g.action=="undo") { ev="undo"; return g; }
                if (g.Token!=first.Token && g.chat.Count>0 && g.chat[g.chat.Count-1].from!=actor &&
                    Json.Serialize(first.chat)!=Json.Serialize(g.chat)) { ev="message"; return g; }
            }
            if (seconds>0 && timer.Elapsed.TotalSeconds>=seconds)
            {
                // Do one final locked-writer-safe read to catch a move on the timeout boundary.
                var final=Read();
                if (final.Token!=g.Token) { g=final;continue; }
                ev="timeout"; return g;
            }
            var current=Stamp();
            if (current!=stamp || ++refresh>=12)
            {
                stamp=current; refresh=0;
                g=Read();
                continue;
            }
            Thread.Sleep(90);
        }
    }
}
