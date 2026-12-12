$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$font=[Drawing.Font]::new('Microsoft YaHei',17,[Drawing.FontStyle]::Bold)
$caption=[Drawing.Font]::new('Microsoft YaHei',13)
function Export-BankPair([string]$Name, [string]$Before, [string]$After, [string]$View) {
    $out=[Drawing.Bitmap]::new(1924,596)
    $g=[Drawing.Graphics]::FromImage($out)
    try {
        $g.Clear([Drawing.Color]::FromArgb(19,28,43))
        $g.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.DrawString("改前",$font,[Drawing.Brushes]::White,20,11)
        $g.DrawString("改后",$font,[Drawing.Brushes]::White,984,11)
        $g.DrawString($View+"   /   固定风相位、光照与曝光",$caption,[Drawing.Brushes]::LightSteelBlue,1480,15)
        $x=0
        foreach ($file in @($Before,$After)) {
            $img=[Drawing.Image]::FromFile((Join-Path $PSScriptRoot ($file+'.png')))
            try {$g.DrawImage($img,[Drawing.Rectangle]::new($x,56,960,540))}
            finally {$img.Dispose()}
            $x+=964
        }
        $out.Save((Join-Path $PSScriptRoot ($Name+'.png')),[Drawing.Imaging.ImageFormat]::Png)
    } finally {$g.Dispose();$out.Dispose()}
}
try {
    Export-BankPair 'sunset' '01-sunset-before' '02-sunset-after' '观景台 · 日落'
    Export-BankPair 'overlook' '03-overlook-before' '04-overlook-after' '高机位 · 日落'
    Export-BankPair 'day' '05-day-before' '06-day-after' '观景台 · 日落前'
} finally {$font.Dispose();$caption.Dispose()}
