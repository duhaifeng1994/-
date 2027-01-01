using System.IO;
using System.Windows;
namespace DisplayProbe;
public partial class App : Application
{
    [System.Runtime.InteropServices.DllImport("user32")] static extern nint SetThreadDpiAwarenessContext(nint context);
    protected override async void OnStartup(StartupEventArgs e) {
        base.OnStartup(e);
        if(e.Args.Length==1 && e.Args[0]=="--capture-online"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            try{
                var r=Displays.ActiveRoutes().Single(x=>Displays.IsDedicated(x.Gpu));
                await Video.Benchmark(r,"online");
                Shutdown(0);
            }catch(Exception ex){Console.Error.WriteLine(ex.Message);Shutdown(1);}
            return;
        }
        if(e.Args.Length==3 && e.Args[0]=="--capture-test" && e.Args[2] is "static" or "motion" or "desktop" or "gdi1" or "gdi2"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            try{Shutdown(await Extension.Test(e.Args[1],benchmark:e.Args[2]));}
            catch(Exception ex){Console.Error.WriteLine(ex.Message);Shutdown(1);}
            return;
        }
        if(e.Args.Contains("--gpu-probe")){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            try{await Video.GpuProbe();Shutdown(0);}
            catch(Exception ex){Console.Error.WriteLine(ex.Message);Shutdown(1);}
            return;
        }
        if(e.Args.Contains("--ack-test")){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            try{await FrameAcks.Check();Touch.Check();Shutdown(0);}
            catch(Exception ex){Console.Error.WriteLine(ex.Message);Shutdown(1);}
            return;
        }
        if(e.Args.Contains("--touch-test")){Touch.Check();Shutdown(0);return;}
        if(e.Args.Contains("--stats-test")){Console.WriteLine(FrameStats.SelfTest());Shutdown(0);return;}
        if(e.Args.Length==2 && e.Args[0] is "--live" or "--wifi"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            try{if(e.Args[0]=="--wifi"){Shutdown(await Usb.Wireless(e.Args[1]));return;}
                await Extension.Prepare(e.Args[1],Usb.Width,Usb.Height);Shutdown(await Usb.Run(e.Args[1],true));}
            catch(Exception ex){Console.WriteLine("会话结束 · "+ex.Message);
                File.AppendAllText(".driver-review/usb.log",$"{DateTime.Now:s} {ex.GetType().Name} {ex.HResult:X8} {ex.Message} {ex.StackTrace}\n".Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"%USERPROFILE%"));
                Shutdown(1);}
            return;
        }
        if(e.Args.FirstOrDefault()=="--usb"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            SetThreadDpiAwarenessContext(-4);
            try { Shutdown(e.Args.Length==2 ? await Extension.Test(e.Args[1],usb:true) : await Usb.Run(null)); }
            catch(Exception ex){Console.Error.WriteLine(ex.Message);Shutdown(1);}
            return;
        }
        if(e.Args.Length==2 && e.Args[0] is "--extension" or "--high-test"){
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            SetThreadDpiAwarenessContext(-4);
            try { Shutdown(await Extension.Test(e.Args[1],e.Args[0]=="--high-test")); }
            catch(Exception ex){Console.Error.WriteLine(ex.Message);Shutdown(1);}
            return;
        }
        if(e.Args.Length==2 && e.Args[0] is "--baseline" or "--compare") {
            Shutdown(LayoutCheck.Run(e.Args[0],e.Args[1]));
            return;
        }
        if(!e.Args.Contains("--self-test")) { new MainWindow().Show(); return; }
        
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        int code=0;
        var report=Path.Combine(AppContext.BaseDirectory,"self-test.txt");
        File.WriteAllText(report,DateTime.Now+Environment.NewLine);
        void Log(string line)=>File.AppendAllText(report,line+Environment.NewLine);
        try {
            Log(FrameStats.SelfTest());
            var window=new MainWindow { ShowActivated=false, ShowInTaskbar=false, Opacity=0 };
            window.Show();
            var outputs=Displays.Scan(Log);
            if(outputs.Count==0) { Log("无匹配输出"); code=1; }
            foreach(var o in outputs) {
                Log($"{o} {o.GPU} LUID {o.Luid:X} Target {o.Target} DXGI {o.Adapter}/{o.Index}");
                using var timer=new CancellationTokenSource(10000);
                try {
                    int frames=0;
                    await Video.Preview(o,b=>{frames++;return Task.CompletedTask;},timer.Token,15);
                    Log($"已接收 {frames} 帧");
                } catch(Exception ex){Log(ex.Message); code=1;}
            }
            await window.CheckPreview(Log);
            window.Close();
            using var timeout=new CancellationTokenSource(90000);
            Log(await Video.Encode(timeout.Token,Log));
        } catch(Exception ex) {Log(ex.Message);code=1;}
        Shutdown(code);
    }
}
