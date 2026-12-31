using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

sealed partial class Desk
{
    Action onBack;
    bool keepDialog;
    void BackSheet()
    {
        var action=onBack;CloseSheet();action?.Invoke();
    }
    Canvas SheetBox(string title,double h=310,double w=500)
    {
        CloseSheet();
        modal=deck.Put(new Canvas{ Background=C("7D211B12"),Focusable=true },0,0,span,stageHeight);
        KeyboardNavigation.SetTabNavigation(modal,KeyboardNavigationMode.Cycle);
        var box=modal.Put(new Canvas{Background=Brushes.Transparent},(span-w)/2,(stageHeight-h)/2,w,h);
        box.Art(0,0,w,h,d=>{
            Sheet(d,w,h,true);
            Seal.Draw(d,33,28,33);
            var headingText=Text(title,Kai,27,Dark,true);
            d.DrawText(headingText,new Point(78,44-headingText.Height/2));
            Divider(d,14,81,w-28);
        });
        box.Button(w-68,23,41,41,"",BackSheet,"close",size:16,tip:"关闭  Esc");
        warning=box.Write("",32,h-110,w-64,29,14,Red,align:TextAlignment.Center);
        modal.MouseLeftButtonDown+=(_,e)=>{if (e.OriginalSource==modal) BackSheet();};
        heading.IsEnabled=table.IsEnabled=false;
        modal.Focus();
        return box;
    }
    void CloseSheet()
    {
        if(modal!=null) deck.Children.Remove(modal);
        heading.IsEnabled=table.IsEnabled=true;
        modal=null;warning=null;onEnter=null;onBack=null;keepDialog=false;
        ping?.Cancel();ping=null;
    }
    void Alert(string text,bool success=false)
    {
        if (modal!=null && warning!=null) {warning.Foreground=C(success?Indigo:Red);warning.Text=text;} else Toast(text);
    }
    void Confirm(string title,string copy,string commit,Action work)
    {
        var box=SheetBox(title,288,490);
        box.Write(copy,36,102,418,78,17,Dark);
        box.Button(36,206,196,50,"取消",CloseSheet,kind:"outline");
        box.Button(246,206,208,50,commit,()=>{CloseSheet(); work();},kind:"primary",size:20);
    }
    void Undo()
    {
        if(!undo.IsEnabled) return;
        int count=game.HumanUndo();
        if(count==0) return;
        Confirm("悔棋",Local?"撤回上一步，回到对方落子前。":"撤回最近 "+count+" 步，回到你上一次落子前。","确认悔棋",()=>Change(g=>g.Undo(count)));
    }
    void Resign()
    {
        if(resign.IsEnabled)
            Confirm("认输","确认由"+Match.SideCn(MySide)+"认输吗？本局将判"+Match.SideCn(Match.Other(MySide))+"胜。","确认认输",()=>Change(g=>g.Resign(MySide)));
    }
    void DrawOffer()
    {
        if(Both || game.Ended) return;
        if(Local) Confirm("双方议和","确认双方同意以和棋结束本局吗？","同意和棋",()=>Change(g=>{g.Draw("red","offer");g.Draw("black","accept");}));
        else if(game.offer!=null && MySide!=game.offer)
        {
            var p=SheetBox("对方提和",276);
            p.Write("是否同意以和棋结束本局？",36,111,422,53,17);
            p.Button(36,196,205,48,"继续对弈",()=>{CloseSheet();Change(g=>g.Draw(MySide,"decline"));},kind:"outline");
            p.Button(257,196,207,48,"同意和棋",()=>{CloseSheet(); Change(g=>g.Draw(MySide,"accept"));},kind:"primary",size:20);
        }
        else if(game.offer==null) Confirm("提和","向对方发出和棋请求。对方同意后，本局以和棋结束。","发出请求",()=>Change(g=>g.Draw(MySide,"offer")));
    }

    void NewGame()=>SeatSheet(true);

