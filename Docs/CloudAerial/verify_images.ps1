param([string]$RootPath=$PSScriptRoot)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing.Common,System.Drawing.Primitives,System.Private.Windows.GdiPlus,System.Private.Windows.Core -TypeDefinition @'
using System;
using System.Drawing;
public static class AerialPixels {
 static int Difference(Color a,Color b) {return Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);}
 public static int Changed(string a,string b,int x,int y,int w,int h) {
  using(var aa=new Bitmap(a))using(var bb=new Bitmap(b)){
   int n=0;for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++)if(Difference(aa.GetPixel(i,j),bb.GetPixel(i,j))>6)n++;
   return n;
  }
 }
 public static double[] CloudBand(string baseline,string cloudOnly,string off,int top,int bottom) {
  using(var a=new Bitmap(baseline))using(var b=new Bitmap(cloudOnly))using(var c=new Bitmap(off)){
   double count=0,delta=0,gradA=0,gradB=0,pairs=0;
   for(int y=top;y<bottom;y++)for(int x=1;x<1279;x++){
    Color p=a.GetPixel(x,y),q=b.GetPixel(x,y);
    if(Difference(p,c.GetPixel(x,y))<=6)continue;
    count++;delta+=Difference(p,q)/765.0;
    if(Difference(a.GetPixel(x+1,y),c.GetPixel(x+1,y))<=6)continue;
    gradA+=Difference(p,a.GetPixel(x+1,y))/765.0;
    gradB+=Difference(q,b.GetPixel(x+1,y))/765.0;pairs++;
   }
   return new double[]{count,delta/Math.Max(count,1),gradA/Math.Max(pairs,1),gradB/Math.Max(pairs,1)};
  }
 }
}
'@
$before=Join-Path $RootPath 'Before/02-sunset.png'
$cloud=Join-Path $RootPath 'CloudOnly/02-sunset.png'
$after=Join-Path $RootPath 'After/02-sunset.png'
$beforeOff=Join-Path $RootPath 'Before/05-cloud-off.png'
$afterOff=Join-Path $RootPath 'After/05-cloud-off.png'
$far=[AerialPixels]::CloudBand($before,$cloud,$beforeOff,285,335)
$near=[AerialPixels]::CloudBand($before,$cloud,$beforeOff,440,570)
$zero=@{}
foreach($stage in @('01-before','02-sunset','03-after','04-depth-disabled','05-cloud-off')){
 $zero[$stage]=[AerialPixels]::Changed((Join-Path $RootPath "Before/$stage.png"),(Join-Path $RootPath "ZeroDensity/$stage.png"),0,0,1280,720)
}
$result=[ordered]@{
 beforeMatchesPreviousLightingStage=((Get-FileHash $before).Hash -eq (Get-FileHash (Join-Path $RootPath '../CloudLighting/Multiple/02-sunset.png')).Hash)
 cloudOnlyCloudOffMatchesBefore=((Get-FileHash (Join-Path $RootPath 'CloudOnly/05-cloud-off.png')).Hash -eq (Get-FileHash $beforeOff).Hash)
 zeroDensityChangedPixels=$zero
 skyChangedPixels=[AerialPixels]::Changed($before,$after,0,0,1280,220)
 nearDeckChangedPixels=[AerialPixels]::Changed($before,$after,200,590,800,65)
 opaqueSceneChangesExpected=[AerialPixels]::Changed($beforeOff,$afterOff,0,220,1280,350)
 farCloudBand=@{y=@(285,335);pixels=$far[0];meanRgbChange=$far[1];beforeNeighbourGradient=$far[2];afterNeighbourGradient=$far[3]}
 nearCloudBand=@{y=@(440,570);pixels=$near[0];meanRgbChange=$near[1];beforeNeighbourGradient=$near[2];afterNeighbourGradient=$near[3]}
 deck=@{
  normalVsOff=[AerialPixels]::Changed($after,$afterOff,200,590,800,65)
  ignoreDepthVsOff=[AerialPixels]::Changed((Join-Path $RootPath 'After/04-depth-disabled.png'),$afterOff,200,590,800,65)
 }
 ridge=@{
  rectangle=@(1250,380,20,40)
  normalVsOff=[AerialPixels]::Changed($after,$afterOff,1250,380,20,40)
  ignoreDepthVsOff=[AerialPixels]::Changed((Join-Path $RootPath 'After/04-depth-disabled.png'),$afterOff,1250,380,20,40)
 }
}
$result | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $RootPath 'image-validation.json') -Encoding utf8
$result | ConvertTo-Json -Depth 5
if(($zero.Values | Measure-Object -Sum).Sum -ne 0 -or $result.skyChangedPixels -ne 0 -or $result.nearDeckChangedPixels -ne 0 -or $result.ridge.normalVsOff -ne 0 -or $result.deck.normalVsOff -ne 0){throw 'Aerial identity, near-field, sky or sampled depth validation failed.'}
