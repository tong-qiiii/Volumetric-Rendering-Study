using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using static CloudStudioStyle;
using UnityEngine.InputSystem;

// Slider values live in the block source, so copies, undo snapshots and saves
// cannot accidentally point to another cloud's controls.
public sealed partial class CloudBlockBoard
{
    bool parameters,settings;
    int firstParameter;
    string parsedSource,parameterError;
    readonly List<CloudSlider> adjustable=new(),candidates=new();
    CloudSlider draggingParameter,configuring;
    string dragSource;
    Rect dragTrack;

    public bool AdjustingParameter=>draggingParameter!=null;
    float SideX=>width-Right+16;
    Rect ParameterTab=>new(SideX,68,61,34);
    Rect CodeTab=>new(SideX+66,68,61,34);
    Rect SettingsButton=>new(width-91,172,75,30);
    Rect SliderHelp=>new(SideX,height-Bottom-44,Right-32,32);
    Rect PageButton(int n)=>new(SideX+142+35*n,172,31,30);
    const float RowStart=215;
    float RowStride=>settings?65:95;
    int PageSize=>Math.Max(1,(int)((SliderHelp.y-RowStart-6)/RowStride));
    List<CloudSlider> Listed=>settings?candidates:adjustable;
    Rect ParamRow(int i)=>new(SideX,RowStart+i*RowStride,Right-32,RowStride-7);
    static Rect MinusButton(Rect r)=>new(r.xMax-132,r.y+8,28,27);
    static Rect PlusButton(Rect r)=>new(r.xMax-38,r.y+8,28,27);
    static Rect ParamTrack(Rect r)=>new(r.x+18,r.y+35,r.width-36,26);
    static string Number(float value)=>value.ToString("G7",CultureInfo.InvariantCulture);

