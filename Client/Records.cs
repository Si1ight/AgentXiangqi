using System;
using System.IO;
using System.Linq;
using System.Windows;
using Microsoft.Win32;
using static Xiangqi.StyleKit;
using static Xiangqi.Ink;

namespace Xiangqi;

sealed partial class Desk
{
    void Export()
    {
        var p=SheetBox("保存棋局",374,504);
        p.Write(Review?"图片与 FEN 对应第 "+Count+" 步。棋谱包含整局。":"棋谱可继续对局，图片和 FEN 用于分享局面。",34,102,436,49,15,Muted);
        p.Button(34,153,210,60,"象棋棋谱",()=>Save("json"),"scroll","outline",17);
        p.Button(258,153,210,60,"文字棋谱",()=>Save("txt"),"save","outline",17);
        p.Button(34,230,210,60,"棋盘图片",()=>Save("png"),"axis","outline",17);
        p.Button(258,230,210,60,"复制 FEN",()=>Copy(game.FenAt(Count),"当前局面 FEN 已复制"),"copy","outline",17);
        p.Write("棋谱 JSON 含消息，不含接口密钥。载入后模型暂停。",34,314,436,30,14,Muted);
    }
    void Save(string ext)
    {
        var snapshot=game;
        int n=Count;
        string name=ext=="json"?"象棋棋谱":ext=="png"?"棋盘图片":"文字棋谱";
        var dialog=new SaveFileDialog{Title="保存"+name,DefaultExt=ext,FileName="象棋-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"."+ext,
            Filter=name+"|*."+ext,OverwritePrompt=true};
        if(dialog.ShowDialog(this)!=true) return;
        CloseSheet();
        Guard(()=>{
            string path=dialog.FileName;
            if (path.StartsWith(Room.Base+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new GameError("bad_path","请导出到对局数据文件夹以外的位置。");
            if(ext=="json") File.WriteAllText(path,Room.Json.Serialize(snapshot.Record()),Room.Utf8);
            else if(ext=="txt") File.WriteAllText(path,snapshot.Score(),new System.Text.UTF8Encoding(true));
            else
            {
                var copy=Room.Json.Deserialize<Match>(Room.Json.Serialize(snapshot));
                if(n<copy.moves.Count) copy.Undo(copy.moves.Count-n);
                BoardArt.Export(copy,path,-1,board.Flip);
            }
            Toast("已保存"+name);
        });
    }

    void Import()
    {
        var p=SheetBox("打开棋谱",510,570);
        p.Write("最近归档",36,101,458,29,16,Muted,true);
        var paths=Directory.Exists(room.Archive)?Directory.GetFiles(room.Archive,"*.json").OrderByDescending(x=>x).Take(5).ToList():new System.Collections.Generic.List<string>();
        if(paths.Count==0)
        {
            p.Write("暂无历史棋局",35,211,500,32,18,Dark,true,Song,TextAlignment.Center);
            p.Write("新开一局后，原棋局会自动保存在这里。",35,257,500,45,15,Muted,align:TextAlignment.Center);
        }
        for (int i=0;i<paths.Count;i++)
        {
            string path=paths[i];
            try
            {
                var g=Room.Parse(path);
                string title=File.GetLastWriteTime(path).ToString("yyyy-MM-dd  HH:mm")+"       "+g.moves.Count+" 步       "+g.ResultText();
                p.Button(35,140+i*51,500,43,title,()=>LoadRecord(path),"scroll","outline",15,path);
            }
            catch {p.Write("无法读取  "+Path.GetFileName(path),37,147+i*51,490,27,14,Red);}
        }
        p.Button(35,422,500,54,"从文件打开",()=>{
            var picker=new OpenFileDialog{Title="打开象棋棋谱",Filter="象棋棋谱|*.json"};
            if(Directory.Exists(room.Archive)) picker.InitialDirectory=room.Archive;
            if(picker.ShowDialog(this)==true) LoadRecord(picker.FileName);
        },"open","primary",20);
    }
    void LoadRecord(string file)
    {
        try
        {
            var next=Match.Replay(Room.Parse(file));
            Confirm("载入棋谱","将载入 "+next.moves.Count+" 步棋谱，当前对局会自动归档。","确认载入",()=>Guard(()=>Sync(room.Replace(next,game.Token))));
        }
        catch(Exception ex){ Alert(ex.Message); }
    }
}
