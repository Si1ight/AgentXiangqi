using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

sealed partial class Desk : Window
{
    const double BaseH=906,BaseW=1200,GameW=1128,SideW=374;
    readonly Room room;
    Match game;
    readonly Preferences prefs=Preferences.Read();
    readonly Grid root=new Grid();
    readonly Canvas deck=new Canvas(), table=new Canvas(), side=new Canvas(), heading=new Canvas();
    readonly TableBoard board=new TableBoard();
    readonly DispatcherTimer poll=new DispatcherTimer(), toastTime=new DispatcherTimer();
    DateTime stamp;
    bool waiting,chat,unread,changing,seenAgent;
    int view=-1,pulse;
    TextBlock warning;
    int Count => view<0?game.moves.Count:view;
    bool Review => view>=0;
    bool Playable => !Review && !game.Ended && game.IsHuman(game.Position.Side);
    bool Both => game.Watching;
    bool Local => game.TwoHumans;
    bool DualAgents=>game.agent=="both";
    string MySide => Local?game.Position.Side:game.Human;
    double span=BaseW,stageHeight=BaseH;
    Art matchCard,access;
    Btn undo,draw,resign;
    Canvas toast,modal;
    Action onEnter;
    bool Connected => seenAgent || game.moves.Any(p=>game.IsAgent(p.side)) || game.chat.Any(n=>game.IsAgent(n.from))
        || game.IsAgent("red")&&game.redName!="Agent" || game.IsAgent("black")&&game.blackName!="Agent";

    public Desk(Room current)
    {
        room=current; game=room.Read(); stamp=room.Stamp();
        Title="象棋"+(room.Name=="main"?"":"  /  "+room.Name);
        using (var ico=Resource("Seal.ico"))
            if (ico!=null) Icon=BitmapFrame.Create(ico,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.CanResize;
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(6),
            UseAeroCaptionButtons=false,GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(8)});
        Background=C("F7EFDE");
        var area=SystemParameters.WorkArea;
        double fit=Math.Min(1.09,Math.Min((area.Width-42)/BaseW,(area.Height-42)/BaseH));
        MinWidth=Math.Min(area.Width-8,860); MinHeight=Math.Min(area.Height-8,612);
        Width=Math.Max(MinWidth,Math.Min(area.Width-42,1580*fit));Height=Math.Max(MinHeight,BaseH*fit);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Content=root;
        root.ClipToBounds=true;
        root.Children.Add(new Image{ Source=Mist,Stretch=Stretch.Fill,IsHitTestVisible=false });
        root.Children.Add(new Border{ Background=C("0AF4F1DF"),IsHitTestVisible=false });
        TextOptions.SetTextFormattingMode(root,TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(root,TextRenderingMode.Grayscale);
        RenderOptions.SetBitmapScalingMode(root,BitmapScalingMode.HighQuality);
        deck.Height=BaseH; deck.Width=BaseW;
        deck.HorizontalAlignment=HorizontalAlignment.Center;
        deck.VerticalAlignment=VerticalAlignment.Center;
        root.Children.Add(deck);
        deck.Put(heading,0,0,span,76);
        deck.Put(table,0,85,GameW,790);
        table.Art(-30,-16,774,850,d=>{
            for(int i=26;i>0;i--)
            {
                double k=i*.76;
                d.DrawRoundedRectangle(C(i>12?"04281304":"07281304"),null,new Rect(30-k,25-k,714+2*k,788+2*k),14+k,14+k);
            }
        });
        table.Put(board,0,0,714,790);
        table.Put(side,754,0,SideW,790);
        board.Coordinates=prefs.Coordinates; board.ShowMoves=prefs.Hints;
        board.Flip=game.Human=="black";
        board.Commit=m=>{if(Playable)Change(g=>{if(g.IsHuman(g.Position.Side))g.Play(m.ToString(),g.Position.Side);});};
        board.Pick=()=>Sound("Pick"); board.Selection=_=>matchCard?.InvalidateVisual();
        board.Notify=Toast;
        BuildHeader(); BuildSide(); RefreshBoard();
        root.SizeChanged+=(_,__)=>ResizeStage(root.ActualWidth,root.ActualHeight);
        StateChanged+=(_,__)=>BuildHeader();
        PreviewKeyDown+=Keys;
        poll.Interval=TimeSpan.FromMilliseconds(165);
        poll.Tick+=(_,__)=>Poll();
        Loaded+=(_,__)=>{poll.Start(); Poll();};
        Closed+=(_,__)=>{closing=true;poll.Stop();toastTime.Stop();ping?.Cancel();StopModelOwner();};
        toastTime.Interval=TimeSpan.FromSeconds(2.6);
        toastTime.Tick+=(_,__)=>{toastTime.Stop();if(toast!=null)table.Children.Remove(toast);toast=null;};
    }

