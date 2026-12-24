using System;
using UnityEngine;
using static CloudStudioStyle;

public sealed partial class CloudBlockBoard
{
    readonly CloudBlock[] sceneBlocks=BuildSceneBlocks(true),simpleScenes=BuildSceneBlocks(false);
    readonly CloudBlock[] climateBlocks=BuildClimateBlocks(true),simpleClimate=BuildClimateBlocks(false);
    bool climatePage,simpleLibrary;
    static CloudBlock[] BuildClimateBlocks(bool detail)
    {
        var list=new CloudBlock[CloudShapePresets.LastId-CloudShapePresets.Count];
        for(int i=0;i<list.Length;i++)list[i]=CloudClimate.Form(CloudShapePresets.Count+1+i,false,detail,detailedBiome:detail);
        return list;
    }
    static CloudBlock[] BuildSceneBlocks(bool detail)
    {
        var list=new CloudBlock[CloudShapePresets.Count];
        for(int i=0;i<list.Length;i++)list[i]=CloudShapePresets.Block(i,detail);
        return list;
    }
    CloudBlock[] ShapeLibrary(bool simple)=>climatePage?
        (simple?simpleClimate:climateBlocks):(simple?simpleScenes:sceneBlocks);

    static readonly Rect[] PaletteTabs={
        new(12,Top,68,31),new(82,Top,53,31),new(137,Top,43,31)
    };
    static readonly string[] PhaseHints={
        "用 g 调节散射方向","混合前向与后向两瓣","近似水滴的方向分布","向各个方向均匀散射"
    };
    static readonly string[] ScatterHints={
        "只计算一次散射","叠加四项逐渐减弱的光","按角度和厚度增强亮边","加入周围云团的补光","混合光场与高阶散射"
    };

    CloudBlock ConnectedBlock(int kind)
    {
        var output=graph.OutputBlock;
        return output==null || kind==2 ? output : Find(Read(output,kind));
    }

