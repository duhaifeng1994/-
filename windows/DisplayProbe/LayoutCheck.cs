using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
namespace DisplayProbe;

record Route(long Gpu,uint Source,long TargetGpu,uint Target,int X,int Y,int Width,int Height,
    uint Rotation,uint Scaling,uint HzNumerator,uint HzDenominator)
{
    public bool Primary => X==0 && Y==0;
}

static unsafe partial class Displays
{
    [DllImport("user32")]
    static extern int SetDisplayConfig(uint n,[In] PathInfo[] paths,uint m,[In] byte[] modes,uint flags);

    [ThreadStatic] static PathInfo[]? queryPaths;
    [ThreadStatic] static byte[]? queryModes;
    public static Route[] ActiveRoutes(bool requireValidation=true,bool queryOnly=false)
    {
        Check(GetDisplayConfigBufferSizes(2,out var n,out var m));
        var paths=queryOnly && queryPaths?.Length>=n?queryPaths:new PathInfo[n];
        var modes=queryOnly && queryModes?.Length>=m*64?queryModes:new byte[m*64];
        if(queryOnly){queryPaths=paths;queryModes=modes;}
        Check(QueryDisplayConfig(2,ref n,paths,ref m,modes,0));
        // SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_VALIDATE. Never apply.
        var validation=queryOnly?0:SetDisplayConfig(n,paths,m,modes,0x20|0x40);
        if(requireValidation) Check(validation);
        else if(validation!=0) Console.WriteLine($"SDC_VALIDATE {validation}");
        var result=new Route[n];
        for(int j=0;j<n;j++){
            var p=paths[j];
            if(p.Mode>=m) throw new InvalidDataException("缺少显示模式");
            int pos=checked((int)p.Mode*64);
            int Read(int i)=>BitConverter.ToInt32(modes,pos+i);
            if(Read(0)!=1) throw new InvalidDataException("源模式无效");
            result[j]=new(p.Luid,p.Source,p.TargetLuid,p.Target,Read(28),Read(32),
                Read(16),Read(20),p.Rotation,p.Scaling,p.Numerator,p.Denominator);
        }
        return result;
    }
}

static class LayoutCheck
{
    static bool SameDisplay(Route a,Route b)=>a.TargetGpu==b.TargetGpu && a.Target==b.Target && a.Gpu==b.Gpu;
    public static Route ExtensionRoute(Route[] before,Route[] now){
        var extra=now.Where(n=>!before.Any(b=>SameDisplay(b,n))).ToArray();
        if(now.Length!=before.Length+1 || extra.Length!=1 || extra[0].Primary ||
           now.Count(n=>n.Primary)!=1 || now.DistinctBy(n=>(n.Gpu,n.Source)).Count()!=now.Length ||
           before.Any(b=>!now.Any(n=>SameDisplay(b,n) && b.Primary==n.Primary && b.Width==n.Width && b.Height==n.Height && b.Rotation==n.Rotation)))
            throw new IOException("显示设备或模式已变化，请保持扩展模式和原主屏");
        return extra[0];
    }
    public static Route Position(Route target,Route[] now){
        var r=now.SingleOrDefault(n=>SameDisplay(n,target));
        if(r==null || r.Primary || (r with {X=target.X,Y=target.Y})!=target ||
           now.Any(n=>n!=r && ((n.Gpu==r.Gpu && n.Source==r.Source) ||
              (n.X<r.X+r.Width && n.X+n.Width>r.X && n.Y<r.Y+r.Height && n.Y+n.Height>r.Y))))
            throw new IOException("副屏设备、模式或扩展区域发生变化");
        return r;
    }
    static string Compare(Route[] before,Route[] now) {
        if(before.Length==0 || before.Count(x=>x.Primary)!=1 || now.Count(x=>x.Primary)!=1 ||
            !now.Single(x=>x.Primary).Equals(before.Single(x=>x.Primary))) return "主屏异常";
        if(now.DistinctBy(x=>(x.Gpu,x.Source)).Count()!=now.Length) return "存在镜像";
        if(before.Except(now).Any()) return "原有输出发生变化";
        if(now.Length==before.Length) return "布局一致";
        if(now.Length!=before.Length+1) return "新增数量异常";
        var added=now.Except(before).Single();
        if(before.Any(x=>x.TargetGpu==added.TargetGpu && x.Target==added.Target)) return "目标重复";
        return "新增独立路径，归属与画面待核实";
    }

    static void Verify(Route[] baseline) {
        var primary=baseline.Single(x=>x.Primary);
        var extra=primary with {X=baseline.Max(x=>x.X+x.Width), Source=uint.MaxValue, Target=uint.MaxValue};
        var moved=extra with {X=-extra.Width};
        Route[] rearranged=[..baseline.Select(b=>b.Primary?b:b with {Y=b.Y+30}), moved];
        if(ExtensionRoute(baseline,rearranged)!=moved || Position(extra,[primary,moved])!=moved)
            throw new InvalidDataException("移动副屏校验失败");
        foreach(var invalid in new[]{primary, moved with {X=1}, moved with {Width=1}, moved with {Target=0}}){
            try{Position(extra,[primary,invalid]);}
            catch(IOException){continue;}
            throw new InvalidDataException("异常路径未拒绝");
        }
        if(Compare(baseline,baseline)!="布局一致" ||
           Compare(baseline,[..baseline,extra])!="新增独立路径，归属与画面待核实" ||
           Compare(baseline,[..baseline,extra with {Source=primary.Source}])!="存在镜像" ||
           Compare(baseline,[primary with {X=1}])!="主屏异常")
            throw new InvalidDataException("布局模拟测试未通过或基线含镜像");
    }

    public static int Run(string command,string file) {
        try {
            var current=Displays.ActiveRoutes();
            if(command=="--baseline") {
                Verify(current);
                using var stream=new FileStream(file,FileMode.CreateNew);
                JsonSerializer.Serialize(stream,current,new JsonSerializerOptions{WriteIndented=true});
                Console.WriteLine($"已保存 {current.Length} 条路径，系统验证及布局模拟测试通过");
                return 0;
            }
            var baseline=JsonSerializer.Deserialize<Route[]>(File.ReadAllText(file))!;
            var status=Compare(baseline,current);
            Console.WriteLine(status);
            return status=="布局一致"?0:2;
        } catch(Exception ex) {Console.Error.WriteLine($"0x{ex.HResult:X8} {ex.Message}");return 1;}
    }
}