    static (string label,string description) Meaning(string name)=>name switch{
        "lift"=>("云顶起伏","调大后，云海顶部高低变化更明显。"),
        "topY"=>("云顶高度","向右拖动，抬高整片云海的上表面。"),
        "roughness"=>("翻滚强度","控制噪声对轮廓的影响，设为 0 时去掉这部分扰动。"),
        "shear"=>("风切变","控制云顶的水平偏移，负值会使云顶向相反方向倾斜。"),
        "cellSize"=>("云胞大小","调大后，每团小云都会变大，相邻的云更容易连在一起。"),
        "spacing"=>("云带间距","调小后，同一体积箱内能排下更多条云带。保持正数。"),
        "bend"=>("云带弯曲","调大后，平行的云带会更弯。"),
        "crestY"=>("云带厚度","控制主云带上缘的抬升幅度。"),
        "spread"=>("砧顶宽度","调大后，顶部的扁平云砧向两侧伸展。保持正数。"),
        "drift"=>("砧顶偏移","把高处的云沿水平方向推开，负值反向。"),
        "pillar"=>("云柱宽度","控制中央上升塔的横向半径。保持正数。"),
        "erosion"=>("边缘侵蚀","调大后边缘更破碎，设为 0 可以查看九球组合的原始轮廓。"),
        "floorCut"=>("云底深度","调小后，平坦的云底向上抬升。"),
        "crown"=>("主云瓣半径","控制最大一颗球体的半径，影响主云峰的高度和宽度。"),
        "edge"=>("边缘阈值","调大后，较稀薄的部分逐渐消失。"),
        "baseY"=>("云底高度","调整平坦底面在体积箱内的高度比例。"),
        "fade"=>("云底过渡","调大后云底由透明变浓的过程更平缓。"),
        "taper"=>("收束程度","提高幂次，使云带变薄，密度更靠近中间。"),
        "mist"=>("薄雾浓度","提高薄雾的相对密度。"),
        "droplet"=>("水滴直径","以微米为单位，改变水滴的散射方向分布。"),
        "falloff"=>("方向保留","调大后，高阶散射仍然保留较强的方向性。"),
        "backG"=>("后向偏心率","取值越接近 −1，背对太阳一侧的散射峰越集中。"),
        "mixWeight"=>("后向权重","控制第二个散射瓣在混合结果中的比例。"),
        "directGain"=>("直射光倍率","缩放此积木计算的太阳直射贡献。"),
        "extinctionScale"=>("向光消光倍率","每一阶的向光消光都再乘一次这个系数。请保持正数。"),
        "octaveGain"=>("高阶散射倍率","调大后，后续各阶的散射贡献增加。"),
        "powderMix"=>("粉末效应","控制增益的混合强度，0 表示关闭粉末效应。"),
        "bounce"=>("间接补光","调大后，三维光场给暗部的补光更强。"),
        "sunCut"=>("向光抑制","朝太阳看时，调大它会降低三维光场的混合权重。"),
        "shadowMix"=>("暗部光场权重","调大后，阴影处更多采用三维光场的补光。"),
        "radius"=>("云环半径","调整云环中心线与体积箱中心的距离。"),
        "curl"=>("卷曲方向","向两侧拖动可让卷云的细丝往不同方向弯曲。"),
        "veil"=>("丝缕浓度","调低后，卷云会更加透明。"),
        "floorH"=>("云底高度","调高会切去淡积云底部更多的云瓣。"),
        "ragged"=>("轮廓起伏","调高后，边缘出现更多凹凸和缺口。"),
        "fray"=>("风丝扰动","调高后，风吹出的云丝弯曲、散开，降低时更趋平滑。"),
        "cells"=>("云胞数量","调高后，同一个体积箱里容纳更多小云胞。"),
        "gaps"=>("云隙大小","调高后，层积云之间能露出更多天空。"),
        "layers"=>("叠层间距","调高后，荚状云上下两片远离中央云片。"),
        "rim"=>("边沿柔度","调高后，荚状云的边缘逐渐变柔和。"),
        "tilt"=>("旗尾倾角","调高时云尾上扬，负值使云尾下垂。"),
        "tail"=>("旗尾收窄","调高后，旗云顺风的一端逐渐收细。"),
        "foot"=>("云底高度","调高会抬升浓积云的底边。"),
        "rolls"=>("云瓣起伏","调高后，浓积云的云瓣轮廓变化更大。"),
        "edgeLoss"=>("边缘侵蚀","增大时，浓积云外层的薄处更容易破开，保留稠密云芯。"),
        "amount"=>("雾气浓度","调高会增加整片低雾的密度。"),
        "feather"=>("雾层厚度","调高后，雾气从中心向上、下延伸。"),
        "arc"=>("前缘弧度","调高后，弧状云的两端向后弯曲。"),
        "lip"=>("下缘厚度","调高后，弧状云下方延伸的云层更厚。"),
        _=>(null,null)
    };

    void ClearParameters()
    {
        parameters=settings=false;
        parsedSource=parameterError=dragSource=null;
        configuring=draggingParameter=null;
        candidates.Clear();adjustable.Clear();
        firstParameter=0;
    }
    void SelectParameters(CloudBlock block)
    {
        ClearParameters();
        if(block==null)return;
        ReadParameters(block);
        parameters=adjustable.Count>0;
    }
    void ReadParameters(CloudBlock block)
    {
        if(block.code==parsedSource)return;
        parsedSource=block.code;
        parameterError=null;
        candidates.Clear();adjustable.Clear();
        try
        {
            foreach(var p in CloudFormula.Sliders(parsedSource,block.kind))
            {
                candidates.Add(p);
                if(p.enabled)adjustable.Add(p);
            }
        }
        catch(FormatException e){parameterError=e.Message;}
        ScrollParameters(0);
    }
    void ScrollParameters(int n)=>firstParameter=Mathf.Clamp(firstParameter+n,0,Math.Max(0,Listed.Count-PageSize));

