package cn.suixin.probe

import android.util.Log
import java.util.Locale

internal class FrameStats(private val fps:Int,private val mode:String){
    private val samples=linkedMapOf<String,MutableList<Long>>()
    private var start=System.nanoTime()
    private var lastIn=0L
    private var lastOut=0L
    private var lastDisplay=0L
    private var lastSubmit=0L
    private var peak=0
    private var dropped=0
    private var late=0
    private var longFrames=0
    private var even=0
    private val period=1000000000L/fps
    private class Stamp(val arrival:Long,var queued:Long=0,var decoded:Long=0,var submit:Long=0)
    private val stamps=linkedMapOf<Long,Stamp>()
    private fun add(name:String,ns:Long){
        if(ns<0)return
        val s=samples.getOrPut(name){ArrayList(320)}
        if(s.size<512)s.add(ns)
    }
    @Synchronized fun receive(id:Long){
        val now=System.nanoTime()
        if(lastIn!=0L)add("rx",now-lastIn)
        lastIn=now
        if(stamps.size>=128)stamps.remove(stamps.keys.first())
        stamps[id]=Stamp(now)
    }
    @Synchronized fun queued(id:Long){
        val s=stamps[id]?:return
        s.queued=System.nanoTime()
        add("input",s.queued-s.arrival)
    }
    @Synchronized fun decoded(id:Long){
        val s=stamps[id]?:return
        s.decoded=System.nanoTime()
        if(lastOut!=0L)add("outGap",s.decoded-lastOut)
        lastOut=s.decoded
        add("decode",s.decoded-s.queued)
    }
    @Synchronized fun submitted(id:Long,depth:Int){
        val s=stamps[id]?:return
        s.submit=System.nanoTime()
        peak=maxOf(peak,depth)
        if(lastSubmit!=0L)add("submitGap",s.submit-lastSubmit)
        lastSubmit=s.submit
        add("hold",s.submit-s.decoded)
    }
    @Synchronized fun discard(id:Long){stamps.remove(id);dropped++}
    @Synchronized fun rendered(id:Long,ns:Long){
        if(ns<=lastDisplay || ns==Long.MAX_VALUE)return
        if(lastDisplay!=0L){
            val diff=ns-lastDisplay
            add("renderGap",diff)
            if(kotlin.math.abs(diff-period)<=2000000L)even++
            if(diff>=32000000L)longFrames++
            if(diff>50000000L)late++
        }
        lastDisplay=ns
        val s=stamps.remove(id)?:return
        add("rxToRender",ns-s.arrival)
        if(s.submit!=0L)add("surface",ns-s.submit)
    }
    @Synchronized fun flush(force:Boolean=false){
        val now=System.nanoTime()
        if(!force && now-start<5000000000L)return
        if(samples.values.none{it.isNotEmpty()})return
        val line=StringBuilder("$mode @$fps peak=$peak drop=$dropped even=$even ge32=$longFrames gt50=$late n/p50/p95/p99(ms)")
        for((name,s) in samples){
            if(s.isEmpty())continue
            s.sort()
            fun p(q:Int)=s[(s.size*q+99)/100-1]/1e6
            line.append(String.format(Locale.US," %s=%d/%.2f/%.2f/%.2f",name,s.size,p(50),p(95),p(99)))
            s.clear()
        }
        peak=0;dropped=0;even=0;longFrames=0;late=0;start=now
        Log.i("SuixinPerf",line.toString())
    }
}
