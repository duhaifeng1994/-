using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace DisplayProbe;
static class Usb {
    static readonly string? Profile=Environment.GetEnvironmentVariable("SUIXIN_PROFILE");
    internal static readonly bool High=Profile is "hd" or "hd60";
    internal static readonly int Width=High?2560:1920, Height=High?1600:1200, Fps=Profile is "fast" or "hd60"?60:30;
    const string app="cn.suixin.probe";

    static async Task<string> Adb(string command,string? input=null){
        var tool=Environment.GetEnvironmentVariable("PROBE_ADB")??"adb.exe";
        var si=new ProcessStartInfo(tool){RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,UseShellExecute=false,CreateNoWindow=true};
        si.ArgumentList.Add("-d");
        if(command.StartsWith("shell ")||command.StartsWith("exec-in ")){
            var parts=command.Split(' ',2);
            si.ArgumentList.Add(parts[0]);si.ArgumentList.Add(parts[1]);
        }else foreach(var word in command.Split(' '))si.ArgumentList.Add(word);
        using var p=Process.Start(si)!;
        if(input!=null)await p.StandardInput.WriteAsync(input);
        p.StandardInput.Close();
        var output=p.StandardOutput.ReadToEndAsync();
        var err=p.StandardError.ReadToEndAsync();
        try{await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));}
        catch{if(!p.HasExited)p.Kill();throw;}
        if(p.ExitCode!=0)throw new IOException(command+" "+await err);
        return (await output).Trim();
    }
    public static async Task<int> Run(string? baseline,bool live=false,Latency? meter=null){
        using var timer=new CancellationTokenSource(40000);
        var ct=timer.Token;
        using var rsa=RSA.Create(2048);
        var req=new CertificateRequest("CN=localhost",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        using var tmp=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddHours(1));
        using var cert=X509CertificateLoader.LoadPkcs12(tmp.Export(X509ContentType.Pfx),null,X509KeyStorageFlags.UserKeySet);
        var secret=RandomNumberGenerator.GetBytes(32);
        var pin=Convert.ToBase64String(SHA256.HashData(cert.RawData));
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start(1);
        var local=((IPEndPoint)listener.LocalEndpoint).Port;
        var occupied=await Adb("reverse --list");
        // Android keeps 38888 open while waiting for Wi-Fi. Reserve it for LAN sessions.
        int port=38889;
        while(occupied.Contains($"tcp:{port} ") && port<38920)port++;
        await Adb($"reverse --no-rebind tcp:{port} tcp:{local}");
        var pair=$"tcp:{port} tcp:{local}";
        try {
            async Task<TcpClient> Connect(){
            for(int attempt=0;attempt<2;attempt++){
            await Adb($"shell am force-stop {app}");
            await Adb($"shell run-as {app} mkdir -p files");
            await Adb($"exec-in run-as {app} sh -c 'cat > files/usb'",pin+" "+Convert.ToBase64String(secret)+" "+port);
            Console.WriteLine(await Adb($"shell am start -n {app}/.MainActivity"));
            using var wait=CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(6000);
            try{return await listener.AcceptTcpClientAsync(wait.Token);}
            catch(OperationCanceledException) when(!ct.IsCancellationRequested){
                if(attempt==0)Console.WriteLine("等待平板超时，正在重新连接…");
            }
            }
            throw new IOException("平板未连接，请保持亮屏解锁并检查 USB 授权");
            }
            using var peer=await Connect();
            peer.NoDelay=true;
            using var tls=new SslStream(peer.GetStream());
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions{ServerCertificate=cert},ct);
            var auth=new byte[45];
            await tls.ReadExactlyAsync(auth,ct);
            if(!CryptographicOperations.FixedTimeEquals(auth,System.Text.Encoding.ASCII.GetBytes(Convert.ToBase64String(secret)+"\n")))throw new IOException("USB 认证失败");
            Console.WriteLine("USB "+tls.SslProtocol);
            return await Stream(tls,baseline,live,meter,timer,"USB");
        } catch(OperationCanceledException) when(live && File.Exists(".driver-review/stop-live")) {return 0;}
        finally {
            if((await Adb("reverse --list")).Split('\n').Any(s=>s.Trim().EndsWith(" "+pair,StringComparison.Ordinal)))
                await Adb($"reverse --remove tcp:{port}");
            await Adb($"shell run-as {app} rm -f files/usb");
        }
    }

    public static async Task<int> Wireless(string baseline){
        var address=Environment.GetEnvironmentVariable("SUIXIN_TABLET")!;
        var secret=ProtectedData.Unprotect(File.ReadAllBytes(".driver-review/wifi.dpapi"),null,DataProtectionScope.CurrentUser);
        using var timer=new CancellationTokenSource(75000);
        var ct=timer.Token;
        using var rsa=RSA.Create(2048);
        var req=new CertificateRequest("CN=localhost",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        using var tmp=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddHours(1));
        using var cert=X509CertificateLoader.LoadPkcs12(tmp.Export(X509ContentType.Pfx),null,X509KeyStorageFlags.UserKeySet);
        using var peer=new TcpClient();
        using var watch=new Timer(_=>{
            if(File.Exists(".driver-review/done-1") || (File.Exists(".driver-review/stop-live") && !File.Exists(".driver-review/live-heartbeat")))
                try{timer.Cancel();}catch(ObjectDisposedException){}
        },null,0,300);
        try {
            var ip=address=="auto"?await Discovery.Find(secret,ct):IPAddress.Parse(address);
            Console.WriteLine("SU USB address "+ip);
            for(int attempt=0;;attempt++){
                try{await peer.ConnectAsync(ip,38888,ct);break;}
                catch(SocketException ex) when(ex.SocketErrorCode==SocketError.ConnectionRefused && attempt<24){
                    await Task.Delay(750,ct);
                }
            }
            peer.NoDelay=true;
            using var tls=new SslStream(peer.GetStream());
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions{ServerCertificate=cert},ct);
            var nonce=new byte[32];
            await tls.ReadExactlyAsync(nonce,ct);
            byte[] Proof(byte tag)=>HMACSHA256.HashData(secret,(byte[])[tag,..cert.RawData,..nonce]);
            await tls.WriteAsync(Proof(1),ct);
            var reply=new byte[32];
            await tls.ReadExactlyAsync(reply,ct);
            if(!CryptographicOperations.FixedTimeEquals(reply,Proof(2)))throw new IOException("无线配对失败");
            Console.WriteLine("Wi-Fi "+tls.SslProtocol);
            File.WriteAllText(".driver-review/wifi-approved","ok");
            while(!File.ReadAllLines(".driver-review/cycle.log").Contains("enabled 1"))await Task.Delay(250,ct);
            await Task.Delay(4000,ct);
            await Extension.Prepare(baseline,Width,Height);
            return await Stream(tls,baseline,true,null,timer,"Wi-Fi");
        } catch(OperationCanceledException) when(File.Exists(".driver-review/stop-live")){return 0;}
    }
    static async Task<int> Stream(SslStream tls,string? baseline,bool live,Latency? meter,CancellationTokenSource timer,string mode){
            var ct=timer.Token;
            async Task Send(int v)=>await tls.WriteAsync(BitConverter.GetBytes(IPAddress.HostToNetworkOrder(v)),ct);
            async Task<int> Receive(){
                var b=new byte[4];await tls.ReadExactlyAsync(b,ct);
                return IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b));
            }
            Console.WriteLine($"{mode} {Width}×{Height} 目标 {Fps} fps");
            var control=live && baseline!=null && Environment.GetEnvironmentVariable("SUIXIN_TOUCH")=="1";
            var dry=control && Environment.GetEnvironmentVariable("SUIXIN_TOUCH_CHECK")=="1";
            using var touch=control?Touch.Open(baseline!,dry):null;
            await Send(Width);await Send(Height);await Send((live?1:0)+(Fps==60?2:0)+(meter!=null?4:0)+(control?8:0)+(dry?16:0)+(FrameStats.Balanced?32:0)+(FrameStats.Enabled?64:0));
            if(await Receive()!=1)throw new IOException("解码器未就绪");
            var feedback=touch?.Listen(Receive,timer)??meter?.Listen(Receive);
            int sent=0;
            // Opt in until longer trials demonstrate a presentation benefit.
            bool sync=Environment.GetEnvironmentVariable("SUIXIN_SYNC_ACK")!="0";
            var stats=FrameStats.Enabled?new FrameStats(mode+(sync?"-sync":"-async")):null;
            var acks=new FrameAcks(()=>touch?.Ack(ct)??Receive(),id=>{
                ct.ThrowIfCancellationRequested();
                timer.CancelAfter(6500);
                File.WriteAllText(".driver-review/live-heartbeat",id.ToString());
                if(id==30)Console.WriteLine("已连接，请按显示设置中的位置拖动窗口。点平板上方按钮断开。");
            },sync);
            if(live)timer.CancelAfter(6500);
            try{
            await Video.StreamUsb(baseline,async data=>{
                if(acks.MustDrain(sent))await acks.Drain(stats);
                long arrival=FrameStats.Now();
                stats?.Interval(arrival);
                stats?.Packet(arrival);
                stats?.Add("packetBytes",data.Length);
                meter?.Sending(sent+1);
                await Send(data.Length);await tls.WriteAsync(data,ct);sent++;
                stats?.Duration("tlsWrite",arrival,FrameStats.Now());
                stats?.Flush();
                if(live && sent%30==0){
                    acks.Begin(sent);
                    bool stop=File.Exists(".driver-review/stop-live");
                    if(stop || acks.MustDrain(sent))await acks.Drain(stats);
                    if(stop){
                        await Send(0);
                        if(feedback!=null)await feedback;
                        if(dry)touch!.Verify();
                        var rendered=await Receive();
                        var duration=await Receive();
                        await Receive(); await Receive();
                        Console.WriteLine($"{mode} 结束 · 发送 {sent} 帧 · 渲染 {rendered} 帧 · {duration} ms");
                        throw new OperationCanceledException();
                    }
                }
            },ct,live);
            await acks.Drain(stats);
            }catch{
                timer.Cancel();
                try{await acks.Drain(null);}catch(Exception){/* Preserve the stream failure. */}
                if(feedback!=null)try{await feedback;}catch(Exception){}
                throw;
            }finally{stats?.Flush(true);}
            await Send(0);
            if(feedback!=null)await feedback;
            var shown=await Receive();var ms=await Receive();
            Console.WriteLine($"sent={sent} rendered={shown} elapsed={ms}ms");
            var samples=await Receive();var phases=await Receive();
            Console.WriteLine($"surface samples={samples} phases={phases}");
            return (baseline==null||phases==3) && shown>0 && shown<=sent && sent==Fps*10?0:1;
    }
}
