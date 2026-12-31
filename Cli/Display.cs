using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Xiangqi;

static partial class Cli
{
    static bool asJson,ascii;
    static void Emit(object value)
    {
        string s=Room.Json.Serialize(value);
        if (ascii) s=Regex.Replace(s,@"[^\x00-\x7F]",m=>"\\u"+((int)m.Value[0]).ToString("x4"));
        Console.WriteLine(s);
    }

    static string[] Rows(Board b)
    {
        return Enumerable.Range(0,10).Select(i=>new string(b.Cells.Skip((9-i)*9).Take(9).Select(c=>c==0?'.':c).ToArray())).ToArray();
    }
    static string Locations(Board b,bool red)
    {
        var items=new List<string>();
        foreach(char p in (red?Board.Pieces:Board.Pieces.ToLowerInvariant()))
        {
            string at=string.Join(",",Enumerable.Range(0,90).Where(i=>b.Cells[i]==p).Select(Board.Sq));
            if (at!="") items.Add(p+"="+at);
        }
        return string.Join(" ",items);
    }
    static string Summary(Ply m) => m.ucci+" "+m.han+(m.taken==null?"":" x"+m.taken)+(m.check?" +":"");

    static void Show(Match g,string ev,string before=null,Ply played=null,string png=null,string trialAt=null)
    {
        var b=g.Position;
        string actor=options["side"]??(g.agent=="both"||g.agent=="none"?null:g.agent);
        if(actor!=null&&!g.IsAgent(actor))actor=null;
        bool ours=trialAt==null && !g.Ended && b.Side==actor && g.IsAgent(actor);
        var last=g.Last;
        bool brief=options.Has("compact"),only=options.verb=="moves",imagery=options.verb=="image";
        string version=trialAt??g.Token;
        int from=-1;
        if(options.Has("from")) from=Board.Index(options["from"]);
        if (only && options.words.Count==1) from=Board.Index(options.words[0]);
        string roomFlag=room.Name=="main"?"":" --room "+room.Name;
        if (actor!=null && (g.agent=="both" || options.Has("side"))) roomFlag+=" --side "+actor;
        string status=room.ModelStatus(g);
        string next=trialAt!=null?"xq see"+roomFlag:g.Ended?null:
            actor==null||!g.IsAgent(actor) || status=="paused"&&g.ApiTurn!=null?"xq wait --after "+version+roomFlag:
            g.offer==Match.Other(actor)?"xq draw accept|decline --at "+version+roomFlag:
            ours?"xq play <move> --at "+version+" --wait"+roomFlag:"xq wait"+roomFlag;
        if (next!=null) next=".\\xq.exe"+next.Substring(2);
        if (ev=="timeout")
        {
            if (options.Has("after")) next=".\\xq.exe wait --after "+version+roomFlag;
            if (asJson) Emit(new {ok=true,ev,room=room.Name,at=version,turn=b.Side,played,next});
            else Console.WriteLine((played==null?"":"played "+played.ucci+"  ")+"timeout | "+version+" | "+next);
            return;
        }
        var rows=Rows(b);
        var legal=(g.Ended?new List<Move>():b.Legal()).Where(m=>from<0||m.From==from)
            .Select(m=>new { move=m.ToString(), han=b.Notation(m), piece=b.Cells[m.From].ToString(),
                capture=b.Cells[m.To]==0?null:b.Cells[m.To].ToString(), check=b.GivesCheck(m) })
            .Where(m=>(!options.Has("captures")||m.capture!=null) && (!options.Has("checks")||m.check)).ToArray();
        string[] captures=legal.Where(m=>m.capture!=null).Select(m=>m.move+"x"+m.capture).ToArray(),
                 checks=legal.Where(m=>m.check).Select(m=>m.move).ToArray();
        var analysis=options.Has("scan")||options.verb=="scan"?Tactics.Inspect(g):null;
        string note=trialAt==null?null:ev=="review"?"回看":"试走";
        string imageError=null;
        if (options.Has("png") || imagery)
        {
            try { png=ImagePath(g,from,imagery?options.words.FirstOrDefault():null,note); }
            catch(Exception e) when(!imagery) { imageError=e.Message; }
        }
        var recent=g.moves.Skip(Math.Max(0,g.moves.Count-6)).Select(p=>new{p.side,p.ucci,p.han,p.taken,p.check,p.say,p.autoReason}).ToArray();
        var messages=g.chat.Skip(Math.Max(0,g.chat.Count-4)).ToList();
        if (asJson)
        {
            if (imagery) { Emit(new {ok=true,ev,room=room.Name,at=version,turn=b.Side,ply=g.moves.Count,png}); return; }
            var info=new Dictionary<string,object> {
                ["ok"]=true,["ev"]=ev,["room"]=room.Name,["at"]=version,["ply"]=g.moves.Count,
                ["turn"]=b.Side,["agent"]=g.agent,["you"]=actor,["yourTurn"]=ours,["inCheck"]=b.Check(b.Red),
                ["result"]=g.result,["reason"]=g.reason,["drawOffer"]=g.offer,["fen"]=b.Fen,
                ["last"]=recent.LastOrDefault(),["legal"]=legal.Select(m=>m.move).ToArray(),["captures"]=captures,["checks"]=checks,
                ["next"]=next,["seats"]=room.Controllers(g) };
            if (!brief)
            {
                info["board"]=rows; info["axes"]="a..i left to right, 9..0 top to bottom, uppercase red, K general A advisor B elephant N horse R rook C cannon P pawn";
                info["red"]=Locations(b,true); info["black"]=Locations(b,false);
                info["names"]=new {red=g.redName,black=g.blackName}; info["recent"]=recent;
            }
            if (analysis!=null) info["scan"]=analysis;
            if (imageError!=null) info["imageError"]=imageError;
            if (messages.Count>0) info["messages"]=messages;
            if (only) info["details"]=legal;
            if (png!=null) info["png"]=png;
            if (played!=null) info["played"]=played;
            if (before!=null) info["previousAt"]=before;
            if (trialAt!=null) { info["simulation"]=true; info["yourTurn"]=false; }
            Emit(info);
            return;
        }
        if (imagery) { Console.WriteLine(png); return; }
        if (trialAt!=null) Console.WriteLine("PREVIEW  ·  "+note+"，未写入实战");
        if (played!=null) Console.WriteLine("played "+Summary(played));
        Console.WriteLine($"[{ev}] {room.Name}  at={version}  ply={g.moves.Count}  turn={b.Side}  agent={g.agent}"+
            (g.Ended?"  END "+g.result+" "+g.reason:trialAt!=null?"":ours?"  YOUR TURN":"  WAIT")+(b.Check(b.Red)?"  CHECK!":""));
        if(g.HasApi)Console.WriteLine("seats  red="+g.Role("red")+" black="+g.Role("black")+"  API "+status+
            "  calls "+g.redCalls+"/"+g.blackCalls+(g.apiIssue!=null?"  "+g.apiIssue:""));
        if (g.offer!=null) Console.WriteLine("draw offer from "+g.offer);
        if (only)
        {
            foreach(var m in legal) Console.WriteLine($"  {m.piece} {m.move}  {m.han}"+(m.capture!=null?"  x"+m.capture:"")+(m.check?"  +":""));
            Console.WriteLine(legal.Length+" legal");
            return;
        }
        if (last!=null) Console.WriteLine($"last  {last.side} {Summary(last)}"+(last.say==null?"":"  "+last.say));
        foreach(var n in messages) Console.WriteLine($"msg @{n.ply} {n.from}  {n.text}");
        if (!brief)
        {
            Console.WriteLine("   a b c d e f g h i     UPPER = red  /  lower = black");
            for(int i=0;i<10;i++)
            {
                Console.WriteLine($" {9-i} {string.Join(" ",rows[i].ToCharArray())} {9-i}"+
                    (i==0?"   K 将帅   A 仕士   B 相象":i==1?"   N 马     R 车     C 炮     P 兵卒":""));
                if (i==4) Console.WriteLine("   -----------------");
            }
            Console.WriteLine("   a b c d e f g h i");
            Console.WriteLine("red    "+Locations(b,true));
            Console.WriteLine("black  "+Locations(b,false));
            if (recent.Length>1) Console.WriteLine("recent "+string.Join(" ",recent.Select(m=>m.ucci)));
        }
        Console.WriteLine("fen    "+b.Fen);
        if (!g.Ended)
        {
            Console.WriteLine("legal "+legal.Length+"  "+string.Join(" ",legal.Select(m=>m.move)));
            if (captures.Length>0) Console.WriteLine("takes  "+string.Join(" ",captures));
            if (checks.Length>0) Console.WriteLine("checks "+string.Join(" ",checks));
        }
        if (analysis!=null) foreach (var line in analysis.Lines()) Console.WriteLine(line);
        if (imageError!=null) Console.WriteLine("image error  "+imageError);
        if (png!=null) Console.WriteLine("png    "+png);
        if (next!=null) Console.WriteLine("next   "+next);
    }

    static string ImagePath(Match g,int from,string file,string note)
    {
        if (file==null)
        {
            string cache=Path.Combine(Path.GetTempPath(),"XiangqiDesk","r-"+room.Name);
            Directory.CreateDirectory(cache);
            // Distinct paths for simultaneous readers and for variations of the same length.
            file=Path.Combine(cache,"xq-"+g.Token+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".png");
        }
        string path=Path.GetFullPath(file);
        if (!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)) throw new GameError("bad_path","图片文件名须以 .png 结尾。");
        if (!Directory.Exists(Path.GetDirectoryName(path))) throw new GameError("bad_path","图片目录不存在。");
        BoardArt.Export(g,path,from,options.Has("flip"),note);
        return path;
    }
}
