using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static CloudLab;

// A separate display camera keeps all annotations out of the measured buffers.
// Layout coordinates below are in a 1440 x 810 workspace, from the top left.
public sealed partial class CloudLabPanel
{
    static readonly Color Ink = Hex("E7F1FA"), Muted = Hex("9AACBF"), Mint = Hex("5DE3D3"),
        Gold = Hex("FFC177"), Surface = Hex("121F2C"), Line = Hex("273849"), Base = Hex("0A121C");
    static Color Hex(string hex) { ColorUtility.TryParseHtmlString("#"+hex,out var c); return c; }

    readonly CloudLab lab;
    readonly Canvas canvas;
    readonly Font font;
    readonly List<(Rect bounds, Action click)> actions = new();
    readonly List<RawImage> views = new();
    public Camera Monitor { get; }
    RectTransform root, slider;
    Rect image;
    int view, zoom = 1, gain = 4;
    float split = .5f;
    bool sliding, panning;
    Vector2 center = Vector2.one*.5f, anchor, start;
    int width, height;
    float scale;

    public CloudLabPanel(CloudLab model)
    {
        lab = model;
        Monitor = new GameObject("Lab display").AddComponent<Camera>();
        Monitor.orthographic = true;
        Monitor.cullingMask = 1<<5;
        Monitor.clearFlags = CameraClearFlags.SolidColor;
        Monitor.backgroundColor = Base;
        Monitor.allowHDR = false;
        Monitor.allowMSAA = false;
        Monitor.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        var host = new GameObject("Comparison desk",typeof(RectTransform),typeof(Canvas));
        host.layer = 5;
        canvas = host.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = Monitor;
        canvas.planeDistance = 1;
        font = Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","PingFang SC","Noto Sans CJK SC","Arial"},20);
        Draw();
    }

    RectTransform Place(string name, Rect r, Transform parent = null)
    {
        var t = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        t.gameObject.layer = 5;
        t.SetParent(parent ? parent : root,false);
        t.anchorMin = t.anchorMax = t.pivot = new Vector2(0,1);
        t.anchoredPosition = new Vector2(r.x,-r.y);
        t.sizeDelta = r.size;
        return t;
    }

    RawImage Box(Rect r, Color color, Texture texture = null)
    {
        var b = Place(texture ? texture.name : "Rule",r).gameObject.AddComponent<RawImage>();
        b.color = color;
        b.texture = texture ? texture : Texture2D.whiteTexture;
        b.raycastTarget = false;
        return b;
    }

