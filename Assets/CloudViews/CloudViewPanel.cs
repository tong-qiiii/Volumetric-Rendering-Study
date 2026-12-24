using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Screen-space controls are independent of URP exposure and camera motion.
// Use the same Input System pointer as the explorer, without a second EventSystem.
public sealed class CloudViewPanel : IDisposable
{
    readonly SunsetSeaLighting stage;
    readonly ForestExplorer explorer;
    RectTransform section;
    readonly List<(RectTransform root,Func<bool> visible)> sections=new();
    readonly RectTransform panel;
    readonly Canvas canvas;
    readonly GameObject hint;
    readonly Font font;
    readonly List<(RectTransform target, Action action)> buttons = new();
    readonly List<Action> repaint = new();
    readonly List<(RectTransform rail, Action<float> set, Action<float> tick)> tracks = new();
    static readonly Color TextColor=Hex("E9F4FA"), Mint=Hex("64E3CD"), Gold=Hex("FFCA80"),
        Quiet=Hex("A8BECD"), Active=Hex("18434B"), Tile=Hex("213343");
    static Color Hex(string s){ColorUtility.TryParseHtmlString("#"+s,out var c);return c;}
    const float W=316,MaxHeight=768;
    CloudViewStudy Study=>stage.Study;
    int drag=-1;
    bool enhanced, hidden, consumed, hintDismissed;
    float displayedMs;
    Material Cloud => stage.Medium;

