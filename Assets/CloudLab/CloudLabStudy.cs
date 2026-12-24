using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Snapshot quality and time the live render separately. One study belongs to
// exactly one preset, light and extinction setting.
public sealed class CloudLabStudy
{
    readonly CloudLab lab;
    public CloudLabStudy(CloudLab lab) => this.lab = lab;

    public CloudLabGpuTimer Timer { get; private set; }
    public CloudLabPaths Paths { get; private set; }
    public bool Running => Paths!=null || (Timer != null && Timer.Running);
    public bool Ready { get; private set; }
    public string Error { get; private set; }
    public RenderTexture Reference { get; private set; }
    public bool HasReference => Reference != null;
    public double Noise { get; private set; }
    public CloudLabQuality A, B, Difference;
    public RectInt Region => lab.Test==CloudLab.Depth ? new RectInt(395,230,23,250) : new RectInt(96,64,1088,592);
    public string Baseline => lab.Test switch {
        CloudLab.Sampling => "视线中点积分上限 768 步，太阳 8 步，天空 3 步",
        CloudLab.Shadow => "太阳射线 64 步，视线与天空采样保持不变",
        CloudLab.Depth => "关闭云体，只检验最前方标尺的内部区域",
        CloudLab.Transport => Error ?? (HasReference ? $"直射 384 × 32 步，间接光 MC {CloudLabPaths.Samples} spp，最多 24 次散射，噪声估计 {Noise:F2} 色阶" :
            "未计算独立参考，仅显示左右差异。计时完成后可选 MC 参考。"),
        _ => "没有独立真值，仅比较 A 与 B 的外观差异"
    };

    public void Start()
    {
        Reset(lab.Test==CloudLab.Transport);
        if(lab.Fallback)
        {
            Error = "三维光场已回退，当前对照无效";
            return;
        }
        try
        {
            var a = CloudLabQuality.Pixels(lab.First);
            var b = CloudLabQuality.Pixels(lab.Second);
            Difference = new CloudLabQuality(a,b,Region);
            if(lab.Test==CloudLab.Sampling || lab.Test==CloudLab.Shadow || lab.Test==CloudLab.Depth)
            {
                CreateReference();
            }
            if(HasReference)
            {
                var pixels = CloudLabQuality.Pixels(Reference);
                A = new CloudLabQuality(a,pixels,Region);
                B = new CloudLabQuality(b,pixels,Region);
            }
            Ready = true;
            Timer = new CloudLabGpuTimer();
            Timer.Start();
        }
        catch(Exception ex) { Failed(ex); }
    }

    void CreateReference()
    {
        var target=new RenderTexture(lab.First.descriptor)
            { name = "Numerical control", hideFlags = HideFlags.HideAndDontSave };
        try
        {
            if(!target.Create()) throw new InvalidOperationException("参考图创建失败");
            Noise=lab.RenderReference(target,Paths?.Sum,Paths?.Count ?? 0);
            Reference=target;
        }
        catch { target.Release(); CloudLab.Free(target); throw; }
    }

    public void StartPaths()
    {
        if(!Ready || Running || HasReference || lab.Test!=CloudLab.Transport) return;
        Error=null;
        try { Paths=new CloudLabPaths(lab); }
        catch(Exception ex) { Error=ex.Message; Debug.LogWarning(ex); }
    }

    public void Tick()
    {
        if(!Running) return;
        if(Paths!=null)
        {
            try
            {
                if(!Paths.Tick()) return;
                CreateReference();
                var pixels=CloudLabQuality.Pixels(Reference);
                A=new CloudLabQuality(CloudLabQuality.Pixels(lab.First),pixels,Region);
                B=new CloudLabQuality(CloudLabQuality.Pixels(lab.Second),pixels,Region);
                Cancel();
            }
            catch(Exception ex)
            {
                Cancel();
                DropReference();
                Error="参考图生成失败，请查看 Console";
                Debug.LogException(ex);
            }
            return;
        }
        try { Timer.Tick(lab); }
        catch(Exception ex) { Failed(ex); }
    }

    void Failed(Exception ex)
    {
        Timer?.Fail("GPU 记录异常");
        Error = "测量异常，请查看 Console";
        Debug.LogException(ex);
    }

    public void Cancel()
    {
        Paths?.Dispose();
        Paths=null;
        if(Timer!=null && Timer.Running) Timer.Fail("测量已取消");
    }

    public void Reset(bool keepReference=false)
    {
        Cancel();
        Timer = null;
        Ready = false;
        Error = null;
        A = B = Difference = default;
        if(!keepReference) DropReference();
    }

