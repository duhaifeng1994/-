using System.Runtime.InteropServices;
namespace DisplayProbe;

record Output(string Name,int Adapter,int Index,string GPU,long Luid,uint Target,int X,int Y,int Width,int Height)
{
    public override string ToString() => $"{Name.Replace(@"\\.\DISPLAY","屏幕 ")}    {Width} × {Height}    ({X}, {Y})";
}
static unsafe partial class Displays
{
    [DllImport("user32")] static extern nint MonitorFromPoint(long point,uint flags);
    [DllImport("user32")] static extern nint SetThreadDpiAwarenessContext(nint context);
    public static nint Monitor(Output o) {
        var prior=SetThreadDpiAwarenessContext(-4);
        try {
            long point=((long)(o.Y+o.Height/2)<<32)|(uint)(o.X+o.Width/2);
            var h=MonitorFromPoint(point,0);
            if(h==0) throw new InvalidOperationException("找不到显示器");
            return h;
        } finally {SetThreadDpiAwarenessContext(prior);}
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct AdapterName {
        public uint Type,Size;
        public long Luid;
        public uint Id;
        public fixed char Path[128];
    }
    [DllImport("user32")] static extern int DisplayConfigGetDeviceInfo(ref AdapterName request);
    public static bool IsDedicated(long luid) {
        AdapterName adapter=new(){Type=4,Size=276,Luid=luid};
        Check(DisplayConfigGetDeviceInfo(ref adapter));
        var path=new string(adapter.Path);
        return path.StartsWith(@"\\?\ROOT#DISPLAY#0001#",StringComparison.OrdinalIgnoreCase);
    }
    // Windows DISPLAYCONFIG_PATH_INFO and MODE_INFO (x64).
    [StructLayout(LayoutKind.Explicit, Size=72)]
    struct PathInfo {
        [FieldOffset(0)] public long Luid;
        [FieldOffset(8)] public uint Source;
        [FieldOffset(12)] public uint Mode;
        [FieldOffset(20)] public long TargetLuid;
        [FieldOffset(28)] public uint Target;
        [FieldOffset(40)] public uint Rotation;
        [FieldOffset(44)] public uint Scaling;
        [FieldOffset(48)] public uint Numerator;
        [FieldOffset(52)] public uint Denominator;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct SourceName {
        public uint Type,Size;
        public long Luid;
        public uint Id;
        public fixed char Name[32];
    }
    [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
    [DllImport("user32")] static extern int QueryDisplayConfig(uint flags,ref uint n,[Out] PathInfo[] paths,ref uint m,[Out] byte[] modes,nint topology);
    [DllImport("user32")] static extern int DisplayConfigGetDeviceInfo(ref SourceName request);
    [DllImport("dxgi")] static extern int CreateDXGIFactory1(in Guid id,out nint factory);
    static nint Slot(nint obj,int i) => (*(nint**)obj)[i];
    static nint Next(nint obj,int slot,int index) {
        nint item;
        int hr=((delegate* unmanaged[Stdcall]<nint,int,nint*,int>)Slot(obj,slot))(obj,index,&item);
        if ((uint)hr==0x887A0002) return 0;
        Marshal.ThrowExceptionForHR(hr);
        return item;
    }
    static void Check(int code) { if(code!=0) throw new System.ComponentModel.Win32Exception(code); }
    public static List<Output> Scan(Action<string>? trace=null) {
        Check(GetDisplayConfigBufferSizes(2,out var n,out var m));
        var paths=new PathInfo[n];
        var modes=new byte[m*64];
        Check(QueryDisplayConfig(2,ref n,paths,ref m,modes,0));
        var sources=new Dictionary<(long,string),PathInfo>();
        foreach(var path in paths.Take((int)n)) {
            SourceName s=new(){Type=1,Size=84,Luid=path.Luid,Id=path.Source};
            Check(DisplayConfigGetDeviceInfo(ref s));
            trace?.Invoke($"Win {new string(s.Name)} {s.Luid:X}"); sources[(s.Luid,new string(s.Name))]=path;
        }
        var list=new List<Output>();
        Marshal.ThrowExceptionForHR(CreateDXGIFactory1(new Guid("770aae78-f26f-4dba-a829-253c83d1b387"),out var factory));
        byte* desc=stackalloc byte[320];
        try {
            for(int a=0; ;a++) {
                var gpu=Next(factory,12,a);
                if(gpu==0) break;
                try {
                    // IDXGIAdapter::GetDesc, DXGI_ADAPTER_DESC x64
                    Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint,byte*,int>)Slot(gpu,8))(gpu,desc));
                    var model=new string((char*)desc);
                    long luid=*(long*)(desc+296);
                    for(int i=0; ;i++) {
                        var output=Next(gpu,7,i);
                        if(output==0) break;
                        try {
                            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint,byte*,int>)Slot(output,7))(output,desc));
                            var name=new string((char*)desc);
                            int* r=(int*)(desc+64);
                            trace?.Invoke($"DXGI {name} {luid:X} {r[4]}"); if(r[4]!=0 && sources.TryGetValue((luid,name),out var path) && path.Mode<m) { 
                                int offset=(int)path.Mode*64+16;
                                int Read(int pos)=>BitConverter.ToInt32(modes,offset+pos);
                                list.Add(new(name,a,i,model,luid,path.Target,Read(12),Read(16),Read(0),Read(4)));
                            }
                        } finally { Marshal.Release(output); }
                    }
                } finally { Marshal.Release(gpu); }
            }
        } finally { Marshal.Release(factory); }
        foreach(var pair in sources) {
            var p=pair.Value;
            if(p.Mode>=m || list.Any(o=>o.Luid==p.Luid && o.Name==pair.Key.Item2)) continue;
            int offset=(int)p.Mode*64+16;
            int Read(int pos)=>BitConverter.ToInt32(modes,offset+pos);
            list.Add(new(pair.Key.Item2,-1,-1,"GDI",p.Luid,p.Target,Read(12),Read(16),Read(0),Read(4)));
        }
        return list;
    }
}







