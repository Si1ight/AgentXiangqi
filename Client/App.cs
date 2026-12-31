using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Xiangqi;

static class Program
{
    [STAThread] static void Main(string[] args)
    {
        try
        {
            string which="main";
            int arg=Array.IndexOf(args,"--room");
            if (arg>=0 && arg<args.Length-1) which=args[arg+1];
#if PREVIEW
            if(args.Contains("--render"))Environment.SetEnvironmentVariable("XQ_HOME",
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-data"));
#endif
            var app=new Application();
            int arena=Array.IndexOf(args,"--arena");
            if(arena>=0)
            {
                string folder=arena+1<args.Length?args[arena+1]:null;
                var league=new ArenaWindow(folder);
#if PREVIEW
                if(args.Contains("--render"))
                {
                    int k=Array.IndexOf(args,"--render");
                    league.RenderPreview(args[k+1],int.Parse(args[k+2]),int.Parse(args[k+3]));
                    return;
                }
#endif
                int signal=Array.IndexOf(args,"--signal");
                if(signal>=0&&signal+1<args.Length&&Guid.TryParseExact(args[signal+1],"N",out var guid))
                    league.ContentRendered+=(_,__)=>{
                        try{using var gate=EventWaitHandle.OpenExisting(@"Local\Xiangqi.ArenaReady."+guid.ToString("N"));gate.Set();}
                        catch(WaitHandleCannotBeOpenedException){}
                    };
                app.Run(league);return;
            }
            var room=new Room(which);
#if PREVIEW
            if (args.Contains("--render"))
            {
                var sample=new Desk(room);
                int i=Array.IndexOf(args,"--render");
                sample.RenderPreview(args[i+1],int.Parse(args[i+2]),int.Parse(args[i+3]),args.Length>i+4?args[i+4]:"");
                return;
            }
#endif
            var name="Local\\Xiangqi.Desktop."+room.Name;
            using var mutex=new Mutex(true,name,out bool own);
            using var wake=new EventWaitHandle(false,EventResetMode.AutoReset,name+".Show");
            if(!own) { wake.Set(); return; }
            var win=new Desk(room);
            var watch=ThreadPool.RegisterWaitForSingleObject(wake,(_,__)=>win.Dispatcher.BeginInvoke(new Action(()=>{
                if (win.WindowState==WindowState.Minimized) win.WindowState=WindowState.Normal;
                win.Show(); win.Activate();
            })),null,Timeout.Infinite,false);
            app.Run(win);
            watch.Unregister(null); mutex.ReleaseMutex();
        }
        catch(Exception ex)
        {
#if PREVIEW
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-error.txt"),ex.ToString());
            Environment.ExitCode=1;
#else
            MessageBox.Show("无法打开棋桌。"+Environment.NewLine+ex.Message,"象棋",MessageBoxButton.OK,MessageBoxImage.Error);
#endif
        }
    }
}

sealed class Preferences
{
    public bool Sound=true,Coordinates=true,Hints=true,Motion=true;
    static string PathName=>Path.Combine(Room.Base,"settings.json");
    public static Preferences Read()
    {
        try { return Room.Json.Deserialize<Preferences>(File.ReadAllText(PathName))??new Preferences(); }
        catch { return new Preferences(); }
    }
    public void Save()
    {
        try { File.WriteAllText(PathName,Room.Json.Serialize(this),Room.Utf8); } catch { }
    }
}
