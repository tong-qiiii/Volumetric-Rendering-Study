using System;
using UnityEngine;

// The lab compares the same 8-bit sRGB values that are saved in the PNGs.
// Rectangles use a top-left origin, unlike the texture readback.
public readonly struct CloudLabQuality
{
    public readonly double Mae, Rmse, Psnr;
    public readonly int P99;

    public CloudLabQuality(Color32[] left, Color32[] right, RectInt roi)
    {
        long abs = 0, squared = 0;
        var bin = new int[256];
        for (int y=roi.yMin; y<roi.yMax; y++)
        {
            int start = (CloudLab.Height-1-y)*CloudLab.Width + roi.x;
            for (int i=start; i<start+roi.width; i++)
            {
                var a = left[i];
                var b = right[i];
                int r = Math.Abs(a.r-b.r), g = Math.Abs(a.g-b.g), blue = Math.Abs(a.b-b.b);
                abs += r+g+blue;
                squared += r*r+g*g+blue*blue;
                bin[r]++;
                bin[g]++;
                bin[blue]++;
            }
        }
        int count = roi.width*roi.height*3;
        Mae = abs/(double)count;
        Rmse = Math.Sqrt(squared/(double)count);
        Psnr = squared == 0 ? double.PositiveInfinity : 20*Math.Log10(255/Rmse);
        int rank = (int)Math.Ceiling(.99*count);
        int p = 0;
        while ((rank -= bin[p]) > 0) p++;
        P99 = p;
    }

    public static Texture2D Read(RenderTexture rt)
    {
        var old = RenderTexture.active;
        var t = new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);
        try
        {
            RenderTexture.active = rt;
            t.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
            return t;
        }
        catch { CloudLab.Free(t); throw; }
        finally { RenderTexture.active = old; }
    }

    public static Color32[] Pixels(RenderTexture rt)
    {
        var image = Read(rt);
        try { return image.GetPixels32(); }
        finally { CloudLab.Free(image); }
    }
}
