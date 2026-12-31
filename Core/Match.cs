using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Xiangqi;

public sealed class Ply
{
    public string side, ucci, han, piece, taken, fen, say, autoReason;
    public int? drawSample;
    [ScriptIgnore] public Move? Mark => Move.Parse(ucci);
    public bool check;
}

public sealed class Note
{
    public int ply;
    public string from, text;
}

public sealed partial class Match
{
    public int schema=1;
    public string id, agent, redName, blackName, start, result, reason, offer, action;
    public long revision;
    public List<Ply> moves=new List<Ply>();
    public List<Note> chat=new List<Note>();
    [ScriptIgnore] public string Token => id+"-"+revision;
    [ScriptIgnore] public string Fen => moves.Count==0 ? start : moves[moves.Count-1].fen;
    [ScriptIgnore] public Board Position => Board.Read(Fen,false);
    [ScriptIgnore] public bool Ended => result!=null;
    [ScriptIgnore] public string Human => IsHuman("red")==IsHuman("black")?null:IsHuman("red")?"red":"black";
    [ScriptIgnore] public Ply Last => moves.LastOrDefault();

    public static string Other(string side) => side=="red"?"black":side=="black"?"red":null;
    public static string SideCn(string side) => side=="red"?"红方":side=="black"?"黑方":"双方";
    public static string ReasonCn(string s) => s switch
    {
        "cpu_timeout"=>"CPU 超时，随机代走", "wall_timeout"=>"等待超时，随机代走", "checkmate"=>"将死", "stalemate"=>"困毙", "resign"=>"认输", "repetition"=>"三次重复",
        "perpetual_check"=>"长将判负", "no_capture"=>"连续 120 步未吃子", "agreement"=>"双方议和",
        "move_limit"=>"达到步数上限", "timeout"=>"思考超时","invalid_move"=>"非法着法",
        "bad_output"=>"回复格式错误","no_response"=>"选手进程退出","wrong_id"=>"回复编号错误",
        "start_failed"=>"选手启动失败","double_fault"=>"双方启动失败","protocol"=>"选手通信异常", _=>""
    };
    public string ResultText() => reason=="double_fault"?"双方判负":Ended?(result=="draw"?"和棋":SideCn(result)+"胜"):"进行中";
    public static string Clean(string s, int max)
    {
        s=(s??"").Trim();
        if (s.Length>max || s.Any(c => char.IsControl(c) || (c>=0x202a && c<=0x202e) || (c>=0x2066 && c<=0x2069)))
            throw new GameError("bad_text","请使用单行文字，最多 "+max+" 个字符。");
        return s;
    }
    public static Match Create(string mode="black",string name=null,string fen=null)
    {
        if (mode!="red" && mode!="black" && mode!="none" && mode!="both")
            throw new GameError("bad_mode","--agent 可选 red、black、both、none。");
        name=Clean(name,18);
        var b=Board.Read(fen??Board.Initial);
        var g=new Match { id=Guid.NewGuid().ToString("N").Substring(0,12), revision=1,
            action="new",agent=mode, start=b.Fen };
        g.redName=g.IsAgent("red")?(name==""?"Agent":name):mode=="none"?"红方棋手":"我";
        g.blackName=g.IsAgent("black")?(name=="" || mode=="both"?"Agent":name):mode=="none"?"黑方棋手":"我";
        g.Adjudicate(b);
        return g;
    }
    public bool IsAgent(string side) => (side=="red"||side=="black") && (agent=="both" || agent==side);
    public string Name(string side) => side=="red"?redName:blackName;
    public string Actor(string side=null)
    {
        if (side!=null && IsApi(side)) throw new GameError("api_seat","这方由 API 模型执棋。只能为本机 Agent 席位提交着法。");
        if (agent=="none") throw new GameError("local_only",HasApi?"本局没有本机 Agent 席位。可使用 see 或 wait --after 观棋。":"本局为双人同屏。请在新局中选择 Agent。");
        if (side==null && agent=="both") throw new GameError("side_required","双 Agent 对局请指定 --side red 或 --side black。");
        side=side??agent;
        if ((side!="red" && side!="black") || !IsAgent(side))
            throw new GameError("not_agent","这方由用户执棋。");
        return side;
    }
    public void Rename(string side,string name)
    {
        name=Clean(name,18);
        if (name=="") throw new GameError("bad_name","请输入名字。");
        if (Name(side)==name) return;
        if (side=="red") redName=name; else blackName=name;
        Bump("join");
    }
    public void Require(string token)
    {
        if (!string.IsNullOrEmpty(token) && Token!=token)
            throw new GameError("stale","局面已更新，请重新看棋。当前版本 "+Token+"。");
    }
    void Bump(string ev)
    {
        revision++; action=ev;
        // Chat and nicknames do not invalidate a requested move. Board, draw and
        // seat changes invalidate it, even after a takeback to the identical FEN.
        if(ev!="message" && ev!="join") apiTicket=null;
        if(Ended){apiSession=null;apiIssue=null;}
    }
    void Live()
    {
        if (Ended) throw new GameError("game_over",ResultText()+"，本局已结束。");
    }
    public void CheckTurn(string side)
    {
        Live();
        if (side!=Position.Side) throw new GameError("not_your_turn","现在轮到"+SideCn(Position.Side)+"。请等待对方落子。");
    }

