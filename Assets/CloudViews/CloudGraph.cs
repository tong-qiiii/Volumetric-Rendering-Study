using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

[Serializable]
public sealed class CloudBlock
{
    public int id,kind,shape,phase;
    public string title,code;
    public Vector2 position;
}

// Edges point upstream. The three socket types make cycles impossible.
// Unconnected blocks are scratch work and never affect the rendered cloud.
[Serializable]
public sealed class CloudGraph
{
    public List<CloudBlock> blocks=new();
    public int output;
    // Provenance only. The code and connections, never this label, determine
    // which terms are evaluated. Zero identifies a legacy free-form graph.
    public int presetMode;
    public float g=.56f;

    public static CloudGraph Clone(CloudGraph graph)=>
        JsonUtility.FromJson<CloudGraph>(JsonUtility.ToJson(graph));

    public static CloudBlock[] Templates()
    {
        CloudBlock Block(int kind,string title,string code)=>new(){kind=kind,title=title,code=code};
        return new[]{
            Block(0,"蓬松积云",@"float roughness = slider(1.5,0,3,0.01);
float edge = slider(0.21,0,0.6,0.01);
float d = mask + (noise-0.5)*roughness;
return smoothstep(edge,0.64,d);"),
            Block(0,"平坦云底",@"float baseY = slider(0.32,0,0.8,0.01);
float fade = slider(0.11,0.01,0.5,0.01);
float roughness = slider(1.1,0,3,0.01);
float d = mask + (noise-0.5)*roughness;
return smoothstep(0.16,0.55,d)
     * smoothstep(baseY,baseY+fade,h);"),
            Block(0,"薄雾云带",@"float taper = slider(3,0.5,8,0.1);
float mist = slider(1,0,3,0.01);
float layer = 1 - abs(2*h - 1);
return mask * pow(layer,taper)
     * noise * mist;"),
            Block(1,"HG 相函数","return hg(mu, g);"),
            Block(1,"双瓣 HG",@"float backG = slider(-0.3,-0.95,0,0.01);
float mixWeight = slider(0.28,0,1,0.01);
return lerp(hg(mu,g),hg(mu,backG),
            mixWeight);"),
            Block(1,"HG-Draine",Droplets),
            Block(1,"各向同性","return 1;"),
            Block(2,"单次散射",Scattering(CloudLightingModel.SingleMie)),
            Block(2,"四阶近似",Scattering(CloudLightingModel.Octaves)),
            Block(2,"Beer-Powder",Scattering(CloudLightingModel.BeerPowder)),
            Block(2,"三维光场",Scattering(CloudLightingModel.LightVolume)),
            Block(2,"混合散射",Scattering(CloudLightingModel.Hybrid))
        };
    }
    const string Diameter="float droplet = slider(10,5,50,1);\n";
    const string Droplets=Diameter+"return mie(mu,droplet);";
    public static CloudGraph Default()
    {
        var all=Templates();
        var shape=all[0]; shape.id=1; shape.position=new(32,16);
        var phase=all[3]; phase.id=2; phase.position=new(32,152);
        var scatter=all[10]; scatter.id=3; scatter.position=new(272,66);
        scatter.shape=1; scatter.phase=2;
        return new CloudGraph{blocks=new(){shape,phase,scatter},output=3};
    }
    // Each call builds a new editable graph. Never expose a shared mutable
    // prototype to the editor, including when two clouds start with one preset.
    public static CloudGraph Preset(int mode)
    {
        int index=CloudMethods.Index(mode);
        if(index<0)throw new ArgumentOutOfRangeException(nameof(mode));
        var graph=Default();
        graph.presetMode=mode;
        var phase=graph.blocks[1];
        var scatter=graph.OutputBlock;
        phase.title="HG-Draine";
        phase.code=index==1 || index==4
            ?Diameter+@"float falloff = slider(0.45,0.05,1,0.01);
float scale = pow(falloff,order);
return mieScale(mu,droplet,scale);"
            :Droplets;
        scatter.title=CloudMethods.Label(mode);
        scatter.code=Scattering((CloudLightingModel)mode);
        return graph;
    }
    // The palette swaps the scattering block alone. The preset rail also
    // selects its matching phase function. Both use the same source text.
    static string Scattering(CloudLightingModel mode)=>mode switch
        {
            CloudLightingModel.SingleMie=>
                "float directGain = slider(1,0,3,0.01);\nreturn directGain * phase * beer(tau);",
            CloudLightingModel.Octaves=>
                @"float extinctionScale =
    slider(0.6,0.25,1,0.01);
float octaveGain =
    slider(0.45,0.05,1,0.01);
float e = pow(extinctionScale,order);
float s = pow(octaveGain,order);
return (s/e) * phase * beer(tau*e);",
            CloudLightingModel.BeerPowder=>
                @"float powderMix = slider(1,0,1,0.01);
float back = (0.5 - 0.5*mu)*powderMix;
float gain = lerp(1,powder(tau),back);
return phase * beer(tau) * gain;",
            CloudLightingModel.LightVolume=>
                @"float directGain = slider(1,0,3,0.01);
float bounce = slider(1,0,3,0.01);
return directGain * phase * beer(tau)
     + bounce * fill;",
            CloudLightingModel.Hybrid=>
                @"float sunCut = slider(0.82,0,1,0.01);
float shadowMix = slider(0.68,0,0.78,0.01);
float octaveGain =
    slider(0.45,0.05,1,0.01);
float shade = smoothstep(0.25,2.8,tau);
float sun = smoothstep(0.45,0.97,mu);
float w = (0.22 + shadowMix*shade)
        * confidence * (1 - sunCut*sun);
if (order == 0)
    return phase*beer(tau) + w*fill;
float e = pow(0.6,order);
float s = pow(octaveGain,order);
return (1-w) * (s/e) * phase
       * beer(tau*e);",
            _=>throw new ArgumentOutOfRangeException(nameof(mode))
        };
    public CloudBlock OutputBlock=>blocks?.Find(b=>b.id==output && b.kind==2);

    CloudBlock Need(int id,int type,string name)
    {
        var block=blocks.Find(b=>b.id==id);
        if(id<=0 || block==null || block.kind!=type)
            throw new FormatException("请连接"+name);
        return block;
    }
    // Only the three connected sources can change the picture. A drag, a
    // rename, or an unused alternative must not schedule another bake.
    public (int,int,int,string,string,string,float) Signature()
    {
        var s=OutputBlock;
        int shape=s?.shape??0,phase=s?.phase??0;
        return (output,shape,phase,blocks.Find(b=>b.id==shape)?.code,
            blocks.Find(b=>b.id==phase)?.code,s?.code,g);
    }
    public CloudBake Bake(CloudBake previous=null,CancellationToken cancel=default)
    {
        if(blocks==null || blocks.Count>48 || !float.IsFinite(g) || Mathf.Abs(g)>.95f)
            throw new FormatException("请检查积木数（最多 48 块）与 g 的范围");
        var ids=new HashSet<int>();
        foreach(var b in blocks)
            if(b==null || b.kind<0 || b.kind>2 || b.id<=0 || !ids.Add(b.id) ||
               b.code==null || b.code.Length>4096 || string.IsNullOrEmpty(b.title) ||
               !float.IsFinite(b.position.x) || !float.IsFinite(b.position.y))
                throw new FormatException("积木编号、类型或坐标无效");
        var s=Need(output,2,"散射积木到最终输出");
        var shape=Need(s.shape,0,"「"+s.title+"」的塑形输入");
        var phase=Need(s.phase,1,"「"+s.title+"」的相函数输入");
        if(previous!=null && previous.Matches(shape.code,phase.code,s.code,g))return previous;
        return new CloudBake(shape,phase,s,g,previous,cancel);
    }
}

// Two small 3D tables per distinct applied graph. Only bake on edits, never
// interpret source text or allocate managed objects in a shader sampling loop.
public sealed class CloudBake
{
    public const int N=32,H=16,M=96,T=48,F=12,Space=24,Bins=6;
    public readonly ushort[] shape,scatter,spatial;
    public readonly CloudFormula.Field field;
    public readonly bool needsField,multiple,confidence;
    // Low three bits travel with the atlas slot in the owner texture.
    public int Flags=>(needsField?1:0) | (multiple?2:0) | (confidence?4:0);
    readonly string formSource,phaseSource,lightSource;
    readonly float anisotropy;
    // Share immutable lookup tables, never the editable blocks. There are
    // only five stock light tables even with all scene shapes in one view.
    internal CloudBake(CloudBake form,CloudBake lighting)
    {
        formSource=form.formSource;shape=form.shape;spatial=form.spatial;field=form.field;
        phaseSource=lighting.phaseSource;lightSource=lighting.lightSource;
        anisotropy=lighting.anisotropy;scatter=lighting.scatter;
        needsField=lighting.needsField;multiple=lighting.multiple;confidence=lighting.confidence;
    }
    public bool Matches(string form,string phase,string light,float g)=>
        formSource==form && phaseSource==phase && lightSource==light && anisotropy==g;
    static ushort Pack(float value,float max)
    {
        if(!float.IsFinite(value))throw new ArithmeticException("结果不是有限值");
        return Mathf.FloatToHalf(Mathf.Clamp(value,0,max));
    }
    // XYZ use a local volume. Tiling mask/noise on its XY axes preserves the
    // live brush and animated noise, even for nonseparable shape expressions.
    // Avoid interpreting the same formula 36 times when neither is read.
    static ushort[] BakeSpace(CloudFormula f,CancellationToken cancel)
    {
        const int side=Space*Bins;
        var data=new ushort[side*side*Space];
        bool mask=f.Reads(0),noise=f.Reads(1);
        for(int iz=0;iz<Space;iz++)
        for(int j=0;j<Bins;j++)
        {
            cancel.ThrowIfCancellationRequested();
            int start=iz*side*side+j*side*Space;
            if(!noise && j>0){Array.Copy(data,start-j*side*Space,data,start,side*Space);continue;}
            for(int iy=0;iy<Space;iy++)
            for(int i=0;i<Bins;i++)
            {
                int pos=start+iy*side+i*Space;
                if(!mask && i>0){Array.Copy(data,pos-i*Space,data,pos,Space);continue;}
                float h=iy/(Space-1f);
                for(int ix=0;ix<Space;ix++)
                    data[pos+ix]=Pack(f.Evaluate(i/(Bins-1f),j/(Bins-1f),h,
                        2*ix/(Space-1f)-1,2*h-1,2*iz/(Space-1f)-1),1);
            }
        }
        return data;
    }
    public CloudBake(CloudBlock form,CloudBlock phase,CloudBlock light,float g,
        CloudBake previous=null,CancellationToken cancel=default)
    {
        formSource=form.code;phaseSource=phase.code;lightSource=light.code;anisotropy=g;
        CloudBlock current=form;
        try
        {
            if(previous!=null && previous.formSource==form.code)
            {shape=previous.shape;spatial=previous.spatial;field=previous.field;}
            else
            {
                var density=CloudFormula.Compile(form.code,"mask","noise","h","x","y","z");
                field=density.field;
                if(field.direct)
                    shape=Array.Empty<ushort>();
                else if(density.Reads(3) || density.Reads(5))
                    spatial=BakeSpace(density,cancel);
                else
                {
                    shape=new ushort[N*N*H];
                    for(int k=0,i=0;k<H;k++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        float h=k/(H-1f);
                        for(int j=0;j<N;j++)
                        for(int x=0;x<N;x++)
                            shape[i++]=Pack(density.Evaluate(x/(N-1f),j/(N-1f),h,0,2*h-1),1);
                    }
                }
            }
            if(previous!=null && previous.anisotropy==g && previous.phaseSource==phase.code &&
               previous.lightSource==light.code)
            {
                scatter=previous.scatter;needsField=previous.needsField;
                multiple=previous.multiple;confidence=previous.confidence;
                return;
            }
            current=phase;
            var lobe=CloudFormula.Compile(phase.code,"mu","g","order");
            current=light;
            var source=CloudFormula.Compile(light.code,"phase","tau","mu","fill","order","confidence");
            multiple=source.Reads(4);
            confidence=source.Reads(5);
            bool readsFill=source.Reads(3);
            needsField=confidence || readsFill;
            // RGBA are the four independently integrated source terms. F uses
            // two adjacent tiles at confidence 0 and 1. The stock blend is
            // affine in confidence, so linear interpolation recovers it.
            scatter=new ushort[4*M*T*F*(confidence?2:1)];
            // Concentrate samples at both angular peaks and at small optical depths.
            for(int endpoint=0;endpoint<=(confidence?1:0);endpoint++)
            for(int order=0;order<(multiple?4:1);order++)
            for(int x=0;x<M;x++)
            {
                cancel.ThrowIfCancellationRequested();
                float a=2*x/(M-1f)-1;
                float mu=a*(2-Mathf.Abs(a));
                current=phase;
                float p=Mathf.Clamp(lobe.Evaluate(mu,g,order),0,4096);
                current=light;
                for(int j=0;j<T;j++)
                {
                    float depth=4*j/(T-1f);
                    for(int k=0;k<(readsFill?F:1);k++)
                    {
                        int index=4*(((endpoint*F+k)*T+j)*M+x)+order;
                        scatter[index]=Pack(source.Evaluate(p,depth*depth,mu,2*k/(F-1f),order,endpoint),128);
                    }
                }
            }
            if(!readsFill)
            {
                int stride=M*T*4;
                for(int endpoint=0;endpoint<=(confidence?1:0);endpoint++)
                for(int k=1;k<F;k++)
                    Array.Copy(scatter,endpoint*F*stride,scatter,(endpoint*F+k)*stride,stride);
            }
        }
        catch(Exception e) when(e is FormatException || e is ArithmeticException)
        {
            throw new FormatException("「"+current.title+"」"+e.Message,e);
        }
    }
}
