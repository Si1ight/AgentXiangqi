using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using static Xiangqi.Ink;

namespace Xiangqi;

sealed class TableBoard : FrameworkElement
{
    public Action<Move> Commit;
    public Action<string> Notify;
    public Action<int> Selection;
    public Action Pick;
    public bool Flip, Coordinates=true, ShowMoves=true;
    public int Selected { get; private set; }=-1;
    public Board Current {get; private set;}
    List<Move> legal;
    Move? last;
    bool playable,held,drag,wasSelected,running;
    int keyAt=-1,hover=-1;
    Point pressed,pointer;
    readonly Stopwatch clock=new Stopwatch();

    public TableBoard()
    {
        Focusable=true; FocusVisualStyle=null;
        AutomationId();
        Unloaded+=(_,__)=>Stop();
    }
    void AutomationId() => System.Windows.Automation.AutomationProperties.SetName(this,"中国象棋棋盘，方向键选择，回车落子");

    public void Setup(Board position,Move? latest,bool canPlay,bool animate=false)
    {
        Stop();
        Clear();
        Current=position; last=latest; playable=canPlay;
        legal=canPlay?position.Legal():new List<Move>();
        if (animate && latest.HasValue)
        {
            running=true; clock.Restart();
            CompositionTarget.Rendering+=Frame;
        }
        InvalidateVisual();
    }
    void Stop()
    {
        if(!running) return;
        CompositionTarget.Rendering-=Frame; running=false; clock.Stop();
    }
    void Frame(object s,EventArgs e)
    {
        if (clock.ElapsedMilliseconds>=335) Stop();
        InvalidateVisual();
    }
    public void Clear()
    {
        held=drag=false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        selected(-1);
    }
    void selected(int at)
    {
        if(Selected==at) return;
        Selected=at;
        Selection?.Invoke(at);
        InvalidateVisual();
    }
    bool Mine(int at) => playable && at>=0 && Current.Cells[at]!=0 && Board.IsRed(Current.Cells[at])==Current.Red;
    bool Allowed(int at)=>Selected>=0 && legal.Contains(new Move(Selected,at));
    void Do(int to)
    {
        var m=new Move(Selected,to);
        Clear();
        Commit?.Invoke(m);
    }

    protected override void OnRender(DrawingContext d)
    {
        if(Current==null) return;
        BoardArt.DrawBase(d,Flip,Coordinates?1:0);
        int index=-1; Point? pos=null; double size=1,flash=0;
        if (running && last.HasValue)
        {
            var m=last.Value;
            double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/210.0);
            double blend=1-Math.Pow(1-t,3);
            var a=BoardArt.PointOf(m.From,Flip);var z=BoardArt.PointOf(m.To,Flip);
            index=m.To;
            pos=a+(z-a)*blend+new Vector(0,-10*Math.Sin(t*Math.PI));
            size=1+.105*Math.Sin(Math.PI*t);
            if(t>=1) flash=Math.Max(0,1-(clock.Elapsed.TotalMilliseconds-210)/125);
        }
        if (drag && Selected>=0)
        {
            index=Selected;
            pos=new Point(Math.Max(25,Math.Min(BoardArt.W-25,pointer.X)), Math.Max(25,Math.Min(BoardArt.H-25,pointer.Y)));
            size=1.13;
        }
        BoardArt.Position(d,Current,Flip,last,Selected,ShowMoves?legal:null,index,pos,size,flash);
        if(keyAt>=0 && IsKeyboardFocused)
            BoardArt.Corners(d,BoardArt.PointOf(keyAt,Flip),"2E4972",33,2.4);
        else if (IsMouseOver && !drag && hover>=0 && (Mine(hover) || Allowed(hover)) && hover!=Selected)
            BoardArt.Corners(d,BoardArt.PointOf(hover,Flip),"AA30496E",33,1.6);
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if(!playable) return;
        Focus(); keyAt=-1; Stop();
        pressed=e.GetPosition(this); int i=BoardArt.Hit(pressed,Flip);
        if (i<0) { Clear();return; }
        if (Allowed(i)) { Do(i);e.Handled=true; return; }
        if (Mine(i))
        {
            wasSelected=Selected==i;
            selected(i); held=true; drag=false; CaptureMouse();
            if(!wasSelected) Pick?.Invoke();
        }
        else if (Selected>=0)
        {
            if (Current.Cells[i]!=0) Notify?.Invoke("此处不能吃子");
            else Clear();
        }
        e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        pointer=e.GetPosition(this);
        int i=BoardArt.Hit(pointer,Flip);
        if (held && e.LeftButton==MouseButtonState.Pressed && (pointer-pressed).Length>5) drag=true;
        if (hover!=i || drag)
        {
            hover=i; keyAt=-1;
            Cursor=(Mine(i)||Allowed(i)||drag)?Cursors.Hand:Cursors.Arrow;
            InvalidateVisual();
        }
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if(!held) return;
        int i=BoardArt.Hit(e.GetPosition(this),Flip);
        bool moved=drag; drag=held=false;
        ReleaseMouseCapture();
        if (moved && Allowed(i)) Do(i);
        else if (!moved && wasSelected) Clear();
        else if (moved && i>=0 && i!=Selected) Notify?.Invoke("该着不可走，请重选落点");
        InvalidateVisual();
        e.Handled=true;
    }
    protected override void OnLostMouseCapture(MouseEventArgs e) { held=drag=false; InvalidateVisual();base.OnLostMouseCapture(e); }
    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { Clear(); e.Handled=true; }
    protected override void OnMouseLeave(MouseEventArgs e) { hover=-1; InvalidateVisual(); base.OnMouseLeave(e); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { keyAt=-1; InvalidateVisual();base.OnLostKeyboardFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(!playable) return;
        if (keyAt<0) keyAt=Selected>=0?Selected:(Current.Red?4:85);
        int dx=0,dy=0;
        switch(e.Key)
        {
            case Key.Left:dx=-1;break;
            case Key.Right:dx=1;break;
            case Key.Up:dy=1;break;
            case Key.Down:dy=-1;break;
            case Key.Enter: case Key.Space:
                if(Allowed(keyAt)) Do(keyAt);
                else if(Mine(keyAt)) selected(Selected==keyAt?-1:keyAt);
                break;
            default: return;
        }
        if (Flip) {dx=-dx;dy=-dy;}
        if(keyAt%9+dx>=0 && keyAt%9+dx<9 && keyAt/9+dy>=0 && keyAt/9+dy<10) keyAt+=dx+9*dy;
        InvalidateVisual();e.Handled=true;
    }
}
