using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

// All three consumers (view rays, terrain shadows and light propagation)
// use the same owner map and shape texture. Owner zero means empty space.
public sealed class CloudAtlas : IDisposable
{
    public const int Limit=64;
    // Share only immutable sampled data. Each stroke stores its own preset
    // ID, or its own editable graph after the first commit.
    readonly Dictionary<int,CloudBake> presets=new();
    readonly Dictionary<(int mode,(int shape,bool original,bool detail,bool biome) form),CloudBake> recipes=new();
    readonly Dictionary<(int shape,bool original,bool detail,bool biome),CloudBake> forms=new();
    CloudBake Lighting(int mode)
    {
        if(!presets.TryGetValue(mode,out var result))
            presets.Add(mode,result=CloudGraph.Preset(mode).Bake());
        return result;
    }
    public CloudBake For(CloudSculpture.Stroke stroke)
    {
        if(stroke.custom)return stroke.bake;
        int mode=stroke.presetMode,shapeId=stroke.shapePreset;
        var light=Lighting(mode);
        if(shapeId==0)return light;
        var key=stroke.ShapeKey;
        if(recipes.TryGetValue((mode,key),out var result))return result;
        if(!forms.TryGetValue(key,out var form))
        {
            form=stroke.StockGraph(mode).Bake(light);
            forms.Add(key,form);
        }
        return recipes[(mode,key)]=new CloudBake(form,light);
    }
    const int OwnerWidth=1280;
    readonly List<ushort[]> cache=new(),entries=new(),scalars=new(),cachedScalars=new();
    readonly List<ushort[]> volumes=new(),cachedVolumes=new();
    Texture2D owners;
    Texture3D shape,scatter,spatial;
    int revision=-1;
    int previewIndex=-1;
    CloudBake preview;
    public int Revision {get; private set;}
    // A transient override, kept outside the saved strokes and undo stack.
    public void Preview(int index,CloudBake live)
    {
        if(live==null)index=-1;
        if(previewIndex==index && preview==live)return;
        previewIndex=index;
        preview=live;
        revision=-1;
    }
    float inv;
    public void BindSeed(ComputeShader shader,int kernel)
    {
        shader.SetTexture(kernel,"_PaintOwners",owners);
        shader.SetTexture(kernel,"_PaintShape",shape);
        shader.SetTexture(kernel,"_PaintSpace",spatial);
        shader.SetFloat("_PaintInvCount",inv);
    }
    public bool NeedsField {get; private set;}
    internal Bounds DensityBounds {get; private set;}
    static Texture3D Volume(int w,int h,int depth,string label,TextureFormat format=TextureFormat.RHalf)=>
        new(w,h,depth,format,false){
            name=label,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
    void Pack()
    {
        int count=Math.Max(1,entries.Count);
        int depth=Math.Max(1,volumes.Count*CloudBake.Space);
        bool rebuildSpace=!spatial || spatial.depth!=depth;
        if(rebuildSpace)
        {
            if(spatial)Object.Destroy(spatial);
            int side=volumes.Count>0 ? CloudBake.Space*CloudBake.Bins : 1;
            spatial=Volume(side,side,depth,"Cloud local coordinate fields");
        }
        else rebuildSpace=Changed(volumes,cachedVolumes);
        int scalarDepth=Math.Max(1,scalars.Count)*CloudBake.H;
        bool rebuildShape=!shape || shape.depth!=scalarDepth;
        if(rebuildShape)
        {
            if(shape)Object.Destroy(shape);
            shape=Volume(CloudBake.N,CloudBake.N,scalarDepth,"Cloud shape functions");
        }
        else rebuildShape=Changed(scalars,cachedScalars);
        bool rebuildLight=!scatter || scatter.depth!=count*CloudBake.F*2;
        if(rebuildLight)
        {
            if(scatter)Object.Destroy(scatter);
            // Each slot reserves two sets of Z slices for confidence. Even
            // 64 edited clouds and the five standard slots fit in 2048 slices.
            scatter=Volume(CloudBake.M,CloudBake.T,CloudBake.F*2*count,"Cloud scattering functions",TextureFormat.RGBAHalf);
        }
        else rebuildLight=Changed(entries,cache);
        if(rebuildSpace)Upload(spatial,volumes,cachedVolumes);
        if(rebuildShape)Upload(shape,scalars,cachedScalars);
        if(rebuildLight)Upload(scatter,entries,cache,CloudBake.M*CloudBake.T*CloudBake.F*2*4);
    }
    static void Upload(Texture3D target,List<ushort[]> data,List<ushort[]> cached,int stride=0)
    {
        var fields=target.GetPixelData<ushort>(0);
        cached.Clear();
        int offset=0;
        foreach(var values in data)
        {
            Unity.Collections.NativeArray<ushort>.Copy(values,0,fields,offset,values.Length);
            offset+=stride==0?values.Length:stride;
            cached.Add(values);
        }
        target.Apply(false);
    }
    static bool Changed(List<ushort[]> values,List<ushort[]> cached)
    {
        if(cached.Count!=values.Count)return true;
        for(int i=0;i<values.Count;i++)if(cached[i]!=values[i])return true;
        return false;
    }
    static int Slot(List<ushort[]> list,ushort[] data)
    {
        int i=list.IndexOf(data);
        if(i>=0)return i;
        list.Add(data);
        return list.Count-1;
    }
    public void Bind(Material material,CloudSculpture drawing)
    {
        if(revision==drawing.Revision)return;
        Revision++;
        DensityBounds=drawing.BindCoverage(material,previewIndex,preview);
        int rows=drawing.Items.Count/256+1;
        if(!owners || owners.height<rows)
        {
            if(owners)Object.Destroy(owners);
            owners=new Texture2D(OwnerWidth,rows,TextureFormat.RGBAFloat,false,true){
                name="Cloud graph owners",filterMode=FilterMode.Point,hideFlags=HideFlags.HideAndDontSave};
        }
        entries.Clear();
        scalars.Clear();
        NeedsField=false;
        var pixels=owners.GetPixelData<Vector4>(0);
        pixels[0]=Vector4.zero;
        volumes.Clear();
        for(int i=0;i<drawing.Items.Count;i++)
        {
            var s=drawing.Items[i];
            float density=s.density>0?s.density:1;
            var info=new Vector4(0,0,0,density);
            int id=i+1;
            int idx=(id>>8)*OwnerWidth+(id&255);
            var bake=i==previewIndex?preview:s.strength>0?For(s):null;
            if(bake!=null)
            {
                // Scalar and lighting tables are independent. A slider drag
                // on a native field only changes the small owner texture.
                int slot=Slot(entries,bake.scatter);
                int scalar=bake.spatial==null && !bake.field.direct?Slot(scalars,bake.shape):0;
                info.x=(scalar<<11) | ((slot+1)<<3) | bake.Flags;
                info.y=s.center.y-s.halfSize.y;
                info.z=s.boxed ? 1/(2*s.halfSize.y) : 0;
                var field=bake.field;
                if(bake.spatial!=null || field.kind>0)
                {
                    var local=Matrix4x4.TRS(s.center,Quaternion.Euler(0,-s.rotation,0),s.halfSize).inverse;
                    info.y=id;
                    info.z=bake.spatial==null?0:-(Slot(volumes,bake.spatial)+1);
                    for(int row=0;row<3;row++)pixels[idx+256*(row+1)]=local.GetRow(row);
                    if(field.kind>0)
                    {
                        info.z-=1024;
                        int flags=field.kind | (field.second?16:0) | (field.direct?32:0) | (field.noise?64:0);
                        if(field.kind>=7)
                        {
                            // Two stable offsets in the unused upper bits of one float.
                            // The original stamp survives moves, undo and owner renumbering.
                            var p=s.points[0];
                            float seed=CloudTerrain.Sample(Mathf.RoundToInt(p.x*8),Mathf.RoundToInt(p.z*8),37);
                            flags|=(int)(seed*65536)<<7;
                        }
                        pixels[idx+1024]=new Vector4(field.a,field.b,field.c,flags);
                    }
                }
                NeedsField|=bake.needsField;
            }
            pixels[idx]=info;
        }
        owners.Apply(false);
        Pack();
        inv=entries.Count>0?1f/entries.Count:0;
        material.SetTexture("_PaintOwners",owners);
        material.SetTexture("_PaintShape",shape);
        material.SetTexture("_PaintSpace",spatial);
        material.SetTexture("_PaintScatter",scatter);
        material.SetFloat("_PaintInvCount",inv);
        Shader.SetGlobalTexture("_PaintOwners",owners);
        Shader.SetGlobalTexture("_PaintShape",shape);
        Shader.SetGlobalTexture("_PaintSpace",spatial);
        Shader.SetGlobalFloat("_PaintInvCount",inv);
        revision=drawing.Revision;
    }
    public void Dispose()
    {
        if(Shader.GetGlobalTexture("_PaintOwners")==owners)
        {
            Shader.SetGlobalTexture("_PaintOwners",null);
            Shader.SetGlobalTexture("_PaintShape",null);
            Shader.SetGlobalTexture("_PaintSpace",null);
            Shader.SetGlobalFloat("_PaintInvCount",0);
            Shader.SetGlobalFloat("_PaintRangeCount",0);
        }
        if(owners)Object.Destroy(owners);
        if(shape)Object.Destroy(shape);
        if(spatial)Object.Destroy(spatial);
        if(scatter)Object.Destroy(scatter);
    }
}
