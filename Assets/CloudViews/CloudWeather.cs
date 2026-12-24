using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// StormFront presentation only. Each camera owns its materials, random
// stream and clock. A flash leaves the directional light unchanged.
internal sealed class CloudWeather : ScriptableRenderPass, System.IDisposable
{
    static readonly int StrikeId=Shader.PropertyToID("_WeatherStrike");
    readonly SunsetSeaLighting stage;
    readonly Camera eye;
    readonly CloudWeatherAudio sound;
    readonly int[] bands={0,0,1,2};
    int bandIndex;
    public float ThunderDistance {get;private set;}
    public float LocalRain=>amount*rain.Local;
    public bool AudioActive=>sound.Active;
    public bool NoTarget {get;private set;}
    readonly System.Random random=new();
    readonly CloudRain rain;
    readonly Material veil;
    readonly Vector4[] hits=new Vector4[24*18];
    CloudLightning bolt;
    ComputeShader probe;
    ComputeBuffer candidates;
    Vector3 source,contact;
    float time,remaining,age=1,peak,echo;
    bool automatic,pending,ready;
    bool visible;
    float amount;
    int request;
    public float Flash {get; private set;}
    float Range(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());

    public CloudWeather(SunsetSeaLighting stage,Camera eye)
    {
        this.stage=stage;
        this.eye=eye;
        sound=new CloudWeatherAudio(stage.transform);
        if(SystemInfo.supportsComputeShaders)probe=Resources.Load<ComputeShader>("CloudStrike");
        rain=new CloudRain();
        var shader=Resources.Load<Shader>("CloudRainVeil");
        if(shader && shader.isSupported)
        {
            veil=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
            veil.SetTexture("_RainField",Texture2D.blackTexture);
            veil.SetTexture("_NubisNoiseTex",stage.Medium.GetTexture("_NubisNoiseTex"));
        }
        renderPassEvent=RenderPassEvent.AfterRenderingTransparents;
        ConfigureInput(ScriptableRenderPassInput.Depth);
        RenderPipelineManager.beginCameraRendering+=Enqueue;
    }

    void Probe(bool manual)
    {
        candidates??=new ComputeBuffer(hits.Length,sizeof(float)*4);
        int kernel=probe.FindKernel("Strike");
        probe.SetTexture(kernel,"_NubisNoiseTex",stage.Medium.GetTexture("_NubisNoiseTex"));
        probe.SetVector("_Jitter",new Vector4(Range(0,1),Range(0,1),0,0));
        var tr=eye.transform;
        float half=Mathf.Tan(.5f*eye.fieldOfView*Mathf.Deg2Rad);
        Vector3 right=tr.right*(half*eye.aspect), up=tr.up*half;
        probe.SetVector("_Eye",tr.position);
        probe.SetVector("_BottomLeft",tr.forward-right-up);
        probe.SetVector("_Across",right*2);
        probe.SetVector("_Up",up*2);
        probe.SetBuffer(kernel,"_Candidates",candidates);
        probe.Dispatch(kernel,3,3,1);

        // A trial strike is immediate, even while paused. Scheduled strikes
        // never wait on the GPU on platforms with asynchronous readback.
        if(manual || !SystemInfo.supportsAsyncGPUReadback)
        {
            candidates.GetData(hits);
            Strike();
            return;
        }
        pending=true;
        int id=++request;
        AsyncGPUReadback.Request(candidates,result=>{
            if(id!=request)return;
            pending=false;
            if(!result.hasError){result.GetData<Vector4>().CopyTo(hits);ready=true;}
            else remaining=1;
        });
    }

    // The tower covers more pixels than the shallow cloud base. Draw from
    // shuffled height bands instead of repeatedly targeting the upper screen.
    float StormHeight()
    {
        if(bandIndex==0)
        {
            for(int i=bands.Length-1;i>0;i--)
            {
                int j=random.Next(i+1);
                (bands[i],bands[j])=(bands[j],bands[i]);
            }
        }
        int band=bands[bandIndex];
        bandIndex=(bandIndex+1)%bands.Length;
        return band==0 ? Range(38,56) : band==1 ? Range(72,98) : Range(121,157);
    }
    bool Anchor(out Vector3 target)
    {
        target=default;
        float x=Range(.28f,.79f);
        float y=StormHeight();
        float best=float.MaxValue;
        foreach(var h in hits)
        {
            if(h.w<=0)continue;
            Vector3 v=eye.WorldToViewportPoint(h);
            if(v.z<12 || v.x<.08f || v.x>.94f || v.y<.04f || v.y>.98f)continue;
            float delta=Mathf.Abs(h.y-y)*.022f;
            float score=Mathf.Abs(v.x-x)+delta+.04f*(1-h.w);
            if(score>=best)continue;
            best=score;
            target=h;
        }
        return best<float.MaxValue;
    }

