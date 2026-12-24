using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static CloudStudioStyle;

public sealed partial class CloudWorld
{
    Canvas overlay;
    RectTransform panel;
    Font font,numeric;
    Vector2 panelPointer;
    readonly List<(Text text,Vector2 area,int size)> captions=new();
    float textScale;
    BrushGuide guide;
    readonly List<(Rect rect,Action click,RectTransform page)> buttons=new();
    readonly List<(Rect rect,Action<float> change,RectTransform page)> tracks=new();
    RectTransform workspacePage,seedPage,brushPage,objectPage,eraserPage;
    readonly List<Action> refresh=new();
    int drag=-1;
    const float PanelHeight=708;
    RectTransform Place(Rect r)
    {
        var rt=new GameObject("Control",typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(panel,false);
        rt.anchorMax=rt.anchorMin=rt.pivot=new Vector2(0,1);
        rt.anchoredPosition=new Vector2(r.x,-r.y);
        rt.sizeDelta=r.size;
        return rt;
    }
    RawImage Box(Rect r,Color color)
    {
        var bg=Place(r).gameObject.AddComponent<RawImage>();
        bg.texture=Texture2D.whiteTexture;
        bg.color=color;
        bg.raycastTarget=false;
        return bg;
    }
    Text Label(Rect r,string title,int size,Color color,TextAnchor align=TextAnchor.MiddleLeft)
    {
        var t=Place(r).gameObject.AddComponent<Text>();
        t.text=title;t.font=font;t.fontSize=size;t.color=color;t.alignment=align;
        t.horizontalOverflow=HorizontalWrapMode.Overflow;t.verticalOverflow=VerticalWrapMode.Overflow;
        t.raycastTarget=false;
        captions.Add((t,r.size,size));
        return t;
    }
    // The world-space guides use screen pixels. Keep their canvas at 1:1 and
    // rasterize only the panel labels at the final display resolution.
    void ScaleText(float scale)
    {
        scale=Mathf.Max(1,scale);
        if(Mathf.Approximately(scale,textScale))return;
        textScale=scale;
        foreach(var (t,area,size) in captions)
        {
            t.rectTransform.sizeDelta=area*scale;
            t.rectTransform.localScale=Vector3.one/scale;
            t.fontSize=Mathf.RoundToInt(size*scale);
            if(!t.resizeTextForBestFit)continue;
            t.resizeTextMinSize=Mathf.RoundToInt(11*scale);
            t.resizeTextMaxSize=Mathf.RoundToInt(15*scale);
        }
    }
    enum ButtonStyle { Flat, Tool, Tab, Choice }
    Text Button(Rect r,string title,Action action,Func<bool> active=null,ButtonStyle style=ButtonStyle.Flat)
    {
        var bg=Box(r,Color.clear);
        var label=Label(r,title,style==ButtonStyle.Tab?15:14,Paper,TextAnchor.MiddleCenter);
        buttons.Add((r,action,panel));
        var bar=style==ButtonStyle.Tab?Box(new Rect(r.x+5,r.yMax-2,r.width-10,2),Focus):null;
        refresh.Add(()=>{
            bool over=!looking && r.Contains(panelPointer),on=active?.Invoke()==true;
            if(bar)bar.enabled=on;
            bg.color=on && style!=ButtonStyle.Tab?Active:over?Line:style switch{
                ButtonStyle.Tool=>Tile,ButtonStyle.Choice=>Card,_=>Color.clear};
            if(active!=null)
            {
                label.color=on?Focus:over || style!=ButtonStyle.Tab?Paper:Dim;
                label.fontStyle=on?FontStyle.Bold:FontStyle.Normal;
            }
        });
        return label;
    }
    void Track(float y,string name,string unit,float low,float high,Func<float> get,Action<float> set,
        float left=18,float span=272,Func<(float min,float max)> limits=null)
    {
        Label(new Rect(left,y,span,23),name,span<110?13:14,Paper);
        var value=Label(new Rect(left,y,span,23),"",span<110?14:15,Dim,TextAnchor.MiddleRight);
        value.font=numeric;
        Box(new Rect(left+3,y+30,span-6,2),Line);
        var fill=Box(new Rect(left+3,y+30,span-6,2),Dim).rectTransform;
        var thumb=Box(new Rect(left,y+25,6,12),Focus);
        var hit=new Rect(left+3,y+19,span-6,24);
        int index=tracks.Count;
        tracks.Add((hit,f=>{
            if(limits!=null)(low,high)=limits();
            set(Mathf.Lerp(low,high,f));
        },panel));
        refresh.Add(()=>{
            if(limits!=null)(low,high)=limits();
            float x=get();
            float w=(span-6)*Mathf.InverseLerp(low,high,x);
            bool over=drag==index || !looking && hit.Contains(panelPointer);
            value.text=x.ToString(high>10?"F0":"F2")+unit;
            value.color=over?Focus:Paper;
            fill.sizeDelta=new Vector2(w,2);
            thumb.color=over?Paper:Focus;
            thumb.rectTransform.anchoredPosition=new Vector2(left+w,-y-25);
        });
    }
    void BuildPanel()
    {
        font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","PingFang SC","Noto Sans CJK SC","Arial"},18);
        numeric=Font.CreateDynamicFontFromOSFont(new[]{"Consolas","Menlo","DejaVu Sans Mono","Arial"},16);
        overlay=new GameObject("Cloud sculpting",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
        overlay.transform.SetParent(transform,false);
        overlay.renderMode=RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder=30;
        panel=(RectTransform)overlay.transform;
        guide=Place(new Rect()).gameObject.AddComponent<BrushGuide>();
        guide.raycastTarget=false;
        orbit=Place(new Rect()).gameObject.AddComponent<CloudOrbitGuide>();
        panel=Place(new Rect(0,0,308,PanelHeight));
        Box(new Rect(0,0,308,PanelHeight),Ink);
        Box(new Rect(1,49,306,PanelHeight-144),CloudStudioStyle.Panel);
        Box(new Rect(16,13,32,24),Focus).texture=board.Mark;
        var shell=panel;
        panel=workspacePage=Place(new Rect(0,0,308,PanelHeight));
        Label(new Rect(57,0,82,49),"云境",19,Paper).fontStyle=FontStyle.Bold;
        Button(new Rect(110,9,63,31),"生成 G",OpenGenerator,style:ButtonStyle.Tool).color=Focus;
        Button(new Rect(176,9,56,31),"? 手册",Help).color=Dim;
        Button(new Rect(234,9,62,31),"隐藏 H",()=>hidden=true).color=Dim;
        Box(new Rect(18,87,272,1),Line);
        Rect Quarter(int i,int y)=>new(18+i*69.5f,y,63.5f,32);
        Rect Third(int i,int y)=>new(18+i*93,y,86,32);
        Button(Third(0,56),"编辑云团",()=>SwitchTool(true,false),()=>editing,ButtonStyle.Tab);
        Button(Third(1,56),"造云",()=>SwitchTool(false,false),()=>!editing && !erase,ButtonStyle.Tab);
        Button(Third(2,56),"擦除  X",()=>SwitchTool(false,true),()=>!editing && erase,ButtonStyle.Tab);
        var root=panel;
        panel=brushPage=Place(new Rect(0,0,308,PanelHeight));
        var brushInfo=Label(new Rect(18,93,272,24),"",14,Dim);
        for(int i=0;i<=CloudShapePresets.Count;i++)
        {
            int id=i;
            Button(Third(i%3,121+(i/3)*36),i==0?"自由笔刷":CloudShapePresets.ShortNames[i-1],
                ()=>SceneBrush(id),()=>!erase && shapePreset==id,ButtonStyle.Choice);
        }
        var proportions=Place(new Rect(0,0,308,PanelHeight));
        panel=proportions;
        string[] names={"积云","云带","云塔","球形"};
        for(int i=0;i<names.Length;i++)
        {
            int n=i;
            Button(Quarter(i,195),names[i],()=>Preset(n),()=>preset==n,ButtonStyle.Choice);
        }
        panel=brushPage;
        var tip=Label(new Rect(18,195,272,32),"",14,Dim);
        Track(232,"天空深度"," m",12,950,()=>depth,x=>depth=x,18,130,()=>(12,brushReach));
        Track(232,"半径"," m",8,100,()=>radius,x=>radius=x,160,130);
        Track(275,"横向拉伸"," ×",.25f,3,()=>width,x=>{width=x;preset=-1;},18,130);
        Track(275,"纵向拉伸"," ×",.12f,3,()=>height,x=>{height=x;preset=-1;},160,130);
        Track(318,"水平旋转","°",-90,90,()=>heading,x=>heading=x,18,130);
        Track(318,"笔刷浓度","",.3f,1,()=>amount,x=>amount=x,160,130);
        var editLast=Button(new Rect(18,365,272,30),"",EditLastCloud,style:ButtonStyle.Tool);
        refresh.Add(()=>{
            bool drawing=stroke!=null && stroke.strength>0;
            int owner=drawing?attachedOwner:valid?Mathf.RoundToInt(hoverHit.w):0;
            brushInfo.text=owner>0?$"续画云团 {owner:00}   ·   {Vector3.Distance(transform.position,cursor):F1} m":
                owner<0 || drawing?$"新建云团   ·   天空深度 {depth:F0} m":"绿色续画已有云，蓝色新建云团";
            brushInfo.color=owner>0?BrushGuide.SnapColor:owner<0 || drawing?BrushGuide.SkyColor:Dim;
            bool basic=shapePreset==0;
            proportions.gameObject.SetActive(basic);
            tip.text=basic?"":CloudShapePresets.Hints[shapePreset-1];
            editLast.text=Selected==null?"先画一朵云，再按 B 编辑蓝图":$"编辑云团 {selected+1:00} 的蓝图   B";
            editLast.color=Selected==null?Dim:Focus;
        });
        panel=root;
        panel=eraserPage=Place(new Rect(0,0,308,PanelHeight));
        Label(new Rect(18,100,145,26),"自动贴合云面",15,Paper);
        var distance=Label(new Rect(166,100,124,26),"",16,Focus,TextAnchor.MiddleRight);
        var target=Label(new Rect(18,129,272,24),"",14,Dim);
        Box(new Rect(18,164,272,1),Line);
        Track(176,"擦除半径"," m",8,100,()=>eraserRadius,x=>eraserRadius=x);
        Track(224,"横向拉伸"," ×",.25f,3,()=>eraserWidth,x=>eraserWidth=x,18,130);
        Track(224,"纵向拉伸"," ×",.25f,3,()=>eraserHeight,x=>eraserHeight=x,160,130);
        Track(272,"水平旋转","°",-90,90,()=>eraserHeading,x=>eraserHeading=x,18,130);
        Button(new Rect(160,277,130,31),"恢复球形",()=>{
            eraserWidth=eraserHeight=1;
            eraserHeading=0;
        },style:ButtonStyle.Tool);
        Box(new Rect(18,333,12,12),new Color(1,.42f,.27f));
        Label(new Rect(39,326,251,26),"橙红色标出将擦除的云体",14,Paper);
        Label(new Rect(18,355,272,32),"每次按下只擦一朵云，松开可换目标",14,Dim);
        refresh.Add(()=>{
            if(!erase)return;
            bool locked=stroke!=null && stroke.strength<0;
            bool hit=aimBrush && (valid || locked);
            distance.text=hit?$"{Vector3.Distance(transform.position,cursor):F1} m":"—";
            target.text=hit?(locked?$"正在擦除云团 {stroke.eraseOwner:00}":$"最近命中   云团 {hoverHit.w:00}"):
                brushHeld && aimBrush?"松开左键，重新瞄准":"将准星移到云上";
        });
        panel=root;
        panel=objectPage=Place(new Rect(0,0,308,PanelHeight));
        BuildObjectControls();
        panel=root;
        Box(new Rect(18,403,272,1),Line);
        Label(new Rect(18,411,144,30),"新云散射   F4",14,Dim);
        var modeName=Label(new Rect(133,411,157,30),"",14,Paper,TextAnchor.MiddleRight);
        float methodStride=(272f+2)/CloudMethods.Names.Length;
        for(int i=0;i<CloudMethods.Names.Length;i++)
        {
            int mode=CloudMethods.Mode(i);
            Button(new Rect(18+methodStride*i,444,methodStride-2,32),CloudMethods.Code(i),
                ()=>SetDefault(mode),()=>stage.Mode==mode,ButtonStyle.Choice);
        }
        for(int i=0;i<3;i++)
        {
            int n=i;
            Button(Third(i,484),new[]{"1 晴昼","2 落日","3 暮色"}[i],()=>stage.SetPhase(n),()=>stage.Phase==n,ButtonStyle.Choice);
        }
        Box(new Rect(18,526,272,1),Line);
        var undo=Button(Third(0,536),"撤销",()=>UndoEdit(false));
        var redoButton=Button(Third(1,536),"重做",()=>UndoEdit(true));
        Button(Third(2,536),"清空",()=>{Drawing.Clear();SwitchTool(false,false);selected=-1;});
        Button(Quarter(0,575),"保存",()=>FileAction(true));
        Button(Quarter(1,575),"载入",()=>FileAction(false));
        Button(Quarter(2,575),"云环",SunRing);
        var pause=Button(Quarter(3,575),"",()=>paused=!paused);
        var status=Label(new Rect(18,620,275,26),"",14,Paper);
        var help=Label(new Rect(18,646,276,24),"",13,Dim);
        var nav=Label(new Rect(18,670,276,24),"",13,Dim);
        refresh.Add(()=>{
            modeName.text=CloudMethods.Label(stage.Mode);
            nav.text=Drawing.Regional?"右键转向  WASD  Q/E 升降  V 换区  R 起点":CloudTerrain.Kind(Drawing.Recipe)==CloudTerrain.Mixed?
                "右键转向  WASD  Q/E 升降  V 换区  R 全景":Drawing.Recipe.version>=5?
                "右键转向  WASD  Q/E 升降  V 仰视  R 全景":"右键转向    WASD 飞行    Q/E 升降    R 归位";
            pause.text=paused?"继续 P":"暂停 P";
            undo.color=Drawing.CanUndo?Paper:Dim;
            redoButton.color=Drawing.CanRedo?Paper:Dim;
            help.text=editing?"左键选云和移动   Shift 穿过光环选云":erase?
                "滚轮调半径   Ctrl + Z 撤销   X 返回造云":"滚轮调天空深度    Shift + 滚轮调半径";
            status.text=Time.unscaledTime<until?notice:Drawing.Regional && editing?
                $"种子 {Drawing.Recipe.seed}   ·   前方 {CloudTerrain.Names[LocalRegion]}   {WeatherLabel(Drawing.Recipe)}":
                looking?"转动视角中":erase?"左键单击或拖动擦除":editing && Drawing.Recipe.IsGenerated?
                $"种子 {Drawing.Recipe.seed}   ·   {CloudTerrain.Names[CloudTerrain.Kind(Drawing.Recipe)]}   {WeatherLabel(Drawing.Recipe)}":editing?
                (Selected==null?"请切换到造云，先画一朵云":rings?"拖动光球布光，拖动圆环旋转":"F 聚焦   B 蓝图   Delete 删除云团"):
                brushHeld && aimBrush && stroke==null?"松开左键，重新选择落笔位置":
                "绿色贴合云面    蓝色使用天空深度";
        });
        var empty=Label(new Rect(18,197,272,68),"还没有云团，请切换到造云模式",15,Focus,TextAnchor.MiddleCenter);
        refresh.Add(()=>empty.enabled=editing && Selected==null);
        panel=shell;
        panel=seedPage=Place(new Rect(0,0,308,PanelHeight));
        BuildGeneratorPage();
        panel=shell;
        RefreshPanel();
    }
    void BuildObjectControls()
    {
        Button(new Rect(18,97,32,30),"‹",()=>CycleCloud(-1));
        var name=Label(new Rect(51,97,79,30),"",15,Paper,TextAnchor.MiddleCenter);
        Button(new Rect(130,97,32,30),"›",()=>CycleCloud(1));
        Button(new Rect(168,97,60,30),"聚焦 F",FocusCloud);
        Button(new Rect(234,97,56,30),"删除",DeleteSelected).color=Error;
        var graph=Button(new Rect(18,134,183,34),"算法蓝图  B",OpenBoard,()=>Selected?.custom==true,ButtonStyle.Tool);
        graph.resizeTextForBestFit=true;
        graph.horizontalOverflow=HorizontalWrapMode.Wrap;
        var shared=Button(new Rect(207,134,83,34),"套用默认",UseDefault,style:ButtonStyle.Tool);
        for(int i=0;i<3;i++)
        {
            int n=i;
            float x=18+i*93;
            Track(174,"位置"+"XYZ"[i],"",Drawing.Bounds.min[i],Drawing.Bounds.max[i],
                ()=>Selected==null?0:Selected.center[n],v=>ChangeBox(s=>s.center[n]=Mathf.Round(v)),x,86,
                ()=>(Drawing.Bounds.min[n],Drawing.Bounds.max[n]));
            Track(217,new[]{"箱宽","箱高","箱深"}[i],"",10,Drawing.Bounds.size[i],
                ()=>Selected==null?10:2*Selected.halfSize[n],v=>ChangeBox(s=>s.halfSize[n]=Mathf.Round(v)*.5f),x,86);
        }
        Track(260,"旋转","°",-180,180,()=>Selected?.rotation??0,
            v=>ChangeBox(s=>s.rotation=Mathf.Round(v)),18,130);
        Track(260,"消光"," ×",.05f,3,()=>Selected?.density??1,
            v=>ChangeBox(s=>s.density=Mathf.Round(v*100)*.01f),160,130);
        Box(new Rect(18,307,272,1),Line);
        Button(new Rect(18,314,88,30),"光源双环",()=>rings=!rings,()=>rings,ButtonStyle.Choice);
        var light=Label(new Rect(110,314,180,30),"",14,Dim,TextAnchor.MiddleRight);
        Track(349,"主光强度","",0,8,()=>stage.sun.intensity,
            v=>stage.SetSun(stage.Azimuth,stage.Elevation,v),18,130);
        Track(349,"环境光","",0,1,()=>clouds.GetFloat("_AmbientStrength"),
            v=>clouds.SetFloat("_AmbientStrength",v),160,130);
        refresh.Add(()=>{
            name.text=$"云团 {selected+1:00}";
            var s=Selected;
            string title=s==null?"":s.custom?s.graph.OutputBlock.title:CloudMethods.Label(s.presetMode);
            if(title.Length>8 && title!=CloudMethods.Label((int)CloudLightingModel.BeerPowder))
                title=title.Substring(0,7)+"…";
            graph.text="算法蓝图    "+title;
            graph.color=Focus;
            bool same=s!=null && !s.custom && s.presetMode==stage.Mode;
            bool restore=same && s.graph?.OutputBlock!=null;
            shared.text=restore?"恢复蓝图":same?"已套用":"套用默认";
            shared.color=restore || !same?Paper:Dim;
            light.text=$"方位 {stage.Azimuth:F0}°    高度 {stage.Elevation:F0}°";
        });
    }
    // Keep a working margin at 720p and scale the overlay with high-DPI displays.
    float PanelScale=>Mathf.Min(Screen.height/(PanelHeight+32),Screen.width/840f,1+Screen.height/1800f);
    bool PanelInput(Vector2 pixel,Mouse m)
    {
        if(hidden || looking)return false;
        Vector2 p=new Vector2(pixel.x,Screen.height-pixel.y)/PanelScale-Vector2.one*16;
        panelPointer=p;
        bool over=panel.rect.size.x>=p.x && p.x>=0 && p.y>=0 && p.y<=PanelHeight;
        if(over && m.leftButton.wasPressedThisFrame)
        {
            foreach(var b in buttons)
                if(b.page.gameObject.activeInHierarchy && b.rect.Contains(p)){b.click();return true;}
            for(int i=0;i<tracks.Count;i++)
            {
                var r=tracks[i].rect;
                if(!tracks[i].page.gameObject.activeInHierarchy)continue;
                r.xMin-=7;r.xMax+=7;
                if(r.Contains(p))drag=i;
            }
        }
        if(drag>=0)
        {
            var t=tracks[drag];
            t.change((p.x-t.rect.x)/t.rect.width);
            if(!m.leftButton.isPressed){drag=-1;editingBox=false;}
            return true;
        }
        return over;
    }
    void RefreshPanel()
    {
        overlay.enabled=!hidden && !board.Visible;
        if(!overlay.enabled)return;
        workspacePage.gameObject.SetActive(!Drawing.PreviewingWorld);
        seedPage.gameObject.SetActive(Drawing.PreviewingWorld);
        brushPage.gameObject.SetActive(!editing && !erase);
        eraserPage.gameObject.SetActive(!editing && erase);
        objectPage.gameObject.SetActive(editing && Selected!=null);
        float scale=PanelScale;
        panel.localScale=Vector3.one*scale;
        panel.anchoredPosition=new Vector2(16,-16)*scale;
        ScaleText(scale);
        foreach(var f in refresh)f();
        guide.enabled=!Drawing.PreviewingWorld && !editing && aimBrush;
        if(guide.enabled)
        {
            bool onCloud=stroke!=null?attachedOwner>0:valid && hoverHit.w>0;
            guide.Aim(eye.ScreenToViewportPoint(brushPixel),erase,onCloud,valid || stroke!=null);
        }
        orbit.enabled=!Drawing.PreviewingWorld && editing && Selected!=null;
        if(orbit.enabled)orbit.Show(eye,Selected.center,Selected.halfSize,Selected.rotation,
            OrbitRadius,stage.Azimuth,stage.Elevation,rings);
    }
}
