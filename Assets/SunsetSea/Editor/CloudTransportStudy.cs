using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class CloudTransportStudy
{
    const string Folder="Docs/CloudTransport/";
    [MenuItem("Cloud Study/Capture Cloud Transport")]
    public static void Run()
    {
        Directory.CreateDirectory(Folder);
        File.Delete(Folder+"complete.txt");
        File.Delete(Folder+"error.txt");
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
            SunsetSeaBuilder.Output=Folder;
            File.WriteAllText(Folder+"display-verification.txt","");
            File.WriteAllText(Folder+"conditions.txt",Application.unityVersion+" / "+SystemInfo.graphicsDeviceName+
                "\n1280x720; frozen wind; ACES 0 EV; same saved camera. 192 view / 8 solar / 3 sky.\n");
            void Shot(string name,int mode,float shape=1)
            {
                mat.SetFloat("_CloudLightingMode",mode);mat.SetFloat("_CloudSculpt",shape);
                lighting.RefreshTransport();
                if(mode==4 && mat.GetFloat("_FieldReady")<0.5f)throw new Exception("3D transport fallback");
                SunsetSeaBuilder.Render(camera,name);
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
            File.AppendAllText(Folder+"conditions.txt",$"Active voxels {active}; indirect mean {sum/active:F7}; peak {peak:F7}\n");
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
            File.AppendAllText(Folder+"conditions.txt","20-22 use side light (4, -75). 23-24 use an elevated camera at (0,55,12), pitch 10.\n");
            var compute=Resources.Load<ComputeShader>("CloudTransport");
            if(ShaderUtil.GetComputeShaderMessages(Resources.Load<ComputeShader>("SunsetSkyView")).Any(x=>x.severity.ToString()=="Error")
                ||ShaderUtil.ShaderHasError(sky.shader)||ShaderUtil.ShaderHasError(mat.shader)||ShaderUtil.ShaderHasError(Shader.Find("CloudStudy/Cloud Shadow Lit"))
                || ShaderUtil.GetComputeShaderMessages(compute).Any(x=>x.severity.ToString()=="Error"))throw new Exception("Shader errors");
            File.AppendAllText(Folder+"conditions.txt","Finite field, nonzero transport, wind reuse, sun invalidation and shader checks passed.\n");
            File.WriteAllText(Folder+"complete.txt",DateTime.UtcNow.ToString("O"));
        }
        catch(Exception e){File.WriteAllText(Folder+"error.txt",e.ToString());throw;}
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
