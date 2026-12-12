using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class CloudTransportStudy
{
    enum Study { Transport, Banks, Detail }

    [MenuItem("Cloud Study/Capture Cloud Transport")]
    public static void Run() => Capture("Docs/CloudTransport/",Study.Transport);

    [MenuItem("Cloud Study/Capture Cloud Banks")]
    public static void CaptureBanks() => Capture("Docs/CloudBanks/",Study.Banks);

    [MenuItem("Cloud Study/Capture Cloud Detail")]
    public static void CaptureDetail() => Capture("Docs/CloudDetail/",Study.Detail);

    static void DetailSequence(Camera camera, SunsetSeaLighting lighting, Material mat,
        Action<string,int,float> shot, string folder)
    {
        // Both shape models use the same HG-Draine phase, transport and sky.
        void Take(string name,int shape,int sampling,int steps=192)
        {
            mat.SetFloat("_RefineView",sampling);
            mat.SetFloat("_ViewSteps",steps);
            shot(name,4,shape);
        }

        lighting.skyLookup=true;
        lighting.SetPhase(1);
        Take("01-before",2,1);
        Take("02-sampling-only",2,2);
        Take("03-shape-only",3,1);
        Take("04-final",3,2);
        if(lighting.transport.RebuildCount!=2 || mat.GetFloat("_SkyViewBlend")<=0)
            throw new Exception("Shape must rebuild transport, sampling must reuse it");
        Take("05-reference",3,3,768);
        Take("06-midpoint",3,3);
        mat.SetVector("_CloudWindPhase",new Vector4(1.2f,0,.6f,0));
        Take("07-wind",3,2);
        mat.SetVector("_CloudWindPhase",Vector4.zero);
        if(lighting.transport.RebuildCount!=2)throw new Exception("Unexpected light volume rebuild");
        mat.EnableKeyword("FOG_VALIDATE_IGNORE_DEPTH");
        Take("08-no-depth",3,2);
        mat.DisableKeyword("FOG_VALIDATE_IGNORE_DEPTH");
        lighting.clouds.enabled=false;
        Take("09-clear",3,2);
        lighting.clouds.enabled=true;

        var t=camera.transform;
        var saved=t.position;
        var rotation=t.rotation;
        t.SetPositionAndRotation(new Vector3(0,55,12),Quaternion.Euler(10,0,0));
        Take("10-overlook-before",2,1);
        Take("11-overlook-after",3,2);
        t.SetPositionAndRotation(saved,rotation);
        lighting.SetPhase(0);
        Take("12-day-before",2,1);
        Take("13-day-after",3,2);
        lighting.SetPhase(2);
        Take("14-dusk-before",2,1);
        Take("15-dusk-after",3,2);
        lighting.SetPhase(1);
        Take("16-return",3,2);
        Take("17-same-segments",3,2,96);
        File.AppendAllText(folder+"conditions.txt","Integrated mode doubles the base interval budget to 384 (192 for 17). "+
            "Each interval takes 1-4 density samples and at most one lighting evaluation.\n"+
            "05 uses up to 768 midpoint steps as a numerical reference. "+
            "06 uses 192 midpoints. 10 and 11 use a second fixed camera (0,55,12), pitch 10.\n"+
            "Light volume active. Wind and view sampling reuse the field, new shapes trigger a rebuild.\n");
    }

    static void Capture(string folder,Study study)
    {
        Directory.CreateDirectory(folder);
        File.Delete(folder+"complete.txt");
        File.Delete(folder+"error.txt");
        string previous=SunsetSeaBuilder.Output;
        var oldSky=RenderSettings.skybox;
        var oldSun=RenderSettings.sun;
        var oldAmbient=RenderSettings.ambientLight;
        bool async=ShaderUtil.allowAsyncCompilation;
        var scene=EditorSceneManager.OpenPreviewScene("Assets/Scenes/SunsetSea.unity");
        var roots=scene.GetRootGameObjects();
        var camera=roots.First(x=>x.name=="Main Camera").GetComponent<Camera>();
        camera.scene=scene;
        camera.overrideSceneCullingMask=EditorSceneManager.GetSceneCullingMask(scene);
        var lighting=roots.First(x=>x.name=="Sunset stages").GetComponent<SunsetSeaLighting>();
        var mat=new Material(lighting.clouds.sharedMaterial);
        var sky=new Material(lighting.sky);
        try
        {
            ShaderUtil.allowAsyncCompilation=false;
            lighting.clouds.sharedMaterial=mat;
            RenderSettings.sun=lighting.sun;
            lighting.sky=sky;RenderSettings.skybox=sky;
            mat.SetFloat("_NoiseSpeed",0);
            mat.SetFloat("_RefineView",0);
            mat.SetVector("_CloudWindPhase",Vector4.zero);
            mat.SetFloat("_ViewSteps",192);
            mat.SetFloat("_LightSteps",8);
            mat.SetFloat("_SkySteps",3);
            SunsetSeaBuilder.Output=folder;
            File.WriteAllText(folder+"display-verification.txt","");
            File.WriteAllText(folder+"conditions.txt",Application.unityVersion+" / "+SystemInfo.graphicsDeviceName+
                "\n1280x720; frozen wind; ACES 0 EV; same saved camera. Base 192 view / 8 solar / 3 sky.\n");
            void Shot(string name,int mode,float shape=1)
            {
                mat.SetFloat("_CloudLightingMode",mode);mat.SetFloat("_CloudSculpt",shape);
                lighting.RefreshTransport();
                if(mode==4 && mat.GetFloat("_FieldReady")<0.5f)throw new Exception("3D transport fallback");
                SunsetSeaBuilder.Render(camera,name);
            }
            if(study!=Study.Transport)
            {
                if(study==Study.Detail) DetailSequence(camera,lighting,mat,Shot,folder);
                else
                {
                    mat.SetFloat("_RefineView",1);
                    lighting.skyLookup=true;
                    lighting.SetPhase(1);
                    var t=camera.transform;
                    Vector3 pos=t.position;
                    Quaternion rot=t.rotation;
                    Shot("01-sunset-before",4,1);
                    Shot("02-sunset-after",4,2);
                    if(mat.GetFloat("_SkyViewBlend")<=0 || lighting.transport.RebuildCount!=2)
                        throw new Exception("Expected sky LUT and separate light volumes for both shapes");
                    int builds=lighting.transport.RebuildCount;
                    mat.SetVector("_CloudWindPhase",new Vector4(1.2f,0,.6f,0));
                    Shot("09-wind",4,2);
                    mat.SetVector("_CloudWindPhase",Vector4.zero);
                    if(lighting.transport.RebuildCount!=builds)throw new Exception("Wind invalidated field");
                    mat.EnableKeyword("FOG_VALIDATE_IGNORE_DEPTH");
                    Shot("10-no-depth",4,2);
                    mat.DisableKeyword("FOG_VALIDATE_IGNORE_DEPTH");
                    lighting.clouds.enabled=false;
                    Shot("11-clear",4,2);
                    lighting.clouds.enabled=true;
                    t.SetPositionAndRotation(new Vector3(0,55,12),Quaternion.Euler(10,0,0));
                    Shot("03-overlook-before",4,1);
                    Shot("04-overlook-after",4,2);
                    t.SetPositionAndRotation(pos,rot);
                    lighting.SetPhase(0);
                    Shot("05-day-before",4,1);
                    Shot("06-day-after",4,2);
                    lighting.SetPhase(2);
                    Shot("07-dusk-before",4,1);
                    Shot("08-dusk-after",4,2);
                    lighting.SetPhase(1);
                    Shot("12-return",4,2);
                    File.AppendAllText(folder+"conditions.txt",
                        "03-04 elevated camera (0,55,12), pitch 10. All pairs use identical lighting, sky LUT and sampling.\n"+
                        "Lighting mode 4. Separate volumes for the two density models. Wind reuses the field.\n");
                }
                if(ShaderUtil.ShaderHasError(mat.shader) ||
                    ShaderUtil.ShaderHasError(Shader.Find("CloudStudy/Cloud Shadow Lit")) ||
                    ShaderUtil.GetComputeShaderMessages(Resources.Load<ComputeShader>("CloudTransport")).Any(m=>m.severity.ToString()=="Error"))
                    throw new Exception("Cloud shader error");
                File.WriteAllText(folder+"complete.txt",DateTime.UtcNow.ToString("O"));
                return;
            }
            lighting.skyLookup=false;
            lighting.SetPhase(1);
            Shot("01-previous",2,0);
            Shot("02-sculpt",2);
            Shot("03-double-hg",0);
            Shot("04-mie",1);
            Shot("05-single",5);
            Shot("06-powder",3);
            Shot("07-transport",4);
            lighting.skyLookup=true;
            Shot("19-uniform",4);
            mat.SetFloat("_RefineView",1);
            Shot("16-final",4);
            if(mat.GetFloat("_SkyViewBlend")<=0)throw new Exception("Sky lookup fallback");
            var field=lighting.transport;
            var read=AsyncGPUReadback.Request(field.Field,0,TextureFormat.RGBAFloat);
            read.WaitForCompletion();
            if(read.hasError)throw new Exception("Light volume readback failed");
            double sum=0;int active=0;float peak=0;
            for(int z=0;z<read.layerCount;z++)
            {
                var slice=read.GetData<Color>(z);
                for(int i=0;i<slice.Length;i++)
                {
                    Color v=slice[i];
                    if(!(v.r>=0 && v.r<2 && v.g>=0 && v.g<=3.01f && v.b>=0 && v.b<=1.01f && v.a>=0 && v.a<=1.01f))
                        throw new Exception("Invalid light field");
                    if(v.r>0){active++;sum+=v.g;peak=Mathf.Max(peak,v.g);}
                }
            }
            if(active==0 || sum<=0)throw new Exception("No indirect light");
            File.AppendAllText(folder+"conditions.txt",$"Active voxels {active}; indirect mean {sum/active:F7}; peak {peak:F7}\n");
            int before=field.RebuildCount;
            mat.SetVector("_CloudWindPhase",new Vector4(1.2f,0,.6f,0));
            Shot("08-wind",4);
            if(field.RebuildCount!=before)throw new Exception("Wind invalidated co-moving field");
            mat.SetVector("_CloudWindPhase",Vector4.zero);
            lighting.SetPhase(0);Shot("09-day",4);
            lighting.skyLookup=false;mat.SetFloat("_RefineView",0);Shot("17-day-before",2,0);
            lighting.skyLookup=true;mat.SetFloat("_RefineView",1);
            if(field.RebuildCount!=before+1)throw new Exception("Stale sun data");
            lighting.SetPhase(2);Shot("10-dusk",4);Shot("11-dusk-single",5);
            lighting.skyLookup=false;mat.SetFloat("_RefineView",0);Shot("18-dusk-before",2,0);
            lighting.skyLookup=true;mat.SetFloat("_RefineView",1);
            lighting.SetPhase(1);
            Shot("12-return",4);
            mat.EnableKeyword("FOG_VALIDATE_IGNORE_DEPTH");Shot("13-ignore-depth",4);mat.DisableKeyword("FOG_VALIDATE_IGNORE_DEPTH");
            lighting.clouds.enabled=false;Shot("14-clear",4);lighting.clouds.enabled=true;
            float density=mat.GetFloat("_Density");
            mat.SetFloat("_Density",0);Shot("15-zero",4);mat.SetFloat("_Density",density);
            lighting.skyLookup=false;
            lighting.sun.transform.rotation=Quaternion.Euler(4,-75,0);
            sky.SetVector("_SunDirection",-lighting.sun.transform.forward);
            mat.SetVector("_AerialSunDirection",-lighting.sun.transform.forward);
            Shot("20-side-single",5);Shot("21-side-powder",3);Shot("22-side-transport",4);
            lighting.SetPhase(1);
            camera.transform.SetPositionAndRotation(new Vector3(0,55,12),Quaternion.Euler(10,0,0));
            mat.SetFloat("_RefineView",0);Shot("23-overlook-before",2,0);
            mat.SetFloat("_RefineView",1);lighting.skyLookup=true;Shot("24-overlook",4);
            File.AppendAllText(folder+"conditions.txt","20-22 use side light (4, -75). 23-24 use an elevated camera at (0,55,12), pitch 10.\n");
            var compute=Resources.Load<ComputeShader>("CloudTransport");
            if(ShaderUtil.GetComputeShaderMessages(Resources.Load<ComputeShader>("SunsetSkyView")).Any(x=>x.severity.ToString()=="Error")
                ||ShaderUtil.ShaderHasError(sky.shader)||ShaderUtil.ShaderHasError(mat.shader)||ShaderUtil.ShaderHasError(Shader.Find("CloudStudy/Cloud Shadow Lit"))
                || ShaderUtil.GetComputeShaderMessages(compute).Any(x=>x.severity.ToString()=="Error"))throw new Exception("Shader errors");
            File.AppendAllText(folder+"conditions.txt","Finite field, nonzero transport, wind reuse, sun invalidation and shader checks passed.\n");
            File.WriteAllText(folder+"complete.txt",DateTime.UtcNow.ToString("O"));
        }
        catch(Exception e){File.WriteAllText(folder+"error.txt",e.ToString());throw;}
        finally
        {
            lighting.transport.Dispose();ShaderUtil.allowAsyncCompilation=async;
            UnityEngine.Object.DestroyImmediate(mat);UnityEngine.Object.DestroyImmediate(sky);
            EditorSceneManager.ClosePreviewScene(scene);RenderSettings.skybox=oldSky;
            RenderSettings.sun=oldSun;
            RenderSettings.ambientLight=oldAmbient;SunsetSeaBuilder.Output=previous;
        }
    }
}
