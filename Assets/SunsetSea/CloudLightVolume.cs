using UnityEngine;
using UnityEngine.Rendering;

// The field moves with the same noise coordinates as the cloud and its terrain shadows.
// Changing view direction alone never invalidates the precomputation.
public sealed class CloudLightVolume : System.IDisposable
{
    static readonly Vector3Int Full=new(256,48,224), Compact=new(128,32,112);
    Vector3Int size;
    RenderTexture marineDensity;
    static readonly Vector3Int DetailSize=new(256,144,160);
    RenderTexture paintDetail;
    RenderTexture activeCells;
    int activeSeed=-1;
    public bool DetailReady {get; private set;}
    public int SeedCount { get; private set; }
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
            shader.SetFloat("_RollPhase",lastRollPhase);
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
    float lastRollPhase;
    Texture lastPaint;
    int lastRevision;
    bool lastMarine;
    int lastModel=-1;
    public int RebuildCount { get; private set; }
    public RenderTexture Field => field;

    static RenderTexture CreateVolume(Vector3Int dimensions)
    {
        var rt=new RenderTexture(dimensions.x,dimensions.y,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
        {
            dimension=TextureDimension.Tex3D,volumeDepth=dimensions.z,enableRandomWrite=true,
            filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
            hideFlags=HideFlags.HideAndDontSave,name="Cloud transport field"
        };
        rt.Create();
        return rt;
    }

    public void Bind(Renderer clouds,Light sun,bool benchmarkRebuild=false,Texture paint=null,int revision=0,CloudAtlas atlas=null,bool detailCache=false,bool cacheExtinction=false)
    {
        bool hadDetail=DetailReady;
        DetailReady=false;
        var m=clouds.sharedMaterial;
        if(!m || !m.HasProperty("_FieldReady"))return;
        m.SetFloat("_FieldReady",0);
        if(!benchmarkRebuild)m.SetFloat("_BeamReady",0);
        bool marine=m.HasProperty("_MarineWind");
        // In CloudWorld the material ID is only the *next* stroke's preset.
        // A painted scene uses a single fixed-resolution irradiance cache,
        // requested exclusively by the graphs of its existing clouds.
        int mode=paint ? (int)CloudLightingModel.LightVolume : Mathf.RoundToInt(m.GetFloat("_CloudLightingMode"));
        bool lighting=paint ? atlas?.NeedsField==true : CloudMethods.UsesField(mode);
        bool separateDensity=marine && mode==8;
        var requested=mode==8 ? Compact : Full;
        // A/B/C may share an extinction cache without running Illuminate or
        // Gather. This never supplies an indirect source to those methods.
        if((!lighting && !marine && !cacheExtinction) || m.GetFloat("_NubisShape")<0.5f
            || !SystemInfo.supportsComputeShaders || !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGBHalf))return;
        var noise=m.GetTexture("_NubisNoiseTex");
        if(!noise)return;
        if(!shader)shader=Resources.Load<ComputeShader>("CloudTransport");
        if(!shader)return;
        var volume=clouds.localToWorldMatrix;
        var direction=-sun.transform.forward;
        var args=new Vector4(m.GetFloat("_Density"),m.GetFloat("_Coverage"),m.GetFloat("_CloudSculpt"),m.GetFloat("_ScatteringAlbedo"));
        // Phase.xyz only translates the grid. Local rolling in .w deforms
        // the density and invalidates both transport and shaft visibility.
        float rollPhase=marine ? 0f : m.GetVector("_CloudWindPhase").w;
        float extinction=m.GetFloat("_LightExtinction");
        bool allocate=size!=requested || !field || !field.IsCreated() || !scratch || !scratch.IsCreated()
            || (separateDensity && (!marineDensity || !marineDensity.IsCreated()));
        bool reseed=paint!=lastPaint || revision!=lastRevision || allocate || benchmarkRebuild || volume!=lastVolume || args!=lastInput
            || noise!=lastNoise || marine!=lastMarine || rollPhase!=lastRollPhase;
        if(reseed || (lighting && (direction!=lastSun || lastModel!=mode || extinction!=lastExtinction)))
        {
            if(allocate)
            {
                Free(field);Free(scratch);Free(marineDensity);
                size=requested;
                field=CreateVolume(size);
                scratch=CreateVolume(size);
                marineDensity=separateDensity ? CreateVolume(Full) : null;
                if(!field.IsCreated() || !scratch.IsCreated() || (separateDensity && !marineDensity.IsCreated()))
                { Dispose();return; }
                if(separateDensity)marineDensity.wrapModeU=marineDensity.wrapModeW=TextureWrapMode.Repeat;
            }
            Vector3 scale=clouds.transform.lossyScale;
            if(marine || lastMarine)
            {
                var wrap=marine ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                field.wrapModeU=field.wrapModeW=scratch.wrapModeU=scratch.wrapModeW=wrap;
            }
            shader.SetInt("_Marine",marine ? 1 : 0);
            shader.SetMatrix("_VolumeToWorld",volume);

            shader.SetVector("_InvExtent",new Vector3(1f/scale.x,1f/scale.y,1f/scale.z));
            shader.SetVector("_ToSunUV",clouds.worldToLocalMatrix.MultiplyVector(direction));
            shader.SetFloat("_Scale",args.x);shader.SetFloat("_Amount",args.y);
            shader.SetFloat("_Detail",args.z);shader.SetFloat("_Albedo",args.w);
            shader.SetFloat("_RollPhase",rollPhase);
            shader.SetFloat("_SunExtinction",extinction);
            // Every propagation pass preserves .r exactly. Rotating the sun
            // can therefore reuse the density, including for a second solve.
            if(reseed && separateDensity)Seed(marineDensity,Full,noise,true);
            SetDimensions(size);
            if(reseed)
            {
                Seed(field,size,noise,marine,paint,atlas);
                lastPaint=paint;
                lastRevision=revision;
                SeedCount++;
            }
            if(lighting)
            {
                Step(shader.FindKernel("Illuminate"));
                int gather=shader.FindKernel("Gather");
                for(int i=0;i<3;i++)Step(gather);
            }
            lastModel=mode;lastRollPhase=rollPhase;
            lastVolume=volume;lastSun=direction;lastInput=args;lastExtinction=extinction;lastNoise=noise;lastMarine=marine;
            RebuildCount++;
        }
        m.SetTexture("_LightField",separateDensity ? marineDensity : field);
        if(separateDensity)m.SetTexture("_HybridField",field);
        m.SetFloat("_FieldReady",1);
        if(paint && atlas!=null)
            BindPaintDensity(m,paint,atlas,clouds.transform.lossyScale,detailCache,reseed || !hadDetail);
        // A timed rebuild uses identical input. Preserve the matching shaft cache.
        if(benchmarkRebuild)
        {
            if(shaftBuild==RebuildCount-1)shaftBuild=RebuildCount;
        }
        else if(lighting)BindShafts(m,direction);
    }

