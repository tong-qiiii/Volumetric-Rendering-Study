using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using static CloudStudioStyle;

public sealed partial class CloudWorld
{
    static readonly string[] WeatherNames={"混合","晴空","云海","云街","风暴"};
    static string WeatherLabel(CloudSeed recipe)=>recipe.version>=3?
        CloudClimate.Weather[recipe.weather]:WeatherNames[recipe.weather];
    static readonly Rect SeedBox=new(18,84,177,36);
    CloudSeed draft;
    string seedText="",seedNote;
    float nextRender,noteEnd;
    bool typing,replaceDigits,defaultCoverage;
    int regionView;
    (int index,bool hidden,Vector3 eye,float pitch,float yaw,float depth,float time,int region) previousWorld;


    void OpenGenerator()
    {
        if(Drawing.PreviewingWorld || board.Visible)return;
        CancelGesture();
        if(looking)Look(false);
        previousWorld=(selected,hidden,transform.position,pitch,yaw,depth,time,regionView);
        hidden=valid=false;
        selected=-1;
        time=0;
        noteEnd=0;
        defaultCoverage=false;
        if(Drawing.Recipe.Valid)PreviewSeed(Drawing.Recipe);
        else PreviewDefaults();
    }
    void PreviewDefaults()
    {
        PreviewSeed(CloudSeed.Default(stage.Mode));
        defaultCoverage=true;
    }
    void PreviewSeed(CloudSeed recipe)
    {
        typing=replaceDigits=false;
        draft=recipe;
        seedText=recipe.seed.ToString(CultureInfo.InvariantCulture);
        RenderSeed();
    }
    void RenderSeed()
    {
        // Keep the camera for same-seed comparisons. SyncGround raises it
        // if a taller CW6 ridge would put the old position underground.
        bool sameMap=draft.version>=4 && Drawing.Recipe.version>=4 && draft.MapScale==Drawing.Recipe.MapScale &&
            draft.seed==Drawing.Recipe.seed && draft.terrain==Drawing.Recipe.terrain;
        bool resetView=(!Drawing.PreviewingWorld && !(sameMap && Drawing.Regional)) ||
            (draft.version!=Drawing.Recipe.version && !sameMap) ||
            (draft.version>=3?CloudTerrain.Kind(draft)!=CloudTerrain.Kind(Drawing.Recipe) ||
                (CloudTerrain.Kind(draft)==CloudTerrain.Mixed && draft.seed!=Drawing.Recipe.seed):
                draft.weather!=Drawing.Recipe.weather);
        Drawing.PreviewWorld(CloudGenerator.Generate(draft,Drawing.BoundsFor(draft)),draft);
        if(resetView)Home();
        nextRender=Time.realtimeSinceStartup+.12f;
    }
    void CancelGenerator()
    {
        if(!Drawing.PreviewingWorld)return;
        CancelGesture();
        if(looking)Look(false);
        Drawing.CancelWorldPreview();
        var prior=previousWorld;
        regionView=prior.region;
        (selected,hidden,pitch,yaw,depth,time)=(prior.index,prior.hidden,prior.pitch,prior.yaw,prior.depth,prior.time);
        transform.SetPositionAndRotation(prior.eye,Quaternion.Euler(pitch,yaw,0));
        typing=false;
        Notify("已还原地形和云团");
    }
    void ApplyGenerator()
    {
        if(!Drawing.PreviewingWorld || !ReadSeed())return;
        if(looking)Look(false);
        if(!draft.Equals(Drawing.Recipe))RenderSeed();
        Drawing.CommitWorldPreview();
        typing=false;
        selected=Drawing.Regional?NearbyCloud():0;
        SwitchTool(true,false);
        Notify($"{CloudTerrain.Names[CloudTerrain.Kind(draft)]}   {Drawing.Items.Count} 组云团    Ctrl + Z 撤销");
    }
    bool ReadSeed()
    {
        if(!int.TryParse(seedText,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int value))return false;
        if(value!=draft.seed)UseBiomes();
        draft.seed=value;
        return true;
    }
    void UseBiomes(bool holdTerrain=false)
    {
        // Weather and density are already supported by CW4. Only choosing
        // a terrain (including the current one) or a new seed upgrades it.
        if(draft.version==CloudSeed.CurrentVersion || (holdTerrain && draft.version>=4))return;
        if(holdTerrain && draft.version==3 && draft.terrain==0)
            draft.terrain=CloudTerrain.Kind(draft)-4;
        if(draft.version<3){draft.terrain=0;draft.weather=0;}
        draft.version=CloudSeed.CurrentVersion;
    }
    void Shuffle()
    {
        int value;
        do value=BitConverter.ToInt32(Guid.NewGuid().ToByteArray(),0);
        while(value==draft.seed);
        draft.seed=value;
        UseBiomes();
        PreviewSeed(draft);
    }
    void SeedNotice(string message)
    {
        seedNote=message;
        noteEnd=Time.unscaledTime+2.4f;
    }
    void CopyRecipe()
    {
        if(!ReadSeed())return;
        GUIUtility.systemCopyBuffer=draft.Code;
        SeedNotice("已复制初始配方，不含手工编辑");
    }
    void PasteRecipe()
    {
        if(!CloudSeed.TryParse(GUIUtility.systemCopyBuffer,out var recipe))
        {
            SeedNotice($"请粘贴完整的 CW1 至 CW{CloudSeed.CurrentVersion} 配方");
            return;
        }
        defaultCoverage=false;
        PreviewSeed(recipe);
        SeedNotice("已载入配方，应用后可继续编辑");
    }

