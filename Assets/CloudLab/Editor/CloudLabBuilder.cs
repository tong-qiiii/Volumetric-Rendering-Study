using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class CloudLabBuilder
{
    const string Path = "Assets/Scenes/CloudLab.unity";
    const string Output = "Docs/CloudLab/";
    const string AssetsPath = "Assets/CloudLab/";

    [MenuItem("Cloud Study/Open comparison lab")]
    public static void Open()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene(Path);
    }

    static Material Create(string name, Shader shader)
    {
        var mat = new Material(shader);
        AssetDatabase.CreateAsset(mat,AssetsPath+name+".mat");
        return mat;
    }

    static Renderer Primitive(PrimitiveType type, string name, Material material, Vector3 position, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.position = position;
        go.transform.localScale = scale;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return r;
    }

    // One-time generation in an empty workspace. Normal use opens the saved scene.
    public static void Generate()
    {
        if (File.Exists(Path) || File.Exists(AssetsPath+"Specimen.mat"))
            throw new InvalidOperationException("Lab already exists. Open the saved scene.");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        RenderSettings.fog = false;
        RenderSettings.skybox = null;
        var lab = new GameObject("Cloud Lab").AddComponent<CloudLab>();
        lab.comparison = Shader.Find("CloudLab/Compare");
        var clouds = Create("Specimen",Shader.Find("Custom/VolumetricFog"));
        clouds.SetTexture("_NubisNoiseTex",AssetDatabase.LoadAssetAtPath<Texture3D>("Assets/SunsetSea/NubisNoise.asset"));
        clouds.SetFloat("_CumulusMode",1);
        clouds.SetFloat("_NubisShape",1);
        clouds.SetFloat("_CloudSculpt",5);
        clouds.SetFloat("_CloudLightingMode",5);
        clouds.SetFloat("_ViewSteps",96);
        clouds.SetFloat("_RefineView",2);
        clouds.SetFloat("_StepSize",.1f);
        clouds.SetFloat("_NoiseSpeed",0);
        clouds.SetFloat("_Density",.1f);
        clouds.SetFloat("_Coverage",1);
        clouds.SetFloat("_LightSteps",8);
        clouds.SetFloat("_SkySteps",3);
        clouds.SetFloat("_Anisotropy",.45f);
        clouds.SetFloat("_SecondaryAnisotropy",-.26f);
        clouds.SetFloat("_PhaseBlend",.25f);
        clouds.SetFloat("_AmbientStrength",.029f);
        clouds.SetFloat("_LightExtinction",1);
        clouds.SetFloat("_SkyFillStrength",.085f);
        clouds.SetColor("_FogColor",Color.white);
        lab.specimen = Primitive(PrimitiveType.Cube,"Isolated cloud",clouds,Vector3.zero,new Vector3(116,72,80));
        var back = Create("Grid",Shader.Find("CloudLab/Calibration"));
        var rod = Create("Ruler",back.shader);
        rod.SetFloat("_Probe",1);
        Primitive(PrimitiveType.Cube,"10 metre grid",back,new Vector3(0,0,50.5f),new Vector3(230,140,1));
        lab.probes = new GameObject("Depth probes");
        for(int i=0;i<3;i++)
        {
            float z = (i-1)*34;
            float k = (108+z)/108;
            var r = Primitive(PrimitiveType.Cylinder,new[]{"In front","Inside","Behind"}[i],rod,
                new Vector3((i-1)*22*k,0,z),new Vector3(3*k,24,3*k));
            r.transform.SetParent(lab.probes.transform,true);
        }
        lab.probes.SetActive(false);
        lab.source = new GameObject("White directional source").AddComponent<Light>();
        lab.source.type = LightType.Directional;
        lab.source.transform.rotation = Quaternion.Euler(28,-103,0);
        lab.source.intensity = 1.4f;
        lab.source.shadows = LightShadows.None;
        RenderSettings.sun = lab.source;
        var c = lab.sampleCamera = new GameObject("Locked sample camera").AddComponent<Camera>();
        c.tag = "MainCamera";
        c.transform.position = new Vector3(0,2,-108);
        c.fieldOfView = 35;
        c.farClipPlane = 190;
        c.cullingMask = ~(1<<5);
        c.clearFlags = CameraClearFlags.SolidColor;
        c.allowMSAA = false;
        c.allowHDR = true;
        c.GetUniversalAdditionalCameraData().requiresDepthTexture = true;
        c.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene,Path)) throw new Exception("Could not save lab");
        Capture();
    }

    public static void Save(RenderTexture rt, string file)
    {
        var current = RenderTexture.active;
        var data = new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        try
        {
            RenderTexture.active = rt;
            data.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            data.Apply();
            File.WriteAllBytes(Output+file+".png",data.EncodeToPNG());
        }
        finally { RenderTexture.active = current; Object.DestroyImmediate(data); }
    }

    [MenuItem("Cloud Study/Capture comparison lab")]
    public static void Capture()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before capture.");
        Directory.CreateDirectory(Output);
        var scene = EditorSceneManager.OpenPreviewScene(Path);
        CloudLab lab = null;
        try
        {
            foreach(var root in scene.GetRootGameObjects())
                if (root.TryGetComponent<CloudLab>(out var component)) lab = component;
            if (!lab) throw new Exception("Cloud lab not found");
            lab.sampleCamera.scene = scene;
            lab.sampleCamera.overrideSceneCullingMask = EditorSceneManager.GetSceneCullingMask(scene);
            lab.Initialize();
            // The seven fixed pairs form the historical regression suite.
            // Export experiment 08 from the panel with its method IDs and MC settings.
            for(int i=0;i<CloudLab.Transport;i++)
            {
                lab.Preset(i);
                if (lab.Fallback) throw new Exception("Compute transport not available.");
                Save(lab.First,(i+1)+"-A");
                Save(lab.Second,(i+1)+"-B");
                lab.Inspect(true,.5f,4);
                Save(lab.Analysis,(i+1)+"-delta");
            }
            Debug.Log("Cloud Lab capture complete: "+SystemInfo.graphicsDeviceName);
        }
        finally
        {
            if(lab) lab.Release();
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