    void Strike()
    {
        remaining=Range(.62f,1.38f);
        NoTarget=!Anchor(out source);
        if(NoTarget){age=1;ThunderDistance=0;return;}
        Vector3 right=Vector3.ProjectOnPlane(eye.transform.right,Vector3.up).normalized;
        contact=source+right*(Mathf.Clamp(source.y*.37f,8,32)*Range(-1,1));
        contact.y=0;
        if(Physics.Raycast(contact+Vector3.up*500,Vector3.down,out var hit,700,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            contact.y=hit.point.y-1;
        bolt??=new CloudLightning(random);
        bolt.Build(source,contact,right);
        age=0;
        peak=Range(.95f,1.28f);
        echo=Range(.12f,.21f);
        Vector3 point=bolt.ClosestPoint(eye.transform.position);
        ThunderDistance=Vector3.Distance(eye.transform.position,point);
        if(stage.WeatherSound)sound.Strike(point,ThunderDistance,peak);
    }

    void CancelProbe()
    {
        request++;
        pending=ready=false;
    }

    public void Tick(bool allowed,bool paused,bool manual)
    {
        visible=false;
        if(!allowed)
        {
            if(Flash>0)stage.Medium.SetVector(StrikeId,Vector4.zero);
            sound.Silence();
            return;
        }
        float dt=paused ? 0 : Time.deltaTime;
        time+=dt;
        age+=dt;
        var m=stage.Medium;
        float density=m.GetFloat("_Density"), coverage=m.GetFloat("_Coverage");
        if(density<=0 || coverage<=0 || !probe)
        {
            CancelProbe();
            if(Flash>0)m.SetVector(StrikeId,Vector4.zero);
            age=1;
            Flash=ThunderDistance=0;
            NoTarget=manual;
            amount=0;
            sound.Silence();
            rain.Clear();
            return;
        }
        if(automatic!=stage.LightningEnabled)
        {
            automatic=stage.LightningEnabled;
            remaining=Range(.24f,.46f);
            if(!automatic)age=1;
            CancelProbe();
        }
        if(automatic && !paused)remaining-=dt/stage.LightningInterval;
        bool trial=manual || (automatic && !paused && !ready && !pending && remaining<=0);
        amount=stage.RainEnabled?stage.RainAmount:0;
        if(trial || amount>0)
        {
            Vector4 wind=m.GetVector("_CloudWindPhase");
            var cloud=new Vector4(coverage,m.GetFloat("_CloudSculpt"),Mathf.Min(750,eye.farClipPlane),density);
            probe.SetVector("_Wind",wind);
            probe.SetVector("_Cloud",cloud);
            probe.SetMatrix("_ToVolume",stage.clouds.worldToLocalMatrix);
            if(amount>0 && !rain.UpdateMap(probe,veil,stage.clouds.bounds,eye.transform.position,
                cloud,wind,m.GetTexture("_NubisNoiseTex"),time))amount=0;
        }
        if(stage.WeatherSound)sound.Tick(paused,amount,rain.Local,rain.Distant);
        else sound.Silence();
        if(manual){CancelProbe();Probe(true);}
        else if(automatic && !paused)
        {
            if(ready){ready=false;Strike();}
            else if(trial)Probe(false);
        }
        float old=Flash;
        // A fast return stroke, a weaker second pulse and a short afterglow.
        float delay=age-echo;
        Flash=age>=.60f?0:peak*(Mathf.Exp(-age*12)+.52f*Mathf.Exp(-Mathf.Abs(delay)*23));
        var strike=new Vector4(source.x,source.y,source.z,Flash);
        if(Flash>0 || old>0)stage.Medium.SetVector(StrikeId,strike);

        if(amount<=0 && Flash<=0)return;
        visible=true;
        if(veil)
        {
            float sky=stage.Phase==2?.22f:stage.Phase==1?.56f:1;
            veil.SetVector("_Weather",new Vector4(time,amount,sky,stage.clouds.bounds.max.y));
            veil.SetVector("_Strike",strike);
            veil.SetVector("_Contact",contact);
        }
    }

    // Record per render, including explicit camera requests for snapshots.
    // This also prevents the effect from leaking into Scene view or other cameras.
    void Enqueue(ScriptableRenderContext context,Camera camera)
    {
        if(camera==eye && visible)camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
    }
    sealed class PassData { public CloudWeather weather; }
    public override void RecordRenderGraph(RenderGraph graph,ContextContainer frameData)
    {
        var resources=frameData.Get<UniversalResourceData>();
        using var builder=graph.AddRasterRenderPass<PassData>("Cloud weather",out var data);
        data.weather=this;
        builder.SetRenderAttachment(resources.activeColorTexture,0,AccessFlags.Write);
        if(resources.activeDepthTexture.IsValid())
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture,AccessFlags.Read);
        if(resources.cameraDepthTexture.IsValid() && resources.cameraDepthTexture!=resources.activeDepthTexture)
            builder.UseTexture(resources.cameraDepthTexture,AccessFlags.Read);
        builder.SetRenderFunc(static (PassData data,RasterGraphContext context)=>data.weather.Draw(context.cmd));
    }
    void Draw(RasterCommandBuffer cmd)
    {
        if(veil)cmd.DrawProcedural(Matrix4x4.identity,veil,0,MeshTopology.Triangles,3);
        if(Flash>0)bolt.Draw(cmd,Flash);
        rain.Draw(cmd,time,amount,Flash);
    }
    public void Dispose()
    {
        RenderPipelineManager.beginCameraRendering-=Enqueue;
        request++;
        if(stage && stage.clouds && stage.Medium)stage.Medium.SetVector(StrikeId,Vector4.zero);
        sound.Dispose();
        rain.Dispose();
        if(veil)Object.Destroy(veil);
        candidates?.Dispose();
        bolt?.Dispose();
    }
}
