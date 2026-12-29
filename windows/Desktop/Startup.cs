using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using System.Security.Cryptography;

namespace Suixin;
public partial class Panel {
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Entry="SuixinDisplay";
    static string Command=>"\""+Path.Combine(AppContext.BaseDirectory,"随心副屏.exe")+"\" --startup";
    CancellationTokenSource? detection;
    static bool StartupEnabled(){
        try{
            using var key=Registry.CurrentUser.OpenSubKey(RunKey);
            return string.Equals(key?.GetValue(Entry) as string,Command,StringComparison.OrdinalIgnoreCase);
        }catch(UnauthorizedAccessException){return false;}
    }
    void ChangeStartup(object sender,RoutedEventArgs args){
        try{
            using var key=Registry.CurrentUser.CreateSubKey(RunKey);
            if(AutoStart.IsChecked==true)key.SetValue(Entry,Command);
            else if(StartupEnabled())key.DeleteValue(Entry,false);
        }catch(Exception ex){
            MessageBox.Show(this,ex.Message,"无法更改开机启动");
        }
        AutoStart.IsChecked=StartupEnabled();
        StopDetection();
        StartDetection();
    }
    void StopDetection(){
        detection?.Cancel();
        detection=null;
        Availability.Visibility=Visibility.Collapsed;
    }
    async void StartDetection(){
        if(smoke || active || detection!=null || AutoStart.IsChecked!=true)return;
        using var source=new CancellationTokenSource();
        detection=source;
        var token=source.Token;
        Availability.Visibility=Visibility.Visible;
        Availability.Text="正在检测局域网中的平板…";
        string? announced=null;
        int misses=0;
        var file=Path.Combine(root,".driver-review","wifi.dpapi");
        try{
            while(!token.IsCancellationRequested){
                string? found=null;
                string hint="等待平板 · 请打开平板上的随心副屏";
                try{
                    if(!File.Exists(file))hint="尚未配对 · 请先通过 USB 配对";
                    else found=await Task.Run(async ()=>{
                        var key=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
                        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(1400);
                        try{return (await DisplayProbe.Discovery.Find(key,timeout.Token)).ToString();}
                        finally{CryptographicOperations.ZeroMemory(key);}
                    },token);
                }catch(CryptographicException){hint="配对信息不可用 · 请重新配对";}
                catch(IOException){}
                catch(Exception ex) when(ex is System.Net.NetworkInformation.NetworkInformationException or System.Net.Sockets.SocketException or UnauthorizedAccessException){
                    hint="暂时无法检测，稍后重试";
                }
                token.ThrowIfCancellationRequested();
                if(found!=null){
                    misses=0;
                    Availability.Text="小米平板可连接 · "+found;
                    if(Manual.IsChecked!=true)Tablet.Text=found;
                    if(announced!=found){
                        announced=found;
                        tray.Text="随心副屏 · 小米平板可连接";
                        tray.ShowBalloonTip(6000,"发现已配对的小米平板","点击打开随心副屏，确认后开始无线投屏。",System.Windows.Forms.ToolTipIcon.Info);
                    }
                }else if(++misses>=2 || announced==null){
                    announced=null;
                    Availability.Text=hint;
                    tray.Text="随心副屏 · 等待平板";
                }
                await Task.Delay(8000,token);
            }
        }catch(OperationCanceledException) when(token.IsCancellationRequested){}
        finally{if(detection==source)detection=null;}
    }
}
