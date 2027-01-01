using System.Diagnostics;
using System.IO;
namespace DisplayProbe;

static partial class Video
{
    public const int W=800,H=480;
    static string FindTool() {
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"AppData\Local\Microsoft\WinGet\Packages");
        if(Directory.Exists(root))
            foreach(var dir in Directory.GetDirectories(root,"Gyan.FFmpeg_*"))
                if(Directory.EnumerateFiles(dir,"ffmpeg.exe",SearchOption.AllDirectories).FirstOrDefault() is string exe) return exe;
        foreach(var dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';'))
            if(Path.IsPathFullyQualified(dir) && File.Exists(Path.Combine(dir,"ffmpeg.exe"))) return Path.Combine(dir,"ffmpeg.exe");
        throw new FileNotFoundException("请先安装 FFmpeg。");
    }
    static async Task<string> Run(string args,CancellationToken token,Func<Stream,Task>? read=null,Action<Stream>? write=null,Action<Process>? started=null) {
        token.ThrowIfCancellationRequested();
        using var p=Process.Start(new ProcessStartInfo(FindTool(),"-hide_banner -nostdin -nostats -loglevel error "+args){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=write!=null,RedirectStandardOutput=true,RedirectStandardError=true
        })!;
        void Kill(){try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}}
        using var reg=token.Register(Kill);
        started?.Invoke(p);
        var errors=p.StandardError.ReadToEndAsync();
        var pump=write==null?Task.CompletedTask:Task.Factory.StartNew(()=>{
            using var pipe=p.StandardInput.BaseStream;
            write(pipe);
        },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        try {
            string result="";
            if(read!=null) await read(p.StandardOutput.BaseStream);
            else result=await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            token.ThrowIfCancellationRequested();
            if(p.ExitCode!=0) throw new Exception($"FFmpeg 0x{p.ExitCode:X8} {(await errors).Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"%USERPROFILE%",StringComparison.OrdinalIgnoreCase)}");
            await pump;
            return result;
        } catch(EndOfStreamException) when(!token.IsCancellationRequested){
            await p.WaitForExitAsync(token);
            throw new IOException($"FFmpeg {p.ExitCode} {(await errors).Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"%USERPROFILE%")}");
        } finally { Kill(); await p.WaitForExitAsync();
            try{await pump;}catch(Exception) when(token.IsCancellationRequested || p.ExitCode!=0){}
            if(token.IsCancellationRequested && Environment.GetCommandLineArgs().Contains("--extension")) Console.WriteLine((await errors).Replace("\r","\n").Split("\n").TakeLast(15).Aggregate("",(a,b)=>a+" "+b)); }
    }
    public static async Task Preview(Output o,Func<byte[],Task> show,CancellationToken token,int limit=0,bool loopback=false) {
        string frames=limit>0?$"-frames:v {limit}":"";
        int count=0;
        var device=o.Adapter<0?0:o.Adapter;
        var source=$"ddagrab=output_idx={o.Index}:framerate=15:output_fmt=bgra";
        var args=o.Adapter<0 ? $"-f gdigrab -framerate 30 -draw_mouse 0 -offset_x {o.X} -offset_y {o.Y} -video_size {o.Width}x{o.Height} -i desktop -filter_complex \"[0:v]format=bgra" : $"-init_hw_device d3d11va=g:{device} -filter_hw_device g -filter_complex \"{source},hwdownload,format=bgra";
        if(loopback) args+=$",fps=30,trim=end_frame={limit},format=nv12[src]\" -map \"[src]\" -c:v h264_amf -usage lowlatency -bf 0 -b:v 15M -f null - -dec 0:0 -filter_complex \"[dec:0]null";
        args+=$",scale={W}:{H}:force_original_aspect_ratio=decrease,pad={W}:{H}:(ow-iw)/2:(oh-ih)/2,format=bgra[out]\" -map \"[out]\" {frames} -fps_mode passthrough -f rawvideo pipe:1";
        await Run(args,token,async stream=>{
            var data=new byte[W*H*4];
            while(await stream.ReadAtLeastAsync(data,data.Length,false,token)==data.Length) {
                await show(data);
                count++;
            }
        });
        if(count==0 || count<limit) throw new Exception("采集帧不足，请刷新设备后重试。");
    }
    public static async Task<string> Encode(CancellationToken token,Action<string> log) {
        var encoders=await Run("-encoders",token);
        var names=new[]{"h264_amf","h264_nvenc","h264_qsv","h264_mf"}.Where(x=>encoders.Contains(x)).ToArray();
        log("FFmpeg 提供的 H.264 接口（可用性待测） "+string.Join(", ",names));
        var file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".h264");
        try {
            var watch=Stopwatch.StartNew();
            var stats=await Run($"""-progress pipe:1 -re -f lavfi -i "testsrc2=size=1920x1200:rate=60,format=nv12" -frames:v 1800 -c:v h264_amf -usage lowlatency -bf 0 -b:v 15M -f h264 "{file}" """,token);
            watch.Stop();
            if(!stats.Split('\n').Any(s=>s.Trim()=="frame=1800")) throw new Exception("编码帧数不足");
            var result=$"h264_amf · NV12 · 1920×1200 · 1800 帧 · {watch.Elapsed.TotalSeconds:F2} 秒 · {1800/watch.Elapsed.TotalSeconds:F1} fps · {new FileInfo(file).Length} 字节";
            log(result);
            var decoded=await Run($"""-xerror -progress pipe:1 -i "{file}" -fps_mode passthrough -f null -""",token);
            if(!decoded.Split('\n').Any(s=>s.Trim()=="frame=1800")) throw new Exception("回放解码帧数不匹配");
            return "通过 · 合成视频完整解码 1800 帧";
        } finally { File.Delete(file); }
    }
}









