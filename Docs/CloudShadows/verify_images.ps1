param([string]$RootPath=$PSScriptRoot)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing.Common,System.Drawing.Primitives,System.Private.Windows.GdiPlus,System.Private.Windows.Core -TypeDefinition @'
using System;
using System.Drawing;
public static class ShadowPixels {
 public static double[] Compare(string a,string b,int x,int y,int w,int h){
  using(var aa=new Bitmap(a))using(var bb=new Bitmap(b)){
   double changed=0,positive=0,absolute=0,square=0,maximum=0;
   for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++){
    Color p=aa.GetPixel(i,j),q=bb.GetPixel(i,j);
    int r=q.R-p.R,g=q.G-p.G,z=q.B-p.B;
    int d=Math.Abs(r)+Math.Abs(g)+Math.Abs(z);
    if(d>6)changed++;
    if(r+g+z>6)positive++;
    absolute+=d/765.0;square+=(r*r+g*g+z*z)/(3.0*255*255);
    maximum=Math.Max(maximum,Math.Max(Math.Abs(r),Math.Max(Math.Abs(g),Math.Abs(z)))/255.0);
   }
   return new double[]{changed,positive,absolute/(w*h),Math.Sqrt(square/(w*h)),maximum};
  }
 }
}
'@
function Compare-Pair($a,$b,$rect=@(0,0,1280,720)){
 $v=[ShadowPixels]::Compare((Join-Path $RootPath $a),(Join-Path $RootPath $b),$rect[0],$rect[1],$rect[2],$rect[3])
 return [ordered]@{changedPixels=$v[0];brighterPixels=$v[1];meanAbsoluteRgb=$v[2];rgbRMSE=$v[3];maxChannelDifference=$v[4]}
}
$stages=[ordered]@{}
foreach($stage in @('01-before','02-sunset','03-after')){
 $stages[$stage]=Compare-Pair "Before/$stage.png" "After/$stage.png"
}
$sky=Compare-Pair 'Before/02-sunset.png' 'After/02-sunset.png' @(0,0,1280,210)
$cloud=Compare-Pair 'Before/02-sunset.png' 'After/02-sunset.png' @(760,310,300,180)
$zero=Compare-Pair 'Before/05-cloud-off.png' 'ZeroDensity/05-cloud-off.png'
$nightIdentical=(Get-FileHash (Join-Path $RootPath 'Before/03-after.png')).Hash -eq (Get-FileHash (Join-Path $RootPath 'After/03-after.png')).Hash
$result=[ordered]@{
 stages=$stages
 receiverIsolation=Compare-Pair 'Before/Receiver/05-cloud-off.png' 'After/Receiver/05-cloud-off.png'
 sky=$sky
 cloudOnlyRegion=$cloud
 zeroDensitySurface=$zero
 noSunExactIdentity=$nightIdentical
 visibilityZeroIdentity=Compare-Pair 'VisibilityBefore/02-sunset.png' 'VisibilityZeroDensity/02-sunset.png'
 visibilityMovement=Compare-Pair 'VisibilityAfter/02-sunset.png' 'VisibilityMoved/02-sunset.png'
 visibility256Vs512=Compare-Pair 'VisibilityAfter/02-sunset.png' 'VisibilityReference512/02-sunset.png'
 ridgeClipping=Compare-Pair 'After/02-sunset.png' 'After/05-cloud-off.png' @(1250,380,20,40)
 cloudShapeContinuity=Compare-Pair '../CloudAerial/After/02-sunset.png' 'Before/02-sunset.png' @(760,310,300,180)
}
$result | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $RootPath 'image-validation.json') -Encoding utf8
$result | ConvertTo-Json -Depth 6
if(!$nightIdentical -or $sky.changedPixels -ne 0 -or $cloud.changedPixels -ne 0 -or $zero.changedPixels -ne 0 -or $result.visibilityZeroIdentity.changedPixels -ne 0 -or $result.visibilityMovement.changedPixels -le 0 -or $result.ridgeClipping.changedPixels -ne 0 -or $result.receiverIsolation.changedPixels -le 0){throw 'Cloud shadow identity, isolation, movement or clipping check failed.'}
