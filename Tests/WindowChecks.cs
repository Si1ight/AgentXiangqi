using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
namespace Xiangqi;

partial class Checks
{
    static void WindowChecks()
    {
        var old=SynchronizationContext.Current;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        try
        {
            Profile.Forget(1);Profile.Forget(2);
            using var server=new LocalModel(replies:i=>i==1?"h9g7":"h2e2");
            Desk.ExerciseUi(TempBoard("human","agent"),server,Ok);
            ArenaWindow.Exercise(Ok);
        }
        finally{SynchronizationContext.SetSynchronizationContext(old);app.Shutdown();}
        Console.WriteLine("PASS native UI configuration, privacy preview, test, consent, pump, pause, undo, seat switch and black-side orientation");
    }
}

// Only compiled into the test executable. Drive the same WPF buttons and async
// handlers as the client, with no visible window, clipboard or real game.
sealed partial class Desk
{
    static IEnumerable<UIElement> Children(Panel p)
    {
        foreach(UIElement c in p.Children)
        {
            yield return c;
            if(c is Panel group)foreach(var item in Children(group))yield return item;
        }
    }
    internal static void ExerciseUi(Room r,LocalModel local,Action<bool,string> check)
    {
        var w=new Desk(r);
        w.prefs.Sound=w.prefs.Motion=false;
        w.ResizeStage(1350,860);
        void Draw()
        {
            var sz=new Size(1350,860);w.root.Measure(sz);w.root.Arrange(new Rect(sz));w.root.UpdateLayout();
        }
        T Field<T>(string name)where T:UIElement=>Children(w.modal).OfType<T>().Single(x=>AutomationProperties.GetName(x)==name);
        void Click(string label,Panel scope=null)
        {
            Draw();
            var choices=Children(scope??w.modal).OfType<Btn>().Where(
                b=>b.Caption==label||AutomationProperties.GetName(b)==label).ToList();
            check(choices.Count==1&&choices[0].IsEnabled,"active UI button "+label+" count="+choices.Count);
            choices[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        void Wait(Func<bool> done,string what)
        {
            var timer=Stopwatch.StartNew();var pump=new DispatcherFrame();
            var checkAgain=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(25)};
            checkAgain.Tick+=(_,__)=>{if(done()||timer.Elapsed.TotalSeconds>12)pump.Continue=false;};
            checkAgain.Start();Dispatcher.PushFrame(pump);checkAgain.Stop();
            check(done(),"window timed out on "+what);
        }
        void Decide()
        {
            w.nextApi=DateTime.MinValue;w.PumpModel();Wait(()=>!w.modelBusy,"model turn");
        }
        try
        {
            check(w.Playable&&w.game.IsAgent("black")&&!w.ModelRunning,"old CLI default");
            Click("模型 API",w.heading);
            Click("配置接口 1");
            Field<TextBox>("模型 ID").Text="fake-board";
            Field<TextBox>("配置名称").Text="落子测试";
            Field<TextBox>("接口基础地址或完整请求地址").Text=local.Address;
            Field<PasswordBox>("API 密钥").Password=LocalModel.Dummy;
            Click("预览上下文");
            var preview=Field<TextBox>("提供给模型的规则和棋局").Text;
            check(preview.Contains("h2e2")&&preview.Contains("board")&&!preview.Contains(LocalModel.Dummy)&&!preview.Contains(local.Address),"preview secrets");
            Click("查看请求正文");
            var body=Field<TextBox>("提供给模型的规则和棋局").Text;
            check(body.Contains("fake-board")&&body.Contains("messages")&&body.Contains("legal")&&
                !body.Contains(LocalModel.Dummy)&&!body.Contains(local.Address),"preview request body");
            Click("返回棋局概览");
            check(Field<TextBox>("提供给模型的规则和棋局").Text==preview,"preview toggle");
            check(local.Count==0&&w.game.blackApi==0,"preview offline");
            Click("返回接口设置");Click("测试连接");
            Wait(()=>w.ping==null,"test");
            check(local.Count==1&&Children(w.modal).OfType<TextBlock>().Any(t=>t.Text.Contains("连接成功")),"connection test");
            Click("保存配置");
            check(Profile.Read(1).Secret==LocalModel.Dummy&&w.game.blackApi==0&&local.Count==1,"save no requests");
            Click("确认模型席位");check(!w.ModelRunning&&local.Count==1,"before consent");
            Click("允许本局调用");check(w.ModelRunning&&w.game.IsApi("black")&&w.Playable&&!w.board.Flip,"authorized");
            w.Poll();check(local.Count==1,"wait for human");
            w.board.Commit(Move.Parse("h2e2"));check(!w.Playable,"locks model side");
            Decide();
            check(w.game.Last.ucci=="h9g7"&&w.game.Last.say=="中路见。"&&w.Playable&&local.Count==2,"response");
            Click("暂停",w.side);check(!w.ModelRunning&&!r.ApiHosting(),"user pause");
            w.Undo();Click("确认悔棋");
            check(w.game.moves.Count==0&&w.game.blackCalls==1,"undo pair");
            w.Models();Click("黑方选玩家");Click("应用执棋方式");
            check(w.Local&&w.Playable&&!w.game.HasApi,"take over");
            w.NewGame();Click("红方选API 模型");Click("确认模型席位");Click("允许本局调用");
            check(w.ModelRunning&&!w.Playable&&w.board.Flip,"black orientation");
            Decide();
            check(w.game.Last.ucci=="h2e2"&&w.Playable&&w.game.redCalls==1&&local.Count==3,"model first");
            w.Models();Click("红方接口设置");
            var key=Field<PasswordBox>("API 密钥");check(key.Password=="","stored key never displayed");
            Field<TextBox>("接口基础地址或完整请求地址").Text="https://other.example";
            Click("保存配置");
            check(Profile.Read(1).Address().Authority==new Uri(local.Address).Authority&&
                Children(w.modal).OfType<TextBlock>().Any(t=>t.Text.Contains("服务地址已更换")),"do not move key to another host");
            w.CloseSheet();w.StopModelOwner();w.Sync(r.Read());
            check(!r.ApiHosting()&&w.game.apiSession==null,"shutdown");
            w.Models();Click("黑方选Agent");Click("确认模型席位");Click("允许本局调用");
            check(w.Both&&!w.Playable&&w.game.IsAgent("black")&&!w.undo.IsEnabled,"mixed viewer");
            w.Agent();check(Children(w.modal).OfType<TextBlock>().Any(t=>t.Text.Contains("--side black")),"invite only Agent");
            w.CloseSheet();w.StopModelOwner();w.Sync(r.Read());
            using(var external=new ModelHost(r,r.Read(),new ModelPlan("api1","agent")))
            {
                w.Sync(external.Initial);
                w.Models();Click("确认模型席位");
                check(Children(w.modal).OfType<TextBlock>().Any(t=>t.Text.Contains("另一窗口"))&&
                    external.Owns(r.Read()),"do not replace a running external host");
                Click("暂停模型");
                check(!external.Owns(r.Read())&&!w.ModelRunning,"remote pause");
            }
            w.Models();Click("接口设置");Click("接口  2");
            Field<TextBox>("模型 ID").Text="second";
            Field<TextBox>("接口基础地址或完整请求地址").Text=local.Address;
            Click("保存配置");Click("确认模型席位");
            check(Children(w.modal).OfType<TextBlock>().Any(t=>t.Text.Contains("second"))&&local.Count==3,
                "save to a different slot follows the selected model with no new calls");
            w.CloseSheet();
        }
        finally{w.StopModelOwner();w.Close();}
    }
}
