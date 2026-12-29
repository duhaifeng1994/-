using System.IO;
using System.Diagnostics;
namespace DisplayProbe;

sealed class Latency(Action<int> show) {
    readonly System.Collections.Concurrent.ConcurrentDictionary<int,long> sent=new();
    readonly List<double> transport=new(), total=new();
    long start;
    int expected;
    public void Sending(int id) {
        if(id%10==0)sent[id]=Stopwatch.GetTimestamp();
    }
    public async Task Listen(Func<Task<int>> read) {
        while(true){
            int value=await read();
            if(value==0)break;
            if(value<0){
                if(sent.TryRemove(-value,out long t))transport.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
                continue;
            }
            if(value is not (1 or 2))throw new InvalidDataException("颜色反馈无效");
            if(expected==value)total.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            expected=3-value;
            start=Stopwatch.GetTimestamp();
            show(expected);
        }
        void Print(string title,List<double> values) {
            var sorted=values.Skip(3).Order().ToArray();
            if(sorted.Length==0)throw new InvalidOperationException("未获得足够的采样");
            Console.WriteLine($"{title} n={sorted.Length} median={sorted[sorted.Length/2]:F1} P95={sorted[sorted.Length*95/100]:F1} ms");
        }
        Print("USB send-to-ack",transport);
        Print("WPF-to-PixelCopy-ack",total);
        var count=await read();var median=await read();var p95=await read();
        Console.WriteLine($"Android receive-to-render n={count} median={median/1000.0:F1} P95={p95/1000.0:F1} ms");
    }
}


