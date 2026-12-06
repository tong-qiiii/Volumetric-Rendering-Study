using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class SunsetAerialSetup
{
    public static void Apply(Scene scene)
    {
        var roots=scene.GetRootGameObjects();
        var camera=roots.First(x=>x.name=="Main Camera");
        var marker=camera.GetComponent<SunsetAerialPerspective>();
        if(!marker)marker=camera.AddComponent<SunsetAerialPerspective>();
        marker.lighting=roots.First(x=>x.name=="Sunset stages").GetComponent<SunsetSeaLighting>();
        var renderer=AssetDatabase.LoadAssetAtPath<ScriptableRendererData>("Assets/Settings/PC_Renderer.asset");
        var feature=renderer.rendererFeatures.OfType<SunsetAerialFeature>().FirstOrDefault();
        if(!feature)
        {
            feature=ScriptableObject.CreateInstance<SunsetAerialFeature>();
            feature.name="Sunset camera aerial perspective";
            feature.hideFlags=HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(feature,renderer);
            renderer.rendererFeatures.Add(feature);
        }
        feature.compositeShader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/AerialPerspectiveComposite.shader");
        feature.SetActive(true);
        EditorUtility.SetDirty(feature);
        // Keep renderer feature IDs aligned without changing existing SSAO settings.
        var serialized=new SerializedObject(renderer);
        var map=serialized.FindProperty("m_RendererFeatureMap");
        map.arraySize=renderer.rendererFeatures.Count;
        for(int i=0;i<map.arraySize;i++)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renderer.rendererFeatures[i],out string guid,out long id);
            map.GetArrayElementAtIndex(i).longValue=id;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        renderer.SetDirty();
        EditorUtility.SetDirty(renderer);
        AssetDatabase.SaveAssets();
    }
}
