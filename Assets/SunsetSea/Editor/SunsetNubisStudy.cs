using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class SunsetNubisStudy
{
    const string Marker = ".utmp/nubis-shape";
    const string Output = "Docs/SunsetNubis/";
    const string MaterialPath = "Assets/SunsetSea/Sea clouds.mat";

    [InitializeOnLoadMethod]
    static void Queue()
    {
        if (File.Exists(Marker))
            EditorApplication.delayCall += Run;
    }

    [MenuItem("Cloud Study/Apply and Capture Nubis-Inspired Cumulus")]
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
        try
        {
            Directory.CreateDirectory(Output);
            BakeNoise();
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            material.SetFloat("_NubisShape", 1);
            material.SetFloat("_UseBakedDensity", 0);
            material.SetFloat("_ViewSteps", 192);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            // Render both branches in one run so editor/render-pipeline state is shared.
            Capture("Before", false);
            Capture("After", true);
            if (ShaderUtil.ShaderHasError(material.shader))
                throw new Exception("Volumetric cloud shader compilation failed.");
            File.WriteAllText(Output + "complete.txt", "Nubis-inspired density study completed: " + DateTime.Now.ToString("s"));
            File.Delete(Marker);
            var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (!active.isDirty && active.path != "Assets/Scenes/SunsetSea.unity")
                EditorSceneManager.OpenScene("Assets/Scenes/SunsetSea.unity");
        }
        catch (Exception exception)
        {
            File.WriteAllText(Output + "error.txt", exception.ToString());
            Debug.LogException(exception);
        }
    }

    static void Capture(string folder, bool useNubis)
    {
        string previous = SunsetSeaBuilder.Output;
        try
        {
            SunsetSeaBuilder.Output = Output + folder + "/";
            SunsetSeaBuilder.Capture(material =>
            {
                material.SetFloat("_NubisShape", useNubis ? 1 : 0);
                material.SetFloat("_UseBakedDensity", useNubis ? 0 : 1);
                material.SetFloat("_ViewSteps", 192);
                material.SetFloat("_LightSteps", 8);
                material.SetFloat("_SkySteps", 3);
            }, volume =>
            {
                volume.position = useNubis ? new Vector3(0, 0, 500) : new Vector3(0, 0, 130);
                volume.localScale = useNubis ? new Vector3(1600, 120, 1400) : new Vector3(330, 120, 300);
            });
        }
        finally
        {
            SunsetSeaBuilder.Output = previous;
        }
    }

    static void BakeNoise()
    {
        const string assetPath = "Assets/SunsetSea/NubisNoise.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Texture3D>(assetPath);
        if (existing)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            material.SetTexture("_NubisNoiseTex", existing);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            return;
        }
        var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Shaders/BakeNubisNoise.compute");
        var target = new RenderTexture(128, 128, 0, RenderTextureFormat.ARGBHalf)
        {
            dimension = TextureDimension.Tex3D,
            volumeDepth = 128,
            enableRandomWrite = true
        };
        target.Create();
        try
        {
            int kernel = compute.FindKernel("Bake");
            compute.SetTexture(kernel, "Result", target);
            compute.Dispatch(kernel, 16, 16, 16);
            var readback = AsyncGPUReadback.Request(target, 0);
            readback.WaitForCompletion();
            if (readback.hasError)
                throw new Exception("Noise texture GPU readback failed.");
            var texture = new Texture3D(128, 128, 128, TextureFormat.RGBAHalf, false)
            {
                name = "NubisNoise",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var values = new ushort[128 * 128 * 128 * 4];
            int offset = 0;
            for (int layer = 0; layer < readback.layerCount; layer++)
            {
                var slice = readback.GetData<ushort>(layer).ToArray();
                Array.Copy(slice, 0, values, offset, slice.Length);
                offset += slice.Length;
            }
            if (offset != values.Length)
                throw new Exception("Unexpected noise texture size.");
            texture.SetPixelData(values, 0);
            texture.Apply(false, true);
            AssetDatabase.CreateAsset(texture, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            var saved = AssetDatabase.LoadAssetAtPath<Texture3D>(assetPath);
            if (!saved || !EditorUtility.IsPersistent(saved))
                throw new Exception("Noise asset was not saved as a persistent Texture3D.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            material.SetTexture("_NubisNoiseTex", saved);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
        }
        finally
        {
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
