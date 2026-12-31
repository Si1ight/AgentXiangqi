using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Xiangqi;

// Local trusted programs only. A job provides lifetime management, NOT a sandbox.
// The interpreter is executed directly with an argv array, never through a shell.
internal sealed class ScriptAgent:IDisposable
{
    readonly Process process;
    readonly ProcessGroup group;
    const int Limit=4096;
    readonly BlockingCollection<string> requests=new BlockingCollection<string>(1);
    readonly BlockingCollection<object> answers=new BlockingCollection<object>(2);
    volatile bool stopping;
    int unexpected;
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);

    internal static string Quote(string arg)
    {
        var s=new StringBuilder("\"");
        int n=0;
        foreach(char c in arg)
        {
            if(c=='\\'){n++;continue;}
            if(c=='"')s.Append('\\',2*n+1);
            else s.Append('\\',n);
            n=0;s.Append(c);
        }
        return s.Append('\\',2*n).Append('"').ToString();
    }

    public ScriptAgent(Entrant e)
    {
        var info=new ProcessStartInfo{
            FileName=e.Exect,Arguments=string.Join(" ",e.args.Select(Quote)),WorkingDirectory=e.Working,
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardOutputEncoding=Utf8,StandardErrorEncoding=Utf8
        };
        // A minimal environment avoids accidentally exporting model API keys.
        var env=info.EnvironmentVariables;
        env.Clear();
        // Let PowerShell initialise its own module paths. A parent pwsh path
        // may shadow Windows PowerShell modules with incompatible versions.
        foreach(var key in new[]{"PATH","PATHEXT","SystemRoot","SystemDrive","WINDIR","TEMP","TMP","COMSPEC",
            "ProgramFiles","ProgramFiles(x86)","ProgramW6432","USERPROFILE","HOMEDRIVE","HOMEPATH","APPDATA",
            "LOCALAPPDATA","PROCESSOR_ARCHITECTURE","NUMBER_OF_PROCESSORS","DOTNET_ROOT","JAVA_HOME"})
        {
            var value=Environment.GetEnvironmentVariable(key);
            if(value!=null)env[key]=value;
        }
        env["PYTHONIOENCODING"]="utf-8";env["PYTHONUTF8"]="1";env["PYTHONUNBUFFERED"]="1";
        env["XQ_PROTOCOL"]=Contest.Protocol;
        group=new ProcessGroup();
        process=new Process{StartInfo=info};
        try
        {
            if(!process.Start())throw new PlayerFault("start_failed");
            group.Assign(process);
            var input=process.StandardInput.BaseStream;
            var output=process.StandardOutput.BaseStream;
            var error=process.StandardError.BaseStream;
            Background(()=>WriteLoop(input));
            Background(()=>ReadLoop(output));
            Background(()=>Drain(error));
        }
        catch{Dispose();throw;}
    }
    static void Background(ThreadStart work)=>new Thread(work){IsBackground=true}.Start();
    void Publish(object answer)
    {
        if(!stopping&&!answers.TryAdd(answer))Interlocked.Exchange(ref unexpected,1);
    }
    void WriteLoop(Stream sink)
    {
        try
        {
            foreach(var line in requests.GetConsumingEnumerable())
            {
                if(stopping)return;
                byte[] data=Utf8.GetBytes(line+"\n");
                sink.Write(data,0,data.Length);sink.Flush();
            }
        }
        catch(Exception){Publish(new PlayerFault("no_response"));}
    }
    void ReadLoop(Stream source)
    {
        try
        {
            var bytes=new byte[Limit];int used=0;
            var block=new byte[1024];
            while(!stopping)
            {
                int n=source.Read(block,0,block.Length);
                if(n==0){Publish(new PlayerFault(used>0?"bad_output":"no_response"));return;}
                for(int i=0;i<n;i++)
                {
                    byte b=block[i];
                    if(b==10)
                    {
                        Publish(Utf8.GetString(bytes,0,used).TrimEnd('\r'));
                        used=0;
                        if(Volatile.Read(ref unexpected)!=0)return;
                    }
                    else if(used==Limit){Publish(new PlayerFault("bad_output"));return;}
                    else bytes[used++]=b;
                }
            }
        }
        catch(DecoderFallbackException){Publish(new PlayerFault("bad_output"));}
        catch(Exception){Publish(new PlayerFault("no_response"));}
    }
    static void Drain(Stream source)
    {
        try{var block=new byte[4096];while(source.Read(block,0,block.Length)>0){}}
        catch(Exception){ }
    }

    // Recognize exactly an object with {id,ready:true} or {id,move:string}.
    // Both field orders and JSON string escapes are supported. No duplicate
    // fields or deserialization of arbitrary nested participant data.
    internal static Dictionary<string,object> Parse(string text)
    {
        int i=0;
        void Skip(){while(i<text.Length&&" \t\r".IndexOf(text[i])>=0)i++;}
        void Need(char c){Skip();if(i>=text.Length||text[i++]!=c)throw new PlayerFault("bad_output");}
        string Word()
        {
            Skip();int begin=i;
            Need('"');
            while(i<text.Length)
            {
                char c=text[i++];
                if(c=='"')return Room.Json.Deserialize<string>(text.Substring(begin,i-begin));
                if(c<32)throw new PlayerFault("bad_output");
                if(c=='\\')
                {
                    if(i==text.Length||"\"\\/bfnrtu".IndexOf(text[i])<0)throw new PlayerFault("bad_output");
                    i++;
                }
            }
            throw new PlayerFault("bad_output");
        }
        try
        {
            var obj=new Dictionary<string,object>();
            Need('{');
            for(int j=0;j<2;j++)
            {
                if(j==1)Need(',');
                string key=Word();
                Need(':');Skip();
                if(key=="ready"&&i+4<=text.Length&&text.Substring(i,4)=="true"){i+=4;obj.Add(key,true);}
                else if(key=="id"||key=="move")obj.Add(key,Word());
                else throw new PlayerFault("bad_output");
            }
            Need('}');Skip();
            if(i!=text.Length)throw new PlayerFault("bad_output");
            return obj;
        }
        catch(PlayerFault){throw;}
        catch(Exception){throw new PlayerFault("bad_output");}
    }
    public long CpuTicks()=>group.Used();
    public Dictionary<string,object> Exchange(string prompt,string id,Stopwatch clock,int limit,CancellationToken cancel,TurnClock budget=null)
    {
        cancel.ThrowIfCancellationRequested();
        if(Volatile.Read(ref unexpected)!=0)throw new PlayerFault("bad_output");
        if(!requests.TryAdd(prompt))throw new PlayerFault("protocol");
        object answer;
        if(budget==null)
        {
            int left=(int)Math.Ceiling(limit-clock.Elapsed.TotalMilliseconds);
            if(left<=0||!answers.TryTake(out answer,left,cancel)||clock.Elapsed.TotalMilliseconds>limit)
                throw new PlayerFault("timeout");
        }
        else
        {
            while(!answers.TryTake(out answer,budget.Slice(),cancel)){}
            budget.Finish();
        }
        if(answer is PlayerFault fault)throw fault;
        if(Volatile.Read(ref unexpected)!=0)throw new PlayerFault("bad_output");
        var obj=Parse((string)answer);
        if(!obj.TryGetValue("id",out object ticket)||!id.Equals(ticket))throw new PlayerFault("wrong_id");
        return obj;
    }
    public void Dispose()
    {
        if(stopping)return;
        stopping=true;
        requests.CompleteAdding();
        // Closing the group terminates the runner and its ordinary descendants,
        // even if a full stdin pipe was blocking the writer thread.
        group.Dispose();
        try{if(!process.HasExited&&!process.WaitForExit(300))process.Kill();process.WaitForExit(800);}catch{}
        try{process.StandardInput.Close();}catch{}
        try{process.StandardOutput.Close();process.StandardError.Close();}catch{}
        process.Dispose();
    }

    // Windows extended job limit data (JOBOBJECT_EXTENDED_LIMIT_INFORMATION).
    sealed class ProcessGroup:IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Basic
        {
            public long PerProcess,PerJob;
            public uint Flags;
            public UIntPtr WorkingMin,WorkingMax;
            public uint Count;
            public UIntPtr Mask;
            public uint Priority,Scheduling;
        }
        [StructLayout(LayoutKind.Sequential)] struct Extended
        {
            public Basic Limits;
            public ulong Reads,Writes,Other,ReadBytes,WriteBytes,OtherBytes;
            public UIntPtr ProcMemory,JobMemory,PeakProcess,PeakJob;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateJobObject(IntPtr attributes,string name);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(
            SafeFileHandle job,int kind,ref Extended data,int bytes);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(SafeFileHandle job,IntPtr proc);
        [StructLayout(LayoutKind.Sequential)] struct Accounting
        {
            public long User,Kernel,PeriodUser,PeriodKernel;
            public uint Faults,Processes,Active,Terminated;
        }
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool QueryInformationJobObject(SafeFileHandle group,int kind,out Accounting info,int size,IntPtr returned);
        readonly SafeFileHandle handle;
        public long Used()
        {
            if(!QueryInformationJobObject(handle,1,out Accounting stats,Marshal.SizeOf(typeof(Accounting)),IntPtr.Zero))
                throw new PlayerFault("protocol");
            return stats.Kernel+stats.User;
        }
        public ProcessGroup()
        {
            handle=CreateJobObject(IntPtr.Zero,null);
            var data=new Extended{Limits=new Basic{Flags=0x2000}};
            if(handle.IsInvalid||!SetInformationJobObject(handle,9,ref data,Marshal.SizeOf(typeof(Extended))))
            {handle.Dispose();throw new GameError("job","无法创建选手进程组。");}
        }
        public void Assign(Process p)
        {
            if(!AssignProcessToJobObject(handle,p.Handle))throw new PlayerFault("start_failed");
        }
        public void Dispose()=>handle.Dispose();
    }
}
