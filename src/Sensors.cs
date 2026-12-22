using System.IO.MemoryMappedFiles;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using LibreHardwareMonitor.Hardware;
using System.Text.Json;

record Reading(string cpu,string gpu,int? ct,int? gt,int? cl,int? gl,long ts);
static class Sensors {
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
    public static volatile Reading Current=new("CPU","GPU",null,null,null,null,0);
    public static string Json=>JsonSerializer.Serialize(Current);
    public static int Local=>local; static volatile int local=-1;
    public static volatile string Info="正在检测温度传感器…";
    public static int Shared(string mapName=@"Local\LX04CpuTemp_v1"){
        try{
            using var m=MemoryMappedFile.OpenExisting(mapName,MemoryMappedFileRights.Read);
            using var v=m.CreateViewAccessor(0,16,MemoryMappedFileAccess.Read);
            var t=v.ReadSingle(0);
            if(t is >0 and <130 && Environment.TickCount64-v.ReadInt64(8) is >=0 and <6000) return (int)Math.Round(t);
        }catch{}
        return -1;
    }
    public static int? ParseMetric(string text)=>double.TryParse(text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var value)&&value is >=0 and <=200?(int)Math.Round(value):null;
    public static int Rank(string name){
        string n=name.ToLowerInvariant();
        return n.Contains("tctl/tdie")?0:n.Contains("package")?1:n.Contains("tdie")?2:n.Contains("core max")?3:n.Contains("core average")?4:5;
    }
    public static async Task Thermal(CancellationToken token,bool helper=false){
        var pc=new Computer{IsCpuEnabled=true};
        try{
            while(!token.IsCancellationRequested){
                if(!helper && Shared()>0){await Task.Delay(2000,token);continue;}
                try{
                    pc.Open();
                    while(!token.IsCancellationRequested){
                        var list=new List<ISensor>();
                        foreach(var h in pc.Hardware.Where(h=>h.HardwareType==HardwareType.Cpu)){
                            h.Update();
                            list.AddRange(h.Sensors.Where(s=>s.SensorType==SensorType.Temperature && s.Value is >0 and <130));
                        }
                        var best=list.OrderBy(s=>Rank(s.Name)).ThenByDescending(s=>s.Value).FirstOrDefault();
                        local=best==null?-1:(int)Math.Round(best.Value.Value);
                        
                        await Task.Delay(2000,token);
                        if(!helper && Shared()>0){pc.Close();local=-1;break;}
                    }
                }catch(OperationCanceledException){break;}
                catch{local=-1;pc.Close();await Task.Delay(10000,token);}
            }
        }finally{pc.Close();}
    }
    public static async Task Sample(CancellationToken token){
        var cpu=Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","CPU")?.ToString()?.Trim()??"CPU";
        string smi=Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
        GetSystemTimes(out var i,out var k,out var u);
        while(!token.IsCancellationRequested){
            await Task.Delay(1000,token);
            string gpu="GPU"; int? gt=null,gl=null;
            if(File.Exists(smi))try{
                var row=(await Runner.Run(smi,4000,"--query-gpu=name,temperature.gpu,utilization.gpu","--format=csv,noheader,nounits")).Split('\n')[0].Split(',');
                gpu=row[0].Trim().Replace("NVIDIA GeForce ","");
                gt=ParseMetric(row[1]);
                gl=ParseMetric(row[2]);
            }catch{}
            GetSystemTimes(out var a,out var b,out var c);
            int load=Math.Clamp((int)Math.Round(100-100.0*(a-i)/Math.Max(1,b+c-k-u)),0,100);
            (i,k,u)=(a,b,c);
            int temp=Shared();
            if(temp>0) Info="CPU 温度来自本机测温服务";
            else {temp=local;Info=temp>0?"CPU 温度来自 LibreHardwareMonitor":"温度不可用 · 检查 PawnIO 和管理员权限";}
            Current=new(cpu,gpu,temp>0?temp:null,gt,load,gl,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            await Task.Delay(800,token);
        }
    }
}



