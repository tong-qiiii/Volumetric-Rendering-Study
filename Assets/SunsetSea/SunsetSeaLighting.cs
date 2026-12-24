using UnityEngine;
using UnityEngine.InputSystem;

public enum CloudSculptModel { Original, Peaked, CloudBanks, DetailedBanks, LabSmooth, LabEroded, FairWeather, FairWeatherDetail, WindSheared, WeatherBanks, StormBase, StormDetail, StormShear, Painted }

// Initialize the stage before the first-person controller clones its quality material.
[DefaultExecutionOrder(-100)]
public sealed class SunsetSeaLighting : MonoBehaviour
{
    public Light sun;
    public Renderer clouds;
    public Material sky;
    Material cloudInstance, skyInstance;
    public bool groundView;
    public bool stormView;
    [InspectorName("展示模式采样优化"),Tooltip("均衡和快速档跳过空区，并复用光场。高画质和科研对比保留原采样。")]
    public bool optimizeShowcase=true;
    public int Phase {get; private set;} = 1;
    public float Azimuth {get; private set;}
    public float Elevation {get; private set;}
    public CloudViewPanel Controls {get; private set;}
    public Material Medium => clouds.sharedMaterial;
    public bool Marine => Medium.HasProperty("_MarineWind");
    public bool WaterShadows => Medium.GetFloat("_WaterShadows")>.5f;
    public bool WindPaused {get; private set;}
    bool rainEnabled, lightningEnabled, weatherSound=true;
    public bool RainEnabled { get=>stormView && rainEnabled; set=>rainEnabled=stormView && value; }
    public bool LightningEnabled { get=>stormView && lightningEnabled; set=>lightningEnabled=stormView && value; }
    public bool WeatherSound { get=>stormView && weatherSound; set=>weatherSound=value; }
    float rainAmount=.68f, lightningInterval=7;
    public float RainAmount
    {
        get=>rainAmount;
        set
        {
            RainEnabled=value>0;
            if(RainEnabled)rainAmount=Mathf.Clamp01(value);
        }
    }
    public float LightningInterval
    {
        get=>lightningInterval;
        set=>lightningInterval=Mathf.Clamp(value,3,20);
    }
    CloudWeather weather;
    bool trialStrike;
    bool WeatherAllowed=>stormView && !Research && Study?.Running!=true;
    public float WeatherFlash=>WeatherAllowed && weather!=null ? weather.Flash : 0;
    public float ThunderDistance=>weather?.ThunderDistance??0;
    public float ThunderDelay=>ThunderDistance/CloudWeatherAudio.SoundSpeed;
    public float LocalRain=>WeatherAllowed && RainEnabled && weather!=null ? weather.LocalRain : 0;
    public bool WeatherAudioActive=>weather?.AudioActive==true;
    public string WeatherNote=>!stormView ? string.Empty :
        weather?.NoTarget==true ? "视野内未找到可放电的云" :
        ThunderDistance>0 ? $"雷距 {ThunderDistance:F0} m   延迟 {ThunderDelay:F2} s" :
        RainEnabled ? LocalRain>.01f ? $"当前位置雨量 {LocalRain:P0}" : "当前位置无雨" : "仅在云下降雨";
    public void TriggerLightning()
    {
        if(WeatherAllowed)trialStrike=true;
    }
    void WeatherKeys(Keyboard keys)
    {
        if(!WeatherAllowed)return;
        if(keys.gKey.wasPressedThisFrame)RainEnabled=!RainEnabled;
        if(keys.jKey.wasPressedThisFrame)LightningEnabled=!LightningEnabled;
        if(keys.kKey.wasPressedThisFrame)TriggerLightning();
        if(keys.nKey.wasPressedThisFrame)WeatherSound=!WeatherSound;
    }
    void UpdateWeather()
    {
        if(!stormView || !viewCamera)
        {
            if(weather!=null)ReleaseWeather();
            return;
        }
        if(WeatherAllowed && (RainEnabled || LightningEnabled || trialStrike))
            weather??=new CloudWeather(this,viewCamera);
        weather?.Tick(WeatherAllowed,WindPaused,trialStrike);
        trialStrike=false;
    }
    void ReleaseWeather()
    {
        weather?.Dispose();
        weather=null;
        trialStrike=false;
    }
    void ResetWeather()
    {
        ReleaseWeather();
        RainEnabled=LightningEnabled=stormView;
        rainAmount=.68f;
        lightningInterval=7;
    }
    public bool RollingClouds => stormView || !groundView;
    public float RollSpeed {get; set;} = 1f;
    public bool Research { get; private set; }
    public CloudViewStudy Study { get; private set; }
    public ForestExplorer Explorer { get; private set; }
    Camera viewCamera;
    float elapsed;
    Vector3 initialPhase, windVelocity;
    Material presentation;
    static readonly string[] profileFields={
        "_ViewSteps","_LightSteps","_SkySteps","_RefineView","_LightExtinction","_ScatteringAlbedo",
        "_MieDiameter","_MSContribution","_MSExtinction","_MSPhase","_BeamStrength",
        "_AerialMode","_SceneShadows","_CloudBounce","_HybridStyle"
    };
    public int SimpleShape => (int)(stormView ? CloudSculptModel.StormBase : groundView ? CloudSculptModel.FairWeather : CloudSculptModel.CloudBanks);
    public int WeatherShape => (int)(stormView ? CloudSculptModel.StormShear : groundView ? CloudSculptModel.WindSheared : CloudSculptModel.WeatherBanks);
    public int Mode => Mathf.RoundToInt(Medium.GetFloat("_CloudLightingMode"));
    float defaultDensity, defaultAmount;
    Color disk;
    float diskStrength;
    float shaftStrength=1;
    public readonly CloudLightVolume transport = new CloudLightVolume();
    public readonly RidgeShadowVolume ridgeField = new RidgeShadowVolume();
    [System.NonSerialized] public bool ridgeShadows=true;
    [System.NonSerialized] public bool skyLookup=true;
    bool FastSampling(Material m) =>
        optimizeShowcase && Explorer && Explorer.QualityName!="High" && !Research &&
        m.GetFloat("_RefineView")<2.5f;

