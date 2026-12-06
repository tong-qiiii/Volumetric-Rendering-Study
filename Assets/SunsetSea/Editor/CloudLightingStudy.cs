using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CloudLightingStudy
{
    const string Marker = ".utmp/cloud-lighting";
    const string Output = "Docs/CloudLighting/";
    static readonly string[] Modes = { "Baseline", "PhaseOnly", "Multiple" };

    [InitializeOnLoadMethod]
    static void Queue()
    {
        if (File.Exists(Marker)) EditorApplication.delayCall += Run;
    }

    [MenuItem("Cloud Study/Apply and Capture Mie and Multiple Scattering")]
    public static void Run()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += Run;
            return;
        }
        if (EditorApplication.isPlaying)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += Run;
            return;
        }
        string previousOutput = SunsetSeaBuilder.Output;
        try
        {
            Directory.CreateDirectory(Output);
            File.Delete(Output + "complete.txt");
            var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (active.path != "Assets/Scenes/SunsetSea.unity")
            {
                if (active.isDirty) throw new Exception("Save the current scene before opening SunsetSea.");
                active = EditorSceneManager.OpenScene("Assets/Scenes/SunsetSea.unity");
            }
            if (active.isDirty) EditorSceneManager.SaveScene(active, ".utmp/SunsetSea-before-lighting.unity", true);
            // Shared display transform for every model, fixed 0 EV; no automatic exposure.
            SunsetCloudDisplay.Apply(active);
            EditorSceneManager.MarkSceneDirty(active);
            EditorSceneManager.SaveScene(active);
            string densityBefore = Digest("Assets/Shaders/NubisCloudDensity.hlsl");
            string sceneBefore = Digest("Assets/Scenes/SunsetSea.unity");
            for (int mode=0; mode<3; mode++)
            {
                int selectedMode = mode;
                SunsetSeaBuilder.Output = Output + Modes[mode] + "/";
                SunsetSeaBuilder.Capture(m => ConfigureCapture(m, selectedMode));
                SunsetSeaBuilder.Output = Output + Modes[mode] + "/Angles/";
                SunsetSeaBuilder.Capture(m => ConfigureCapture(m, selectedMode), null, (lighting,index) =>
                {
                    // Same sunset irradiance and fixed camera; only solar azimuth changes.
                    lighting.SetPhase(1);
                    float[] azimuths = {15, -75, -165};
                    lighting.sun.transform.rotation = Quaternion.Euler(4, azimuths[index], 0);
                    lighting.sky.SetVector("_SunDirection", -lighting.sun.transform.forward);
                });
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/SunsetSea/Sea clouds.mat");
            if (ShaderUtil.ShaderHasError(material.shader)) throw new Exception("Cloud lighting shader compilation failed.");
            if (densityBefore != Digest("Assets/Shaders/NubisCloudDensity.hlsl") || sceneBefore != Digest("Assets/Scenes/SunsetSea.unity"))
                throw new Exception("Scene or density changed during the controlled lighting study.");
            Configure(material, 2);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            File.WriteAllText(Output + "conditions.txt",
                "Modes: Baseline=legacy double HG + bounce; PhaseOnly=HG-Draine + legacy bounce; Multiple=HG-Draine + 4 scattering octaves, old bounce removed.\n" +
                "Fixed view/light/sky budgets: 192/8/3; density=0.095; frozen noise; unchanged sky/sun input. Common ACES tone mapping, fixed exposure=0 EV in every model.\n" +
                "Droplet diameter=10um; albedo=1; a=0.45; b=0.60; phase retention=0.45; sun trace retains existing 100m cap.\n" +
                "Angles images 01/02/03 = front/side/back lighting; elevation=4deg; azimuth=15/-75/-165deg; same camera.\n" +
                "All models share a horizon fade of direct sunlight across -0.5..+0.5deg; the -6deg after-sunset preset has zero direct sunlight.\n" +
                "Density SHA256=" + densityBefore + "\nScene SHA256=" + sceneBefore + "\n" +
                "Unity=" + Application.unityVersion + "; GPU=" + SystemInfo.graphicsDeviceName);
            File.WriteAllText(Output + "complete.txt", DateTime.UtcNow.ToString("o"));
            File.Delete(Output + "error.txt");
            File.Delete(Marker);
        }
        catch (Exception error)
        {
            File.WriteAllText(Output + "error.txt", error.ToString());
            Debug.LogException(error);
        }
        finally { SunsetSeaBuilder.Output = previousOutput; }
    }

    static void ConfigureCapture(Material material, int mode)
    {
        Configure(material, mode);
        // Historical lighting comparisons exclude the later aerial-perspective stage.
        if (material.HasProperty("_AerialMode")) material.SetFloat("_AerialMode", 0);
    }

    static void Configure(Material material, int mode)
    {
        material.SetFloat("_CloudLightingMode", mode);
        material.SetFloat("_MieDiameter", 10);
        material.SetFloat("_ScatteringAlbedo", 1);
        material.SetFloat("_MSContribution", 0.45f);
        material.SetFloat("_MSExtinction", 0.60f);
        material.SetFloat("_MSPhase", 0.45f);
        material.SetFloat("_ViewSteps", 192);
        material.SetFloat("_LightSteps", 8);
        material.SetFloat("_SkySteps", 3);
    }

    static string Digest(string path)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }
}
