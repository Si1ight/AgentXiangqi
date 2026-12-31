using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

sealed partial class Desk
{
    readonly Canvas record=new Canvas(),stream=new Canvas(),navigation=new Canvas(),chatLine=new Canvas();
    readonly ScrollViewer scroller=new ScrollViewer { HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility=ScrollBarVisibility.Hidden, PanningMode=PanningMode.VerticalOnly,Focusable=false };
    TextBox message;
    Btn listTab,chatTab,accessBtn,apiToggle;
    Art unreadDot;
    string built;
    void BuildSide()
    {
        matchCard=side.Art(0,0,SideW,224,PaintMatch);
        side.Put(record,0,242,SideW,308);
        record.Art(0,0,SideW,308,d=>{
            Sheet(d,SideW,308);
            Line(d,P("65B99C6E"),15,55,SideW-15,55);
            Line(d,P("65B99C6E"),15,254,SideW-15,254);
        });
        listTab=record.Button(11,5,92,50,"棋谱",()=>SetTab(false),"scroll","tab",16);
        chatTab=record.Button(108,5,92,50,"消息",()=>SetTab(true),"message","tab",16);
        unreadDot=record.Art(191,13,10,10,d=>Circle(d,C(Red),null,5,5,4));
        record.Button(SideW-105,9,42,40,null,Import,"open",size:16,tip:"打开棋谱或历史对局");
        record.Button(SideW-58,9,42,40,null,Export,"save",size:16,tip:"保存棋谱与局面  Ctrl+S");
        scroller.Content=stream;
        record.Put(scroller,12,58,SideW-24,194);
        scroller.PreviewMouseWheel+=(_,e)=>{scroller.ScrollToVerticalOffset(scroller.VerticalOffset-(e.Delta/120.0)*74);e.Handled=true;};
        record.Put(navigation,0,255,SideW,52);
        record.Put(chatLine,0,255,SideW,52);
        message=chatLine.Put(Input("输入消息，回车发送"),14,7,294,37);
        message.KeyDown+=(_,e)=>{if (e.Key==Key.Enter){SendMessage(); e.Handled=true;}};
        chatLine.Button(312,6,49,39,null,SendMessage,"send",size:16,tip:"发送消息").ColorOverride=Indigo;
        accessBtn=side.Button(0,568,SideW,57,"",Agent,kind:"link",tip:"邀请 Agent 或管理模型");
        apiToggle=side.Button(260,568,114,57,"继续",ToggleModels,"play","indigo",16,"暂停或启用模型  P");
        access=side.Art(0,568,SideW,57,PaintAccess);
        undo=side.Button(0,643,115,53,"悔棋",Undo,"undo","outline",17,"撤回到自己上次落子前  Ctrl+Z");
        draw=side.Button(129.5,643,115,53,"提和",DrawOffer,"draw","outline",17);
        resign=side.Button(259,643,115,53,"认输",Resign,"flag","outline",17);
        side.Button(0,714,SideW,76,"新 开 一 局",NewGame,"new","primary",24,"新开一局  Ctrl+N");
    }

