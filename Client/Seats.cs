using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

sealed partial class Desk
{
    // The same picker handles a new board and taking over an existing position.
    // Selection alone is local; no room write occurs until the player commits.
    void SeatSheet(bool fresh,string red=null,string black=null,string start="")
    {
        var role=new[]{red??game.Role("red"),black??game.Role("black")};
        int[] chosen={Math.Max(1,Match.SlotOf(role[0])),Math.Max(1,Match.SlotOf(role[1]))};
        var p=SheetBox(fresh?"新开一局":"模型对弈",696,924);
        keepDialog=true;
        TextBox fen=null;
        string Starting()=>fen==null?start:fen.Text;
        void Back()=>SeatSheet(fresh,role[0],role[1],Starting());
        void Config(int slot,int editing=-1)
        {
            var saved=Starting();
            if(editing<0&&role.Count(t=>Match.SlotOf(t)>0)==1)
                editing=Array.FindIndex(role,t=>Match.SlotOf(t)>0);
            Profiles(slot,x=>{
                if(editing>=0&&x>0)role[editing]="api"+x;
                SeatSheet(fresh,role[0],role[1],saved);
            });
        }
        p.Button(680,22,158,43,"接口设置",()=>Config(new[]{0,1}.Where(i=>Match.SlotOf(role[i])>0).Select(i=>chosen[i]).DefaultIfEmpty(1).First()),"api","outline",15);
        string message=fresh?"红黑双方可独立选择执棋方式。玩家执黑时，棋盘会自动翻转。":
            "保留当前 "+game.moves.Count+" 步棋谱。可中途换人，或让两个模型对弈。";
        p.Write(message,37,104,848,38,16,Muted);
        var bodies=new Canvas[2];
        var startBtn=p.Button(619,609,269,54,"",Commit,kind:"primary",size:21);
        var note=p.Write("",37,534,850,48,15,Indigo);
        if(fresh)
        {
            p.Write("起始 FEN    ·    留空使用标准开局",37,444,815,27,15,Muted,true);
            fen=p.Put(Input("起始 FEN，留空从初始局面开始"),36,477,852,41);
            fen.MaxLength=180;fen.Text=start;fen.FontFamily=new FontFamily(Mono);
        }
        else
        {
            string current="当前    红方  "+Match.RoleTitle(game.Role("red"))+"      /      黑方  "+Match.RoleTitle(game.Role("black"));
            if(game.HasApi)current+="       ·       本局已用    红 "+game.redCalls+" 次    黑 "+game.blackCalls+" 次";
            p.Write(current,38,447,836,31,16,Dark,true);
            string state=game.apiIssue??(ModelRunning?"模型已启用。可暂停调用，未完成的回复将作废。":
                game.HasApi?"当前模型已暂停。可以检查配置后继续，或改由玩家接手。":"选择 API 模型并保存接口后，点击下方按钮确认。");
            p.Write(state,38,485,842,45,15,game.apiIssue!=null?Red:Muted);
        }
        p.Button(36,609,172,54,"取消",CloseSheet,kind:"outline",size:17);
        if(!fresh&&ModelRunning)
            p.Button(222,609,184,54,"暂停模型",()=>Guard(()=>{PauseCurrent();CloseSheet();Toast("模型已暂停");}),"pause","outline",16);
        else if(!fresh)
            p.Button(222,609,184,54,"另开新局",()=>SeatSheet(true,role[0],role[1]),"new","outline",16);
        else p.Button(222,609,184,54,"双人同屏",()=>{role[0]=role[1]="human";Paint(0);Paint(1);},"axis","outline",16);

        int Missing()
        {
            for(int i=0;i<2;i++)
            {
                int slot=Match.SlotOf(role[i]);if(slot==0)continue;
                try{if(!Profile.Exists(slot))return i;Profile.Read(slot);}
                catch{return i;}
            }
            return -1;
        }
        void Commit()
        {
            try
            {
                var initial=string.IsNullOrWhiteSpace(Starting())?null:Starting().Trim();
                bool wants=role.Any(t=>Match.SlotOf(t)>0);
                var draft=fresh?Match.WithSeats(role[0],role[1],initial):null;
                if(!wants||draft?.Ended==true)
                {
                    ApplySeats(fresh,role[0],role[1],initial,null,game.Token);
                    return;
                }
                CheckAvailableHost();
                int missing=Missing();
                if(missing>=0){Config(chosen[missing],missing);return;}
                var plan=new ModelPlan(role[0],role[1]);
                if(!fresh)
                {
                    var side=game.Position.Side;
                    if(game.offer!=null&&Match.SlotOf(game.offer=="red"?role[1]:role[0])>0)side=Match.Other(game.offer);
                    var r=side=="red"?role[0]:role[1];
                    if(Match.SlotOf(r)>0&&game.Used(side)>=plan.Get(side).Limit)
                        throw new GameError("budget",Match.SideCn(side)+"已到本局上限。请调整接口上限或改由其他棋手接手。");
                }
                ConfirmModels(fresh,role[0],role[1],initial,plan,Back);
            }
            catch(GameError e){Alert(e.Message);}
            catch(Exception){Alert("无法读取接口，请检查模型设置。");}
        }
        void Paint(int k)
        {
            var c=bodies[k];c.Children.Clear();
            string color=k==0?Red:Indigo;
            var t=role[k];bool api=Match.SlotOf(t)>0;
            int slot=chosen[k];
            c.Art(0,0,414,275,d=>{
                d.DrawRoundedRectangle(C(k==0?"70F7EADB":"70E6EAF2"),P(k==0?"DDB99A":"A9B7CB"),new Rect(.5,.5,413,274),9,9);
                BoardArt.Piece(d,k==0?'K':'k',new Point(45,43),.81);
                Divider(d,18,146,378);
            });
            c.Write(k==0?"红方":"黑方",85,25,100,43,23,color,true,Kai);
            c.Write(api?"接口 "+slot:t=="human"?"键鼠操作":"命令行接入",201,32,190,33,15,Muted,align:TextAlignment.Right);
            string[] names={"玩家","Agent","API 模型"};
            for(int j=0;j<3;j++)
            {
                int ix=j;
                var select=c.Button(20+j*128,82,118,46,names[j],()=>{
                    role[k]=ix==0?"human":ix==1?"agent":"api"+chosen[k];Paint(k);
                },kind:"option",size:16,tip:(k==0?"红方":"黑方")+"选"+names[j]);
                select.Chosen=j==0?t=="human":j==1?t=="agent":api;
                if(select.Chosen)select.ColorOverride=color;
            }
            if(api)
            {
                for(int j=1;j<=6;j++)
                {
                    int n=j;
                    var b=c.Button(20+(j-1)*64,162,54,39,j.ToString(),()=>{chosen[k]=n;role[k]="api"+n;Paint(k);},
                        kind:"option",size:16,tip:(k==0?"红方":"黑方")+"使用接口 "+j);
                    b.Chosen=slot==j;
                }
                string tag="接口 "+slot+" 尚未配置";
                bool ready=false;
                try
                {
                    if(Profile.Exists(slot))
                    {
                        var profile=Profile.Read(slot);
                        tag=profile.Label.Length>0?profile.Label+"  ·  "+profile.Model:profile.Model;
                        ready=true;
                    }
                }
                catch{tag="配置需要更新";}
                c.Write(tag,22,222,262,35,15,ready?Indigo:Muted,true).TextWrapping=TextWrapping.NoWrap;
                c.Button(292,211,102,41,"设置",()=>Config(chosen[k],k),"edit","outline",15,tip:(k==0?"红方":"黑方")+"接口设置");
            }
            else
            {
                c.Write(t=="agent"?"本机命令行 Agent":"在这台电脑上执棋",23,167,366,33,17,Dark,true);
                c.Write(t=="agent"?"用 xq.exe 观察、等待和走棋。开始后按 A 复制对弈邀请。":
                    "点击或拖动棋子。两边都选玩家时，可在同一张棋盘上轮流落子。",23,203,365,65,15,Muted);
            }
            int missing=Missing();bool models=role.Any(s=>Match.SlotOf(s)>0);
            startBtn.Caption=missing>=0?"配置接口 "+chosen[missing]:models?"确认模型席位":fresh?"开始对弈":"应用执棋方式";
            startBtn.InvalidateVisual();
            note.Text=(fresh?"开始新局会自动归档已有棋谱。":"")+
                (models?"可为双方选择不同接口。确认调用前，当前选择不会发送棋局。":"本局离线运行。");
            if(warning!=null)warning.Text="";
        }
        for(int i=0;i<2;i++){bodies[i]=p.Put(new Canvas(),36+i*438,147,414,275);Paint(i);}
        if(fresh)onEnter=Commit;
    }
}
