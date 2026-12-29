using System.Diagnostics;
using System.IO;

namespace DisplayProbe;

// One producer per category. Only aggregate timings leave memory.
sealed class FrameStats(string name) {
    internal static readonly bool Enabled=Environment.GetEnvironmentVariable("SUIXIN_STATS")=="1";
    internal static readonly bool Balanced=Environment.GetEnvironmentVariable("SUIXIN_PACING")=="balanced";
    // No B-frames, so encoded packet k is raw input k. Match by index in a bounded
    // ring instead of popping a queue: an encoder start-up that outruns the ring
    // skips only the evicted samples and every later pair stays correct. The old
    // queue latched this metric off for the rest of the session after one overflow.
    // Includes pipe write, conversion, AMF, mux and reader scheduling.
    const int Ring=1024,Cap=512;
    static readonly object gate=new();
    static readonly long[] inputTime=new long[Ring];
    static long inputs,packets;
    internal static void Input(long time){lock(gate)inputTime[inputs++&(Ring-1)]=time;}
    internal void Packet(long now){
        lock(gate){
            long k=packets++;
            // Input k stays in its slot until input k+Ring overwrites it.
            if(k<inputs && inputs-k<=Ring)Duration("pipeToPacket",inputTime[k&(Ring-1)],now);
            else if(k<inputs)misses++;
        }
    }
    internal static string SelfTest(){
        // Start-up outruns the ring, then steady state: no latch, no mispair.
        for(long i=0;i<Ring*2;i++)Input(i);
        var stats=new FrameStats("self-test");
        for(long i=0;i<Ring*2;i++)stats.Packet(Ring*2);
        double D(long ticks)=>Stopwatch.GetElapsedTime(0,ticks).TotalMilliseconds;
        var s=stats.samples["pipeToPacket"];
        if(stats.misses!=Ring || s.Count!=Math.Min(Ring,Cap) || s.Max()!=D(Ring) || s.Min()!=D(Ring-Cap+1))
            throw new Exception($"pipeToPacket 配对 {s.Count}/{stats.misses}");
        lock(gate){inputs=packets=0;Array.Clear(inputTime);}
        return "PASS: pipeToPacket pairs by index after start-up overflow, evicted "+Ring;
    }
    static readonly object fileLock=new();
    readonly Dictionary<string,List<double>> samples=new();
    long start=Stopwatch.GetTimestamp(),previous,misses;
    internal static long Now()=>Stopwatch.GetTimestamp();
    internal void Duration(string key,long from,long to)=>Add(key,Stopwatch.GetElapsedTime(from,to).TotalMilliseconds);
    internal void Interval(long now){
        if(previous!=0)Duration("intervalMs",previous,now);
        previous=now;
    }
    internal void Add(string key,double value){
        if(!samples.TryGetValue(key,out var s))samples.Add(key,s=new(320));
        if(s.Count<Cap)s.Add(value);
    }
    internal void Flush(bool end=false){
        if(!end && Stopwatch.GetElapsedTime(start).TotalSeconds<5)return;
        if(!samples.Values.Any(s=>s.Count>0))return;
        var line=$"{DateTime.Now:s} {Environment.ProcessId} {name} {Usb.Width}x{Usb.Height}@{Usb.Fps} {(Balanced?"balanced":"immediate")}{(misses>0?$" miss={misses}":"")} n/p50/p95/p99";
        foreach(var (k,s) in samples){
            if(s.Count==0)continue;
            s.Sort();
            double P(int q)=>s[((s.Count*q+99)/100)-1];
            line+=FormattableString.Invariant($" {k}={s.Count}/{P(50):F2}/{P(95):F2}/{P(99):F2}");
            s.Clear();
        }
        start=Now();misses=0;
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
