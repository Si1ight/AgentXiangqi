using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Xiangqi;
static partial class Cli
{
    const string ApiHelp=@"象棋  /  模型接口
  xq api list                              列出 6 个本机配置，不显示密钥
  xq api set --slot 1 --model MODEL --url URL --protocol chat --key-stdin
  xq api set --slot 2 --model MODEL --url http://127.0.0.1:11434/v1 --no-key
  xq api test --slot 1 --allow-api         向选定接口提交一次虚拟测试
  xq api clear --slot 1 --force            清除此配置
  xq new --room match --red agent --black api1
  xq host --room match --allow-api --timeout 300 --calls 12
  xq api pause --room match --at 版本
  xq context --room match --json           预览局面，支持 --share-chat、--no-scan
set 还可使用 --label 昵称 --style 棋风 --timeout 45 --limit 60 --share-chat --no-scan
协议可选 chat、responses、messages。--limit 是每方每局请求上限。覆盖已有配置需 --force。
密钥仅用客户端密码框或经重定向的标准输入传入，请勿写入命令参数或聊天。
仅 test 和 host 会联网调用模型，可能产生费用。--once 只处理当前一步。";
    static void NeedAt(string token)
    {
        if(string.IsNullOrEmpty(token))throw new GameError("need_version","请先 see，并带 --at 当前版本。");
    }
    static void NeedApi()
    {
        if(!options.Has("allow-api"))
            throw new GameError("api_off","此操作会调用模型并可能计费，确认后请加 --allow-api。");
    }
    static void ApiConfig()
    {
        var a=options;
        string op=a.words.FirstOrDefault()??"help";
        if(op=="help")
        {
            a.Check("",0,1);
            if(asJson)Emit(new{ok=true,help=ApiHelp});else Console.WriteLine(ApiHelp);
            return;
        }
        if(op=="list")
        {
            a.Check("",1,1);
            if(asJson)Emit(new{ok=true,profiles=Enumerable.Range(1,6).Select(Profile.Summary).ToArray()});
            else for(int i=1;i<=6;i++)
            {
                string text="尚未设置";
                try{if(Profile.Exists(i)){var p=Profile.Read(i);text=p.Caption(i)+"  "+p.Model+"  "+p.ProtocolText()+"  "+p.Address().Authority+"  每方 "+p.Limit+" 次";}}
                catch(GameError){text="无法读取，请重新设置";}
                Console.WriteLine("API "+i+"  "+text);
            }
            return;
        }
        var slot=a.Number("slot",0,1,6);
        if(slot==0)throw new GameError("arguments","请指定 --slot 1 至 6，详见 xq api。");
        if(op=="set")
        {
            a.Check("url model label style slot timeout limit key-stdin no-key share-chat no-scan protocol force",1,1);
            if(Profile.Exists(slot)&&!a.Has("force"))throw new GameError("exists","此编号已有设置，确认覆盖请用 --force。");
            if(a.Has("key-stdin")==a.Has("no-key"))
                throw new GameError("arguments","请选择 --key-stdin 或 --no-key，命令行不接受明文密钥。");
            var p=new Profile{Label=a["label"],Model=a["model"],Url=a["url"],Protocol=a["protocol"]??"chat",Style=a["style"],
                Timeout=a.Number("timeout",45,3,180),Limit=a.Number("limit",60,1,1000),Scan=!a.Has("no-scan"),ShareChat=a.Has("share-chat")};
            p.Validate();
            if(a.Has("key-stdin"))
            {
                if(!Console.IsInputRedirected)throw new GameError("key_input","请通过管道传入密钥，或用客户端密码框填写。");
                p.Secret=(Console.ReadLine()??"").TrimStart('\ufeff').Trim();
                if(p.Secret=="")throw new GameError("key_input","未读到密钥，原设置未改变。");
            }
            p.Save(slot);
            if(asJson)Emit(new{ok=true,profile=Profile.Summary(slot)});else Console.WriteLine("已保存接口 "+slot+"。");
            return;
        }
        if(op=="test")
        {
            a.Check("slot allow-api",1,1);NeedApi();
            var p=Profile.Read(slot);
            var result=ModelApi.Ask(p,ModelQuestion.Probe(),CancellationToken.None).GetAwaiter().GetResult();
            if(result.Error!=null)throw new GameError("api_test",result.Error);
            if(asJson)Emit(new{ok=true,slot,ev="connected"});else Console.WriteLine("接口 "+slot+" 连接成功，返回合法着法。");
            return;
        }
        if(op=="clear")
        {
            a.Check("slot force",1,1);
            if(!a.Has("force"))throw new GameError("arguments","清除接口配置需要 --force。");
            Profile.Forget(slot);
            if(asJson)Emit(new{ok=true,slot,ev="cleared"});else Console.WriteLine("已清除接口 "+slot+"。");
            return;
        }
        throw new GameError("arguments","请使用 xq api 查看接口命令。");
    }

    static void Host()
    {
        var a=options;
        a.Check("allow-api once timeout calls at");
        NeedApi();
        if(a.Has("once")&&a.Has("calls"))throw new GameError("arguments","--once 和 --calls 任选一个。");
        int seconds=a.Number("timeout",300,0,86400),max=a.Number("calls",2000,1,2000);
        var g=room.Read();g.Require(a["at"]);
        if(g.Ended)throw new GameError("game_over","此局已结束。");
        if(!g.HasApi)throw new GameError("no_api","本局未设置 API 席位。");
        if(a.Has("once")&&g.ApiTurn==null){Show(g,"waiting");return;}
        var plan=new ModelPlan(g.Role("red"),g.Role("black"));
        using var cancel=new CancellationTokenSource();
        if(seconds>0)cancel.CancelAfter(TimeSpan.FromSeconds(seconds));
        ConsoleCancelEventHandler stop=(_,evt)=>{evt.Cancel=true;cancel.Cancel();};
        Console.CancelKeyPress+=stop;
        string ev="api_paused",error=null;
        int initial=g.redCalls+g.blackCalls;
        try
        {
            using var api=new ModelHost(room,g,plan);
            if(!asJson)Console.WriteLine("正在托管房间 "+room.Name+" 的模型席位。按 Ctrl+C 暂停。");
            while(!cancel.IsCancellationRequested)
            {
                g=room.Read();
                if(g.id!=api.Initial.id){ev="new_game";break;}
                if(g.Ended){ev="game_over";break;}
                if(!api.Owns(g)){error=g.apiIssue;break;}
                if(g.ApiTurn==null)
                {
                    if(a.Has("once")){ev="waiting";break;}
                    cancel.Token.WaitHandle.WaitOne(125);continue;
                }
                int before=g.moves.Count;
                g=api.Step(cancel.Token).GetAwaiter().GetResult();
                if(g.id!=api.Initial.id){ev="new_game";break;}
                if(!asJson&&g.moves.Count==before+1)Console.WriteLine("第 "+g.moves.Count+" 步  "+Match.SideCn(g.Last.side)+"  "+Summary(g.Last));
                if(g.Ended){ev="game_over";break;}
                if(!api.Owns(g)){error=g.apiIssue;break;}
                if(a.Has("once")){ev=g.moves.Count==before+1?"played":"step";break;}
                if(g.redCalls+g.blackCalls-initial>=max){ev="call_limit";break;}
                cancel.Token.WaitHandle.WaitOne(550);
            }
            if(cancel.IsCancellationRequested)ev="stopped";
        }
        finally{Console.CancelKeyPress-=stop;}
        if(error!=null)throw new GameError("api_paused",error);
        Show(room.Read(),ev);
    }
}