    bool ParameterDown()
    {
        if(ParameterTab.Contains(pointer) || CodeTab.Contains(pointer))
        {
            parameters=ParameterTab.Contains(pointer);
            settings=false;
            firstParameter=0;
            if(parameters)ReadParameters(selected);
            return true;
        }
        if(!parameters || pointer.x<width-Right || pointer.y<166)return false;
        ReadParameters(selected);
        if(SliderHelp.Contains(pointer)){OpenSliderManual();return true;}
        if(SettingsButton.Contains(pointer)){settings=!settings;firstParameter=0;return true;}
        if(Listed.Count>PageSize)
        {
            if(PageButton(0).Contains(pointer)){ScrollParameters(-PageSize);return true;}
            if(PageButton(1).Contains(pointer)){ScrollParameters(PageSize);return true;}
        }
        for(int i=0;i<PageSize && firstParameter+i<Listed.Count;i++)
        {
            Rect row=ParamRow(i);
            if(!row.Contains(pointer))continue;
            var p=Listed[firstParameter+i];
            if(settings){ConfigureParameter(p);return true;}
            if(MinusButton(row).Contains(pointer) || PlusButton(row).Contains(pointer))
            {
                int sign=pointer.x<row.xMax-70?-1:1;
                try
                {
                    float value=Mathf.Clamp(p.value+sign*p.step,p.min,p.max);
                    ChangeSource(p.WithValue(selected.code,value),p.start);
                }
                catch(FormatException ex){Notice(ex.Message,true);}
            }
            else if(ParamTrack(row).Contains(pointer))
            {
                draggingParameter=p;
                dragSource=selected.code;
                dragTrack=ParamTrack(row);
                gesture=Gesture.Slider;
            }
            return true;
        }
        return true;
    }
    void ChangeSource(string sourceText,int position)
    {
        code.Record(selected.code,sourceText,position);
        selected.code=sourceText;
        ReadParameters(selected);
    }
    void DragParameter(bool release)
    {
        var p=draggingParameter;
        if(p==null)return;
        float t=Mathf.Clamp01((pointer.x-dragTrack.x)/dragTrack.width);
        try
        {
            selected.code=p.WithValue(dragSource,Mathf.Lerp(p.min,p.max,t));
        }
        catch(FormatException e){Notice(e.Message,true);release=true;}
        if(release)FinishSlider();
    }
    void FinishSlider()
    {
        if(draggingParameter==null)return;
        code.Record(dragSource,selected.code,draggingParameter.start);
        draggingParameter=null;
        dragSource=null;
        gesture=Gesture.None;
        ReadParameters(selected);
    }

