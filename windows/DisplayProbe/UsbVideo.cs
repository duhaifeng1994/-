using System.IO;
using System.Text.Json;

namespace DisplayProbe;
static partial class Video {
    // Keep the GDI source. AMF converts its full-range RGB pixels to limited-range
    // BT.709 video; override the RGB metadata inherited by the hardware frames.
    const string AmfConvert="vpp_amf=format=nv12,setparams=range=tv:colorspace=bt709";
    public static async Task StreamUsb(string? baseline,Func<ReadOnlyMemory<byte>,Task> send,CancellationToken token,bool live){
        var size=$"{Usb.Width}x{Usb.Height}";
        var input=$"-re -f lavfi -i testsrc2=size={size}:rate={Usb.Fps}";
        Route? target=null;
        if(baseline!=null){
            var before=JsonSerializer.Deserialize<Route[]>(File.ReadAllText(baseline))!;
            var now=Displays.ActiveRoutes();
            if(live) File.AppendAllText(".driver-review/usb.log",string.Join("\n",now.Select(r=>r.ToString()))+"\n");
            target=LayoutCheck.ExtensionRoute(before,now);
            if(target.Primary||target.Width!=Usb.Width||target.Height!=Usb.Height||!Displays.IsDedicated(target.Gpu)||before.Any(x=>x.Gpu==target.Gpu)) throw new IOException("新增路径不是本机专用虚拟屏或分辨率与档位不符");
            var primary=before.Single(x=>x.Primary);
            var side=target.X+target.Width<=primary.X?"左侧":target.X>=primary.X+primary.Width?"右侧":target.Y<primary.Y?"上方":"下方";
            Console.WriteLine($"虚拟屏位于主屏{side}，坐标 ({target.X}, {target.Y})");
            input=$"-f rawvideo -pixel_format bgra -framerate {Usb.Fps} -video_size {size} -i pipe:0";
        }
        var fastConvert=target!=null && Environment.GetEnvironmentVariable("SUIXIN_CPU_CONVERT")!="1";
        var overlap=fastConvert && Usb.High && Usb.Fps==60 && Environment.GetEnvironmentVariable("SUIXIN_OVERLAP")=="1";
        Action<Stream>? capture=target==null?null:pipe=>ScreenCopy.Pump(pipe,target,Usb.Fps,live?0:Usb.Fps*10,token,overlap:overlap);
        var lengthOption=live?"":$" -frames:v {Usb.Fps*10}";

        if(Usb.High && !fastConvert){
            var args=$"{input}{lengthOption} -vf format=nv12 -c:v h264_amf -usage lowlatency -bf 0 -g {Usb.Fps} -b:v 30M -f h264 pipe:1";
            await Task.Run(()=>Run(args,token,stream=>ReadAnnex(stream,send,target,token),capture),token);
            return;
        }
        var options="-usage ultralowlatency -async_depth 16 -preanalysis 0";
        var filter=fastConvert?AmfConvert:"format=nv12";
        var encoder=$"-filter_threads 4 -vf {filter} -c:v h264_amf {options} -bf 0 -g {Usb.Fps} -b:v {(Usb.High?30:15)}M";
        var mux="-flush_packets 1 -flvflags no_duration_filesize -f flv pipe:1";
        if(!live && target!=null && Environment.GetEnvironmentVariable("SUIXIN_GPU")=="1"){
            await TestGpu(target,send,token,lengthOption,options,mux);
            return;
        }
        await Task.Run(()=>Run($"{input}{lengthOption} {encoder} {mux}",token,stream=>AvcPackets.Read(stream,send,target,token),capture),token);
    }

    static async Task ReadAnnex(Stream stream,Func<ReadOnlyMemory<byte>,Task> send,Route? target,CancellationToken token){
        var chunk=new byte[65536];
        using var unit=new MemoryStream();
        int zeros=0,prefix=0;
        while(true){
            int n=await stream.ReadAsync(chunk,token);
            if(n==0)break;
            if(target!=null)LayoutCheck.Position(target,Displays.ActiveRoutes(false,queryOnly:true));
            for(int i=0;i<n;i++){
                byte b=chunk[i];
                if(prefix!=0 && (b&31)==9 && unit.Length>prefix){
                    await send(unit.GetBuffer().AsMemory(0,(int)unit.Length-prefix));
                    unit.SetLength(0);
                    unit.Write(new byte[]{0,0,0,1});
                }
                prefix=b==1 && zeros>=2 ? Math.Min(zeros,3)+1 : 0;
                zeros=b==0 ? zeros+1:0;
                unit.WriteByte(b);
                if(unit.Length>8388608)throw new IOException("视频单元超过上限");
            }
        }
        if(unit.Length>0)await send(unit.GetBuffer().AsMemory(0,(int)unit.Length));
    }
}
