using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

static class Runner {
    public static async Task<string> Run(string file,int timeout,params string[] args){
        var info=new ProcessStartInfo(file){CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        foreach(var a in args)info.ArgumentList.Add(a);
        using var p=Process.Start(info);
        var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
        using var timer=new CancellationTokenSource(timeout);
        try{await p.WaitForExitAsync(timer.Token);}
        catch(OperationCanceledException){try{p.Kill();}catch{}throw new IOException("命令超时，请检查 USB 连接");}
        string s=(await stdout).Trim(), err=(await stderr).Trim();
        if(p.ExitCode!=0)throw new IOException(err.Length>0?err:s);
        return s;
    }
}
static class Assets {
    public static string Dir=>Environment.GetCommandLineArgs().Contains("--test")?Path.Combine(AppContext.BaseDirectory,"test-cache"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LX04Portable","2.0.0-beta1");
    public static byte[] Read(string file){
        using var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("LX04."+file)??throw new IOException(file);
        using var ms=new MemoryStream();input.CopyTo(ms);return ms.ToArray();
    }
    public static string Put(string file){
        Directory.CreateDirectory(Dir);
        var path=Path.Combine(Dir,file);
        var bytes=Read(file);
        if(!File.Exists(path)||!File.ReadAllBytes(path).SequenceEqual(bytes)){
            var tmp=path+"."+Guid.NewGuid();
            File.WriteAllBytes(tmp,bytes);File.Move(tmp,path,true);
        }
        return path;
    }
    public static string Tools(){
        foreach(string file in new[]{"AdbWinApi.dll","AdbWinUsbApi.dll","NOTICE.txt"})Put(file);
        return Put("adb.exe");
    }
}
sealed class LocalServer : IDisposable {
    readonly TcpListener listener=new(IPAddress.Loopback,0);
    readonly byte[] html=Assets.Read("panel.html");
    public int Port=>((IPEndPoint)listener.LocalEndpoint).Port;
    public string Url=>"http://127.0.0.1:"+Port;
    public long Last;
    public LocalServer(){listener.Start();_=Accept();}
    async Task Accept(){
        try{while(true){var c=await listener.AcceptTcpClientAsync();_=Answer(c);}}catch(ObjectDisposedException){}catch(SocketException){}
    }
    async Task Answer(TcpClient client){
        using(client)try{
            using var time=new CancellationTokenSource(3500);
            var stream=client.GetStream();
            var buf=new byte[8192];int count=0;
            string head;
            do{
                int n=await stream.ReadAsync(buf.AsMemory(count),time.Token);
                if(n==0)return;
                count+=n;head=Encoding.ASCII.GetString(buf,0,count);
            }while(!head.Contains("\r\n\r\n"));
            bool data=head.StartsWith("GET /data HTTP/"),home=head.StartsWith("GET / HTTP/");
            if(!Regex.IsMatch(head,@"(?im)^Host:\s*127\.0\.0\.1(:\d+)?\r?$"))return;
            if(data && head.Contains("Android",StringComparison.OrdinalIgnoreCase))Interlocked.Exchange(ref Last,Environment.TickCount64);
            var bytes=data?Encoding.UTF8.GetBytes(Sensors.Json):home?html:Array.Empty<byte>();
            string header="HTTP/1.1 "+(data||home?"200 OK":"404 Not Found")+"\r\nCache-Control: no-store\r\nConnection: close\r\nContent-Type: "+(data?"application/json":"text/html")+"; charset=utf-8\r\nContent-Length: "+bytes.Length+"\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(header),time.Token);
            await stream.WriteAsync(bytes,time.Token);
        }catch{}
    }
    public void Dispose()=>listener.Stop();
}
sealed class Link(LocalServer server) {
    public volatile string State="正在查找 USB 音箱…";
    public volatile bool Found;
    public volatile bool Paused;
    public volatile bool Legacy;
    public volatile bool Installing;
    public Func<string[],Task<string>> Mock;
    string adb,serial,remote;
    long lastStart;
    readonly SemaphoreSlim gate=new(1);
    Task<string> Run(params string[] args)=>Mock!=null?Mock(args):Runner.Run(adb,args.Contains("install")?90000:12000,args);
    Task<string> Device(params string[] args)=>Run(["-s",serial,..args]);
    public static string Friendly(string s){
        if(s.Contains("unauthorized"))return "请在音箱上允许 USB 调试";
        if(s.Contains("more than one"))return "请只连接一台 USB 调试设备";
        if(s.Contains("no devices")||s.Contains("no device")||s.Contains("not found"))return "等待音箱 · 请连接 USB 数据线";
        if(s.Contains("UPDATE_INCOMPATIBLE"))return "APK 签名不同，已保留原应用";
        var line=s.Trim().Split('\n').Last().Trim();
        return line.Length==0?"ADB 命令失败，请检查设备状态":line[..Math.Min(100,line.Length)];
    }
    public async Task Check(bool install=false){
        var expected=serial;
        await gate.WaitAsync();
        try{
            if(Paused||Legacy){if(install)throw new IOException("传输已暂停");return;}
            Installing=install;
            if(Mock==null)adb??=Assets.Tools();
            string id=(await Run("-d","get-serialno")).Trim();
            if(string.IsNullOrWhiteSpace(id)||id=="unknown"||id.Any(char.IsWhiteSpace))throw new IOException("等待已授权的 USB 设备");
            if(install && expected!=id)throw new IOException("连接设备已改变，请重新确认后安装");
            if(serial!=id){await Remove();serial=id;}
            if(!string.Equals(await Device("shell","getprop","ro.product.model"),"LX04",StringComparison.OrdinalIgnoreCase))
                throw new IOException("型号不符 · 仅支持 LX04");
            if(await Device("shell","getprop","sys.boot_completed")!="1")throw new IOException("等待 LX04 完成开机");
            if(await Device("shell","getprop","service.adb.tcp.port")=="5555"){
                await Device("usb");
                throw new IOException("已请求切换为 USB 调试，等待设备重新连接");
            }
            Found=true;
            if(install){
                State="正在安装面板…";
                var result=await Device("install","-r",Mock==null?Assets.Put("LX04-Monitor.apk"):"test.apk");
                if(!result.Contains("Success"))throw new IOException(result);
                lastStart=0;
            }
            if(remote!=null&&!await Owns())remote=null;
            if(remote==null || install){
                string pkg;
                try{pkg=await Device("shell","pm","path","local.lx04.panel");}
                catch(IOException e) when(string.IsNullOrWhiteSpace(e.Message)){pkg="";}
                if(!pkg.StartsWith("package:")){
                    if(install)throw new IOException("未检测到已安装的面板");State="已识别 LX04 · 请安装面板";return;
                }
            }
            if(remote==null){
                var port=await Device("reverse","tcp:0","tcp:"+server.Port);
                if(!ushort.TryParse(port,out var n)||n==0)throw new IOException("无法建立 USB 转发");
                remote=port;lastStart=0;
            }
            if(lastStart==0||Environment.TickCount64-lastStart>14000 && Environment.TickCount64-Interlocked.Read(ref server.Last)>9000){
                var s=await Device("shell","am","start","-W","-n","local.lx04.panel/.Panel","--ei","port",remote);
                if(!s.Contains("Status: ok"))throw new IOException(s);
                lastStart=Environment.TickCount64;
            }
            State=server.Last!=0 && Environment.TickCount64-Interlocked.Read(ref server.Last)<8500?"LX04 在线 · 正在传输":"USB 已连接 · 等待面板请求";
        }catch(Exception e){Found=false;State=Friendly(e.Message);if(install)throw new IOException(State);}
        finally{Installing=false;gate.Release();}
    }
    async Task<bool> Owns()=> (await Device("reverse","--list")).Split('\n').Any(x=>x.Trim().EndsWith($" tcp:{remote} tcp:{server.Port}"));
    async Task Remove(){
        try{if(remote!=null&&await Owns())await Device("reverse","--remove","tcp:"+remote);}catch{}
        remote=null;
    }
    public async Task Stop(){
        Paused=true;await gate.WaitAsync();
        try{await Remove();Found=false;State="已暂停 USB 传输";}finally{gate.Release();}
    }
    public async Task Loop(CancellationToken token){
        using var guard=new TcpListener(IPAddress.Loopback,59404);
        guard.ExclusiveAddressUse=true;
        while(!token.IsCancellationRequested){
            try{guard.Start();Legacy=false;break;}
            catch(SocketException){Legacy=true;State="旧版监控运行中或 59404 端口被占用";await Task.Delay(4000,token);}
        }
        while(!token.IsCancellationRequested){
            if(!Paused&&!Installing)await Check();
            await Task.Delay(4000,token);
        }
    }
}


