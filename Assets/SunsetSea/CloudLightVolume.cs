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
    RenderTexture field, scratch, visibility;
    int shaftBuild = -1;
    public int ShaftBuildCount { get; private set; }

    void BindShafts(Material m,Vector3 sun)
    {
        if(sun.y<=0 || sun.y>.95f || lastInput.x<=0 || lastInput.y<=0 || m.GetFloat("_BeamStrength")<=0 ||
            !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.RHalf))return;
        if(!visibility || !visibility.IsCreated())
        {
            Free(visibility);
            visibility=new RenderTexture(384,128,0,RenderTextureFormat.RHalf,RenderTextureReadWrite.Linear)
            {
                dimension=TextureDimension.Tex3D,volumeDepth=160,enableRandomWrite=true,
                filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
                hideFlags=HideFlags.HideAndDontSave,name="Cloud solar visibility"
            };
            if(!visibility.Create())return;
            shaftBuild=-1;
        }
        float h=new Vector2(sun.x,sun.z).magnitude;
        var axis=new Vector4(sun.x/h,sun.z/h,sun.y/h,1/h);
        if(shaftBuild!=RebuildCount)
        {
            int kernel=shader.FindKernel("BeamVisibility");
            shader.SetVector("_BeamAxis",axis);
            shader.SetMatrix("_BeamWorldToVolume",lastVolume.inverse);
            shader.SetFloat("_Scale",lastInput.x);
            shader.SetFloat("_Amount",lastInput.y);
            shader.SetFloat("_Detail",lastInput.z);
            shader.SetFloat("_SunExtinction",lastExtinction);
            shader.SetTexture(kernel,"_NubisNoiseTex",lastNoise);
            var raw = RenderTexture.GetTemporary(visibility.descriptor);
            try
            {
                raw.filterMode=FilterMode.Bilinear;
                raw.wrapMode=TextureWrapMode.Clamp;
                shader.SetTexture(kernel,"_Visibility",raw);
                shader.Dispatch(kernel,48,16,1);
                int filter=shader.FindKernel("BeamContrast");
                shader.SetTexture(filter,"_RawLight",raw);
                shader.SetTexture(filter,"_Visibility",visibility);
                shader.Dispatch(filter,48,16,40);
                shaftBuild=RebuildCount;
                ShaftBuildCount++;
            }
            finally { RenderTexture.ReleaseTemporary(raw); }
        }
        m.SetTexture("_SunVisibility",visibility);
        m.SetVector("_BeamAxis",axis);
        m.SetFloat("_BeamReady",1);
    }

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
        m.SetFloat("_BeamReady",0);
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
        BindShafts(m,direction);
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
    public void Dispose()
    {
        Free(visibility); visibility=null;
        Free(skyView); skyView=null;
        Free(field); field=null;
        Free(scratch); scratch=null;
    }
}
