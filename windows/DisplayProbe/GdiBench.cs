using System.Diagnostics;
namespace DisplayProbe;

static partial class Video {
    internal static async Task GdiBench(Route target,bool reverse){
        using var self=Process.GetCurrentProcess();
        string[] filters=Usb.High && Usb.Fps==60?["legacy","amd","direct","overlap"]:["legacy","amd"];
        var fps=Usb.Fps;
        var count=fps==60?120:90;
        if(reverse)Array.Reverse(filters);
        foreach(var filter in filters){
            using var limit=new CancellationTokenSource(5600);
            Process child=null!;
            int n=0;
            var watch=new Stopwatch();
            double cpu=0,mem=0;
            long allocated=0;
            double Cpu()=>self.TotalProcessorTime.TotalMilliseconds+child.TotalProcessorTime.TotalMilliseconds;
            var vf=filter=="legacy"?"format=nv12":AmfConvert;
            var args=$"-f rawvideo -pixel_format bgra -framerate {fps} -video_size {target.Width}x{target.Height} -i pipe:0 -filter_threads 4 -vf {vf} -c:v h264_amf -usage ultralowlatency -async_depth 16 -preanalysis 0 -bf 0 -g {fps} -b:v {(Usb.High?30:15)}M -flush_packets 1 -flvflags no_duration_filesize -f flv pipe:1";
            await Task.Run(()=>Run(args,limit.Token,stream=>AvcPackets.Read(stream,data=>{
                n++;
                if(n==20){
                    cpu=Cpu();
                    allocated=GC.GetTotalAllocatedBytes();
                    watch.Start();
                }
                if(n>20 && n%15==0){
                    child.Refresh();self.Refresh();
                    mem=Math.Max(mem,(self.WorkingSet64+child.WorkingSet64)/1048576.0);
                }
                if(n==count-10){
                    watch.Stop();
                    Console.WriteLine($"GDI-TEST {filter} fps={(count-30)/watch.Elapsed.TotalSeconds:F1} cpuMs/frame={(Cpu()-cpu)/(count-30):F2} peakMiB={mem:F1} managedB/frame={(GC.GetTotalAllocatedBytes()-allocated)/(count-30)}");
                }
                return Task.CompletedTask;
            },target,limit.Token),pipe=>ScreenCopy.Pump(pipe,target,fps,count,limit.Token,filter=="direct",filter=="overlap"),p=>child=p));
            if(n!=count)throw new System.IO.IOException($"编码帧数异常 {n}");
        }
    }
}
