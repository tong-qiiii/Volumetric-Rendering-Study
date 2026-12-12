$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$font=[Drawing.Font]::new('Microsoft YaHei',17,[Drawing.FontStyle]::Bold)
$caption=[Drawing.Font]::new('Microsoft YaHei',13)
function Export-RidgePair([string]$Name, [string]$Before, [string]$After, [string]$View,
    [string]$Left='改前   /   关闭山体投影', [string]$Right='改后   /   开启山体投影', [switch]$Zoom) {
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
                    $g.DrawImage($img,$rect,430,262,320,180,[Drawing.GraphicsUnit]::Pixel)
                } else {$g.DrawImage($img,$rect)}
            } finally {$img.Dispose()}
            $x+=964
        }
        $out.Save((Join-Path $PSScriptRoot ($Name+'.png')),[Drawing.Imaging.ImageFormat]::Png)
    } finally {$g.Dispose();$out.Dispose()}
}
try {
    Export-RidgePair 'sunset' '01-before' '02-after' '观景台   /   相机、云形、光照和曝光固定'
    Export-RidgePair 'overlook' '05-overlook-off' '06-overlook-on' '俯瞰云海   /   同一机位'
    Export-RidgePair 'near' '07-near-off' '08-near-on' '近山侧面   /   同一机位'
    Export-RidgePair 'peak' '09-peak-off' '10-peak-on' '远山上方   /   同一机位'
    Export-RidgePair 'detail' '01-before' '02-after' '观景台   /   局部放大 3 倍' -Zoom
} finally {$font.Dispose();$caption.Dispose()}
