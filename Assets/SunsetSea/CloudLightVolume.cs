using UnityEngine;
using UnityEngine.Rendering;

// The field moves with the same noise coordinates as the cloud and its terrain shadows.
// Changing view direction alone never invalidates the precomputation.
public sealed class CloudLightVolume : System.IDisposable
{
    const int X=256,Y=48,Z=224;
    ComputeShader shader,skyShader;
    RenderTexture skyView;
    float lastElevation=-2;
    public void BindSky(Material sky,Material clouds,Light sun,bool enabled)
    {
        float elevation=-sun.transform.forward.y;
        float blend=0;
        if(enabled && SystemInfo.supportsComputeShaders && SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGBHalf))
        {
            if(!skyShader)skyShader=Resources.Load<ComputeShader>("SunsetSkyView");
            if(skyShader)
            {
                if(!skyView || !skyView.IsCreated())
                {
                    Free(skyView);
                    skyView=new RenderTexture(192,96,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                    {
                        enableRandomWrite=true,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
                        hideFlags=HideFlags.HideAndDontSave,name="Sunset sky-view radiance"
                    };
                    skyView.Create();
                    lastElevation=-2;
                }
                if(skyView.IsCreated())
                {
                    if(Mathf.Abs(lastElevation-elevation)>1e-5f)
                    {
                        int kernel=skyShader.FindKernel("SkyView");
                        skyShader.SetFloat("_SunY",elevation);
                        skyShader.SetTexture(kernel,"_SkyResult",skyView);
                        skyShader.Dispatch(kernel,24,12,1);
                        lastElevation=elevation;
                    }
                    blend=elevation<0 ? .48f : .78f;
                    sky.SetTexture("_SkyViewTex",skyView);
                    clouds.SetTexture("_SkyViewTex",skyView);
                }
            }
        }
        sky.SetFloat("_SkyViewBlend",blend);
        clouds.SetFloat("_SkyViewBlend",blend);
    }
    RenderTexture field, scratch;
    Vector3 lastSun;
    Matrix4x4 lastVolume;
    Vector4 lastInput;
    Texture lastNoise;
    float lastExtinction;
    public int RebuildCount { get; private set; }
    public RenderTexture Field => field;

    static RenderTexture CreateVolume()
    {
        var rt=new RenderTexture(X,Y,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
        {
            dimension=TextureDimension.Tex3D,volumeDepth=Z,enableRandomWrite=true,
            filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
            hideFlags=HideFlags.HideAndDontSave,name="Cloud transport field"
        };
        rt.Create();
        return rt;
    }

    public void Bind(Renderer clouds,Light sun)
    {
        var m=clouds.sharedMaterial;
        if(!m || !m.HasProperty("_FieldReady"))return;
        m.SetFloat("_FieldReady",0);
        if(Mathf.RoundToInt(m.GetFloat("_CloudLightingMode"))!=4 || m.GetFloat("_NubisShape")<0.5f
            || !SystemInfo.supportsComputeShaders || !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGBHalf))return;
        var noise=m.GetTexture("_NubisNoiseTex");
        if(!noise)return;
        if(!shader)shader=Resources.Load<ComputeShader>("CloudTransport");
        if(!shader)return;
        var volume=clouds.localToWorldMatrix;
        var direction=-sun.transform.forward;
        var args=new Vector4(m.GetFloat("_Density"),m.GetFloat("_Coverage"),m.GetFloat("_CloudSculpt"),m.GetFloat("_ScatteringAlbedo"));
        float extinction=m.GetFloat("_LightExtinction");
        if(!field || !field.IsCreated() || !scratch || !scratch.IsCreated() || direction!=lastSun ||
           volume!=lastVolume || args!=lastInput || noise!=lastNoise || extinction!=lastExtinction)
        {
            if(!field || !scratch || !field.IsCreated() || !scratch.IsCreated())
            {
                Free(field);Free(scratch);
                field=CreateVolume();scratch=CreateVolume();
                if(!field.IsCreated() || !scratch.IsCreated()){Dispose();return;}
            }
            Vector3 scale=clouds.transform.lossyScale;
            shader.SetMatrix("_VolumeToWorld",volume);
            shader.SetVector("_InvSize",new Vector3(1f/X,1f/Y,1f/Z));
            shader.SetVector("_InvExtent",new Vector3(1f/scale.x,1f/scale.y,1f/scale.z));
            shader.SetVector("_ToSunUV",clouds.worldToLocalMatrix.MultiplyVector(direction));
            shader.SetFloat("_Scale",args.x);shader.SetFloat("_Amount",args.y);
            shader.SetFloat("_Detail",args.z);shader.SetFloat("_Albedo",args.w);
            shader.SetFloat("_SunExtinction",extinction);
            int seed=shader.FindKernel("Seed");
            shader.SetTexture(seed,"_NubisNoiseTex",noise);
            shader.SetTexture(seed,"_Next",field);
            shader.Dispatch(seed,X/8,Y/4,Z/8);
            Step(shader.FindKernel("Illuminate"));
            int gather=shader.FindKernel("Gather");
            for(int i=0;i<3;i++)Step(gather);
            lastVolume=volume;lastSun=direction;lastInput=args;lastExtinction=extinction;lastNoise=noise;
            RebuildCount++;
        }
        m.SetTexture("_LightField",field);
        m.SetFloat("_FieldReady",1);
    }

    void Step(int kernel)
    {
        shader.SetTexture(kernel,"_Previous",field);
        shader.SetTexture(kernel,"_Next",scratch);
        shader.Dispatch(kernel,X/8,Y/4,Z/8);
        (scratch,field)=(field,scratch);
    }

    static void Free(RenderTexture rt)
    {
        if(!rt)return;
        rt.Release();
        if(Application.isPlaying)Object.Destroy(rt);else Object.DestroyImmediate(rt);
    }
    public void Dispose(){Free(skyView);skyView=null;Free(field);Free(scratch);field=null;scratch=null;}
}
