using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using static CloudLab;

// Shares the same controls and frozen buffers as the comparison views.
public sealed partial class CloudLabPanel
{
    const int Metrics = 5;
    bool wasRunning;
    string saved;
    Text progress;
    RectTransform progressBar;

    void ToggleStudy()
    {
        if(view==Metrics) { SetView(Pair); return; }
        view = Metrics;
        sliding = panning = false;
        if(lab.Study.Timer?.Complete!=true) StartStudy();
        Draw();
    }

    void StartStudy()
    {
        saved = null;
        lab.Study.Start();
    }

    void SaveStudy()
    {
#if UNITY_EDITOR
        string parent = Path.GetFullPath(Path.Combine(Application.dataPath,"../Docs/CloudLab/Runs"));
#else
        string parent = Path.Combine(Application.persistentDataPath,"CloudLab");
#endif
        string name = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-test"+(lab.Test+1);
        try
        {
            lab.Study.Export(Path.Combine(parent,name));
            saved = Research ? "已导出，路径见 Console" : "已导出  "+name+"    /    完整路径见 Console";
        }
        catch(Exception e)
        {
            Debug.LogException(e);
            saved = "导出失败，请检查目录和可用空间";
        }
        Draw();
    }

    void RefreshStudy()
    {
        var timer = lab.Study.Timer;
        if(wasRunning && !lab.Study.Running) { Draw(); return; }
        if(!lab.Study.Running) return;
        if(lab.Study.Paths!=null)
        {
            int n=lab.Study.Paths.Count;
            progress.text=$"MC 参考   {n} / {CloudLabPaths.Samples} spp";
            progressBar.sizeDelta=new Vector2(342f*n/CloudLabPaths.Samples,4);
            return;
        }
        progress.text = timer.Warmed<CloudLabGpuTimer.Warmup
            ? $"预热    {timer.Warmed} / {CloudLabGpuTimer.Warmup}"
            : $"采样    {timer.Collected} / {CloudLabGpuTimer.Count} 对";
        progressBar.sizeDelta = new Vector2(342f*(timer.Warmed+timer.Collected)/
            (CloudLabGpuTimer.Warmup+CloudLabGpuTimer.Count),4);
    }

