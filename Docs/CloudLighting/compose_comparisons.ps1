param([string]$RootPath = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$titleFont = [Drawing.Font]::new('Microsoft YaHei',27)
$smallFont = [Drawing.Font]::new('Microsoft YaHei',18)
$white = [Drawing.Brushes]::White

function Write-Pair([string]$Subfolder,[string]$Stage,[string]$Filename,[string]$Label) {
    $before=[Drawing.Image]::FromFile((Join-Path $RootPath "Baseline/$Subfolder$Stage.png"))
    $after=[Drawing.Image]::FromFile((Join-Path $RootPath "Multiple/$Subfolder$Stage.png"))
    $bitmap=[Drawing.Bitmap]::new(2560,816)
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([Drawing.Color]::FromArgb(22,28,39))
        $graphics.DrawString('改前：双瓣 HG + 启发式补光',$titleFont,$white,24,10)
        $graphics.DrawString('改后：HG–Draine + 分阶多重散射近似',$titleFont,$white,1304,10)
        $graphics.DrawImageUnscaled($before,0,64)
        $graphics.DrawImageUnscaled($after,1280,64)
        $graphics.DrawString("$Label | 同一镜头、云形、日照；全部统一 ACES / 0 EV、192 / 8 / 3；Unity 实拍。",$smallFont,$white,24,784)
        $bitmap.Save((Join-Path $RootPath $Filename),[Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose();$bitmap.Dispose();$before.Dispose();$after.Dispose() }
}

try {
    Write-Pair '' '01-before' '01-before-sunset-comparison.png' '日落前'
    Write-Pair '' '02-sunset' '02-sunset-comparison.png' '日落时'
    Write-Pair '' '03-after' '03-after-sunset-comparison.png' '日落后'
    Write-Pair 'Angles/' '01-before' '04-front-comparison.png' '正光：太阳位于相机后方'
    Write-Pair 'Angles/' '02-sunset' '05-side-comparison.png' '侧光'
    Write-Pair 'Angles/' '03-after' '06-back-comparison.png' '背光：朝向太阳'

    $modes=@('Baseline','PhaseOnly','Multiple')
    $labels=@('双瓣 HG 基线','仅换 HG–Draine','HG–Draine + 多重散射近似')
    $bitmap=[Drawing.Bitmap]::new(2880,640)
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([Drawing.Color]::FromArgb(22,28,39))
        for($i=0;$i -lt 3;$i++) {
            $source=[Drawing.Image]::FromFile((Join-Path $RootPath ($modes[$i]+'/02-sunset.png')))
            try {
                $graphics.DrawString($labels[$i],$titleFont,$white,24+$i*960,10)
                $graphics.DrawImage($source,[Drawing.Rectangle]::new($i*960,64,960,540))
            } finally {$source.Dispose()}
        }
        $graphics.DrawString('逐项对照：相机、云形、太阳相同；全部统一 ACES / 0 EV、192 / 8 / 3 采样预算。',$smallFont,$white,24,606)
        $bitmap.Save((Join-Path $RootPath '07-ablation.png'),[Drawing.Imaging.ImageFormat]::Png)
    } finally {$graphics.Dispose();$bitmap.Dispose()}
} finally {$titleFont.Dispose();$smallFont.Dispose()}
