using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class SunsetCloudDisplay
{
    public static void Apply(Scene scene)
    {
        const string path = "Assets/SunsetSea/Cloud HDR display.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (!profile)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Cloud HDR display";
            AssetDatabase.CreateAsset(profile, path);
        }
        if (!profile.TryGet<Tonemapping>(out var tone))
        {
            tone = profile.Add<Tonemapping>();
            AssetDatabase.AddObjectToAsset(tone, profile);
        }
        tone.mode.Override(TonemappingMode.ACES);
        if (!profile.TryGet<ColorAdjustments>(out var color))
        {
            color = profile.Add<ColorAdjustments>();
            AssetDatabase.AddObjectToAsset(color, profile);
        }
        color.postExposure.Override(0);
        EditorUtility.SetDirty(tone);
        EditorUtility.SetDirty(color);
        EditorUtility.SetDirty(profile);
        var root = scene.GetRootGameObjects().FirstOrDefault(x => x.name == "Cloud HDR display");
        if (!root)
        {
            root = new GameObject("Cloud HDR display");
            SceneManager.MoveGameObjectToScene(root, scene);
        }
        var volume = root.GetComponent<Volume>();
        if (!volume) volume = root.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100;
        volume.sharedProfile = profile;
        AssetDatabase.SaveAssets();
    }
}