    // Bind each side of a visual comparison to its own density/lighting field.
    public void BindCloudSampling(CloudLightVolume source)
    {
        var material=clouds.sharedMaterial;
        source.Bind(clouds,sun,cacheExtinction:FastSampling(material));
        SetShadowSampling(material,source);
    }
    public void SetShadowSampling(Material material,CloudLightVolume source=null)
    {
        bool fast=FastSampling(material);
        material.SetFloat("_ShowcaseFast",fast?1:0);
        if(material.HasProperty("_MarineWind"))return;
        int mode=Mathf.RoundToInt(material.GetFloat("_CloudLightingMode"));
        bool cached=Explorer && Explorer.QualityName!="High" && !Research
            && (fast || CloudMethods.UsesField(mode)) && material.GetFloat("_FieldReady")>.5f;
        (source??transport).BindActiveCells(material,fast && cached);
        const string keyword="CLOUD_GRID_SHADOWS";
        if(cached==material.IsKeywordEnabled(keyword))return;
        if(cached)material.EnableKeyword(keyword);
        else material.DisableKeyword(keyword);
    }

    public void RefreshTransport()
    {
        BindCloudSampling(transport);
        ridgeField.Bind(clouds.sharedMaterial,gameObject.scene,sun,ridgeShadows && !Research);
        transport.BindSky(sky,clouds.sharedMaterial,sun,skyLookup);
    }
    void LateUpdate()
    {
        if(!Research && !WindPaused && !Study.Running)
            elapsed+=Time.deltaTime*(RollingClouds ? RollSpeed : 1f);
        if(Marine)Medium.SetFloat("_MarineTime",elapsed);
        else
        {
            // xyz translates the whole volume. w drives the repeating local
            // flow, shared by every ray, the light grid and the terrain.
            Vector4 phase=initialPhase+windVelocity*elapsed;
            if(RollingClouds)phase.w=Mathf.Repeat(elapsed,120f)/120f;
            Medium.SetVector("_CloudWindPhase",phase);
        }
        // Suppress transient weather before the study submits its first frame.
        UpdateWeather();
        RefreshTransport();
        Study.Tick();
    }
    void OnDisable()
    {
        ReleaseWeather();
        Study?.Clear();
        Controls?.Hide();
        if(Application.isPlaying && cloudInstance && clouds && clouds.sharedMaterial)
        {
            var m=clouds.sharedMaterial;
            m.SetFloat("_ShowcaseFast",0);
            if(m.HasProperty("_ActiveReady"))
            {
                m.SetFloat("_ActiveReady",0);
                m.DisableKeyword("CLOUD_GRID_SHADOWS");
                m.SetTexture("_ActiveCells",null);
            }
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
        int phase = Phase = Mathf.Clamp(index, 0, 2);
        bool day = groundView && phase==0;
        float[] elevation = {day ? (Marine ? 48 : 37) : 20, 4, -6};
        Color[] sunlight = {new Color(1,.87f,.67f), new Color(1,.45f,.20f), new Color(.53f,.45f,.72f)};
        float[] energy = {.65f,.55f,.08f};
        // The old residual below-horizon light becomes an artificial bright spot
        // with a narrow Mie forward peak. Fade direct sunlight across the horizon.
        float visibleSun = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.5f, 0.5f, elevation[phase]));
        sun.color = day ? new Color(1,.975f,.93f) : sunlight[phase];
        diskStrength = day ? (Marine ? 2.3f : 2.1f) : energy[phase];
        disk = day ? new Color(5,4.8f,4.4f) : new Color(2.5f,1.3f,.55f);
        var material = clouds.sharedMaterial;
        if(Marine)material.SetFloat("_MarinePhase",phase);
        material.SetColor("_SkyFillColor", phase==2 ? new Color(.32f,.38f,.69f) : new Color(.55f,.66f,.9f));
        material.SetFloat("_SkyFillStrength", day ? .65f : phase==2 ? .24f : .38f);
        material.SetFloat("_AmbientStrength",day ? .22f : .07f);
        sky.SetColor("_Horizon", day ? new Color(.8f,.91f,1) : phase==0 ? new Color(.72f,.65f,.48f) : phase==1 ? new Color(.72f,.38f,.22f) : new Color(.22f,.16f,.30f));
        sky.SetColor("_Zenith", day ? new Color(.08f,.36f,.76f) : phase==0 ? new Color(.12f,.32f,.57f) : phase==1 ? new Color(.16f,.18f,.38f) : new Color(.025f,.035f,.10f));
        RenderSettings.ambientLight = day ? new Color(.53f,.64f,.78f) : phase==2 ? new Color(.08f,.10f,.19f) : new Color(.22f,.25f,.32f);
        if(stormView && day)
        {
            sun.color=new Color(1,.874f,.71f);
            diskStrength=1.85f;
            material.SetFloat("_AmbientStrength",.055f);
            material.SetFloat("_SkyFillStrength",.33f);
            sky.SetColor("_Horizon",new Color(.68f,.77f,.88f));
            sky.SetColor("_Zenith",new Color(.045f,.12f,.28f));
            RenderSettings.ambientLight=new Color(.34f,.40f,.52f);
            SetSun(273,26,diskStrength);
        }
        else SetSun(day ? (Marine ? 61 : 65) : 15,elevation[phase],diskStrength*visibleSun);
    }
    public void SetSun(float azimuth, float elevation, float intensity)
    {
        Study?.Invalidate();
        Azimuth=Mathf.Clamp(azimuth,0,360);
        Elevation=Mathf.Clamp(elevation,-90,90);
        sun.transform.rotation=Quaternion.Euler(Elevation,Azimuth-180,0);
        sun.intensity=Mathf.Clamp(intensity,0,8);
        sky.SetVector("_SunDirection",-sun.transform.forward);
        sky.SetColor("_SunColor",disk*(sun.intensity/Mathf.Max(.1f,diskStrength)));
        var material=Medium;
        if(material.HasProperty("_AerialMode"))
        {
            material.SetColor("_AerialHorizon",sky.GetColor("_Horizon"));
            material.SetColor("_AerialZenith",sky.GetColor("_Zenith"));
            material.SetVector("_AerialSunDirection",sky.GetVector("_SunDirection"));
            material.SetColor("_AerialSunColor",sky.GetColor("_SunColor"));
        }
    }
    public void SetMode(int mode)
    {
        Study?.Invalidate();
        if(CloudMethods.Index(mode)<0)mode=CloudMethods.Mode(0);
        CloudMethods.Select(Medium,mode,research:Research);
    }

    public void SetResearch(bool value)
    {
        if(value==Research || Study.Running)return;
        var m=Medium;
        if(value && Marine)
        {
            transport.Bind(clouds,sun);
            if(m.GetFloat("_FieldReady")<.5f)
            {
                Study.Message="海上科研模式需要可写三维纹理";
                return;
            }
        }
        Research=value;
        Study.Clear();
        if(Explorer)Explorer.LockQuality=value;
        if(value)
        {
            presentation=new Material(m);
            CloudMethods.ResearchProfile(m);
        }
        else
        {
            foreach(var field in profileFields)
                if(m.HasProperty(field))m.SetFloat(field,presentation.GetFloat(field));
            if(m.HasProperty("_FogColor"))m.SetColor("_FogColor",presentation.GetColor("_FogColor"));
            Destroy(presentation);
        }
        SetMode(Mode);
    }
    public void ResetViewSettings()
    {
        Study.Clear();
        ResetWeather();
        WindPaused=false;
        RollSpeed=1f;
        elapsed=0;
        SetPhase(groundView ? 0 : 1);
        Medium.SetFloat("_HybridStyle",.5f);
        Medium.SetFloat("_Density",defaultDensity);
        Medium.SetFloat("_Coverage",defaultAmount);
        Medium.SetFloat("_CloudSculpt",WeatherShape);
        Medium.SetFloat("_RefineView",2);
        Medium.SetFloat("_BeamStrength",groundView || Research ? 0 : 3.2f);
        if(Research)
        {
            presentation.SetFloat("_BeamStrength",groundView ? 0 : 3.2f);
            presentation.SetFloat("_HybridStyle",.5f);
            presentation.SetFloat("_RefineView",2);
        }
        skyLookup=true;
        ridgeShadows=!groundView;
        if(TryGetComponent<SunsetCloudShadows>(out var shadows))shadows.shadowsEnabled=true;
        if(Marine)
        {
            Medium.SetFloat("_WaterShadows",1);
        }
        SetMode(4);
    }
    void Start()
    {
        cloudInstance = new Material(clouds.sharedMaterial); clouds.sharedMaterial = cloudInstance;
        skyInstance = new Material(sky); sky=skyInstance; RenderSettings.skybox=sky;
        Medium.SetFloat("_CloudSculpt",WeatherShape);
        if(!Marine)
        {
            // Match the cloud and terrain haze. Keep near silhouettes crisp
            // and lift distant ridges toward the sky radiance.
            Medium.SetFloat("_AerialDensity",stormView ? .00085f : groundView ? .0029f : .0039f);
            Medium.SetFloat("_AerialStart",groundView ? 42 : 30);
            Medium.SetFloat("_AerialScaleHeight",260);
        }
        defaultDensity=Medium.GetFloat("_Density");
        defaultAmount=Medium.GetFloat("_Coverage");
        ridgeShadows=!groundView;
        SetPhase(groundView ? 0 : 1);
        if(!Marine)
        {
            // Drive both the volume and terrain shadows with the same pausable clock.
            initialPhase=Medium.GetVector("_CloudWindPhase");
            windVelocity=((Vector3)Medium.GetVector("_WindDirection")).normalized*Medium.GetFloat("_NoiseSpeed");
            Medium.SetFloat("_NoiseSpeed",0);
        }
        foreach(var root in gameObject.scene.GetRootGameObjects())
            if(root.TryGetComponent<ForestExplorer>(out var walker)){Explorer=walker;break;}
        if(Explorer)viewCamera=Explorer.GetComponent<Camera>();
        ResetWeather();
        Study=new CloudViewStudy(this);
        Controls=new CloudViewPanel(this);
    }
    public void TogglePause()
    {
        if(!Research && !Study.Running)WindPaused=!WindPaused;
    }
    public void CycleShape()
    {
        if(Study.Running)return;
        Study.Invalidate();
        int simple=SimpleShape;
        int current=Mathf.RoundToInt(Medium.GetFloat("_CloudSculpt"));
        Medium.SetFloat("_CloudSculpt",current==WeatherShape ? simple+1 : current==simple+1 ? simple : WeatherShape);
    }
    void Update()
    {
        Controls?.Poll();
        if(Study.Running)return;
        var keys=Keyboard.current;if(keys==null)return;
        WeatherKeys(keys);
        bool sunEffects=!Research && !groundView && CloudMethods.UsesField(Mode);
        if((Explorer && Explorer.Captured) || keys.f3Key.wasPressedThisFrame || keys.f6Key.wasPressedThisFrame ||
           (!Research && (keys.f2Key.wasPressedThisFrame || keys.f7Key.wasPressedThisFrame)) ||
           (sunEffects && (keys.f8Key.wasPressedThisFrame || keys.f9Key.wasPressedThisFrame)))
            Study.Invalidate();
        if(keys.pKey.wasPressedThisFrame)TogglePause();
        if(keys.digit1Key.wasPressedThisFrame)SetPhase(0);
        if(keys.digit2Key.wasPressedThisFrame)SetPhase(1);
        if(keys.digit3Key.wasPressedThisFrame)SetPhase(2);
        if(keys.f6Key.wasPressedThisFrame)skyLookup=!skyLookup;
        if(keys.f4Key.wasPressedThisFrame)
        {
            SetMode(CloudMethods.Mode((CloudMethods.Index(Mode)+1)%CloudMethods.Names.Length));
        }
        if(keys.f5Key.wasPressedThisFrame)CycleShape();
        if(!Research && keys.f7Key.wasPressedThisFrame)
        {
            var mat=clouds.sharedMaterial;
            mat.SetFloat("_RefineView",mat.GetFloat("_RefineView")>1.5f?1:2);
        }
        if(sunEffects && keys.f9Key.wasPressedThisFrame)ridgeShadows=!ridgeShadows;
        if(sunEffects && keys.f8Key.wasPressedThisFrame)
        {
            var mat=clouds.sharedMaterial;
            float current=mat.GetFloat("_BeamStrength");
            if(current>0)shaftStrength=current;
            mat.SetFloat("_BeamStrength",current>0 ? 0 : shaftStrength);
        }
        if(keys.f3Key.wasPressedThisFrame)
        {
            if(Marine)Medium.SetFloat("_WaterShadows",WaterShadows ? 0 : 1);
            var shadows=GetComponent<SunsetCloudShadows>();
            if(shadows)shadows.shadowsEnabled=!shadows.shadowsEnabled;
        }
    }
    void OnDestroy()
    {
        Study?.Clear();
        if(presentation)Destroy(presentation);
        Controls?.Dispose();
        if(cloudInstance)Destroy(cloudInstance);
        if(skyInstance)Destroy(skyInstance);
    }
}
