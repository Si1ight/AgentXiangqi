using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Xiangqi;

// File-time ticks are 100 ns accounting units, not a precision guarantee.
// External runners use job totals. In-process baselines use only their search
// thread and never charge the spectator, export or model worker threads.
internal sealed class TurnClock
{
    readonly Func<long> read;
    readonly long start,limit;
    readonly int wall;
    readonly CancellationToken token;
    readonly Stopwatch watch;
    public long Ticks { get; private set; }
    public long Total=>start+Ticks;
    public int Elapsed => (int)Math.Min(int.MaxValue,Math.Ceiling(watch.Elapsed.TotalMilliseconds));

    [DllImport("kernel32.dll")]static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetThreadTimes(IntPtr thread,out long create,out long exit,out long kernel,out long user);
    static long Current()
    {
        if(!GetThreadTimes(GetCurrentThread(),out _,out _,out long kernel,out long user))throw new PlayerFault("protocol");
        return kernel+user;
    }
    public TurnClock(ScriptAgent script,int cpuMs,int wallMs,CancellationToken token,long accounted)
    {
        this.token=token;wall=wallMs;limit=(long)cpuMs*10000;
        read=script!=null?script.CpuTicks:Current;
        // Work after a player's previous reply is charged to that player's
        // next decision. Waiting for input does not consume process CPU.
        start=script==null?read():accounted;
        watch=Stopwatch.StartNew();
    }
    public void Check()
    {
        token.ThrowIfCancellationRequested();
        Ticks=Math.Max(0,read()-start);
        if(Ticks>limit)throw new PlayerFault("cpu_timeout");
        if(watch.Elapsed.TotalMilliseconds>wall)throw new PlayerFault("wall_timeout");
    }
    public int Slice()
    {
        Check();
        return Math.Max(1,Math.Min(5,Math.Min(wall-Elapsed,(int)((limit-Ticks)/10000))));
    }
    public void Finish()
    {
        watch.Stop();Check();
    }
}
