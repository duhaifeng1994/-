package cn.suixin.probe

import android.app.Activity
import android.os.*
import android.view.*
import android.widget.*
import android.graphics.Color
import android.media.*
import android.util.Log
import java.io.*
import java.security.*
import java.security.cert.*
import javax.net.ssl.*
import java.util.concurrent.atomic.AtomicInteger

class MainActivity : Activity(), SurfaceHolder.Callback {
    private lateinit var status: TextView
    @Volatile private var session: Thread? = null
    @Volatile private var connection: SSLSocket? = null
    private lateinit var screen:SurfaceView
    private var gestures:Gestures?=null
    private var playing=false
    private lateinit var welcome:LinearLayout
    private lateinit var subtitle:TextView
    private lateinit var action:Button
    private var pairing:android.app.AlertDialog?=null
    private var waiting=false
    private var paused=false
    private fun dp(n:Int)=(n*resources.displayMetrics.density).toInt()
    private fun home():LinearLayout{
        val panel=LinearLayout(this).apply{
            orientation=LinearLayout.VERTICAL
            gravity=Gravity.CENTER
            background=android.graphics.drawable.GradientDrawable(
                android.graphics.drawable.GradientDrawable.Orientation.TL_BR,
                intArrayOf(0xff101b42.toInt(),0xff233783.toInt(),0xff111b42.toInt()))
        }
        panel.addView(ImageView(this).apply{setImageResource(applicationInfo.icon)},dp(76),dp(76))
        panel.addView(TextView(this).apply{
            text="随心副屏";textSize=28f;setTextColor(Color.WHITE)
            setPadding(0,dp(15),0,dp(10))
        })
        subtitle=TextView(this).apply{
            gravity=Gravity.CENTER;textSize=16f;setTextColor(0xffd2e2ff.toInt())
            setPadding(dp(20),0,dp(20),dp(22))
        }
        panel.addView(subtitle)
        action=Button(this).apply{
            textSize=16f;setTextColor(0xff10254a.toInt())
            background=android.graphics.drawable.GradientDrawable().apply{
                cornerRadius=dp(15).toFloat();setColor(0xff78edda.toInt())
            }
            setOnClickListener{
                if(waiting){
                    paused=true
                    waiting=false
                    session?.interrupt()
                    connection?.close()
                    session=null
                    window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                    idle("已暂停无线连接")
                }else if(session==null){
                    paused=false
                    listen()
                }
            }
        }
        panel.addView(action,dp(228),dp(54))
        panel.addView(TextView(this).apply{
            text="USB 有线投屏可直接从电脑启动";textSize=13f
            setTextColor(0xffafc1e8.toInt());setPadding(0,dp(24),0,0)
        })
        return panel
    }
    private fun idle(message:String){
        welcome.visibility=View.VISIBLE
        status.visibility=View.GONE
        subtitle.text=message
        action.visibility=View.VISIBLE
        action.text="开启无线连接"
    }
    private fun listen(){
        if(!screen.holder.surface.isValid || session!=null || isFinishing || isDestroyed)return
        if(!File(filesDir,"wifi").exists()){
            idle("首次配对请用 USB 连接电脑，在电脑端选择「首次 / 重新配对」")
            action.visibility=View.GONE
            return
        }
        waiting=true
        idle("正在检查 Wi-Fi…")
        action.text="暂停无线连接"
        begin(screen.holder,listOf("wifi"))
    }
    private fun requestPair(){
        val pending=File(filesDir,"wifi.pending")
        val request=pending.readText().trim()
        val saved=File(filesDir,"wifi")
        idle("等待无线配对授权")
        action.visibility=View.GONE
        val dialog=android.app.AlertDialog.Builder(this,android.R.style.Theme_Material_Light_Dialog_Alert)
            .setTitle(if(saved.exists())"重新配对这台电脑？" else "允许这台电脑无线投屏？")
            .setMessage("请确认 USB 连接的是你信任的电脑。配对后，打开随心副屏即可接收这台电脑的无线投屏，无需再次确认。"+if(saved.exists())"确认将替换原来的配对。" else "")
            .setNegativeButton("取消",null)
            .setPositiveButton("确认"){_,_->
                if(pending.exists() && pending.readText().trim()==request && pending.renameTo(saved)){
                    File(filesDir,"wifi.accepted").writeText("ok")
                }
            }.create()
        pairing=dialog
        dialog.setOnDismissListener{
            pairing=null
            if(pending.exists() && pending.readText().trim()==request)pending.delete()
            if(!isFinishing && !isDestroyed && screen.holder.surface.isValid)listen()
        }
        dialog.show()
        action.postDelayed({if(pairing===dialog)dialog.dismiss()},30000)
    }
    private val hideStatus=Runnable {if(playing)status.visibility=View.GONE}
    private fun revealStatus(){
        status.visibility=View.VISIBLE
        status.removeCallbacks(hideStatus)
        if(playing)status.postDelayed(hideStatus,3000)
    }
    @Suppress("DEPRECATION")
    private fun immersive(){
        window.addFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN)
        if(Build.VERSION.SDK_INT>=30){
            window.setDecorFitsSystemWindows(false)
            window.insetsController?.apply {
                systemBarsBehavior=WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                hide(WindowInsets.Type.systemBars() or WindowInsets.Type.captionBar())
            }
        } else {
            window.decorView.systemUiVisibility=View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY or
                View.SYSTEM_UI_FLAG_FULLSCREEN or View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or
                View.SYSTEM_UI_FLAG_LAYOUT_STABLE or View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or
                View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
        }
    }
    override fun onWindowFocusChanged(hasFocus:Boolean){
        super.onWindowFocusChanged(hasFocus)
        if(hasFocus)immersive() else gestures?.cancel()
    }
    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        screen = SurfaceView(this)
        screen.setOnClickListener { if(playing)revealStatus() }
        screen.holder.addCallback(this)
        status = TextView(this).apply {
            text = "随心副屏   ·   请在电脑上启动 USB 测试"
            setTextColor(Color.WHITE)
            setBackgroundColor(0xCC13233A.toInt())
            setPadding(36,18,36,18)
        }
        val root=FrameLayout(this)
        root.addView(screen)
        welcome=home()
        root.addView(welcome,FrameLayout.LayoutParams(-1,-1))
        root.addView(status,FrameLayout.LayoutParams(-2,-2,Gravity.TOP or Gravity.CENTER_HORIZONTAL).apply{topMargin=64})
        setContentView(root)
        root.post {immersive()}
    }
    private fun report(msg:String) {
        Log.i("SuixinProbe",msg)
        val worker=Thread.currentThread()
        runOnUiThread {
            if(session!==worker)return@runOnUiThread
            status.text=msg
            if(waiting){subtitle.text=msg;status.visibility=View.GONE}
            else if(!playing)revealStatus()
        }
    }
    override fun surfaceCreated(h:SurfaceHolder) {
        val file=File(filesDir,"usb")
        if(!file.exists()){
            if(File(filesDir,"wifi.pending").exists())requestPair()
            else if(!paused)listen() else idle("已暂停无线连接")
            return
        }
        val key=file.readText().trim().split(" ")
        file.delete()
        if(key.size !in 2..3)return
        begin(h,key)
    }
    private fun begin(h:SurfaceHolder,key:List<String>){
        if(session!=null)return
        if(key.size>1){waiting=false;welcome.visibility=View.GONE;status.visibility=View.VISIBLE}
        status.setOnClickListener(null)
        if(!waiting)window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        val worker=Thread {
            try { play(h.surface,key) }
            catch(e:Exception){
                if(session===Thread.currentThread())report(when(e){
                    is SSLException -> "认证失败，请检查配对并重试"
                    is IOException -> "连接中断或超时，请重新连接"
                    else -> "播放中断，请重新连接 · "+e.javaClass.simpleName
                })
            }
            finally { val workerThread=Thread.currentThread()
                runOnUiThread{
                if(session!==workerThread)return@runOnUiThread
                session=null
                connection=null
                val retry=key.size==1
                waiting=false
                gestures?.cancel();gestures=null;screen.setOnTouchListener(null);playing=false;status.alpha=1f
                status.removeCallbacks(hideStatus)
                window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                idle(status.text.toString())
                if(retry && !paused)action.postDelayed({if(!paused && pairing==null)listen()},1500)} }
        }
        session=worker
        worker.start()
    }
    override fun surfaceChanged(h:SurfaceHolder,f:Int,w:Int,height:Int){ Log.i("SuixinProbe","视频区域 "+w+"×"+height) }
    override fun surfaceDestroyed(h:SurfaceHolder){
        gestures?.cancel()
        gestures=null
        screen.setOnTouchListener(null)
        pairing?.setOnDismissListener(null)
        pairing?.dismiss()
        pairing=null
        waiting=false
        playing=false
        session?.interrupt()
        session=null
        connection?.close()
    }
    private fun advertise(server:java.net.ServerSocket,local:java.net.InetAddress,key:ByteArray){
        Thread({
            try{
                java.net.DatagramSocket(38887).use { udp ->
                    udp.soTimeout=500
                    val mac=javax.crypto.Mac.getInstance("HmacSHA256")
                    mac.init(javax.crypto.spec.SecretKeySpec(key,"HmacSHA256"))
                    while(!server.isClosed){
                        val packet=java.net.DatagramPacket(ByteArray(65),65)
                        try{udp.receive(packet)}catch(_:java.net.SocketTimeoutException){continue}
                        if(packet.length!=64 || !packet.address.isSiteLocalAddress)continue
                        val nonce=packet.data.copyOf(32)
                        if(!MessageDigest.isEqual(mac.doFinal(byteArrayOf(3)+nonce),packet.data.copyOfRange(32,64)))continue
                        val reply=mac.doFinal(byteArrayOf(4)+nonce+local.address)
                        udp.send(java.net.DatagramPacket(reply,reply.size,packet.address,packet.port))
                    }
                }
            }catch(_:IOException){Log.i("SuixinProbe","自动发现不可用，可手动连接")}
        },"SuixinDiscovery").start()
    }
    private fun play(surface:Surface,key:List<String>){
        val wifi=key.size==1
        val mode=if(wifi)"Wi-Fi" else "USB"
        val secret=if(wifi){
            val f=File(filesDir,"wifi")
            if(!f.exists()){report("请先用 USB 在电脑上配对");return}
            android.util.Base64.decode(f.readText(),2).also{require(it.size==32)}
        }else null
        val trust=object:X509TrustManager {
            override fun getAcceptedIssuers()=emptyArray<X509Certificate>()
            override fun checkClientTrusted(c:Array<X509Certificate>,a:String){throw CertificateException()}
            override fun checkServerTrusted(c:Array<X509Certificate>,a:String){
                val digest=MessageDigest.getInstance("SHA-256").digest(c.first().encoded)
                if(!wifi && android.util.Base64.encodeToString(digest,2)!=key[0])throw CertificateException("证书不匹配")
                c.first().checkValidity()
            }
        }
        val tls=SSLContext.getInstance("TLS")
        tls.init(null,arrayOf<TrustManager>(trust),null)
        val socket=if(wifi){
            val local=java.net.NetworkInterface.getByName("wlan0")?.inetAddresses?.toList()?.firstOrNull{it.isSiteLocalAddress && it is java.net.Inet4Address}
                ?:run{report("请连接局域网 Wi-Fi");return}
            report("无线连接已就绪   ·   ${local.hostAddress}\n在已配对的电脑上点击「连接平板」")
            java.net.ServerSocket(38888,1,local).use { server ->
                advertise(server,local,secret!!)
                server.soTimeout=500
                var checkAt=SystemClock.elapsedRealtime()+5000
                var peer:java.net.Socket?=null
                while(peer==null && session===Thread.currentThread()){
                    if(SystemClock.elapsedRealtime()>checkAt){
                        if(java.net.NetworkInterface.getByInetAddress(local)==null)throw IOException()
                        checkAt=SystemClock.elapsedRealtime()+5000
                    }
                    try {peer=server.accept()}catch(_:java.net.SocketTimeoutException){}
                }
                val raw=peer?:throw IOException()
                if(session!==Thread.currentThread()){raw.close();return}
                try { tls.socketFactory.createSocket(raw,raw.inetAddress.hostAddress,38888,true) }
                catch(e:Exception){raw.close();throw e}
            }
        }else tls.socketFactory.createSocket("127.0.0.1",key.getOrNull(2)?.toInt() ?: 38888)
        (socket as SSLSocket).use { sock ->
            sock.useClientMode=true
            connection=sock
            sock.soTimeout=12000
            sock.tcpNoDelay=true
            sock.startHandshake()
            val out=DataOutputStream(sock.outputStream)
            if(secret!=null){
                val nonce=ByteArray(32).also{SecureRandom().nextBytes(it)}
                val cert=sock.session.peerCertificates.first().encoded
                fun proof(tag:Byte)=javax.crypto.Mac.getInstance("HmacSHA256").run{
                    init(javax.crypto.spec.SecretKeySpec(secret,"HmacSHA256"))
                    update(tag);update(cert);doFinal(nonce)
                }
                out.write(nonce)
                val remote=ByteArray(32)
                DataInputStream(sock.inputStream).readFully(remote)
                if(!MessageDigest.isEqual(remote,proof(1)))throw SSLException("配对失败")
                val worker=Thread.currentThread()
                if(session!==worker)return
                runOnUiThread{
                    if(session===worker){
                        waiting=false
                        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                        welcome.visibility=View.GONE
                        status.visibility=View.VISIBLE
                    }
                }
                out.write(proof(2))
                report("Wi-Fi 已认证 · 正在等待电脑启用副屏")
                sock.soTimeout=75000
            }else out.writeBytes(key[1]+"\n")
            val input=DataInputStream(BufferedInputStream(sock.inputStream))
            val w=input.readInt()
            sock.soTimeout=12000
            val h=input.readInt()
            require((w==1920 && h==1200)||(w==2560 && h==1600))
            val flags=input.readInt()
            require(flags in 0..127)
            val balanced=flags and 32 != 0
            val touch=flags and 8 != 0
            val measure=flags and 4 != 0
            val live=flags and 1 != 0
            val fps=if(flags and 2 != 0)60 else 30
            val stats=if(flags and 64!=0)FrameStats(fps,if(balanced)"balanced" else "immediate") else null
            var pacer:FramePacer?=null
            runOnUiThread{ status.setOnClickListener{finish()} }
            val format=MediaFormat.createVideoFormat("video/avc",w,h)
            format.setInteger(MediaFormat.KEY_FRAME_RATE,fps)
            val codec=MediaCodec.createDecoderByType("video/avc")
            val shown=AtomicInteger()
            val samples=AtomicInteger()
            val phases=AtomicInteger()
            var renderer: Thread?=null
            val name=codec.name
            val sampler=if(measure || touch) HandlerThread("SurfaceProbe").apply {start()} else null
            val response=sampler?.let {Handler(it.looper)} ?: Handler(mainLooper)
            var lastPhase=0
            val renderTimes=java.util.concurrent.ConcurrentHashMap<Long,Long>()
            val spans=java.util.concurrent.ConcurrentLinkedQueue<Long>()
            var accepting=true
            fun feedback(value:Int){
                synchronized(out){ if(accepting) out.writeInt(value) }
            }
            try {
                val caps=codec.codecInfo.getCapabilitiesForType("video/avc")
                if(Build.VERSION.SDK_INT>=30 && caps.isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency))
                    format.setInteger(MediaFormat.KEY_LOW_LATENCY,1)
                codec.configure(format,surface,null,0)
                codec.setOnFrameRenderedListener({_,pts,nanos->
                    stats?.rendered(pts,nanos)
                    if(measure)renderTimes.remove(pts)?.let {if(nanos>it)spans.add((nanos-it)/1000)}
                    val count=shown.incrementAndGet()
                    if((measure || count%20==0) && !live && surface.isValid){
                        val sample=android.graphics.Bitmap.createBitmap(24,16,android.graphics.Bitmap.Config.ARGB_8888)
                        PixelCopy.request(surface,sample,{result->
                            if(result==PixelCopy.SUCCESS){
                                val c=sample.getPixel(3,3)
                                val r=Color.red(c)
                                val b=Color.blue(c)
                                if(b>100 && r<60)phases.set(phases.get() or 1)
                                if(r>120 && b<90)phases.set(phases.get() or 2)
                                samples.incrementAndGet()
                                val phase=if(b>100 && r<60)1 else if(r>120 && b<90)2 else 0
                                if(measure && phase!=0 && phase!=lastPhase){
                                    lastPhase=phase
                                    try{feedback(phase)}catch(_:IOException){}
                                }
                            }
                            sample.recycle()
                        }, response)
                    }
                },Handler(mainLooper))
                codec.start()
                if(balanced)pacer=FramePacer(codec,fps,stats,{screen.display?.refreshRate?:60f},{runCatching{sock.close()}})
                report("$mode 已认证 · "+name+" · $w × $h · $fps fps")
                out.writeInt(1)
                val owner=Thread.currentThread()
                if(touch)runOnUiThread{
                    if(owner===session){
                        gestures=Gestures({revealStatus()}){code,pos->
                            response.post {
                                try{
                                    synchronized(out){
                                        if(accepting && owner===session){
                                            out.writeInt(code)
                                            out.writeInt(pos)
                                        }
                                    }
                                }catch(_:IOException){runCatching{sock.close()}}
                            }
                        }
                        screen.setOnTouchListener(gestures)
                        if(flags and 16 != 0)checkGestures(screen,gestures!!)
                    }
                }
                var frames=0
                val info=MediaCodec.BufferInfo()
                fun drain(wait:Long):Boolean {
                    val i=codec.dequeueOutputBuffer(info,wait)
                    if(i>=0){
                        if(info.size>0){
                            stats?.decoded(info.presentationTimeUs)
                            if(pacer!=null)pacer.offer(i,info.presentationTimeUs)
                            else{
                                stats?.submitted(info.presentationTimeUs,0)
                                codec.releaseOutputBuffer(i,true)
                            }
                        }else codec.releaseOutputBuffer(i,false)
                        if(info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM != 0)pacer?.finish()
                        return info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM != 0
                    }
                    return false
                }
                // Never wait for the next network packet to release decoded frames.
                val outputThread=Thread({
                    try {
                        while(!Thread.currentThread().isInterrupted && !drain(5000)) {}
                    } catch(e:Exception){
                        if(!Thread.currentThread().isInterrupted) runCatching {sock.close()}
                    }
                },"SuixinRender")
                renderer=outputThread
                outputThread.start()
                var bytes=ByteArray(256*1024)
                val start=SystemClock.elapsedRealtime()
                var lastTime=start
                var lastCount=0
                while(!Thread.currentThread().isInterrupted){
                    val size=input.readInt()
                    require(size in 0..8388608)
                    if(size>bytes.size)bytes=ByteArray(size)
                    input.readFully(bytes,0,size)
                    val pts=frames*1000000L/fps
                    if(size>0)stats?.receive(pts)
                    if(measure && size>0){
                        renderTimes[frames*1000000L/fps]=System.nanoTime()
                        if((frames+1)%10==0)feedback(-frames-1)
                    }
                    var i=codec.dequeueInputBuffer(0)
                    val deadline=SystemClock.elapsedRealtime()+3000
                    while(i<0){
                        check(outputThread.isAlive)
                        check(SystemClock.elapsedRealtime()<deadline)
                        i=codec.dequeueInputBuffer(4000)
                    }
                    codec.getInputBuffer(i)!!.apply {clear(); put(bytes,0,size)}
                    if(size>0)stats?.queued(pts)
                    codec.queueInputBuffer(i,0,size,pts,if(size==0) MediaCodec.BUFFER_FLAG_END_OF_STREAM else 0)
                    if(size==0){
                        outputThread.join(3000)
                        check(!outputThread.isAlive)
                        Thread.sleep(200)
                        break
                    }
                    frames++
                    stats?.flush()

                    if(live && frames%30==0) {
                        feedback(frames)
                        val now=SystemClock.elapsedRealtime()
                        if(frames==30 || now-lastTime>=2000){
                            val count=shown.get()
                            val rate=(count-lastCount)*1000.0/(now-lastTime).coerceAtLeast(1)
                            lastTime=now
                            lastCount=count
                            runOnUiThread{
                            val pacing=if(pacer?.active==true)"均衡" else "即时"
                            status.text=(if(touch)"触控 · 双指轻点显示菜单  ·  " else "$mode  ·  ") + w+"×"+h+"  ·  %.1f fps  ·  $pacing  ·  点此断开".format(rate)
                            if(!playing){playing=true;revealStatus()}
                            status.alpha=0.8f
                            status.textSize=11f
                            }
                        }
                    }
                    if(!live && frames%fps==0)report("USB · "+name+" · 已渲染 "+shown.get()+" 帧")
                }
                val elapsed=SystemClock.elapsedRealtime()-start
                val rendered=shown.get()
                if(measure){
                    synchronized(out){accepting=false;out.writeInt(0)}
                    val times=spans.toList().drop(15).sorted()
                    out.writeInt(times.size)
                    out.writeInt(times.getOrNull(times.size/2)?.toInt() ?: 0)
                    out.writeInt(times.getOrNull(times.size*95/100)?.toInt() ?: 0)
                }
                if(touch)synchronized(out){accepting=false;out.writeInt(0)}
                out.writeInt(rendered)
                out.writeInt(elapsed.toInt())
                out.writeInt(samples.get())
                out.writeInt(phases.get())
                report((if(live) "已断开 · " else "测试结束 · ")+name+" · 已渲染 "+rendered+" / "+frames+" 帧")
            } finally {
                renderer?.interrupt()
                try { renderer?.join(500) } catch(_:InterruptedException) {}
                try{pacer?.close()}catch(_:InterruptedException){}
                stats?.flush(true)
                synchronized(out){accepting=false}
                sampler?.quitSafely()
                codec.release()
            }
        }
    }
}
