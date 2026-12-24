using UnityEngine;
using UnityEngine.Rendering;

// One world-space column map drives the near drops, distant shafts and
// sound. Rebuild at a lower frequency than the cloud march, or immediately
// on a slider change. A paused, stationary view needs no work.
internal sealed class CloudRain : System.IDisposable
{
    const int MaxDrops=24576, Resolution=192;
    static readonly int Rain=Shader.PropertyToID("_Rain");
    readonly Material material;
    readonly Vector2[] levels=new Vector2[1];
    RenderTexture field;
    ComputeBuffer listener;
    Vector4 previousWind,previousCloud,rect;
    Vector3 ear;
    int version;
    bool busy;
    float built=-1;
    public float Local=>levels[0].x;
    public float Distant=>levels[0].y;

    public CloudRain()
    {
        var shader=Resources.Load<Shader>("CloudRain");
        if(shader && shader.isSupported)
            material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
    }

    public void Clear()
    {
        levels[0]=default;
        built=-1;
        version++;
        busy=false;
    }

    public bool UpdateMap(ComputeShader probe,Material veil,Bounds bounds,
                          Vector3 eye,Vector4 cloud,Vector4 wind,Texture noise,float time)
    {
        if(!material || !probe || !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGBHalf))
            return false;
        if(!field || !field.IsCreated())
        {
            if(field)Object.Destroy(field);
            field=new RenderTexture(Resolution,Resolution,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear){
                name="Cloud rain columns",hideFlags=HideFlags.HideAndDontSave,enableRandomWrite=true,
                filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            if(!field.Create())return false;
            listener??=new ComputeBuffer(1,sizeof(float)*2);
            built=-1;
        }
        var window=new Vector4(bounds.min.x,bounds.min.z,1/bounds.size.x,1/bounds.size.z);
        bool changed=cloud!=previousCloud || window!=rect || built<0;
        bool refresh=changed || (wind!=previousWind && time-built>=.18f);
        if(refresh)
        {
            if(changed)Clear();
            rect=window;
            int kernel=probe.FindKernel("Rain");
            probe.SetTexture(kernel,"_NubisNoiseTex",noise);
            probe.SetTexture(kernel,"_RainField",field);
            probe.SetVector("_RainRect",rect);
            probe.SetVector("_Heights",new Vector4(bounds.min.y,bounds.max.y,0,0));
            probe.SetFloat("_Resolution",Resolution);
            probe.Dispatch(kernel,Resolution/8,Resolution/8,1);
            Bind(material);
            if(veil)Bind(veil);
            previousWind=wind;
            previousCloud=cloud;
            built=time;
        }
        if(!busy && (refresh || (eye-ear).sqrMagnitude>1))
        {
            ear=eye;
            int kernel=probe.FindKernel("Listen");
            probe.SetTexture(kernel,"_RainRead",field);
            probe.SetBuffer(kernel,"_Sound",listener);
            probe.SetVector("_RainRect",rect);
            probe.SetVector("_Eye",eye);
            probe.Dispatch(kernel,1,1,1);
            if(SystemInfo.supportsAsyncGPUReadback)
            {
                busy=true;
                int id=version;
                AsyncGPUReadback.Request(listener,result=>{
                    if(id!=version)return;
                    busy=false;
                    if(!result.hasError)levels[0]=result.GetData<Vector2>()[0];
                });
            }
            else listener.GetData(levels);
        }
        return true;
    }

    void Bind(Material target)
    {
        target.SetTexture("_RainField",field);
        target.SetVector("_RainRect",rect);
    }
    public void Draw(RasterCommandBuffer cmd,float time,float amount,float flash)
    {
        if(amount<=0 || !material || !field)return;
        // Outside the footprint by more than the farthest drop: skip the draw.
        Vector2 p=new Vector2(ear.x,ear.z);
        if(p.x<rect.x-24 || p.y<rect.y-24 || p.x>rect.x+1/rect.z+24 || p.y>rect.y+1/rect.w+24)return;
        material.SetVector(Rain,new Vector4(time,amount,flash,0));
        int count=Mathf.CeilToInt(MaxDrops*amount);
        cmd.DrawProcedural(Matrix4x4.identity,material,0,MeshTopology.Triangles,6*count);
    }
    public void Dispose()
    {
        version++;
        listener?.Dispose();
        if(field){field.Release();Object.Destroy(field);}
        if(material)Object.Destroy(material);
    }
}
