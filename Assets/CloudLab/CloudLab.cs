using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Only render on a change of experimental conditions. Viewing, panning and
// inspecting the pair never change the original two linear HDR samples.
public sealed class CloudLab : MonoBehaviour
{
    public Camera sampleCamera;
    public Light source;
    public Renderer specimen;
    public GameObject probes;
    public Shader comparison;
    public const int Width = 1280, Height = 720;
    public const int Pair = 0, Wipe = 1, Difference = 2, Left = 3, Right = 4;
    public const int Phase = 1, Shadow = 2, Sampling = 3, Shape = 4, Depth = 5, Octaves = 6;
    public const int Transport = 7;
    public static readonly string[] Tests = { "多重散射", "相位函数", "自阴影", "视线积分", "云边侵蚀", "深度裁剪", "散射近似", "散射研究" };
    public static readonly string[] Methods = CloudMethods.Names;
    public int LeftMethod { get; private set; } = CloudMethods.Index((int)CloudLightingModel.Octaves);
    public int RightMethod { get; private set; } = CloudMethods.Index((int)CloudLightingModel.LightVolume);
    public string NameOf(bool right) => Test==Transport ? Methods[right ? RightMethod : LeftMethod] : (right ? B : A)[Test];
    public bool Reverted(bool right) => Fallback && (Test==Transport ? CloudMethods.UsesField(CloudMethods.Mode(right ? RightMethod : LeftMethod)) : right);

    public void SelectMethods(int left, int right)
    {
        if(Test!=Transport || left==right || left<0 || left>=Methods.Length || right<0 || right>=Methods.Length)
            throw new ArgumentException("Select two different methods in experiment 08.");
        LeftMethod=left;
        RightMethod=right;
        Redraw(true);
    }
    public static readonly string[] A = {
        "单次散射", "双瓣 HG", "不计云内遮光", "抖动步进  /  32 段", "基础轮廓", "忽略场景深度", "四阶参数近似" };
    public static readonly string[] B = {
        "三维光场", "HG–Draine", "太阳方向 8 步", "分段积分  /  32 段", "多尺度侵蚀", "按场景深度截断", "三维光场" };
    public static readonly string[] Hints = {
        "看背光面与底部凹陷。间接光能否照亮直射光到不了的位置？",
        "观察朝向光源的亮斑范围。切换逆光、侧光和顺光，比较角向响应。",
        "看向光面和背光面的亮度差。两侧仅改变太阳射线的采样步数。",
        "放大云边观察条带和颗粒。两侧区间上限相同，密度读取次数不同。",
        "看云顶与薄边的破碎程度。大尺度轮廓、光照模型和消光系数保持一致。",
        "三根标尺从左至右分别位于云前、云中、云后。最左侧不应被背后的云覆盖。",
        "看底部和云瓣交界。比较经验分阶与三维网格中传播的间接光。" };
    public static readonly string[] Angles = { "逆光", "侧光", "顺光" };
    public enum Lighting { Fixed, Enhanced }
    public static readonly string[] LightingNames = { "固定光强", "视觉增强" };
    // Pitch, yaw and direct intensity, in the same order as Angles.
    static readonly Vector3[] EnhancedLights = {
        new Vector3(12,-175,.28f), new Vector3(14,-111,2.50f), new Vector3(20,15,3.80f)
    };
    static readonly float[] FixedYaw = { -173,-103,-21 };
    public static readonly float[] Density = { .045f, .10f, .19f };
    public Lighting LightMode { get; private set; }
    public string LightModeName => LightingNames[(int)LightMode];
    public const float MaxSun = 8;
    public float SunStrength { get; private set; }
    public float Ambient { get; private set; }
    public float Azimuth { get; private set; }
    public float Elevation { get; private set; }
    public bool CustomDirection => Azimuth!=PresetLight.y+180 || Elevation!=PresetLight.x;
    public string DirectionName => CustomDirection ? "自定义" : Angles[Angle];
    public bool Adjusted => CustomDirection || SunStrength!=PresetLight.z || Ambient!=DefaultAmbient;
    float DefaultAmbient => LightMode == Lighting.Enhanced ? .009f : .045f;
    public float SkyFill => LightMode == Lighting.Enhanced ? .032f : .12f;
    public int Test { get; private set; }
    public int Angle { get; private set; }
    public int Thickness { get; private set; } = 1;
    public bool Fallback { get; private set; }
    public RenderTexture First { get; private set; }
    public RenderTexture Second { get; private set; }
    public RenderTexture Analysis { get; private set; }
    public RenderTexture RawA { get; private set; }
    public RenderTexture RawB { get; private set; }
    public CloudLabStudy Study { get; private set; }

    Material original, medium, display;
    readonly CloudLightVolume field = new(), hybrid = new();
    CloudLabPanel panel;
    bool previousCamera, previousProbes;
    Quaternion previousLight;
    float previousIntensity;