    void ResizeStage(double width,double height)
    {
        if(width<1 || height<1) return;
        double f=Math.Min(width/BaseW,height/BaseH);
        span=width/f; deck.Width=span;
        stageHeight=height/f; deck.Height=stageHeight;
        deck.LayoutTransform=new ScaleTransform(f,f);
        Canvas.SetLeft(table,(span-GameW)/2);
        Canvas.SetTop(table,85+(stageHeight-BaseH)/2);
        heading.Width=span;
        BuildHeader();
        if(modal!=null)
        {
            modal.Width=span;modal.Height=stageHeight;
            var panel=(FrameworkElement)modal.Children[0];
            Canvas.SetLeft(panel,(span-panel.Width)/2);Canvas.SetTop(panel,(stageHeight-panel.Height)/2);
        }
    }

    void BuildHeader()
    {
        heading.Children.Clear();
        heading.Background=Brushes.Transparent;
        heading.MouseLeftButtonDown-=BarDown;heading.MouseLeftButtonDown+=BarDown;
        heading.Art(0,0,span,72,d=>{
            Seal.Draw(d,37,16,42);
            for(int j=0;j<2;j++) Glyph(d,"象棋"[j].ToString(),113+j*41,36,34,35,"282730",1.1);
            Line(d,P("967A56",.9),197,24,197,49);
            Label(d,"对 弈",238,37,Song,17,"765635",true);
            if(room.Name!="main")
            {
                var name=Text("/   "+room.Name,UI,15,Muted);
                name.MaxTextWidth=span-1055;name.Trimming=TextTrimming.CharacterEllipsis;name.MaxLineCount=1;
                d.DrawText(name,new Point(282,38-name.Height/2));
            }
            d.DrawRectangle(L(0,"00A07F51","85AF8E58","87B8935C","00AC8D60"),null,new Rect(12,70,span-24,1));
            Line(d,P("ABAB9268",1),span-158,26,span-158,48);
        });
        double x=span-524;
        heading.Button(x-246,16,115,42,"算法赛",OpenArena,"cup","primary",18,"打开算法赛  F3");
        heading.Button(x-122,17,113,40,"模型 API",Models,"api",size:15,tip:"模型对弈与接口设置  F2").ColorOverride=Indigo;
        heading.Button(x,17,86,40,"音效",ToggleSound,prefs.Sound?"speaker":"muted",size:15,tip:"切换音效  M");
        heading.Button(x+87,17,86,40,"翻转",Flip,"flip",size:15,tip:"翻转棋盘  F");
        heading.Button(x+174,17,86,40,"坐标",ToggleAxes,"axis",size:15,tip:"切换坐标与传统路数  C");
        heading.Button(x+261,17,86,40,"帮助",Help,"help",size:15,tip:"玩法与设置  F1");
        heading.Button(span-145,14,43,45,null,()=>WindowState=WindowState.Minimized,"min","window",15,"最小化");
        heading.Button(span-102,14,43,45,null,Maximize,WindowState==WindowState.Maximized?"restore":"max","window",15,"最大化或还原");
        heading.Button(span-59,14,46,45,null,Close,"close","close",15,"关闭");
    }
    ArenaWindow arenaWindow;
    void OpenArena()
    {
        if(arenaWindow==null)
        {
            arenaWindow=new ArenaWindow();
            arenaWindow.Closed+=(_,__)=>arenaWindow=null;
            arenaWindow.Show();
        }
        else
        {
            if(arenaWindow.WindowState==WindowState.Minimized)arenaWindow.WindowState=WindowState.Normal;
            arenaWindow.Activate();
        }
    }
    void BarDown(object sender,MouseButtonEventArgs e)
    {
        if (e.Handled || e.OriginalSource is Btn || !IsVisible) return;
        if (e.ClickCount==2) {Maximize();return;}
        if (e.LeftButton==MouseButtonState.Pressed) try {DragMove();} catch (InvalidOperationException) { }
    }
    void Maximize()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
    void Sound(string id) {if(prefs.Sound && IsVisible) PlaySound(id);}
    void ToggleSound() {prefs.Sound=!prefs.Sound;prefs.Save();BuildHeader();Sound("Pick");Toast(prefs.Sound?"音效已开启":"音效已关闭");}
    void Flip() { board.Clear();board.Flip=!board.Flip;board.InvalidateVisual();Toast(board.Flip?"黑方在下":"红方在下"); }
    void ToggleAxes()
    {
        board.Coordinates=prefs.Coordinates=!prefs.Coordinates; prefs.Save();board.InvalidateVisual();
        Toast(prefs.Coordinates?"坐标已显示  ·  红方左下为 a0":"传统路数  ·  红方从右至左数");
    }
    void Keys(object o,KeyEventArgs e)
    {
        if(e.Key==Key.Escape)
        {
            if (modal!=null) BackSheet();
            else if (Review) Go(-1);
            else if (board.Selected>=0) board.Clear();
            else board.Focus();
            e.Handled=true;return;
        }
        if (modal!=null)
        {
            if (e.Key==Key.Enter && !(Keyboard.FocusedElement is Btn)) {onEnter?.Invoke(); e.Handled=true;}
            return;
        }
        if (Keyboard.FocusedElement is TextBox) return;
        if (Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.Z) Undo();
        else if (Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.S) Export();
        else if (Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.N) NewGame();
        else if (Keyboard.Modifiers!=ModifierKeys.None) return;
        else switch(e.Key)
        {
            case Key.F1:Help(); break;case Key.F2:Models();break;case Key.F3:OpenArena();break;
            case Key.P when game.HasApi&&!game.Ended:ToggleModels();break;
            case Key.M:ToggleSound();break;case Key.C:ToggleAxes();break;
            case Key.F:Flip(); break;case Key.A:Agent();break;
            case Key.Home:Go(0);break;case Key.End:Go(-1);break;
            case Key.Left when !board.IsKeyboardFocused:Go(Math.Max(0,Count-1));break;
            case Key.Right when !board.IsKeyboardFocused:Go(Count+1);break;
            default:return;
        }
        e.Handled=true;
    }

