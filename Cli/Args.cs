using System;
using System.Collections.Generic;
using System.Linq;

namespace Xiangqi;
sealed class Args
{
    readonly Dictionary<string,string> opts=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> words=new List<string>();
    public readonly string verb,FirstWord;
    public string this[string k] => opts.TryGetValue(k,out var s)?s:null;
    public bool Has(string k) => opts.ContainsKey(k);
    public int Number(string key,int fallback,int min,int max)
    {
        if (!Has(key)) return fallback;
        if (!int.TryParse(this[key],out int value) || value<min || value>max)
            throw new GameError("arguments","--"+key+" 范围 "+min+" 到 "+max+"。");
        return value;
    }
    public string One(string example)
    {
        if (words.Count!=1) throw new GameError("arguments","用法  xq "+example);
        return words[0];
    }
    public void Check(string allowed="",int min=0,int max=0)
    {
        string flags=" room json ascii compact side "+allowed+" ";
        foreach(string k in opts.Keys)
            if (!flags.Contains(" "+k+" ")) throw new GameError("arguments","此命令不支持 --"+k+"。");
        if (words.Count<min || words.Count>max) throw new GameError("arguments","参数数量有误，输入 xq help 查看用法。");
    }
    public Args(string[] args)
    {
        for (int i=0;i<args.Length;i++)
        {
            var a=args[i];
            if (a=="-h" || a=="/?") a="--help";
            if (a=="-j") a="--json";
            if (a=="-t") a="--timeout";
            if (!a.StartsWith("--")) { words.Add(a); continue; }
            var parts=a.Substring(2).Split(new[]{'='},2);
            string k=parts[0].ToLowerInvariant(),v="";
            if (Has(k)) throw new GameError("arguments","重复的参数 --"+k);
            switch(k)
            {
                case "room": case "agent": case "side": case "name": case "at": case "after":
                case "timeout": case "say": case "fen": case "from": case "last": case "ply":
                case "red": case "black": case "protocol": case "label": case "model": case "url":
                case "out": case "seed": case "cycles": case "max-ply": case "cpu-ms": case "wall-ms": case "delay": case "games":
                case "player": case "game": case "startup-ms":
                case "limit": case "slot": case "style": case "calls":
                    if (parts.Length==2) v=parts[1];
                    else if (++i<args.Length && !args[i].StartsWith("--")) v=args[i];
                    if (string.IsNullOrWhiteSpace(v)) throw new GameError("arguments","--"+k+" 缺少值。");
                    break;
                case "trust": case "resume": case "demo": case "fast": case "swap":
                case "json": case "compact": case "ascii": case "force": case "help": case "open":
                case "wait": case "png": case "flip": case "captures": case "checks": case "scan":
                case "allow-api": case "share-chat": case "no-scan": case "key-stdin": case "no-key": case "once":
                    if(parts.Length>1) throw new GameError("arguments","--"+k+" 不需要值。");
                    break;
                default: throw new GameError("arguments","未知参数，请查看 xq help。密钥请用 --key-stdin 输入。");
            }
            opts[k]=v;
        }
        FirstWord=words.FirstOrDefault()?.ToLowerInvariant();
        verb=Has("help")?"help":words.Count==0?"see":words[0].ToLowerInvariant();
        if (words.Count>0) words.RemoveAt(0);
        if (Has("side") && this["side"]!="red" && this["side"]!="black")
            throw new GameError("bad_side","--side 可选 red 或 black。");
        if (verb=="move") verb="play";
        if (verb=="board" || verb=="status") verb="see";
        if (verb=="legal") verb="moves";
        if (verb=="preview") verb="try";
    }
}