    public Ply Play(string code, string side, string say=null)
    {
        CheckTurn(side);
        var b=Position;
        var m=b.Resolve(code);
        return Apply(b,m,say);
    }

    Ply Apply(Board b,Move m,string say)
    {
        say=Clean(say,200);
        var p=new Ply { side=b.Side, ucci=m.ToString(), han=b.Notation(m),
            piece=b.Cells[m.From].ToString(), say=say.Length==0?null:say };
        char q=b.Make(m);
        p.taken=q==0?null:q.ToString();
        p.fen=b.Fen;
        p.check=b.Check(b.Red);
        moves.Add(p);
        if (offer!=p.side) offer=null;
        Bump("move");
        Adjudicate(b);
        return p;
    }

    // Fresh independent randomness, even if the competitors share a public seed.
    // Rejection sampling keeps the probability identical for every legal move.
    internal Ply Substitute(string why,int? recorded=null)
    {
        Live();
        if(why is not ("cpu_timeout" or "wall_timeout"))throw new GameError("bad_record","代走原因无效。");
        var b=Position;
        var list=b.Legal();
        if(list.Count==0)throw new GameError("game_over","无合法着法。");
        int end=int.MaxValue-int.MaxValue%list.Count;
        int sample;
        if(recorded.HasValue)
        {
            sample=recorded.Value;
            if(sample<0||sample>=end)throw new GameError("bad_record","抽取记录超出范围。");
        }
        else
        {
            using var random=System.Security.Cryptography.RandomNumberGenerator.Create();
            var buf=new byte[4];
            do{random.GetBytes(buf);sample=BitConverter.ToInt32(buf,0)&int.MaxValue;}while(sample>=end);
        }
        var ply=Apply(b,list[sample%list.Count],null);
        ply.autoReason=why;ply.drawSample=sample;
        return ply;
    }
    internal Ply PlayRecord(Ply p)
    {
        if(p.autoReason==null&&p.drawSample==null)return Play(p.ucci,Position.Side,p.say);
        if(p.autoReason==null||!p.drawSample.HasValue||p.side!=Position.Side||p.say!=null)
            throw new GameError("bad_record","代走记录不完整。");
        var result=Substitute(p.autoReason,p.drawSample);
        if(result.ucci!=p.ucci)throw new GameError("bad_record","代走着法与抽取记录不符。");
        return result;
    }

    // Only called with a legal move from the current position. History entries are immutable.
    internal Match Branch(Move m)
    {
        var g=(Match)MemberwiseClone();
        g.moves=new List<Ply>(moves);
        g.Apply(Position,m,null);
        return g;
    }

    void Adjudicate(Board b)
    {
        if (b.Legal().Count==0)
        {
            result=Other(b.Side); reason=b.Check(b.Red)?"checkmate":"stalemate";
        }
        else if (b.Quiet>=120) { result="draw"; reason="no_capture"; }
        else if (moves.Count>=8 && b.Quiet>=8)
        {
            string key=b.Key()+" ";
            int count=0;
            for (int i=moves.Count-2;i>=0 && i>=moves.Count-b.Quiet;i-=2)
            {
                if (!(i==0?start:moves[i-1].fen).StartsWith(key,StringComparison.Ordinal) || ++count<2)
                    continue;
                var cycle=moves.Skip(i);
                bool red=cycle.Where(p=>p.side=="red").All(p=>p.check);
                bool black=cycle.Where(p=>p.side=="black").All(p=>p.check);
                result=red==black?"draw":red?"black":"red";
                reason=red==black?"repetition":"perpetual_check";
                break;
            }
        }
        if (Ended) {offer=null;apiSession=apiIssue=apiTicket=null;}
    }

