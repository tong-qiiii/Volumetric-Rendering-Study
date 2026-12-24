using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Paired, fixed-camera URP requests. Each side owns its own light cache, so
// switching methods never rebuilds the other side's volume inside a timed pair.
public sealed class CloudViewStudy
{
    readonly SunsetSeaLighting stage;
    readonly CloudLightVolume otherField=new();
    readonly RidgeShadowVolume otherRidges=new();
    readonly RectInt region=new(0,0,CloudLab.Width,CloudLab.Height);
    Camera camera;
    Material other;
    RenderTexture target;
    CloudLabGpuTimer timer;
    int baseline;
    bool pending;
    string pair;
    public bool Running => pending || (timer!=null && timer.Running);
    public string Baseline => CloudMethods.Code(baseline);
    public string Message { get; set; }
    public string Build { get; private set; }
    public string Difference { get; private set; }
    public string Error { get; private set; }
    public string Status => Running ? pending ? "正在准备固定机位…" :
        $"GPU  预热 {timer.Warmed}/12    采样 {timer.Collected}/60" : Message;
    public CloudViewStudy(SunsetSeaLighting stage) => this.stage=stage;

    public void Cycle()
    {
        if(Running)return;
        Clear();
        baseline=(baseline+1)%CloudMethods.Names.Length;
    }
    public void Toggle()
    {
        if(Running){ Clear();Message="已停止测量";return; }
        Clear();
        if(!stage.Explorer || stage.Explorer.Captured || CloudMethods.Index(stage.Mode)<0)
        {
            Message="请按 Esc 退出漫游并选择散射方法";
            return;
        }
        pending=true;
        stage.Explorer.LockCamera=true;
    }
    public void Tick()
    {
        if(!Running)return;
        try
        {
            if(pending)
            {
                pending=false;
                StartPair();
                if(!Running)Finish();
                return;
            }
            timer.Tick(Render);
            if(!Running)Finish();
        }
        catch(Exception e)
        {
            Clear();
            Message="测量失败，请查看 Console";
            Debug.LogException(e);
        }
    }

    void StartPair()
    {
        camera=stage.Explorer.GetComponent<Camera>();
        pair=$"{CloudMethods.Code(CloudMethods.Index(stage.Mode))} / {Baseline}";
        var m=stage.Medium;
        other=new Material(m){hideFlags=HideFlags.HideAndDontSave};
        CloudMethods.Select(other,CloudMethods.Mode(baseline),research:stage.Research);
        stage.clouds.sharedMaterial=other;
        try
        {
            stage.BindCloudSampling(otherField);
            otherRidges.Bind(other,stage.gameObject.scene,stage.sun,stage.ridgeShadows && !stage.Research);
        }
        finally { stage.clouds.sharedMaterial=m; }
        bool Missing(Material side) => (CloudMethods.UsesField(Mathf.RoundToInt(side.GetFloat("_CloudLightingMode"))) || stage.Marine)
            && side.GetFloat("_FieldReady")<.5f;
        if(Missing(m) || Missing(other))
        {
            Message="光场不可用，未记录回退结果";
            return;
        }
        target=new RenderTexture(CloudLab.Width,CloudLab.Height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB)
            {hideFlags=HideFlags.HideAndDontSave};
        if(!target.Create())throw new InvalidOperationException("Cannot create comparison target");
        // Never read back the editor's temporary shader during compilation.
#if UNITY_EDITOR
        bool previous=UnityEditor.ShaderUtil.allowAsyncCompilation;
        UnityEditor.ShaderUtil.allowAsyncCompilation=false;
        try { Capture(m); }
        finally { UnityEditor.ShaderUtil.allowAsyncCompilation=previous; }
#else
        Capture(m);
#endif
        timer=new CloudLabGpuTimer();
        timer.Start();
    }

    void Capture(Material m)
    {
        Render(false);
        Render(true);
#if UNITY_EDITOR
        if(UnityEditor.ShaderUtil.ShaderHasError(m.shader))
            throw new InvalidOperationException("云着色器编译失败，本次测量已丢弃");
#endif
        var reference=CloudLabQuality.Pixels(target);
        Render(false);
        var pixels=CloudLabQuality.Pixels(target);
        var diff=new CloudLabQuality(pixels,reference,region);
        Difference=$"{pair} 差异   MAE {diff.Mae:F2}    RMSE {diff.Rmse:F2}";
        if(!stage.Research)return;
        // Numerical convergence of this method only. This is not a multiple
        // scattering ground truth. Keep the density field and lighting fixed.
        try
        {
            m.SetFloat("_ViewSteps",384);
            m.SetFloat("_LightSteps",32);
            m.SetFloat("_RefineView",3);
            Render(false);
            var e=new CloudLabQuality(pixels,CloudLabQuality.Pixels(target),region);
            string psnr=double.IsInfinity(e.Psnr)?"∞":e.Psnr.ToString("F1");
            Error=$"对高采样   RMSE {e.Rmse:F2}    PSNR {psnr} dB";
        }
        finally { CloudMethods.ResearchProfile(m); }
    }

    void Render(bool right)
    {
        var m=stage.Medium;
        if(right)stage.clouds.sharedMaterial=other;
        try
        {
            if(timer!=null && CloudMethods.UsesField(stage.Mode))
                timer.Rebuild(right,right ? otherField : stage.transport,stage.clouds,stage.sun);
            timer?.Begin(right);
            try
            {
                RenderPipeline.SubmitRenderRequest(camera,
                    new UniversalRenderPipeline.SingleCameraRequest{destination=target});
            }
            finally { timer?.End(right); }
        }
        finally { if(right)stage.clouds.sharedMaterial=m; }
    }
    void Finish()
    {
        if(timer!=null)
        {
            if(timer.Complete)
            {
                double a=CloudLabGpuTimer.Summary(timer.A).median;
                double b=CloudLabGpuTimer.Summary(timer.B).median;
                Build=timer.BuildLabel;
                Message=$"{pair}   GPU 中位数   {a:F2} / {b:F2} ms";
                Debug.Log($"Cloud view 1280x720 {stage.gameObject.scene.name} research={stage.Research}  {Message}  {Difference}  {Error}  {Build}");
            }
            else Message=timer.Failure;
        }
        timer?.Dispose();
        timer=null;
        pending=false;
        if(stage.Explorer)stage.Explorer.LockCamera=false;
        otherField.Dispose();
        otherRidges.Dispose();
        if(other)CloudLab.Free(other);
        if(target){target.Release();CloudLab.Free(target);}
        target=null;
        other=null;
    }
    public void Clear()
    {
        Finish();
        Invalidate();
    }
    public void Invalidate()
    {
        if(Running)return;
        Message=Difference=Error=Build=null;
    }
}
