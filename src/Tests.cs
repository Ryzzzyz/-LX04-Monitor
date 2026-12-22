using System.Text;
using System.Net.Http;
using System.Text.Json;
static class Tests {
    static void Assert(bool b,string msg){if(!b)throw new Exception(msg);}
    static string Report=>Path.ChangeExtension(Environment.ProcessPath,".test.txt");
    public static async Task<int> Run(){
        try{
            var mapName=@"Local\LX04_Test_"+Guid.NewGuid();
            using var map=System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(mapName,16);
            using var output=map.CreateViewAccessor();
            output.Write(0,53.8f);output.Write(8,Environment.TickCount64);
            Assert(Sensors.Shared(mapName)==54,"temperature sample");
            output.Write(8,Environment.TickCount64-7000);
            Assert(Sensors.Shared(mapName)==-1,"stale sample");
            using var s=new LocalServer(); Assert(new LibreHardwareMonitor.Hardware.Computer{IsCpuEnabled=true}!=null,"LHM");
            using var token=new CancellationTokenSource();
            _=Task.Run(()=>Sensors.Sample(token.Token));
            using var client=new HttpClient(new HttpClientHandler{UseProxy=false});
            Assert((await client.GetStringAsync(s.Url)).Contains("硬件监控"),"html");
            var log=new List<string>();string model="OTHER",pkg="";
            var l=new Link(s);
            l.Mock=args=>{
                var cmd=string.Join(" ",args);log.Add(cmd);
                return Task.FromResult(cmd switch {
                    "-d get-serialno"=>"sample",
                    "-s sample shell getprop ro.product.model"=>model,
                    "-s sample shell getprop sys.boot_completed"=>"1", "-s sample shell getprop service.adb.tcp.port"=>"-1",
                    "-s sample shell pm path local.lx04.panel"=>pkg==""?throw new IOException(""):pkg,
                    "-s sample install -r test.apk"=>"Success",
                    "-s sample reverse --list"=>"(reverse) tcp:3021 tcp:"+s.Port,
                    "-s sample reverse --remove tcp:3021"=>"",
                    _ when cmd.Contains("reverse tcp:0")=>"3021",
                    _ when cmd.Contains("am start")=>"Status: ok",
                    _=>throw new Exception(cmd)
                });
            };
            await l.Check();Assert(!l.Found&&log.Count==2,"model");
            model="LX04";await l.Check();Assert(l.Found&&l.State.Contains("安装"),"missing");
            pkg="package:panel";await l.Check(true);
            Assert(log.Last().EndsWith("port 3021")&&log.Any(c=>c.Contains("install -r")),"installation");
            await l.Stop();Assert(log.Last().Contains("--remove"),"cleanup");
            l.Paused=false;await l.Check();Assert(log.Last().EndsWith("port 3021"),"resume");
            l.Mock=_=>throw new IOException("more than one device");
            await l.Check();Assert(!l.Found&&l.State.Contains("一台"),"many devices");
            Assert(Sensors.Rank("CPU Package")<Sensors.Rank("Core #1")&&Sensors.Rank("Core (Tctl/Tdie)")==0,"thermal");
            Assert(Sensors.ParseMetric(" 48.52")==49 && Sensors.ParseMetric("N/A")==null,"fractional GPU");
            Assert(Assets.Read("LX04-Monitor.apk").Length>10000,"apk");
            string ver=await Runner.Run(Assets.Tools(),6000,"version");
            await Task.Delay(2800);
            var data=await client.GetStringAsync(s.Url+"/data");
            Assert(JsonDocument.Parse(data).RootElement.GetProperty("cl").TryGetInt32(out _),"sampling");
            token.Cancel();
            File.WriteAllText(Report,"PASS HTTP /data, model, install mock, reverse, cleanup, sensors, APK, ADB "+ver.Split('\n')[0]+"\n"+data);
            return 0;
        }catch(Exception e){File.WriteAllText(Report,e.ToString());return 1;}
    }
}




