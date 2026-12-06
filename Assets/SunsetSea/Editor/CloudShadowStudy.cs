using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CloudShadowStudy
{
    const string Output="Docs/CloudShadows/";
    const string Marker=".utmp/cloud-shadows";
    static readonly string[] Surfaces={"Ridge stone","Platform stone","Rail timber"};
    [InitializeOnLoadMethod] static void Queue(){if(File.Exists(Marker))EditorApplication.delayCall+=Run;}
    public static void Apply(Scene scene)
    {
        var stages=scene.GetRootGameObjects().First(x=>x.name=="Sunset stages");
        var shadows=stages.GetComponent<SunsetCloudShadows>();
        if(!shadows)shadows=stages.AddComponent<SunsetCloudShadows>();
        shadows.lighting=stages.GetComponent<SunsetSeaLighting>();
        shadows.shadowsEnabled=true;shadows.samples=256;
        shadows.castWhenCloudHidden=false;shadows.diagnosticVisibility=false;
        var clouds=shadows.lighting.clouds.sharedMaterial;
        clouds.SetFloat("_AerialMode",2);
        clouds.SetVector("_CloudWindPhase",Vector4.zero);
        EditorUtility.SetDirty(clouds);
        foreach(string name in Surfaces)
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/SunsetSea/"+name+".mat");
            material.shader=Shader.Find("CloudStudy/Cloud Shadow Lit");
            EditorUtility.SetDirty(material);
        }
        EditorSceneManager.MarkSceneDirty(scene);
    }
    [MenuItem("Cloud Study/Apply and Capture Cloud Shadows")]
    public static void Run()
    {
        if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Run;return;}
        if(EditorApplication.isPlaying){EditorApplication.isPlaying=false;EditorApplication.delayCall+=Run;return;}
        string previous=SunsetSeaBuilder.Output;
        try
        {
            Directory.CreateDirectory(Output);File.Delete(Output+"complete.txt");
            var scene=SceneManager.GetActiveScene();
            if(scene.path!="Assets/Scenes/SunsetSea.unity")
            {
                if(scene.isDirty)throw new Exception("Save the current scene before capturing cloud shadows.");
                scene=EditorSceneManager.OpenScene("Assets/Scenes/SunsetSea.unity");
            }
            if(scene.isDirty)EditorSceneManager.SaveScene(scene,".utmp/SunsetSea-before-cloud-shadows.unity",true);
            Apply(scene);AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene);
            foreach(string mode in new[]{"Before","After","Moved","ZeroDensity"})
            {
                SunsetSeaBuilder.Output=Output+mode+"/";
                SunsetSeaBuilder.Capture(m=>
                {
                    if(mode=="Moved")m.SetVector("_CloudWindPhase",new Vector4(1.2f,0,.6f,0));
                    if(mode=="ZeroDensity")m.SetFloat("_Density",0);
                },null,(lighting,index)=>
                {
                    var shadows=lighting.GetComponent<SunsetCloudShadows>();
                    shadows.shadowsEnabled=mode!="Before";shadows.castWhenCloudHidden=true;
                });
            }
            // A separately labelled illuminated-side view reveals terrain receiving direct sunlight.
            foreach(string mode in new[]{"Before","After","Moved","ZeroDensity"})
            {
                SunsetSeaBuilder.Output=Output+mode+"/Receiver/";
                SunsetSeaBuilder.Capture(m=>
                {
                    if(mode=="Moved")m.SetVector("_CloudWindPhase",new Vector4(1.2f,0,.6f,0));
                    if(mode=="ZeroDensity")m.SetFloat("_Density",0);
                },null,(lighting,index)=>
                {
                    var shadows=lighting.GetComponent<SunsetCloudShadows>();
                    shadows.shadowsEnabled=mode!="Before";shadows.castWhenCloudHidden=true;
                    // Change only solar azimuth; the paired images share these same conditions.
                    lighting.SetPhase(0);
                    lighting.sun.transform.rotation=Quaternion.Euler(20,15,0);
                    lighting.sky.SetVector("_SunDirection",-lighting.sun.transform.forward);
                    lighting.clouds.sharedMaterial.SetVector("_AerialSunDirection",-lighting.sun.transform.forward);
                });
            }
            foreach(string mode in new[]{"Before","After","Moved","ZeroDensity","Reference512"})
            {
                SunsetSeaBuilder.Output=Output+"Visibility"+mode+"/";
                SunsetSeaBuilder.Capture(m=>
                {
                    m.SetFloat("_AerialMode",0);
                    if(mode=="Moved")m.SetVector("_CloudWindPhase",new Vector4(1.2f,0,.6f,0));
                    if(mode=="ZeroDensity")m.SetFloat("_Density",0);
                },null,(lighting,index)=>
                {
                    var shadows=lighting.GetComponent<SunsetCloudShadows>();
                    shadows.shadowsEnabled=mode!="Before";shadows.castWhenCloudHidden=true;
                    shadows.diagnosticVisibility=true;lighting.clouds.enabled=false;
                    shadows.samples=mode=="Reference512" ? 512 : 256;
                });
            }
            var shader=Shader.Find("CloudStudy/Cloud Shadow Lit");
            if(!shader || ShaderUtil.ShaderHasError(shader))throw new Exception("Cloud receiver shader compilation failed.");
            File.WriteAllText(Output+"conditions.txt","Unity="+Application.unityVersion+" / "+SystemInfo.graphicsDeviceName+"\n"+
                "Cloud-to-surface solar visibility: 256 midpoint samples, exact shared Nubis density and wind; unchanged 192/8/3 cloud rendering.\n"+
                "Before/After: same receiver shader, camera, sky, sun, density and ACES 0EV. Only cloud shadows toggle.\n"+
                "Moved: deterministic existing-wind phase offset (1.2,0,0.6); cloud and shadow share offset.\n"+
                "Receiver: original camera, solar elevation20 azimuth15 in every paired image; only sun azimuth differs from the standard before-sunset preset.\n"+
                "Opaque receiver shadows modulate direct main light only; GI, emission, existing geometry shadows and cloud radiance retained.\n");
            File.WriteAllText(Output+"complete.txt",DateTime.UtcNow.ToString("o"));
            File.Delete(Output+"error.txt");File.Delete(Marker);
        }
        catch(Exception e){File.WriteAllText(Output+"error.txt",e.ToString());Debug.LogException(e);}
        finally{SunsetSeaBuilder.Output=previous;}
    }
}