    // Camera motion and sun rotation do not invalidate density. Paint edits,
    // live graph changes and animation already invalidate the transport seed.
    void BindPaintDensity(Material m,Texture paint,CloudAtlas atlas,Vector3 scale,bool detailCache,bool refresh)
    {
        var box=atlas.DensityBounds;
        var span=Vector3.Scale(box.size,scale);
        // 11.25 MiB, at most 1.5 m per texel on every axis. For larger
        // regions the regular field is already available at no extra cost.
        if(detailCache && span.y>=72 && span.y<=216 && span.x<=384 && span.z<=240 &&
           SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.RHalf))
        {
            if(!paintDetail || !paintDetail.IsCreated())
            {
                Free(paintDetail);
                paintDetail=new RenderTexture(DetailSize.x,DetailSize.y,0,RenderTextureFormat.RHalf,RenderTextureReadWrite.Linear)
                {
                    dimension=TextureDimension.Tex3D,volumeDepth=DetailSize.z,enableRandomWrite=true,
                    filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
                    hideFlags=HideFlags.HideAndDontSave,name="Cloud shadow density"
                };
                refresh=true;
                paintDetail.Create();
            }
            if(paintDetail.IsCreated())
            {
                if(refresh)
                {
                    int k=shader.FindKernel("PaintDetail");
                    SetDimensions(DetailSize);
                    shader.SetMatrix("_VolumeToWorld",lastVolume);
                    shader.SetFloat("_Scale",lastInput.x);
                    shader.SetFloat("_RollPhase",lastRollPhase);
                    shader.SetVector("_DetailOrigin",box.min);
                    shader.SetVector("_DetailSpan",box.size);
                    shader.SetTexture(k,"_PaintMask",paint);
                    atlas.BindSeed(shader,k);
                    shader.SetTexture(k,"_NubisNoiseTex",lastNoise);
                    shader.SetTexture(k,"_DetailResult",paintDetail);
                    shader.Dispatch(k,DetailSize.x/8,DetailSize.y/4,DetailSize.z/8);
                }
                DetailReady=true;
            }
        }
        if(!DetailReady)box=new Bounds(Vector3.zero,Vector3.one);
        var sizeOS=box.size;
        m.SetVector("_PaintLightOrigin",box.min);
        m.SetVector("_PaintLightInvSize",new Vector3(1/sizeOS.x,1/sizeOS.y,1/sizeOS.z));
        m.SetTexture("_PaintLightDensity",DetailReady ? paintDetail : field);
    }

    void SetDimensions(Vector3Int n) =>
        shader.SetVector("_InvSize",new Vector3(1f/n.x,1f/n.y,1f/n.z));

    // One low-resolution occupancy map per density field. Camera and light
    // rotations do not invalidate the contents of the extinction channel.
    public void BindActiveCells(Material m,bool enabled)
    {
        m.SetFloat("_ActiveReady",0);
        if(!enabled || !shader || !field || !field.IsCreated() ||
           !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.RHalf))return;
        var n=new Vector3Int(size.x/4,size.y/4,size.z/4);
        if(!activeCells || !activeCells.IsCreated() || activeCells.width!=n.x ||
           activeCells.height!=n.y || activeCells.volumeDepth!=n.z)
        {
            Free(activeCells);
            activeCells=new RenderTexture(n.x,n.y,0,RenderTextureFormat.RHalf,RenderTextureReadWrite.Linear)
            {
                name="Showcase occupied cloud cells",dimension=TextureDimension.Tex3D,
                volumeDepth=n.z,enableRandomWrite=true,filterMode=FilterMode.Bilinear,
                wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave
            };
            if(!activeCells.Create())return;
            activeSeed=-1;
        }
        if(activeSeed!=SeedCount)
        {
            int kernel=shader.FindKernel("ActiveCells");
            SetDimensions(size);
            shader.SetTexture(kernel,"_Previous",field);
            shader.SetTexture(kernel,"_ActiveResult",activeCells);
            shader.Dispatch(kernel,(n.x+3)/4,(n.y+3)/4,(n.z+3)/4);
            activeSeed=SeedCount;
        }
        m.SetTexture("_ActiveCells",activeCells);
        m.SetVector("_ActiveSize",new Vector4(n.x,n.y,n.z,0));
        m.SetFloat("_ActiveReady",1);
    }

    void Seed(RenderTexture target,Vector3Int n,Texture noise,bool marine,Texture paint=null,CloudAtlas atlas=null)
    {
        SetDimensions(n);
        int seed=shader.FindKernel(paint ? "PaintSeed" : marine ? "MarineSeed" : "Seed");
        if(paint)
        {
            shader.SetTexture(seed,"_PaintMask",paint);
            atlas?.BindSeed(shader,seed);
        }
        shader.SetTexture(seed,"_NubisNoiseTex",noise);
        shader.SetTexture(seed,"_Next",target);
        shader.Dispatch(seed,n.x/8,n.y/4,n.z/8);
    }

    void Step(int kernel)
    {
        shader.SetTexture(kernel,"_Previous",field);
        shader.SetTexture(kernel,"_Next",scratch);
        shader.Dispatch(kernel,size.x/8,size.y/4,size.z/8);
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
        Free(marineDensity); marineDensity=null;
        Free(paintDetail); paintDetail=null;
        Free(activeCells); activeCells=null;activeSeed=-1;
        DetailReady=false;
        Free(field); field=null;
        Free(scratch); scratch=null;
    }
}