    // Use explicit key maps. Input System's top-row digit enum starts at 1.
    static readonly Key[] Digits={Key.Digit0,Key.Digit1,Key.Digit2,Key.Digit3,Key.Digit4,
        Key.Digit5,Key.Digit6,Key.Digit7,Key.Digit8,Key.Digit9};
    static readonly Key[] PadDigits={Key.Numpad0,Key.Numpad1,Key.Numpad2,Key.Numpad3,Key.Numpad4,
        Key.Numpad5,Key.Numpad6,Key.Numpad7,Key.Numpad8,Key.Numpad9};
    void TypeSeed(Keyboard k)
    {
        if(k.ctrlKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed)
        {
            if(k.aKey.wasPressedThisFrame)replaceDigits=true;
            if(k.cKey.wasPressedThisFrame)GUIUtility.systemCopyBuffer=seedText;
            if(k.vKey.wasPressedThisFrame)
            {
                string input=GUIUtility.systemCopyBuffer.Trim();
                if(input.StartsWith("CW",StringComparison.Ordinal)){PasteRecipe();return;}
                if(!int.TryParse(input,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int seed))
                {SeedNotice("请粘贴整数或完整配方");return;}
                seedText=seed.ToString(CultureInfo.InvariantCulture);
                replaceDigits=true;
                nextRender=0;
            }
            return;
        }
        string old=seedText;
        if(k.backspaceKey.wasPressedThisFrame || k.deleteKey.wasPressedThisFrame)
        {
            seedText=replaceDigits || seedText.Length==0?"":seedText.Substring(0,seedText.Length-1);
            replaceDigits=false;
        }
        if(k.minusKey.wasPressedThisFrame || k.numpadMinusKey.wasPressedThisFrame)
        {
            seedText=replaceDigits?"-":seedText.StartsWith("-")?seedText.Substring(1):"-"+seedText;
            replaceDigits=false;
        }
        for(int i=0;i<10;i++)
        {
            if(!k[Digits[i]].wasPressedThisFrame && !k[PadDigits[i]].wasPressedThisFrame)continue;
            if(replaceDigits)seedText="";
            replaceDigits=false;
            if(seedText.Length<11)seedText+=(char)('0'+i);
        }
        if(seedText!=old)nextRender=Time.realtimeSinceStartup+.25f;
    }
    void GeneratorInput(Mouse m,Keyboard k)
    {
        if(k.escapeKey.wasPressedThisFrame){CancelGenerator();return;}
        if(m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)typing=false;
        bool over=PanelInput(m.position.ReadValue(),m);
        if(!Drawing.PreviewingWorld)return;
        if(typing)TypeSeed(k);
        else
        {
            if(k.rKey.wasPressedThisFrame)Home();
            if(k.vKey.wasPressedThisFrame && !k.ctrlKey.isPressed)NextRegion();
            Navigate(m,k,over);
        }
        if(k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame){ApplyGenerator();return;}
        if(ReadSeed() && !draft.Equals(Drawing.Recipe) &&
           (Time.realtimeSinceStartup>=nextRender || (!typing && drag<0)))RenderSeed();
    }

