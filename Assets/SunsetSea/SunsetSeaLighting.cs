using UnityEngine;
using UnityEngine.InputSystem;

// Initialize the stage before the first-person controller clones its quality material.
[DefaultExecutionOrder(-100)]
public sealed class SunsetSeaLighting : MonoBehaviour
{
    public Light sun;
    public Renderer clouds;
    public Material sky;
    Material cloudInstance, skyInstance;
    int phase = 1;
    float shaftStrength=1;
    static readonly string[] modes={"Double HG","HG-Draine + bounce","Octaves","Beer-Powder","3D transport","Single HG-Draine"};
    public readonly CloudLightVolume transport = new CloudLightVolume();
    public readonly RidgeShadowVolume ridgeField = new RidgeShadowVolume();
    [System.NonSerialized] public bool ridgeShadows=true;
    [System.NonSerialized] public bool skyLookup=true;
    public void RefreshTransport()
    {
        transport.Bind(clouds,sun);
        ridgeField.Bind(clouds.sharedMaterial,gameObject.scene,sun,ridgeShadows);
        transport.BindSky(sky,clouds.sharedMaterial,sun,skyLookup);
    }
    void LateUpdate() => RefreshTransport();
    void OnDisable()
    {
        if(Application.isPlaying && cloudInstance && clouds && clouds.sharedMaterial)
        {
            clouds.sharedMaterial.SetFloat("_FieldReady",0);
            clouds.sharedMaterial.SetFloat("_BeamReady",0);
            clouds.sharedMaterial.SetFloat("_RidgeReady",0);
            clouds.sharedMaterial.SetFloat("_SkyViewBlend",0);
            if(skyInstance)skyInstance.SetFloat("_SkyViewBlend",0);
        }
        transport.Dispose();
        ridgeField.Dispose();
    }
    public void SetPhase(int index)
    {
        phase = Mathf.Clamp(index, 0, 2);
        float[] elevation = {20, 4, -6};
        Color[] sunlight = {new Color(1,.87f,.67f), new Color(1,.45f,.20f), new Color(.53f,.45f,.72f)};
        float[] energy = {.65f,.55f,.08f};
        sun.transform.rotation = Quaternion.Euler(elevation[phase], -165, 0);
        // The old residual below-horizon light becomes an artificial bright spot
        // with a narrow Mie forward peak. Fade direct sunlight across the horizon.
        float visibleSun = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.5f, 0.5f, elevation[phase]));
        sun.color = sunlight[phase]; sun.intensity = energy[phase] * visibleSun;
        var material = clouds.sharedMaterial;
        material.SetColor("_SkyFillColor", phase==2 ? new Color(.32f,.38f,.69f) : new Color(.55f,.66f,.9f));
        material.SetFloat("_SkyFillStrength", phase==2 ? .24f : .38f);
        sky.SetVector("_SunDirection", -sun.transform.forward);
        sky.SetColor("_Horizon", phase==0 ? new Color(.72f,.65f,.48f) : phase==1 ? new Color(.72f,.38f,.22f) : new Color(.22f,.16f,.30f));
        sky.SetColor("_Zenith", phase==0 ? new Color(.12f,.32f,.57f) : phase==1 ? new Color(.16f,.18f,.38f) : new Color(.025f,.035f,.10f));
        sky.SetColor("_SunColor", phase==2 ? Color.black : new Color(2.5f,1.3f,.55f));
        RenderSettings.ambientLight = phase==2 ? new Color(.08f,.10f,.19f) : new Color(.22f,.25f,.32f);
        if(material.HasProperty("_AerialMode"))
        {
            material.SetColor("_AerialHorizon",sky.GetColor("_Horizon"));
            material.SetColor("_AerialZenith",sky.GetColor("_Zenith"));
            material.SetVector("_AerialSunDirection",sky.GetVector("_SunDirection"));
            material.SetColor("_AerialSunColor",sky.GetColor("_SunColor"));
        }
    }
    void Start()
    {
        cloudInstance = new Material(clouds.sharedMaterial); clouds.sharedMaterial = cloudInstance;
        skyInstance = new Material(sky); sky=skyInstance; RenderSettings.skybox=sky;
        SetPhase(1);
    }
    void Update()
    {
        var keys=Keyboard.current;if(keys==null)return;
        if(keys.digit1Key.wasPressedThisFrame)SetPhase(0);
        if(keys.digit2Key.wasPressedThisFrame)SetPhase(1);
        if(keys.digit3Key.wasPressedThisFrame)SetPhase(2);
        if(keys.f6Key.wasPressedThisFrame)skyLookup=!skyLookup;
        if(keys.f4Key.wasPressedThisFrame)
        {
            var mat=clouds.sharedMaterial;
            int current=Mathf.RoundToInt(mat.GetFloat("_CloudLightingMode"));
            mat.SetFloat("_CloudLightingMode",current>=5?0:current+1);
        }
        if(keys.f5Key.wasPressedThisFrame)
        {
            var mat=clouds.sharedMaterial;
            mat.SetFloat("_CloudSculpt",mat.GetFloat("_CloudSculpt")>2.5f?2:3);
        }
        if(keys.f7Key.wasPressedThisFrame)
        {
            var mat=clouds.sharedMaterial;
            mat.SetFloat("_RefineView",mat.GetFloat("_RefineView")>1.5f?1:2);
        }
        if(keys.f9Key.wasPressedThisFrame)ridgeShadows=!ridgeShadows;
        if(keys.f8Key.wasPressedThisFrame)
        {
            var mat=clouds.sharedMaterial;
            float current=mat.GetFloat("_BeamStrength");
            if(current>0)shaftStrength=current;
            mat.SetFloat("_BeamStrength",current>0 ? 0 : shaftStrength);
        }
        if(keys.f3Key.wasPressedThisFrame)
        {
            var shadows=GetComponent<SunsetCloudShadows>();
            if(shadows)shadows.shadowsEnabled=!shadows.shadowsEnabled;
        }
    }
    void OnGUI()
    {
        var shadows=GetComponent<SunsetCloudShadows>();
        var mat=clouds.sharedMaterial;
        int mode=Mathf.Clamp(Mathf.RoundToInt(mat.GetFloat("_CloudLightingMode")),0,5);
        string label=mode==4 && mat.GetFloat("_FieldReady")<0.5f ? "Octaves (fallback)" : modes[mode];
        float shape=mat.GetFloat("_CloudSculpt");
        string shapeName=shape>2.5f ? "Detailed banks" : shape>1.5f ? "Cloud banks" : shape>0.5f ? "Peaked" : "Original";
        float sampling=mat.GetFloat("_RefineView");
        string grid=sampling>2.5f ? "Midpoint" : sampling>1.5f ? "Integrated x2" : "Legacy";
        GUI.Label(new Rect(16,70,900,26),"F4 Lighting: "+label+"    F5 Shape: "+shapeName+
            "    F6 Sky LUT: "+(mat.GetFloat("_SkyViewBlend")>0?"ON":"OFF")+"    F7 Sampling: "+grid);
        string shafts=mat.GetFloat("_BeamStrength")<=0 ? "OFF" :
            mat.GetFloat("_BeamReady")>.5f ? "ON" :
            sun.intensity<=0 ? "No sunlight" : mode!=4 ? "Select 3D transport" : "Unavailable";
        string ridge=!ridgeShadows ? "OFF" : mat.GetFloat("_RidgeReady")>.5f ? "ON" :
            sun.intensity<=0 ? "No sunlight" : mode!=4 ? "Select 3D transport" : "Unavailable";
        GUI.Label(new Rect(16,95,750,26),"F8 Sun shafts: "+shafts+"    F9 Ridge shadows in air: "+ridge);
        GUI.Label(new Rect(16,45,750,26),"1 Before sunset    2 Sunset    3 After sunset"+
            (shadows ? "    F3 Cloud shadows "+(shadows.shadowsEnabled ? "ON" : "OFF") : ""));
    }
    void OnDestroy(){if(cloudInstance)Destroy(cloudInstance);if(skyInstance)Destroy(skyInstance);}
}