    // Each page fits at 720p. Clicks audition the
    // shape; dragging a tile onto the canvas still makes a disconnected copy.
    void TemplatePalette(bool hitTest)
    {
        for(int i=0;i<PaletteTabs.Length;i++)
        {
            Rect tab=PaletteTabs[i];
            if(hitTest)
            {
                if(!tab.Contains(pointer))continue;
                paletteKind=i;
                var current=ConnectedBlock(i);
                if(current!=null)Select(current);
                Notice(i==0?"点击云形只替换塑形，保留体积箱、相函数和散射。拖至画布可另存备选。":
                    "点击积木只替换"+Kinds[i]+"，拖至画布可以手动连线。");
                return;
            }
            bool on=paletteKind==i;
            Box(tab,on?Line:tab.Contains(pointer)?Tile:Ink,1);
            Label(tab,Kinds[i],14,on?Text:Secondary,on,TextAnchor.MiddleCenter);
        }
        int kind=paletteKind;
        bool shapes=kind==0;
        var tint=Dim;
        var active=ConnectedBlock(kind);
        var create=new Rect(115,Top+39,65,26);
        if(hitTest && create.Contains(pointer)){NewCustom(kind);return;}
        if(!hitTest)
        {
            Label(new Rect(15,Top+37,98,30),shapes?"基础云形":Kinds[kind]+"积木",13,tint,true);
            ActionLabel(create,"+ 自写",Text);
        }
        float y=Top+70;
        int index=0;
        foreach(var b in templates)
        {
            if(b.kind!=kind)continue;
            var hint=shapes?null:(kind==1?PhaseHints:ScatterHints)[index];
            PaletteTile(b,active,y,hint,hitTest,shapes?index:-1);
            index++;
            y+=shapes?39:65;
        }
        if(!shapes)
        {
            if(!hitTest)Label(new Rect(15,y+4,165,72),
                kind==1?"只替换相函数，保留\n当前云形和散射公式。":"只替换散射公式。\n用预览上方的预设，\n可一起更换相函数。",13,Secondary);
            return;
        }
        for(int i=0;i<2;i++)
        {
            Rect tab=new(12+i*85,y,83,27);
            if(hitTest)
            {
                if(tab.Contains(pointer)){climatePage=i==1;return;}
                continue;
            }
            bool on=climatePage==(i==1);
            Box(tab,on?Line:tab.Contains(pointer)?Tile:Ink,1);
            Label(tab,i==1?"生态云形":"场景云形",13,on?Text:Secondary,on,TextAnchor.MiddleCenter);
        }
        y+=31;
        var blocks=ShapeLibrary(simpleLibrary);
        for(int i=0;i<blocks.Length;i++,y+=climatePage?37:60)
            PaletteTile(blocks[i],active,y,climatePage?null:CloudShapePresets.Hints[i],hitTest,climatePage?-1:i+3);
        // Select an alternate preset, never overwrite an edited block.
        for(int i=0;i<2;i++)
        {
            Rect tab=new(12+i*85,645,83,29);
            bool on=simpleLibrary==(i==1);
            if(hitTest)
            {
                if(!tab.Contains(pointer) || on)continue;
                int match=Array.FindIndex(blocks,b=>b.code==active?.code);
                simpleLibrary=i==1;
                if(match>=0)UseShape(ShapeLibrary(simpleLibrary)[match]);
                else Notice("已切换积木库。点选云形进行预览，当前代码保留在画布上。");
                return;
            }
            Box(tab,on?Line:tab.Contains(pointer)?Tile:Ink,1);
            Label(tab,i==0?"高精度":"简版公式",13,on?Focus:Secondary,on,TextAnchor.MiddleCenter);
        }
    }
    void PaletteTile(CloudBlock block,CloudBlock active,float y,string hint,bool hitTest,int sample)
    {
        Rect tile=new(12,y,Left-24,hint==null?34:55);
        if(hitTest)
        {
            if(tile.Contains(pointer)){gesture=Gesture.Template;source=block;}
            return;
        }
        bool used=active?.code==block.code;
        bool changed=!used && active?.title==block.title;
        bool on=used || changed,hover=tile.Contains(pointer);
        if(on || hover)Box(tile,on?Active:Tile,2);
        if(on)Box(new Rect(tile.x,y+2,2,tile.height-4),Focus);
        if(sample>=0 && formSamples)
        {
            float h=sample<3?32:36;
            var thumb=new Rect(17,y+(tile.height-h)*.5f,h*16/9,h);
            GUI.DrawTextureWithTexCoords(thumb,formSamples,new Rect(0,(7-sample)*.125f,1,.125f));
            Label(new Rect(86,y,94,tile.height),block.title+(changed?" *":""),14,on?Focus:Text,on);
            return;
        }
        float row=hint==null?tile.height:30;
        Label(new Rect(21,y,155,row),block.title+(changed?" *":""),14,on?Focus:Text,on);
        if(hint!=null)Label(new Rect(21,y+27,155,23),hint,13,Secondary);
    }
    // Switching back to an unedited block should not consume more slots.
    // Edited versions stay on the canvas for reuse or manual reconnection.
    void UseShape(CloudBlock fresh)
    {
        var output=graph.OutputBlock;
        var old=Find(output?.shape??0);
        bool Same(CloudBlock b)=>b!=null && b.kind==0 && b.title==fresh.title && b.code==fresh.code;
        var match=Same(old)?old:graph.blocks.Find(Same);
        if(match==null){InsertActive(fresh);return;}
        if(expanded){expanded=false;Layout();}
        if(output==null)
        {
            Select(match);
            pan=canvas.size*.5f-match.position-new Vector2(88,54);
            Notice("画布上已有「"+match.title+"」。请将塑形积木连接到散射，再将散射连接到云体输出。");
            return;
        }
        if(old!=null && old!=match)(old.position,match.position)=(match.position,old.position);
        output.shape=match.id;
        Select(match);
        if(old==null)ArrangeNodes();
        else if(!expanded && !canvas.Contains(canvas.position+pan+match.position+new Vector2(88,54)))
            pan=canvas.size*.5f-match.position-new Vector2(88,54);
        Notice("已接入「"+match.title+"」，体积箱与光照不变。");
    }

    static string OutputHint(int kind)=>kind switch{
        0=>"输出密度，0 表示空，1 表示最浓。",
        1=>"输出方向权重，1 表示均匀散射。结果传给 phase。",
        _=>"输出当前项的光照贡献，值越大通常越亮。"
    };

