using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace DisplayProbe;
static partial class Video {
    [DllImport("user32",CharSet=CharSet.Unicode)]
    static extern bool GetMonitorInfo(nint h,[In,Out] byte[] info);
    static string GpuSource(Route target,int rate){
        if(target.Primary || !Displays.IsDedicated(target.Gpu))throw new IOException("拒绝非专用副屏");
        var current=LayoutCheck.Position(target,Displays.ActiveRoutes(false,true));
        var o=Displays.Scan().Single(x=>x.Luid==current.Gpu && x.Target==current.Target);
        var h=Displays.Monitor(o);
        var b=new byte[104];b[0]=104;
        if(h==0 || !GetMonitorInfo(h,b) || (BitConverter.ToInt32(b,36)&1)!=0 ||
           System.Text.Encoding.Unicode.GetString(b,40,64).TrimEnd('\0')!=o.Name ||
           current!=LayoutCheck.Position(current,Displays.ActiveRoutes(false,true)))
            throw new IOException("无法核对虚拟显示器句柄");
        Console.WriteLine($"GPU {o} DXGI={o.Adapter}/{o.Index} HMONITOR={h}");
        return $"gfxcapture=hmonitor={(nuint)h}:max_framerate={rate}:capture_cursor=1:output_fmt=bgra,vpp_amf=format=nv12";
    }
    // Diagnostic color-loop only. Static WGC sources do not provide a live heartbeat.
    static async Task TestGpu(Route target,Func<ReadOnlyMemory<byte>,Task> send,CancellationToken token,string length,string options,string mux){
        var src=GpuSource(target,Usb.Fps);
        var args=$"-filter_complex \"{src}\"{length} -fps_mode passthrough -c:v h264_amf {options} -bf 0 -g {Usb.Fps} -b:v 15M {mux}";
        int count=0;
        using var guard=CancellationTokenSource.CreateLinkedTokenSource(token);
        guard.CancelAfter(2500);
        await Task.Run(()=>Run(args,guard.Token,stream=>AvcPackets.Read(stream,async data=>{
            guard.CancelAfter(1800);
            await send(data);
            count++;
        },target,guard.Token)),token);
        Console.WriteLine($"GPU frames={count}");
        if(count!=Usb.Fps*10)throw new IOException("GPU 采集提前结束");
    }
    internal static async Task Benchmark(Route target,string scene){
        string[] stages=scene=="online"?["capture","limit120","noCursor","convert","encode"]:["capture","convert","encode","gdi"];
        foreach(var stage in stages){
            if(target.Width!=1920 || target.Height!=1200)throw new IOException("本测试仅支持 1920×1200");
            var src=GpuSource(target,stage=="limit120"?120:60);
            bool raw=stage is "capture" or "limit120" or "noCursor";
            if(raw)src=src.Split(',')[0];
            if(stage=="noCursor")src=src.Replace("capture_cursor=1","capture_cursor=0");
            var input=stage=="gdi"?"-f rawvideo -pixel_format bgra -framerate 60 -video_size 1920x1200 -i pipe:0 -filter_threads 4 -vf format=nv12":$"-filter_complex \"{src}\"";
            var codec=raw || stage=="convert"?"wrapped_avframe":"h264_amf -usage ultralowlatency -async_depth 16 -preanalysis 0 -bf 0 -g 60 -b:v 15M";
            using var timeout=new CancellationTokenSource(4300);
            var watch=Stopwatch.StartNew();
            var points=new List<(double time,int frames)>();
            try{
                await Task.Run(()=>Run($"{input} -fps_mode passthrough -c:v {codec} -stats_period 0.25 -progress pipe:1 -f null -",timeout.Token,async stream=>{
                    using var reader=new StreamReader(stream);
                    while(await reader.ReadLineAsync(timeout.Token) is string line){
                        if(!line.StartsWith("frame="))continue;
                        LayoutCheck.Position(target,Displays.ActiveRoutes(false,true));
                        if(watch.Elapsed.TotalSeconds>=1)points.Add((watch.Elapsed.TotalSeconds,int.Parse(line[6..])));
                    }
                },stage=="gdi"?pipe=>ScreenCopy.Pump(pipe,target,60,0,timeout.Token):null));
            }catch(Exception) when(timeout.IsCancellationRequested){}
            Console.WriteLine(points.Count<2?$"BENCH {scene} {stage} insufficient samples":
                $"BENCH {scene} {stage} {(points[^1].frames-points[0].frames)/(points[^1].time-points[0].time):F1} fps samples={points.Count}");
        }
    }
    internal static async Task GpuProbe(){
        var r=Displays.ActiveRoutes().Single(x=>Displays.IsDedicated(x.Gpu));
        var src=GpuSource(r,60);
        using var timeout=new CancellationTokenSource(6500);
        var clock=Stopwatch.StartNew();
        var args=$"-filter_complex \"{src}\" -frames:v 120 -c:v h264_amf -usage ultralowlatency -bf 0 -b:v 15M -progress pipe:1 -f null -";
        var log=await Task.Run(()=>Run(args,timeout.Token));
        Console.WriteLine(string.Join(" ",log.Split('\n').Where(x=>x.StartsWith("frame=")))+" elapsed="+clock.ElapsedMilliseconds);
        LayoutCheck.Position(r,Displays.ActiveRoutes());
    }
}
