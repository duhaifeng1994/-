using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Channels;

namespace DisplayProbe;

sealed class Touch : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct Mouse { public int x,y,data; public uint flags,time; public nuint extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint type; public Mouse mouse; }
    [DllImport("user32")] static extern uint SendInput(uint count,Input[] inputs,int size);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern nint OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32")] static extern bool CloseDesktop(nint desktop);
    [DllImport("user32")] static extern nint GetThreadDesktop(uint thread);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(nint obj,int index,System.Text.StringBuilder name,int length,out int needed);
    static bool Interactive(){
        var desktop=OpenInputDesktop(0,false,1);
        if(desktop==0)return false;
        try{
            var name=new System.Text.StringBuilder(128);
            return GetUserObjectInformation(desktop,2,name,256,out _) && name.ToString().Equals("Default",StringComparison.OrdinalIgnoreCase);
        }finally{CloseDesktop(desktop);}
    }
    Route[] layout;
    Route target;
    readonly bool simulate;
    bool down,closed;
    int events;
    readonly List<int> diagnostic=new();
    public void Verify(){
        if(!simulate || down || events!=19 || !diagnostic.SequenceEqual(new[]{-1,-2,-3,-4,-5,-6,-8,-3,-4,-7}))
            throw new InvalidDataException("触摸自测未完成 "+events);
        Console.WriteLine("PASS: USB gesture sequence, both corners and drag cancellation");
    }
    readonly Channel<int> replies=Channel.CreateBounded<int>(1);
    public Task<int> Ack(CancellationToken token)=>replies.Reader.ReadAsync(token).AsTask();
    Touch(Route[] routes,Route screen,bool dry){layout=routes;target=screen;simulate=dry;}
    public static Touch Open(string path,bool dry){
        var before=JsonSerializer.Deserialize<Route[]>(File.ReadAllText(path))!;
        var now=Displays.ActiveRoutes();
        var r=LayoutCheck.ExtensionRoute(before,now);
        if(r.Primary||!Displays.IsDedicated(r.Gpu)||r.Width!=Usb.Width||r.Height!=Usb.Height)throw new IOException("拒绝控制非目标屏幕");
        return new(now,r,dry);
    }
    static int Axis(int normalized,int start,int length,int origin,int extent){
        long pixel=start-origin+(normalized*(length-1L)+32767)/65535;
        return (int)((pixel*65536+32768)/extent);
    }
    Input Move(int packed){
        int x=layout.Min(s=>s.X),y=layout.Min(s=>s.Y);
        return new(){mouse=new(){
            x=Axis(packed>>>16,target.X,target.Width,x,layout.Max(s=>s.X+s.Width)-x),
            y=Axis(packed&65535,target.Y,target.Height,y,layout.Max(s=>s.Y+s.Height)-y),
            flags=0xC001}};
    }
    static Input Button(uint flags,int data=0)=>new(){mouse=new(){flags=flags,data=data}};
    void Emit(params Input[] actions){
        if(simulate){events+=actions.Length;return;}
        if(SendInput((uint)actions.Length,actions,Marshal.SizeOf<Input>())!=actions.Length)
            throw new IOException("系统拒绝鼠标输入");
    }
    void Release(){
        if(!down)return;
        down=false;
        Emit(Button(4));
    }
    void Apply(int action,int packed){
        if(action==-7){Release();return;}
        if(!simulate){
            if(!Interactive()){Release();return;}
            var current=Displays.ActiveRoutes(false,true);
            if(!current.SequenceEqual(layout)){
                Release();
                target=LayoutCheck.Position(target,current);
                layout=current;
                return;
            }
        }
        if(!down && !simulate && (GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0))return;
        var move=Move(packed);
        switch(action){
            case -1 when !down: Emit(move,Button(2),Button(4));break;
            case -2 when !down: Emit(move,Button(8),Button(16));break;
            case -3 when !down: down=true;Emit(move,Button(2));break;
            case -4 when down: Emit(move);break;
            case -5 when down: Emit(move);Release();break;
            case -6 or -8 when !down: Emit(move,Button(0x800,action==-6?120:-120));break;
        }
    }
    public async Task Listen(Func<Task<int>> read,CancellationTokenSource session){
        try{
            while(true){
                int code=await read();
                if(code==0)break;
                if(code>0){if(!replies.Writer.TryWrite(code))throw new InvalidDataException();continue;}
                if(code < -8)throw new InvalidDataException();
                var pos=await read();
                if(simulate){
                    if((code==-1 && pos!=0)||(code==-5 && pos!=-1))throw new InvalidDataException("角落坐标错误");
                    diagnostic.Add(code);
                } lock(replies){if(closed)return;Apply(code,pos);}
            }
        }catch(Exception e){replies.Writer.TryComplete(e);try{session.Cancel();}catch(ObjectDisposedException){}}
        finally{Dispose();replies.Writer.TryComplete();}
    }
    public void Dispose(){lock(replies){closed=true;Release();}}
    public static void Check(){
        foreach(int w in new[]{1920,2560})
        foreach(int x in new[]{-w,5760}){
            int origin=Math.Min(0,x),extent=5760+w;
            foreach(int n in new[]{0,65535}){
                int actual=Axis(n,x,w,origin,extent)*extent/65536+origin;
                if(actual!=x+(n==0?0:w-1))throw new Exception("水平坐标");
                int height=w*10/16;
                if(Axis(n,104,height,0,2160)*2160/65536!=104+(n==0?0:height-1))throw new Exception("垂直坐标");
            }
        }
        var r=new Route(1,1,1,1,-1920,104,1920,1200,1,1,60,1);
        var t=new Touch([r],r,true);
        foreach(int cmd in new[]{-1,-2,-6,-8,-3,-4,-5,-3,-7,-3})t.Apply(cmd,0);
        t.Dispose();
        if(t.down||t.events!=21)throw new Exception("手势释放");
        Console.WriteLine("PASS: coordinates, click, menu, scroll, drag, cancel, disconnect");
    }
}
