using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Xiangqi;

// No real profiles, game folders or credentials are read by these checks.
sealed class DataScope:IDisposable
{
    readonly string original=Environment.GetEnvironmentVariable("XQ_HOME");
    readonly string id="Xiangqi-Test-"+Guid.NewGuid().ToString("N");
    readonly string folder;
    internal DataScope()
    {
        folder=Path.GetFullPath(Path.Combine(Path.GetTempPath(),id));
        if(Directory.Exists(folder))throw new IOException("Test directory already exists");
        Directory.CreateDirectory(folder);
        Environment.SetEnvironmentVariable("XQ_HOME",folder);
    }
    public void Dispose()
    {
        Environment.SetEnvironmentVariable("XQ_HOME",original);
        if(Path.GetFullPath(Path.Combine(Path.GetTempPath(),id))!=folder||Path.GetFileName(folder)!=id)return;
        if(!Directory.Exists(folder))return;
        void Clear(DirectoryInfo item)
        {
            if((item.Attributes&FileAttributes.ReparsePoint)!=0)return;
            foreach(var d in item.GetDirectories())Clear(d);
            foreach(var f in item.GetFiles())f.Delete();
            item.Delete(false);
        }
        Clear(new DirectoryInfo(folder));
    }
}

sealed class LocalModel:IDisposable
{
    readonly TcpListener server=new TcpListener(IPAddress.Loopback,0);
    readonly CancellationTokenSource finish=new();
    readonly Task loop;
    readonly Func<int,string> response;
    public const string Dummy="test-local-45-abcdef";
    public readonly string Address;
    public readonly List<string> Headers=new(),Bodies=new();
    public int Count{get{lock(Bodies)return Bodies.Count;}}
    public int Delay,Code=200;
    public string ReplyText,Protocol="chat";
    public bool DelayBody;
    public LocalModel(string move="h2e2",int delay=0,Func<int,string> replies=null)
    {
        Delay=delay;response=replies??(_=>move);
        server.Start();
        Address="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port;
        loop=Task.Run(Serve);
    }
    public Profile Profile(int limit=60)=>new Profile{Model="board-test",Protocol=Protocol,
        Url=Address,Secret=Dummy,Label="本机测试",Style="优先抢占中路",Limit=limit,Timeout=5};
    public static string Encode(string protocol,string move)
    {
        string line=Room.Json.Serialize(new{move,say="中路见。"});
        if(protocol=="messages")return Room.Json.Serialize(new{content=new object[]{new{type="thinking",thinking="ignored"},new{type="text",text=line}}});
        if(protocol=="responses")return Room.Json.Serialize(new{output=new[]{new{type="message",content=new[]{new{type="output_text",text=line}}}}});
        return Room.Json.Serialize(new{choices=new[]{new{message=new{content=line}}}});
    }
    async Task Serve()
    {
        while(!finish.IsCancellationRequested)
        {
            try
            {
                using var client=await server.AcceptTcpClientAsync();
                client.ReceiveTimeout=6000;client.SendTimeout=6000;
                using var stream=client.GetStream();
                using var buffer=new MemoryStream();int last=0;
                while(buffer.Length<65536)
                {
                    int b=stream.ReadByte();if(b<0)break;buffer.WriteByte((byte)b);
                    last=unchecked(last*256+b);if(last==0x0D0A0D0A)break;
                }
                string header=Encoding.ASCII.GetString(buffer.ToArray());
                if(header.Length==0)continue;
                if(header.IndexOf("100-continue",StringComparison.OrdinalIgnoreCase)>=0)
                {
                    var ok=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");stream.Write(ok,0,ok.Length);
                }
                int bytes=int.Parse(header.Split('\n').First(s=>s.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase)).Split(':')[1]);
                if(bytes<0||bytes>256*1024)throw new IOException();
                var data=new byte[bytes];
                for(int i=0;i<bytes;){int n=stream.Read(data,i,bytes-i);if(n==0)break;i+=n;}
                int index;
                lock(Bodies){index=Bodies.Count;Headers.Add(header);Bodies.Add(Room.Utf8.GetString(data));}
                byte[] result=Room.Utf8.GetBytes(ReplyText??Encode(Protocol,response(index)));
                if(Delay>0&&!DelayBody)await Task.Delay(Delay,finish.Token);
                string redirect=Code==302?"Location: "+Address+"/redirect\r\n":"";
                string headers="HTTP/1.1 "+Code+" fake\r\n"+redirect+"Content-Type: application/json; charset=utf-8\r\nContent-Length: "+result.Length+"\r\nConnection: close\r\n\r\n";
                var reply=Encoding.ASCII.GetBytes(headers);stream.Write(reply,0,reply.Length);stream.Flush();
                if(Delay>0&&DelayBody)await Task.Delay(Delay,finish.Token);
                stream.Write(result,0,result.Length);stream.Flush();
            }
            catch(Exception e)when(finish.IsCancellationRequested||e is IOException||e is SocketException){}
        }
    }
    public void Dispose(){finish.Cancel();server.Stop();loop.Wait(8000);finish.Dispose();}
}
