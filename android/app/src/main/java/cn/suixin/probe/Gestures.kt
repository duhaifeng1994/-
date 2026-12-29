package cn.suixin.probe

import android.view.*
import kotlin.math.*

class Gestures(val menu:()->Unit,val send:(Int,Int)->Unit):View.OnTouchListener {
    private var state=0 // 1 pending, 2 dragging, 3 scrolling, 4 consumed
    private var x=0f
    private var y=0f
    private var origin=0
    private var anchor=0f
    private var scrolled=false
    private var view:View?=null
    private val hold=Runnable {
        if(state==1){state=4;send(-2,origin)}
    }
    fun cancel(){
        view?.removeCallbacks(hold)
        if(state==2)send(-7,0)
        state=0
    }
    override fun onTouch(v:View,e:MotionEvent):Boolean{
        fun axis(p:Float,n:Int)=(p*65535f/(n-1).coerceAtLeast(1)).roundToInt().coerceIn(0,65535)
        val point=(axis(e.x,v.width) shl 16) or axis(e.y,v.height)
        fun mid()=(e.getY(0)+e.getY(1))/2
        when(e.actionMasked){
            MotionEvent.ACTION_DOWN->{
                cancel(); view=v;state=1;x=e.x;y=e.y;origin=point
                v.postDelayed(hold,ViewConfiguration.getLongPressTimeout().toLong())
            }
            MotionEvent.ACTION_POINTER_DOWN->{
                cancel()
                if(e.pointerCount==2){state=3;anchor=mid();scrolled=false}
                else state=4
            }
            MotionEvent.ACTION_MOVE->{
                val slop=ViewConfiguration.get(v.context).scaledTouchSlop
                if(state==1 && hypot(e.x-x,e.y-y)>slop){
                    v.removeCallbacks(hold);state=2;send(-3,origin)
                }
                if(state==2)send(-4,point)
                if(state==3 && e.pointerCount==2){
                    val step=32*v.resources.displayMetrics.density
                    val delta=mid()-anchor
                    if(abs(delta)>slop)scrolled=true
                    if(abs(delta)>=step){
                        send(if(delta>0)-6 else -8,origin)
                        anchor=mid()
                    }
                }
            }
            MotionEvent.ACTION_POINTER_UP->{
                if(state==3 && !scrolled)menu()
                cancel();state=4
            }
            MotionEvent.ACTION_UP->{
                v.removeCallbacks(hold)
                if(state==1)send(-1,point)
                if(state==2)send(-5,point)
                state=0
            }
            MotionEvent.ACTION_CANCEL->cancel()
        }
        return true
    }
}
