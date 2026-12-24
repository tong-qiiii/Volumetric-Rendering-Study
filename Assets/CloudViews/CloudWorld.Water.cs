using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class CloudWorld
{
    MeshRenderer waterSurface;
    Material waterMaterial;
    MaterialPropertyBlock waterInputs;

    void SyncWater(CloudSeed recipe)
    {
        int kind=CloudTerrain.Kind(recipe);
        if(kind!=7 && kind!=8 && kind!=10 && kind!=CloudTerrain.Mixed){DisposeWater();return;}

        // The collider contains only the terrain, without the tree/grass geometry.
        // Borrow its exact triangles so interpolated depth is zero at the shore.
        var terrain=meadow.GetComponent<MeshCollider>().sharedMesh;
        if(!terrain){DisposeWater();return;}
        if(!waterSurface)
        {
            var shader=Resources.Load<Shader>("BiomeWater");
            if(!shader){Debug.LogError("Missing Resources/BiomeWater.shader");return;}
            waterMaterial=new Material(shader){hideFlags=HideFlags.DontSave};
            waterInputs=new MaterialPropertyBlock();
            var plane=new GameObject("World water",typeof(MeshFilter),typeof(MeshRenderer),typeof(BoxCollider))
                {hideFlags=HideFlags.DontSave,layer=meadow.gameObject.layer};
            plane.transform.SetParent(meadow.transform,false);
            waterSurface=plane.GetComponent<MeshRenderer>();
            waterSurface.sharedMaterial=waterMaterial;
            waterSurface.shadowCastingMode=ShadowCastingMode.Off;
            waterSurface.lightProbeUsage=LightProbeUsage.Off;
            waterSurface.reflectionProbeUsage=ReflectionProbeUsage.Off;
            waterInputs.SetTexture("_WaterNoise",clouds.GetTexture("_NubisNoiseTex"));
        }

        waterSurface.GetComponent<MeshFilter>().sharedMesh=terrain;
        // Hide the expensive seabed before terrain shading on open water.
        // For a narrow river most pixels are land, so draw the ground first.
        waterMaterial.renderQueue=(int)RenderQueue.Geometry+(kind==10?10:-10);
        var size=terrain.bounds.size;
        // Extend only the outermost row of open water. The shader flattens
        // the seafloor, so its original, submerged bounds are no longer valid.
        float stretch=kind==10?1:32;
        waterSurface.localBounds=new Bounds(Vector3.zero,new Vector3(size.x*stretch,1,size.z*stretch));
        var surface=waterSurface.GetComponent<BoxCollider>();
        surface.center=Vector3.down*.05f;
        surface.size=new Vector3(size.x,.1f,size.z);
        waterInputs.SetVector("_WaterGrid",new Vector4(size.x*.5f-.1f,size.z*.5f-.1f,stretch,0));
        waterInputs.SetVector("_WaterStyle",new Vector4(CloudTerrain.Sample(recipe.seed,0,81),
            CloudTerrain.Sample(recipe.seed,0,82),kind==8?1:kind==CloudTerrain.Mixed?.72f:0,kind==10?1:0));
        float angle=recipe.wind*Mathf.Deg2Rad;
        waterInputs.SetVector("_WaterWind",new Vector4(Mathf.Cos(angle),Mathf.Sin(angle),
            kind==10 ? .36f : recipe.weather==4 ? 1.34f : recipe.version>=4 && recipe.weather==3 ? 1.17f : kind==8 ? .78f : 1,0));
        TickWater();
    }

    void TickWater()
    {
        if(!waterSurface)return;
        // Use the editor clock for both the waves and clouds, including pause,
        // generator preview at phase zero, and resuming after cancel.
        waterInputs.SetFloat("_WaterPhase",time/120f);
        waterInputs.SetColor("_Horizon",sky.GetColor("_Horizon"));
        waterInputs.SetColor("_Zenith",sky.GetColor("_Zenith"));
        waterInputs.SetColor("_SunColor",sky.GetColor("_SunColor"));
        waterInputs.SetVector("_SunDirection",sky.GetVector("_SunDirection"));
        var lookup=sky.GetTexture("_SkyViewTex");
        if(lookup)waterInputs.SetTexture("_SkyViewTex",lookup);
        waterInputs.SetFloat("_SkyViewBlend",lookup?sky.GetFloat("_SkyViewBlend"):0);
        if(Drawing.Regional)
        {
            // The far shore and the water fade into the same sky before
            // they reach the camera's far clip plane.
            if(lookup)surface.SetTexture("_SkyViewTex",lookup);
            surface.SetFloat("_SkyViewBlend",lookup?sky.GetFloat("_SkyViewBlend"):0);
            surface.SetColor("_RegionalHorizon",sky.GetColor("_Horizon"));
            surface.SetColor("_RegionalZenith",sky.GetColor("_Zenith"));
            surface.SetColor("_RegionalSun",sky.GetColor("_SunColor"));
            terrainRenderer.SetPropertyBlock(surface);
        }
        // Never request a light-field rebuild just for water. For the cheaper
        // scattering presets, the brush envelope still yields soft reflections.
        var field=stage.transport.Field;
        bool ready=field && clouds.GetFloat("_FieldReady")>.5f;
        waterInputs.SetTexture("_WaterClouds",ready?field:Drawing.Mask);
        waterInputs.SetFloat("_WaterEnvelope",ready?0:1);
        waterSurface.SetPropertyBlock(waterInputs);
    }

    void DisposeWater()
    {
        if(waterSurface)
        {
            waterSurface.gameObject.SetActive(false);
            Destroy(waterSurface.gameObject);
        }
        if(waterMaterial)Destroy(waterMaterial);
        waterSurface=null;
        waterMaterial=null;
        waterInputs=null;
    }
}
