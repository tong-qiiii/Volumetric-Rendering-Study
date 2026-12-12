$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$font=[Drawing.Font]::new('Microsoft YaHei',17,[Drawing.FontStyle]::Bold)
$caption=[Drawing.Font]::new('Microsoft YaHei',13)
function Export-DetailPair([string]$Name, [string]$Before, [string]$After, [string]$View,
    [string]$Left='改前', [string]$Right='改后', [switch]$Zoom) {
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
                    $g.DrawImage($img,$rect,820,300,320,180,[Drawing.GraphicsUnit]::Pixel)
                } else {$g.DrawImage($img,$rect)}
            } finally {$img.Dispose()}
            $x+=964
        }
        $out.Save((Join-Path $PSScriptRoot ($Name+'.png')),[Drawing.Imaging.ImageFormat]::Png)
    } finally {$g.Dispose();$out.Dispose()}
}
try {
    Export-DetailPair 'sunset' '01-before' '04-final' '日落 · 观景台    /    相同光照与曝光'
    Export-DetailPair 'overlook' '10-overlook-before' '11-overlook-after' '日落 · 高机位    /    相同光照与曝光'
    Export-DetailPair 'day' '12-day-before' '13-day-after' '日落前 · 观景台    /    相同光照与曝光'
    Export-DetailPair 'sampling' '03-shape-only' '04-final' '同一云形 · 右侧云层局部放大 3 倍' '原采样    192 段' '分段积分    384 段' -Zoom
} finally {$font.Dispose();$caption.Dispose()}