    public CloudViewPanel(SunsetSeaLighting lighting)
    {
        stage=lighting;
        explorer=stage.Explorer;
        if(explorer)explorer.PointerOnControls=()=>consumed;
        font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","PingFang SC","Noto Sans CJK SC","Arial"},18);
        var host=new GameObject("Cloud view controls",typeof(RectTransform),typeof(Canvas));
        host.transform.SetParent(stage.transform,false);
        canvas=host.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder=20;
        panel=Place(host.transform,"Cloud settings",new Rect(0,0,W,MaxHeight));
        panel.gameObject.AddComponent<RawImage>().color=new Color(.035f,.073f,.11f,.94f);
        if(stage.Marine)
        {
            hidden=true;
            hint=Place(host.transform,"Open controls",new Rect(16,16,144,36)).gameObject;
            hint.AddComponent<RawImage>().color=Tile;
            section=(RectTransform)hint.transform;
            Label(16,0,120,36,"打开控制面板  H",15,Mint);
        }
        Section(0);
        Box(new Rect(0,0,4,44),Mint);
        Label(16,3,148,38,stage.stormView?"风暴降临":stage.Marine?"海上积云":stage.groundView?"晴空积云":"云海落日",21,TextColor,true);
        // During a measurement only the stop action remains interactive.
        Section(90,()=>Study.Running);
        Button(14,48,288,"停止测量  M",Study.Toggle);
        Section(163,()=>!Study.Running);
        Button(176,8,58,"复位",()=>{stage.ResetViewSettings();enhanced=false;});
        Button(240,8,62,"隐藏 H",()=>hidden=true);
        for(int i=0;i<3;i++)
        {
            int n=i;
            Button(14+98*i,52,92,(i+1)+"  "+(i==0?(stage.stormView?"午后":stage.groundView?"晴昼":"傍晚"):i==1?"落日":"暮色"),
                ()=>stage.SetPhase(n),()=>stage.Phase==n);
        }
        Label(15,88,110,30,"散射方法",15,Quiet);
        var method=Label(115,88,186,30,"",15,Mint,true,true);
        repaint.Add(()=>method.text=CloudMethods.UsesField(stage.Mode) && Cloud.GetFloat("_FieldReady")<.5f ?
            "回退至四阶" : CloudMethods.Label(stage.Mode));
        float methodStride=(W-2*14+6)/CloudMethods.Names.Length;
        for(int i=0;i<CloudMethods.Names.Length;i++)
        {
            int mode=CloudMethods.Mode(i);
            Button(14+methodStride*i,121,methodStride-6,CloudMethods.Code(i),()=>stage.SetMode(mode),()=>stage.Mode==mode);
        }
        Section(36,()=>!Study.Running && !stage.Research);
        Button(14,0,141,"固定光强",()=>SetEnhanced(false),()=>!enhanced);
        Button(161,0,141,"视觉增强",()=>SetEnhanced(true),()=>enhanced);
        Section(320,()=>!Study.Running);
        string[] labels={"顺光","侧光","逆光"};
        for(int i=0;i<3;i++)
        {
            int n=i;
            Button(14+98*i,0,92,labels[n],()=>Direction(n),()=>
                Mathf.Abs(Mathf.DeltaAngle(stage.Azimuth,DirectionAzimuth(n)))<.5f);
        }
        Slider(41,"主光强度",0,8,.01f,()=>stage.sun.intensity,
            v=>stage.SetSun(stage.Azimuth,stage.Elevation,v),Gold);
        Slider(80,"环境光",0,1,.001f,()=>Cloud.GetFloat("_AmbientStrength"),
            v=>Cloud.SetFloat("_AmbientStrength",v),Mint,true);
        Slider(119,"太阳方位角",0,360,1,()=>stage.Azimuth,
            v=>stage.SetSun(v,stage.Elevation,stage.sun.intensity),Gold,suffix:"°");
        Slider(158,"太阳高度角",-90,90,1,()=>stage.Elevation,
            v=>stage.SetSun(stage.Azimuth,v,stage.sun.intensity),Gold,suffix:"°");
        Slider(197,"消光系数",0,.25f,.001f,()=>Cloud.GetFloat("_Density"),
            v=>Cloud.SetFloat("_Density",v),Mint);
        Slider(236,"天空补光",0,1,.01f,()=>Cloud.GetFloat("_SkyFillStrength"),
            v=>Cloud.SetFloat("_SkyFillStrength",v),Mint);
        Slider(275,stage.stormView?"风暴云量":stage.Marine?"云量":stage.groundView?"云块大小":"云层浓度",0,1,.01f,()=>Cloud.GetFloat("_Coverage"),
            v=>Cloud.SetFloat("_Coverage",v),Mint);
        if(stage.RollingClouds)
        {
            Section(42,()=>!Study.Running && !stage.Research);
            Slider(0,"翻滚速度",0,3,.05f,()=>stage.RollSpeed,v=>stage.RollSpeed=v,Gold,suffix:"×");
        }
        Section(44,()=>!Study.Running && stage.Mode==8 && !stage.Research && Cloud.GetFloat("_FieldReady")>.5f);
        Slider(0,"梦幻  ↔  写实",0,1,.01f,()=>Cloud.GetFloat("_HybridStyle"),
            v=>Cloud.SetFloat("_HybridStyle",v),Gold);

        if(stage.stormView)
        {
            Section(121,()=>!Study.Running && !stage.Research);
            Box(new Rect(14,0,288,1),Tile);
            Button(14,9,80,"降雨  G",()=>stage.RainEnabled=!stage.RainEnabled,()=>stage.RainEnabled);
            Button(100,9,116,"随机闪电  J",()=>stage.LightningEnabled=!stage.LightningEnabled,()=>stage.LightningEnabled);
            Button(222,9,80,"试闪  K",stage.TriggerLightning);
            Slider(43,"雨量",0,1,.01f,()=>stage.RainEnabled?stage.RainAmount:0f,
                v=>stage.RainAmount=v,Mint,span:136);
            Slider(43,"平均间隔",3,20,1,()=>stage.LightningInterval,
                v=>stage.LightningInterval=v,Gold,suffix:" 秒",left:166,span:136);
            Button(14,85,80,"音效  N",()=>stage.WeatherSound=!stage.WeatherSound,()=>stage.WeatherSound);
            var weather=Label(101,85,201,30,"",14,Quiet,false,true);
            repaint.Add(()=>weather.text=stage.WeatherNote);
        }

        Section(0,()=>!Study.Running && !stage.Research);
        var pause=Button(115,9,92,"",stage.TogglePause,()=>stage.WindPaused);
        repaint.Add(()=>pause.text=stage.WindPaused?"继续动画":"暂停动画");
        Section(47,()=>!Study.Running);
        Box(new Rect(14,0,288,1),Tile);
        var shape=Button(14,9,95,"",stage.CycleShape);
        var timing=Label(213,9,89,30,"",13,Quiet,false,true);
        repaint.Add(()=>{
            int sculpt=Mathf.RoundToInt(Cloud.GetFloat("_CloudSculpt"));
            string detail=sculpt==stage.WeatherShape?"风塑":sculpt>stage.SimpleShape?"精细":"基础";
            shape.text="云形 · "+detail;
            timing.text=explorer?$"{displayedMs:F1} ms / 帧":"";
        });
        Section(38,()=>!Study.Running);
        Button(14,0,141,"视觉展示",()=>Profile(false),()=>!stage.Research);
        Button(161,0,141,"科研对比",()=>Profile(true),()=>stage.Research);
        Section(38,()=>!Study.Running && explorer && CloudMethods.Index(stage.Mode)>=0);
        var baseline=Button(14,0,111,"",Study.Cycle);
        repaint.Add(()=>baseline.text=$"对照 {Study.Baseline}   ›");
        Button(131,0,171,"测量 GPU  M",Study.Toggle);
        Result(()=>Study.Status,Gold,true);
        Result(()=>Study.Difference,TextColor);
        Result(()=>Study.Error,Mint);
        Result(()=>Study.Build,Quiet);
        Layout();
    }

