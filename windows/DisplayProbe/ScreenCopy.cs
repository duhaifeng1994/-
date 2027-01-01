using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace DisplayProbe;

static unsafe class ScreenCopy {
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo {
        public uint size;
        public int width,height;
        public ushort planes,bits;
        public uint compression,bytes,x,y,used,important,palette;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Cursor { public int size,flags; public nint handle; public int x,y; }
    [StructLayout(LayoutKind.Sequential)]
    struct Icon { public int type,x,y; public nint mask,color; }
    [DllImport("user32")] static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32")] static extern nint GetDC(nint hwnd);
    [DllImport("user32")] static extern int ReleaseDC(nint hwnd,nint dc);
    [DllImport("user32")] static extern bool GetCursorInfo(ref Cursor cursor);
    [DllImport("user32")] static extern bool GetIconInfo(nint handle,out Icon icon);
    [DllImport("user32")] static extern bool DrawIconEx(nint dc,int x,int y,nint icon,int w,int h,uint step,nint brush,uint flags);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32")] static extern bool GdiFlush();
    [DllImport("gdi32",SetLastError=true)] static extern nint CreateDIBSection(nint dc,ref BitmapInfo info,uint usage,out nint pixels,nint section,uint offset);
    [DllImport("gdi32",SetLastError=true)] static extern bool BitBlt(nint dest,int x,int y,int w,int h,nint source,int sx,int sy,uint op);

    // A process-local high resolution timer avoids rounding short frame waits to a scheduler tick.
    [DllImport("kernel32.dll",EntryPoint="CreateWaitableTimerExW")]
    static extern Microsoft.Win32.SafeHandles.SafeWaitHandle CreateTimer(nint attr,nint name,uint flags,uint access);
    [DllImport("kernel32.dll")]
    static extern bool SetWaitableTimer(Microsoft.Win32.SafeHandles.SafeWaitHandle handle,ref long due,int period,nint callback,nint arg,bool resume);

    static void Overlay(nint dc,Route r){
        Cursor c=new(){size=sizeof(Cursor)};
        if(!GetCursorInfo(ref c)||c.flags!=1||c.x<r.X||c.y<r.Y||
            c.x>=r.X+r.Width||c.y>=r.Y+r.Height||!GetIconInfo(c.handle,out var icon))return;
        try {DrawIconEx(dc,c.x-r.X-icon.x,c.y-r.Y-icon.y,c.handle,0,0,0,0,3);}
        finally {
            if(icon.mask!=0)DeleteObject(icon.mask);
            if(icon.color!=0)DeleteObject(icon.color);
        }
    }

    [DllImport("gdi32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern nint CreateDC(string driver,string device,nint output,nint init);
    public static void Pump(Stream pipe,Route r,int fps,int frames,CancellationToken token,bool dedicated=false,bool overlap=false){
        // Keep the DPI context, source DC and DIB on the same worker thread.
        var stats=FrameStats.Enabled?new FrameStats("capture"):null;
        nint prior=SetThreadDpiAwarenessContext(-4), screen=0,dc=0,dib=0,old=0,other=0,second=0;
        Task writer=Task.CompletedTask;
        try {
            screen=dedicated?CreateDC("DISPLAY",Displays.Scan().Single(o=>o.Luid==r.Gpu && o.Target==r.Target).Name,0,0):GetDC(0);
            dc=CreateCompatibleDC(screen);
            BitmapInfo info=new(){size=40,width=r.Width,height=-r.Height,planes=1,bits=32};
            dib=CreateDIBSection(screen,ref info,0,out var pixels,0,0);
            if(screen==0||dc==0||dib==0||pixels==0)throw new Win32Exception();
            old=SelectObject(dc,dib);
            if(old==0 || old==-1)throw new IOException("无法创建副屏画面缓冲区");
            if(overlap){
                other=CreateDIBSection(screen,ref info,0,out second,0,0);
                if(other==0||second==0)throw new Win32Exception();
            }
            int bytes=checked(r.Width*r.Height*4);
            var clock=Stopwatch.StartNew();
            using var handle=CreateTimer(0,0,2,0x100002);
            using var wake=new AutoResetEvent(false);
            if(!handle.IsInvalid)wake.SafeWaitHandle=handle;
            double next=0,copy=0,write=0,late=0,last=0;
            double interval=1000.0/fps;
            for(int i=0;frames==0||i<frames;i++){
                token.ThrowIfCancellationRequested();
                double delay=next-clock.Elapsed.TotalMilliseconds;
                if(delay>0.1){
                    long due=-(long)(delay*10000);
                    if(!handle.IsInvalid && SetWaitableTimer(handle,ref due,0,0,0,false))wake.WaitOne();
                    else Thread.Sleep((int)delay);
                }
                double start=clock.Elapsed.TotalMilliseconds;
                late+=Math.Max(0,start-next);
                next=(start-next>=interval?start:next)+interval;
                var t0=FrameStats.Now();
                r=LayoutCheck.Position(r,Displays.ActiveRoutes(false,true));
                var t1=FrameStats.Now();
                // SRCCOPY only. Never toggle CAPTUREBLT or the system cursor.
                if(!BitBlt(dc,0,0,r.Width,r.Height,screen,dedicated?0:r.X,dedicated?0:r.Y,0x00CC0020))throw new Win32Exception();
                var t2=FrameStats.Now();
                Overlay(dc,r);
                var t3=FrameStats.Now();
                if(!GdiFlush())throw new IOException("副屏画面复制失败");
                var t4=FrameStats.Now();
                // Discard a copy that straddled a Windows display move.
                if(LayoutCheck.Position(r,Displays.ActiveRoutes(false,true))!=r){i--;continue;}
                double copied=clock.Elapsed.TotalMilliseconds;
                var t5=FrameStats.Now();
                if(overlap){
                    writer.GetAwaiter().GetResult();
                    if(SelectObject(dc,other)!=dib)throw new IOException("副屏缓冲区切换失败");
                    (dib,other)=(other,dib);
                    (pixels,second)=(second,pixels);
                    var ready=second;
                    if(stats!=null)FrameStats.Input(t5);
                    writer=Task.Run(()=>pipe.Write(new ReadOnlySpan<byte>((void*)ready,bytes)));
                }else{
                    if(stats!=null)FrameStats.Input(t5);
                    pipe.Write(new ReadOnlySpan<byte>((void*)pixels,bytes));
                }
                double end=clock.Elapsed.TotalMilliseconds;
                if(stats!=null){
                    stats.Duration(overlap?"handoff":"pipe",t5,FrameStats.Now());
                    stats.Interval(t0);
                    stats.Duration("layout1",t0,t1);stats.Duration("layout2",t4,t5);
                    stats.Duration("blit",t1,t2);stats.Duration("cursor",t2,t3);stats.Duration("flush",t3,t4);
                    stats.Duration("total",t0,FrameStats.Now());
                    stats.Flush();
                }
                copy+=copied-start;write+=end-copied;
                if((i+1)%180==0){
                    Console.WriteLine($"capture {180000/(end-last):F1} fps, copy {copy/180:F2} ms, pipe {write/180:F2} ms, late {late/180:F2} ms");
                    last=end;copy=write=late=0;
                }
            }
            writer.GetAwaiter().GetResult();
        } finally {
            try{writer.GetAwaiter().GetResult();}catch(Exception){}
            stats?.Flush(true);
            if(old!=0 && old!=-1)SelectObject(dc,old);
            if(dib!=0)DeleteObject(dib);
            if(other!=0)DeleteObject(other);
            if(dc!=0)DeleteDC(dc);
            if(screen!=0){if(dedicated)DeleteDC(screen);else ReleaseDC(0,screen);}
            SetThreadDpiAwarenessContext(prior);
        }
    }
}
