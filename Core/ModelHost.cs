using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Xiangqi;

public sealed partial class Room
{
    string ModelLock=>Path.Combine(Folder,"api-host.lock");
    internal FileStream ClaimModels()
    {
        try{return new FileStream(ModelLock,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
        catch(IOException){throw new GameError("host_busy","已有程序在这间房托管模型。请先暂停原托管。");}
    }
    public bool ApiHosting()
    {
        if(!File.Exists(ModelLock))return false;
        try{using var probe=new FileStream(ModelLock,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);return false;}
        catch(FileNotFoundException){return false;}
        catch(IOException){return true;}
        catch(UnauthorizedAccessException){return false;}
    }
    public string ModelStatus(Match g)=>!g.HasApi?"off":g.Ended?"finished":g.apiSession==null||!ApiHosting()?"paused":
        g.apiTicket!=null?"thinking":g.ApiTurn==null?"waiting":"ready";
    public object Controllers(Match g)
    {
        string status=ModelStatus(g);
        return new{red=g.Role("red"),black=g.Role("black"),status,
            apiTurn=g.ApiTurn,redCalls=g.redCalls,blackCalls=g.blackCalls,issue=g.apiIssue};
    }
}

// This plan is created locally before user confirmation. No imported setting
// or changed profile can redirect an approved game to a different endpoint.
public sealed class ModelPlan
{
    readonly Dictionary<int,Profile> map=new();
    public readonly string Red,Black;
    public ModelPlan(string red,string black)
    {
        Red=red;Black=black;
        foreach(int slot in new[]{Match.SlotOf(red),Match.SlotOf(black)}.Distinct().Where(n=>n>0))
            map.Add(slot,Profile.Read(slot));
        if(map.Count==0)throw new GameError("no_api","请先选择一个 API 席位。");
    }
    public Profile Get(string side)=>map[Match.SlotOf(side=="red"?Red:Black)];
    public void Check(Match g)
    {
        if(g.Role("red")!=Red||g.Role("black")!=Black)
            throw new GameError("stale","席位已经改变，请重新选择。");
        foreach(var slot in map.Keys)
            if(Profile.Read(slot).Revision!=map[slot].Revision)
                throw new GameError("changed_profile","接口 "+slot+" 的设置已更新，请重新确认。");
    }
}

// Exactly one owner holds api-host.lock for the lifetime of a session.
// The game write lock is only held long enough to reserve or commit a move.
public sealed class ModelHost : IDisposable
{
    readonly Room room;
    readonly ModelPlan plan;
    readonly FileStream claim;
    readonly string session=Guid.NewGuid().ToString("N"),id;
    readonly CancellationTokenSource stop=new();
    int active,closed;
    public readonly Match Initial;
    public bool Thinking=>Volatile.Read(ref active)!=0;
    public int Limits(string side)=>plan.Get(side).Limit;
    public string Nickname(string side)=>plan.Get(side).Label;
    public ModelHost(Room r,Match game,ModelPlan approved)
    {
        room=r;id=game.id;plan=approved;
        claim=room.ClaimModels();
        try
        {
            Initial=room.Change(game.Token,g=>{
                plan.Check(g);
                string side=g.ApiTurn;
                if(side!=null&&g.Used(side)>=plan.Get(side).Limit)
                    throw new GameError("budget",Match.SideCn(side)+"已达本局调用上限。可提高上限或更换执棋方式。");
                g.EnableModels(session);
            });
        }
        catch{claim.Dispose();stop.Dispose();throw;}
    }
    public bool Owns(Match g)=>g!=null&&closed==0&&g.id==id&&g.apiSession==session&&!g.Ended;
    bool InFlight(Match g,string ticket)=>Owns(g)&&g.apiTicket==ticket;
    public void Pause(string reason=null)
    {
        room.Change(null,g=>{if(Owns(g))g.PauseModels(reason);});
    }
    public async Task<Match> Step(CancellationToken cancel)
    {
        if(Interlocked.CompareExchange(ref active,1,0)!=0)
            throw new GameError("host_busy","模型正在行动，请稍候。");
        try
        {
            if(closed!=0)return room.Read();
            using var current=CancellationTokenSource.CreateLinkedTokenSource(stop.Token,cancel);
            var first=room.Read();
            string side=first.ApiTurn;
            if(!Owns(first)||side==null||current.IsCancellationRequested)return first;
            var profile=plan.Get(side);
            // Do all validation and tactical computation before using any budget.
            plan.Check(first);
            var q=ModelQuestion.Create(first,side,profile);
            if(current.IsCancellationRequested)return first;
            string ticket=null;
            var reserved=room.Change(first.Token,g=>{
                if(!Owns(g)||current.IsCancellationRequested)throw new GameError("stale","模型已暂停。");
                ticket=g.Reserve(session,side,profile.Limit);
            });
            if(!InFlight(reserved,ticket))return room.Read();
            ModelReply answer;
            try
            {
                var task=ModelApi.Ask(profile,q,current.Token);
                try
                {
                    while(!task.IsCompleted)
                    {
                        await Task.WhenAny(task,Task.Delay(180,current.Token)).ConfigureAwait(false);
                        if(current.IsCancellationRequested||!InFlight(room.Read(),ticket))
                        {current.Cancel();break;}
                    }
                }
                finally{if(!task.IsCompleted)current.Cancel();}
                answer=await task.ConfigureAwait(false);
            }
            catch{current.Cancel();throw;}
            return room.Change(null,g=>{
                if(!InFlight(g,ticket))return;
                if(current.IsCancellationRequested){g.PauseModels();return;}
                plan.Check(g);
                g.Receive(session,ticket,side,answer);
            });
        }
        catch(GameError ex)when(ex.Code=="stale"){return room.Read();}
        catch(GameError ex){Pause(ex.Message);return room.Read();}
        catch(Exception)
        {
            if(closed==0)Pause("模型调用中断。请检查接口或本机文件。");
            return room.Read();
        }
        finally{Interlocked.Exchange(ref active,0);}
    }
    public void Dispose()
    {
        if(Interlocked.Exchange(ref closed,1)!=0)return;
        try
        {
            stop.Cancel();
            room.Change(null,g=>{if(g.id==id&&g.apiSession==session&&!g.Ended)g.PauseModels();});
        }
        finally{claim.Dispose();stop.Dispose();}
    }
}