    static TextBox Input(string hint)
    {
        var b=new TextBox{ FontFamily=new FontFamily(Sans),FontSize=15,Foreground=C(Dark),Background=C("FBF4E6"),
            BorderBrush=C("CBB796"),BorderThickness=new Thickness(1),Padding=new Thickness(9,0,9,0),
            VerticalContentAlignment=VerticalAlignment.Center,MaxLength=200,ToolTip=hint,SelectionBrush=C(Indigo) };
        System.Windows.Automation.AutomationProperties.SetName(b,hint);
        return b;
    }
    void PaintMatch(DrawingContext d)
    {
        Sheet(d,SideW,224,true);
        var b=board.Current??game.Position;
        bool replay=Review, over=!replay && game.Ended;
        int r=b.Round;
        if (over && b.Red && game.moves.Count>0) r=Math.Max(1,r-1);
        void Badge(double x,bool red)
        {
            bool turn=b.Red==red && !over;
            var name=SideName(red?"red":"black");
            string color=red?Red:"273349";
            double y=67;
            if(turn) Circle(d,R(.5,.5,red?"51C65738":"454C6084","00C3A564"),null,x,y,63);
            Circle(d,null,P(turn?color:"ACB59663",turn?1.85:1),x,y,45);
            Circle(d,null,P(turn?color:"8DB59663",.65),x,y,48);
            BoardArt.Piece(d,red?'K':'k',new Point(x,y-.8),1.23);
            string tag=red?"红":"黑";
            d.DrawRoundedRectangle(C(color),P("FAEFCF",1.3),new Rect(x+22,y+19,27,27),5,5);
            Glyph(d,tag,x+35.5,y+32,16,16,"FFF3D8",.4);
            var t=Text(name,Sans,18,color,true);
            if(t.Width>137) t=Text(name,Sans,14,color,true);
            t.MaxTextWidth=137;t.Trimming=TextTrimming.CharacterEllipsis;t.MaxLineCount=1;
            t.TextAlignment=TextAlignment.Center;
            d.DrawText(t,new Point(x-68.5,122));
        }
        Badge(81,true);Badge(SideW-81,false);
        double mid=SideW/2;
        Divider(d,mid-46,87,92);
        Glyph(d,"对",mid-16,62,25,25,"725639",.55);
        Glyph(d,"弈",mid+16,62,25,25,"725639",.55);
        Label(d,"第 "+r+" 回合",mid,105,Sans,14,Muted);
        string color=b.Red?Red:Indigo;
        string text;
        if (replay) { text="复盘中  ·  第 "+Count+" / "+game.moves.Count+" 步"; color=Indigo; }
        else if (over) { text=game.ResultText()+"  ·  "+Match.ReasonCn(game.reason); color=game.result=="red"?Red:Indigo; }
        else if (board.Selected>=0)
        {
            int at=board.Selected;
            text="已选"+Board.Han(b.Cells[at])+"   "+Board.Sq(at)+"    ·    请选择落点";
        }
        else if (game.ApiTurn!=null)
        {
            string model=game.ApiTurn;
            color=model=="red"?Red:Indigo;
            if(!ModelRunning)text=game.apiIssue==null?"模型待启用  ·  按 F2 继续":"模型已暂停  ·  按 F2 查看";
            else if(game.offer!=null)text="模型正在考虑和棋";
            else if(game.apiTicket!=null||modelBusy)text=Match.SideCn(model)+"模型思考中"+(b.Check(b.Red)?"  ·  应将":"");
            else text="等待"+Match.SideCn(model)+"模型落子";
        }
        else if (game.offer!=null) text=game.offer==MySide?"已提和，等待回应":Both?"等待回应和棋请求":"对方提和  ·  点击回应";
        else if (b.Check(b.Red)) text="将军！  "+(Playable?"请应将":Match.SideCn(b.Side)+"应将");
        else if (Local || Both) text=Match.SideCn(b.Side)+"走棋";
        else text=Playable?"轮到你走棋":Connected?"等待 Agent 落子":"请先邀请 Agent 对弈";
        double cy=185;
        d.DrawRoundedRectangle(C(color==Red?"0EAB3925":"103A506F"),null,new Rect(16,158,SideW-32,51),6,6);
        var title=Text(text,Sans,17,color,true);
        double x0=mid-title.Width/2;
        d.DrawText(title,new Point(x0,cy-title.Height/2-1));
        foreach(int sign in new[]{-1,1})
        {
            d.PushTransform(new MatrixTransform(sign,0,0,1,mid+sign*(title.Width/2+17),cy-1));
            Line(d,P("AB9268",1),7,0,Math.Min(37,SideW/2-title.Width/2-45),0);
            Shape(d,"M-3,0 L1,-4 5,0 1,4Z",color);
            d.Pop();
        }
    }