    // Layout and hit testing share the same active RectTransforms.
    void Section(float height,Func<bool> visible=null)
    {
        section=Place(panel,"Section",new Rect(0,0,W,height));
        sections.Add((section,visible));
    }
    void Result(Func<string> read,Color color,bool bold=false)
    {
        Section(25,()=>!string.IsNullOrEmpty(read()));
        var line=Label(15,0,290,21,"",14,color,bold);
        repaint.Add(()=>line.text=read());
    }
    void Layout()
    {
        float y=0;
        foreach(var (root,visible) in sections)
        {
            bool show=visible==null || visible();
            if(root.gameObject.activeSelf!=show)root.gameObject.SetActive(show);
            if(!show)continue;
            root.anchoredPosition=new Vector2(0,-y);
            y+=root.sizeDelta.y;
        }
        panel.sizeDelta=new Vector2(W,y+7);
        // Fit additional measurement results, but keep a dragged slider under the pointer.
        if(drag>=0)return;
        float height=Mathf.Max(MaxHeight+(stage.RollingClouds?42:0),panel.sizeDelta.y);
        float scale=Mathf.Max(.01f,Mathf.Min(Screen.height/(height+40),Screen.width/920f,1.35f));
        panel.localScale=Vector3.one*scale;
        panel.anchoredPosition=new Vector2(16,-16)*scale;
    }

    void SetEnhanced(bool value)
    {
        if(stage.Research || enhanced==value)return;
        enhanced=value;
        if(!value)return;
        for(int n=0;n<3;n++)
            if(Mathf.Abs(Mathf.DeltaAngle(stage.Azimuth,DirectionAzimuth(n)))<.5f){Direction(n);break;}
    }

    void Profile(bool research)
    {
        stage.SetResearch(research);
        if(stage.Research)enhanced=false;
    }
    float DirectionAzimuth(int n)=>Mathf.Repeat((explorer?explorer.transform.eulerAngles.y:0)+(n==0?180:n==1?90:0),360);
    void Direction(int n)
    {
        float power=stage.sun.intensity;
        if(enhanced) power=n==0?3.8f:n==1?2.5f:.28f;
        stage.SetSun(DirectionAzimuth(n),stage.Elevation,power);
    }

    static RectTransform Place(Transform parent,string name,Rect r)
    {
        var t=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        t.SetParent(parent,false);
        t.anchorMin=t.anchorMax=t.pivot=new Vector2(0,1);
        t.anchoredPosition=new Vector2(r.x,-r.y);
        t.sizeDelta=r.size;
        return t;
    }
    RawImage Box(Rect r,Color color)
    {
        var g=Place(section,"Surface",r).gameObject.AddComponent<RawImage>();
        g.color=color;g.texture=Texture2D.whiteTexture;g.raycastTarget=false;
        return g;
    }
    Text Label(float x,float y,float w,float h,string title,int size,Color color,bool bold=false,bool right=false)
    {
        var t=Place(section,title,new Rect(x,y,w,h)).gameObject.AddComponent<Text>();
        t.text=title;t.font=font;t.fontSize=size;t.color=color;t.raycastTarget=false;
        t.alignment=right?TextAnchor.MiddleRight:TextAnchor.MiddleLeft;
        t.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        t.horizontalOverflow=HorizontalWrapMode.Overflow;t.verticalOverflow=VerticalWrapMode.Overflow;
        return t;
    }
    Text Button(float x,float y,float width,string title,Action click,Func<bool> selected=null)
    {
        var r=new Rect(x,y,width,30);
        var bg=Box(r,Tile);
        var t=Label(x,y,width,30,title,15,TextColor);
        t.alignment=TextAnchor.MiddleCenter;
        buttons.Add((bg.rectTransform,click));
        if(selected==null)return t;
        var bar=Box(new Rect(x,y+28,width,2),Mint);
        repaint.Add(()=>{
            bool on=selected();
            bg.color=on?Active:Tile;t.color=on?Mint:TextColor;bar.enabled=on;
        });
        return t;
    }
    void Slider(float y,string title,float min,float max,float step,Func<float> read,Action<float> write,Color color,
        bool square=false,string suffix="",float left=14,float span=288)
    {
        Label(left+1,y,span-2,21,title,15,TextColor);
        var value=Label(left+1,y,span-2,21,"",15,color,true,true);
        var rail=Box(new Rect(left+6,y+28,span-12,4),Hex("364B5C")).rectTransform;
        var fill=Box(new Rect(left+6,y+28,1,4),color).rectTransform;
        var handle=Box(new Rect(left+1,y+23,10,14),color).rectTransform;
        void Set(float v)
        {
            Study.Invalidate();
            write(Mathf.Clamp(Mathf.Round(v/step)*step,min,max));
        }
        tracks.Add((rail,x=>{
            float f=Mathf.Clamp01(x/rail.rect.width);
            Set(Mathf.Lerp(min,max,square?f*f:f));
        },d=>Set(read()+step*d)));
        repaint.Add(()=>{
            float v=read(),f=Mathf.InverseLerp(min,max,v);
            if(square)f=Mathf.Sqrt(f);
            float w=rail.rect.width*f;
            fill.sizeDelta=new Vector2(w,4);
            handle.anchoredPosition=new Vector2(left+1+w,-y-23);
            value.text=v.ToString(step==1?"F0":step<.01f?"F3":"F2")+suffix;
        });
    }
    public void Hide(){canvas.enabled=false;drag=-1;consumed=false;}
    void Open()
    {
        explorer?.ReleasePointer();
        hidden=false;
        hintDismissed=true;
    }
    static bool Hit(RectTransform target,Vector2 point) =>
        target.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(target,point);