    void BuildGeneratorPage()
    {
        Label(new Rect(57,0,134,49),"生成世界",19,Paper).fontStyle=FontStyle.Bold;
        Button(new Rect(207,9,83,31),"恢复默认",PreviewDefaults).color=Dim;
        Label(new Rect(18,55,100,26),"世界种子",15,Paper);
        var total=Label(new Rect(127,55,163,26),"",14,Focus,TextAnchor.MiddleRight);
        var border=Box(SeedBox,Line);
        var field=Box(new Rect(19,85,175,34),Ink);
        var number=Label(new Rect(29,84,160,36),"",17,Paper);
        number.font=numeric;
        buttons.Add((SeedBox,()=>typing=replaceDigits=true,panel));
        Button(new Rect(202,84,88,36),"换一个",Shuffle,style:ButtonStyle.Tool);
        var inputTip=Label(new Rect(18,122,272,24),"",14,Paper);
        var kind=Label(new Rect(103,122,187,24),"",13,Dim,TextAnchor.MiddleRight);

        Rect Slot(int n,float y)=>new(18+55*n,y,52,30);
        for(int i=0;i<7;i++)
        {
            int id=i;
            Button(new Rect(18+i*39,147,37,30),id==0?"混合":CloudTerrain.Names[id+4],
                ()=>{
                    UseBiomes();
                    draft.terrain=id;
                    if(defaultCoverage)draft.coverage=id==0?CloudSeed.MixedCoverage:CloudSeed.StudyCoverage;
                },()=>draft.version>=4 && draft.terrain==id,ButtonStyle.Choice);
        }
        Label(new Rect(18,178,272,24),"天气",14,Paper);
        for(int i=0;i<CloudClimate.Weather.Length;i++)
        {
            int id=i;
            Button(Slot(i,202),CloudClimate.Weather[i],()=>{UseBiomes(true);draft.weather=id;},
                ()=>draft.version>=3 && draft.weather==id,ButtonStyle.Choice);
        }
        var hint=Label(new Rect(18,232,272,22),"",14,Focus);
        Box(new Rect(18,255,272,1),Line);
        Track(265,"云量","%",10,100,()=>draft.coverage,x=>{
            defaultCoverage=false;
            draft.coverage=Mathf.RoundToInt(x);
        },18,128);
        Track(265,"云密度","%",40,180,()=>draft.DensityPercent,x=>{
            UseBiomes(true);draft.densityOffset=Mathf.RoundToInt(x)-100;
        },162,128);
        Track(312,"对流强度","%",0,100,()=>draft.convection,x=>draft.convection=Mathf.RoundToInt(x));
        Track(359,"风向","°",-180,180,()=>draft.wind,x=>draft.wind=Mathf.RoundToInt(x));
        Track(406,"高度偏移"," m",-30,55,()=>draft.altitude,x=>draft.altitude=Mathf.RoundToInt(x));
        var level=Label(new Rect(94,406,128,23),"",14,Focus,TextAnchor.MiddleCenter);
        Box(new Rect(18,457,272,1),Line);
        Label(new Rect(18,465,128,27),"初始散射",14,Paper);
        var modeLabel=Label(new Rect(130,465,160,27),"",14,Dim,TextAnchor.MiddleRight);
        for(int i=0;i<CloudMethods.Names.Length;i++)
        {
            int mode=CloudMethods.Mode(i);
            Button(Slot(i,497),CloudMethods.Code(i),()=>draft.mode=mode,()=>draft.mode==mode,ButtonStyle.Choice);
        }
        Button(new Rect(18,544,133,32),"复制配方",CopyRecipe,style:ButtonStyle.Tool);
        Button(new Rect(157,544,133,32),"粘贴配方",PasteRecipe,style:ButtonStyle.Tool);
        var message=Label(new Rect(18,579,272,26),"",13,Dim);
        var visitRect=new Rect(18,581,166,31);
        var homeRect=new Rect(190,581,100,31);
        var visitBox=Box(visitRect,Tile);
        var homeBox=Box(homeRect,Tile);
        var visit=Label(visitRect,"",14,Paper,TextAnchor.MiddleCenter);
        var overview=Label(homeRect,"回全景   R",14,Paper,TextAnchor.MiddleCenter);
        buttons.Add((visitRect,()=>{if(visit.enabled)NextRegion();},panel));
        buttons.Add((homeRect,()=>{if(overview.enabled)Home();},panel));
        var applyRect=new Rect(18,626,174,38);
        var apply=Box(applyRect,Focus);
        Label(applyRect,"应用世界   Enter",15,Ink,TextAnchor.MiddleCenter).fontStyle=FontStyle.Bold;
        buttons.Add((applyRect,ApplyGenerator,panel));
        Button(new Rect(199,626,91,38),"取消 Esc",CancelGenerator,style:ButtonStyle.Tool);
        Label(new Rect(18,670,272,24),"应用将替换地形和云团，Ctrl + Z 撤销",13,Dim);
        refresh.Add(()=>{
            if(!Drawing.PreviewingWorld)return;
            bool ok=int.TryParse(seedText,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out _);
            total.text=$"CW{draft.version}  预览   {Drawing.Items.Count} 组云团";
            number.text=seedText+(typing && !replaceDigits?"|":"");
            border.color=!ok?Error:typing || SeedBox.Contains(panelPointer)?Focus:Line;
            field.color=typing && replaceDigits?Active:Ink;
            inputTip.color=ok?Paper:Error;
            inputTip.text=!ok?"种子范围 −2147483648 至 2147483647":
                draft.version>=4 && draft.version<CloudSeed.CurrentVersion?"重选生态升级":"生态地形";
            level.text=draft.version>=6?$"统一云底 {draft.CloudBase} m":"";
            kind.text=!ok?"":Drawing.Regional?"多生态    3.84 km × 3.84 km":
                "当前   "+CloudTerrain.Names[CloudTerrain.Kind(Drawing.Recipe)];
            bool mixed=CloudTerrain.Kind(draft)==CloudTerrain.Mixed;
            bool local=mixed && regionView>=5;
            hint.text=Drawing.Regional?LocalWeather(draft):local?CloudTerrain.Names[regionView]+"    "+CloudClimate.Label(regionView,draft.weather):
                mixed?"六种生态共存，云型随地形与天气变化":
                "生成云型    "+(draft.version>=3?CloudClimate.Label(draft):WeatherLabel(draft));
            if(draft.version>=6)hint.text=hint.text.Replace("低雾","雾状层云");
            modeLabel.text=CloudMethods.Label(draft.mode);
            apply.color=!ok?Dim:applyRect.Contains(panelPointer)?Paper:Focus;
            bool showViews=(mixed || draft.version>=5) && !typing && Time.unscaledTime>=noteEnd;
            message.enabled=!showViews;
            visit.enabled=overview.enabled=visitBox.enabled=homeBox.enabled=showViews;
            visitBox.color=visitRect.Contains(panelPointer)?Line:Tile;
            homeBox.color=homeRect.Contains(panelPointer)?Line:Tile;
            if(showViews)overview.text=Drawing.Regional?"回起点   R":"回全景   R";
            visit.text=mixed?"前往"+(regionView==10?(Drawing.Regional?"起点":"全景"):CloudTerrain.Names[regionView==0?5:regionView+1])+"    V":"仰视云底    V";
            message.text=Time.unscaledTime<noteEnd?seedNote:typing?"输入整数    Ctrl + A 全选    Ctrl + V 粘贴":
                draft.version<4?"旧版世界，点「混合」启用多生态地图":
                draft.weather==4?"雷暴生成云体，降雨和闪电保留在风暴场景":"配方记录初始地形和云团，编辑后请保存";
        });
    }
}
