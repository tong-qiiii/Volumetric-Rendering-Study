param([string]$RootPath = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$titleFont = [Drawing.Font]::new('Microsoft YaHei',27)
$smallFont = [Drawing.Font]::new('Microsoft YaHei',18)
$white = [Drawing.Brushes]::White

function Write-Pair([string]$Subfolder,[string]$Stage,[string]$Filename,[string]$Label) {
    $before=[Drawing.Image]::FromFile((Join-Path $RootPath "Before/$Subfolder$Stage.png"))
    $after=[Drawing.Image]::FromFile((Join-Path $RootPath "After/$Subfolder$Stage.png"))
    $bitmap=[Drawing.Bitmap]::new(2560,816)
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([Drawing.Color]::FromArgb(22,28,39))
        $graphics.DrawString('改前：云不遮挡照向山体的阳光',$titleFont,$white,24,10)
        $graphics.DrawString('改后：按云的实际厚度削弱直射光',$titleFont,$white,1304,10)
        $graphics.DrawImageUnscaled($before,0,64)
        $graphics.DrawImageUnscaled($after,1280,64)
        $graphics.DrawString("$Label | 同一镜头、云形、日照；全部统一 ACES / 0 EV、192 / 8 / 3；Unity 实拍。",$smallFont,$white,24,784)
        $bitmap.Save((Join-Path $RootPath $Filename),[Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose();$bitmap.Dispose();$before.Dispose();$after.Dispose() }
}

try {
    Write-Pair '' '01-before' '01-before-sunset-comparison.png' '日落前'
    Write-Pair '' '02-sunset' '02-sunset-comparison.png' '日落时'
    Write-Pair '' '03-after' '03-after-sunset-comparison.png' '日落后（直射为零，应无变化）'
    Write-Pair 'Receiver/' '01-before' '04-receiver-comparison.png' '同镜头正光诊断；太阳方位与默认日落不同'
    Write-Pair 'Receiver/' '05-cloud-off' '05-surface-isolation.png' '隐藏可见云，保留投影：单独检查表面受光'
    $bitmap=[Drawing.Bitmap]::new(2880,650)
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([Drawing.Color]::FromArgb(22,28,39))
        $modes=@('VisibilityBefore','VisibilityAfter','VisibilityMoved')
        $labels=@('关闭云影：阳光可直接到达','按云的厚度计算遮光','相同风场位移后：云影同步移动')
        for($i=0;$i -lt 3;$i++) {
            $source=[Drawing.Image]::FromFile((Join-Path $RootPath ($modes[$i]+'/02-sunset.png')))
            try {
                $graphics.DrawString($labels[$i],$titleFont,$white,24+$i*960,10)
                $graphics.DrawImage($source,[Drawing.Rectangle]::new($i*960,64,960,540))
            } finally {$source.Dispose()}
        }
        $graphics.DrawString('诊断图：亮处透光，暗处被云遮光；隐藏可见云并关闭大气透视。非最终场景配色。',$smallFont,$white,24,612)
        $bitmap.Save((Join-Path $RootPath '06-shadow-visibility-and-motion.png'),[Drawing.Imaging.ImageFormat]::Png)
    } finally {$graphics.Dispose();$bitmap.Dispose()}
} finally {$titleFont.Dispose();$smallFont.Dispose()}
