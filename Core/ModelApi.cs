using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Xiangqi;

public static class ModelApi
{
    const int MaxBytes=1024*1024;
    static HttpClient Client(bool proxy)=>new HttpClient(new HttpClientHandler{
        AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false,UseProxy=proxy,
        AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
    }){Timeout=Timeout.InfiniteTimeSpan,MaxResponseContentBufferSize=MaxBytes};
    static readonly HttpClient Network=Client(true),Here=Client(false);
    public static object Payload(Profile p,ModelQuestion q)
    {
        var text=Room.Json.Serialize(q.State);
        if(text.Length>48000)throw new GameError("context","棋局上下文过长，请关闭聊天或战术分析。");
        if(p.Protocol=="messages")
            return new{model=p.Model,system=q.SystemText,max_tokens=2048,stream=false,
                messages=new[]{new{role="user",content=text}}};
        if(p.Protocol=="responses")
            return new{model=p.Model,instructions=q.SystemText,input=text,store=false,stream=false};
        return new{model=p.Model,stream=false,messages=new[]{
            new{role="system",content=q.SystemText},new{role="user",content=text}}};
    }
    static object Field(object o,string name)=>o is IDictionary<string,object> map&&map.TryGetValue(name,out var v)?v:null;
    static IEnumerable<object> Items(object o)=>o is IEnumerable list&&!(o is string)?list.Cast<object>():Array.Empty<object>();
    static string Texts(object blocks,string type)=>string.Concat(Items(blocks)
        .Where(p=>Field(p,"type") as string==type).Select(p=>Field(p,"text") as string));
    public static string Decode(string raw,string protocol)
    {
        var root=Room.Json.DeserializeObject(raw);
        if(Field(root,"error")!=null)return null;
        if(protocol=="messages")return Texts(Field(root,"content"),"text");
        if(protocol=="responses")
        {
            if(Field(root,"status") is string st&&st!="completed")return null;
            return Field(root,"output_text") as string??string.Concat(Items(Field(root,"output"))
                .Where(o=>Field(o,"type") as string=="message").Select(o=>Texts(Field(o,"content"),"output_text")));
        }
        var first=Items(Field(root,"choices")).FirstOrDefault();
        var content=Field(Field(first,"message"),"content");
        return content as string??Texts(content,"text");
    }
    static string HttpError(int code)
    {
        string detail=code switch {
            401 or 403=>"请检查密钥和模型权限。",404=>"请检查协议、接口路径与模型 ID。",
            408=>"服务响应超时。",429=>"请求频率或额度受限，请稍后再试。",
            400 or 422=>"服务拒绝了请求，请检查协议与模型 ID。",
            >=300 and <400=>"已阻止重定向，请配置最终地址。",_=>"服务暂不可用。"};
        return "HTTP "+code+"  "+detail;
    }
    static async Task<ModelReply> Send(Profile p,ModelQuestion q,CancellationToken ct)
    {
        var uri=p.Validate();
        using var req=new HttpRequestMessage(HttpMethod.Post,uri);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if(p.Protocol=="messages")
        {
            req.Headers.Add("anthropic-version","2023-06-01");
            if(p.Secret!="")req.Headers.Add("x-api-key",p.Secret);
        }
        else if(p.Secret!="")req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",p.Secret);
        string payload=Room.Json.Serialize(Payload(p,q));
        if(p.Secret.Length>=6&&payload.Contains(p.Secret))
            return ModelReply.Failure("请求正文中检测到密钥，请检查聊天、模型 ID 或棋风偏好。");
        req.Content=new StringContent(payload,Encoding.UTF8,"application/json");
        var client=Profile.Loopback(uri)?Here:Network;
        // Do not reflect arbitrary HTTP errors, reason strings or raw model output
        // in the UI, logs, CLI results or a saved match.
        using var res=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        if(!res.IsSuccessStatusCode)return ModelReply.Failure(HttpError((int)res.StatusCode));
        if(res.Content.Headers.ContentLength>MaxBytes)return ModelReply.Failure("模型回复超过 1 MiB。");
        using var stop=ct.Register(()=>{try{res.Dispose();}catch{}});
        using var stream=await res.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var bytes=new MemoryStream();
        var chunk=new byte[8192];int n;
        while((n=await stream.ReadAsync(chunk,0,chunk.Length,ct).ConfigureAwait(false))>0)
        {
            if(bytes.Length+n>MaxBytes)return ModelReply.Failure("模型回复超过 1 MiB。");
            bytes.Write(chunk,0,n);
        }
        ct.ThrowIfCancellationRequested();
        string decoded=Decode(Room.Utf8.GetString(bytes.ToArray()).TrimStart('\ufeff'),p.Protocol);
        var reply=ModelReply.Parse(decoded,q);
        if(p.Secret.Length>=6&&(decoded?.Contains(p.Secret)==true||reply.Say?.Contains(p.Secret)==true))
            return ModelReply.Failure("回复含敏感信息，已丢弃。");
        return reply;
    }
    public static async Task<ModelReply> Ask(Profile p,ModelQuestion q,CancellationToken ct)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            p.Validate();ct.ThrowIfCancellationRequested();
            limit.CancelAfter(TimeSpan.FromSeconds(p.Timeout));
            return await Send(p,q,limit.Token).ConfigureAwait(false);
        }
        catch(Exception)when(ct.IsCancellationRequested){return ModelReply.Failure("调用已取消。");}
        catch(Exception)when(limit.IsCancellationRequested){return ModelReply.Failure("响应超时，请检查服务或调高超时秒数。");}
        catch(GameError ex){return ModelReply.Failure(ex.Message);}
        catch(HttpRequestException){return ModelReply.Failure("网络连接失败，请检查服务地址和 TLS。");}
        catch(IOException){return ModelReply.Failure("连接中断，请检查模型服务。");}
        catch(Exception){return ModelReply.Failure("响应格式异常，请检查模型协议和地址。");}
    }
}
