using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Xiangqi;
partial class Checks
{
    static void ModelCli(string exe)
    {
        var r=TempBoard("agent","api4");
        var children=new List<Process>();
        Process Start(string args,bool secret=false)
        {
            var config=new ProcessStartInfo(Path.GetFullPath(exe),args+" --room "+r.Name+" --json"){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true,
                StandardOutputEncoding=Room.Utf8,StandardErrorEncoding=Room.Utf8,RedirectStandardInput=secret
            };
            var p=Process.Start(config);children.Add(p);
            if(secret){p.StandardInput.WriteLine(LocalModel.Dummy);p.StandardInput.Close();}
            return p;
        }
        Dictionary<string,object> End(Process p,string err=null)
        {
            var std=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(25000)){p.Kill();throw new Exception("model CLI timed out "+p.StartInfo.Arguments);}
            string output=std.Result.Trim();
            Ok(!output.Contains(LocalModel.Dummy)&&!stderr.Result.Contains(LocalModel.Dummy),"no key in output");
            var obj=Room.Json.Deserialize<Dictionary<string,object>>(output);
            if(err==null)Ok(p.ExitCode==0&&(bool)obj["ok"],"CLI "+p.StartInfo.Arguments+" "+output.Substring(0,Math.Min(output.Length,600)));
            else Ok(p.ExitCode!=0&&!(bool)obj["ok"]&&(string)obj["error"]==err,"rejected "+err+" "+p.StartInfo.Arguments);
            return obj;
        }
        Dictionary<string,object> Run(string args,string err=null)=>End(Start(args),err);
        void Wait(Func<bool> check,string what)=>Ok(SpinWait.SpinUntil(check,12000),what);
        try
        {
            using var probe=new LocalModel();
            string set="api set --slot 4 --model cli-test --label Test --key-stdin --url ";
            End(Start(set+probe.Address,true));
            Run("api set --slot 4 --url http://127.0.0.1 --model mock --force","arguments");
            Run("api test --slot 4","api_off");
            Run("api list");
            Run("api set --slot 4 --url http://127.0.0.1 --model mock --no-key","exists");
            Run("api test --slot 4 --allow-api");
            Ok(probe.Count==1&&!probe.Bodies[0].Contains(Board.Initial)&&probe.Headers[0].Contains(LocalModel.Dummy),"explicit synthetic CLI test");
            Run("host --once","api_off");
            Run("new --agent black --red api4","arguments");
            Run("new --red api9 --black agent","bad_role");
            Run("new --red api4 --black agent","in_progress");
            var g=Run("new --red agent --black api4 --at "+r.Read().Token);
            Ok((string)g["you"]=="red"&&(bool)g["yourTurn"],"one local agent");
            Run("seats --black human","need_version");
            Run("play h7e7 --side black","api_seat");
            Run("context --side black","not_your_turn");
            var q=Run("context --no-scan --ascii");
            Ok(q.ContainsKey("context")&&!Room.Json.Serialize(q["context"]).Contains("scanKey"),"offline projection");
            var wait=Run("play h2e2 --at "+g["at"]+" --wait --timeout 2");
            Ok((string)wait["ev"]=="api_paused"&&probe.Count==1,"controller paused initially");
            using var bot=new LocalModel("h9g7",420);
            End(Start(set+bot.Address+" --force",true));
            var host=Start("host --allow-api --timeout 45");
            Wait(()=>bot.Count==1,"CLI host issued request");
            var turn=Run("wait --side red --timeout 5");
            Ok((string)turn["ev"]=="turn"&&(bool)turn["yourTurn"]&&r.Read().Last.ucci=="h9g7","host wakes agent");
            Run("host --allow-api","host_busy");
            Run("play h7e7 --side black","api_seat");
            Run("api pause --at "+g["at"],"stale");
            Run("api pause --at "+r.Read().Token);
            End(host);
            Ok(!r.ApiHosting()&&r.Read().apiSession==null&&bot.Count==1,"paused process released");
            var current=r.Read();
            Run("seats --red human --black api4 --at "+current.Token);
            Ok(r.Read().Fen==current.Fen&&r.Read().moves.Count==2&&r.Read().blackCalls==1,"seat changes preserve game");
            Run("play h0g2","local_only");
            var path=Path.Combine(Path.GetDirectoryName(Room.Base),Path.GetFileName(Room.Base)+".json");
            try
            {
                Run("save \""+path+"\"");
                string json=Room.ReadText(path);
                Ok(!json.Contains(LocalModel.Dummy)&&!json.Contains("cli-test")&&!json.Contains(bot.Address),"portable JSON");
                Run("load \""+path+"\" --at "+r.Read().Token);
                Ok(r.Read().apiSession==null&&r.Read().blackApi==4&&r.Read().blackCalls==1,"restored but disabled");
            }finally{if(File.Exists(path))File.Delete(path);}
            Run("new --red api4 --black human --at "+r.Read().Token);
            using var nope=new LocalModel("resign");
            End(Start(set+nope.Address+" --force",true));
            Run("host --once --allow-api","api_paused");
            Ok(r.Read().moves.Count==0&&r.Read().apiSession==null&&r.Read().redCalls==1&&nope.Count==1,"illegal pauses");
            End(Start(set+probe.Address+" --force",true));
            Run("host --once --allow-api");
            Ok(r.Read().Last.ucci=="h2e2"&&r.Read().redCalls==2&&probe.Count==2,"manual retry");
            Run("host --once --allow-api");
            Ok(probe.Count==2,"no duplicate after one shot");
            Run("new --red api4 --black api4 --at "+r.Read().Token);
            using var arena=new LocalModel(replies:i=>new[]{"h2e2","h9g7","h0g2","b9c7"}[i%4]);
            End(Start(set+arena.Address+" --force",true));
            var stop=Run("host --allow-api --calls 3 --timeout 35");
            Ok((string)stop["ev"]=="call_limit"&&r.Read().moves.Count==3&&arena.Count==3&&r.Read().apiSession==null,"headless auto play ceiling");
            Run("api clear --slot 4","arguments");
            Run("api clear --slot 4 --force");
            Run("host --once --allow-api","profile");
            Ok(!Profile.Exists(4),"removed profile");
            Console.WriteLine("PASS CLI HTTP integration, profile stdin, model seats, host/agent, load, pause and explicit retries");
        }
        finally
        {
            foreach(var p in children){if(!p.HasExited)p.Kill();p.Dispose();}
        }
    }
}
