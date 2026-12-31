using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static Xiangqi.Ink;
using static Xiangqi.StyleKit;

namespace Xiangqi;

sealed partial class ArenaWindow
{
    static TextBlock One(Canvas c,string text,double left,double top,double w,double size=16,string ink=Dark,
        bool bold=false,TextAlignment align=TextAlignment.Left,string font=Sans)
    {
        var t=c.Write(text,left,top,w,size*1.65,size,ink,bold,font,align);
        t.TextWrapping=TextWrapping.NoWrap;
        t.TextTrimming=TextTrimming.CharacterEllipsis;
        if(text!=null&&text.Length>=8){t.IsHitTestVisible=true;t.ToolTip=text;}
        return t;
    }
    void DrawCard()
    {
        card.Children.Clear();
        var s=status;
        bool loaded=s!=null;
        var participants=PreviewNames();
        string r=review?.redName??s?.red??participants[firstRed];
        string b=review?.blackName??s?.black??participants[firstBlack];
        string title=s?.title??preset?.title??"双人挑战赛";
        string state=Viewing?"复盘":s==null?"准备中":s.state switch{
            "running"=>"比赛中","finished"=>"已完赛","paused"=>"已暂停",_=>"已中断"};
        int number=review?.arena.game??s?.number??0;
        int total=s?.total??(preset==null?swap?2:1:preset.single?1:
            preset.players.Length*(preset.players.Length-1)*preset.cycles*preset.openings.Length);
        int at=Viewing?ply:s?.ply??0;
        Ply p=Viewing&&ply>0?review.moves[ply-1]:null;
        string auto=Viewing?p?.autoReason:s?.lastAuto;
        string han=Viewing?p?.han:s?.han;
        string result=Viewing?ply==review.moves.Count?review.result:null:s?.result;
        string reason=Viewing?ply==review.moves.Count?review.reason:null:s?.reason;
        string turn=Viewing?Board.Read(review.FenAt(ply),false).Side:s?.turn;
        string middle;
        if(result!=null)middle=reason=="double_fault"?"双方判负":result=="draw"?"和棋":Match.SideCn(result)+"胜";
        else middle=turn!=null?Match.SideCn(turn)+"行棋":"对  弈";
        double progress=(s?.completed??0)/(double)Math.Max(1,total);
        string count=loaded?(Viewing?"第 "+number+" 局":s.completed+" / "+total+" 局"):
            (preset?.players.Length??2)+" 位选手 · "+total+" 局";
        card.Art(0,0,RW,184,d=>{
            Sheet(d,RW,184,true);
            d.DrawRoundedRectangle(C("194B3C28"),null,new Rect(25,52,468,3),1.5,1.5);
            if(progress>0)d.DrawRoundedRectangle(L(0,"9D3020","BF6B3F"),null,new Rect(25,52,468*Math.Min(1,progress),3),1.5,1.5);
            Circle(d,C(s?.state=="running"?Red:Indigo),null,311,32,3.8);
            BoardArt.Piece(d,'K',new Point(51,97),.79);
            BoardArt.Piece(d,'k',new Point(467,97),.79);
            Line(d,P("CEB692"),213,96,221,96);Line(d,P("CEB692"),297,96,305,96);
            d.DrawRoundedRectangle(C(auto!=null?"19B43A20":"0E966C35"),null,new Rect(19,136,480,31),5,5);
        });
        One(card,title,24,15,271,22,Dark,true,font:Kai);
        One(card,state,323,21,62,14,Viewing?Indigo:Red,true);
        One(card,count,381,21,111,14,Muted,false,TextAlignment.Right);
        One(card,r,88,81,120,20,Red,true);
        One(card,b,310,81,120,20,Indigo,true,TextAlignment.Right);
        One(card,middle,212,84,94,17,"6C4B2C",true,TextAlignment.Center,Kai);
        double used=Viewing&&ply>0?review.arena.cpuTicks[ply-1]/10000d:s?.lastCpuMs??0;
        string detail;
        if(!loaded)detail=Match.SideCn(Board.Read(preset?.openings[0]??Board.Initial).Side)+"先行  ·  每步单独计时  ·  超时随机代走";
        else if(at==0)detail=result!=null?Match.ReasonCn(reason):"第 "+Math.Max(1,number)+" 局  ·  等待首着";
        else detail="第 "+at+" 步    "+han+"    ·    CPU "+used.ToString("0.##")+" ms"+
            (auto!=null?"    ·    "+Match.ReasonCn(auto):reason!=null?"    ·    "+Match.ReasonCn(reason):
                (Viewing?p?.check==true:s.inCheck)?"    ·    将军":"");
        One(card,detail,23,141,RW-46,14.5,auto!=null?Red:"725135",auto!=null,TextAlignment.Center);
    }