    void Start()
    {
        Initialize();
        // Play opens in demonstration mode. Offline captures use the fixed preset.
        LightMode = Lighting.Enhanced;
        Preset(0);
        panel = new CloudLabPanel(this);
    }

    void Update()
    {
        Study?.Tick();
        panel?.Poll();
    }

    void OnDisable() => Study?.Cancel();

    static RenderTexture Target(string label, bool hdr)
    {
        var rt = new RenderTexture(Width,Height,hdr ? 24 : 0,
            hdr ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32,
            hdr ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB)
        { name = label, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        rt.Create();
        return rt;
    }

    public void Initialize()
    {
        if (medium) return;
        previousCamera = sampleCamera.enabled;
        previousLight = source.transform.rotation;
        previousIntensity = source.intensity;
        previousProbes = probes.activeSelf;
        original = specimen.sharedMaterial;
        medium = new Material(original) { hideFlags = HideFlags.HideAndDontSave };
        specimen.sharedMaterial = medium;
        sampleCamera.enabled = false;
        display = new Material(comparison) { hideFlags = HideFlags.HideAndDontSave };
        RawA = Target("A linear",true);
        RawB = Target("B linear",true);
        First = Target("A display",false);
        Second = Target("B display",false);
        Analysis = Target("Lab inspection",false);
        display.SetTexture("_Other",RawB);
        Study = new CloudLabStudy(this);
        // The first URP request in a fresh editor can precede main-light setup.
        // Discard it so the first control uses the same lighting as later pairs.
        RenderPipeline.SubmitRenderRequest(sampleCamera,
            new UniversalRenderPipeline.SingleCameraRequest { destination = RawA });
    }

    public void Preset(int test)
    {
        if(test==Transport)
        {
            LeftMethod=CloudMethods.Index((int)CloudLightingModel.Octaves);
            RightMethod=CloudMethods.Index((int)CloudLightingModel.LightVolume);
        }
        Compare(test, BacklitPreset(test) ? 0 : 1, test == Sampling ? 2 : 1);
    }

    static bool BacklitPreset(int test) => test == Phase || test == Sampling || test == Shape;

    // Keep the original Unity angles for the archived presets. For the controls
    // azimuth is measured from +Z towards +X, looking from the cloud to the sun.
    Vector3 PresetLight => LightMode == Lighting.Enhanced ? EnhancedLights[Angle]
        : new Vector3(Angle == 0 ? 10 : 28, FixedYaw[Angle], BacklitPreset(Test) ? .22f : 1.4f);

    public void Compare(int test, int angle, int thickness)
        => Compare(test,angle,thickness,LightMode);

    public void Compare(int test, int angle, int thickness, Lighting mode)
    {
        Test = test;
        Angle = angle;
        Thickness = thickness;
        LightMode = mode;
        Ambient = DefaultAmbient;
        SunStrength = PresetLight.z;
        ChooseDirection(angle);
    }

    public void ChooseDirection(int angle)
    {
        Angle = angle;
        var light = PresetLight;
        if(LightMode == Lighting.Enhanced) SunStrength = light.z;
        SetLight(SunStrength,Ambient,light.y+180,light.x);
    }

    public void SetThickness(int thickness)
    {
        Thickness = thickness;
        Redraw();
    }

    public void SetLight(float intensity, float ambient, float azimuth, float elevation)
    {
        SunStrength = Mathf.Clamp(intensity,0,MaxSun);
        Ambient = Mathf.Clamp01(ambient);
        Azimuth = Mathf.Clamp(azimuth,0,360);
        Elevation = Mathf.Clamp(elevation,-90,90);
        Redraw();
    }

    void Redraw(bool keepReference=false)
    {
        Study.Reset(keepReference);
#if UNITY_EDITOR
        // A cached frame must never capture the editor's placeholder shader.
        bool async = UnityEditor.ShaderUtil.allowAsyncCompilation;
        UnityEditor.ShaderUtil.allowAsyncCompilation = false;
        try { RenderPair(); }
        finally { UnityEditor.ShaderUtil.allowAsyncCompilation = async; }
#else
        RenderPair();
#endif
    }

    void RenderPair()
    {
        source.transform.rotation = Quaternion.Euler(Elevation,Azimuth-180,0);
        source.intensity = SunStrength;
        probes.SetActive(Test == Depth);
        medium.SetFloat("_Density",Density[Thickness]);
        medium.SetFloat("_NoiseSpeed",0);
        CloudMethods.ResearchProfile(medium);
        medium.SetFloat("_AmbientStrength",Ambient);
        medium.SetFloat("_SkyFillStrength",SkyFill);
        medium.SetVector("_CloudWindPhase",Vector4.zero);
        Fallback = false;
        RenderSide(false,RawA);
        RenderSide(true,RawB);
        Present(First,0);
        Present(Second,1);
    }

    void Configure(bool right)
    {
        int mode = Test switch {
            0 => right ? 4 : 5,
            Phase => right ? 1 : 0,
            Octaves => right ? 4 : 2,
            Transport => CloudMethods.Mode(right ? RightMethod : LeftMethod),
            _ => 5
        };
        CloudMethods.Select(medium,mode);
        medium.SetFloat("_CloudSculpt",Test == Shape && !right ? 4 : 5);
        medium.SetFloat("_LightSteps",Test == Shadow && !right ? 0 : 8);
        medium.SetFloat("_ViewSteps",Test == Sampling ? (right ? 16 : 32) : 96);
        medium.SetFloat("_RefineView",Test == Sampling && !right ? 1 : 2);
        const string ignore = "FOG_VALIDATE_IGNORE_DEPTH";
        if (Test == Depth && !right) medium.EnableKeyword(ignore);
        else medium.DisableKeyword(ignore);
        (mode==8 ? hybrid : field).Bind(specimen,source);
        if (CloudMethods.UsesField(mode) && medium.GetFloat("_FieldReady") < .5f) Fallback = true;
    }

    internal void RenderSide(bool right, RenderTexture destination, CloudLabGpuTimer timer = null)
    {
        Configure(right);
        int mode=Mathf.RoundToInt(medium.GetFloat("_CloudLightingMode"));
        if(timer!=null && CloudMethods.UsesField(mode))
            timer.Rebuild(right,mode==8 ? hybrid : field,specimen,source);
        timer?.Begin(right);
        try { Submit(destination); }
        finally { timer?.End(right); }
    }

    void Submit(RenderTexture destination)
    {
        RenderPipeline.SubmitRenderRequest(sampleCamera,
            new UniversalRenderPipeline.SingleCameraRequest { destination = destination });
    }

    // Change only the quadrature under study. For depth, the near post has
    // no cloud in front, so the unoccluded post is an independent control.
    internal double RenderReference(RenderTexture target, RenderTexture indirect=null, int paths=0)
    {
        var scratch = RenderTexture.GetTemporary(RawA.descriptor);
        bool visible = specimen.enabled;
        try
        {
            Configure(true);
            switch (Test)
            {
                case Sampling:
                    medium.SetFloat("_RefineView",3);
                    medium.SetFloat("_ViewSteps",768);
                    break;
                case Shadow: medium.SetFloat("_LightSteps",64); break;
                case Depth: specimen.enabled = false; break;
                case Transport:
                    // Integrate the shared background, ambient and direct term once.
                    CloudMethods.Select(medium,5);
                    medium.SetFloat("_RefineView",3);
                    medium.SetFloat("_ViewSteps",384);
                    medium.SetFloat("_LightSteps",32);
                    break;
                default: throw new InvalidOperationException("No independent reference for this comparison.");
            }
            Submit(scratch);
            if(indirect)
            {
                display.SetTexture("_Indirect",indirect);
                display.SetFloat("_PathScale",SunStrength/paths);
                Present(target,5,scratch);
                var even=CloudLabQuality.Pixels(target);
                Present(target,6,scratch);
                var odd=CloudLabQuality.Pixels(target);
                Present(target,4,scratch);
                // Half the RMS difference of two disjoint equal-size batches
                // estimates the residual sampling noise in the combined frame.
                return new CloudLabQuality(even,odd,Study.Region).Rmse*.5;
            }
            Present(target,0,scratch);
            return 0;
        }
        finally
        {
            if(indirect) display.SetTexture("_Indirect",null);
            specimen.enabled = visible;
            RenderTexture.ReleaseTemporary(scratch);
            Configure(true);
        }
    }

    void Present(RenderTexture target, int mode, RenderTexture input = null)
    {
        display.SetFloat("_Mode",mode);
        var current = RenderTexture.active;
        try { Graphics.Blit(input ? input : RawA,target,display); }
        finally { RenderTexture.active = current; }
    }

    public void Inspect(bool difference, float split, float gain)
    {
        display.SetFloat("_Split",split);
        display.SetFloat("_Gain",gain);
        Present(Analysis,difference ? 3 : 2);
    }

    public static void Free(UnityEngine.Object obj)
    {
        if (!obj) return;
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }

    public void Release()
    {
        if (!medium) return;
        Study.Reset();
        panel?.Dispose();
        panel = null;
        field.Dispose();
        hybrid.Dispose();
        if (specimen) specimen.sharedMaterial = original;
        if (source)
        {
            source.transform.rotation = previousLight;
            source.intensity = previousIntensity;
        }
        if (sampleCamera) sampleCamera.enabled = previousCamera;
        if (probes) probes.SetActive(previousProbes);
        foreach (var rt in new[]{RawA,RawB,First,Second,Analysis})
        {
            rt.Release();
            Free(rt);
        }
        Free(medium);
        Free(display);
        medium = null;
    }
    void OnDestroy() => Release();
}