    void Poll()
    {
        if(changing) return;
        try
        {
            pulse++;
            var dt=room.Stamp();
            if (dt!=stamp || pulse%10==0)
            {
                var next=room.Read(); stamp=dt;
                if(next.Token!=game.Token) Sync(next);
            }
            if (pulse%3==0)
            {
                bool live=game.agent!="none" && (DualAgents?(room.Waiting("red")||room.Waiting("black")):room.Waiting(game.agent));
                bool hasOwner=game.HasApi&&game.apiSession!=null&&room.ApiHosting();
                if(remoteOwner!=hasOwner){remoteOwner=hasOwner;UpdateSide();}
                if (waiting!=live) {waiting=live;seenAgent|=live;access.InvalidateVisual();matchCard.InvalidateVisual();}
            }
            PumpModel();
        }
        catch(Exception ex) { if (pulse%20==0) Toast("读棋失败  "+ex.Message); }
    }

    void Guard(Action action)
    {
        try { action(); }
        catch(Exception ex) { Toast(ex.Message); }
    }
    void Change(Action<Match> action)
    {
        if (changing) return;
        changing=true;
        try { Sync(room.Change(game.Token,action)); }
        catch(GameError e) { if(e.Code=="stale") Sync(room.Read()); Toast(e.Message); }
        catch(Exception ex) { Toast(ex.Message); }
        finally {changing=false;}
    }
    void Sync(Match next)
    {
        var old=game;
        bool fresh=old.id!=next.id;
        bool switched=old.Role("red")!=next.Role("red")||old.Role("black")!=next.Role("black");
        if(owner!=null&&!owner.Owns(next))StopModelOwner();
        if(fresh||old.apiSession!=next.apiSession)
            remoteOwner=next.HasApi&&next.apiSession!=null&&room.ApiHosting();
        bool step=!fresh && next.moves.Count==old.moves.Count+1 && next.FenAt(old.moves.Count)==old.Fen;
        bool pos=fresh || old.Fen!=next.Fen || old.Ended!=next.Ended || next.moves.Count!=old.moves.Count;
        game=next;
        if(fresh||switched)
        {
            view=-1;board.Flip=game.Human=="black";waiting=seenAgent=false;
            if(fresh){unread=false;chat=false;message.Clear();}
        }
        if (view>=game.moves.Count) view=-1;
        if ((fresh||switched||pos&&!keepDialog) && modal!=null) {CloseSheet();Toast("棋局已更新");}
        if (pos||switched) RefreshBoard(step && !Review);
        if(pos||switched||old.apiSession!=game.apiSession)nextApi=DateTime.UtcNow.AddMilliseconds(660);
        if (step)
        {
            Sound(game.Last.check?"Check":game.Last.taken!=null?"Take":"Drop");
            if(game.Last.say!=null && !chat) {unread=true;Toast(game.Last.say);}
            else if (Review) Toast("对方已落子，按 End 返回实战");
        }
        if(!fresh && next.action=="message" && !chat && next.chat.Count>0)
        { unread=true;Toast(next.chat.Last().text); }
        UpdateSide();
        if (game.Ended && (fresh||!old.Ended)) ResultSheet();
        else if (game.offer!=null && old.offer!=game.offer && MySide!=null&&game.offer!=MySide&&!keepDialog) DrawOffer();
        else if(game.apiIssue!=null&&game.apiIssue!=old.apiIssue)Toast(game.apiIssue);
    }
    void RefreshBoard(bool animate=false)
    {
        var p=Count>0?game.moves[Count-1]:null;
        board.Setup(Board.Read(game.FenAt(Count),false),p?.Mark,Playable,animate&&prefs.Motion);
        UpdateSide();
    }
    void Go(int at)
    {
        view=at<0||at>=game.moves.Count?-1:at;
        RefreshBoard();
    }
    void Toast(string text)
    {
        if(toast!=null) table.Children.Remove(toast);
        double w=Math.Min(660,Math.Max(190,Text(text,Sans,16,Dark).Width+50));
        toast=table.Put(new Canvas { IsHitTestVisible=false },(714-w)/2,362,w,54);
        toast.Art(0,0,w,54,d=>d.DrawRoundedRectangle(C("F12B2E3D"),P("B7D2B180"),new Rect(0,0,w,54),8,8));
        toast.Write(text,14,15,w-28,25,16,"FFF3D9",align:TextAlignment.Center).TextWrapping=TextWrapping.NoWrap;
        toastTime.Stop();toastTime.Start();
    }
#if PREVIEW
    public void RenderPreview(string path,int w,int h,string state)
    {
        ResizeStage(w,h);
        foreach(var test in state.Split(','))
        {
            if(test=="sample" || test=="long")
            {
                game=Match.Create("black","Codex");
                foreach (var s in "h2e2 h9g7 h0g2 b9c7 i0h0 i9h9 h0h6 c6c5 b0c2 b7b8".Split(' '))
                    game.Play(s,game.Position.Side);
                if (test=="long")
                {
                    var rng=new Random(101);
                    for(int n=0;n<76&&!game.Ended;n++)
                    {
                        var legal=game.Position.Legal();
                        game=game.Branch(legal[rng.Next(legal.Count)]);
                    }
                }
                RefreshBoard();
            }
            if(test=="new") NewGame(); if(test=="help") Help(); if(test=="agent") Agent();
            if(test=="blank") {Profile.Forget(1);Profile.Forget(2);}
            if(test=="profiles")
            {
                new Profile{Label="松影",Url="http://127.0.0.1:11434/v1",Model="local-xiangqi",Style="先稳固中路，展开双马，再找机会进攻。",Limit=80}.Save(1);
                new Profile{Label="观澜",Protocol="responses",Url="https://example.com/v1",Model="example-model",Limit=48,Scan=false}.Save(2);
            }
            if(test=="manage")Models();
            if(test=="profile")Profiles(1,_=>{});
            if(test=="context")ContextSheet(Profile.Read(1),()=>{});
            if(test=="dual")SeatSheet(true,"api1","api2");
            if(test=="permit")ConfirmModels(false,"human","api1",null,new ModelPlan("human","api1"),()=>{});
            if(test=="observe")
            {
                game.Switch("api1","api2");game.redName="松影";game.blackName="观澜";
                game.redCalls=game.blackCalls=5;game.apiSession="preview";game.apiTicket="example";remoteOwner=true;RefreshBoard();
            }
            if(test=="vsapi"||test=="mixed")
            {
                game.Switch(test=="vsapi"?"human":"agent","api1");
                game.blackName="松影";game.blackCalls=6;
                if(game.Position.Side=="red")game.Play(game.Position.Legal().First().ToString(),"red");
                game.apiSession="preview";game.apiTicket="example";remoteOwner=true;RefreshBoard();
            }
            if(test=="error"){game.PauseModels("模型返回了非法着法，棋局已保留。");remoteOwner=false;RefreshBoard();}
            if(test=="chat") SetTab(true); if(test=="result") ResultSheet();
            if(test=="export") Export(); if(test=="review") Go(1);
            if(test=="flip") { board.Flip=!board.Flip;board.InvalidateVisual(); }
            if(test=="online") {waiting=true;access.InvalidateVisual();}
            if(test=="traditional"){board.Coordinates=false;board.InvalidateVisual();}
        }
        root.Measure(new Size(w,h)); root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
        var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32); target.Render(root);
        File.WriteAllBytes(path,Png(target));
    }
#endif
}
