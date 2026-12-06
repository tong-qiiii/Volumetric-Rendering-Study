param([string]$RootPath=$PSScriptRoot)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing.Common,System.Drawing.Primitives,System.Private.Windows.GdiPlus,System.Private.Windows.Core -TypeDefinition @'
using System;
using System.Drawing;
public static class CloudLightingPixels {
 static double Linear(byte c) {double v=c/255.0;return v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);}
 static double Luma(Color c) {return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);}
 static int Difference(Color a,Color b) {return Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);}
 public static int Changed(string a,string b,int x,int y,int w,int h) {
  using(var aa=new Bitmap(a))using(var bb=new Bitmap(b)){
   int n=0;for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++)if(Difference(aa.GetPixel(i,j),bb.GetPixel(i,j))>6)n++;
   return n;
  }
 }
 public static double[] Statistics(string reference,string phase,string multiple,string cloudOff) {
  using(var a=new Bitmap(reference))using(var b=new Bitmap(phase))using(var c=new Bitmap(multiple))using(var off=new Bitmap(cloudOff)) {
   double[] values=new double[9];
   // Fixed mask selected by baseline cloud-vs-no-cloud difference, not by brightness gain.
   for(int y=280;y<570;y++)for(int x=0;x<1280;x++) {
    Color p=a.GetPixel(x,y),q=b.GetPixel(x,y),r=c.GetPixel(x,y);
    if(Difference(p,off.GetPixel(x,y))<=6)continue;
    values[0]++;values[1]+=Luma(p);values[2]+=Luma(q);values[3]+=Luma(r);
    values[4]+=Difference(p,q)/765.0;values[5]+=Difference(p,r)/765.0;
    if(p.R>=254||p.G>=254||p.B>=254)values[6]++;
    if(q.R>=254||q.G>=254||q.B>=254)values[7]++;
    if(r.R>=254||r.G>=254||r.B>=254)values[8]++;
   }
   for(int i=1;i<9;i++)values[i]/=values[0];
   return values;
  }
 }
}
'@
$baseline=Join-Path $RootPath 'Baseline/02-sunset.png'
$phase=Join-Path $RootPath 'PhaseOnly/02-sunset.png'
$multiple=Join-Path $RootPath 'Multiple/02-sunset.png'
$cloudOff=Join-Path $RootPath 'Baseline/05-cloud-off.png'
$stats=[CloudLightingPixels]::Statistics($baseline,$phase,$multiple,$cloudOff)
$offIdentical=(Get-FileHash $cloudOff).Hash -eq (Get-FileHash (Join-Path $RootPath 'PhaseOnly/05-cloud-off.png')).Hash -and (Get-FileHash $cloudOff).Hash -eq (Get-FileHash (Join-Path $RootPath 'Multiple/05-cloud-off.png')).Hash
$angleOffIdentical=(Get-FileHash (Join-Path $RootPath 'Baseline/Angles/05-cloud-off.png')).Hash -eq (Get-FileHash (Join-Path $RootPath 'Multiple/Angles/05-cloud-off.png')).Hash
$previous=Join-Path $RootPath '../ContinuousCloudSea/After/02-sunset.png'
$results=[ordered]@{
    rawBaselineBeforeDisplayMatchesPreviousStage=((Get-FileHash (Join-Path $RootPath 'PreTone/Baseline-02-sunset.png')).Hash -eq (Get-FileHash $previous).Hash)
    commonDisplayBaselineMatchesUntonemappedPreviousStage=((Get-FileHash $baseline).Hash -eq (Get-FileHash $previous).Hash)
    expectedDisplayChange='All current models use common ACES, 0 EV, float HDR capture; previous stage used untonemapped 8-bit capture.'
    cloudOffImagesIdentical=$offIdentical
    sideLightCloudOffImagesIdentical=$angleOffIdentical
    mask='y=280..569; baseline vs cloud-off RGB absolute difference sum >6'
    cloudMaskPixels=$stats[0]
    meanLinearizedPngLuminance=@{Baseline=$stats[1];PhaseOnly=$stats[2];Multiple=$stats[3]}
    meanAbsoluteRgbDifferenceFromBaseline=@{PhaseOnly=$stats[4];Multiple=$stats[5]}
    fractionWithAnyChannelAtLeast254=@{Baseline=$stats[6];PhaseOnly=$stats[7];Multiple=$stats[8]}
    deck=@{
        rectangle=@(200,590,800,65)
        normalVsOffChangedPixels=[CloudLightingPixels]::Changed($multiple,$cloudOff,200,590,800,65)
        ignoreDepthVsOffChangedPixels=[CloudLightingPixels]::Changed((Join-Path $RootPath 'Multiple/04-depth-disabled.png'),$cloudOff,200,590,800,65)
    }
    ridge=@{
        rectangle=@(1250,380,20,40)
        normalVsOffChangedPixels=[CloudLightingPixels]::Changed($multiple,$cloudOff,1250,380,20,40)
        ignoreDepthVsOffChangedPixels=[CloudLightingPixels]::Changed((Join-Path $RootPath 'Multiple/04-depth-disabled.png'),$cloudOff,1250,380,20,40)
    }
}
$results | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $RootPath 'image-validation.json') -Encoding utf8
$results | ConvertTo-Json -Depth 4
if(-not $offIdentical -or -not $angleOffIdentical -or $results.deck.normalVsOffChangedPixels -ne 0 -or $results.ridge.normalVsOffChangedPixels -ne 0){throw 'Controlled background or sampled occlusion validation failed.'}
