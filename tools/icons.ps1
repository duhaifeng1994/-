$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
Set-Location (Split-Path $PSScriptRoot)
$res='android/app/src/main/res'
foreach($d in @('assets',"$res/drawable-nodpi","$res/mipmap-anydpi-v26","$res/mipmap-anydpi-v33")){
    New-Item -ItemType Directory -Force $d | Out-Null
}
function Render-Icon([int]$size,[string]$part){
    $v=[Windows.Media.DrawingVisual]::new()
    $c=$v.RenderOpen()
    $scale=$size/256.0
    $c.PushTransform([Windows.Media.ScaleTransform]::new($scale,$scale))
    function ColorBrush($hex){[Windows.Media.BrushConverter]::new().ConvertFromString($hex)}
    function Gradient($a,$b,$angle){[Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($a),[Windows.Media.ColorConverter]::ConvertFromString($b),$angle)}
    function Box($x,$y,$w,$h,$r,$fill){$c.DrawRoundedRectangle($fill,$null,[Windows.Rect]::new($x,$y,$w,$h),$r,$r)}
    function Shape($path,$fill){$c.DrawGeometry($fill,$null,[Windows.Media.Geometry]::Parse($path))}
    if($part -in 'tile','back'){
        $r=if($part -eq 'tile'){56}else{0}
        $bg=Gradient '#249BFF' '#3019A5' 53
        $bg.GradientStops.Add([Windows.Media.GradientStop]::new([Windows.Media.ColorConverter]::ConvertFromString('#2856F0'),0.47))
        Box 0 0 256 256 $r $bg
    }
    if($part -ne 'back'){
        if($part -ne 'tile'){$c.PushTransform([Windows.Media.ScaleTransform]::new(0.635,0.635,128,128))}
        $white=ColorBrush '#FFFFFF'
        $small=$size -le 32
        if($small){
            Shape 'M 100,174 L 55,174 Q 30,174 30,149 L 30,76 Q 30,51 55,51 L 163,51 Q 188,51 188,76 L 188,89 L 164,89 L 164,75 L 54,75 L 54,150 L 100,150 Z' $white
            Box 59 188 41 18 9 $white
            Box 116 104 110 102 19 (ColorBrush '#62FFE3')
            Box 140 124 62 59 4 (ColorBrush '#162474')
        }else{
            $frame='M 110,168 L 59,168 Q 35,168 35,144 L 35,76 Q 35,52 59,52 L 160,52 Q 184,52 184,76 L 184,80 Q 184,89 175,89 Q 166,89 166,80 L 166,77 Q 166,70 159,70 L 60,70 Q 53,70 53,77 L 53,143 Q 53,150 60,150 L 110,150 Z'
            Shape $frame $white
            Shape 'M 91,165 L 110,165 L 110,198 L 73,198 Q 65,198 65,190 Q 65,182 73,182 L 88,182 Z' $white
            if($part -eq 'mono'){
                Shape 'F0 M 144,101 H 201 Q 222,101 222,122 V 185 Q 222,206 201,206 H 144 Q 123,206 123,185 V 122 Q 123,101 144,101 Z M 141,119 H 204 V 185 H 141 Z' $white
            }else{
                Box 123 106 99 105 21 (ColorBrush '#38051265')
                Box 123 101 99 105 21 (Gradient '#C2FFF5' '#21EDC3' 68)
                Box 136 114 73 74 10 (Gradient '#1645C7' '#101962' 70)
                Shape 'M 136,167 C 162,169 171,128 209,130 L 209,178 Q 209,188 199,188 L 146,188 Q 136,188 136,178 Z' (Gradient '#44E5FF' '#1660EF' 62)
                Shape 'M 136,176 C 165,183 183,149 209,151 L 209,178 Q 209,188 199,188 L 146,188 Q 136,188 136,178 Z' (Gradient '#1158D9' '#182170' 74)
                Box 160 194 25 5 2.5 (ColorBrush '#104489')
            }
        }
        if($part -ne 'tile'){$c.Pop()}
    }
    $c.Pop();$c.Close()
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($v)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $buf=[IO.MemoryStream]::new()
    $encoder.Save($buf)
    return ,$buf.ToArray()
}
[IO.File]::WriteAllBytes("$pwd/assets/icon.png",(Render-Icon 512 tile))
foreach($part in 'back','front','mono'){
    [IO.File]::WriteAllBytes("$pwd/$res/drawable-nodpi/icon_$part.png",(Render-Icon 432 $part))
}
$sizes=16,20,24,32,40,48,64,96,128,256
$offset=6+16*$sizes.Count
$writer=[IO.BinaryWriter]::new([IO.File]::Create("$pwd/windows/Desktop/Suixin.ico"))
try{
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count)
    $images=@{}
    foreach($n in $sizes){
        $images[$n]=Render-Icon $n tile
        $writer.Write([byte]($n%256));$writer.Write([byte]($n%256));$writer.Write([uint16]0)
        $writer.Write([uint16]1);$writer.Write([uint16]32)
        $writer.Write([int]$images[$n].Length);$writer.Write([int]$offset)
        $offset+=$images[$n].Length
    }
    foreach($n in $sizes){$writer.Write([byte[]]$images[$n])}
}finally{$writer.Dispose()}
