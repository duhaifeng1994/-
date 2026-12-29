using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Suixin;
public partial class Panel : Window {
    record Mode(string Code,string Title,string Size,string Rate);
    readonly Mode[] modes={
        new("base","基础","1920 × 1200","30 fps"),
        new("fast","流畅","1920 × 1200","60 fps"),
        new("hd","高清","2560 × 1600","30 fps"),
        new("hd60","高清＋","2560 × 1600","60 fps")
    };
    readonly Forms.NotifyIcon tray=new(){Icon=new System.Drawing.Icon(Application.GetResourceStream(new Uri("Suixin.ico",UriKind.Relative))!.Stream, 16, 16),Text="随心副屏"};
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly Stopwatch elapsed=new();
    readonly string root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,@"..\..\..\..\.."));
    string StopFile=>Path.Combine(root,".driver-review",$"panel-{Environment.ProcessId}.stop");
    string AddressFile=>Path.Combine(root,".driver-review","tablet-ip.txt");
    readonly string preference=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SuixinDisplay","quality.txt");
    bool active,closing,stopping,connected,restored;
    readonly Brush connectBrush;
    readonly bool smoke;
    string? failure;
    [STAThread] public static int Main(string[] args){
        var app=new Application();
        var wifiTest=Array.IndexOf(args,"--smoke-wifi")>=0;
        bool test=wifiTest || Array.IndexOf(args,"--smoke")>=0;
        bool background=Array.IndexOf(args,"--startup")>=0;
        using var signal=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,
            test?null:@"Local\SuixinDisplay.Show",out var first);
        if(!first && !test){if(!background)signal.Set();return 0;}
        var panel=new Panel(test);
        var registration=System.Threading.ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>{
            app.Dispatcher.InvokeAsync(panel.Restore);
        },null,-1,false);
        if(background){
            panel.ShowActivated=false;
            panel.Wifi.IsChecked=true;
            app.MainWindow=panel;
            panel.StartDetection();
            try{return app.Run();}finally{registration.Unregister(null);}
        }
        if(wifiTest)panel.Wifi.IsChecked=true;
        try{return app.Run(panel);}finally{registration.Unregister(null);}
    }
    public Panel():this(false){}
    Panel(bool smoke){
        this.smoke=smoke;
        InitializeComponent();
        connectBrush=Go.Background;
        Profiles.ItemsSource=modes;
        Profiles.SelectedIndex=1;
        try{
            if(File.Exists(AddressFile))Tablet.Text=File.ReadAllText(AddressFile).Trim();
            if(!smoke && File.Exists(preference)){
                var index=Array.FindIndex(modes,m=>m.Code==File.ReadAllText(preference));
                if(index>=0)Profiles.SelectedIndex=index;
            }
        }catch(IOException){}
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("打开随心副屏",null,(_,_)=>Restore());
        menu.Items.Add("断开并退出",null,(_,_)=>ExitFromTray());
        tray.ContextMenuStrip=menu;
        tray.DoubleClick+=(_,_)=>Restore();
        tray.Visible=true;
        if(!smoke){
            tray.BalloonTipClicked+=(_,_)=>{if(!active){Wifi.IsChecked=true;Manual.IsChecked=false;}Restore();};
            AutoStart.IsChecked=StartupEnabled();
            Loaded+=(_,_)=>StartDetection();
            Closed+=(_,_)=>StopDetection();
        }
        StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized)Hide();};
        Application.Current.SessionEnding+=(_,_)=>endingSession=true;
        Closing+=OnPanelClosing;
        Closed+=(_,_)=>{timer.Stop();tray.Dispose();menu.Dispose();};
        timer.Tick+=(_,_)=>{
            Duration.Text=elapsed.Elapsed.ToString(@"hh\:mm\:ss");
            if(smoke && elapsed.Elapsed.TotalSeconds>=8)Stop();
        };
        if(smoke){
            ShowActivated=false;
            Loaded+=(_,_)=>Toggle(this,new RoutedEventArgs());
        }
    }
    void Restore(){Show();WindowState=WindowState.Normal;Activate();}
    void OpenSettings(object sender,RoutedEventArgs args)=>Process.Start(new ProcessStartInfo("ms-settings:display"){UseShellExecute=true});
    void Display(string state,string detail,string color="#86BDF9"){
        State.Text=state;
        Detail.Text=detail;
        Lamp.Fill=(Brush)new BrushConverter().ConvertFromString(color)!;
        tray.Text="随心副屏 · "+state;
        if(smoke) File.AppendAllText(Path.Combine(root,".driver-review","panel-test.log"),state+" "+detail+"\n");
    }
    void Stop(){
        if(stopping)return;
        try{
            File.WriteAllText(StopFile,"stop");
            stopping=true;
            Go.IsEnabled=false;
            Display("正在断开","等待投屏结束并恢复显示布局。");
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            closing=false;Restore();Display("无法发送断开请求",ex.Message);
        }
    }
    void Progress(string value){
        if(value.StartsWith("address ")){
            Tablet.Text=value[8..];
            Display("正在连接 "+Tablet.Text,"正在验证配对信息。");return;
        }
        if(value.StartsWith("error ")){failure=value[6..];return;}
        if(value=="restored"){restored=true;return;}
        if(value=="restoring"){
            timer.Stop();Go.IsEnabled=false;
            Display("正在恢复桌面","正在关闭虚拟屏并核对原来的显示布局。");return;
        }
        if(stopping)return;
        switch(value){
            case "pairing":Display("等待平板确认","请在平板上确认配对。取消或超时将保留原配对。");break;
            case "waiting":Display(Manual.IsChecked==true?"正在连接 "+Tablet.Text:"正在查找已配对平板","请打开平板上的随心副屏，保持两端在同一局域网。");break;
            case "checking":Display("检查连接","请保持平板亮屏并解锁。");break;
            case "permission":Display("等待 Windows 确认","需要管理员权限来启用专用虚拟显示器。");break;
            case "starting":Display("正在连接平板","正在准备扩展桌面与加密视频通道。");break;
            case "connected":
                connected=true;
                elapsed.Restart();timer.Start();
                var m=(Mode)Profiles.SelectedItem;
                Display("已连接 · 小米平板",$"{m.Size}  ·  目标 {m.Rate}\n按 Windows 显示器排列拖动窗口到平板。","#55DFC1");
                Go.Content="断开连接";
                Go.Background=new SolidColorBrush(Color.FromRgb(202,57,77));
                if(!smoke)try{
                    Directory.CreateDirectory(Path.GetDirectoryName(preference)!);
                    File.WriteAllText(preference,m.Code);
                    if(Wifi.IsChecked==true)File.WriteAllText(AddressFile,Tablet.Text.Trim());
                }catch(Exception ex) when(ex is UnauthorizedAccessException or IOException){}
                break;
        }
    }
    void NetworkChanged(object sender,RoutedEventArgs args){
        bool wifi=Wifi.IsChecked==true;
        WirelessOptions.Visibility=wifi?Visibility.Visible:Visibility.Collapsed;
        Display("等待连接",wifi?"打开平板上的随心副屏即可连接。首次配对请接 USB 线并在平板上确认。":"用 USB 线连接并解锁小米平板，确认已允许 USB 调试。");
    }
    async void Toggle(object sender,RoutedEventArgs args){
        if(active){Stop();return;}
        if(Profiles.SelectedItem is not Mode profile)return;
        if(Wifi.IsChecked==true && Manual.IsChecked==true && (!System.Net.IPAddress.TryParse(Tablet.Text.Trim(),out var ip) || ip.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork)){
            Display("检查平板地址","请填写平板无线连接页面显示的 IPv4 地址。");return;
        }
        StopDetection();
        active=true;stopping=connected=restored=false;failure=null;
        Go.Content="取消连接"; Balanced.IsEnabled=Diagnostics.IsEnabled=Network.IsEnabled=Profiles.IsEnabled=AllowTouch.IsEnabled=false;
        Duration.Text="";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(StopFile)!);
            File.Delete(StopFile);
            var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8
            };
            start.Environment["SUIXIN_PACING"]=Balanced.IsChecked==true?"balanced":"immediate";
            start.Environment["SUIXIN_STATS"]=Diagnostics.IsChecked==true?"1":"0";
            foreach(var a in new[]{"-NoProfile","-File",Path.Combine(root,"tools","start-usb.ps1"),"-Profile",profile.Code,"-PanelPid",Environment.ProcessId.ToString()})start.ArgumentList.Add(a);
            if(Wifi.IsChecked==true){
                start.ArgumentList.Add("-Tablet");
                start.ArgumentList.Add(Manual.IsChecked==true?Tablet.Text.Trim():"auto");
                if(Pair.IsChecked==true)start.ArgumentList.Add("-Pair");
            }
            if(AllowTouch.IsChecked==true)start.ArgumentList.Add("-Touch");
            if(smoke){start.ArgumentList.Add("-TestSeconds");start.ArgumentList.Add("18");}
            using var process=Process.Start(start)!;
            var errors=process.StandardError.ReadToEndAsync();
            while(await process.StandardOutput.ReadLineAsync() is string line){
                if(line.StartsWith("SU USB "))Progress(line[7..]);
            }
            await process.WaitForExitAsync();
            await errors;
            if(process.ExitCode!=0 && failure==null)failure="启动程序异常结束，请检查设备连接和管理员授权。";
        }catch(Exception ex){failure=ex.Message;}
        finally{
            active=false;Diagnostics.IsChecked=false;Balanced.IsEnabled=Diagnostics.IsEnabled=Network.IsEnabled=true;Pair.IsChecked=false;timer.Stop();AllowTouch.IsChecked=false;AllowTouch.IsEnabled=Profiles.IsEnabled=Go.IsEnabled=true;
            Go.Content="连接平板";
            Go.Background=connectBrush;
            if(failure!=null)Display("连接提示",failure+(restored?"\n原显示布局已恢复。":""),"#FFBE73");
            else Display(connected?"已断开":"已取消",restored?"原显示布局已恢复。":"可以重新连接。");
            if(smoke)Application.Current.Shutdown(connected && restored && stopping && failure==null?0:1);
            else if(closing)Close();
            else StartDetection();
        }
    }
}
