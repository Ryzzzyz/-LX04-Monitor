using System.Diagnostics;
using Microsoft.Win32;
using System.IO.MemoryMappedFiles;
using System.Security.Principal;

static class Program {
    public static string Exe=>Environment.ProcessPath;
    [STAThread] static int Main(string[] args){
        
        
        if(args.Length==2&&args[0]=="--sensor")return Helper(args[1]).GetAwaiter().GetResult();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        if(args.Contains("--test")){
            try{
                using var ev=new EventWaitHandle(false,EventResetMode.AutoReset);
                using var form=new Dashboard(ev,false,true);
                static void Prepare(Control c){_=c.Handle;foreach(Control child in c.Controls)Prepare(child);}
                Prepare(form);
                using var bmp=new Bitmap(form.Width,form.Height);
                form.DrawToBitmap(bmp,form.Bounds with {X=0,Y=0});
                bmp.Save(Path.ChangeExtension(Exe,".png"));
                return Task.Run(Tests.Run).GetAwaiter().GetResult();
            }catch(Exception ex){File.WriteAllText(Path.ChangeExtension(Exe,".error.txt"),ex.ToString());return 1;}
        }
        using var mutex=new Mutex(true,@"Local\LX04PortableUI",out var first);
        using var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LX04Show");
        if(!first){show.Set();return 0;}
        try{Application.Run(new Dashboard(show,args.Contains("--tray")));}
        catch(Exception e){MessageBox.Show(e.Message,"LX04 Monitor");return 1;}
        return 0;
    }
    static async Task<int> Helper(string pid){
        try{
            using var owner=Process.GetProcessById(int.Parse(pid));
            if(!string.Equals(owner.MainModule.FileName,Exe,StringComparison.OrdinalIgnoreCase))return 1;
            using var map=MemoryMappedFile.CreateNew(@"Local\LX04CpuTemp_v1",16);
            using var writer=map.CreateViewAccessor(0,16,MemoryMappedFileAccess.Write);
            using var stop=new CancellationTokenSource();
            var task=Task.Run(()=>Sensors.Thermal(stop.Token));
            while(!owner.HasExited&&!task.IsCompleted){
                writer.Write(0,(float)Sensors.Local);writer.Write(8,Environment.TickCount64);
                await Task.Delay(1200);
            }
            stop.Cancel();await Task.WhenAny(task,Task.Delay(2000));return 0;
        }catch{return 1;}
    }
}
static class Startup {
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name="LX04Portable";
    static string Cmd=>"\""+Program.Exe+"\" --tray";
    public static bool On {get{using var key=Registry.CurrentUser.OpenSubKey(Key);return string.Equals(key?.GetValue(Name) as string,Cmd,StringComparison.OrdinalIgnoreCase);}}
    public static void Set(bool on){
        using var key=Registry.CurrentUser.CreateSubKey(Key);
        if(on)key.SetValue(Name,Cmd);else key.DeleteValue(Name,false);
    }
}
sealed class Dashboard:Form {
    static Color Ink=Color.FromArgb(238,243,251),Dim=Color.FromArgb(165,182,204),Mint=Color.FromArgb(97,228,194),Blue=Color.FromArgb(136,185,255),Card=Color.FromArgb(30,42,60),Bg=Color.FromArgb(13,21,34);
    readonly NotifyIcon tray=new();
    readonly LocalServer server=new();
    readonly Link link;
    readonly CancellationTokenSource stop=new();
    readonly System.Windows.Forms.Timer tick=new(){Interval=500};
    readonly Label state,cpu,gpu,ct,gt,note;
    readonly Button install,pause,thermal;
    readonly CheckBox auto=new();
    readonly ToolStripMenuItem startItem=new("登录后自启"),pauseItem=new("暂停传输"),installItem=new("安装 / 更新面板");
    bool quitting,changing,busy;
    Label TextAt(Control parent,string title,int x,int y,int w,int h,float size,Color color,bool bold=false){
        var l=new Label{Text=title,AutoEllipsis=true,ForeColor=color,Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel),TextAlign=ContentAlignment.MiddleLeft};
        l.SetBounds(x,y,w,h);parent.Controls.Add(l);return l;
    }
    Button ActionAt(string title,int x,int y,int w,Action action,bool primary=false){
        var b=new Button{Text=title,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,BackColor=primary?Mint:Card,ForeColor=primary?Bg:Ink,Font=new Font("Microsoft YaHei UI",14,FontStyle.Bold,GraphicsUnit.Pixel)};
        b.FlatAppearance.BorderSize=0;b.SetBounds(x,y,w,42);b.Click+=(_,_)=>action();Controls.Add(b);return b;
    }
    (Label,Label) Metric(int x,string title,Color accent){
        var p=new Panel{BackColor=Card};p.SetBounds(x,108,265,132);Controls.Add(p);
        TextAt(p,title,17,10,220,25,15,accent,true);
        var val=TextAt(p,"—",16,34,244,54,30,Ink,true);
        var name=TextAt(p,"正在采样",17,91,234,26,13,Dim);
        return(name,val);
    }
    public Dashboard(EventWaitHandle show,bool hidden,bool render=false){
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        BackColor=Bg;ForeColor=Ink;StartPosition=FormStartPosition.CenterScreen;
        Text="LX04 Monitor  ·  小米副屏";FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;ClientSize=new Size(600,430);
        Icon=Icon.ExtractAssociatedIcon(Program.Exe);
        link=new Link(server);
        TextAt(this,"小米副屏",28,16,200,43,27,Ink,true);
        TextAt(this,"LX04   /   USB     •     2.0 BETA",372,25,210,26,13,Dim,true);
        state=TextAt(this,"正在启动",30,62,540,32,16,Mint);
        (cpu,ct)=Metric(28,"CPU   /   处理器",Mint);
        (gpu,gt)=Metric(307,"GPU   /   显卡",Blue);
        note=TextAt(this,"",28,248,395,40,13,Dim);
        thermal=ActionAt("启用测温",442,249,130,Elevate);
        install=ActionAt("安装 / 更新面板",28,311,184,()=>_=Install(),true);
        pause=ActionAt("暂停传输",224,311,162,()=>_=Pause());
        ActionAt("浏览器预览",398,311,174,Preview);
        auto.Text="登录 Windows 后自动启动";auto.ForeColor=Ink;auto.Font=new Font("Microsoft YaHei UI",14,GraphicsUnit.Pixel);
        auto.SetBounds(30,373,270,33);Controls.Add(auto);auto.CheckedChanged+=(_,_)=>SetAuto(auto.Checked);
        TextAt(this,"关闭窗口后继续在托盘运行",350,371,227,36,13,Dim);
        var menu=new ContextMenuStrip();
        menu.Items.Add("打开控制台",null,(_,_)=>Reveal());
        menu.Items.Add("浏览器预览",null,(_,_)=>Preview());
        menu.Items.AddRange(new ToolStripItem[]{installItem,pauseItem,startItem,new ToolStripSeparator()});
        installItem.Click+=(_,_)=>_=Install();pauseItem.Click+=(_,_)=>_=Pause();startItem.Click+=(_,_)=>SetAuto(!auto.Checked);
        menu.Items.Add("退出监控",null,(_,_)=>_=Quit());
        tray.Icon=Icon;tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>Reveal();tray.Text="LX04 Monitor";tray.Visible=!render;
        FormClosing+=(_,e)=>{if(!quitting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
        FormClosed+=(_,_)=>{tick.Stop();tray.Visible=false;tray.Dispose();stop.Cancel();server.Dispose();};
        Shown+=(_,_)=>{if(hidden)Hide();};
        if(!render)SyncAuto();
        tick.Tick+=(_,_)=>{
            if(show.WaitOne(0))Reveal();
            var d=Sensors.Current;
            string F(int? v,string unit)=>v.HasValue?v+unit:"—";
            cpu.Text=d.cpu;gpu.Text=d.gpu;
            ct.Text=F(d.cl,"%")+"   "+F(d.ct," °C");gt.Text=F(d.gl,"%")+"   "+F(d.gt," °C");
            note.Text=Sensors.Info;state.Text=link.State;
            thermal.Enabled=d.ct==null;
            installItem.Enabled=install.Enabled=link.Found&&!link.Paused&&!busy&&!link.Legacy;
            pauseItem.Enabled=pause.Enabled=!busy&&!link.Legacy;
            pauseItem.Text=pause.Text=link.Paused?"恢复传输":"暂停传输";
            tray.Text="LX04  |  CPU "+F(d.cl,"%")+"  "+F(d.ct,"°C")+"  |  GPU "+F(d.gl,"%");
        };
        if(render){ct.Text="24%   52 °C";gt.Text="8%   36 °C";cpu.Text="AMD Ryzen 7";gpu.Text="NVIDIA GeForce RTX";state.Text="LX04 在线 · 正在传输";note.Text="CPU 温度来自 LibreHardwareMonitor";return;} tick.Start();
        _=Task.Run(()=>Sensors.Sample(stop.Token));
        _=Task.Run(()=>Sensors.Thermal(stop.Token));
        _=Task.Run(()=>link.Loop(stop.Token));
    }
    void Reveal(){Show();WindowState=FormWindowState.Normal;Activate();}
    void SyncAuto(){changing=true;try{startItem.Checked=auto.Checked=Startup.On;}catch{auto.Enabled=startItem.Enabled=false;auto.Text="当前账户无权管理自启";}finally{changing=false;}}
    void SetAuto(bool value){
        if(changing)return;
        try{Startup.Set(value);}catch(Exception e){MessageBox.Show(e.Message);}
        SyncAuto();
    }
    void Preview(){try{Process.Start(new ProcessStartInfo(server.Url){UseShellExecute=true});}catch(Exception e){MessageBox.Show(e.Message);}}
    void Elevate(){
        if(MessageBox.Show("将请求管理员权限，仅运行测温子进程。部分主板需先安装 PawnIO。退出监控时测温进程会自动停止。继续吗？","CPU 测温",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
        try{Process.Start(new ProcessStartInfo(Program.Exe,"--sensor "+Environment.ProcessId){UseShellExecute=true,Verb="runas"});}
        catch(Exception e){MessageBox.Show(e.Message);}
    }
    async Task Install(){
        if(busy||!link.Found)return;
        busy=true;
        try{await link.Check(true);MessageBox.Show("面板已安装，USB 转发已启动。","LX04");}
        catch(Exception e){MessageBox.Show(e.Message,"请检查安装和连接");}finally{busy=false;}
    }
    async Task Pause(){if(busy)return;busy=true;if(link.Paused)link.Paused=false;else await link.Stop();busy=false;}
    async Task Quit(){
        if(quitting)return;
        if(busy){MessageBox.Show("请等待当前操作完成。");return;}
        quitting=true;busy=true;
        await Task.WhenAny(link.Stop(),Task.Delay(3500));stop.Cancel();Close();
    }
}




