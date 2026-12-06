using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CloudAerialStudy
{
    const string Marker=".utmp/cloud-aerial";
    const string Output="Docs/CloudAerial/";
    static readonly string[] Modes={"Before","CloudOnly","After"};
    [InitializeOnLoadMethod] static void Queue(){if(File.Exists(Marker))EditorApplication.delayCall+=Run;}
    [MenuItem("Cloud Study/Apply and Capture Aerial Perspective")]
    public static void Run()
    {
        if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Run;return;}
        if(EditorApplication.isPlaying){EditorApplication.isPlaying=false;EditorApplication.delayCall+=Run;return;}
        string previousOutput=SunsetSeaBuilder.Output;
        try
        {
            Directory.CreateDirectory(Output);File.Delete(Output+"complete.txt");
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if(scene.path!="Assets/Scenes/SunsetSea.unity")
            {
                if(scene.isDirty)throw new Exception("Save the current scene before opening SunsetSea.");
                scene=EditorSceneManager.OpenScene("Assets/Scenes/SunsetSea.unity");
            }
            if(scene.isDirty)EditorSceneManager.SaveScene(scene,".utmp/SunsetSea-before-aerial.unity",true);
            SunsetAerialSetup.Apply(scene);
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            string densityHash=Digest("Assets/Shaders/NubisCloudDensity.hlsl");
            string sceneHash=Digest("Assets/Scenes/SunsetSea.unity");
            for(int mode=0;mode<3;mode++)
            {
                int selected=mode;
                SunsetSeaBuilder.Output=Output+Modes[mode]+"/";
                SunsetSeaBuilder.Capture(m=>Configure(m,selected));
            }
            SunsetSeaBuilder.Output=Output+"ZeroDensity/";
            SunsetSeaBuilder.Capture(m=>{Configure(m,2);m.SetFloat("_AerialDensity",0);});
            if(densityHash!=Digest("Assets/Shaders/NubisCloudDensity.hlsl")||sceneHash!=Digest("Assets/Scenes/SunsetSea.unity"))
                throw new Exception("Scene geometry or cloud density changed during aerial comparison.");
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/SunsetSea/Sea clouds.mat");
            if(ShaderUtil.ShaderHasError(material.shader))throw new Exception("Cloud shader compilation failed.");
            var composite=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/AerialPerspectiveComposite.shader");
            if(ShaderUtil.ShaderHasError(composite))throw new Exception("Opaque aerial shader compilation failed.");
            Configure(material,2);
            EditorUtility.SetDirty(material);AssetDatabase.SaveAssets();
            File.WriteAllText(Output+"conditions.txt",
                "Before=air off; CloudOnly=air on cloud radiance; After=air on clouds and opaque scene; ZeroDensity=After with sigma=0.\n"+
                "Same density, HG-Draine + 4 octaves, sunlight, camera (0,39.2,-4), 8deg pitch, FOV62, far650, 1280x720, 192/8/3 budgets, frozen noise, ACES/0EV.\n"+
                "Haze extinction=0.0025 per metre; RGB multipliers=(0.75,1,1.3); clear near range=20m; exponential height scale=200m.\n"+
                "Sky gradient/glow inputs are shared with the scene sky. Weighted visible cloud distance is used for cloud composition.\n"+
                "Density SHA256="+densityHash+"\nScene SHA256="+sceneHash+"\nUnity="+Application.unityVersion+" / "+SystemInfo.graphicsDeviceName);
            File.WriteAllText(Output+"complete.txt",DateTime.UtcNow.ToString("o"));
            File.Delete(Output+"error.txt");File.Delete(Marker);
        }
        catch(Exception error){File.WriteAllText(Output+"error.txt",error.ToString());Debug.LogException(error);}
        finally{SunsetSeaBuilder.Output=previousOutput;}
    }
    static void Configure(Material m,int mode)
    {
        m.SetFloat("_AerialMode",mode);m.SetFloat("_AerialDensity",.0025f);
        m.SetVector("_AerialExtinctionRGB",new Vector4(.75f,1,1.3f,0));
        m.SetFloat("_AerialStart",20);m.SetFloat("_AerialScaleHeight",200);
        m.SetFloat("_CloudLightingMode",2);m.SetFloat("_ViewSteps",192);m.SetFloat("_LightSteps",8);m.SetFloat("_SkySteps",3);
    }
    static string Digest(string path)
    {
        using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","");
    }
}
