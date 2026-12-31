using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Xiangqi;

sealed partial class ArenaWindow
{
    internal static void Exercise(Action<bool,string> ok)
    {
        static void Draw(ArenaWindow w,int width=1378,int height=850)
        {
            w.ResizeTop(width,height);
            var sz=new Size(width,height);
            w.root.Measure(sz);w.root.Arrange(new Rect(sz));w.root.UpdateLayout();
        }
        void Click(Btn b)
        {
            ok(b!=null&&b.IsEnabled,"enabled "+b?.Caption);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        void Pump(Func<bool> condition,string label)
        {
            var clock=Stopwatch.StartNew();
            var pump=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
            timer.Tick+=(_,__)=>{if(condition()||clock.Elapsed.TotalSeconds>45)pump.Continue=false;};
            timer.Start();Dispatcher.PushFrame(pump);timer.Stop();ok(condition(),label);
        }
        var window=new ArenaWindow();
        try
        {
            Draw(window,920,650);Draw(window,1600,920);
            ok(window.watch&&window.selectRed.IsEnabled&&window.selectBlack.IsEnabled&&!window.swap,"duel lobby");
            ok(window.board.Current.Fen==Board.Initial,"lobby position");
            Click(window.quick);Click(window.swapBtn);
            ok(!window.watch&&window.swap,"quick swap");
            window.cpu.Text="0";Click(window.go);
            ok(!window.Running&&window.message.Text.Contains("CPU"),"invalid CPU does not launch");
            var config=Contest.Demo();
            config.maxPly=6;
            window.SetupConfig(config,null);
            window.cpu.Text="250";
            Click(window.go);
            ok(!window.cpu.IsEnabled&&!window.resetBtn.IsEnabled,"freeze settings while running");
            Pump(()=>!window.Running,"finish round robin");
            Draw(window);
            ok(window.status?.state=="finished"&&window.status.completed==6&&window.info.cpuMs==250,"all results "+window.message.Text);
            Click(window.liveBtn);
            Draw(window);
            ok(window.Viewing&&window.ply==6&&window.review.moves.Count==6,"finished replay");
            Click(window.begin);
            ok(window.ply==0&&window.board.Current.Fen==Board.Initial,"jump start");
            Click(window.next);
            ok(window.ply==1&&window.board.Current.Fen==window.review.moves[0].fen,"one step");
            Click(window.prev);Click(window.end);Click(window.playPause);
            ok(window.autoplay.IsEnabled&&window.ply==0,"begin playback");
            Click(window.playPause);
            ok(!window.autoplay.IsEnabled,"pause playback");
            Click(window.liveBtn);
            ok(!window.Viewing&&window.board.Current.Fen==window.status.fen,"return to final");
            string saved=window.folder;
            var viewer=new ArenaWindow(saved);
            try
            {
                Draw(viewer);
                ok(viewer.Following&&!viewer.cpu.IsEnabled,"archive read only");
                viewer.showRecords=true;viewer.DrawScores();
                var recordBtn=((Canvas)viewer.list.Content).Children.OfType<Btn>().First();
                Click(recordBtn);Draw(viewer);
                ok(viewer.Viewing&&viewer.review.arena.game==6,"select recorded game");
                ok(Review.Verify(saved).completed==6,"replay all from GUI");
            }
            finally{viewer.Close();}
            window.ResetLobby();
            window.SetWatch(true);
            var small=Contest.Demo();small.maxPly=5;
            window.SetupConfig(small,null);
            Click(window.go);
            Pump(()=>{window.Refresh();return window.status?.ply>=1;},"first demonstration step");
            Click(window.go);
            Pump(()=>!window.Running,"stop cleanly");
            ok(window.status.state=="paused"&&window.status.completed==0&&!window.cpu.IsEnabled,"do not score an interrupted game");
            Click(window.quick);Click(window.go);
            Pump(()=>!window.Running,"resume after pause");
            ok(window.status.completed==6&&Review.Verify(window.folder).completed==6,"finish after resume");
            ok(File.Exists(Path.Combine(window.folder,"standings.csv"))&&window.folder!=saved,"distinct event directories");
            Console.WriteLine("PASS native tournament UI including quick, demo, pause, resume, archive and playback");
        }
        finally{window.stop?.Cancel();window.Close();}
    }
}
