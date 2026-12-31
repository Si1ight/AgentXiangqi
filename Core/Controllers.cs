using System;
using System.Web.Script.Serialization;

namespace Xiangqi;

public sealed partial class Match
{
    // The old 'agent' field still describes only seats that can use xq play.
    // No endpoint, prompt or credential is ever part of a match. These IDs
    // identify a live host and its one outstanding reply, not access tokens.
    public int redApi,blackApi,redCalls,blackCalls;
    public string apiSession,apiTicket,apiIssue;
    [ScriptIgnore] public bool HasApi=>redApi!=0||blackApi!=0;
    [ScriptIgnore] public bool TwoHumans=>!HasApi&&agent=="none";
    [ScriptIgnore] public bool Watching=>!IsHuman("red")&&!IsHuman("black");
    [ScriptIgnore] public string ApiTurn
    {
        get
        {
            if(!HasApi||Ended)return null;
            if(offer!=null&&IsApi(Other(offer)))return Other(offer);
            var side=Position.Side;
            return IsApi(side)?side:null;
        }
    }
    public int Slot(string side)=>side=="red"?redApi:side=="black"?blackApi:0;
    public int Used(string side)=>side=="red"?redCalls:side=="black"?blackCalls:0;
    public bool IsApi(string side)=>Slot(side)>0;
    public bool IsHuman(string side)=>(side=="red"||side=="black")&&!IsAgent(side)&&!IsApi(side);
    public string Role(string side)=>IsApi(side)?"api"+Slot(side):IsAgent(side)?"agent":"human";
    public static int SlotOf(string role)
    {
        if(role=="human"||role=="agent")return 0;
        if(role!=null&&role.Length==4&&role.StartsWith("api",StringComparison.Ordinal)&&role[3]>='1'&&role[3]<='6')
            return role[3]-'0';
        throw new GameError("bad_role","执棋方式可选 human、agent 或 api1 至 api6。");
    }
    public static string RoleTitle(string role)=>role=="human"?"本机玩家":role=="agent"?"本机 Agent":"API "+SlotOf(role);
    public static Match WithSeats(string red,string black,string fen=null,string name=null)
    {
        var g=Create("none",null,fen);
        g.SetRoles(red,black);
        if(!string.IsNullOrWhiteSpace(name)&&g.agent!="none")
        {
            if(g.IsAgent("red"))g.redName=Clean(name,18);else g.blackName=Clean(name,18);
        }
        return g;
    }
    void SetRoles(string red,string black)
    {
        int r=SlotOf(red),b=SlotOf(black);
        string Nick(string side,string role)
        {
            if(role=="agent")return IsAgent(side)?Name(side):"Agent";
            if(role=="human")return red==black?SideCn(side)+"棋手":"我";
            return "模型 "+SlotOf(role);
        }
        redName=Nick("red",red);blackName=Nick("black",black);
        redApi=r;blackApi=b;
        agent=red=="agent"?black=="agent"?"both":"red":black=="agent"?"black":"none";
        apiTicket=apiSession=apiIssue=null;
    }
    public void Switch(string red,string black)
    {
        Live();
        SetRoles(red,black);Bump("seats");
    }
    void RestoreControllers(Match source)
    {
        if(source.redApi<0||source.redApi>6||source.blackApi<0||source.blackApi>6||
           source.redApi>0&&source.IsAgent("red")||source.blackApi>0&&source.IsAgent("black")||
           source.redCalls<0||source.blackCalls<0||source.redCalls>1000||source.blackCalls>1000)
            throw new GameError("bad_record","棋谱中的模型席位或请求次数不正确。");
        redApi=source.redApi;blackApi=source.blackApi;redCalls=source.redCalls;blackCalls=source.blackCalls;
        apiTicket=apiSession=apiIssue=null;
    }
    public Match Record()
    {
        var g=(Match)MemberwiseClone();
        g.apiTicket=g.apiSession=g.apiIssue=null;
        return g;
    }
    internal void EnableModels(string session)
    {
        Live();
        if(!HasApi)throw new GameError("no_api","请先给红方或黑方选择 API 模型。");
        apiSession=session;apiIssue=null;Bump("api_start");
    }
    public void PauseModels(string issue=null)
    {
        if(!HasApi)throw new GameError("no_api","本局没有 API 模型。");
        if(Ended||apiSession==null&&apiTicket==null&&issue==null)return;
        apiSession=null;apiIssue=issue;Bump("api_paused");
    }
    internal string Reserve(string session,string side,int limit)
    {
        Live();
        if(session==null||apiSession!=session||side==null||ApiTurn!=side||apiTicket!=null)
            throw new GameError("stale","当前局面无需模型行动。");
        if(Used(side)>=limit)throw new GameError("budget",SideCn(side)+"已达到每局调用上限。");
        if(side=="red")redCalls++;else blackCalls++;
        Bump("api_thinking");
        return apiTicket=Guid.NewGuid().ToString("N");
    }
    internal void Receive(string session,string ticket,string side,ModelReply reply)
    {
        if(session==null||ticket==null||apiSession!=session||apiTicket!=ticket||side==null||ApiTurn!=side)
            throw new GameError("stale","局面或模型席位已变化，未采用旧回复。");
        if(reply.Error!=null){PauseModels(reply.Error);return;}
        if(reply.Move=="accept"||reply.Move=="decline")
            Draw(side,reply.Move);
        else
            Play(reply.Move,side,reply.Say);
    }
}