    void DrawParameters(Color tint)
    {
        ReadParameters(selected);
        ScrollParameters(0);
        bool paged=Listed.Count>PageSize;
        string title=settings?"选择变量":selected.kind switch{0=>"形态控制",1=>"角度分布",_=>"散射控制"};
        Label(new Rect(SideX+2,172,140,30),title,14,Secondary,false);
        Button(SettingsButton,settings?"返回":"设置",Text);
        if(paged)
        {
            Button(PageButton(0),"‹",firstParameter>0?Text:Secondary);
            Button(PageButton(1),"›",firstParameter+PageSize<Listed.Count?Text:Secondary);
            Label(new Rect(SideX+211,172,47,30),$"{firstParameter+1}/{Listed.Count}",12,Secondary,false,TextAnchor.MiddleCenter);
        }
        Box(new Rect(SideX,SliderHelp.y-5,Right-32,1),Line);
        ActionLabel(SliderHelp,"怎样把变量设为滑块？",Secondary);
        if(Listed.Count==0)
        {
            string tip=parameterError!=null?"请先修正代码\n\n"+parameterError:
                candidates.Count>0?"这里还没有滑块。\n\n点右上角「设置」，选择一个数值变量，再点「+ 滑块」。":
                "当前积木没有可调的数值声明。\n\n在「代码」页定义一个数，记得在公式里使用它。\n\nfloat amount = 0.45;\n\n回到「参数」点「设置」，即可为它添加滑块。";
            label.wordWrap=true;
            Label(new Rect(SideX+6,RowStart+8,Right-44,SliderHelp.y-RowStart-30),tip,15,parameterError!=null?Error:Secondary,false,TextAnchor.UpperLeft);
            label.wordWrap=false;
            return;
        }
        float end=RowStart;
        for(int i=0;i<PageSize && firstParameter+i<Listed.Count;i++)
        {
            var p=Listed[firstParameter+i];
            Rect row=ParamRow(i);
            var info=Meaning(p.name);
            bool over=row.Contains(pointer);
            if(over)Box(row,Card,1);
            Box(new Rect(row.x,row.y-3,row.width,1),Line);
            float x=row.x+7,y=row.y;
            Label(new Rect(x,y+6,180,30),info.label??p.name,15,Text,true);
            if(settings)
            {
                CodeLabel(new Rect(x,y+30,204,22),p.name+"    =    "+Number(p.value),13,Secondary);
                Button(new Rect(row.xMax-105,y+13,92,32),p.enabled?"编辑范围":"+ 滑块",p.enabled?Text:Focus);
            }
            else
            {
                if(info.label!=null)
                {
                    float w=info.label.Length*15+10;
                    CodeLabel(new Rect(x+w,y+6,184-w,30),p.name,13,Secondary);
                }
                var minus=MinusButton(row);
                Box(new Rect(minus.x,minus.y,122,minus.height),Ink,2);
                ActionLabel(minus,"−",Secondary);
                ActionLabel(PlusButton(row),"+",Secondary);
                string value=Number(p.value);
                CodeLabel(new Rect(row.xMax-103,y+6,64,30),value,value.Length<8?16:11,over?tint:Text,TextAnchor.MiddleCenter);
                Rect track=ParamTrack(row);
                float pos=track.width*Mathf.InverseLerp(p.min,p.max,p.value);
                float cy=track.center.y;
                for(int j=0;j<=10;j++)
                    Box(new Rect(track.x+track.width*j/10,cy+2,1,j%5==0?7:4),Ruler);
                Box(new Rect(track.x,cy-1,track.width,2),Line);
                if(pos>0)Box(new Rect(track.x,cy-1,pos,2),over?tint:Secondary);
                Box(new Rect(track.x+pos-3,cy-7,6,15),tint,1);
                CodeLabel(new Rect(track.x,y+57,92,24),Number(p.min),13,Secondary);
                Label(new Rect(row.center.x-70,y+57,140,24),"步长  "+Number(p.step),12,Secondary,false,TextAnchor.MiddleCenter);
                CodeLabel(new Rect(track.xMax-96,y+57,96,24),Number(p.max),13,Secondary,TextAnchor.MiddleRight);
            }
            end=row.yMax;
        }
        if(SliderHelp.y-end>50)
            Label(new Rect(SideX+7,end+8,Right-46,32),settings?"移除滑块会保留变量当前的值。":"拖动预览，点 − / + 微调，Ctrl + Z 撤销。",13,Secondary);
    }
    string ParameterHint()
    {
        if(!parameters || selected==null || settings)return null;
        for(int i=0;i<PageSize && firstParameter+i<adjustable.Count;i++)
        {
            var p=adjustable[firstParameter+i];
            if(draggingParameter?.name==p.name || ParamRow(i).Contains(pointer))
                return Meaning(p.name).description??$"变量 {p.name} 的值会写入当前积木，取值范围 {Number(p.min)} 到 {Number(p.max)}。";
        }
        return null;
    }

