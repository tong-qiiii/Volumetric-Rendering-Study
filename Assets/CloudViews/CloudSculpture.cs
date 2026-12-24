using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Attached strokes keep the original cloud's editable box and graph.
// Erasers stay in world space. All gestures replay in painting order.
public sealed class CloudSculpture : IDisposable
{
    [Serializable] public class Stamp
    {
        public Vector3 radii;
        public float heading,strength;
        // One-based target for local erasers. Zero preserves older world-space cuts.
        public int eraseOwner;
        // Old drawings have order zero and retain their original list order.
        // Only attached lobes store the three local axes of the world brush.
        public long order;
        public Vector3[] additionAxes;
        public bool Addition=>additionAxes!=null && additionAxes.Length==3;
        public List<Vector3> points=new();
    }
    [Serializable] public class Stroke : Stamp
    {
        public List<Stamp> lobes=new();
        public Vector3 center,halfSize,originalCenter,originalHalf;
        public float rotation,density=1;
        public bool boxed,custom;
        public int presetMode=(int)CloudLightingModel.LightVolume;
        public int shapePreset;
        // Missing in earlier saves. Keep those clouds' original density
        // functions, even if they share an atlas with newly generated ones.
        public bool naturalContour;
        // Old saves and their customized formulas retain the original tables.
        public bool sceneDetail;
        // CW5 density functions are opt-in per stroke. A missing field keeps
        // the older shape even after a load, a transform, or a preset reset.
        public bool detailedBiome;
        public bool UseOriginalForm=>!naturalContour && shapePreset>CloudShapePresets.Count;
        internal (int shape,bool original,bool detail,bool biome) ShapeKey=>
            (shapePreset,UseOriginalForm,sceneDetail,detailedBiome);
        internal CloudGraph StockGraph(int mode)=>
            CloudShapePresets.Recipe(mode,shapePreset,UseOriginalForm,sceneDetail,detailedBiome);
        public CloudGraph graph;
        [NonSerialized] public CloudBake bake;
        [NonSerialized] public int owner;
        public Stroke Copy()=>(Stroke)MemberwiseClone();
        public void Fit()
        {
            if(boxed || points.Count==0)return;
            // Work in axes aligned with the original brush. For a group,
            // include the exact projected radii of all rotated ellipsoids.
            var toLocal=Quaternion.Euler(0,heading,0);
            var box=new Bounds(toLocal*points[0],Vector3.zero);
            void Include(Stamp part)
            {
                var matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,heading-part.heading,0),part.radii);
                Vector3 pad=Extent(matrix);
                foreach(var p in part.points)
                {
                    Vector3 local=toLocal*p;
                    box.Encapsulate(local-pad);
                    box.Encapsulate(local+pad);
                }
            }
            Include(this);
            if(lobes!=null)foreach(var part in lobes)if(!part.Addition)Include(part);
            center=originalCenter=Quaternion.Inverse(toLocal)*box.center;
            halfSize=originalHalf=box.extents;
            rotation=heading;
            boxed=true;
        }
        public Matrix4x4 Transform
        {
            get
            {
                if(!boxed)return Matrix4x4.identity;
                var stretch=new Vector3(halfSize.x/originalHalf.x,halfSize.y/originalHalf.y,halfSize.z/originalHalf.z);
                return Matrix4x4.TRS(center,Quaternion.Euler(0,-rotation,0),stretch)*
                       Matrix4x4.TRS(originalCenter,Quaternion.Euler(0,-heading,0),Vector3.one).inverse;
            }
        }
    }
    const int FileVersion=5;
    [Serializable] class Drawing
    {
        // Set the version and list only when writing. Missing fields in a
        // damaged file must never deserialize as a valid empty new world.
        public int version;
        public List<Stroke> strokes;
        public bool hasRecipe;
        public CloudSeed recipe;
        public bool hasSun;
        public float azimuth,elevation,intensity,ambient;
        public int phase,mode;
    }
    readonly ComputeShader brush;
    readonly int clearKernel,strokeKernel;
    readonly Vector3 voxel;
    Vector3Int size=new(256,112,256);
    // A conservative list of the regions the brush actually writes, in
    // volume space. The final slot contains the union of any excess strokes.
    // Leave room for the denser mixed map. PaintedCloud stores two vectors per range.
    const int MaxRanges=48;
    readonly Vector4[] ranges=new Vector4[2*MaxRanges];
    readonly int[] rangeOwners=new int[MaxRanges];
    int rangeCount,lastRangeOwner;
    static readonly Dictionary<(int,bool,bool,bool),(string form,string phase,string light,float g)> stockSources=new();
    static bool UsesStockField(Stroke cloud,CloudBake preview)
    {
        const int mode=(int)CloudLightingModel.LightVolume;
        if(cloud==null)return false;
        if(preview==null && !cloud.custom)return cloud.presetMode==mode;
        // Applying a graph marks it custom even when the artist restored
        // the original code. Test the compiled inputs, not the editor flag.
        var bake=preview??cloud.bake;
        if(bake==null || !bake.needsField || bake.multiple)return false;
        var key=cloud.ShapeKey;
        if(!stockSources.TryGetValue(key,out var source))
        {
            var graph=cloud.StockGraph(mode);
            var (_,_,_,form,phase,light,g)=graph.Signature();
            stockSources.Add(key,source=(form,phase,light,g));
        }
        return bake.Matches(source.form,source.phase,source.light,source.g);
    }
    internal Bounds BindCoverage(Material material,int previewIndex,CloudBake preview)
    {
        var lo=Vector3.one;
        var hi=-Vector3.one;
        bool hasStockD=false;
        // Only stock D has both a density cache and single-scale view
        // attenuation. Overlaps with arbitrary graphs need the full grid.
        for(int i=0;i<rangeCount;i++)
        {
            int index=rangeOwners[i]-1;
            var cloud=index>=0?items[index]:null;
            ranges[2*i].w=UsesStockField(cloud,index==previewIndex ? preview : null) ? 1:0;
            hasStockD |= ranges[2*i].w>0;
            lo=Vector3.Min(lo,ranges[2*i]);
            hi=Vector3.Max(hi,ranges[2*i+1]);
        }
        material.SetVectorArray("_PaintRanges",ranges);
        material.SetFloat("_PaintRangeCount",rangeCount);
        Shader.SetGlobalVectorArray("_PaintRanges",ranges);
        Shader.SetGlobalFloat("_PaintRangeCount",rangeCount);
        // Cache the entire shadow-casting region, not just one cloud. Its
        // empty outer texels must stay inside the editable volume.
        if(!hasStockD || Mathf.Min(lo.x,Mathf.Min(lo.y,lo.z))<-.5f ||
           Mathf.Max(hi.x,Mathf.Max(hi.y,hi.z))>.5f)return default;
        return new Bounds((lo+hi)*.5f,hi-lo);
    }
    void IncludeSweep(int owner,Vector3Int start,Vector3Int count)
    {
        bool create=owner!=lastRangeOwner && rangeCount<MaxRanges;
        if(create)rangeCount++;
        if(owner!=lastRangeOwner)rangeOwners[rangeCount-1]=create?owner:0;
        lastRangeOwner=owner;
        int low=2*(rangeCount-1),high=low+1;
        var a=ranges[low];
        var b=ranges[high];
        for(int i=0;i<3;i++)
        {
            // Pad one voxel for the trilinearly filtered mask. Do not use
            // the coarser light field, which can miss thin, moving edges.
            float lo=(start[i]-1f)/size[i]-.5f;
            float hi=(start[i]+count[i]+1f)/size[i]-.5f;
            a[i]=create?lo:Mathf.Min(a[i],lo);
            b[i]=create?hi:Mathf.Max(b[i],hi);
        }
        ranges[low]=a;ranges[high]=b;
    }
    // Each snapshot includes the original generation settings. The editable
    // strokes are authoritative, including erasers and independent graphs.
    readonly Stack<(List<Stroke> strokes,CloudSeed recipe)> history=new(),redo=new();
    (List<Stroke> strokes,CloudSeed recipe) beforePreview;
    List<Stroke> items=new();
    long lastOrder;
    readonly List<(int owner,Stamp part)> replayOrder=new();
    public IReadOnlyList<Stroke> Items=>items;
    public CloudSeed Recipe {get;private set;}
    public event Action<CloudSeed> WorldChanged;
    public bool PreviewingWorld=>beforePreview.strokes!=null;
    readonly Bounds original;
    public Bounds BoundsFor(CloudSeed recipe)=>new(original.center,
        Vector3.Scale(original.size,new Vector3(recipe.MapScale,1,recipe.MapScale)));
    public Bounds Bounds=>BoundsFor(Recipe);
    public Bounds Window {get;private set;}
    public const float Sight=510;
    public const float ClearRadius=320;
    public bool Regional=>Recipe.MapScale>1;
    public readonly RenderTexture Mask;
    public int Revision {get; private set;}
    public bool CanUndo=>!PreviewingWorld && history.Count>0;
    public bool CanRedo=>!PreviewingWorld && redo.Count>0;
    public static string PathName=>Path.Combine(Application.persistentDataPath,"CloudWorld.json");

    public CloudSculpture(Bounds bounds)
    {
        original=Window=bounds;
        voxel=new Vector3(bounds.size.x/size.x,bounds.size.y/size.y,bounds.size.z/size.z);
        brush=UnityEngine.Object.Instantiate(Resources.Load<ComputeShader>("CloudBrush"));
        clearKernel=brush.FindKernel("Clear");
        strokeKernel=brush.FindKernel("Stroke");
        // R/B interpolate the original and added envelopes. G/A hold the
        // low and high parts of the integer owner ID, fetched with Load.
        Mask=new RenderTexture(size.x,size.y,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
        {
            dimension=TextureDimension.Tex3D,volumeDepth=size.z,enableRandomWrite=true,
            filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
            hideFlags=HideFlags.HideAndDontSave,name="Cloud envelope and owner"
        };
        brush.SetVector("_Voxel",voxel);
        ResetMask();
    }
    // Snap to a common multiple of the 3 m brush pitch and both horizontal
    // light-grid pitches. Neither brush samples nor lighting swim as we fly.
    public void Follow(Vector3 p)
    {
        if(!Regional)return;
        var q=Window.center;
        var reach=Bounds.extents-Window.extents;
        float Snap(float x,float c,float origin,float limit)
        {
            if(Mathf.Abs(x-c)<=48)return c;
            float tile=Mathf.Round((x-origin)/72)*72;
            return origin+Mathf.Clamp(tile,-limit,limit);
        }
        var next=new Vector3(Snap(p.x,q.x,original.center.x,reach.x),q.y,
            Snap(p.z,q.z,original.center.z,reach.z));
        if(next==q)return;
        Window=new Bounds(next,Window.size);
        Replay();
    }
    void ResetMask()
    {
        // A 1,152 m window keeps the original texel pitch. The full map
        // lives in strokes and history, never in a map-sized GPU texture.
        int side=Regional?384:256;
        if(side!=size.x || !Mask.IsCreated())
        {
            Mask.Release();
            size=new Vector3Int(side,112,side);
            Window=new Bounds(original.center,Vector3.Scale(voxel,size));
            Mask.width=Mask.volumeDepth=side;
            if(!Mask.Create())throw new InvalidOperationException("Cannot create 3D brush texture.");
            brush.SetTexture(clearKernel,"_Mask",Mask);
            brush.SetTexture(strokeKernel,"_Mask",Mask);
        }
        brush.SetVector("_Origin",Window.min);
        rangeCount=lastRangeOwner=0;
        brush.Dispatch(clearKernel,size.x/8,size.y/4,size.z/8);
        Revision++;
    }
    void RequireCommitted()
    {
        if(PreviewingWorld)throw new InvalidOperationException("请先应用或取消种子预览");
    }
    void Snapshot()
    {
        RequireCommitted();
        history.Push((items,Recipe));
        items=new List<Stroke>(items);
        redo.Clear();
    }
    public Stroke Begin(Vector3 p,Vector3 radii,float angle,float strength,int mode=(int)CloudLightingModel.LightVolume,
        int shapePreset=0,int eraseOwner=0)
    {
        if(shapePreset<0 || shapePreset>CloudShapePresets.LastId)throw new ArgumentOutOfRangeException(nameof(shapePreset));
        Snapshot();
        var s=new Stroke{radii=radii,heading=angle,strength=strength,owner=items.Count+1,order=++lastOrder,
            eraseOwner=strength<0?eraseOwner:0,
            shapePreset=strength>0?shapePreset:0,naturalContour=shapePreset>CloudShapePresets.Count,
            sceneDetail=strength>0 && shapePreset>0,
            presetMode=CloudMethods.Index(mode)>=0?mode:(int)CloudLightingModel.LightVolume};
        items.Add(s);
        Extend(s,p);
        return s;
    }
    public void Extend(Stroke s,Vector3 p)
    {
        RequireCommitted();
        Vector3 from=s.points.Count==0?p:s.points[^1];
        if(s.points.Count!=0 && (p-from).sqrMagnitude<.04f)return;
        s.points.Add(p);
        // Refit the entire freehand path while the stamp is growing. Its
        // local XYZ must be valid even in the very first frame of a drag.
        if(s.shapePreset!=0){s.boxed=false;s.Fit();}
        Sweep(s,s.owner,Matrix4x4.identity,from,p);
    }
    public Stroke Edit(int index)
    {
        Snapshot();
        var s=items[index]=items[index].Copy();
        s.Fit();
        return s;
    }
    public Stroke BeginAddition(int owner,Vector3 world,Vector3 radii,float angle,float strength)
    {
        if(owner<1 || owner>items.Count || items[owner-1].strength<=0)
            throw new ArgumentOutOfRangeException(nameof(owner));
        if(!Valid(world) || !Size(radii) || !float.IsFinite(angle) || !float.IsFinite(strength) || strength<=0)
            throw new ArgumentException("无效的续画笔刷");
        var s=Edit(owner-1);
        // Edit makes a shallow copy. Never append to the list in the undo snapshot.
        s.lobes=s.lobes==null ? new List<Stamp>() : new List<Stamp>(s.lobes);
        var axes=s.Transform.inverse*Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,-angle,0),radii);
        s.lobes.Add(new Stamp{
            radii=radii,heading=angle,strength=strength,order=++lastOrder,
            additionAxes=new Vector3[]{axes.GetColumn(0),axes.GetColumn(1),axes.GetColumn(2)}
        });
        ExtendAddition(s,world);
        return s;
    }
    public void ExtendAddition(Stroke s,Vector3 world)
    {
        RequireCommitted();
        if(s==null || s.owner<1 || s.owner>items.Count || items[s.owner-1]!=s ||
            s.lobes==null || s.lobes.Count==0 || !s.lobes[^1].Addition)
            throw new InvalidOperationException("请先开始续画");
        if(!Valid(world))throw new ArgumentException("无效的续画坐标");
        var part=s.lobes[^1];
        var matrix=s.Transform;
        var p=matrix.inverse.MultiplyPoint3x4(world);
        var from=part.points.Count==0?p:part.points[^1];
        if(part.points.Count!=0 && matrix.MultiplyVector(p-from).sqrMagnitude<.04f)return;
        part.points.Add(p);
        Sweep(part,s.owner,matrix,from,p);
    }
    public void Delete(int index)
    {
        Snapshot();
        items.RemoveAt(index);
        // Owner numbers are array positions. Copy before remapping so undo
        // keeps the original references. A deleted target leaves an inert cut.
        for(int i=index;i<items.Count;i++)
        {
            int id=items[i].eraseOwner;
            if(id<=index)continue;
            var copy=items[i]=items[i].Copy();
            copy.eraseOwner=id==index+1?-1:id-1;
        }
        Replay();
    }
    static Vector3 Extent(Matrix4x4 axes)=>new(
        ((Vector3)axes.GetRow(0)).magnitude,((Vector3)axes.GetRow(1)).magnitude,((Vector3)axes.GetRow(2)).magnitude);
    static Matrix4x4 Axes(Stamp part,Matrix4x4 transform)
    {
        if(!part.Addition)
            return transform*Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,-part.heading,0),part.radii);
        // The inverse of a rotated, nonuniformly scaled box can shear a brush.
        // Preserving all three axes avoids decomposing it into lossy scale/yaw.
        var local=Matrix4x4.identity;
        for(int i=0;i<3;i++)local.SetColumn(i,part.additionAxes[i]);
        return transform*local;
    }
    static Bounds PaintedBounds(Stroke s)
    {
        var pad=Extent(Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,-s.rotation,0),s.halfSize));
        var bounds=new Bounds(s.center,pad*2);
        if(s.lobes!=null)foreach(var part in s.lobes)
        {
            if(!part.Addition)continue;
            var matrix=s.Transform;
            var extra=Extent(Axes(part,matrix));
            foreach(var point in part.points)
            {
                var p=matrix.MultiplyPoint3x4(point);
                bounds.Encapsulate(p-extra);
                bounds.Encapsulate(p+extra);
            }
        }
        return bounds;
    }
    // Capture only the selected object's padded bounds, at the original voxel
    // pitch. This is a transient hit-test source, never an undo snapshot.
    public RenderTexture RememberSurface(int owner,out Bounds bounds)
    {
        var s=items[owner-1].Copy();
        s.Fit();
        var painted=PaintedBounds(s);
        Vector3 pad=painted.extents;
        Vector3 offset=painted.center-Window.min;
        var first=Vector3Int.zero;
        var n=Vector3Int.zero;
        for(int i=0;i<3;i++)
        {
            first[i]=Mathf.Max(0,Mathf.FloorToInt((offset[i]-pad[i])/voxel[i])-2);
            n[i]=Mathf.Min(size[i],Mathf.CeilToInt((offset[i]+pad[i])/voxel[i])+2)-first[i];
        }
        Vector3 span=Vector3.Scale(n,voxel);
        bounds=new Bounds(Window.min+Vector3.Scale(first,voxel)+span*.5f,span);
        var copy=RenderTexture.GetTemporary(new RenderTextureDescriptor(n.x,n.y,RenderTextureFormat.ARGBHalf,0)
        {
            dimension=TextureDimension.Tex3D,volumeDepth=n.z,enableRandomWrite=true,sRGB=false
        });
        copy.filterMode=FilterMode.Bilinear;
        copy.wrapMode=TextureWrapMode.Clamp;
        int kernel=brush.FindKernel("RememberSurface");
        brush.SetTexture(kernel,"_ReadMask",Mask);
        brush.SetTexture(kernel,"_BeforeErase",copy);
        brush.SetInts("_Offset",first.x,first.y,first.z);
        brush.Dispatch(kernel,(n.x+7)/8,(n.y+3)/4,(n.z+7)/8);
        return copy;
    }
    void Sweep(Stamp s,int owner,Matrix4x4 transform,Vector3 from,Vector3 to)
    {
        if(s.eraseOwner<0)return;
        from=transform.MultiplyPoint3x4(from);
        to=transform.MultiplyPoint3x4(to);
        var axes=Axes(s,transform);
        var pad=Extent(axes);
        var lo=Vector3.Min(from,to)-pad-Window.min;
        var hi=Vector3.Max(from,to)+pad-Window.min;
        var start=Vector3Int.zero;
        var count=Vector3Int.zero;
        for(int i=0;i<3;i++)
        {
            start[i]=Mathf.Max(0,Mathf.FloorToInt(lo[i]/voxel[i]));
            count[i]=Mathf.Min(size[i],Mathf.CeilToInt(hi[i]/voxel[i]))-start[i];
            if(count[i]<=0)return;
        }
        // Erasing can only reduce coverage. Replaying a drawing starts
        // from an empty list, so undo, resizing and loading stay in sync.
        if(s.strength>0)IncludeSweep(owner,start,count);
        brush.SetInts("_Offset",start.x,start.y,start.z);
        brush.SetVector("_From",from);
        brush.SetVector("_To",to);
        brush.SetMatrix("_ToBrush",axes.inverse);
        brush.SetFloat("_Owner",owner);
        brush.SetFloat("_EraseOwner",s.eraseOwner);
        brush.SetFloat("_Addition",s.Addition?1:0);
        brush.SetFloat("_Strength",s.strength);
        brush.Dispatch(strokeKernel,(count.x+7)/8,(count.y+3)/4,(count.z+7)/8);
        Revision++;
    }
    public float Pick(Ray ray,float limit)=>Pick(ray,limit,out _);
    public float Pick(Ray ray,float limit,out int index)
    {
        if(Regional)limit=Mathf.Min(limit,Sight/Mathf.Max(.001f,new Vector2(ray.direction.x,ray.direction.z).magnitude));
        int pick=brush.FindKernel("Pick");
        using var output=new ComputeBuffer(2,sizeof(float));
        brush.SetTexture(pick,"_ReadMask",Mask);
        brush.SetBuffer(pick,"_Distance",output);
        brush.SetVector("_RayOrigin",ray.origin);
        brush.SetVector("_RayStep",ray.direction);
        brush.SetFloat("_Limit",limit);
        brush.Dispatch(pick,1,1,1);
        var result=new float[2];
        output.GetData(result);
        index=Mathf.RoundToInt(result[1])-1;
        return result[0];
    }
    // Clear only the clouds. The ground is part of a seeded landscape.
    public void Clear()=>Replace(new List<Stroke>(),Recipe.version>=2?Recipe:default);
    public void Replace(List<Stroke> strokes)=>Replace(strokes,default);
    void Replace(List<Stroke> strokes,CloudSeed recipe)
    {
        RequireCommitted();
        var old=(items,Recipe);
        Restore((new List<Stroke>(strokes),recipe));
        history.Push(old);
        redo.Clear();
    }
    // Install a complete state before modifying any history stacks. A failed
    // replay should leave the previous cloud mask and undo chain intact.
    void Restore((List<Stroke> strokes,CloudSeed recipe) state)
    {
        var old=(items,Recipe);
        (items,Recipe)=state;
        try
        {
            Replay();
            if(!Recipe.Equals(old.Recipe))WorldChanged?.Invoke(Recipe);
        }
        catch
        {
            (items,Recipe)=old;
            Replay();
            WorldChanged?.Invoke(Recipe);
            throw;
        }
    }
    public void PreviewWorld(List<Stroke> strokes,CloudSeed recipe)
    {
        if(!recipe.IsGenerated || !recipe.Valid)throw new ArgumentException("无效的生成参数",nameof(recipe));
        if(strokes==null || strokes.Exists(s=>InvalidGeometry(s) || CloudMethods.Index(s.presetMode)<0 ||
           s.shapePreset<0 || s.shapePreset>CloudShapePresets.LastId || (s.custom && (s.graph==null || s.bake==null))))
            throw new ArgumentException("无效的预览云团",nameof(strokes));
        foreach(var s in strokes)if(s.strength>0)s.Fit();
        var old=(items,Recipe);
        Restore((new List<Stroke>(strokes),recipe));
        if(!PreviewingWorld)beforePreview=old;
    }
    public void CancelWorldPreview()
    {
        if(!PreviewingWorld)return;
        Restore(beforePreview);
        beforePreview=default;
    }
    public void CommitWorldPreview()
    {
        if(!PreviewingWorld)return;
        history.Push(beforePreview);
        beforePreview=default;
        redo.Clear();
    }
    public void Replay()
    {
        ResetMask();
        var window=Window;
        replayOrder.Clear();
        bool hasAdditions=false;
        for(int n=0;n<items.Count;n++)
        {
            var s=items[n];
            s.owner=n+1;
            lastOrder=Math.Max(lastOrder,s.order);
            // Include off-screen orders too, so moving the window after loading
            // cannot place an older cut after the next addition.
            if(s.lobes!=null)foreach(var part in s.lobes)lastOrder=Math.Max(lastOrder,part.order);
            if(Regional && s.boxed && !window.Intersects(PaintedBounds(s)))continue;
            replayOrder.Add((s.owner,s));
            if(s.lobes!=null)foreach(var part in s.lobes)
            {
                if(!part.Addition)continue;
                replayOrder.Add((s.owner,part));
                hasAdditions=true;
            }
        }
        // An addition belongs to its cloud but was painted AFTER existing
        // cuts. Replay in that order so old holes can be filled and cut again.
        if(hasAdditions)replayOrder.Sort((a,b)=>a.part.order==b.part.order ?
            a.owner.CompareTo(b.owner) : a.part.order.CompareTo(b.part.order));
        foreach(var (owner,stamp) in replayOrder)
        {
            var s=items[owner-1];
            var matrix=s.Transform;
            void Paint(Stamp part)
            {
                for(int i=0;i<part.points.Count;i++)
                    Sweep(part,s.owner,matrix,part.points[Math.Max(0,i-1)],part.points[i]);
            }
            Paint(stamp);
            if(stamp==s && s.lobes!=null)foreach(var part in s.lobes)if(!part.Addition)Paint(part);
        }
        replayOrder.Clear();
    }
    public void Undo()
    {
        if(!CanUndo)return;
        var old=(items,Recipe);
        Restore(history.Peek());
        history.Pop();
        redo.Push(old);
    }
    public void Redo()
    {
        if(!CanRedo)return;
        var old=(items,Recipe);
        Restore(redo.Peek());
        redo.Pop();
        history.Push(old);
    }
    public void Save(SunsetSeaLighting stage=null)=>Write(PathName,stage);
    public void Write(string path,SunsetSeaLighting stage=null)
    {
        RequireCommitted();
        var data=new Drawing{version=FileVersion,strokes=items,hasRecipe=Recipe.IsGenerated,recipe=Recipe};
        if(stage)
        {
            data.hasSun=true;
            data.azimuth=stage.Azimuth; data.elevation=stage.Elevation;
            data.intensity=stage.sun.intensity; data.phase=stage.Phase;
            data.ambient=stage.Medium.GetFloat("_AmbientStrength");
            data.mode=stage.Mode;
        }
        File.WriteAllText(path+".tmp",JsonUtility.ToJson(data));
        if(File.Exists(path))File.Replace(path+".tmp",path,null);
        else File.Move(path+".tmp",path);
    }
    public void Load(SunsetSeaLighting stage=null)=>Read(PathName,stage);
    static bool Valid(Vector3 v)=>float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    static bool Size(Vector3 v)=>Valid(v) && v.x>0 && v.y>0 && v.z>0;
    static bool Invalid(Stamp s)=>s==null || s.points==null || s.points.Count==0 ||
        s.points.Exists(p=>!Valid(p)) || !Size(s.radii) || !float.IsFinite(s.heading) || !float.IsFinite(s.strength) ||
        s.order<0 || s.order==long.MaxValue || (s.additionAxes!=null && s.additionAxes.Length!=0 &&
        (!s.Addition || s is Stroke || s.order==0 || s.strength<=0 || s.eraseOwner!=0 ||
         Array.Exists(s.additionAxes,v=>!Valid(v)) || Axes(s,Matrix4x4.identity).determinant<=0));
    static bool InvalidGeometry(Stroke s)=>Invalid(s) || !float.IsFinite(s.density) ||
        (s.lobes!=null && s.lobes.Exists(Invalid)) ||
        (s.boxed && (!Size(s.halfSize) || !Size(s.originalHalf) || !Valid(s.center) ||
                     !Valid(s.originalCenter) || !float.IsFinite(s.rotation)));
    public void Read(string path,SunsetSeaLighting stage=null)
    {
        RequireCommitted();
        var data=JsonUtility.FromJson<Drawing>(File.ReadAllText(path));
        if(data==null || data.version<1 || data.version>FileVersion || data.strokes==null ||
            data.strokes.Exists(InvalidGeometry))
            throw new InvalidDataException("无效的云形存档");
        if(data.version<5)data.recipe=default;
        else if(data.hasRecipe ? !data.recipe.IsGenerated || !data.recipe.Valid : !data.recipe.Equals(default(CloudSeed)))
            throw new InvalidDataException("无效的云场生成参数");
        // Reject a broken graph before changing any live state.
        int count=0;
        // Legacy ordinary clouds followed the saved scene mode. Capture it
        // once during migration so future defaults cannot alter those clouds.
        int fallback=CloudMethods.Index(data.mode)>=0?data.mode:(int)CloudLightingModel.LightVolume;
        foreach(var s in data.strokes)
        {
            if(data.version<3)s.presetMode=fallback;
            if(data.version<4)s.shapePreset=0;
            if(s.shapePreset<0 || s.shapePreset>CloudShapePresets.LastId)
                throw new InvalidDataException("未知的云体塑形预设");
            if(s.shapePreset!=0)s.Fit();
            if(CloudMethods.Index(s.presetMode)<0)
                throw new InvalidDataException("未知的云团渲染方案");
            if(!s.custom)
            {
                if(s.graph?.blocks?.Count>0)s.graph.Bake();
                else s.graph=null;
                continue;
            }
            if(s.graph==null || s.strength<=0 || ++count>CloudAtlas.Limit)
                throw new InvalidDataException("存档中的蓝图数量或归属无效");
            s.Fit();
            s.bake=s.graph.Bake();
        }
        if(data.hasSun && (!float.IsFinite(data.azimuth) || !float.IsFinite(data.elevation) ||
           !float.IsFinite(data.intensity) || !float.IsFinite(data.ambient)))
            throw new InvalidDataException("光源参数无效");
        Replace(data.strokes,data.recipe);
        if(stage && data.hasSun)
        {
            stage.SetPhase(data.phase);
            stage.SetSun(data.azimuth,data.elevation,data.intensity);
            stage.Medium.SetFloat("_AmbientStrength",Mathf.Clamp01(data.ambient));
            if(CloudMethods.Index(data.mode)>=0)stage.SetMode(data.mode);
        }
    }
    public void Dispose()
    {
        Mask.Release();
        UnityEngine.Object.Destroy(Mask);
        UnityEngine.Object.Destroy(brush);
    }
}
