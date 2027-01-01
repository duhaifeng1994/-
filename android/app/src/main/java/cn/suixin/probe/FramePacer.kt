package cn.suixin.probe

import android.media.MediaCodec
import android.os.Handler
import android.os.HandlerThread
import android.util.Log
import android.view.Choreographer

// Only decoded outputs enter this queue. The monitor serializes release, EOS and shutdown.
internal class FramePacer(private val codec:MediaCodec,fps:Int,private val stats:FrameStats?,
    private val refresh:()->Float,private val fatal:()->Unit):Choreographer.FrameCallback,AutoCloseable {
    private val step=1000000000L/fps
    // Avoid waiting a full display refresh for a frame which is already due.
    private val lead=minOf(step/2,6000000L)
    private val thread=HandlerThread("SuixinVSync").apply{start()}
    private val handler=Handler(thread.looper)
    private var index=-1
    private var pts=0L
    private var due=0L
    private var tick=System.nanoTime()
    private var refreshNs=0L
    private var stopped=false
    @Volatile private var fallback=false
    val active get()=!fallback
    private var vsync:Choreographer?=null
    init{
        handler.post{
            synchronized(this){
                if(!stopped)try{
                    vsync=Choreographer.getInstance().also{it.postFrameCallback(this)}
                }catch(_:RuntimeException){fallback=true}
            }
        }
    }
    private fun release(show:Boolean,time:Long){
        if(index<0)return
        val i=index
        index=-1
        if(show){
            stats?.submitted(pts,1)
            codec.releaseOutputBuffer(i,time)
        }else{
            stats?.discard(pts)
            codec.releaseOutputBuffer(i,false)
        }
    }
    @Synchronized override fun doFrame(frameTimeNanos:Long){
        if(stopped || fallback)return
        try{
            val interval=(1e9/refresh().coerceIn(24f,240f)).toLong()
            if(kotlin.math.abs(refreshNs-interval)>500000L)due=0L
            refreshNs=interval
            tick=frameTimeNanos
            // Accumulate in nanoseconds rather than rounding a non-integer refresh ratio.
            if(index>=0 && tick+interval/2>=due){
                release(true,tick)
                due=if(due==0L || tick-due>step/2)tick+step else due+step
            }
            vsync?.postFrameCallback(this)
        }catch(_:RuntimeException){
            fallback=true
            try{release(true,System.nanoTime())}catch(_:RuntimeException){fatal()}
        }
    }
    @Synchronized fun offer(i:Int,id:Long){
        val now=System.nanoTime()
        if(now-tick>100000000L && !fallback){
            fallback=true
            Log.w("SuixinPerf","VSync timeout, immediate mode")
        }
        if(stopped || fallback){
            release(false,0)
            stats?.submitted(id,0)
            codec.releaseOutputBuffer(i,!stopped)
            return
        }
        if(index>=0){
            // A late callback must not leave two codec buffers queued.
            // Early arrivals must not evict an on-time frame. Hand it to Surface
            // with a bounded timestamp, then keep only the newest codec index.
            if(now-due>=step){
                release(false,0)
                due=0L
            }else{
                val target=due.coerceIn(now,now+lead)
                release(true,target)
                due=minOf(due+step,now+lead)
            }
        }
        if(due==0L || now-due>step*2){
            stats?.submitted(id,0)
            codec.releaseOutputBuffer(i,true)
            due=now+step+lead/2
        }else if(due<=now+lead){
            stats?.submitted(id,0)
            codec.releaseOutputBuffer(i,maxOf(now,due))
            due=if(now-due>step/2)now+step else due+step
        }else{
            index=i
            pts=id
        }
    }
    @Synchronized fun finish(){release(true,System.nanoTime())}
    override fun close(){
        synchronized(this){
            stopped=true
            try{release(false,0)}finally{
                handler.post{vsync?.removeFrameCallback(this)}
                thread.quitSafely()
            }
        }
        thread.join(500)
    }
}
