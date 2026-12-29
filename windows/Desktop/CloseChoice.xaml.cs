using System;
using System.ComponentModel;
using System.IO;
using System.Windows;

namespace Suixin;

public partial class CloseChoice : Window {
    public CloseChoice(Panel owner){
        Owner=owner;
        InitializeComponent();
        Resources.MergedDictionaries.Add(owner.Resources);
    }
    void TrayClick(object sender,RoutedEventArgs args)=>DialogResult=true;
    void ExitClick(object sender,RoutedEventArgs args){
        ExitRequested=true;
        DialogResult=false;
    }
    public bool ExitRequested {get;private set;}
}

public partial class Panel {
    bool endingSession,rememberTray;
    string TrayPreference=>Path.Combine(Path.GetDirectoryName(preference)!,"close-to-tray.txt");

    void ExitFromTray(){
        closing=true;
        Close();
    }

    void OnPanelClosing(object? sender,CancelEventArgs e){
        if(smoke || endingSession)return;
        if(!closing){
            if(!rememberTray && !File.Exists(TrayPreference)){
                var choice=new CloseChoice(this);
                if(choice.ShowDialog()==true){
                    rememberTray=true;
                    try{
                        Directory.CreateDirectory(Path.GetDirectoryName(TrayPreference)!);
                        File.WriteAllText(TrayPreference,"1");
                    }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
                        MessageBox.Show(this,"无法保存关闭偏好，本次运行仍会最小化到托盘。","随心副屏");
                    }
                }else if(choice.ExitRequested)closing=true;
                else {e.Cancel=true;return;}
            }
            if(!closing){
                e.Cancel=true;
                Dispatcher.InvokeAsync(Hide);
                return;
            }
        }
        if(active){
            e.Cancel=true;
            Stop();
        }
    }
}
