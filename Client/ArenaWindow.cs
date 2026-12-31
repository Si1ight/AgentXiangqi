using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

// The spectator never binds or writes to a regular Room, even when launched
// above the user's game. Only explicit local configuration can start programs.
sealed partial class ArenaWindow:Window
{
    const int W=1344,H=928;
    const int RX=788,RW=518;
    readonly Canvas page=new Canvas{Width=W,Height=H};
    readonly Grid root=new Grid();
    readonly TableBoard board=new TableBoard();
    readonly Canvas header=new Canvas(),card=new Canvas(),score=new Canvas(),panel=new Canvas(),runner=new Canvas();
    readonly List<FrameworkElement> locks=new List<FrameworkElement>();
    readonly DispatcherTimer tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(95)};
    readonly DispatcherTimer autoplay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(470)};
    TextBox cpu;
    TextBlock message;
    Btn go,autoShow,quick,fixture,configure,liveBtn,verifyBtn,browseBtn,next,prev,begin,end,playPause;
    Btn selectRed,selectBlack,swapBtn,resetBtn;
    string redFile="greedy",blackFile="search",configFile,folder;
    Contest preset;
    EventInfo info;
    ArenaStatus status;
    ScoreBook scores;
    Match review;
    int ply;
    int rowsAt=-1;
    bool showRecords,watch=true,swap,closed,busy,stopping;
    CancellationTokenSource stop;
    bool Running=>busy||status?.state=="running";
    bool Viewing=>review!=null;
    bool Following=>status!=null&&preset==null&&folder!=null&&!own;
    bool own;
    string cpuText="500";
    string lastWarning;
    string configDir=>configFile==null?Environment.CurrentDirectory:Path.GetDirectoryName(configFile);

    public ArenaWindow(string existing=null)
    {
        Title="象棋 · 算法赛";
        using(var ico=Resource("Seal.ico"))
            if(ico!=null)Icon=BitmapFrame.Create(ico,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.CanResize;
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(6),
            UseAeroCaptionButtons=false,GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(8)});
        var area=SystemParameters.WorkArea;
        double fit=Math.Min(1.12,Math.Min((area.Width-30)/W,(area.Height-34)/H));
        MinWidth=Math.Min(area.Width-8,886);MinHeight=Math.Min(area.Height-8,620);
        Width=Math.Max(MinWidth,Math.Min(area.Width-32,1560*fit));
        Height=Math.Max(MinHeight,H*fit);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=C("F7EFDE");
        Content=root;root.ClipToBounds=true;
        root.Children.Add(new Image{Source=Mist,Stretch=Stretch.Fill,IsHitTestVisible=false});
        root.Children.Add(new Border{Background=C("12FFF1D6"),IsHitTestVisible=false});
        TextOptions.SetTextFormattingMode(root,TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(root,TextRenderingMode.Grayscale);
        RenderOptions.SetBitmapScalingMode(root,BitmapScalingMode.HighQuality);
        root.Children.Add(new Viewbox{Stretch=Stretch.Uniform,Child=page});
        root.Children.Add(header);
        header.Height=72;header.VerticalAlignment=VerticalAlignment.Top;
        root.SizeChanged+=(_,__)=>ResizeTop(root.ActualWidth,root.ActualHeight);
        header.MouseLeftButtonDown+=(_,e)=>{
            if(e.OriginalSource!=header||!IsVisible)return;
            if(e.ClickCount==2)ToggleMax();
            else try{DragMove();}catch(InvalidOperationException){}
        };
        header.Background=Brushes.Transparent;
        StateChanged+=(_,__)=>ResizeTop(root.ActualWidth,root.ActualHeight);
        page.Art(8,70,774,835,d=>{
            for(int i=24;i>0;i--){double k=i*.74;
                d.DrawRoundedRectangle(C(i>12?"04281304":"07281304"),null,new Rect(30-k,26-k,714+2*k,788+2*k),14+k,14+k);}
        });
        page.Put(board,38,88,714,790);
        AutomationProperties.SetName(board,"算法赛观战棋盘");
        page.Put(runner,38,882,714,38);
        page.Put(card,RX,88,RW,184);
        page.Put(score,RX,289,RW,338);
        page.Put(panel,RX,644,RW,235);
        message=page.Write("",RX,891,RW,24,14,Muted,align:TextAlignment.Center);
        message.TextWrapping=TextWrapping.NoWrap;
        SetupReplayBar();
        if(existing!=null)Observe(existing);
        else ResetLobby();
        PreviewKeyDown+=Keys;
        tick.Tick+=(_,__)=>Refresh();
        autoplay.Tick+=(_,__)=>{if(review==null||ply>=review.moves.Count){StopPlayback();return;}Seek(ply+1,true);};
        Loaded+=(_,__)=>{tick.Start();Refresh();};
        Closing+=(_,e)=>{
            if(busy)
            {
                e.Cancel=true;
                if(!stopping&&MessageBox.Show(this,"这场比赛由本窗口启动。暂停并保留已完赛局后关闭吗？","象棋 · 算法赛",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                {closeAfter=true;Pause();}
            }
        };
        Closed+=(_,__)=>{closed=true;tick.Stop();autoplay.Stop();};
    }
    bool closeAfter;
    void ToggleMax()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
    void ResizeTop(double w,double h)
    {
        if(w<1||h<1)return;
        double f=Math.Min(w/W,h/H),span=w/f;
        page.VerticalAlignment=VerticalAlignment.Top;
        header.HorizontalAlignment=HorizontalAlignment.Left;
        header.Width=span;header.Height=72;
        header.LayoutTransform=new ScaleTransform(f,f);
        header.Children.Clear();
        header.Art(0,0,span,71,d=>{
            Seal.Draw(d,34,15,42);
            for(int i=0;i<2;i++)Glyph(d,"象棋"[i].ToString(),109+i*40,36,33,34,"282730",1);
            Line(d,P("A48763"),192,23,192,49);
            Label(d,"算 法 赛",260,37,Kai,24,Red,true);
            d.DrawRectangle(L(0,"00A07F51","85AF8E58","87B8935C","00AC8D60"),null,new Rect(12,70,span-24,1));
            Line(d,P("ABAB9268"),span-158,24,span-158,48);
        });
        double x=span-799;
        configure=header.Button(x,16,132,40,"载入赛制",ChooseConfig,"open",size:16,tip:"载入本地赛制 JSON，不执行程序");
        configure.IsEnabled=!Running;
        header.Button(x+140,16,132,40,"导出模板",Templates,"save",size:16);
        fixture=header.Button(x+280,16,128,40,"赛事档案",LoadEvent,"scroll",size:16,tip:"打开 results.json 或 event.json");
        fixture.IsEnabled=!Running;
        header.Button(x+416,16,125,40,"比赛规则",RulesHelp,"help",size:16);
        header.Button(x+546,16,82,40,"翻转",Flip,"flip",size:15);
        header.Button(span-145,14,43,45,null,()=>WindowState=WindowState.Minimized,"min","window",15,"最小化");
        header.Button(span-102,14,43,45,null,ToggleMax,WindowState==WindowState.Maximized?"restore":"max","window",15,"最大化或还原");
        header.Button(span-59,14,46,45,null,Close,"close","close",15,"关闭");
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(Keyboard.FocusedElement is TextBox)return;
        if(e.Key==Key.F1){RulesHelp();e.Handled=true;}
        if(e.Key==Key.F){Flip();e.Handled=true;}
        if(!Viewing)return;
        switch(e.Key)
        {
            case Key.Left:Seek(ply-1);break;
            case Key.Right:Seek(ply+1);break;
            case Key.Home:Seek(0);break;
            case Key.End:Seek(review.moves.Count);break;
            case Key.Escape:Follow();break;
            default:return;
        }
        e.Handled=true;
    }
    void Flip(){board.Flip=!board.Flip;board.InvalidateVisual();}
    void Notice(string text,bool error=false)
    {
        message.Text=text;message.Foreground=C(error?Red:Muted);
        message.ToolTip=text;message.IsHitTestVisible=true;
    }
    void Safe(Action action)
    {
        try{action();}catch(Exception e){Notice(e.Message,true);}
    }
    void RulesHelp()=>MessageBox.Show(this,
        "双方轮流执红黑，快速对战可单局或换边。胜 1 分，和 0.5 分，负 0 分。同分再比 SB、胜局数，仍相同则并列。\n\n"+
        "每步按 CPU 用时计费。超限或等待过久会由裁判随机走一步合法棋，被将军时也必须应将。错误回复和非法着法判负。启动另计时。\n\n"+
        "演示模式放慢手与手之间的间隔，快速模式直接结算。对局列表里点一局可复盘。← → 翻步，Esc 回到现场。\n\n"+
        "参赛程序拥有当前账户权限。只运行你信任的程序。点击“导出模板”获取脚本和赛制样例。完整协议见 AGENTS.md。",
        "象棋 · 比赛规则",MessageBoxButton.OK,MessageBoxImage.Information);

#if PREVIEW
    public void RenderPreview(string path,int w,int h)
    {
        ResizeTop(w,h);
        root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
        var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        target.Render(root);File.WriteAllBytes(path,Png(target));
    }
#endif
}
