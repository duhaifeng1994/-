using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Diagnostics;
namespace DisplayProbe;

public partial class MainWindow : Window
{
    CancellationTokenSource? active;
    bool closing;
    public MainWindow() {
        InitializeComponent();
        Closing+=(_,e)=>{if(active!=null){e.Cancel=true;closing=true;active.Cancel();}};
        Scan(this,new RoutedEventArgs());
    }
    void Log(string s) {
        History.AppendText($"{DateTime.Now:HH:mm:ss}   {s}\n");
        History.ScrollToEnd();
        Status.Text=s.Split('\n')[0];
    }
    void Scan(object sender,RoutedEventArgs e) {
        Screens.ItemsSource=null;
        try {
            var outputs=Displays.Scan();
            Screens.ItemsSource=outputs;
            Screens.SelectedIndex=0;
            foreach(var o in outputs) Log($"{o} · {o.GPU} · LUID {o.Luid:X} · 目标 {o.Target} · {(o.Adapter<0?"GDI":$"DXGI {o.Adapter}/{o.Index}")}");
            Log($"检测到 {outputs.Count} 个匹配的活动输出");
        } catch(Exception ex) { Log(ex.Message); }
        Start.IsEnabled=Screens.SelectedItem!=null;
    }
    async Task Run(Func<CancellationToken,Task> work) {
        if(active!=null)return;
        using var cts=active=new CancellationTokenSource();
        Refresh.IsEnabled=Start.IsEnabled=Test.IsEnabled=Screens.IsEnabled=false;
        Stop.IsEnabled=true;
        try {await work(cts.Token);}
        catch(Exception) when(cts.IsCancellationRequested) {Log("已停止");}
        catch(Exception ex){Log("失败 · "+ex.Message);}
        finally {
            ScreenImage.Source=null;
            active=null;
            Refresh.IsEnabled=Test.IsEnabled=Screens.IsEnabled=true;
            Start.IsEnabled=Screens.SelectedItem!=null;
            Stop.IsEnabled=false;
            if(closing) Close();
        }
    }
    async void PreviewClick(object sender,RoutedEventArgs e) {
        if(Screens.SelectedItem is not Output o)return;
        await Run(async token=>{
            if(!Displays.Scan().Contains(o)) throw new Exception("显示布局有变，请刷新设备");
            Log($"正在预览 {o} · 画面仅在内存中显示");
            var bitmap=new WriteableBitmap(Video.W,Video.H,96,96,PixelFormats.Bgra32,null);
            int count=0;
            var clock=Stopwatch.StartNew();
            await Video.Preview(o,data=>{
                bitmap.WritePixels(new Int32Rect(0,0,Video.W,Video.H),data,Video.W*4,0);
                ScreenImage.Source=bitmap;
                count++;
                if(clock.ElapsedMilliseconds>=1000){
                    Status.Text=$"{o}   ·   实时预览 {count/clock.Elapsed.TotalSeconds:F1} fps";
                    count=0;clock.Restart();
                }
                return Task.CompletedTask;
            },token);
        });
    }
    async void EncodeClick(object sender,RoutedEventArgs e) {
        await Run(async token=>{
            Hint.Text="正在测试 AMD H.264 编码和回放解码，请稍候…";
            try { Log(await Video.Encode(token,Log)); }
            finally { Hint.Text="选择显示器，点击「预览屏幕」查看实时画面"; }
        });
    }
    internal async Task CheckPreview(Action<string> log) {
        for(int i=0;i<Screens.Items.Count;i++) {
            Screens.SelectedIndex=i;
            PreviewClick(this,new RoutedEventArgs());
            for(int j=0;j<100 && ScreenImage.Source==null && active!=null;j++) await Task.Delay(100);
            bool rendered=ScreenImage.Source!=null;
            active?.Cancel();
            for(int j=0;j<50 && active!=null;j++) await Task.Delay(100);
            if(!rendered || active!=null || ScreenImage.Source!=null) throw new Exception("预览自测失败 "+Status.Text);
            log($"输出 {i} 已写入 WPF 位图，停止后已清空");
        }
    }
    void StopClick(object sender,RoutedEventArgs e)=>active?.Cancel();
    void Export(object sender,RoutedEventArgs e) {
        var dialog=new Microsoft.Win32.SaveFileDialog{FileName=$"随心副屏-{DateTime.Now:yyyyMMdd-HHmmss}.txt",Filter="文本报告|*.txt"};
        if(dialog.ShowDialog(this)==true)
            try {File.WriteAllText(dialog.FileName,$"随心副屏 V0.0 · {DateTime.Now} · {Environment.OSVersion}\n"+History.Text);}
            catch(Exception ex){MessageBox.Show(this,ex.Message,"导出失败");}
    }
}



