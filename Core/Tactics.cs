using System;
using System.Collections.Generic;
using System.Linq;

namespace Xiangqi;

// Exact short variations, no evaluation weights. Keys are moves in fixed red-bottom coordinates.
public sealed class Tactics
{
    public List<string> threatsIfPassed=new List<string>();
    public List<string> wins=new List<string>();
    public List<string> draws=new List<string>();
    public List<string> losses=new List<string>();
    public Dictionary<string,string[]> allowsWin=new Dictionary<string,string[]>();
    public Dictionary<string,string[]> canBeTaken=new Dictionary<string,string[]>();
    public static Tactics Inspect(Match game)
    {
        var t=new Tactics();
        if (game.Ended) return t;
        var b=game.Position;
        string us=b.Side,them=Match.Other(us);
        // A hypothetical turn swap here is for the threat map only.
        b.Red=!b.Red;
        foreach(var m in b.Legal())
            if(b.Cells[m.To]!=0) t.threatsIfPassed.Add(m+"x"+b.Cells[m.To]);
        b.Red=!b.Red;
        foreach(var m in b.Legal())
        {
            string name=m.ToString();
            var g=game.Branch(m);
            if (g.Ended)
            {
                (g.result==us?t.wins:g.result=="draw"?t.draws:t.losses).Add(name);
                continue;
            }
            var c=g.Position;
            var replies=c.Legal();
            var taking=replies.Where(r=>r.To==m.To).Select(r=>r.ToString()).ToArray();
            if(taking.Length>0) t.canBeTaken[name]=taking;
            var winning=replies.Where(r=>g.Branch(r).result==them).Select(r=>r.ToString()).ToArray();
            if(winning.Length>0) t.allowsWin[name]=winning;
        }
        return t;
    }
    public string[] Lines()
    {
        string Many(IEnumerable<string> xs)=>xs.Any()?string.Join(" ",xs):"-";
        string Pairs(Dictionary<string,string[]> xs)=>Many(xs.Select(kv=>kv.Key+">"+string.Join(",",kv.Value)));
        return new[] {
            "若轮对方可吃  "+Many(threatsIfPassed), "本步可胜  "+Many(wins),
            "本步成和  "+Many(draws), "本步判负  "+Many(losses),
            "对方可立即取胜  "+Pairs(allowsWin),
            "落子后该子可被吃  "+Pairs(canBeTaken)
        };
    }
}