    readonly ScrollViewer list=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=Brushes.Transparent,Focusable=false};
    void DrawScores(bool preserve=false)
    {
        double offset=preserve?list.VerticalOffset:0;
        score.Children.Clear();
        score.Art(0,0,RW,338,d=>{Sheet(d,RW,338);Divider(d,15,55,RW-30);Divider(d,15,285,RW-30);});
        var rank=score.Button(14,7,105,47,"积分榜",()=>{showRecords=false;DrawScores();},"cup","tab",16);
        var records=score.Button(122,7,110,47,"对局记录",()=>{showRecords=true;DrawScores();},"scroll","tab",16);
        rank.Chosen=!showRecords;records.Chosen=showRecords;
        browseBtn=score.Button(394,9,105,39,"结果目录",RevealFolder,"open",size:14);
        browseBtn.IsEnabled=folder!=null;
        verifyBtn=score.Button(299,9,90,39,"验算",Verify,"tick",size:14);
        verifyBtn.IsEnabled=folder!=null&&!Running;
        var stream=new Canvas();
        var rows=status?.standings??PreviewRows();
        string[] head=showRecords?new[]{"局","红方","黑方","结果","步数"}:new[]{"名","选手","胜 / 和 / 负","代走","积分","SB"};
        double[] pos=showRecords?new double[]{0,51,183,315,418,464}:new double[]{0,51,194,301,360,408,464};
        for(int i=0;i<head.Length;i++)
            One(score,head[i],20+pos[i],66,pos[i+1]-pos[i],13.5,Muted,false,i==1||showRecords&&i==2?TextAlignment.Left:TextAlignment.Center);
        score.Put(list,15,92,490,186);list.Content=stream;
        int row=0;
        if(showRecords)
        {
            foreach(var game in (scores?.games??new List<GameLine>()).AsEnumerable().Reverse())
            {
                int y=row++*44;
                var button=stream.Button(0,y,473,43,"",()=>Safe(()=>Replay(game.number)),"","item",tip:"第 "+game.number+" 局 · "+Match.ReasonCn(game.reason)+" · 点击复盘");
                button.Chosen=review?.arena.game==game.number;
                DrawRow(new[]{game.number.ToString(),game.red,game.black,game.Decision(),game.ply.ToString()},
                    pos,y,stream,game.result=="red"?Red:game.result=="black"?Indigo:Muted,true);
            }
        }
        else
        {
            foreach(var x in rows)
            {
                int y=row++*44;
                if(x.rank==1&&x.played>0)
                    stream.Art(0,y,472,42,d=>d.DrawRoundedRectangle(L(0,"18C14924","05C14924"),null,new Rect(0,0,472,42),5,5));
                DrawRow(new[]{x.played>0?x.rank.ToString():"–",x.name,$"{x.wins} / {x.draws} / {x.losses}",
                    x.substitutions.ToString(),x.points.ToString("0.#"),x.sb.ToString("0.##")},pos,y,stream,Dark,false);
            }
        }
        stream.Width=473;stream.Height=Math.Max(182,row*44);
        if(row==0)One(stream,"每局结束后，可在这里逐步复盘",12,72,448,16,Muted,false,TextAlignment.Center);
        list.ScrollToVerticalOffset(offset);
        rowsAt=status?.completed??0;
        string summary;
        if(Viewing)summary="复盘第 "+review.arena.game+" 局   ·   "+review.ResultText()+"   ·   "+Match.ReasonCn(review.reason);
        else if(showRecords)summary="点击任一已完赛对局，查看每步用时与代走";
        else if(status?.state=="finished"&&rows.Count>0)
        {
            var winners=rows.Where(x=>x.rank==1).ToArray();
            summary=(winners.Length==1?"第一名   ":"并列第一   ")+string.Join("、",winners.Take(3).Select(x=>x.name))
                +(winners.Length>3?" 等 "+winners.Length+" 位":"")+"    ·    "+rows[0].points.ToString("0.#")+" 分";
        }
        else summary="胜 1 分   ·   和 0.5 分   ·   负 0 分    /    同分比较 SB 和胜局";
        One(score,summary,23,299,RW-46,14.5,Muted,false,TextAlignment.Center);
    }
    static void DrawRow(string[] cells,double[] left,int y,Canvas surface,string decision,bool link)
    {
        for(int i=0;i<cells.Length;i++)
        {
            bool first=i==0||i==1;
            string hue=link?(i==1?Red:i==2?Indigo:i==3?decision:Muted):(i==4?Red:i==5?Muted:Dark);
            double size=i==0?16:i==4&&!link?18:15;
            var t=One(surface,cells[i],5+left[i],y+10,left[i+1]-left[i]-2,size,hue,first||(!link&&i==4),
                i==1||link&&i==2?TextAlignment.Left:TextAlignment.Center);
            if(link)t.IsHitTestVisible=false;
        }
        surface.Art(4,y+43,466,1,d=>Divider(d,0,0,466,"EADBC4"));
    }
    static string ShortName(string file)=>file=="greedy"?"破阵":file=="search"?"藏锋":file=="random"?"听雨":Path.GetFileNameWithoutExtension(file);
    int firstRed,firstBlack=1;
    string[] PreviewNames()
    {
        if(preset!=null)return preset.players.Select(p=>p.name).ToArray();
        string a=ShortName(redFile),b=ShortName(blackFile);
        if(String.Equals(a,b,StringComparison.OrdinalIgnoreCase))
        { a=a.Substring(0,Math.Min(15,a.Length))+" A";b=b.Substring(0,Math.Min(15,b.Length))+" B"; }
        return new[]{a,b};
    }
    List<Standing> PreviewRows()
    {
        var names=PreviewNames();
        return names.Select(n=>new Standing{name=n}).ToList();
    }
}
