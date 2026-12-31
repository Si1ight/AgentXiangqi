using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Xiangqi;

// A profile belongs to the Windows user, not a game, export or player invitation.
// Revision is regenerated on any edit. A running host only uses the approved revision.
public sealed class Profile
{
    public string Label="",Url="",Model="",Secret="",Protocol="chat",Style="",Revision="";
    public int Timeout=45,Limit=60;
    public bool ShareChat=false,Scan=true;
    public string Caption(int index)=>Label!=""?Label:"接口 "+index;
    public string ProtocolText()=>Protocol=="messages"?"Messages":Protocol=="responses"?"Responses":"Chat Completions";
    static string FilePath(int index)
    {
        if(index<1||index>6)throw new GameError("profile","模型接口编号须为 1 至 6。");
        return Path.Combine(Room.Base,"models","slot"+index+".bin");
    }
    static string Line(string s,int max,string title,bool required=false)
    {
        s=(s??"").Trim();
        if(required&&s.Length==0)throw new GameError("profile","请填写"+title+"。");
        if(s.Length>max||s.Any(c=>char.IsControl(c)||CharUnicodeInfo.GetUnicodeCategory(c)==UnicodeCategory.Format))
            throw new GameError("profile",title+"应为不超过 "+max+" 个字符的单行文字。");
        return s;
    }
    public static bool Loopback(Uri u)
    {
        return u.Host.Equals("localhost",StringComparison.OrdinalIgnoreCase)||
          IPAddress.TryParse(u.Host.Trim('[',']'),out var ip)&&IPAddress.IsLoopback(ip);
    }
    public Uri Address()
    {
        Url=Line(Url,1000,"接口地址",true);
        if(Protocol!="chat"&&Protocol!="messages"&&Protocol!="responses")
            throw new GameError("profile","协议可选 chat、responses、messages。");
        if(Url.Contains("\\")||Url.Contains("?")||Url.Contains("#")||Url.Any(char.IsWhiteSpace)||
           !Uri.TryCreate(Url,UriKind.Absolute,out var u)||u.UserInfo!=""||u.Host==""||
           u.Scheme!=Uri.UriSchemeHttps&&!(u.Scheme==Uri.UriSchemeHttp&&Loopback(u)))
            throw new GameError("profile","请填 HTTPS 地址，本机回环也可用 HTTP。地址中请勿放入密钥或查询参数。");
        var path=u.AbsolutePath.TrimEnd('/');
        string suffix=Protocol=="chat"?"/chat/completions":Protocol=="messages"?"/messages":"/responses";
        foreach(var ending in new[]{"/chat/completions","/responses","/messages"})
        {
            if(path.EndsWith(ending,StringComparison.OrdinalIgnoreCase))
            {
                if(!ending.Equals(suffix,StringComparison.OrdinalIgnoreCase))
                    throw new GameError("profile","完整地址和协议不一致。请修改协议或只填写基础地址。");
                return new Uri(u.GetLeftPart(UriPartial.Authority)+path);
            }
        }
        if(path==""&&!(Protocol=="chat"&&u.Host.Equals("api.deepseek.com",StringComparison.OrdinalIgnoreCase)))path="/v1";
        return new Uri(u.GetLeftPart(UriPartial.Authority)+path+suffix);
    }
    public Uri Validate()
    {
        var uri=Address();
        Label=Line(Label,18,"配置名称");
        Model=Line(Model,144,"模型 ID",true);
        Style=Line(Style,240,"棋风偏好");
        Secret=Line(Secret,2048,"API 密钥");
        if(Secret.Any(c=>c<'!'||c>'~'))throw new GameError("profile","密钥包含不支持的空白或非 ASCII 字符。");
        if(Timeout<3||Timeout>180||Limit<1||Limit>1000)
            throw new GameError("profile","超时可设 3 至 180 秒，每方每局调用上限为 1 至 1000。");
        if(Secret.Length>=6&&(Url.Contains(Secret)||Model.Contains(Secret)||Label.Contains(Secret)||Style.Contains(Secret)))
            throw new GameError("profile","请仅在密钥栏填写 API 密钥。");
        return uri;
    }
    public static bool Exists(int index)
    {
        var f=new FileInfo(FilePath(index));
        return f.Exists&&f.Length>0;
    }
    public static Profile Read(int index)
    {
        string path=FilePath(index);
        if(!Exists(index))throw new GameError("profile","接口 "+index+" 尚未设置，请先保存配置。");
        try
        {
            using var file=Room.OpenSnapshot(path);
            if(file.Length<1||file.Length>65536)throw new InvalidDataException();
            using var data=new MemoryStream();file.CopyTo(data);
            byte[] raw=ProtectedData.Unprotect(data.ToArray(),null,DataProtectionScope.CurrentUser);
            try
            {
                var e=Room.Json.Deserialize<Profile>(Room.Utf8.GetString(raw));
                if(e==null||!Guid.TryParseExact(e.Revision,"N",out _))throw new InvalidDataException();
                e.Validate();return e;
            }
            finally{Array.Clear(raw,0,raw.Length);}
        }
        catch(Exception){throw new GameError("profile","无法读取接口 "+index+"。请使用当前 Windows 账户重新配置。");}
    }
    static void Write(int index,byte[] bytes)
    {
        string target=FilePath(index),temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {f.Write(bytes,0,bytes.Length);f.Flush(true);}
            if(File.Exists(target))Room.ReplaceSnapshot(temp,target,null);else File.Move(temp,target);
        }
        catch(Exception){throw new GameError("profile","无法保存模型设置，请检查当前账户的本机数据目录。");}
        finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}}
    }
    public void Save(int index)
    {
        Validate();
        Revision=Guid.NewGuid().ToString("N");
        byte[] raw=Room.Utf8.GetBytes(Room.Json.Serialize(this));
        try{Write(index,ProtectedData.Protect(raw,null,DataProtectionScope.CurrentUser));}
        catch(CryptographicException){throw new GameError("profile","当前 Windows 账户无法加密设置，未保存。");}
        finally{Array.Clear(raw,0,raw.Length);}
    }
    public static void Forget(int index)=>Write(index,Array.Empty<byte>());
    public static object Summary(int index)
    {
        try
        {
            if(!Exists(index))return new{slot=index,configured=false};
            var p=Read(index);
            return new{slot=index,configured=true,label=p.Label,model=p.Model,protocol=p.Protocol,
                server=p.Address().GetLeftPart(UriPartial.Authority),hasKey=p.Secret.Length!=0,
                timeout=p.Timeout,limit=p.Limit,shareChat=p.ShareChat,scan=p.Scan};
        }
        catch(GameError){return new{slot=index,configured=false,unreadable=true};}
    }
}
