using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Independent of the moving cloud field. One light-space voxel is 1 x 1 x 2 m.
// The orthographic projection covers the ridges around the SunsetSea lookout.
public sealed class RidgeShadowVolume : System.IDisposable
{
    const int Width=512, Height=160, Depth=192;
    readonly List<MeshRenderer> ridges=new List<MeshRenderer>();
    readonly List<MeshFilter> filters=new List<MeshFilter>();
    Scene scene;
    Material depthPass;
    RenderTexture volume;
    Matrix4x4 worldToRidge;
    Vector3 lastDirection;
    int lastGeometry;
    public int Builds { get; private set; }
    public int Casters { get; private set; }
    public RenderTexture Volume => volume;
    public Matrix4x4 WorldToRidge => worldToRidge;

    void FindRidges(Scene target)
    {
        scene=target;
        ridges.Clear();
        filters.Clear();
        foreach(var root in scene.GetRootGameObjects())
        foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if(renderer.name!="Mountain ridge" || !renderer.TryGetComponent<MeshFilter>(out var filter))continue;
            ridges.Add(renderer);
            filters.Add(filter);
        }
    }

    bool Active(int i) => ridges[i] && ridges[i].enabled && ridges[i].gameObject.activeInHierarchy
        && ridges[i].shadowCastingMode!=ShadowCastingMode.Off && filters[i] && filters[i].sharedMesh;

    public void Bind(Material mat, Scene target, Light sun, bool enabled)
    {
        mat.SetFloat("_RidgeReady",0);
        Vector3 direction=-sun.transform.forward;
        if(!enabled || !CloudMethods.UsesField(Mathf.RoundToInt(mat.GetFloat("_CloudLightingMode"))) ||
            direction.y<=0 || direction.y>.99f || sun.intensity<=0 ||
            mat.GetFloat("_FieldReady")<.5f || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf) ||
            !SystemInfo.SupportsBlendingOnRenderTextureFormat(RenderTextureFormat.RHalf))return;
        if(scene!=target)FindRidges(target);
        int geometry=0;
        Casters=0;
        for(int i=0;i<ridges.Count;i++)
        {
            if(!Active(i))continue;
            Casters++;
            unchecked
            {
                geometry=geometry*31+ridges[i].localToWorldMatrix.GetHashCode();
                geometry=geometry*31+filters[i].sharedMesh.GetHashCode();
            }
        }
        if(Casters==0)return;
        if(!depthPass)
        {
            var shader=Resources.Load<Shader>("RidgeDepth");
            if(!shader || !shader.isSupported)return;
            depthPass=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
        }
        if(!volume || !volume.IsCreated() || geometry!=lastGeometry || direction!=lastDirection)
        {
            if(!Build(direction))return;
            lastDirection=direction;
            lastGeometry=geometry;
            Builds++;
        }
        mat.SetMatrix("_WorldToRidge",worldToRidge);
        mat.SetTexture("_RidgeLight",volume);
        mat.SetFloat("_RidgeReady",1);
    }

    bool Build(Vector3 sun)
    {
        var compute=Resources.Load<ComputeShader>("CloudTransport");
        if(!compute)return false;
        if(!volume)
        {
            var format=SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.R8)
                ? RenderTextureFormat.R8 : RenderTextureFormat.RHalf;
            if(!SystemInfo.SupportsRandomWriteOnRenderTextureFormat(format))return false;
            volume=new RenderTexture(Width,Height,0,format,RenderTextureReadWrite.Linear)
            {
                dimension=TextureDimension.Tex3D,volumeDepth=Depth,enableRandomWrite=true,
                filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
                hideFlags=HideFlags.HideAndDontSave,name="Ridge solar visibility"
            };
        }
        if(!volume.IsCreated() && !volume.Create())return false;
        Vector3 side=Vector3.Cross(Vector3.up,sun).normalized;
        Vector3 up=Vector3.Cross(sun,side);
        worldToRidge=Matrix4x4.identity;
        worldToRidge.SetRow(0,new Vector4(side.x,side.y,side.z,0)/Width+new Vector4(0,0,0,.5f));
        worldToRidge.SetRow(1,new Vector4(up.x,up.y,up.z,96)/Height);
        worldToRidge.SetRow(2,new Vector4(sun.x,sun.y,sun.z,96)/(Depth*2));
        depthPass.SetMatrix("_WorldToRidge",worldToRidge);
        var map=RenderTexture.GetTemporary(Width*2,Height*2,0,RenderTextureFormat.RHalf,RenderTextureReadWrite.Linear);
        try
        {
            using(var cmd=new CommandBuffer {name="SunsetSea ridge shadows"})
            {
                cmd.SetRenderTarget(map);
                cmd.ClearRenderTarget(false,true,Color.clear);
                for(int i=0;i<ridges.Count;i++)
                    if(Active(i))cmd.DrawMesh(filters[i].sharedMesh,ridges[i].localToWorldMatrix,depthPass,0,0);
                int kernel=compute.FindKernel("RidgeVisibility");
                cmd.SetComputeTextureParam(compute,kernel,"_RidgeDepth",map);
                cmd.SetComputeTextureParam(compute,kernel,"_RidgeOutput",volume);
                cmd.DispatchCompute(compute,kernel,Width/8,Height/8,Depth/4);
                Graphics.ExecuteCommandBuffer(cmd);
            }
        }
        finally {RenderTexture.ReleaseTemporary(map);}
        return true;
    }

    public void Dispose()
    {
        if(volume)volume.Release();
        if(Application.isPlaying){Object.Destroy(volume);Object.Destroy(depthPass);}
        else {Object.DestroyImmediate(volume);Object.DestroyImmediate(depthPass);}
        volume=null;
        depthPass=null;
    }
}
