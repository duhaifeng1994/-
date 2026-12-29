param([switch]$Check)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework
[xml]$x=@"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Title="随心副屏 · USB" WindowStartupLocation="CenterScreen" Width="490" SizeToContent="Height" ResizeMode="NoResize" FontFamily="Microsoft YaHei UI" FontSize="14" Background="#F1F5FA" Foreground="#15263B">
 <StackPanel Margin="28,22,28,26">
  <TextBlock Text="选择投屏画质" FontWeight="Bold" FontSize="23"/>
  <TextBlock Text="连接并解锁平板。下方帧率为目标值。" Margin="0,6,0,18" Foreground="#52677D"/>
  <ListBox Name="Modes" BorderThickness="0" SelectedIndex="1" HorizontalContentAlignment="Stretch">
   <ListBox.ItemContainerStyle><Style TargetType="ListBoxItem"><Setter Property="Padding" Value="14,13"/></Style></ListBox.ItemContainerStyle>
   <ListBoxItem Tag="base">基础　　1920 × 1200　　30 fps　　日常阅读</ListBoxItem>
   <ListBoxItem Tag="fast">流畅　　1920 × 1200　　60 fps　　滚动浏览</ListBoxItem>
   <ListBoxItem Tag="hd">高清　　2560 × 1600　　30 fps　　代码与细字</ListBoxItem>
   <ListBoxItem Tag="hd60">高清＋　2560 × 1600　　60 fps　　高负载</ListBoxItem>
  </ListBox>
  <TextBlock Text="连接后，点平板顶部状态条即可断开。" Foreground="#52677D" Margin="0,18,0,14"/>
  <Button Name="Go" Background="#145DB7" BorderThickness="0" Foreground="White" Padding="0,12" FontWeight="Bold" IsDefault="True">启动 USB 副屏</Button>
 </StackPanel>
</Window>
"@
$window=[Windows.Markup.XamlReader]::Load([Xml.XmlNodeReader]::new($x))
$modes=$window.FindName('Modes')
$window.FindName('Go').Add_Click({$window.DialogResult=$true})
if($Check){
    if($modes.Items.Count -ne 4 -or $modes.SelectedItem.Tag -ne 'fast'){throw 'Invalid modes'}
    $modes.Items | ForEach-Object {$_.Tag}
    $window.Close()
    return
}
if($window.ShowDialog()){
    $choice=$modes.SelectedItem.Tag
    & "$PSScriptRoot\start-usb.ps1" -Profile $choice
}
