using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

sealed partial class ArenaWindow
{
    void ResetState()
    {
        StopPlayback();
        lastWarning=null;folder=null;info=null;status=null;review=null;scores=null;
        rowsAt=-1;showRecords=false;own=false;stopping=false;
        firstRed=0;firstBlack=1;
        if(preset!=null)
        {
            var first=new EventInfo{names=PreviewNames(),cycles=preset.cycles,openings=preset.openings,single=preset.single,seed=preset.seed}.Schedule()[0];
            firstRed=first.red;firstBlack=first.black;
        }
        board.Setup(Board.Read(preset?.openings[0]??Board.Initial),null,false);
    }
    void ResetLobby()
    {
        preset=null;configFile=null;redFile="greedy";blackFile="search";swap=false;
        ResetState();DrawCard();DrawScores();DrawPanel();
        Notice("点击红黑两席选择脚本，或直接试跑内置算法");
    }
    void SetupConfig(Contest rules,string path)
    {
        preset=rules;configFile=path;cpuText=preset.cpuMs.ToString();
        ResetState();DrawCard();DrawScores();DrawPanel();
        Notice(preset.External?"赛制含外部选手。开赛前请确认程序来源。":"同一开局交换红黑，按积分排名");
    }
    void Observe(string path)
    {
        var next=ArenaFiles.Read<EventInfo>(path,"event.json");next.Check();
        var snap=ArenaFiles.Status(path);
        var results=ArenaFiles.Read<ScoreBook>(path,"results.json");
        preset=null;configFile=null;ResetState();
        folder=path;info=next;status=snap;scores=results;cpuText=info.cpuMs.ToString();watch=snap.delayMs>0;
        DrawPanel();DrawCard();DrawScores();Follow();
        Notice("观赛模式   ·   点击对局记录可查看每步用时");
    }