    // Read the same short definitions as the manual. Local names are scoped
    // to the example, so e.g. 'w' need not mean the same thing in two blocks.
    string WordHint(string word,int scene)
    {
        if(string.IsNullOrEmpty(word) || char.IsDigit(word[0]))return null;
        int kind=selected.kind;
        if(word=="slider")return "参数依次为当前值、最小值、最大值和步长。切换到「参数」即可直接拖动。";
        if(selected.code.Contains("slider("))
        {
            ReadParameters(selected);
            if(adjustable.Exists(p=>p.name==word))
                return Meaning(word).description??"这个变量可在「参数」页拖动，拖动的结果会写回当前代码。";
        }
        if(word=="return")return "结束当前函数并交回一个数。积木最外层"+OutputHint(kind);
        if(word=="float")return "给一个数或函数起名字。等号右边是算式，结果保存到左边的名字里。";
        if(word=="if" || word=="else")return "if 的条件成立时执行后面的语句。条件不成立时执行 else 后的语句。";
        if(word=="pi" || word=="PI")return "圆周率约为 3.14159。角度用弧度表示，2 × PI 是一整圈。";
        if(kind==0 && (word=="x" || word=="y" || word=="z"))
            return word switch{"x"=>"箱内横向坐标，左边为 −1，中央为 0，右边为 1。",
                "y"=>"箱内高度坐标，底部为 −1，中央为 0，顶部为 1。等于 2*h − 1。",
                _=>"箱内纵深坐标，沿箱深从 −1 变到 1，中央为 0。"};
        foreach(var row in ManualPages[kind+1].rows)
            if(row.key.StartsWith(word+" ",StringComparison.Ordinal))return row.meaning;
        for(int i=6;i<ManualPages.Length;i++)
            foreach(var row in ManualPages[i].rows)
            {
                int at=row.key.IndexOf(word+"(",StringComparison.Ordinal);
                if(at>=0 && (at==0 || char.IsWhiteSpace(row.key[at-1])))return row.meaning;
            }
        if(scene>=0)
        {
            if(word=="d" || word=="depth")return "到轮廓的有符号距离或深度，正值通常在云内，负值在云外。";
            if(word=="u" || word=="v" || word=="w")return scene switch{
                0=>"水平天气场，决定大范围云顶高低。",
                1=>"积云行错开半格后得到的横坐标。",
                2=>"多层噪声叠出的天气场，让一条云带有厚有薄。",
                _=>word=="v"?"换算到塑形模型的高度。":word=="u"?"换算到塑形模型的横坐标。":"换算到塑形模型的纵深坐标。"};
            if(word=="base")return scene==3?"承托上升塔的低层云体。":"底部渐隐权重，接近 0 时云底消失。";
            if(word=="tower")return scene==3?"把上升核心与底座平滑接成一体。":"积云上方长出来的圆顶。";
            if(word=="side")return "侧面的小云瓣，用来打破对称。";
            if(word=="floorY")return scene==3?"底部凝结高度，离核心越远，云底越高。":"云底的淡入权重，让一组云共享近似平坦的底面。";
            string tip=word switch{
                "lift" or "shear" or "spacing" or "spread" or "erosion"=>CloudShapePresets.Tuning[scene]+"。",
                "bank"=>"较小范围的丘状起伏，叠在大尺度天气上。",
                "channel"=>"云顶的凹槽分布，越大越容易压低云顶。",
                "top"=>"这一列的云顶高度，减去 y 就得到当前位置离云顶的深度。",
                "shell"=>"表层权重，接近云顶时较大，保护内部连续的云层。",
                "rolls"=>"实时翻滚带来的高低变化。","cloud"=>"云顶以下的密度，之后还会裁切云底。",
                "row" or "col"=>"云胞所在的行或列，决定它在错列网格中的位置。",
                "seed"=>"按行列取出的随机数，让每朵小云高度、大小不同。",
                "up"=>"相对于当前小云凝结高度的位置。","size"=>"此处小云的尺寸倍率。",
                "a" or "b"=>"当前云胞内的水平坐标，围绕小云自身的中心计算。",
                "foot"=>"积云下部较宽的椭球。","wave"=>"让平行的云街略微弯曲。",
                "cross"=>"到最近一条云带中心的偏移，离中心越远，绝对值越大。",
                "t"=>"用云街间距归一化之后的横跨云带坐标。",
                "street"=>"条带中心处最大，向两侧减小，形成平行排列的云街。",
                "mass"=>"云街轮廓和天气场合成的覆盖强度。","crest"=>"云带上缘的高度。",
                "swell"=>"翻滚噪声带来的表面起伏。","body"=>"云带主体的密度。",
                "low"=>"到低层云带边缘的深度。","shelf"=>"下层较扁平的云带。","veil"=>"贴着主云底部的薄雾。",
                "core"=>"上升气流形成的中央云柱。","cap"=>"上方扁平的砧状云顶。",
                "tail"=>"向下风方向延伸的细长砧尾。","streak"=>"砧尾的拉伸权重，越大越平滑、越薄。",
                "edge"=>scene==2?"削弱两条云街之间的密度，让云带分开。":"将动态噪声换成表面凹凸量。",_=>null};
            if(tip!=null)return tip;
        }
        bool sample=selected.title.StartsWith("自写") || selected.code==DIYExample(kind);
        if(sample || selected.code.Contains("float ring("))
        {
            string tip=word switch{
                "ring"=>"自定义函数。根据到圆环中心线的距离 r 返回 0 到 1 的密度。",
                "r"=>"到圆环中心线的距离，越小越靠近云环中心线。",
                "arc"=>"到圆心的平面距离减去环半径，值为 0 的点正好围成一圈。",
                "d"=>"光滑云环的基础密度，乘上噪声权重后交给输出。",
                "n"=>"基础密度加上动态噪声的扰动，用来产生翻滚的边缘。",
                "front"=>"用滑块 g 控制的一瓣方向权重。正值的 g 让朝太阳看时更亮。",
                "back"=>"另一瓣使用固定负值 −0.3，背对太阳看时权重更高。",
                "direct"=>"直射项，方向权重乘以穿过云层后剩下的光线比例。",_=>null};
            if(tip!=null)return tip;
        }
        if(kind==0 && (selected.title=="蓬松积云" || selected.title=="平坦云底") && word=="d")
            return "笔刷范围和噪声相加后的中间值，再用 smoothstep 映射成密度。";
        if(kind==0 && selected.title=="薄雾云带" && word=="layer")
            return "云层中间为 1，上下两端为 0。提高幂次会使云层更薄。";
        if(kind==1 && word=="scale" && selected.code.Contains("mieScale("))
            return "相函数方向性倍率，从 1 降到 0 会逐渐趋于均匀。";
        if(kind!=2 || !Array.Exists(templates,t=>t.kind==2 &&
            (selected.title==t.title || selected.title.EndsWith(" "+t.title,StringComparison.Ordinal))))return null;
        return word switch{
            "e"=>"高阶项的消光倍率，项号越大，向光衰减越慢。","s"=>"高阶项的散射倍率，项号越大，贡献越弱。",
            "back"=>"粉末项混合权重。背对太阳时较大，面向太阳时较小。",
            "gain"=>"依据观察角度混合原始光照与粉末增益。",
            "shade"=>"云内阴影权重，向光光学厚度越大时越高。",
            "sun"=>"靠近太阳方向时趋近 1，影响混合方案选取的权重。",
            "w"=>"混合权重，越大越依赖三维间接光，越小越依赖高阶近似。",_=>null};
    }

