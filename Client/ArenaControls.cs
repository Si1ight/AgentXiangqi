using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

sealed partial class ArenaWindow
{
    void SetupReplayBar()
    {
        runner.Art(0,0,714,38,d=>d.DrawRoundedRectangle(C("DEFFF7E6"),P("BE9F73"),new Rect(0,0,714,38),7,7));
        begin=runner.Button(5,0,42,38,"",()=>Seek(0),"first",tip:"回到开局");
        prev=runner.Button(48,0,42,38,"",()=>Seek(ply-1),"left",tip:"上一步");
        playPause=runner.Button(92,0,42,38,"",TogglePlayback,"play",tip:"播放或暂停棋谱");
        next=runner.Button(136,0,42,38,"",()=>Seek(ply+1),"right",tip:"下一步");
        end=runner.Button(180,0,42,38,"",()=>Seek(review?.moves.Count??0),"last",tip:"终局");
        runner.Art(234,0,325,38,d=>{
            int n=review?.moves.Count??status?.ply??0;
            string text=Viewing?$"复盘    {ply} / {n} 步":status==null?"选择选手后开始比赛":
                status.state=="running"?"现场观战   ·   第 "+Math.Max(1,status.number)+" 局":n+" 步   ·   "+(status.state=="finished"?"比赛结束":"赛事暂停");
            Label(d,text,163,19,Sans,14,Muted);
        });
        liveBtn=runner.Button(566,0,144,38,"回到现场",()=>Safe(()=>{
            if(Viewing)Follow();
            else if(status?.completed>0)Replay(status.completed);
        }),"redo",size:15);
        liveBtn.ColorOverride=Indigo;
    }
    void ReplayControls()
    {
        begin.IsEnabled=prev.IsEnabled=Viewing&&ply>0;
        next.IsEnabled=end.IsEnabled=Viewing&&ply<review.moves.Count;
        playPause.IsEnabled=Viewing&&review.moves.Count!=0;
        playPause.Mark=autoplay.IsEnabled?"pause":"play";
        playPause.InvalidateVisual();
        liveBtn.IsEnabled=Viewing||status?.completed>0;
        liveBtn.Caption=Viewing?"退出复盘":"复盘上局";
        foreach(var element in runner.Children.OfType<Art>())element.InvalidateVisual();
    }
    void DrawPanel()
    {
        panel.Children.Clear();locks.Clear();
        panel.Art(0,0,RW,235,d=>{
            Sheet(d,RW,235);Divider(d,16,49,RW-32);
            Line(d,P("D1B990"),256,119,256,147);
        });
        bool spectator=Following;
        string name=spectator?"赛事档案":preset==null?"双脚本对战":"赛制设置";
        One(panel,name,19,12,170,18,Dark,true);
        resetBtn=panel.Button(355,4,145,41,preset==null&&!spectator?"试跑循环赛":"双脚本对战",()=>{
            if(preset==null&&!Following)SetupConfig(Contest.Demo(),null);
            else ResetLobby();
        },"redo",size:14);
        resetBtn.ColorOverride=Indigo;locks.Add(resetBtn);
        if(preset==null&&!spectator)
        {
            selectRed=panel.Button(19,61,232,43,"",()=>ChooseFile(true),kind:"option",size:15);
            selectBlack=panel.Button(265,61,234,43,"",()=>ChooseFile(false),kind:"option",size:15);
            locks.Add(selectRed);locks.Add(selectBlack);
            Slot(redFile,selectRed,true);Slot(blackFile,selectBlack,false);
        }
        else
        {
            selectRed=selectBlack=null;
            string text=spectator?status.title+"    ·    "+info.names.Length+" 名选手":
                preset.title+"    ·    "+preset.players.Length+" 名选手    ·    "+preset.openings.Length+" 个开局";
            One(panel,text,21,69,350,16,Indigo,true);
            var cfg=panel.Button(385,61,113,41,spectator?"选择赛事":"选择赛制",spectator?LoadEvent:ChooseConfig,"open","outline",14);
            locks.Add(cfg);
        }
        One(panel,"每步 CPU",21,123,82,15,Muted,true);
        cpu=panel.Put(new TextBox{
            Text=cpuText,MaxLength=6,FontFamily=new FontFamily(Mono),FontSize=18,
            Background=C("FFFDF5"),Foreground=C(Indigo),BorderBrush=C("C6AA79"),
            SelectionBrush=C(Indigo),BorderThickness=new Thickness(1),TextAlignment=TextAlignment.Center,
            VerticalContentAlignment=VerticalAlignment.Center,ToolTip="每步累计 CPU 毫秒。建议从 100 到 500 ms 起试。"
        },109,116,88,36);
        AutomationProperties.SetName(cpu,"每步 CPU 毫秒");
        cpu.TextChanged+=(_,__)=>cpuText=cpu.Text;
        locks.Add(cpu);
        One(panel,"ms",207,122,38,16,Muted);
        autoShow=panel.Button(273,114,105,39,"演示",()=>SetWatch(true),"play","option",15);
        quick=panel.Button(389,114,110,39,"快速",()=>SetWatch(false),"terminal","option",15);
        locks.Add(autoShow);locks.Add(quick);
        swapBtn=panel.Button(19,169,155,50,"交换红黑",ToggleSwap,"flip","option",16);
        locks.Add(swapBtn);
        go=panel.Button(188,169,311,50,"开始比赛",MainAction,"cup","primary",21);
        SetWatch(watch);
        ControlState();
    }
    static void Slot(string file,Btn button,bool red)
    {
        string name=Bots.Known(file)?ShortName(file):Path.GetFileName(file);
        if(name.Length>9)name=name.Substring(0,8)+"…";
        button.Caption=(red?"红  ·  ":"黑  ·  ")+name+(Bots.Known(file)?"（内置）":"");
        button.ColorOverride=red?Red:Indigo;button.Mark="open";
        button.ToolTip=Bots.Known(file)?"点击选择参赛程序":file;
        AutomationProperties.SetName(button,(red?"选择红方脚本 ":"选择黑方脚本 ")+name);
    }
    void SetWatch(bool on)
    {
        watch=on;autoShow.Chosen=on;quick.Chosen=!on;autoShow.InvalidateVisual();quick.InvalidateVisual();
    }
    void ToggleSwap()
    {
        if(Following||preset!=null||own&&status?.state is "paused" or "interrupted"){ResetLobby();return;}
        swap=!swap;ControlState();DrawCard();
    }
    void ControlState()
    {
        bool run=Running,view=Following;
        foreach(var element in locks)element.IsEnabled=!run;
        if(configure!=null)configure.IsEnabled=fixture.IsEnabled=!run;
        if(view)cpu.IsEnabled=autoShow.IsEnabled=quick.IsEnabled=false;
        bool resume=own&&folder!=null&&status?.state is "paused" or "interrupted";
        swapBtn.Chosen=!view&&preset==null&&swap&&!resume;
        swapBtn.Caption=view||preset!=null||resume?"新建对战":swap?"换边两局":"单局对战";
        swapBtn.Mark=view||preset!=null||resume?"new":"flip";
        swapBtn.InvalidateVisual();
        if(resume)
        {
            cpu.IsEnabled=false;
            if(selectRed!=null){selectRed.IsEnabled=selectBlack.IsEnabled=false;}
        }
        go.Caption=stopping?"正在暂停":run?"暂停比赛":resume?"继续比赛":view?"查看比赛目录":status!=null?"再赛一场":"开始比赛";
        go.Mark=run?"pause":view?"open":"cup";go.IsEnabled=!stopping;
        go.InvalidateVisual();
        if(verifyBtn!=null)verifyBtn.IsEnabled=folder!=null&&!run;
        if(browseBtn!=null)browseBtn.IsEnabled=folder!=null;
        ReplayControls();
    }
    void MainAction()
    {
        if(Running){Pause();return;}
        if(Following){RevealFolder();return;}
        Launch();
    }
    void ChooseFile(bool red)=>Safe(()=>{
        var select=new OpenFileDialog{Title=red?"选择红方脚本或选手程序":"选择黑方脚本或选手程序",
            Filter="参赛脚本与程序|*.py;*.js;*.cjs;*.mjs;*.ps1;*.exe|Python|*.py|JavaScript|*.js;*.cjs;*.mjs|Windows 程序|*.exe|PowerShell|*.ps1"};
        if(select.ShowDialog(this)!=true)return;
        if(red)redFile=select.FileName;else blackFile=select.FileName;
        ResetState();
        DrawPanel();DrawCard();DrawScores();
        Notice("已选"+(red?"红":"黑")+"方。程序会在你确认开赛后启动。");
    });
    void ChooseConfig()=>Safe(()=>{
        var select=new OpenFileDialog{Title="载入比赛配置",Filter="本地赛制|*.json"};
        if(select.ShowDialog(this)==true)SetupConfig(Contest.Read(select.FileName,false),select.FileName);
    });
    void LoadEvent()=>Safe(()=>{
        var select=new OpenFileDialog{Title="在比赛目录选择 event.json 或 results.json",
            Filter="赛事档案|event.json;results.json;status.json|JSON 文件|*.json"};
        if(select.ShowDialog(this)==true)Observe(Path.GetDirectoryName(select.FileName));
    });
    void Templates()=>Safe(()=>{
        var select=new SaveFileDialog{Title="指定新建的模板文件夹名",FileName="象棋参赛模板",AddExtension=false,Filter="新建文件夹|*.*"};
        if(select.ShowDialog(this)!=true)return;
        Starter.Create(select.FileName);
        OpenFolder(select.FileName);
        Notice("模板已导出。修改选手算法后可直接对战。");
    });
    static void OpenFolder(string name)
    {
        if(!Directory.Exists(name))throw new GameError("not_found","目录暂时不可用。");
        using var process=Process.Start(new ProcessStartInfo("explorer.exe",ScriptAgent.Quote(Path.GetFullPath(name))){UseShellExecute=false});
    }
    void RevealFolder()=>Safe(()=>OpenFolder(folder));
    async void Verify()
    {
        string here=folder;
        if(here==null||Running)return;
        verifyBtn.IsEnabled=false;
        Notice("正在逐步重放所有已完成的比赛…");
        try
        {
            var book=await Task.Run(()=>Review.Verify(here));
            if(folder==here)Notice("验算通过   ·   "+book.completed+" 局棋谱、积分和 CSV 一致");
        }
        catch(Exception e){if(folder==here)Notice(e.Message,true);}
        finally{if(!closed&&folder==here)verifyBtn.IsEnabled=!Running;}
    }
}
