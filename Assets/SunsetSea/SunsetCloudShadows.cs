using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways]
public sealed class SunsetCloudShadows : MonoBehaviour
{
    public SunsetSeaLighting lighting;
    public bool shadowsEnabled = true;
    [HideInInspector] public bool castWhenCloudHidden;
    [HideInInspector] public bool diagnosticVisibility;
    [Range(16,512)] public int samples = 256;

    void OnEnable() { RenderPipelineManager.beginCameraRendering += BeforeCamera; }
    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        Shader.SetGlobalFloat("_CloudShadowEnabled",0);
        Shader.SetGlobalFloat("_CloudShadowCached",0);
        Shader.SetGlobalTexture("_CloudShadowGrid",null);
        Shader.SetGlobalFloat("_CloudShadowDebug",0);
    }
    void BeforeCamera(ScriptableRenderContext context,Camera camera)
    {
        // Multiple preview scenes must use their own cloud material and transform.
        bool sameScene=camera.scene==gameObject.scene;
        if(!sameScene)return;
        Shader.SetGlobalFloat("_CloudShadowDebug",diagnosticVisibility ? 1 : 0);
        var material=lighting && lighting.clouds ? lighting.clouds.sharedMaterial : null;
        bool active=shadowsEnabled && material && (lighting.clouds.enabled || castWhenCloudHidden)
            && material.GetFloat("_NubisShape")>0.5f;
        Shader.SetGlobalFloat("_CloudShadowEnabled",active ? 1 : 0);
        var grid=active && !diagnosticVisibility && material.HasProperty("_ShowcaseFast") &&
            material.GetFloat("_ShowcaseFast")>.5f && material.IsKeywordEnabled("CLOUD_GRID_SHADOWS") &&
            material.GetFloat("_FieldReady")>.5f ? material.GetTexture("_LightField") : null;
        Shader.SetGlobalFloat("_CloudShadowCached",grid ? 1 : 0);
        if(!active)return;
        Shader.SetGlobalTexture("_CloudShadowGrid",grid ? grid : material.GetTexture("_NubisNoiseTex"));
        Shader.SetGlobalTexture("_NubisNoiseTex",material.GetTexture("_NubisNoiseTex"));
        Shader.SetGlobalMatrix("_CloudShadowWorldToLocal",lighting.clouds.transform.worldToLocalMatrix);
        Shader.SetGlobalFloat("_CloudShadowSculpt",material.GetFloat("_CloudSculpt"));
        Shader.SetGlobalFloat("_CloudShadowDensity",material.GetFloat("_Density"));
        Shader.SetGlobalFloat("_CloudShadowCoverage",material.GetFloat("_Coverage"));
        Shader.SetGlobalFloat("_CloudShadowSteps",samples);
        Shader.SetGlobalVector("_CloudShadowPhase",material.GetVector("_CloudWindPhase"));
        Vector3 wind=material.GetVector("_WindDirection");
        wind/=Mathf.Max(wind.magnitude,0.0001f);
        Shader.SetGlobalVector("_CloudShadowWind",new Vector4(wind.x,wind.y,wind.z,material.GetFloat("_NoiseSpeed")));
    }
}
