using System.Diagnostics;
using System.IO;

namespace DisplayProbe;

// Only one outstanding reply. Touch sessions consume their existing demultiplexed
// channel; in display-only sessions this is the only reader until EOS.
sealed class FrameAcks(Func<Task<int>> read, Action<int> confirmed, bool synchronous) {
    Task<double>? pending;
    int boundary;
    public bool MustDrain(int sent)=>pending!=null &&
        (synchronous || pending.IsCompleted || sent-boundary>=3);

    public void Begin(int sent){
        if(pending!=null || sent!=boundary+30)throw new InvalidOperationException("帧应答顺序错误");
        boundary=sent;
        pending=ReadOne(sent);
    }

    async Task<double> ReadOne(int expected){
        long start=Stopwatch.GetTimestamp();
        int actual=await read().ConfigureAwait(false);
        if(actual!=expected)throw new InvalidDataException($"平板应答异常，期望 {expected}，收到 {actual}");
        double elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        confirmed(expected);
        return elapsed;
    }

    public async Task Drain(FrameStats? stats){
        if(pending==null)return;
        long wait=Stopwatch.GetTimestamp();
        try{
            double ms=await pending.ConfigureAwait(false);
            stats?.Add("ackRtt",ms);
            stats?.Duration("ackWait",wait,Stopwatch.GetTimestamp());
        }finally{pending=null;}
    }

    internal static async Task Check(){
        var gate=new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        int confirmed=0;
        var flow=new FrameAcks(()=>gate.Task,n=>confirmed=n,false);
        flow.Begin(30);
        if(flow.MustDrain(30)||flow.MustDrain(32)||!flow.MustDrain(33))throw new Exception("window");
        var wait=flow.Drain(null);
        if(wait.IsCompleted||confirmed!=0)throw new Exception("early ack");
        gate.SetResult(30);
        await wait;
        if(confirmed!=30 || flow.MustDrain(33))throw new Exception("ack");
        flow.Begin(60);
        try{await flow.Drain(null);throw new Exception("stale ack");}catch(InvalidDataException){}
        if(confirmed!=30)throw new Exception("invalid heartbeat");
        using var timeout=new CancellationTokenSource();
        var blocked=new FrameAcks(async ()=>{await Task.Delay(-1,timeout.Token);return 30;},_=>throw new Exception("timeout"),true);
        blocked.Begin(30);
        if(!blocked.MustDrain(30))throw new Exception("sync");
        timeout.Cancel();
        try{await blocked.Drain(null);throw new Exception("lost cancellation");}catch(OperationCanceledException){}
        var closed=new FrameAcks(()=>Task.FromException<int>(new EndOfStreamException()),_=>throw new Exception("EOF"),false);
        closed.Begin(30);
        try{await closed.Drain(null);throw new Exception("lost EOF");}catch(EndOfStreamException){}
        Console.WriteLine("PASS: window, heartbeat, stale reply, sync, cancellation, EOF");
    }
}
