$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$font=[Drawing.Font]::new('Microsoft YaHei',23)
$small=[Drawing.Font]::new('Microsoft YaHei',15)
function Export-CloudComparison([string]$Name,[string[]]$Paths,[string[]]$Labels,[string]$Note) {
    $width=960
    $bitmap=[Drawing.Bitmap]::new(($width*$Paths.Count),640)
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([Drawing.Color]::FromArgb(17,29,45))
        $graphics.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        for($i=0;$i -lt $Paths.Count;$i++) {
            $frame=[Drawing.Image]::FromFile((Join-Path $PSScriptRoot ($Paths[$i]+'.png')))
            try {
                $graphics.DrawString($Labels[$i],$font,[Drawing.Brushes]::White,($i*$width+22),9)
                $graphics.DrawImage($frame,[Drawing.Rectangle]::new(($i*$width),56,$width,540))
            } finally {$frame.Dispose()}
        }
        $graphics.DrawString($Note,$small,[Drawing.Brushes]::LightSteelBlue,22,603)
        $bitmap.Save((Join-Path $PSScriptRoot ($Name+'.png')),[Drawing.Imaging.ImageFormat]::Png)
    } finally {$bitmap.Dispose();$graphics.Dispose()}
}
try {
    Export-CloudComparison 'comparison' @('01-previous','16-final') @('改前    连续云海与分阶散射','改后    云顶细节、三维光场与天空散射') 'Unity 实拍   /   同一相机、太阳高度 4°、固定风相位、ACES 0 EV'
    Export-CloudComparison 'scattering' @('05-single','06-powder','07-transport') @('单次散射','Beer–Powder','三维多重散射预计算') '仅切换云内光照算法   /   云形、天空、太阳方向与曝光固定'
    Export-CloudComparison 'stages' @('09-day','16-final','10-dusk') @('日落前    20°','日落时    4°','日落后    −6°') '新版三时段   /   同机位，日落后直射太阳光为零'
    Export-CloudComparison 'phase' @('03-double-hg','04-mie') @('双瓣 HG','HG–Draine    10 微米') '只替换相位函数   /   两组均保留旧版经验补光'
    Export-CloudComparison 'side' @('20-side-single','21-side-powder','22-side-transport') @('单次散射','Beer–Powder','三维多重散射预计算') '侧光实验   /   方位角 −75°，固定相机、云形、天空和曝光'
    Export-CloudComparison 'overlook' @('23-overlook-before','24-overlook') @('改前    高机位','改后    高机位') '补充观察角度   /   同一机位 (0, 55, 12)，俯角 10°，固定风相位与太阳方向'
} finally {$font.Dispose();$small.Dispose()}