    void PaintAccess(DrawingContext d)
    {
        bool live=waiting&&!game.Ended&&(DualAgents||!game.IsAgent(game.Position.Side));
        bool models=game.HasApi&&game.agent=="none";
        double width=accessBtn.Width;
        string title=models?"模型对弈":Local?"双人同屏":DualAgents?"双 Agent":"Agent 对弈";
        string hint=Local?"切换模式":live?"等待你落子":game.Ended?"查看指令":Connected?"接入指令":"邀请接入";
        if(DualAgents&&live)hint="正在等待";
        if(game.HasApi)
        {
            if(models)
            {
                int used=game.redCalls+game.blackCalls;
                live=ModelRunning;
                hint=game.Ended?"查看设置":game.apiIssue!=null?"查看原因":used==0?"管理":"已用 "+used+" 次";
            }
            else hint=live?"已连接":"邀请";
        }
        Icon(d,models?"api":Local?"axis":"terminal",28,28.5,22,Indigo);
        var t=Text(title,Sans,16,Indigo,true);d.DrawText(t,new Point(49,28.5-t.Height/2));
        var h=Text(hint,Sans,14.5,live?Indigo:Muted);
        d.DrawText(h,new Point(width-37-h.Width,28.5-h.Height/2));
        if(!Local)Circle(d,C(live?"46608E":game.apiIssue!=null?"B13D30":"B7A47E"),null,width-47-h.Width,29,3.6);
        Icon(d,"right",width-18,29,16,Muted);
    }
    void UpdateSide()
    {
        if(matchCard==null) return;
        bool apiBar=game.HasApi&&!game.Ended;
        accessBtn.Width=apiBar?247:SideW;
        apiToggle.Visibility=apiBar?Visibility.Visible:Visibility.Collapsed;
        apiToggle.Caption=ModelRunning?"暂停":game.apiIssue!=null?"查看":"继续";
        apiToggle.Mark=ModelRunning?"pause":game.apiIssue!=null?"help":"play";
        apiToggle.Kind=ModelRunning?"outline":"indigo";apiToggle.InvalidateVisual();
        matchCard.InvalidateVisual();access.InvalidateVisual();
        draw.Caption=game.offer!=null&&!Local&&game.offer!=MySide?"回应":"提和";
        draw.InvalidateVisual();
        undo.IsEnabled=!Review && !Both && game.HumanUndo()>0 && game.moves.Count>0;
        draw.IsEnabled=!Review && !Both && !game.Ended && (game.offer==null||game.offer!=MySide);
        resign.IsEnabled=!Review && !Both && !game.Ended;
        listTab.Chosen=!chat;chatTab.Chosen=chat;listTab.InvalidateVisual();chatTab.InvalidateVisual();
        unreadDot.Visibility=unread&&!chat?Visibility.Visible:Visibility.Hidden;
        navigation.Visibility=chat?Visibility.Hidden:Visibility.Visible;
        chatLine.Visibility=chat?Visibility.Visible:Visibility.Hidden;
        string key=game.Token+"-"+view+"-"+chat;
        if (key!=built) {built=key;FillStream();}
    }
    void Empty(bool discussion)
    {
        double w=SideW-24;
        stream.Height=194;
        stream.Art(0,0,w,194,d=>{
            if (discussion) Icon(d,"message",w/2,61,44,"A4906E",1.3);
            else
            {
                d.PushTransform(new TranslateTransform(w/2,62));
                // A miniature landscape drawn on an unfolded scroll.
                Shape(d,"M-23,-21 L24,-21 Q30,-21 30,-16 L30,-10 20,-10 M20,17 L20,-16 Q20,-21 26,-21 M-23,-21 Q-29,-21 -29,-15 L-29,13 M-35,13 L9,13 Q9,22 16,22 L-27,22 Q-35,22 -35,13 M20,17 Q20,22 15,22",null,"A8936F",1.75);
                Shape(d,"M-23,5 Q-20,3 -14,-3 L-8,1 -2,-8 Q3,-13 12,4 L16,7 M-10,4 L-7,1 M1,-2 L5,3 M-20,8 L12,8",null,"A8936F",1.45);
                Circle(d,C("B68760"),null,-15,-11,3.3);
                d.Pop();
            }
            Label(d,discussion?"暂无消息":"尚未落子",w/2,112,Song,18,"735D41",true);
            Label(d,discussion?(game.HasApi?"开启转发后，消息会随棋局发给模型":"发送消息可唤醒正在等待的 Agent"):"落子后，这里会记录双方着法",w/2,144,Sans,14,"8B7E69");
        });
    }
    void FillStream()
    {
        stream.Children.Clear(); stream.Width=SideW-24;
        navigation.Children.Clear();
        int n=game.moves.Count;
        if (!chat)
        {
            navigation.Button(7,4,48,43,"",()=>Go(0),"first",size:16,tip:"初始局面  Home").IsEnabled=Count>0;
            navigation.Button(59,4,48,43,"",()=>Go(Math.Max(0,Count-1)),"left",size:16,tip:"后退一步").IsEnabled=Count>0;
            var back=navigation.Button(111,6,152,39,Review?"返回实战":n+" 步",()=>Go(-1),kind:"plain",size:15,tip:"返回最新局面  End");
            back.IsEnabled=Review;back.ColorOverride=Indigo;
            navigation.Button(SideW-107,4,48,43,"",()=>Go(Count+1),"right",size:16,tip:"前进一步").IsEnabled=Review;
            navigation.Button(SideW-55,4,48,43,"",()=>Go(-1),"last",size:16,tip:"最新局面  End").IsEnabled=Review;
            if (n==0) { Empty(false);return; }
            var start=Board.Read(game.start,false);
            int offset=start.Red?0:1;
            int rows=(n+offset+1)/2;
            stream.Height=Math.Max(194,rows*38+3);
            for(int j=0;j<rows;j++)
            {
                int at=j;
                stream.Art(1,2+at*38,346,37,d=>{
                    if (at%2==1) d.DrawRoundedRectangle(C("0C8E7448"),null,new Rect(0,0,346,37),4,4);
                    Label(d,(at+start.Round).ToString(),27,18,UI,14,Muted);
                    Line(d,P("4FC4AB82"),53,8,53,29);
                });
            }
            for(int i=0;i<n;i++)
            {
                int num=i+1;var p=game.moves[i];
                string label=(p.autoReason==null?"":"代 ")+p.han+(p.check?"  +":"");
                var btn=stream.Button(61+((i+offset)%2)*142,3+((i+offset)/2)*38,137,35,label,()=>Go(num),kind:"item",size:17,tip:p.ucci+(p.autoReason==null?"":"  "+Match.ReasonCn(p.autoReason))+(p.taken==null?"":"  吃"+Board.Han(p.taken[0]))+(p.say==null?"":"  "+p.say));
                btn.Chosen=Count==num;btn.ColorOverride=p.side=="red"?Red:Dark;btn.FontOverride=Song;
            }
            scroller.ScrollToVerticalOffset(Review?Math.Max(0,((Count+offset-1)/2)*38-74):stream.Height);
        }
        else
        {
            var log=new List<Note>();
            for(int i=0;i<=n;i++)
            {
                if (i>0 && game.moves[i-1].say!=null) log.Add(new Note{from=game.moves[i-1].side,ply=i,text=game.moves[i-1].say});
                log.AddRange(game.chat.Where(m=>m.ply==i));
            }
            if(log.Count==0) {Empty(true);return;}
            double top=4;
            foreach(var entry in log)
            {
                string name=entry.from=="viewer"?"观棋":SideName(entry.from);
                stream.Write(name+"    ·    第 "+entry.ply+" 步",9,top,325,22,13,entry.from=="red"?Red:Indigo,true);
                var t=Text(entry.text,Sans,15,Dark);t.MaxTextWidth=320;
                double h=t.Height+6;
                stream.Write(entry.text,9,top+22,323,h,15);
                top+=h+31;
            }
            stream.Height=Math.Max(194,top);scroller.ScrollToEnd();
        }
    }
    void SetTab(bool toChat)
    {
        chat=toChat;
        if(chat) unread=false;
        UpdateSide(); if(chat) message.Focus();
    }
    void SendMessage()
    {
        string text=message.Text.Trim();
        if (text.Length==0) return;
        string old=game.Token;
        Change(g=>g.Say(Both?"viewer":MySide,text));
        if (game.Token!=old) message.Text="";
    }
}
