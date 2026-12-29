using System.Diagnostics;
using System.IO;
using System.Collections.Concurrent;

namespace DisplayProbe;

// One producer per category. Only aggregate timings leave memory.
sealed class FrameStats(string name) {
    internal static readonly bool Enabled=Environment.GetEnvironmentVariable("SUIXIN_STATS")=="1";
    internal static readonly bool Balanced=Environment.GetEnvironmentVariable("SUIXIN_PACING")=="balanced";
    // No B-frames. Match raw input and complete encoded packets in FIFO order.
    // Includes pipe write, conversion, AMF, mux and reader scheduling.
    static readonly ConcurrentQueue<long> inputs=new();
    static volatile bool saturated;
    internal static void Input(long time){
        if(saturated)return;
        if(inputs.Count>=64){saturated=true;return;}
        inputs.Enqueue(time);
    }
    internal void Packet(long now){
        if(!saturated && inputs.TryDequeue(out var input))Duration("pipeToPacket",input,now);
    }
    static readonly object fileLock=new();
    readonly Dictionary<string,List<double>> samples=new();
    long start=Stopwatch.GetTimestamp(),previous;
    internal static long Now()=>Stopwatch.GetTimestamp();
    internal void Duration(string key,long from,long to)=>Add(key,Stopwatch.GetElapsedTime(from,to).TotalMilliseconds);
    internal void Interval(long now){
        if(previous!=0)Duration("intervalMs",previous,now);
        previous=now;
    }
    internal void Add(string key,double value){
        if(!samples.TryGetValue(key,out var s))samples.Add(key,s=new(320));
        if(s.Count<512)s.Add(value);
    }
    internal void Flush(bool end=false){
        if(!end && Stopwatch.GetElapsedTime(start).TotalSeconds<5)return;
        if(!samples.Values.Any(s=>s.Count>0))return;
        var line=$"{DateTime.Now:s} {Environment.ProcessId} {name} {Usb.Width}x{Usb.Height}@{Usb.Fps} {(Balanced?"balanced":"immediate")} n/p50/p95/p99";
        foreach(var (k,s) in samples){
            if(s.Count==0)continue;
            s.Sort();
            double P(int q)=>s[((s.Count*q+99)/100)-1];
            line+=FormattableString.Invariant($" {k}={s.Count}/{P(50):F2}/{P(95):F2}/{P(99):F2}");
            s.Clear();
        }
        start=Now();
        Console.WriteLine(line);
        try{
            lock(fileLock){
                const string log=".driver-review/frame-stats.log";
                if(File.Exists(log)&&new FileInfo(log).Length>2097152)File.Move(log,log+".old",true);
                File.AppendAllText(log,line+Environment.NewLine);
            }
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
    }
}