    Text Label(Rect r, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
    {
        var l = Place(text,r).gameObject.AddComponent<Text>();
        l.font = font;
        l.fontSize = size;
        l.text = text;
        l.alignment = align;
        l.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        l.horizontalOverflow = HorizontalWrapMode.Overflow;
        l.verticalOverflow = VerticalWrapMode.Overflow;
        l.color = color;
        l.raycastTarget = false;
        return l;
    }

    void Button(Rect r, string text, Action click, bool active = false, int size = 17)
    {
        actions.Add((r,click));
        Box(r,active ? Hex("163B40") : Surface);
        Label(r,text,size,active ? Mint : Ink,TextAnchor.MiddleCenter,active);
        if(active) Box(new Rect(r.x,r.yMax-2,r.width,2),Mint);
    }

    void Resize()
    {
        width = Mathf.Max(1,Monitor.pixelWidth);
        height = Mathf.Max(1,Monitor.pixelHeight);
        scale = Mathf.Min(width/1440f,height/810f);
        root.localScale = Vector3.one*scale;
        root.anchoredPosition = new Vector2((width-1440*scale)*.5f,-(height-810*scale)*.5f);
    }

    void Plate(Rect r, Texture texture)
    {
        Box(new Rect(r.x-1,r.y-1,r.width+2,r.height+2),Line);
        views.Add(Box(r,Color.white,texture));
    }

    bool Research => lab.Test==Transport;
    static readonly int PowderIndex = CloudMethods.Index((int)CloudLightingModel.BeerPowder);
    string LeftName => lab.Reverted(false) ? "光场已回退" : lab.NameOf(false);
    string RightName => lab.Reverted(true) ? "光场已回退" : lab.NameOf(true);
    string Side(bool right) => Research ? (right ? "右" : "左") : (right ? "B" : "A");
    void MethodPicker()
    {
        // Stay within the 674-pixel image column in both the pair and metrics views.
        const int caption = 50, gap = 6, powderExtra = 40;
        float width = (674f-caption-gap*(Methods.Length-1)-powderExtra)/Methods.Length;
        for(int side=0;side<2;side++)
        {
            bool right=side==1;
            float x=32+side*702;
            Label(new Rect(x,629,caption,40),right ? "右图" : "左图",17,right ? Gold : Mint,TextAnchor.MiddleLeft,true);
            x+=caption;
            for(int i=0;i<Methods.Length;i++)
            {
                int n=i;
                float w=width+(i==PowderIndex ? powderExtra : 0);
                Button(new Rect(x,629,w,40),Methods[i],()=>{
                    int l=lab.LeftMethod,r=lab.RightMethod;
                    if(n==(right?r:l)) return;
                    if(n==(right?l:r)) lab.SelectMethods(r,l);
                    else lab.SelectMethods(right?l:n,right?n:r);
                    ConditionsChanged();
                },i==(right?lab.RightMethod:lab.LeftMethod),16);
                x+=w+gap;
            }
        }
    }
    void Title(bool second, float x, float y, float w)
    {
        var accent = second ? Gold : Mint;
        Box(new Rect(x,y,32,32),accent);
        Label(new Rect(x,y,32,31),Side(second),20,Base,TextAnchor.MiddleCenter,true);
        Label(new Rect(x+45,y,w-45,32),second ? RightName : LeftName,20,Ink,TextAnchor.MiddleLeft,true);
    }

    void Draw()
    {
        if(root)
        {
            root.gameObject.SetActive(false);
            Free(root.gameObject);
        }
        actions.Clear();
        views.Clear();
        slider = null;
        root = Place("Workspace",new Rect(0,0,1440,810),canvas.transform);
        Resize();
        Box(new Rect(0,0,1440,810),Base);
        for(int j=0;j<5;j++)
        {
            float h = new[]{12,25,39,28,16}[j];
            Box(new Rect(35+j*8,41-h/2,5,h),Mint);
        }
        Label(new Rect(90,16,260,48),"体积云实验室",29,Ink,TextAnchor.MiddleLeft,true);
        Label(new Rect(302,20,260,46),"V O L U M E    L A B",16,Mint);
        Button(new Rect(532,21,208,40),"性能与画质   M",ToggleStudy,view==Metrics);
        var modes = new[]{"并排","滑动对比","差值热图","仅 "+Side(false),"仅 "+Side(true)};
        for(int i=0;i<modes.Length;i++)
        {
            int n = i;
            Button(new Rect(764+i*107,21,104,40),modes[i],()=>SetView(n),view==i);
        }
        Button(new Rect(1315,21,93,40),"复位  R",Reset);
        for(int i=0;i<Tests.Length;i++)
        {
            int n = i;
            Button(new Rect(32+i*172.5f,83,169,55),"0"+(i+1)+"   "+Tests[i],()=>Select(n),lab.Test==n,18);
        }
        if(view == Metrics)
        {
            DrawStudy();
            Canvas.ForceUpdateCanvases();
            return;
        }
        if(view == Pair)
        {
            Title(false,33,165,676);
            Title(true,735,165,676);
            image = new Rect(32,211,674,379.125f);
            Plate(image,lab.First);
            Plate(new Rect(734,211,674,image.height),lab.Second);
            for(int i=0;i<2;i++)
            {
                string hint = i==0 ? "A   /   对照组" : "B   /   实验组";
                if(Research)
                {
                    hint = i==0 ? "左图   /   选择下方算法" : "右图   /   点击对侧算法可互换";
                    if((i==0 ? lab.LeftMethod : lab.RightMethod)==PowderIndex)
                        hint = "粉糖效应   /   顺光时留意云边与内部的明暗";
                }
                Label(new Rect(32+i*702,593,350,35),hint,15,Muted);
                Label(new Rect(406+i*702,593,300,35),"1280 × 720     /     "+zoom+"×",15,Muted,TextAnchor.MiddleRight);
            }
        }
        else
        {
            image = new Rect(312,155,816,459);
            bool heat = view==Difference;
            if(view == Wipe || heat) lab.Inspect(heat,split,gain);
            Plate(image,view==Left ? lab.First : view==Right ? lab.Second : lab.Analysis);
            Title(false,32,300,272);
            Title(true,1156,300,256);
            Label(new Rect(32,343,275,32),Research ? "按 A 仅看左图" : "A   /   对照组",16,Muted);
            Label(new Rect(1156,343,250,32),Research ? "按 B 仅看右图" : "B   /   实验组",16,Muted);
            if(view==Wipe)
            {
                slider = Box(new Rect(0,image.y,2,image.height),Color.white).rectTransform;
                Label(new Rect(32,445,260,36),"左右拖动分割线",18,Mint);
                if(zoom>1) Label(new Rect(32,485,260,36),"右键拖动平移",16,Muted);
            }
            if(heat)
            {
                Label(new Rect(32,414,270,32),"最大通道绝对差",17,Ink);
                Label(new Rect(32,450,270,32),"线性 RGB   /   增益 "+gain+"×",16,Muted);
                if(gain>1) Button(new Rect(32,501,80,40),"−",()=>ChangeGain(-1));
                if(gain<64) Button(new Rect(116,501,80,40),"+",()=>ChangeGain(1));
                var colors = new[]{"102031","1380F7","27ECB0","FFD441","FF3C23"};
                for(int j=0;j<5;j++) Box(new Rect(1156+43*j,430,43,12),Hex(colors[j]));
                Label(new Rect(1156,450,240,32),"0",16,Muted);
                Label(new Rect(1156,450,215,32),"≥ "+(1f/gain).ToString("0.####"),16,Muted,TextAnchor.MiddleRight);
            }
        }
        if(Research) MethodPicker();
        else
        {
            Box(new Rect(32,633,4,26),lab.Fallback ? Gold : Mint);
            Label(new Rect(49,626,870,38),lab.Fallback ? "设备不支持三维光场，B 已回退，请勿使用本组数据。" : Hints[lab.Test],19,Ink);
            var timer = lab.Study.Timer;
            if(timer!=null && timer.Complete)
                Label(new Rect(914,626,494,38),$"GPU   A {CloudLabGpuTimer.Summary(timer.A).median:F2}  /  B {CloudLabGpuTimer.Summary(timer.B).median:F2} ms",16,Muted,TextAnchor.MiddleRight);
        }
        Box(new Rect(32,678,1376,1),Line);
        DrawConditions();
        Label(new Rect(1023,697,80,42),"放大",18,Muted);
        for(int i=0;i<3;i++)
        {
            int n = i;
            Button(new Rect(1085+109*i,697,105,42),(1<<i)+"×",()=>Zoom(1<<n),zoom==(1<<i));
        }
        UpdateCrop();
        Canvas.ForceUpdateCanvases();
    }

    void UpdateCrop()
    {
        float radius = .5f/zoom;
        center.x = Mathf.Clamp(center.x,radius,1-radius);
        center.y = Mathf.Clamp(center.y,radius,1-radius);
        var uv = new Rect(center.x-radius,center.y-radius,2*radius,2*radius);
        foreach(var item in views) item.uvRect = uv;
        if (slider)
        {
            split = Mathf.Clamp(split,uv.xMin,uv.xMax);
            slider.anchoredPosition = new Vector2(image.x+(split-uv.x)*zoom*image.width-1,-image.y);
            lab.Inspect(false,split,gain);
        }
    }

    public void Select(int test)
    {
        lab.Preset(test);
        ResetViewport();
    }
    void Reset() => Select(lab.Test);
    void ResetViewport()
    {
        zoom = 1;
        gain = lab.Test==Sampling ? 16 : 4;
        split = .5f;
        center = Vector2.one*.5f;
        if(view==Metrics) StartStudy();
        Draw();
    }
    void DrawConditions()
    {
        Label(new Rect(32,697,56,42),"光照",18,Muted);
        for(int i=0;i<LightingNames.Length;i++)
        {
            var mode = (Lighting)i;
            Button(new Rect(87+104*i,697,100,42),LightingNames[i],()=>SetLighting(mode),lab.LightMode==mode);
        }
        Label(new Rect(321,697,55,42),"光向",18,Muted);
        Label(new Rect(627,697,55,42),"消光",18,Muted);
        for(int i=0;i<3;i++)
        {
            int n = i;
            Button(new Rect(374+76*i,697,72,42),Angles[i],()=>{lab.ChooseDirection(n); ConditionsChanged();},!lab.CustomDirection && lab.Angle==i);
            Button(new Rect(680+88*i,697,84,42),Density[i].ToString("0.000"),()=>{lab.SetThickness(n); ConditionsChanged();},lab.Thickness==i);
        }
        DrawLightSliders();
    }
    void SetLighting(Lighting mode)
    {
        if(mode==lab.LightMode && !lab.Adjusted) return;
        lab.Compare(lab.Test,lab.Angle,lab.Thickness,mode);
        ConditionsChanged();
    }
    void ConditionsChanged()
    {
        if(view==Metrics) StartStudy();
        Draw();
    }
    public void SetView(int mode)
    {
        if(view==Metrics && mode!=Metrics) lab.Study.Cancel();
        view = mode;
        split = center.x;
        Draw();
    }
    void ChangeGain(int direction)
    {
        gain = Mathf.Clamp(direction>0 ? gain*2 : gain/2,1,64);
        Draw();
    }
    void Zoom(int n)
    {
        zoom = Mathf.Clamp(n,1,4);
        split = center.x;
        Draw();
    }

    public void Poll()
    {
        if (width!=Monitor.pixelWidth || height!=Monitor.pixelHeight) Resize();
        if(PollLightSliders()) return;
        if(view==Metrics) RefreshStudy();
        var kb = Keyboard.current;
        if(kb!=null)
        {
            for(int i=0;i<Tests.Length;i++)
                if(kb[(Key)((int)Key.Digit1+i)].wasPressedThisFrame) { Select(i); return; }
            if(kb.mKey.wasPressedThisFrame) { ToggleStudy(); return; }
            if(kb.lKey.wasPressedThisFrame)
            {
                SetLighting(lab.LightMode==Lighting.Fixed ? Lighting.Enhanced : Lighting.Fixed);
                return;
            }
            if(kb.tabKey.wasPressedThisFrame) SetView(view==Metrics ? Pair : (view+1)%5);
            if(kb.rKey.wasPressedThisFrame) Reset();
            if(kb.aKey.wasPressedThisFrame) SetView(Left);
            if(kb.bKey.wasPressedThisFrame) SetView(Right);
        }
        var m = Mouse.current;
        if(m==null) return;
        var pt = Pointer(m);
        bool inside = view!=Metrics && (image.Contains(pt) || (view==Pair && image.Contains(pt-new Vector2(702,0))));
        if (m.leftButton.wasPressedThisFrame)
        {
            foreach(var action in actions)
                if(action.bounds.Contains(pt)) { action.click(); return; }
            if(view==Metrics) return;
            sliding = inside && view==Wipe;
        }
        if(view==Metrics) return;
        if(inside && (m.rightButton.wasPressedThisFrame || (m.leftButton.wasPressedThisFrame && !sliding)))
        {
            panning = true;
            start = pt;
            anchor = center;
        }
        if(!m.leftButton.isPressed) sliding = false;
        if(!m.leftButton.isPressed && !m.rightButton.isPressed) panning = false;
        if(sliding)
        {
            split = center.x + ((pt.x-image.x)/image.width-.5f)/zoom;
            UpdateCrop();
        }
        else if(panning)
        {
            Vector2 diff = pt-start;
            center = anchor + new Vector2(-diff.x/image.width,diff.y/image.height)/zoom;
            if(view==Wipe) split = center.x;
            UpdateCrop();
        }
        else if(inside)
        {
            float scroll = m.scroll.ReadValue().y;
            if(scroll!=0) Zoom(scroll>0 ? zoom*2 : zoom/2);
        }
    }

    public void Dispose()
    {
        if(canvas) Free(canvas.gameObject);
        if(Monitor) Free(Monitor.gameObject);
        Free(font);
    }
}