    void DrawStudy()
    {
        var study = lab.Study;
        var timer = study.Timer;
        var roi = study.Region;
        bool ready = study.Ready && timer!=null;
        bool reference = ready && study.HasReference;
        bool timed = ready && timer.Complete;
        wasRunning = study.Running;
        if(previewing || (ready && !reference)) lab.Inspect(true,.5f,4);
        for(int i=0;i<3;i++)
        {
            if(!ready && !previewing && i==2) continue;
            int x = 32+i*330;
            var tex = i==0 ? lab.First : i==1 ? lab.Second : reference ? study.Reference : lab.Analysis;
            string title = i==0 ? Side(false)+"    "+LeftName : i==1 ? Side(true)+"    "+RightName : reference ? "R    参考图" : "差值热图  4×";
            Label(new Rect(x,146,316,38),title,18,i==0 ? Mint : i==1 ? Gold : Ink,TextAnchor.MiddleLeft,true);
            Plate(new Rect(x,188,312,175.5f),tex);
            if(i==2 && reference)
            {
                // The same evaluation window is used for all three images.
                float s = 312f/Width;
                float u = x+roi.x*s, v = 188+roi.y*s, w = roi.width*s, h = roi.height*s;
                Box(new Rect(u,v,w,1),Mint);
                Box(new Rect(u,v+h,w,1),Mint);
                Box(new Rect(u,v,1,h),Mint);
                Box(new Rect(u+w,v,1,h+1),Mint);
            }
        }
        Label(new Rect(1040,146,368,38),"GPU    /    稳态相机渲染",18,Ink,TextAnchor.MiddleLeft,true);
        Box(new Rect(1040,188,368,175.5f),Surface);
        if(wasRunning)
        {
            progress = Label(new Rect(1054,201,340,36),"等待 GPU",22,Mint);
            Box(new Rect(1054,250,342,4),Line);
            progressBar = Box(new Rect(1054,250,0,4),Mint).rectTransform;
            RefreshStudy();
        }
        else if(timed)
        {
            var a = CloudLabGpuTimer.Summary(timer.A);
            var b = CloudLabGpuTimer.Summary(timer.B);
            Label(new Rect(1054,198,340,39),$"{Side(true)} 相对 {Side(false)}    {(b.median/a.median-1)*100:+0.0;-0.0;0.0}%",23,Mint,TextAnchor.MiddleLeft,true);
            Label(new Rect(1054,238,340,28),$"耗时中位数    /    {timer.Collected} 对有效样本",16,Muted);
        }
        else Label(new Rect(1054,206,345,40),previewing ? "调整光照中，松开后自动重测" : study.Error ?? timer?.Failure ?? "当前无 GPU 数据",16,Gold);
        Label(new Rect(1054,273,340,27),"1280 × 720    /    左右交替先后",16,Ink);
        Label(new Rect(1054,300,345,27),timer?.BuildLabel ?? "不含光场重建、参考图、读回和界面",16,Muted);
        Label(new Rect(1054,327,340,27),SystemInfo.graphicsDeviceType+"    /    "+Application.unityVersion,15,Muted);

        Box(new Rect(32,385,1376,41),Surface);
        Label(new Rect(48,385,315,41),"比较对象",16,Muted);
        string[] cols = {"GPU 中位 ms","GPU P95 ms","MAE ↓","RMSE ↓","PSNR ↑ dB","绝对差 P99 ↓"};
        for(int i=0;i<cols.Length;i++)
            Label(new Rect(372+171*i,385,171,41),cols[i],17,Muted,TextAnchor.MiddleCenter);

        void Row(int row, string title, Color color, double[] samples, CloudLabQuality score)
        {
            int y = 426+row*45;
            Label(new Rect(48,y,324,45),title,18,color,TextAnchor.MiddleLeft,true);
            void Value(int i, string value)
            {
                Label(new Rect(372+i*171,y,171,45),value,19,value=="—" ? Muted : Ink,TextAnchor.MiddleCenter);
            }
            bool gpu = timed && samples!=null;
            var times = gpu ? CloudLabGpuTimer.Summary(samples) : default;
            Value(0,gpu ? times.median.ToString("F3") : "—");
            Value(1,gpu ? times.p95.ToString("F3") : "—");
            bool show = ready && (row==2 || reference);
            Value(2,show ? score.Mae.ToString("F3") : "—");
            Value(3,show ? score.Rmse.ToString("F3") : "—");
            Value(4,!show ? "—" : double.IsInfinity(score.Psnr) ? "∞" : score.Psnr.ToString("F2"));
            Value(5,show ? score.P99.ToString() : "—");
            Box(new Rect(32,y+44,1376,1),Line);
        }
        Row(0,Research ? LeftName : reference ? "A   对参考图的误差" : "A   "+LeftName,Mint,timer?.A,study.A);
        Row(1,Research ? RightName : reference ? "B   对参考图的误差" : "B   "+RightName,Gold,timer?.B,study.B);
        Row(2,Research ? "左图与右图   图像差异" : "A 与 B   图像差异",Ink,null,study.Difference);
        Label(new Rect(34,570,1370,32),"基线    /    "+study.Baseline,18,Ink,TextAnchor.MiddleLeft,true);
        Label(new Rect(34,605,1370,30),$"范围    /    左上角 ({roi.x}, {roi.y})    ·    {roi.width} × {roi.height} 像素    ·    8 位 sRGB 三通道    ·    峰值 255",17,Muted);
        if(Research) MethodPicker();
        else Label(new Rect(34,637,690,30),previewing ? "正在预览 A、B 和差值热图。松开滑块后更新参考图与测量结果。" :
            reference ? "箭头只适用于同一参考图。A 与 B 的差异仅说明两图相差多少。" :
            "当前没有独立参考图。两图更接近并不代表物理精度更高。",17,Gold);
        Box(new Rect(32,678,1376,1),Line);
        DrawConditions();
        if(Research && ready && !reference && !wasRunning)
            Button(new Rect(1190,568,218,36),"计算 MC 参考",()=>{saved=null;study.StartPaths();Draw();});
        Button(new Rect(979,697,197,42),wasRunning ? "停止测量" : "重新测量",()=>{
            if(study.Running) study.Cancel(); else StartStudy();
            Draw();
        });
        if(ready && !wasRunning)
            Button(new Rect(1190,697,218,42),"导出 CSV 和图像",SaveStudy,true);
        string note = lab.LightMode==Lighting.Enhanced ? "增强模式的光向预设会改变主光强度" : "切换光向时主光强度固定";
        if(Research && !previewing && saved!=null) Label(new Rect(760,570,420,32),saved,15,Muted,TextAnchor.MiddleRight);
        if(!Research) Label(new Rect(720,637,688,30),!previewing && saved!=null ? saved :
            $"{lab.DirectionName}    /    天空 {lab.SkyFill:F3}    /    "+note,16,Muted,TextAnchor.MiddleRight);
    }
}
