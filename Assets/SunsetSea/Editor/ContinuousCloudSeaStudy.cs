using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ContinuousCloudSeaStudy
{
    const string Marker = ".utmp/continuous-cloud-sea";
    const string Output = "Docs/ContinuousCloudSea/";

    [InitializeOnLoadMethod]
    static void Queue()
    {
        if (File.Exists(Marker)) EditorApplication.delayCall += Run;
    }

    [MenuItem("Cloud Study/Apply and Capture Continuous Cloud Sea")]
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
        string baselineShaderPath = null;
        try
        {
            Directory.CreateDirectory(Output);
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != "Assets/Scenes/SunsetSea.unity")
            {
                if (scene.isDirty) throw new Exception("Save the current scene before opening SunsetSea.");
                scene = EditorSceneManager.OpenScene("Assets/Scenes/SunsetSea.unity");
            }
            if (scene.isDirty)
                EditorSceneManager.SaveScene(scene, ".utmp/SunsetSea-before-continuous.unity", true);
            var clouds = scene.GetRootGameObjects().First(x => x.name == "Cloud sea");
            clouds.transform.position = new Vector3(0, 0, 500);
            clouds.transform.localScale = new Vector3(1600, 120, 1400);
            var material = clouds.GetComponent<Renderer>().sharedMaterial;
            material.SetFloat("_NubisShape", 1);
            material.SetFloat("_UseBakedDensity", 0);
            material.SetFloat("_ViewSteps", 192);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            // Re-render the actual previous density in the same editor session.
            // A transient shader avoids adding a legacy branch to the runtime shader.
            var baselineSource = File.ReadAllText("Assets/Shaders/VolumetricFog.shader")
                .Replace("Shader \"Custom/VolumetricFog\"", "Shader \"Hidden/CloudStudy/IsolatedBaseline\"")
                .Replace("#include \"NubisCloudDensity.hlsl\"", File.ReadAllText(Output + "Reference/IsolatedNubisDensity.hlsl"));
            baselineShaderPath = AssetDatabase.GenerateUniqueAssetPath("Assets/Shaders/__CloudSeaBaseline.shader");
            File.WriteAllText(baselineShaderPath, baselineSource);
            AssetDatabase.ImportAsset(baselineShaderPath, ImportAssetOptions.ForceSynchronousImport);
            var baselineShader = AssetDatabase.LoadAssetAtPath<Shader>(baselineShaderPath);
            SunsetSeaBuilder.Output = Output + "Before/";
            SunsetSeaBuilder.Capture(m =>
            {
                m.shader = baselineShader;
                m.SetFloat("_ViewSteps", 192);
                m.SetFloat("_LightSteps", 8);
                m.SetFloat("_SkySteps", 3);
            }, t =>
            {
                t.position = new Vector3(0, 0, 130);
                t.localScale = new Vector3(330, 120, 300);
            });
            SunsetSeaBuilder.Output = Output + "After/";
            SunsetSeaBuilder.Capture(m =>
            {
                m.SetFloat("_ViewSteps", 192);
                m.SetFloat("_LightSteps", 8);
                m.SetFloat("_SkySteps", 3);
            });
            if (ShaderUtil.ShaderHasError(material.shader))
                throw new Exception("Cloud shader compilation failed.");
            File.WriteAllText(Output + "complete.txt", "Continuous cloud deck, same camera/light, 192/8/3 samples. " + DateTime.UtcNow.ToString("o"));
            File.Delete(Marker);
        }
        catch (Exception error)
        {
            File.WriteAllText(Output + "error.txt", error.ToString());
            Debug.LogException(error);
        }
        finally
        {
            SunsetSeaBuilder.Output = previousOutput;
            if (!string.IsNullOrEmpty(baselineShaderPath)) AssetDatabase.DeleteAsset(baselineShaderPath);
        }
    }
}