    Contest CurrentRules()
    {
        if(!int.TryParse(cpu.Text,out int ms)||ms<1||ms>600000)
            throw new GameError("bad_time","每步 CPU 请输入 1 至 600000 之间的整数毫秒。");
        var rules=preset??Contest.Duel(redFile,blackFile,swap);
        if(preset==null)
        {
            if(Bots.Known(redFile)&&redFile!=blackFile)rules.players[0].name=ShortName(redFile);
            if(Bots.Known(blackFile)&&redFile!=blackFile)rules.players[1].name=ShortName(blackFile);
        }
        rules.cpuMs=ms;rules.Validate(configDir,false);
        return rules;
    }
    bool Trust(Contest rules)
    {
        if(!rules.External)return true;
        string description=string.Join("\n\n",rules.players.Where(p=>p.External).Select(p=>
            p.name+"    "+ScriptAgent.Quote(p.program)+" "+string.Join(" ",p.args.Select(ScriptAgent.Quote))));
        // The actual commands can be longer than a system message box. Make all
        // arguments available before the user explicitly approves this local run.
        var dialog=new Window{Owner=this,Title="确认参赛程序",Background=C("FAF1DF"),
            WindowStartupLocation=WindowStartupLocation.CenterOwner,WindowStyle=WindowStyle.ToolWindow,
            ShowInTaskbar=false,Width=Math.Min(650,SystemParameters.WorkArea.Width-40),
            Height=Math.Min(455,SystemParameters.WorkArea.Height-40),MinWidth=414,MinHeight=306,
            FontFamily=new FontFamily(Sans),FontSize=15};
        var dock=new DockPanel{Margin=new Thickness(22)};
        dialog.Content=dock;
        var text=new TextBlock{Text="外部选手具有当前 Windows 账户的权限。请核对文件来源和以下启动参数，只运行可信代码。陌生投稿请放在隔离环境中。",
            Foreground=C(Red),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,15)};
        DockPanel.SetDock(text,Dock.Top);dock.Children.Add(text);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};
        DockPanel.SetDock(actions,Dock.Bottom);dock.Children.Add(actions);
        var cancel=new Btn{Caption="取消",Kind="outline",Size=16,Width=120,Height=43,IsCancel=true};
        var yes=new Btn{Caption="信任并开赛",Kind="primary",Size=18,Width=153,Height=43,Margin=new Thickness(14,0,0,0)};
        yes.Click+=(_,__)=>dialog.DialogResult=true;
        cancel.Click+=(_,__)=>dialog.DialogResult=false;
        actions.Children.Add(cancel);actions.Children.Add(yes);
        dock.Children.Add(new TextBox{Text=description,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Padding=new Thickness(12),Background=C("FFFAEF"),Foreground=C(Dark),BorderBrush=C(Fine),FontFamily=new FontFamily(Mono)});
        dialog.Loaded+=(_,__)=>cancel.Focus();
        return dialog.ShowDialog()==true;
    }
    async void Launch()
    {
        if(Running)return;
        try
        {
            var rules=CurrentRules();
            bool resume=own&&folder!=null&&status?.state is "paused" or "interrupted";
            if(!Trust(rules))return;
            rules.Validate(configDir);
            string path=resume?folder:ArenaFiles.DefaultOutput();
            busy=true;stopping=false;
            if(!resume){ResetState();DrawCard();DrawScores();}
            own=true;ControlState();
            folder=path;
            stop=new CancellationTokenSource();
            var token=stop.Token;
            int delay=watch?420:0;
            Notice(watch?"正在演示   ·   两步之间的展示时间不计入选手用时":"快速计算中   ·   逐局更新比分");
            var result=await Task.Run(()=>{
                var eventRunner=new Tournament(rules,path,true){DelayMs=delay};
                return eventRunner.Run(resume,0,token);
            });
            if(closed)return;
            scores=result;
            Refresh(true);
            Notice(result.total==result.completed?"比赛结束   ·   对局记录可复盘，结果目录内有积分表":"已暂停   ·   继续时从首个未完赛对局开始");
        }
        catch(Exception e)
        {
            if(folder!=null&&!File.Exists(Path.Combine(folder,"event.json")))folder=null;
            Notice(e.Message,true);
        }
        finally
        {
            if(stop!=null){stop.Dispose();stop=null;}
            busy=false;stopping=false;
            if(!closed)
            {
                ControlState();
                if(closeAfter){closeAfter=false;Close();}
            }
        }
    }
    void Pause()
    {
        if(stopping)return;
        try
        {
            if(stop!=null)stop.Cancel();
            else
            {
                if(MessageBox.Show(this,"请求外部裁判暂停这场比赛？已完赛棋谱会保留。","象棋 · 算法赛",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                ArenaFiles.Stop(folder);
            }
            stopping=true;
            Notice("正在结束选手进程，保留所有已完赛对局…");
            ControlState();
        }
        catch(Exception e){Notice(e.Message,true);}
    }
    DateTime lastRefresh;
    void Refresh(bool force=false)
    {
        if(folder==null||closed)return;
        if(!force&&!Running&&DateTime.UtcNow-lastRefresh<TimeSpan.FromSeconds(1))return;
        lastRefresh=DateTime.UtcNow;
        var path=Path.Combine(folder,"status.json");
        if(!File.Exists(path))return;
        try
        {
            var s=ArenaFiles.Status(folder);
            if(!force&&status?.at==s.at&&status.state==s.state)return;
            if(info==null){info=ArenaFiles.Read<EventInfo>(folder,"event.json");info.Check();}
            bool newResult=s.completed!=rowsAt||s.state!=status?.state||force;
            if(newResult)scores=ArenaFiles.Read<ScoreBook>(folder,"results.json");
            var old=status;status=s;
            if(!Viewing)
            {
                bool motion=watch&&!force&&old!=null&&old.number==s.number&&s.ply==old.ply+1;
                ShowSnapshot(motion);
                DrawCard();
            }
            if(!busy&&s.state!="running")stopping=false;
            if(newResult)DrawScores(true);
            ControlState();
            lastWarning=null;
        }
        catch(Exception e)
        {
            if(lastWarning!=e.Message)
            {lastWarning=e.Message;Notice("读比赛时遇到问题，正在重试。"+e.Message,true);}
        }
    }
    void ShowSnapshot(bool motion)
    {
        var s=status;
        var b=Board.Read(s?.fen??info?.openings[0]??Board.Initial,false);
        board.Setup(b,s?.last==null?null:Move.Parse(s.last),false,motion);
    }
    void Replay(int number)
    {
        if(folder==null||info==null)return;
        var plan=info.Schedule();
        if(number<1||number>plan.Count)return;
        var g=Review.Game(folder,info,plan[number-1],out _);
        StopPlayback();review=g;
        Seek(g.moves.Count);
        DrawScores(true);
        Notice("← → 翻步   ·   Home 回到开局   ·   Esc 退出复盘");
    }
    void Seek(int at,bool play=false)
    {
        if(!Viewing)return;
        if(!play)StopPlayback();
        int old=ply;
        ply=Math.Max(0,Math.Min(at,review.moves.Count));
        Ply step=ply==0?null:review.moves[ply-1];
        board.Setup(Board.Read(review.FenAt(ply),false),step?.Mark,false,ply==old+1);
        DrawCard();
        if(ply==review.moves.Count)StopPlayback();
        ReplayControls();
    }
    void TogglePlayback()
    {
        if(!Viewing)return;
        if(autoplay.IsEnabled)StopPlayback();
        else{if(ply>=review.moves.Count)Seek(0);autoplay.Start();}
        ReplayControls();
    }
    void StopPlayback(){autoplay.Stop();}
    void Follow()
    {
        StopPlayback();review=null;
        ShowSnapshot(false);DrawCard();DrawScores(true);ReplayControls();
        if(status!=null)Notice(status.state=="running"?"现场观战中":"点击对局记录中的任意一局即可复盘");
    }
}
