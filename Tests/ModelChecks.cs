using System;
using System.IO;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace Xiangqi;
partial class Checks
{
    static Room TempBoard(string red="api1",string black="human",string fen=null)
    {
        var room=new Room("q"+Guid.NewGuid().ToString("N").Substring(0,17));
        room.Replace(Match.WithSeats(red,black,fen),null);return room;
    }
    static ModelHost StartHost(Room r)
    {
        var m=r.Read();
        return new ModelHost(r,m,new ModelPlan(m.Role("red"),m.Role("black")));
    }
    static Match Tick(ModelHost host)=>host.Step(CancellationToken.None).GetAwaiter().GetResult();
    static void ConcurrentReads()
    {
        var r=TempBoard("human","api1");
        var id=r.Read().id;
        using var stop=new CancellationTokenSource();
        using var ready=new CountdownEvent(4);
        var readers=Enumerable.Range(0,4).Select(index=>Task.Factory.StartNew(()=>{
            int read=0;long version=0;
            ready.Signal();
            do
            {
                var g=r.Read();
                if(g.id!=id||g.revision<version)throw new Exception("reader saw an older game");
                version=g.revision;read++;
                if(read%8==0)Thread.Sleep(1);
            }while(!stop.IsCancellationRequested);
            return read;
        },TaskCreationOptions.LongRunning)).ToArray();
        try
        {
            ready.Wait();
            for(int i=0;i<80;i++)r.Change(null,g=>g.Say("red",i.ToString()));
        }
        finally
        {
            stop.Cancel();
            Task.WaitAll(readers);
        }
        Ok(r.Read().chat.Count==80&&readers.All(t=>t.Result>0),"concurrent readers during replacement");
        var backup=Room.Parse(r.State+".bak");
        Ok(backup.id==id&&backup.chat.Count==79&&backup.revision==r.Read().revision-1,"previous snapshot preserved");
        Console.WriteLine("PASS concurrent readers · "+readers.Sum(t=>t.Result)+" snapshots / 80 writes");
    }
    static void ModelChecks()
    {
        var ct=CancellationToken.None;
        var std=Match.Create();
        var q=ModelQuestion.Create(std,"red",new Profile());
        Ok(q.Legal.Length==44&&q.Legal.Contains("h2e2")&&q.Preview().Contains("h2e2=炮二平五"),"start view");
        Ok(ModelReply.Parse("炮二平五",q).Move=="h2e2","Han");
        Ok(ModelReply.Parse("H2E2",q).Move=="h2e2","case");
        Ok(ModelReply.Parse("馬２進３",q).Move=="h0g2","red alternate Han");
        var blackPosition=Match.Create();blackPosition.Play("h2e2","red");
        var qb=ModelQuestion.Create(blackPosition,"black",new Profile());
        Ok(ModelReply.Parse("马八进七",qb).Move=="h9g7"&&ModelReply.Parse("馬８進７",qb).Move=="h9g7","black alternate Han");
        Ok(ModelReply.Parse("馬８進７！",qb).Error!=null&&!qb.SystemText.Contains("h2e2"),"no prose or forced example");
        var duplicate=new ModelQuestion{Legal=new[]{"a0a1","a0a2"},Notations=new[]{"车一进一","車1進1"}};
        Ok(ModelReply.Parse("车一进一",duplicate).Error!=null,"multiple matches denied");
        Ok(ModelReply.Parse("```json\n{\"move\":\"h2e2\"}\n```",q).Move=="h2e2","fence");
        Ok(ModelReply.Parse("{\"action\":\"h2e2\"}",q).Move=="h2e2","action");
        Ok(ModelReply.Parse("{\"move\":\"h2e2\",\"say\":\"abc\\nabc\"}",q).Say==null,"bad comment dropped");
        foreach(string raw in new[]{null,"","h7e7","h2e2 h7e7","h2e2\nh9g7","I choose h2e2","resign","accept","decline",
            "{\"move\":\"h2e2\",\"action\":\"h9g7\"}","{\"move\":[\"h2e2\"]}","{\"move\":42}","{\"move\":\"cmd\"}",new string('x',16001)})
            Ok(ModelReply.Parse(raw,q).Error!=null,"reject non-action");
        Ok(ModelApi.Decode("{\"output_text\":\"h2e2\"}","responses")=="h2e2","direct output_text");
        Ok(ModelApi.Decode("{\"choices\":[{\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"h2e2\"}]}}]}","chat")=="h2e2","content parts");
        foreach(string url in new[]{"","http://api.example","https://key@example.com","http://192.168.1.42","http://127.0.0.1.invalid",
            "https://example.org/a?secret=xxx","file:///c:/","https://example.org#key","https://example.org/v1/messages","http://localhost/a b"})
            Error("profile",()=>new Profile{Url=url,Model="board"}.Validate());
        Error("profile",()=>new Profile{Url="http://localhost",Model="board",Limit=0}.Validate());
        Error("profile",()=>new Profile{Url="http://localhost",Model="board",Timeout=2}.Validate());
        Error("profile",()=>new Profile{Url="http://localhost",Model="board",Protocol="bad"}.Validate());
        Error("profile",()=>new Profile{Url="http://localhost",Model="board",Secret="abc\r\nfoo"}.Validate());
        Ok(new Profile{Url="http://localhost:11434/v1/",Model="m"}.Validate().AbsolutePath=="/v1/chat/completions","compatible local base");
        Ok(new Profile{Url="http://[::1]:1234",Model="m"}.Validate().AbsolutePath=="/v1/chat/completions","IPv6");
        Ok(new Profile{Url="https://example.com/v1/messages",Model="m",Protocol="messages"}.Validate().AbsolutePath=="/v1/messages","exact messages address");
        Ok(new Profile{Url="https://example.com/prefix/",Model="m",Protocol="responses"}.Validate().AbsolutePath=="/prefix/responses","path prefix");
        Ok(new Profile{Url="https://api.deepseek.com",Model="m"}.Validate().AbsolutePath=="/chat/completions","base without path");
        foreach(string r in new[]{"human","agent","api1","api6"})foreach(string b in new[]{"human","agent","api1","api6"})
        {
            var g=Match.WithSeats(r,b);
            Ok(g.Role("red")==r&&g.Role("black")==b&&g.Watching==(r!="human"&&b!="human"),"role combination");
            if(r.StartsWith("api"))Error("api_seat",()=>g.Actor("red"));
            if(b.StartsWith("api"))Error("api_seat",()=>g.Actor("black"));
            var copy=Match.Replay(g);Ok(copy.Role("red")==r&&copy.Role("black")==b&&copy.apiSession==null,"replay roles");
        }
        Error("bad_role",()=>Match.WithSeats("api0","human"));
        Error("bad_role",()=>Match.WithSeats("human","api7"));
        var legacy=Room.Json.Deserialize<Match>("{\"schema\":1,\"agent\":\"black\",\"redName\":\"我\",\"blackName\":\"Agent\",\"start\":\""+Board.Initial+"\",\"moves\":[],\"chat\":[]}");
        Ok(Match.Replay(legacy).Human=="red"&&!legacy.HasApi,"old save loads");
        var bad=Match.WithSeats("human","api1");bad.blackApi=7;Error("bad_record",()=>Match.Replay(bad));
        var imported=Match.WithSeats("api1","agent");imported.apiSession="do-not-adopt";imported.apiTicket="do-not-adopt";imported.apiIssue="x";
        Ok(!Room.Json.Serialize(imported.Record()).Contains("do-not-adopt")&&Match.Replay(imported).apiSession==null,"import and export offline");
        foreach(string protocol in new[]{"chat","messages","responses"})
        {
            using var server=new LocalModel("h9g7"){Protocol=protocol};
            var p=server.Profile(1);p.Save(1);
            var file=Path.Combine(Room.Base,"models","slot1.bin");
            Ok(!Room.Utf8.GetString(File.ReadAllBytes(file)).Contains(LocalModel.Dummy)&&Profile.Read(1).Secret==LocalModel.Dummy,"DPAPI");
            Ok(!Room.Json.Serialize(Profile.Summary(1)).Contains(LocalModel.Dummy),"safe list");
            var r=TempBoard("human","api1");
            using var host=StartHost(r);
            Ok(r.ApiHosting()&&r.ModelStatus(host.Initial)=="waiting","running");
            Error("host_busy",()=>StartHost(r));
            var g=Tick(host);Ok(server.Count==0&&g.blackCalls==0,"skip out of turn");
            r.Change(g.Token,m=>{
                m.Play("h2e2","red","not-forwarded-comment");
                m.Say("red","not-forwarded-chat");m.Rename("red","private-name");
            });
            g=Tick(host);
            Ok(g.Last.ucci=="h9g7"&&g.blackCalls==1&&g.Last.say=="中路见。"&&g.apiTicket==null,protocol+" legal result "+g.apiIssue);
            Ok(server.Count==1,"one request");
            var header=server.Headers[0];var body=server.Bodies[0];
            Ok(header.StartsWith("POST /v1/"+(protocol=="chat"?"chat/completions":protocol)+" "),"path "+protocol);
            Ok(protocol=="messages"?header.Contains("x-api-key: "+LocalModel.Dummy)&&header.Contains("anthropic-version: "):header.Contains("Authorization: Bearer "+LocalModel.Dummy),"auth scheme "+protocol);
            if(protocol=="responses")Ok(body.Contains("\"store\":false")&&body.Contains("instructions"),"responses payload");
            foreach(var s in new[]{"优先抢占中路","legal","scan","h2e2","h9g7","炮二平五","board","a0","black","quietPlies"})
                Ok(body.Contains(s),"expected field "+s);
            foreach(var s in new[]{r.Folder,r.Name,g.id,g.apiSession,LocalModel.Dummy,"not-forwarded-comment","not-forwarded-chat","private-name","本机测试","apiTicket","slot1.bin"})
                Ok(!body.Contains(s),"safe projection");
            foreach(var secret in new[]{LocalModel.Dummy,p.Url,p.Style,p.Model})
                Ok(!Room.ReadText(r.State).Contains(secret)&&!g.Score().Contains(secret),"saved game excludes private settings");
            var enriched=ModelQuestion.Create(g,"red",new Profile{ShareChat=true,Scan=false}).Preview();
            Ok(enriched.Contains("not-forwarded-comment")&&enriched.Contains("not-forwarded-chat")&&!enriched.Contains("scanKey"),"chat preference");
            Ok(g.HumanUndo()==2,"takeback model pair");
            g=r.Change(g.Token,m=>m.Play("h0g2","red"));g=Tick(host);
            Ok(g.apiSession==null&&g.apiIssue.Contains("上限")&&g.blackCalls==1&&server.Count==1,"budget pauses");
            g=r.Change(g.Token,m=>{m.Undo(1);m.Switch("human","api1");});
            Ok(g.blackCalls==1&&g.apiSession==null,"switch and undo keep billing ceiling");
        }
        using(var test=new LocalModel())
        {
            var p=test.Profile();
            p.Secret="a";Ok(p.Validate()!=null,"local short value is allowed");
            p.Secret=LocalModel.Dummy;
            var msg=Match.Create();msg.Say("red","in chat "+p.Secret);
            var withChat=ModelQuestion.Create(msg,"red",new Profile{ShareChat=true});
            var result=ModelApi.Ask(p,withChat,ct).GetAwaiter().GetResult();
            Ok(test.Count==0&&result.Error.Contains("密钥"),"do not echo key in context");
            string encoded=LocalModel.Dummy.Replace("t","\\u0074");
            test.ReplyText=Room.Json.Serialize(new{choices=new[]{new{message=new{content="{\"move\":\"h2e2\",\"say\":\""+encoded+"\"}"}}}});
            result=ModelApi.Ask(p,q,ct).GetAwaiter().GetResult();
            Ok(test.Count==1&&result.Error!=null&&result.Say==null&&!result.Error.Contains(LocalModel.Dummy),"ignore escaped key echo");
        }
        foreach(int code in new[]{302,400,401,403,404,429,503})
        {
            using var s=new LocalModel(){Code=code,ReplyText="secret error details"};
            var a=ModelApi.Ask(s.Profile(),ModelQuestion.Probe(),ct).GetAwaiter().GetResult();
            Ok(a.Error.Contains("HTTP "+code)&&!a.Error.Contains("secret")&&s.Count==1,"sanitized status, no redirects "+code);
        }
        foreach(var line in new[]{"a0a9","resign","illegal","undo"})
        {
            using var s=new LocalModel(line);s.Profile().Save(1);
            var r=TempBoard();using var h=StartHost(r);var g=Tick(h);
            Ok(g.apiIssue!=null&&g.apiSession==null&&g.moves.Count==0&&g.redCalls==1&&!g.Ended,"reject bad reply "+line);
            Tick(h);Ok(s.Count==1,"no paid retries");
        }
        foreach(bool afterHeaders in new[]{false,true})
        {
            using var s=new LocalModel(delay:5200){DelayBody=afterHeaders};
            var p=s.Profile();p.Timeout=3;
            var clock=Stopwatch.StartNew();
            var a=ModelApi.Ask(p,q,ct).GetAwaiter().GetResult();
            Ok(a.Error!=null&&a.Error.Contains("超时")&&clock.ElapsedMilliseconds<4800,"timeout body="+afterHeaders+" ms="+clock.ElapsedMilliseconds+" err="+a.Error);
        }
        using(var s=new LocalModel(){ReplyText=new string('x',1048577)})
        {
            var a=ModelApi.Ask(s.Profile(),q,ct).GetAwaiter().GetResult();
            Ok(a.Error.Contains("MiB"),"response limit");
        }
        foreach(string change in new[]{"pause","undo","replace","seats","profile","message","cancel"})
        {
            using var s=new LocalModel("h9g7",650);
            var ep=s.Profile();ep.Save(1);
            var r=TempBoard("human","api1");
            r.Change(null,m=>m.Play("h2e2","red"));
            using var h=StartHost(r);using var cancel=new CancellationTokenSource();
            var pending=h.Step(cancel.Token);
            Ok(SpinWait.SpinUntil(()=>s.Count==1,5000),"sent "+change);
            var g=r.Read();Ok(g.apiTicket!=null&&r.ModelStatus(g)=="thinking","pending");
            Error("host_busy",()=>Tick(h));
            switch(change)
            {
                case "pause":r.Change(null,m=>m.PauseModels());break;
                case "undo":r.Change(null,m=>{m.Undo(1);m.Play("h2e2","red");});break;
                case "replace":r.Replace(Match.WithSeats("human","api1"),g.Token);break;
                case "seats":r.Change(null,m=>m.Switch("human","agent"));break;
                case "profile":ep.Model="future-model";ep.Save(1);break;
                case "message":r.Change(null,m=>m.Say("red","等待中"));break;
                case "cancel":cancel.Cancel();break;
            }
            g=pending.GetAwaiter().GetResult();
            if(change=="message")Ok(g.moves.Count==2&&g.Last.ucci=="h9g7"&&g.chat.Count==1,"chat doesn't cost an extra move");
            else Ok(g.moves.Count<=1&&!g.moves.Any(p=>p.side=="black"),"discard obsolete response "+change);
            Ok(s.Count==1&&g.apiTicket==null,"no duplicate after "+change);
        }
        using(var s=new LocalModel("accept"))
        {
            s.Profile().Save(1);
            var r=TempBoard("human","api1");
            using var h=StartHost(r);
            r.Change(null,m=>m.Draw("red","offer"));var g=Tick(h);
            Ok(g.reason=="agreement"&&g.Ended&&g.moves.Count==0&&g.blackCalls==1,"draw response out of turn");
        }
        using(var s=new LocalModel("i0i9"))
        {
            s.Profile().Save(1);
            var r=TempBoard("api1","human","4k4/3R5/9/9/9/9/9/9/9/5K2R w");
            using var h=StartHost(r);var g=Tick(h);
            Ok(g.result=="red"&&g.reason=="checkmate"&&g.apiSession==null&&s.Bodies[0].Contains("wins"),"mate with API");
        }
        using(var red=new LocalModel(replies:i=>i%2==0?"b0c2":"c2b0"))
        using(var black=new LocalModel(replies:i=>i%2==0?"b9c7":"c7b9"){Protocol="messages"})
        {
            red.Profile().Save(1);black.Profile().Save(2);
            var r=TempBoard("api1","api2");
            using var h=StartHost(r);var g=h.Initial;
            for(int i=0;i<10&&!g.Ended;i++)g=Tick(h);
            Ok(g.Ended&&g.reason=="repetition"&&g.moves.Count==8&&red.Count==4&&black.Count==4,"API vs API clean finish");
        }
        Console.WriteLine("PASS model context, protocols, DPAPI, budgets, interruptions, timeouts, takebacks, offers, checkmate and two-model game");
    }
}