    void Interact(Mouse mouse)
    {
        Vector2 p=mouse.position.ReadValue();
        consumed=Study.Running || Hit(panel,p) || drag>=0;
        bool click=mouse.leftButton.wasPressedThisFrame;
        if(click)
            foreach(var b in buttons)
                if(Hit(b.target,p)){b.action();return;}

        float wheel=mouse.scroll.y.ReadValue();
        if(drag<0 && !click && wheel==0)return;
        for(int i=0;i<tracks.Count;i++)
        {
            var track=tracks[i];
            if(drag>=0 && i!=drag || !track.rail.gameObject.activeInHierarchy)continue;
            if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(track.rail,p,null,out var local))continue;
            if(drag<0)
            {
                if(local.x < -8 || local.x>track.rail.rect.width+8 || Mathf.Abs(local.y+2)>10)continue;
                if(!click){track.tick(Mathf.Sign(wheel));return;}
                drag=i;
            }
            track.set(local.x);
            if(!mouse.leftButton.isPressed)drag=-1;
            return;
        }
        drag=-1;
    }

    public void Poll()
    {
        var keys=Keyboard.current;
        var mouse=Mouse.current;
        if(keys!=null)
        {
            if(keys.mKey.wasPressedThisFrame){Open();Study.Toggle();}
            else if(!Study.Running && keys.tKey.wasPressedThisFrame){Open();Profile(!stage.Research);}
            else if(!Study.Running && keys.hKey.wasPressedThisFrame)
            {
                if(hidden || (explorer && explorer.Captured))Open();
                else hidden=true;
            }
            if(!Study.Running && keys.lKey.wasPressedThisFrame)SetEnhanced(!enhanced);
        }
        if(Study.Running)drag=-1;
        consumed=false;
        if(hint)
        {
            bool show=hidden && !hintDismissed && Time.timeSinceLevelLoad<4 && !(explorer && explorer.Captured);
            if(show && mouse!=null && mouse.leftButton.wasPressedThisFrame &&
                Hit((RectTransform)hint.transform,mouse.position.ReadValue()))
            {
                Open();
                show=false;
                consumed=true;
            }
            hint.SetActive(show);
            panel.gameObject.SetActive(!hidden);
            if(show){canvas.enabled=true;return;}
        }
        if(hidden || (explorer && explorer.Captured)){Hide();return;}
        canvas.enabled=true;
        Layout();
        if(mouse!=null && !consumed)Interact(mouse);
        if(hidden){canvas.enabled=false;drag=-1;return;}
        if(explorer && (displayedMs==0 || Time.frameCount%8==0))displayedMs=explorer.FrameMs;
        foreach(var draw in repaint)draw();
        Layout();
    }
    public void Dispose()
    {
        if(explorer)explorer.PointerOnControls=null;
        if(canvas)Object.Destroy(canvas.gameObject);
        if(font)Object.Destroy(font);
    }
}
