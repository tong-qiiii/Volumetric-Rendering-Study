using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public sealed class SunsetAerialFeature : ScriptableRendererFeature
{
    public Shader compositeShader;
    Material material;
    AerialPass pass;

    public override void Create()
    {
        CoreUtils.Destroy(material);
        if(compositeShader) material=CoreUtils.CreateEngineMaterial(compositeShader);
        pass=new AerialPass { renderPassEvent=RenderPassEvent.BeforeRenderingTransparents };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer,ref RenderingData renderingData)
    {
        var camera=renderingData.cameraData.camera;
        if(!camera.TryGetComponent<SunsetAerialPerspective>(out var marker) || !marker.lighting || !material) return;
        var cloud=marker.lighting.clouds.sharedMaterial;
        if(!cloud || cloud.GetFloat("_AerialMode")<1.5f) return;
        pass.Setup(material,cloud);
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing) { CoreUtils.Destroy(material); }

    sealed class AerialPass : ScriptableRenderPass
    {
        Material material;
        static readonly string[] Floats={"_AerialDensity","_AerialStart","_AerialScaleHeight"};
        static readonly string[] Vectors={"_AerialExtinctionRGB","_AerialSunDirection"};
        static readonly string[] Colors={"_AerialHorizon","_AerialZenith","_AerialSunColor"};
        public void Setup(Material target,Material source)
        {
            material=target;
            material.SetFloat("_SkyViewBlend",source.GetFloat("_SkyViewBlend"));
            material.SetTexture("_SkyViewTex",source.GetTexture("_SkyViewTex"));
            foreach(var name in Floats)material.SetFloat(name,source.GetFloat(name));
            foreach(var name in Vectors)material.SetVector(name,source.GetVector(name));
            foreach(var name in Colors)material.SetColor(name,source.GetColor(name));
            ConfigureInput(ScriptableRenderPassInput.Depth);
            requiresIntermediateTexture=true;
        }
        sealed class Data { public TextureHandle source; public Material material; }
        public override void RecordRenderGraph(RenderGraph graph,ContextContainer frameData)
        {
            var resources=frameData.Get<UniversalResourceData>();
            if(resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;
            var source=resources.activeColorTexture;
            var descriptor=graph.GetTextureDesc(source);
            descriptor.name="Sunset opaque aerial perspective";
            descriptor.clearBuffer=false;
            var destination=graph.CreateTexture(descriptor);
            using(var builder=graph.AddRasterRenderPass<Data>("Sunset opaque aerial perspective",out var data))
            {
                data.source=source; data.material=material;
                builder.UseTexture(source,AccessFlags.Read);
                builder.UseTexture(resources.cameraDepthTexture,AccessFlags.Read);
                builder.SetRenderAttachment(destination,0,AccessFlags.Write);
                builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                    Blitter.BlitTexture(context.cmd,data.source,new Vector4(1,1,0,0),data.material,0));
            }
            resources.cameraColor=destination;
        }
    }
}
