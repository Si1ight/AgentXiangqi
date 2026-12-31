using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

namespace Xiangqi;

partial class Checks
{
    static void Integration(string exe)
    {
        exe=Path.GetFullPath(exe);
        if(!File.Exists(exe)) throw new FileNotFoundException(exe);
        var id="qa"+Guid.NewGuid().ToString("N").Substring(0,20);
        var room=new Room(id);
        var scratch=Path.Combine(Path.GetTempPath(),id);
        Directory.CreateDirectory(scratch);
        var processes=new List<Process>();
        Process Launch(string line)
        {
            var p=Process.Start(new ProcessStartInfo(exe,line+" --room "+id+" --json"){
                RedirectStandardError=true,RedirectStandardOutput=true,
                StandardOutputEncoding=Room.Utf8,StandardErrorEncoding=Room.Utf8,
                UseShellExecute=false,CreateNoWindow=true });
            processes.Add(p);
            return p;
        }
        Dictionary<string,object> Collect(Process p,string error=null)
        {
            var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(15000)) {p.Kill();throw new Exception("CLI timeout");}
            string s=stdout.Result.Trim();
            if(s.Length==0) throw new Exception(p.StartInfo.Arguments+" empty response "+stderr.Result);
            var o=Room.Json.Deserialize<Dictionary<string,object>>(s);
            if (error=="race") return o;
            if(error==null)
                Ok(p.ExitCode==0 && (bool)o["ok"],"command "+p.StartInfo.Arguments+" "+s.Substring(0,Math.Min(160,s.Length)));
            else Ok(p.ExitCode!=0 && !(bool)o["ok"] && (string)o["error"]==error,"expected "+error+" for "+p.StartInfo.Arguments+" got "+s);
            return o;
        }
        Dictionary<string,object> Run(string line,string error=null) => Collect(Launch(line),error);
        Process Waiting(string cmd,string side)
        {
            var p=Launch(cmd+" --timeout 7");
            var timer=Stopwatch.StartNew();
            while (!room.Waiting(side) && !p.HasExited && timer.ElapsedMilliseconds<4000) Thread.Sleep(20);
            Ok(room.Waiting(side),"wait presence "+cmd);
            return p;
        }
        void Event(Process p,string evt)
        {
            var result=Collect(p);
            Ok((string)result["ev"]==evt,"expected "+evt+" got "+result["ev"]);
        }
        try
        {
            var first=Run("see --ascii");
            string v=(string)first["at"];
            Ok((string)first["fen"]==Board.Initial,"initial CLI");
            Run("play h2e2","not_your_turn");
            Run("see --bad-flag","arguments");
            Run("play a0a1 --side red","not_agent");
            Run("wait --timeout 1");
            var wait=Waiting("wait --name Tester --scan","black");
            var g=room.Read();
            Ok(g.blackName=="Tester","join");
            room.Change(g.Token,m=>m.Play("h2e2","red"));
            Event(wait,"turn");
            g=room.Read();
            string at=g.Token;
            Run("play h9g7 --at "+v,"stale");
            Run("play a9a1 --at "+at,"illegal_move");
            var vary=Run("try h9g7 h0g2 --at "+at+" --scan");
            Ok((bool)vary["simulation"] && !(bool)vary["yourTurn"] && room.Read().Token==at,"preview");
            var img=Path.Combine(scratch,"棋盘.png");
            Run("image \""+img+"\" --flip --from h9");
            byte[] png=File.ReadAllBytes(img);
            Ok(png.Length>20000 && png[0]==137 && png[1]==80,"image");
            var subset=Run("moves h9");
            Ok(((System.Collections.IList)subset["details"]).Count==2,"filtered move list");
            var playing=Waiting("play 马8进7 --at "+at+" --say 守中 --wait","black");
            g=room.Read();
            Ok(g.Last.ucci=="h9g7" && g.Last.say=="守中" && g.Position.Red,"play and wait commits first");
            room.Change(g.Token,m=>m.Say("red","还在吗？"));
            Event(playing,"message");
            var after=Waiting("wait --after "+room.Read().Token,"any");
            Run("say 在的");
            Event(after,"changed");
            var watch=Waiting("wait","black");
            room.Change(null,m=>m.Play("h0g2","red"));
            Event(watch,"turn");
            var snapshot=room.Read();
            var race=Enumerable.Range(0,8).Select(i=>Launch("play b9c7 --at "+snapshot.Token)).ToArray();
            var answers=race.Select(p=>Collect(p,"race")).ToList();
            Ok(answers.Count(x=>(bool)x["ok"])==1 && answers.Count(x=>x.ContainsKey("error")&&(string)x["error"]=="stale")==7,
                "duplicate concurrent submissions");
            Ok(room.Read().moves.Count==4 && room.Read().revision==snapshot.revision+1,"single commit");
            Console.WriteLine("8 writers · 1 committed, 7 stale");
            var undo=Waiting("wait","black");
            room.Change(null,m=>m.Undo(m.HumanUndo()));
            Event(undo,"undo");
            g=room.Read();
            Ok(g.chat.Count==2 && g.moves.Count==2,"undo preserves chat");
            var review=Run("see --ply 1");
            Ok((bool)review["simulation"] && room.Read().Token==g.Token,"review");
            var json=Path.Combine(scratch,"对局 01.json");
            Run("save \""+json+"\"");
            Run("save \""+json+"\"","exists");
            Run("new","in_progress");
            var another=Waiting("wait","black");
            Run("new --at "+g.Token+" --agent both");
            Event(another,"new_game");
            Ok(Directory.GetFiles(room.Archive,"*.json").Length==1,"auto archive");
            Run("wait --timeout 1","side_required");
            Run("play b0c2 --side red");
            Run("play h9g7 --side black");
            Run("play h0g2 --side black","not_your_turn");
            var loaded=Run("load \""+json+"\" --at "+room.Read().Token);
            Ok((string)loaded["fen"]==g.Fen && room.Read().Token!=g.Token,"replay record");
            var draw=Waiting("wait","black");
            room.Change(null,m=>m.Draw("red","offer"));
            Event(draw,"draw_offer");
            Run("draw decline");
            var ending=Waiting("wait","black");
            room.Change(null,m=>m.Resign("red"));
            Event(ending,"game_over");
            Run("new --agent red --fen \"4k4/3R5/9/9/9/9/9/9/9/5K2R w\"");
            var final=Run("play i0i9 --wait --timeout 1");
            Ok((string)final["result"]=="red" && (string)final["reason"]=="checkmate","terminal move");
            Run("new --agent none");
            Run("play b0c2","local_only");
            Console.WriteLine("CLI · wait / turn / message / change / undo / load / end / PNG verified");
        }
        finally
        {
            foreach(var p in processes) {if(!p.HasExited) p.Kill(); p.Dispose();}
            // Only remove the random disposable room and files created in this test.
            if (room.Name==id && Path.GetFileName(room.Folder)=="r-"+id && Path.GetFileName(scratch)==id)
            {
                foreach(var folder in new[]{room.Archive,room.Folder,scratch})
                {
                    if(!Directory.Exists(folder))continue;
                    foreach(var file in Directory.GetFiles(folder)) File.Delete(file);
                    Directory.Delete(folder,false);
                }
            }
        }
    }
}
