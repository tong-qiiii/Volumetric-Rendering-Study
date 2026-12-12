$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$font=[Drawing.Font]::new('Microsoft YaHei',17,[Drawing.FontStyle]::Bold)
$caption=[Drawing.Font]::new('Microsoft YaHei',13)
function Export-DetailPair([string]$Name, [string]$Before, [string]$After, [string]$View,
    [string]$Left='关闭丁达尔效应', [string]$Right='开启丁达尔效应', [switch]$Zoom) {
    $out=[Drawing.Bitmap]::new(1924,596)
    $g=[Drawing.Graphics]::FromImage($out)
    try {
        $g.Clear([Drawing.Color]::FromArgb(19,28,43))
        $g.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.DrawString($Left,$font,[Drawing.Brushes]::White,20,11)
        $g.DrawString($Right,$font,[Drawing.Brushes]::White,984,11)
        $g.DrawString($View,$caption,[Drawing.Brushes]::LightSteelBlue,1440,15)
        $x=0
        foreach ($file in @($Before,$After)) {
            $img=[Drawing.Image]::FromFile((Join-Path $PSScriptRoot ($file+'.png')))
            try {
                $rect=[Drawing.Rectangle]::new($x,56,960,540)
                if($Zoom) {
                    $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
                    $g.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::Half
                    $g.DrawImage($img,$rect,640,240,320,180,[Drawing.GraphicsUnit]::Pixel)
                } else {$g.DrawImage($img,$rect)}
            } finally {$img.Dispose()}
            $x+=964
        }
        $out.Save((Join-Path $PSScriptRoot ($Name+'.png')),[Drawing.Imaging.ImageFormat]::Png)
    } finally {$g.Dispose();$out.Dispose()}
}
try {
    Export-DetailPair 'sunset' '03-before' '04-after' '观景台   /   固定云形、太阳和曝光'
    Export-DetailPair 'lower' '01-lower-off' '02-lower-on' '低机位   /   固定云形、太阳和曝光'
    Export-DetailPair 'towards-sun' '07-sun-off' '08-sun-on' '朝向夕阳   /   固定云形、太阳和曝光'
    Export-DetailPair 'detail' '03-before' '04-after' '观景台   /   太阳下方局部放大 3 倍' -Zoom
} finally {$font.Dispose();$caption.Dispose()}