    void ResultSheet()
    {
        var p=SheetBox("终局",385,492);
        p.Art(40,96,412,160,d=>{
            string title=game.ResultText();
            for(int j=0;j<title.Length;j++)
                Glyph(d,title[j].ToString(),206+(j-(title.Length-1)/2.0)*65,43,51,51,game.result=="red"?Red:Indigo,1.25);
            Label(d,Match.ReasonCn(game.reason)+"    ·    共 "+game.moves.Count+" 步",206,111,Sans,17,Muted);
        });
        p.Button(33,297,204,54,"查看棋谱",()=>{CloseSheet();SetTab(false);},kind:"outline",size:17);
        p.Button(251,297,208,54,"再来一局",NewGame,kind:"primary",size:21);
    }
    void Copy(string s,string status)
    {
        try { Clipboard.SetText(s);CloseSheet();Toast(status); }
        catch(Exception) {Alert("剪贴板正忙，请重试。");}
    }
    string ExePath=>Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"xq.exe");
    string Command(string verb,string actor)
    {
        return "& '"+ExePath.Replace("'","''")+"' "+verb+" --room "+room.Name+" --side "+actor;
    }
    string Invitation(string actor)
    {
        return "请在这台 Windows 电脑上和我下中国象棋，你执"+Match.SideCn(actor)+"。沿用象棋当前房间 "+room.Name+"。请直接执行本机 PowerShell 命令，不用操作鼠标。\r\n"+
            "先运行 "+Command("wait",actor)+" --timeout 45 --json （首次可加 --name 你的名称）。如果命令工具超时更短，就调小 --timeout。\r\n"+
            "读 JSON。ev=timeout 就继续 wait，消息可用 say 回复。收到 draw_offer 用 draw accept 或 draw decline 回应。result 非空则结束，换局时重新核对执子方。只有 yourTurn=true 才落子。\r\n"+
            "从 legal 选一个四位坐标，把下例的 MOVE 和 AT 换为真实着法及最新 at，执行 "+Command("play MOVE --at AT",actor)+" --wait --timeout 45 --json 。之后按相同规则循环，等待用户落子，不要代走。\r\n"+
            "命令 see 看局，image 取 PNG，moves 查中文着法，try 试走。加 --scan 检查受威胁棋子、一步胜负和回吃。大写红、小写黑，固定左下 a0、右上 i9。遇 stale 或不确定是否提交成功先 see，切勿重放旧着。不擅自重开、悔棋、认输或提和。";
    }
    void Agent()
    {
        if(game.agent=="none") {if(game.HasApi)Models();else NewGame();return;}
        var p=SheetBox("邀请 Agent 对弈",454,610);
        p.Write("将邀请复制到能执行本机命令的 Agent 对话中。",35,103,540,32,17,Dark,true);
        p.Write("可发给 Codex、DSH、ZCode 等。Agent 须能在当前 Windows 账户下运行程序。模型席位另需授权。",35,145,535,54,15,Muted);
        string actor=DualAgents?"red":game.agent;
        p.Art(34,210,542,87,d=>d.DrawRoundedRectangle(C("EFE7D3"),P("C5AC81"),new Rect(0,0,542,87),6,6));
        p.Write("房间   "+room.Name+"    ·    "+(DualAgents?"两方分别接入":"Agent 执"+Match.SideCn(game.agent)),50,222,508,30,15,Indigo,true);
        string command=".\\xq.exe wait --room "+room.Name+" --side "+actor+" --json";
        p.Write(command,50,254,512,27,15,Dark,false,Mono).TextWrapping=TextWrapping.NoWrap;
        p.Write("邀请内含本机完整路径、看局方法和等待指令。",35,311,544,27,15,Muted);
        if(DualAgents)
        {
            p.Button(34,366,265,53,"复制红方邀请",()=>Copy(Invitation("red"),"红方邀请已复制"),"copy","primary",19);
            p.Button(312,366,264,53,"复制黑方邀请",()=>Copy(Invitation("black"),"黑方邀请已复制"),"copy","indigo",17);
        }
        else
        {
            p.Button(34,366,214,53,"复制等待命令",()=>Copy(Command("wait",actor)+" --timeout 45 --json","等待命令已复制"),"terminal","outline",16);
            p.Button(261,366,315,53,"复制对弈邀请",()=>Copy(Invitation(actor),"已复制，请发给本机 Agent"),"copy","primary",21);
        }
    }
    void Help()
    {
        var p=SheetBox("玩法与设置",584,620);
        void Row(double y,string heading,string text)
        {
            p.Write(heading,36,y,118,47,16,Indigo,true);
            p.Write(text,151,y,433,77,15,Dark);
        }
        Row(103,"移动棋子","点击棋子再点目标，或直接拖动。蓝点可走，红框可吃。右键或 Esc 取消，靛蓝方角标出上一着。");
        Row(173,"邀请对手","按 A 邀请本机 Agent，按 F2 选择模型 API，按 F3 打开算法赛。新局中红黑都选「玩家」即为双人同屏。");
        Row(244,"胜负规则","将死、困毙判负。连续 120 步未吃子判和。同一局面三次，单方连续将军者负，其他情况判和。");
        Row(315,"快捷键","F 翻转   C 坐标   M 音效   P 暂停模型   Ctrl+Z 悔棋\n点击棋谱回看，方向键翻步，End 返回实战。");
        var tips=p.Button(36,398,264,49,"落点提示  "+(prefs.Hints?"开":"关"),()=>{ prefs.Hints=!prefs.Hints; board.ShowMoves=prefs.Hints;board.InvalidateVisual();prefs.Save();Help();},kind:"option");
        tips.Chosen=prefs.Hints;
        var animation=p.Button(318,398,266,49,"走棋动画  "+(prefs.Motion?"开":"关"),()=>{prefs.Motion=!prefs.Motion;prefs.Save();Help();},kind:"option");
        animation.Chosen=prefs.Motion;
        p.Button(36,497,548,52,"返回棋局",CloseSheet,kind:"primary",size:20);
    }
}
