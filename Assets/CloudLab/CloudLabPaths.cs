using System;
using UnityEngine;

// One dispatch per frame keeps the optional reference cancellable. State is
// discarded on any lighting or density change. No commands inside GPU timers.
public sealed class CloudLabPaths : IDisposable
{
    public const int Samples = 256;
    readonly ComputeShader shader;
    readonly int kernel;
    public RenderTexture Sum { get; private set; }
    public int Count { get; private set; }

    public CloudLabPaths(CloudLab lab)
    {
        if(!SystemInfo.supportsComputeShaders ||
           !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.RGFloat))
            throw new NotSupportedException("MC 参考需要计算着色器和 RGFloat 写入");
        var program=Resources.Load<ComputeShader>("CloudLabPaths");
        if(!program || !program.HasKernel("Trace")) throw new NotSupportedException("找不到 Monte Carlo 内核");
        shader=UnityEngine.Object.Instantiate(program);
        try
        {
            kernel=shader.FindKernel("Trace");
            var c=lab.sampleCamera;
            var mat=lab.specimen.sharedMaterial;
            float halfHeight=Mathf.Tan(c.fieldOfView*Mathf.Deg2Rad*.5f);
            shader.SetVector("_Origin",c.transform.position);
            shader.SetVector("_Forward",c.transform.forward);
            shader.SetVector("_U",c.transform.right*(halfHeight*CloudLab.Width/CloudLab.Height));
            shader.SetVector("_V",c.transform.up*halfHeight);
            shader.SetVector("_Sun",-lab.source.transform.forward);
            shader.SetVector("_HalfSize",lab.specimen.transform.lossyScale*.5f);
            shader.SetFloat("_Majorant",mat.GetFloat("_Density")*mat.GetFloat("_Coverage"));
            shader.SetFloat("_Diameter",mat.GetFloat("_MieDiameter"));
            shader.SetTexture(kernel,"_NubisNoiseTex",mat.GetTexture("_NubisNoiseTex"));
            Sum=new RenderTexture(CloudLab.Width,CloudLab.Height,0,RenderTextureFormat.RGFloat,RenderTextureReadWrite.Linear)
                { enableRandomWrite=true, filterMode=FilterMode.Point, hideFlags=HideFlags.HideAndDontSave };
            if(!Sum.Create()) throw new NotSupportedException("无法创建 MC 累积纹理");
            shader.SetTexture(kernel,"_Sum",Sum);
        }
        catch { Dispose(); throw; }
    }

    public bool Tick()
    {
        shader.SetInt("_Index",Count);
        shader.Dispatch(kernel,(CloudLab.Width+7)/8,(CloudLab.Height+7)/8,1);
        return ++Count>=Samples;
    }

    public void Dispose()
    {
        if(Sum) { Sum.Release(); CloudLab.Free(Sum); Sum=null; }
        CloudLab.Free(shader);
    }
}