    // Numeric editor shares the board's Input System path. Keep pending
    // edits separate until all three values pass the compiler's checks.
    readonly string[] fields=new string[3];
    static readonly string[] captions={"最小值","最大值","步长"};
    int fieldIndex;
    bool overwrite;
    string configError;
    Rect ConfigBox=>new(width*.5f-241,height*.5f-155,482,310);
    Rect ConfigField(int i)=>new(ConfigBox.x+24+i*148,ConfigBox.y+125,137,40);
    Rect ConfigRemove=>new(ConfigBox.x+24,ConfigBox.y+244,112,40);
    Rect ConfigCancel=>new(ConfigBox.x+232,ConfigBox.y+244,98,40);
    Rect ConfigAccept=>new(ConfigBox.x+340,ConfigBox.y+244,118,40);
    void ConfigureParameter(CloudSlider p)
    {
        configuring=p;
        fields[0]=p.min.ToString("R",CultureInfo.InvariantCulture);
        fields[1]=p.max.ToString("R",CultureInfo.InvariantCulture);
        fields[2]=p.step.ToString("R",CultureInfo.InvariantCulture);
        typed.Clear();
        fieldIndex=0;
        overwrite=true;
        configError=null;
    }
    void FinishConfig(bool disable)
    {
        try
        {
            float Parse(int n)
            {
                if(!float.TryParse(fields[n],NumberStyles.Float,CultureInfo.InvariantCulture,out float x)
                    || !float.IsFinite(x))throw new FormatException("请填写有效的"+captions[n]+"，小数点用英文句点。");
                return x;
            }
            var p=configuring;
            string text=disable?p.Disable(selected.code):p.Configure(selected.code,Parse(0),Parse(1),Parse(2));
            ChangeSource(text,p.start);
            configuring=null;
            settings=disable;
            int index=Listed.FindIndex(t=>t.name==p.name);
            firstParameter=Math.Max(0,index-PageSize+1);
            Notice(disable?"已保留当前值，移除滑块。":"已更新 "+p.name+" 的滑块，数值会同步写入代码。");
        }
        catch(FormatException e){configError=e.Message;}
    }
    void ConfigurationInput(Mouse m,Keyboard k)
    {
        if(k!=null && k.escapeKey.wasPressedThisFrame || m!=null && m.leftButton.wasPressedThisFrame && ConfigCancel.Contains(pointer))
        {configuring=null;typed.Clear();return;}
        if(m!=null && m.leftButton.wasPressedThisFrame)
        {
            if(ConfigAccept.Contains(pointer)){FinishConfig(false);return;}
            if(configuring.enabled && ConfigRemove.Contains(pointer)){FinishConfig(true);return;}
            for(int i=0;i<3;i++)
                if(ConfigField(i).Contains(pointer)){fieldIndex=i;overwrite=true;typed.Clear();return;}
        }
        if(k==null)return;
        if(k.tabKey.wasPressedThisFrame){fieldIndex=(fieldIndex+(k.shiftKey.isPressed?2:1))%3;overwrite=true;}
        if(k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame){FinishConfig(false);return;}
        bool ctrl=k.ctrlKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed;
        if(ctrl && k.aKey.wasPressedThisFrame)overwrite=true;
        string old=fields[fieldIndex],value=old;
        if(k.backspaceKey.wasPressedThisFrame || k.deleteKey.wasPressedThisFrame)
        {
            value=overwrite || value.Length==0?"":value.Substring(0,value.Length-1);
            overwrite=false;
        }
        string input=ctrl?(k.vKey.wasPressedThisFrame?GUIUtility.systemCopyBuffer:""):typed.ToString();
        typed.Clear();
        foreach(char c in input??"")
        {
            if("0123456789-+.eE".IndexOf(c)<0)continue;
            if(overwrite){value="";overwrite=false;}
            if(value.Length>=15)break;
            value+=c;
        }
        if(old!=value){fields[fieldIndex]=value;configError=null;}
    }
    void DrawConfiguration()
    {
        var p=configuring;
        var box=ConfigBox;
        Box(new Rect(0,0,width,height),new Color(0,0,0,.6f));
        Box(box,Ruler,3);
        Box(Inset(box,1),Panel,2);
        float x=box.x+24,y=box.y;
        Label(new Rect(x,y+14,434,34),p.enabled?"编辑滑块范围":"添加滑块",20,Text,true);
        Label(new Rect(x,y+53,430,25),p.name+"    ·    当前值 "+Number(p.value),15,Focus,true);
        for(int i=0;i<3;i++)
        {
            var r=ConfigField(i);
            bool focus=fieldIndex==i;
            Label(new Rect(r.x,r.y-29,r.width,24),captions[i],14,Secondary);
            Box(r,focus?Focus:Border,2);
            Box(Inset(r,1),focus && overwrite?Tile:Ink,1);
            string caret=focus && !overwrite && Time.unscaledTime%1<.67f?"|":"";
            Label(new Rect(r.x+9,r.y,r.width-12,r.height),fields[i]+caret,fields[i].Length>12?12:15,Text);
        }
        label.wordWrap=true;
        Label(new Rect(x,y+172,434,60),configError??
            "范围需包含当前值，步长须大于 0。点击数值后直接输入，Tab 切换输入框，Enter 确认。",14,configError!=null?Error:Secondary);
        label.wordWrap=false;
        if(p.enabled)Button(ConfigRemove,"移除滑块",Error);
        Button(ConfigCancel,"取消",Text);
        Button(ConfigAccept,p.enabled?"保存设置":"添加滑块",Ink,true);
    }
}