    // Only the arena adjudicator may assign a non-board result. Replays retain
    // these results for display; the tournament verifier checks the underlying log.
    internal void Award(string winner,string cause)
    {
        Live();
        if (cause=="move_limit" || cause=="double_fault")
        {
            if (winner!="draw") throw new GameError("bad_record","此类裁定只可记和。");
        }
        else if (cause is not ("timeout" or "invalid_move" or "bad_output" or "wrong_id" or "start_failed" or "no_response" or "protocol")
                 || Other(winner)==null)
            throw new GameError("bad_record","赛事判定有误。");
        result=winner;reason=cause;offer=null;Bump("award");
    }

    public void Resign(string side)
    {
        Live();
        result=Other(side)??throw new GameError("bad_side","认输需要指定一方。");
        reason="resign"; offer=null; Bump("resign");
    }
    public void Draw(string side,string op)
    {
        Live();
        if (op=="offer")
        {
            if (offer!=null) throw new GameError("pending","已有和棋请求。");
            offer=side;
        }
        else if (offer==null || Other(offer)!=side)
            throw new GameError("no_offer","没有对方发来的和棋请求。");
        else if (op=="accept") { result="draw"; reason="agreement"; offer=null; }
        else if (op=="decline") offer=null;
        else throw new GameError("bad_draw","可用 offer、accept 或 decline。");
        Bump("draw_"+op);
    }
    public void Say(string from,string text)
    {
        text=Clean(text,200);
        if (text=="") throw new GameError("empty","请输入消息。");
        chat.Add(new Note{ from=from,text=text,ply=moves.Count });
        if (chat.Count>100) chat.RemoveAt(0);
        Bump("message");
    }
    public void Undo(int n)
    {
        if (n<1 || n>moves.Count) throw new GameError("bad_count","没有这么多步可悔。");
        moves.RemoveRange(moves.Count-n,n);
        foreach (var note in chat) note.ply=Math.Min(note.ply,moves.Count);
        result=null; reason=null; offer=null;
        Bump("undo");
    }
    public int HumanUndo()
    {
        if (TwoHumans) return 1;
        for (int i=moves.Count-1;i>=0;i--) if (IsHuman(moves[i].side)) return moves.Count-i;
        return 0;
    }
    public string FenAt(int count) => count<=0 ? start : moves[count-1].fen;

    // Record import validates every move by replaying from the initial position.
    public static Match Replay(Match source, bool keepResult=true)
    {
        if (source==null || source.schema!=1 || source.moves==null || source.moves.Count>5000)
            throw new GameError("bad_record","找不到可识别的象棋棋谱。");
        var g=Create(source.agent,null,source.start);
        g.RestoreControllers(source);
        g.redName=Clean(source.redName,18);
        g.blackName=Clean(source.blackName,18);
        if (g.redName==""||g.blackName=="") throw new GameError("bad_record","缺少棋手名。");
        foreach (var p in source.moves)
        {
            if (p==null || p.ucci==null) throw new GameError("bad_record","棋谱缺少着法。");
            g.PlayRecord(p);
        }
        foreach (var n in source.chat??new List<Note>())
            if (n!=null && (n.from=="red" || n.from=="black" || n.from=="viewer") && n.ply>=0 && n.ply<=g.moves.Count && g.chat.Count<100)
                g.chat.Add(new Note{from=n.from,text=Clean(n.text,200),ply=n.ply});
        if (keepResult && !g.Ended)
        {
            if (source.action=="award") g.Award(source.result,source.reason);
            else if (source.reason=="resign") g.Resign(Other(source.result));
            if (source.reason=="agreement") { g.Draw("red","offer"); g.Draw("black","accept"); }
            if (!g.Ended && (source.offer=="red" || source.offer=="black")) g.Draw(source.offer,"offer");
        }
        if (g.action!="award") g.action="load";
        return g;
    }

    public string Score()
    {
        var s=new StringBuilder().AppendLine("象棋   "+redName+"（红） 对 "+blackName+"（黑）")
            .AppendLine("起始 FEN   "+start).AppendLine();
        int n=0;
        foreach (var m in moves)
        {
            s.AppendLine($"{++n,3}   {SideCn(m.side)}   {m.han}   {m.ucci}"+(m.autoReason==null?"":"   "+ReasonCn(m.autoReason))+(m.check?"   将军":"")+(m.say==null?"":"   "+m.say));
        }
        return s.AppendLine().AppendLine(ResultText()+"  "+ReasonCn(reason)).AppendLine("FEN   "+Fen).ToString();
    }
}
