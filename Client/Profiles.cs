using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

sealed partial class Desk
{
    void Profiles(int slot,Action<int> back)
    {
        var drafts=new Dictionary<int,Profile>();
        var previous=new Dictionary<int,Profile>();
        var keep=new HashSet<int>();
        var invalid=new HashSet<int>();
        void Read(int i)
        {
            if(drafts.ContainsKey(i))return;
            try
            {
                if(Profile.Exists(i))
                {
                    var ep=Profile.Read(i);previous[i]=ep;
                    if(ep.Secret.Length>0)keep.Add(i);
                    drafts[i]=new Profile{Label=ep.Label,Model=ep.Model,Url=ep.Url,Style=ep.Style,Protocol=ep.Protocol,
                        Timeout=ep.Timeout,Limit=ep.Limit,ShareChat=ep.ShareChat,Scan=ep.Scan};return;
                }
            }
            catch{invalid.Add(i);}
            drafts[i]=new Profile();
        }
        void Edit(int which)
        {
            Read(which);
            var ep=drafts[which];
            var p=SheetBox("模型接口设置",840,964);
            keepDialog=true;onBack=()=>back(0);
            p.Write("独立保存至当前 Windows 账户",446,31,425,36,15,Muted,align:TextAlignment.Right);
            void Head(string label,double x,double y,double w)=>p.Write(label,x,y,w,26,15,Indigo,true);
            TextBox Field(string title,string value,double x,double y,double w,int length,bool mono=false)
            {
                var box=p.Put(Input(title),x,y,w,42);
                box.MaxLength=length;box.Text=value??"";
                if(mono)box.FontFamily=new FontFamily(Mono);
                return box;
            }
            Head("配置名称    ·    可选",37,165,291);Head("模型 ID    ·    使用服务商或本机服务的模型标识",350,165,575);
            var label=Field("配置名称",ep.Label,36,194,292,18);
            var model=Field("模型 ID",ep.Model,348,194,580,144,true);
            Head("对话协议",37,254,207);
            var hint=p.Write("",209,255,719,28,14,Muted,align:TextAlignment.Right);
            var protocols=new List<Btn>();
            string[] ids={"chat","responses","messages"},names={"Chat Completions","Responses","Messages"};
            void Protocol(string id)
            {
                ep.Protocol=id;
                for(int k=0;k<protocols.Count;k++)
                {
                    protocols[k].Chosen=ids[k]==id;protocols[k].InvalidateVisual();
                }
                hint.Text=id=="messages"?"使用 /messages，密钥放在 x-api-key。":id=="responses"?"使用 /responses，附带 store=false。":"适配 /chat/completions，也可填写基础地址。";
            }
            for(int k=0;k<3;k++)
            {
                int at=k;
                protocols.Add(p.Button(36+k*302,282,288,43,names[k],()=>Protocol(ids[at]),kind:"option",size:16));
            }
            Protocol(ep.Protocol);
            Head("接口地址    ·    HTTPS 或本机回环 HTTP",37,342,393);
            p.Write("例如  https://api.deepseek.com  或  http://127.0.0.1:11434/v1",417,344,510,25,13.5,Muted,align:TextAlignment.Right);
            var url=Field("接口基础地址或完整请求地址",ep.Url,36,371,892,1000,true);
            var keyCaption=p.Write("",37,428,400,26,14.5,Indigo,true);
            var password=p.Put(new PasswordBox{PasswordChar='●',Password=ep.Secret??"",FontFamily=new FontFamily(Sans),
                MaxLength=2048,FontSize=15,Foreground=C(Dark),Background=C("FBF4E6"),BorderBrush=C("CBB796"),
                BorderThickness=new Thickness(1),Padding=new Thickness(9,0,9,0),VerticalContentAlignment=VerticalAlignment.Center,
                ToolTip="密钥经过 Windows 当前用户加密保存。新输入会替换旧密钥。"},36,457,483,42);
            AutomationProperties.SetName(password,"API 密钥");
            bool had=previous.TryGetValue(which,out var old)&&old.Secret.Length>0;
            Btn drop=null;
            void KeyLabel()
            {
                keyCaption.Text=had&&keep.Contains(which)?"API 密钥    ·    留空沿用已保存的密钥":"API 密钥    ·    免密服务可留空";
                if(drop!=null){drop.Caption=keep.Contains(which)?"不用旧密钥":"沿用旧密钥";drop.InvalidateVisual();}
            }
            if(had)drop=p.Button(394,418,125,39,"",()=>{if(!keep.Remove(which))keep.Add(which);KeyLabel();},kind:"plain",size:14);
            KeyLabel();
            Head("超时  /  秒",541,428,149);Head("每方每局调用上限",722,428,210);
            var timeout=Field("超时秒数 3 至 180",ep.Timeout.ToString(),539,457,160,3,true);
            var limit=Field("每方每局调用上限 1 至 1000",ep.Limit.ToString(),719,457,209,4,true);
            Head("棋风偏好    ·    可选，例如先稳固中路，再找机会进攻",37,515,813);
            var style=Field("可选的棋风偏好",ep.Style,36,544,892,240);
            Btn share=null,scan=null;
            void Toggle()
            {
                share.Caption="转发消息  ·  "+(ep.ShareChat?"开":"关");share.Chosen=ep.ShareChat;share.InvalidateVisual();
                scan.Caption="战术分析  ·  "+(ep.Scan?"开":"关");scan.Chosen=ep.Scan;scan.InvalidateVisual();
            }
            share=p.Button(36,608,188,44,"",()=>{ep.ShareChat=!ep.ShareChat;Toggle();},"message","option",15,"随棋转发最近 8 条消息和附言");
            scan=p.Button(237,608,183,44,"",()=>{ep.Scan=!ep.Scan;Toggle();},"axis","option",15,"提供受威胁棋子、回吃和一步胜负");
            Toggle();
            p.Write("默认提供棋盘、最近 16 步和合法走法。战术分析会补充回吃威胁和一步胜负。",440,606,485,56,15,Muted);
            var status=p.Write("",37,675,887,61,15,Indigo);
            void Status(string s,bool err=false){status.Foreground=C(err?Red:Indigo);status.Text=s;}
            Status(invalid.Contains(which)?"旧配置无法读取，可重新填写。":"测试会向所填地址发送一次虚拟着法请求，可能计费。预览和保存均不联网。",invalid.Contains(which));
            void Capture()
            {
                ep.Label=label.Text.Trim();ep.Url=url.Text.Trim();ep.Model=model.Text.Trim();ep.Secret=password.Password;
                ep.Style=style.Text.Trim();
                int.TryParse(timeout.Text,out ep.Timeout);int.TryParse(limit.Text,out ep.Limit);
            }
            Profile Prepare()
            {
                Capture();
                var e=new Profile{Label=ep.Label,Model=ep.Model,Url=ep.Url,Secret=ep.Secret,Timeout=ep.Timeout,Limit=ep.Limit,
                    Style=ep.Style,Scan=ep.Scan,ShareChat=ep.ShareChat,Protocol=ep.Protocol};
                if(e.Secret==""&&had&&keep.Contains(which))
                {
                    if(!string.Equals(old.Address().GetLeftPart(UriPartial.Authority),e.Address().GetLeftPart(UriPartial.Authority),StringComparison.OrdinalIgnoreCase))
                        throw new GameError("profile","服务地址已更换。请重新填写密钥，或选择「不用旧密钥」。");
                    e.Secret=old.Secret;
                }
                e.Validate();return e;
            }
            for(int i=1;i<=6;i++)
            {
                int n=i;
                var btn=p.Button(36+(n-1)*151,101,137,43,"接口  "+n,()=>{if(n==which)return;Capture();Edit(n);},kind:"option",size:16);
                btn.Chosen=which==n;
                if(Profile.Exists(n))p.Art(143+(n-1)*151,114,19,16,d=>Circle(d,C(Indigo),null,9,8,3.3));
            }
            void PauseAffected()
            {
                if(ModelRunning&&(game.redApi==which||game.blackApi==which))PauseCurrent();
            }
            Btn test=null;
            async void Test()
            {
                if(ping!=null)return;
                try
                {
                    var target=Prepare();
                    using var token=new CancellationTokenSource();
                    ping=token;test.IsEnabled=false;
                    Status("正在测试 "+target.Address().Authority+"，请稍候…");
                    var result=await ModelApi.Ask(target,ModelQuestion.Probe(),token.Token);
                    if(!token.IsCancellationRequested)
                        Status(result.Error==null?"连接成功，模型按要求返回了合法着法。":"测试未通过  ·  "+result.Error,result.Error!=null);
                }
                catch(GameError ex){Status(ex.Message,true);}
                catch(Exception){Status("测试失败，请检查服务与协议。",true);}
                finally{if(modal!=null&&modal.Children[0]==p)ping=null;test.IsEnabled=true;}
            }
            void SaveProfile()
            {
                try
                {
                    var cfg=Prepare();
                    PauseAffected();cfg.Save(which);
                    CloseSheet();back(which);Alert("接口 "+which+" 已保存。确认模型席位后才会开始调用。",true);
                }
                catch(GameError ex){Status(ex.Message,true);}
                catch(Exception){Status("保存失败，请检查本机数据目录。",true);}
            }
            test=p.Button(36,752,152,52,"测试连接",Test,"api","outline",16);
            p.Button(199,752,163,52,"预览上下文",()=>{Capture();ContextSheet(ep,()=>Edit(which));},"scroll","outline",15.5);
            if(Profile.Exists(which))
                p.Button(374,752,114,52,"清除配置",()=>{
                    Capture();
                    var c=SheetBox("清除接口 "+which,294,528);keepDialog=true;onBack=()=>Edit(which);
                    c.Write("此操作会移除本机保存的地址、模型和密钥。当前房间正在使用该配置的模型将暂停。",35,103,456,90,16,Dark);
                    c.Button(35,209,211,50,"取消",BackSheet,kind:"outline");
                    c.Button(258,209,235,50,"确认清除",()=>{
                        try{PauseAffected();Profile.Forget(which);CloseSheet();back(0);}
                        catch{Alert("清除失败，请检查本机数据目录。");}
                    },kind:"primary",size:19);
                },kind:"plain",size:15);
            p.Button(550,752,151,52,"返回",BackSheet,kind:"outline",size:16);
            p.Button(715,752,213,52,"保存配置",SaveProfile,kind:"primary",size:20);
        }
        Edit(slot);
    }
    void ContextSheet(Profile profile,Action back)
    {
        var p=SheetBox("模型上下文预览",791,933);keepDialog=true;onBack=back;
        bool sample=game.Ended;
        var snapshot=sample?Match.Create():game;
        var side=snapshot.ApiTurn??snapshot.Position.Side;
        p.Write((sample?"示例棋局":"当前实战")+"    ·    "+Match.SideCn(side)+"视角    ·    仅本机预览    ·    "+
            (profile.ShareChat?"含最近消息":"不含消息")+"    ·    "+(profile.Scan?"含战术分析":"基础局面"),36,105,862,34,16,Indigo,true);
        var box=p.Put(Input("提供给模型的规则和棋局"),36,151,861,536);
        box.FontFamily=new FontFamily(Mono);box.Padding=new Thickness(16);box.VerticalContentAlignment=VerticalAlignment.Top;
        box.TextWrapping=TextWrapping.Wrap;box.MaxLength=0;box.IsReadOnly=true;box.AcceptsReturn=true;
        box.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        Btn raw=null;
        try
        {
            var question=ModelQuestion.Create(snapshot,side,profile);
            var view=question.Preview();
            var body=Room.Json.Serialize(ModelApi.Payload(profile,question));
            box.Text=view;
            bool showingBody=false;
            raw=p.Button(36,714,243,47,"查看请求正文",()=>{
                showingBody=!showingBody;
                raw.Caption=showingBody?"返回棋局概览":"查看请求正文";
                box.Text=showingBody?body:view;box.ScrollToHome();
            },kind:"outline",size:16);
            p.Write(profile.ProtocolText()+"    ·    不含请求头",292,726,331,31,14.5,Muted,align:TextAlignment.Center);
        }
        catch{box.Text="当前局面无法预览。";}
        p.Button(642,714,255,47,"返回接口设置",BackSheet,kind:"indigo",size:17);
    }
}
