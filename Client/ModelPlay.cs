using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

sealed partial class Desk
{
    ModelHost owner;
    CancellationTokenSource ping;
    bool closing,modelBusy,remoteOwner;
    DateTime nextApi;
    bool ModelRunning=>game.HasApi&&!game.Ended&&game.apiSession!=null&&(owner?.Owns(game)==true||remoteOwner);
    string SideName(string side)
    {
        if(game.IsApi(side)&&owner?.Owns(game)==true)
        {
            string custom=owner.Nickname(side);
            if(!string.IsNullOrEmpty(custom))return custom;
        }
        return game.Name(side);
    }
    void StopModelOwner()
    {
        var old=owner;owner=null;
        try{old?.Dispose();}catch{if(!closing)Toast("托管已停止，请重新打开棋局核对状态。");}
    }
    // Only a foreground window that obtained explicit consent has an owner.
    // A restored match, an imported record and the preview cannot start requests.
    async void PumpModel()
    {
        var taskOwner=owner;
        if(closing||taskOwner==null||modelBusy||modal!=null||Review||DateTime.UtcNow<nextApi||
            !taskOwner.Owns(game)||game.ApiTurn==null)return;
        modelBusy=true;matchCard.InvalidateVisual();
        try
        {
            await Task.Run(()=>taskOwner.Step(CancellationToken.None));
            if(!closing&&taskOwner==owner)
            {
                var read=room.Read();
                if(game.Token!=read.Token)Sync(read);
            }
        }
        catch(Exception)
        {
            if(!closing&&taskOwner==owner){StopModelOwner();Toast("托管已暂停，请检查本机文件或模型设置。");}
        }
        finally
        {
            modelBusy=false;nextApi=DateTime.UtcNow.AddMilliseconds(800);
            if(!closing)UpdateSide();
        }
    }
    void PauseCurrent()
    {
        if(!game.HasApi||game.Ended)return;
        string id=game.id,expected=game.apiSession;
        var latest=room.Change(null,g=>{
            if(g.id!=id||g.apiSession!=expected)throw new GameError("stale","托管状态已变化，请重新查看。");
            g.PauseModels();
        });
        StopModelOwner();Sync(latest);
    }
    void ToggleModels()
    {
        if(!game.HasApi||game.Ended)return;
        if(ModelRunning)
        {
            Guard(()=>{PauseCurrent();Toast("模型已暂停，未完成的回复将丢弃。");});
            return;
        }
        Models();
    }
    void Models()
    {
        string red=game.Role("red"),black=game.Role("black");
        if(!game.HasApi)
        {
            if(red=="agent"&&black=="human")red="api1";
            else black="api1";
        }
        SeatSheet(game.Ended,red,black);
    }

    void CheckAvailableHost()
    {
        if(owner==null&&room.ApiHosting())
            throw new GameError("host_busy","另一窗口或命令行正在托管。请先暂停原托管，再启用模型。");
    }

    void ApplySeats(bool fresh,string red,string black,string fen,ModelPlan plan,string expected)
    {
        try
        {
            // No user-provided FEN or saved setting is allowed to initiate calls
            // until the confirmation panel has accepted this exact setup.
            if(plan!=null)CheckAvailableHost();
            Match next;
            if(fresh)next=room.Replace(Match.WithSeats(red,black,fen),expected);
            else next=room.Change(expected,g=>g.Switch(red,black));
            CloseSheet();
            Sync(next);
            if(!next.HasApi||next.Ended||plan==null)
            {
                if(!next.Ended)Toast(fresh?"已开新局":"执棋方式已更新，保留当前棋局。");
                return;
            }
            if(Review)Go(-1);
            owner=new ModelHost(room,next,plan);
            Sync(owner.Initial);
            Toast("模型已启用  ·  按 P 可暂停");
        }
        catch(GameError e)
        {
            if(e.Code=="stale")Guard(()=>Sync(room.Read()));
            Alert(e.Message);
        }
        catch(Exception){Alert("未能应用，请检查本机模型设置或棋局文件。");}
    }

    void ConfirmModels(bool fresh,string red,string black,string fen,ModelPlan plan,Action back)
    {
        string expected=game.Token;
        var p=SheetBox("确认启用模型",575,826);
        keepDialog=true;onBack=back;
        p.Write(fresh?"开始新局后，轮到模型时会向下列接口发送请求。":"保留现有棋局，从当前局面开始调用。",36,103,744,32,17,Dark,true);
        for(int i=0;i<2;i++)
        {
            string side=i==0?"red":"black",role=i==0?red:black;
            int slot=Match.SlotOf(role);
            double y=148+i*96;
            string color=i==0?Red:Indigo;
            p.Art(36,y,754,85,d=>{
                d.DrawRoundedRectangle(C("FAF3E2"),P("DBC8A6"),new Rect(0,0,754,85),6,6);
                Line(d,P(color,2.5),1,13,1,72);
            });
            p.Write(Match.SideCn(side),54,y+29,74,32,18,color,true);
            if(slot==0){p.Write(Match.RoleTitle(role),131,y+29,624,36,17,Dark,true);continue;}
            var ep=plan.Get(side);var uri=ep.Address();
            var server=p.Write("API "+slot+"    "+uri.Authority+"    /    "+ep.Model,131,y+12,640,27,16,Dark,true);
            server.TextWrapping=TextWrapping.NoWrap;
            int used=fresh?0:game.Used(side);
            p.Write("已用 "+used+" / "+ep.Limit+" 次     ·     "+ep.Timeout+" 秒超时     ·     "+
                (ep.ShareChat?"转发最近消息":"不转发消息")+"     ·     "+(ep.Scan?"含战术分析":"仅基础局面"),131,y+47,644,29,15,Muted);
        }
        p.Write("发送棋盘、合法着法、规则和近期棋谱。服务商可能收费，暂停前已发出的请求也可能计费。",37,353,750,57,16,Dark);
        p.Write("仅接收合法着法和议和答复。超时、非法回复或达到调用上限时暂停，等待你处理。",37,405,751,55,15,Indigo);
        p.Button(36,490,207,54,"返回修改",BackSheet,kind:"outline",size:17);
        p.Button(519,490,271,54,"允许本局调用",()=>ApplySeats(fresh,red,black,fen,plan,expected),kind:"primary",size:21);
    }
}