    void DescribeCode(float x,float y,Color tint)
    {
        int scene=selected.kind==0?Array.IndexOf(CloudShapePresets.Names,selected.title):-1;
        string word=editor.Contains(pointer)?code.Token(pointer-editor.position):null;
        string hint=WordHint(word,scene);
        // Do not invent a meaning for a user-defined name. Point to the
        // definition in the editable source instead.
        if(hint==null && !string.IsNullOrEmpty(word) && !char.IsDigit(word[0]))
        {
            string source=selected.code;
            int at=source.IndexOf("float "+word,StringComparison.Ordinal);
            if(at>=0)
            {
                int end=at+6+word.Length,line=1;
                for(int i=0;i<at;i++)if(source[i]=='\n')line++;
                while(end<source.Length && char.IsWhiteSpace(source[end]))end++;
                if(end<source.Length && source[end]=='(')hint=$"第 {line} 行定义的函数。传入参数后，用 return 把结果交回调用处。";
                if(end<source.Length && source[end]=='=')hint=$"第 {line} 行定义的局部变量。等号右边的算式决定它的初值，只在这块代码中使用。";
            }
        }
        if(hint==null)
        {
            Label(new Rect(x,y,Right-28,22),"return   "+OutputHint(selected.kind),13,tint,true);
            Label(new Rect(x,y+22,Right-28,22),scene>=0?CloudShapePresets.Tuning[scene]:
                "把鼠标移到变量或函数上，查看它的作用。",13,Secondary);
            return;
        }
        label.wordWrap=true;
        Label(new Rect(x,y-3,Right-32,50),word+"   "+hint,13,Text);
        label.wordWrap=false;
    }
}