    void DropReference()
    {
        Noise=0;
        if (Reference)
        {
            Reference.Release();
            CloudLab.Free(Reference);
            Reference = null;
        }
    }

    static string F(double v) => v.ToString("0.######",CultureInfo.InvariantCulture);
    static string Quote(string s) => "\"" + s.Replace("\"","\"\"") + "\"";
    static void SaveImage(string path, RenderTexture rt)
    {
        var image = CloudLabQuality.Read(rt);
        try { File.WriteAllBytes(path,image.EncodeToPNG()); }
        finally { CloudLab.Free(image); }
    }

    public string Export(string folder)
    {
        if(!Ready || Running) throw new InvalidOperationException("Study has not finished.");
        Directory.CreateDirectory(folder);
        var table = new StringBuilder("test,experiment,side,algorithm,light,density,width,height,roi_x,roi_y,roi_w,roi_h,comparison,baseline,MAE,RMSE,PSNR_dB,P99,GPU_median_ms,GPU_P95_ms,pairs,warmup_pairs,status,device,api,unity,"+
            "lighting_mode,sun_intensity,ambient,sky_fill,to_sun_x,to_sun_y,to_sun_z,azimuth_deg,elevation_deg,mc_spp,mc_noise_rms\n");
        string mc=HasReference && lab.Test==CloudLab.Transport ? $"{CloudLabPaths.Samples},{F(Noise)}" : ",";
        var roi = Region;
        var sun = -lab.source.transform.forward;
        void Row(string side, string name, double[] times, CloudLabQuality q)
        {
            string comparison = times==null ? "A-B" : HasReference ? side+"-ref" : "";
            string scores = comparison=="" ? ",,," : $"{F(q.Mae)},{F(q.Rmse)},{F(q.Psnr)},{q.P99}";
            string timing = ",,,";
            if(times!=null && Timer.Complete)
            {
                var t = CloudLabGpuTimer.Summary(times);
                timing = $"{F(t.median)},{F(t.p95)},{Timer.Collected},{Timer.Warmed}";
            }
            table.AppendLine($"{lab.Test+1},{CloudLab.Tests[lab.Test]},{side},{Quote(name)},{lab.DirectionName},{F(CloudLab.Density[lab.Thickness])},{CloudLab.Width},{CloudLab.Height},"+
                $"{roi.x},{roi.y},{roi.width},{roi.height},{comparison},{Quote(Baseline)},{scores},{timing},{Quote(Timer.Failure ?? "ok")},{Quote(SystemInfo.graphicsDeviceName)},{SystemInfo.graphicsDeviceType},{Application.unityVersion},"+
                $"{lab.LightModeName},{F(lab.source.intensity)},{F(lab.Ambient)},{F(lab.SkyFill)},{F(sun.x)},{F(sun.y)},{F(sun.z)},{F(lab.Azimuth)},{F(lab.Elevation)},{mc}");
        }
        Row("A",lab.NameOf(false),Timer.A,A);
        Row("B",lab.NameOf(true),Timer.B,B);
        Row("A-B","",null,Difference);
        File.WriteAllText(Path.Combine(folder,"metrics.csv"),table.ToString(),new UTF8Encoding(true));
        if(Timer.Complete)
        {
            if(Timer.BuildLabel!=null)
            {
                var costs=new StringBuilder("pair,order,A_rebuild_ms,B_rebuild_ms\n");
                string Ms(double t)=>t>0 ? F(t) : "";
                for(int i=0;i<Timer.Collected;i++)
                    costs.AppendLine($"{i+1},{(Timer.BFirst[i] ? "BA" : "AB")},{Ms(Timer.BuildA[i])},{Ms(Timer.BuildB[i])}");
                File.WriteAllText(Path.Combine(folder,"rebuild.csv"),costs.ToString());
            }
            var raw = new StringBuilder("pair,order,A_ms,B_ms\n");
            for(int i=0;i<Timer.Collected;i++)
                raw.AppendLine($"{i+1},{(Timer.BFirst[i] ? "BA" : "AB")},{F(Timer.A[i])},{F(Timer.B[i])}");
            File.WriteAllText(Path.Combine(folder,"gpu.csv"),raw.ToString());
        }
        SaveImage(Path.Combine(folder,"A.png"),lab.First);
        SaveImage(Path.Combine(folder,"B.png"),lab.Second);
        if(HasReference) SaveImage(Path.Combine(folder,"reference.png"),Reference);
        Debug.Log("Cloud Lab measurements saved to "+Path.GetFullPath(folder));
        return folder;
    }
}
