package cn.suixin.probe

import android.os.SystemClock
import android.view.*

/** Local events sent only to the app's own gesture recognizer in diagnostic mode. */
fun checkGestures(view:View, gestures:Gestures){
    fun event(action:Int,x:Float,y:Float,two:Boolean=false){
        val time=SystemClock.uptimeMillis()
        val ids=Array(2){i->MotionEvent.PointerProperties().apply{id=i;toolType=MotionEvent.TOOL_TYPE_FINGER}}
        val points=Array(2){i->MotionEvent.PointerCoords().apply{this.x=x+i*100;this.y=y}}
        val e=MotionEvent.obtain(time,time,action,if(two)2 else 1,ids,points,0,0,1f,1f,0,0,InputDevice.SOURCE_TOUCHSCREEN,0)
        try{gestures.onTouch(view,e)}finally{e.recycle()}
    }
    event(0,0f,0f);event(1,0f,0f)
    event(0,500f,500f)
    view.postDelayed({
        event(1,500f,500f)
        event(0,250f,250f);event(2,800f,800f);event(1,view.width-1f,view.height-1f)
        event(0,500f,500f);event(261,500f,500f,true)
        event(2,500f,800f,true);event(2,500f,500f,true)
        event(262,500f,500f,true);event(1,500f,500f)
        event(0,500f,500f);event(2,900f,800f);event(3,900f,800f)
    },ViewConfiguration.getLongPressTimeout()+150L)
}
