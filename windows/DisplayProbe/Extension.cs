using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
namespace DisplayProbe;
static class Extension {
    [DllImport("user32")] static extern bool SetWindowPos(nint h,nint order,int x,int y,int w,int height,uint flags);
    [DllImport("user32")] static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32")] static extern nint MonitorFromWindow(nint hwnd,uint flags);
    [DllImport("user32")] static extern bool GetWindowRect(nint hwnd, [Out] int[] rect);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string name,int mode,[In,Out] byte[] dm);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string name,byte[] dm,nint hwnd,uint flags,nint data);
    public static async Task Prepare(string path,int width,int height) {
        var baseline=JsonSerializer.Deserialize<Route[]>(File.ReadAllText(path))!;
        var routes=Displays.ActiveRoutes(false);
        File.AppendAllText(".driver-review/usb.log",string.Join("\n",routes.Select(r=>r.ToString()))+"\n");
        var extra=LayoutCheck.ExtensionRoute(baseline,routes);
        if(extra.Primary || !Displays.IsDedicated(extra.Gpu) || baseline.Any(r=>r.Gpu==extra.Gpu))throw new IOException("无法确认虚拟屏归属");
        var target=Displays.Scan().Single(o=>o.Luid==extra.Gpu && o.Target==extra.Target);
            if(extra.Width!=width || extra.Height!=height){
                var dm=new byte[220];
                dm[68]=220;
                if(!EnumDisplaySettings(target.Name,-1,dm))throw new IOException("虚拟屏切换失败 (7)");
                // DEVMODEW: request only dimensions and frequency, no primary or position change.
                BitConverter.GetBytes(0x580000).CopyTo(dm,72);
                BitConverter.GetBytes(width).CopyTo(dm,172);
                BitConverter.GetBytes(height).CopyTo(dm,176);
                BitConverter.GetBytes(60).CopyTo(dm,184);
                var test=ChangeDisplaySettingsEx(target.Name,dm,0,2,0);
                Console.WriteLine($"CDS_TEST {test}");
                if(test!=0)throw new IOException("虚拟屏切换失败 (8)");
                var applied=ChangeDisplaySettingsEx(target.Name,dm,0,0,0);
                Console.WriteLine($"CDS {applied}");
                if(applied!=0)throw new IOException("虚拟屏切换失败 (9)");
                await Task.Delay(1200);
            }
            var actual=Displays.ActiveRoutes();
            var mode=LayoutCheck.ExtensionRoute(baseline,actual);
            Console.WriteLine($"Actual {mode}");
            if(mode.Width!=width || mode.Height!=height || mode.HzNumerator!=60*mode.HzDenominator || mode.TargetGpu!=extra.TargetGpu || mode.Target!=extra.Target)throw new IOException("虚拟屏切换失败 (11)");
    }
    public static async Task<int> Test(string path,bool high=false,bool usb=false,string? benchmark=null) {
        if(benchmark!=null)await Prepare(path,Usb.Width,Usb.Height);
        if(high || usb) await Prepare(path,high?2560:Usb.Width,high?1600:Usb.Height);
        var baseline=JsonSerializer.Deserialize<Route[]>(File.ReadAllText(path))!;
        var routes=Displays.ActiveRoutes(false);
        foreach(var r in routes) Console.WriteLine(r);
        var extra=LayoutCheck.ExtensionRoute(baseline,routes);
        if(!Displays.IsDedicated(extra.Gpu))return 2;
        if(extra.Primary || baseline.Any(r=>r.Gpu==extra.Gpu && r.Source==extra.Source))return 3;
        var outputs=Displays.Scan();
        foreach(var o in outputs)Console.WriteLine($"{o} {o.GPU} {o.Adapter}/{o.Index}");
        var target=outputs.Single(o=>o.Luid==extra.Gpu && o.Target==extra.Target);

        var marker=new TextBlock{Text="B",FontSize=110,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        var window=new Window{Content=marker,Background=Brushes.Magenta,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowActivated=false,ShowInTaskbar=false,Topmost=true};
        var h=new WindowInteropHelper(window).EnsureHandle();
        try{
            window.Show();
            marker.BeginAnimation(UIElement.OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(0.3,1,TimeSpan.FromMilliseconds(270)){AutoReverse=true,RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever});
            if(!SetWindowPos(h,-1,target.X,target.Y,target.Width,target.Height,16))return 4;
            await Task.Delay(700);
            var prior=SetThreadDpiAwarenessContext(-4);
            try{
                if(!SetWindowPos(h,-1,target.X,target.Y,target.Width,target.Height,16))return 4;
            }finally{SetThreadDpiAwarenessContext(prior);}
            await Task.Delay(500);
            if(MonitorFromWindow(h,0)!=Displays.Monitor(target))return 12;
            if(benchmark!=null){
                window.Background=Brushes.MidnightBlue;
                marker.BeginAnimation(UIElement.OpacityProperty,null);
                marker.Text="P3";
                if(benchmark=="motion" || benchmark.StartsWith("gdi")){
                    var shift=new TranslateTransform();
                    marker.RenderTransform=shift;
                    shift.BeginAnimation(TranslateTransform.XProperty,new System.Windows.Media.Animation.DoubleAnimation(-400,400,TimeSpan.FromSeconds(1)){
                        AutoReverse=true,RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever});
                }
                if(benchmark=="desktop")window.Hide();
                await Task.Delay(300);
                if(benchmark.StartsWith("gdi"))await Video.GdiBench(extra,benchmark=="gdi2");
                else await Video.Benchmark(extra,benchmark);
                return 0;
            }
            if(usb){
                var clock=System.Diagnostics.Stopwatch.StartNew();
                var tick=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
                marker.FontSize=60;
                var blue=new SolidColorBrush(Color.FromRgb(20,60,156));
                var red=new SolidColorBrush(Color.FromRgb(168,49,58));
                var measure=Environment.GetEnvironmentVariable("SUIXIN_MEASURE")=="1";
                var patch=new Border{Background=blue,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
                if(measure){
                    window.Content=null;
                    var grid=new Grid();
                    grid.Children.Add(marker);grid.Children.Add(patch);
                    window.Content=grid;
                    window.Background=Brushes.DimGray;
                    patch.Width=window.ActualWidth*0.24;
                    patch.Height=window.ActualHeight*0.32;
                }else window.Background=blue;
                tick.Tick+=(_,_)=>{
                    if(!measure)window.Background=(int)clock.Elapsed.TotalSeconds%2==0?blue:red;
                    marker.Text=$"随心副屏    /    USB    ·    B     {clock.Elapsed.TotalSeconds:00.0} s";
                };
                tick.Start();
                try{return await Usb.Run(path,false,measure?new Latency(c=>patch.Background=c==1?blue:red):null);}
                finally{tick.Stop();}
            }
            using var timeout=new CancellationTokenSource(8000);
            Console.WriteLine($"Monitor {Displays.Monitor(target)}");
            await Video.Preview(target,b=>{Console.WriteLine("raw frame");return Task.CompletedTask;},timeout.Token,2);
            int[] rect=new int[4];GetWindowRect(h,rect);Console.WriteLine(string.Join(",",rect));
            int hits=0,index=0;
            await Video.Preview(target,data=>{
                int pos=(Video.H/2*Video.W+Video.W/4)*4;
                if(index++%15==0)Console.WriteLine($"bgr={data[pos]},{data[pos+1]},{data[pos+2]}");
                bool match=hits<5 ? data[pos]>170 && data[pos+1]<80 && data[pos+2]>170 :
                    data[pos]>170 && data[pos+1]>170 && data[pos+2]<80;
                if(match && ++hits==5){window.Background=Brushes.Cyan;marker.Margin=new Thickness(140,0,0,0);}
                return Task.CompletedTask;
            },timeout.Token,60,true);
            Console.WriteLine($"B phase matches {hits}/60");
            return hits>=10?0:5;
        } finally {window.Close();}
    }
}
