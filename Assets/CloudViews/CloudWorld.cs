using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(Camera))]
public sealed partial class CloudWorld : MonoBehaviour
{
    // This scene owns its own camera and UI. The disabled landscape controller
    // supplies the same solar presets, sky LUT, and lighting resources.
    public SunsetSeaLighting stage;
    [Header("厚云渲染")]
    [InspectorName("复用光照采样"),Tooltip("D 预设在厚云内部复用当前帧光场中的密度，云边仍用原始塑形。")]
    public bool reuseThickLighting=true;
    [InspectorName("自适应步进"),Tooltip("D 预设在视线已被厚云遮挡时减少细分。关闭两项可对照原始采样。")]
    public bool adaptiveThickSteps=true;
    public CloudSculpture Drawing {get; private set;}
    Camera eye;
    float flyLimit=>Drawing.Regional?Drawing.Bounds.extents.x+64:470;
    float brushReach=>Drawing.Regional?CloudSculpture.ClearRadius+50:950;
    CloudTerrain terrain;
    MeadowTerrain meadow;
    MaterialPropertyBlock previousSurface,surface;
    MeshRenderer terrainRenderer;
    Material clouds,sky,originalSky,originalClouds;
    Volume editingDisplay;
    CloudSculpture.Stroke stroke;
    float pitch,yaw,time,depth=230,radius=36,height=.8f,width=1.2f,heading,amount=1;
    int preset,shapePreset;
    bool erase,paused,hidden,looking,valid;
    Vector3 cursor;
    Vector3 Radii=>new(radius*width,Mathf.Max(5,radius*height),radius);
    string notice;
    float until;
    void Start()
    {
        eye=GetComponent<Camera>();
        if(!SystemInfo.supportsComputeShaders ||
           !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGBHalf)
           || !SystemInfo.SupportsTextureFormat(TextureFormat.RHalf)
           || !SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf))
        {
            Debug.LogError("云境需要支持 ARGBHalf 三维纹理写入和 RHalf、RGBAHalf 采样的计算着色器。");
            enabled=false;
            return;
        }
        originalSky=stage.sky;
        // URP's project profile spreads bright pixels across distant clouds.
        // Keep the same exposure/tone mapper, but isolate the editor display.
        editingDisplay=gameObject.AddComponent<Volume>();
        editingDisplay.isGlobal=true;
        editingDisplay.priority=150;
        editingDisplay.profile.Add<Bloom>(false).intensity.Override(0);
        sunOrigin=stage.sun.transform.position;
        originalClouds=stage.Medium;
        stage.sky=RenderSettings.skybox=sky=new Material(originalSky);
        stage.clouds.sharedMaterial=clouds=new Material(originalClouds);
        stage.ridgeShadows=false;
        clouds.SetFloat("_CloudSculpt",(float)CloudSculptModel.Painted);
        clouds.SetFloat("_NoiseSpeed",0);
        clouds.SetFloat("_Density",.085f);
        clouds.SetFloat("_ViewSteps",76);
        clouds.SetFloat("_LightSteps",5);
        clouds.SetFloat("_SkySteps",2);
        clouds.SetFloat("_AerialDensity",.00105f);
        clouds.SetFloat("_BeamStrength",0);
        clouds.EnableKeyword("CLOUD_PAINT");
        Drawing=new CloudSculpture(stage.clouds.bounds);
        meadow=FindAnyObjectByType<MeadowTerrain>();
        if(meadow)
        {
            terrainRenderer=meadow.GetComponent<MeshRenderer>();
            previousSurface=new MaterialPropertyBlock();
            terrainRenderer.GetPropertyBlock(previousSurface);
            surface=new MaterialPropertyBlock();
            terrainRenderer.GetPropertyBlock(surface);
            surface.SetTexture("_MeadowDetail",clouds.GetTexture("_NubisNoiseTex"));
            terrainRenderer.SetPropertyBlock(surface);
        }
        Drawing.WorldChanged+=SyncGround;
        clouds.SetTexture("_PaintMask",Drawing.Mask);
        Shader.SetGlobalTexture("_PaintMask",Drawing.Mask);
        stage.SetPhase(0);
        stage.SetMode(4);
        Home();
        Example();
        SelectCloud(1);
        BuildPanel();
    }
    void SyncGround(CloudSeed recipe)
    {
        terrain=new CloudTerrain(recipe);
        depth=Mathf.Min(depth,brushReach);
        if(!meadow)return;
        meadow.SetWorld(recipe);
        SyncWater(recipe);
        AboveGround();
    }
    void AboveGround()
    {
        var p=transform.position;
        if(Physics.Raycast(new Vector3(p.x,500,p.z),Vector3.down,out var hit,600) && p.y<hit.point.y+1.6f)
            transform.position=new Vector3(p.x,hit.point.y+15,p.z);
    }
    void Home()
    {
        regionView=0;
        if(Drawing.Regional)
        {
            VisitArea(6);
            return;
        }
        if(CloudTerrain.Kind(Drawing.Recipe)==CloudTerrain.Mixed)
        {
            var map=new CloudTerrain(Drawing.Recipe);
            var rotation=Quaternion.Euler(0,map.InlandYaw,0);
            transform.position=rotation*new Vector3(-24,335,-467);
            yaw=map.InlandYaw-9;
            pitch=32;
            depth=450;
            transform.rotation=Quaternion.Euler(pitch,yaw,0);
            return;
        }
        // Keep the new horizontal layer above the horizon in the overview.
        (transform.position,pitch)=Drawing.Recipe.version>=6?CloudTerrain.Kind(Drawing.Recipe) switch{
            9=>(new Vector3(0,130,-304),-4f),
            10=>(new Vector3(0,106,-310),-5f),
            _=>(new Vector3(0,85,-310),-7f)
        }:Drawing.Recipe.version>=3?CloudTerrain.Kind(Drawing.Recipe) switch{
            5=>(new Vector3(0,99,-280),4f),
            6=>(new Vector3(0,65,-267),1f),
            7=>(new Vector3(0,181,-307),16f),
            8=>(new Vector3(0,132,-310),8f),
            9=>(new Vector3(0,202,-304),7f),
            _=>(new Vector3(0,155,-310),9f)
        }:Drawing.Recipe.weather switch{
            2 when Drawing.Recipe.version==2=>(new Vector3(0,238,-289),26f),
            3 when Drawing.Recipe.version==2=>(new Vector3(0,322,-222),44f),
            _ when Drawing.Recipe.version==2=>(new Vector3(0,177,-267),11f),
            2=>(new Vector3(0,201,-287),20f),
            3=>(new Vector3(0,298,-215),42f),
            _=>(new Vector3(0,112,-218),1f)};
        AboveGround();
        yaw=0;
        depth=230;
        transform.rotation=Quaternion.Euler(pitch,yaw,0);
    }
    void Example()
    {
        // Every cloud in the opening composition uses the editable brush.
        var groups=new System.Collections.Generic.List<CloudSculpture.Stroke>();
        void Puff(float x,float y,float z,float r,float h,float w,float a=0,bool join=false)
        {
            if(join)groups[^1].lobes.Add(new CloudSculpture.Stamp{
                points={new(x,y,z)},radii=new(w,h,r),heading=a,strength=1});
            else groups.Add(new CloudSculpture.Stroke{
                points={new(x,y,z)},radii=new(w,h,r),heading=a,strength=1});
        }
        Puff(-132,93,48,57,37,108,-16);
        Puff(-98,117,61,50,54,55,join:true);
        Puff(-65,95,30,34,32,45,join:true);
        Puff(111,112,82,62,53,97,18);
        Puff(136,153,88,57,70,64,join:true);
        Puff(97,146,94,42,45,52,join:true);
        Puff(67,95,65,32,28,44,join:true);
        Puff(-15,70,223,54,24,120,8);
        Puff(-32,82,232,39,33,47,join:true);
        Puff(208,83,221,61,26,135,-11);
        Puff(66,44,-61,24,14,64,21);
        Puff(-83,52,-62,35,19,53);
        // Lift the sample strokes together with their lobes. Free drawing,
        // loaded artwork and edited transforms remain unconstrained.
        foreach(var group in groups)
        {
            var rise=Vector3.up*(CloudSeed.DefaultCloudBase+.63f*group.radii.y-group.points[0].y);
            group.points[0]+=rise;
            foreach(var lobe in group.lobes)lobe.points[0]+=rise;
        }
        Drawing.Replace(groups);
    }
    void SunRing()
    {
        // Use the same sweep and density as freehand painting. No ring mesh.
        var strokes=new System.Collections.Generic.List<CloudSculpture.Stroke>();
        var direction=Quaternion.Euler(-4,15,0);
        var right=direction*Vector3.right;
        var up=direction*Vector3.up;
        var forward=direction*Vector3.forward;
        Vector3 eyePoint=new(-60,98,-245);
        for(int i=0;i<11;i++)
        {
            Vector3 p=eyePoint+forward*(390+65*Mathf.Sin(i*6.7f))+right*(-330+66*i);
            p.y=49+12*Mathf.Cos(4*i);
            strokes.Add(new CloudSculpture.Stroke{points={p},radii=new(100,26,61),heading=-22,strength=1});
            if(Mathf.Abs(i-5)>=2)
                strokes.Add(new CloudSculpture.Stroke{points={p+up*21},radii=new(61,37,49),heading=15,strength=1});
        }
        var ring=new CloudSculpture.Stroke{radii=Vector3.one*29,strength=1};
        for(int i=0;i<=90;i++)
        {
            float a=i*Mathf.PI/45-Mathf.PI*.5f;
            float r=67+2.5f*Mathf.Sin(a*5);
            ring.points.Add(eyePoint+forward*232+r*(right*Mathf.Cos(a)+up*Mathf.Sin(a)));
        }
        strokes.Add(ring);
        foreach(var s in strokes)s.presetMode=stage.Mode;
        Drawing.Replace(strokes);
        SelectCloud(strokes.Count-1);
        yaw=15;pitch=0;depth=232;
        transform.SetPositionAndRotation(eyePoint,Quaternion.Euler(pitch,yaw,0));
        stage.SetPhase(1);
        erase=false;
        Notify("云环示例已载入，可撤销云形");
    }
    void Preset(int index)
    {
        preset=index;
        shapePreset=0;
        (width,height)=index switch{
            1=>(2.6f,.34f),2=>(.92f,2.35f),3=>(1f,1f),_=>(1.2f,.8f)};
        erase=false;
    }
    void SceneBrush(int id)
    {
        if(id==0){Preset(0);Notify("自由笔刷 · 使用当前半径");return;}
        shapePreset=id;
        preset=-1;
        erase=false;
        var size=CloudShapePresets.Size(id-1);
        radius=size.z;
        width=size.x/radius;
        height=size.y/radius;
        Notify(CloudShapePresets.Names[id-1]+" · 单击放置，拖动延展");
    }
    void Notify(string text){notice=text;until=Time.unscaledTime+2.4f;}
    void FileAction(bool save)
    {
        try
        {
            if(save)Drawing.Save(stage);
            else
            {
                bool regional=Drawing.Regional;
                Drawing.Load(stage);
                if(Drawing.Regional || regional)Home();
                SelectCloud(Drawing.Regional?NearbyCloud():0);
            }
            Notify(save?"已保存云形、蓝图和光源":"已载入云形与蓝图");
        }
        catch(FileNotFoundException){Notify("还没有保存的云形");}
        catch(Exception e){Notify("文件操作失败，请检查存档");Debug.LogWarning(e.Message);}
    }
    void Look(bool value)
    {
        looking=value;
        Cursor.lockState=value ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible=!value;
    }
    void Fly(Keyboard k)
    {
        float Axis(Key a,Key b)=>(k[a].isPressed?1:0)-(k[b].isPressed?1:0);
        Vector3 v=transform.forward*Axis(Key.W,Key.S)+transform.right*Axis(Key.D,Key.A)+Vector3.up*Axis(Key.E,Key.Q);
        Vector3 p=transform.position+v.normalized*(k.leftShiftKey.isPressed?(Drawing.Regional?200:120):40)*Time.deltaTime;
        p.x=Mathf.Clamp(p.x,-flyLimit,flyLimit);
        p.z=Mathf.Clamp(p.z,-flyLimit,flyLimit);
        float floor=0;
        if(Physics.Raycast(new Vector3(p.x,500,p.z),Vector3.down,out var hit,600))floor=hit.point.y;
        p.y=Mathf.Clamp(p.y,floor+1.6f,420);
        transform.position=p;
    }
    void Update()
    {
        aimBrush=false;
        if(board.Visible){board.Tick();return;}
        var m=Mouse.current;
        var k=Keyboard.current;
        if(m==null || k==null || !Application.isFocused && !Application.isBatchMode)return;
        if(Drawing.PreviewingWorld){GeneratorInput(m,k);return;}
        if(k.gKey.wasPressedThisFrame){OpenGenerator();return;}
        if(k.f1Key.wasPressedThisFrame){Help();return;}
        if(!m.leftButton.isPressed)stroke=null;
        if(k.tabKey.wasPressedThisFrame && !hidden)SwitchTool(!editing,false);
        if(k.hKey.wasPressedThisFrame || (hidden && k.escapeKey.wasPressedThisFrame))
        {hidden=!hidden;CancelGesture();}
        if(k.pKey.wasPressedThisFrame)paused=!paused;
        if(k.rKey.wasPressedThisFrame)Home();
        if(k.vKey.wasPressedThisFrame && !k.ctrlKey.isPressed)NextRegion();
        if(k.f4Key.wasPressedThisFrame)SetDefault(CloudMethods.Mode((CloudMethods.Index(stage.Mode)+1)%CloudMethods.Names.Length));
        if(k.digit1Key.wasPressedThisFrame)stage.SetPhase(0);
        if(k.digit2Key.wasPressedThisFrame)stage.SetPhase(1);
        if(k.digit3Key.wasPressedThisFrame)stage.SetPhase(2);
        var pixel=m.position.ReadValue();
        if(!hidden && editing && !looking && (orbit.Dragging || moving))
        {
            EditInput(pixel,m,k);
            return;
        }
        bool over=PanelInput(pixel,m);
        if(board.Visible || Drawing.PreviewingWorld)return;
        Navigate(m,k,over);
        valid=false;
        if(hidden || looking){stroke=null;return;}
        if(k.xKey.wasPressedThisFrame && stroke==null)SwitchTool(false,editing || !erase);
        if(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed)
        {
            if(k.zKey.wasPressedThisFrame){UndoEdit(false);return;}
            if(k.yKey.wasPressedThisFrame){UndoEdit(true);return;}
        }
        if(drag<0 && k.bKey.wasPressedThisFrame){EditLastCloud();return;}
        if(editing && drag<0)
        {
            if(k.fKey.wasPressedThisFrame){FocusCloud();return;}
            if(k.deleteKey.wasPressedThisFrame){DeleteSelected();return;}
        }
        if(over || !eye.pixelRect.Contains(pixel)){stroke=null;return;}
        if(editing){EditInput(pixel,m,k);return;}
        if(!erase && m.middleButton.wasPressedThisFrame && stroke==null)
        {
            Ray ray=eye.ScreenPointToRay(pixel);
            bool terrain=Physics.Raycast(ray,out var hit,1250);
            float t=Drawing.Pick(ray,terrain?hit.distance:1250);
            if(t>0 || terrain)
            {
                Vector3 point=ray.GetPoint(t>0?t:hit.distance);
                depth=Mathf.Clamp(eye.WorldToScreenPoint(point).z,12,brushReach);
                Notify(t>0?"已对准云团":"已对准地表");
            }
            else Notify("未选中云或地表");
        }
        BrushInput(pixel,m,k);
    }
    void Navigate(Mouse m,Keyboard k,bool over)
    {
        if(!over && m.rightButton.wasPressedThisFrame){Look(true);stroke=null;}
        if(looking && (!m.rightButton.isPressed || k.escapeKey.wasPressedThisFrame))Look(false);
        if(looking)
        {
            var delta=m.delta.ReadValue();
            yaw+=delta.x*.13f;
            pitch=Mathf.Clamp(pitch-delta.y*.13f,-88,88);
            transform.rotation=Quaternion.Euler(pitch,yaw,0);
        }
        Fly(k);
    }
    void LateUpdate()
    {
        RefreshPreview();
        // Keep the selected object's whole volume available while zooming
        // the blueprint preview. Flying and editing use the camera instead.
        bool closeup=previewing && Selected!=null;
        var origin=closeup?Selected.center:transform.position;
        Drawing.Follow(origin);
        var window=Drawing.Window;
        stage.clouds.transform.position=window.center;
        stage.clouds.transform.localScale=window.size;
        Shader.SetGlobalVector("_CloudLocalWindow",Drawing.Regional?
            new Vector4(origin.x,origin.z,CloudSculpture.ClearRadius,CloudSculpture.Sight):Vector4.zero);
        if(!Drawing.PreviewingWorld && (board.IsOpen?board.Playing && !board.HelpVisible:!paused && !board.Visible))
            time=Mathf.Repeat(time+Time.deltaTime,120);
        if(editing && Selected!=null)
        {
            Selected.Fit();
            stage.sun.transform.position=Selected.center-stage.sun.transform.forward*OrbitRadius;
        }
        clouds.SetVector("_CloudWindPhase",new Vector4(0,0,0,time/120));
        atlas.Bind(clouds,Drawing);
        RefreshBrush();
        stage.transport.Bind(stage.clouds,stage.sun,paint:Drawing.Mask,revision:atlas.Revision,atlas:atlas,
            detailCache:reuseThickLighting);
        // Camera optical depths. The compact texture can resolve the
        // billows closer to the surface than the world-wide density field.
        float reuseDepth=stage.transport.DetailReady ? 1.05f : 2.35f;
        clouds.SetVector("_PaintAdaptation",new Vector4(reuseThickLighting ? reuseDepth : 100,
            adaptiveThickSteps ? 2.3f : 100,adaptiveThickSteps ? 8.5f : 21.321f,0));
        stage.transport.BindSky(sky,clouds,stage.sun,true);
        TickWater();
        RefreshPanel();
    }
    void OnApplicationFocus(bool active)
    {
        if(!active){CancelGesture();if(looking)Look(false);}
    }
    void OnDisable()
    {
        CancelGesture();
        ReleaseSurface();
        if(clouds){clouds.SetFloat("_EraseEnabled",0);clouds.SetFloat("_AddStrength",0);}
        if(Drawing!=null && Drawing.PreviewingWorld)CancelGenerator();
        EndPreview();
        board.Dismiss();
        if(looking)Look(false);
    }
    void OnDestroy()
    {
        board.Dispose();
        if(font)Destroy(font);
        if(numeric)Destroy(numeric);
        if(editingDisplay)
        {
            var profile=editingDisplay.profile;
            foreach(var component in profile.components)Destroy(component);
            Destroy(profile);
            Destroy(editingDisplay);
        }
        if(Drawing==null)return;
        DisposeBrushPicker();
        Drawing.WorldChanged-=SyncGround;
        DisposeWater();
        if(meadow)
        {
            meadow.GetComponent<MeshRenderer>().SetPropertyBlock(previousSurface);
            meadow.SetWorld(default);
        }
        if(stage && stage.sun)stage.sun.transform.position=sunOrigin;
        atlas.Dispose();
        if(Shader.GetGlobalTexture("_PaintMask")==Drawing.Mask)Shader.SetGlobalTexture("_PaintMask",null);
        if(RenderSettings.skybox==sky)RenderSettings.skybox=originalSky;
        Shader.SetGlobalVector("_CloudLocalWindow",Vector4.zero);
        if(stage && stage.clouds)
        {
            var initial=Drawing.BoundsFor(default);
            stage.clouds.transform.position=initial.center;
            stage.clouds.transform.localScale=initial.size;
            stage.clouds.sharedMaterial=originalClouds;stage.sky=originalSky;
        }
        Drawing.Dispose();
        Destroy(clouds);
        Destroy(sky);
    }
}
