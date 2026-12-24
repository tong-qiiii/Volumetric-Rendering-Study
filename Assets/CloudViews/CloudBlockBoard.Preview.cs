using UnityEngine;
using static CloudStudioStyle;
using UnityEngine.InputSystem;

public sealed partial class CloudBlockBoard
{
    public bool Visible=>IsOpen || manualOpen;
    public bool HelpVisible=>manualOpen;
    public CloudGraph Draft=>graph;
    public bool Playing {get;private set;}
    public bool Compare=>gesture==Gesture.Compare;
    public Vector2 Angles {get;private set;}
    public float Zoom {get;private set;}
    public Rect Viewport=>new(preview.x/width,1-preview.yMax/height,preview.width/width,preview.height/height);
    public void ShowHelp(){OpenManual();}
    public void Dismiss(){manualOpen=false;Close();}

    string status,previewError;
    string presetPhase,presetScatter;
    bool expanded;
    Rect preview,arrange,home,help,compare,resetView,play,expand,reference;
    Vector2 initialAngles;
    void LayoutView()
    {
        float end=height-Bottom;
        float bar=expanded?end-40:Mathf.Min(end-320,364+(height-720)*.48f);
        preview=new Rect(Left,Header,width-Left-Right,bar-Header);
        canvas=new Rect(Left,bar+40,preview.width,end-bar-40);
        arrange=new Rect(Left+5,bar+4,77,32);
        home=new Rect(Left+83,bar+4,50,32);
        float x=preview.xMax;
        resetView=new Rect(x-333,bar+4,86,32);
        play=new Rect(x-245,bar+4,80,32);
        compare=new Rect(x-163,bar+4,91,32);
        expand=new Rect(x-70,bar+4,62,32);
        help=new Rect(width-355,11,98,34);
        reference=new Rect(width-Right+16,editor.yMax+118,Right-32,30);
    }
    public void PreviewStatus(string value,string error=null)
    {
        status=value;
        previewError=error;
        if(error!=null || warning){message=null;warning=false;}
    }
    void ResetView()
    {
        // A low horizon makes separated streets look like a single bank.
        int scene=System.Array.IndexOf(CloudShapePresets.Names,Find(graph.OutputBlock?.shape??0)?.title);
        Angles=scene switch{
            0=>new Vector2(15,23),1=>new Vector2(15,20),2=>new Vector2(28,31),
            _=>new Vector2(14,7)};
        Zoom=1;
    }
    void StartView()
    {
        Playing=expanded=false;
        status="实时预览";
        previewError=null;
        RememberPreset(CloudMethods.Index(graph.presetMode)<0?null:CloudGraph.Preset(graph.presetMode));
        ResetView();
    }
    // Keep the source label after editing, while distinguishing a modified
    // pair from the original preset. A different shape alone is still a match.
    void RememberPreset(CloudGraph recipe)
    {
        presetPhase=recipe?.blocks.Find(b=>b.kind==1)?.code;
        presetScatter=recipe?.OutputBlock?.code;
    }
    bool ChangedPreset()
    {
        if(presetScatter==null)return false;
        var output=graph.OutputBlock;
        return output==null || output.code!=presetScatter || Find(output.phase)?.code!=presetPhase;
    }
    void UsePreset(int mode)
    {
        var recipe=CloudGraph.Preset(mode);
        var desired=recipe.OutputBlock;
        var angular=recipe.blocks.Find(b=>b.id==desired.phase);
        var current=graph.OutputBlock;
        var oldPhase=Find(current?.phase??0);
        var oldShape=Find(current?.shape??0);
        // If output was unplugged, prefer the last selected shape or a shape
        // already on the canvas before adding the recipe's default shape.
        var shape=oldShape ?? (selected?.kind==0?selected:Find(selected?.shape??0))
            ?? graph.blocks.Find(b=>b.kind==0);
        bool Same(CloudBlock b,CloudBlock target)=>b!=null && b.kind==target.kind &&
            b.title==target.title && b.code==target.code;
        var phase=Same(oldPhase,angular)?oldPhase:graph.blocks.Find(b=>Same(b,angular));
        // Never rewire a spare: the selected shape AND phase must already match.
        bool Reusable(CloudBlock b)=>Same(b,desired) && b.shape==shape?.id && b.phase==phase?.id;
        var scatter=Reusable(current)?current:graph.blocks.Find(Reusable);
        int count=(shape==null?1:0)+(phase==null?1:0)+(scatter==null?1:0);
        if(graph.blocks.Count+count>MaxBlocks)
        {
            Notice($"切换预设还需 {count} 个空位，画布上限为 {MaxBlocks} 块。请先删除不用的积木。",true);
            return;
        }
        RememberPreset(recipe);
        CloudBlock Activate(CloudBlock existing,CloudBlock fresh,CloudBlock previous)
        {
            var block=existing??fresh;
            if(previous!=null && previous!=block)
            {
                var spot=previous.position;
                previous.position=existing==null?SparePosition():existing.position;
                block.position=spot;
            }
            if(existing==null)
            {
                block.id=FreeBlockId();
                graph.blocks.Add(block);
            }
            return block;
        }
        if(shape==null)shape=Activate(null,recipe.blocks.Find(b=>b.kind==0),null);
        phase=Activate(phase,angular,oldPhase);
        desired.shape=shape.id;
        desired.phase=phase.id;
        scatter=Activate(scatter,desired,current);
        graph.output=scatter.id;
        graph.presetMode=mode;
        Select(scatter);
        if(current==null || oldPhase==null || oldShape==null)ArrangeNodes();
        else if(!expanded && !canvas.Contains(canvas.position+pan+scatter.position+new Vector2(88,68)))
            pan=canvas.size*.5f-scatter.position-new Vector2(88,68);
        Notice("已切换至 "+CloudMethods.Label(mode)+"，保留原有积木。应用只影响当前云团，Esc 放弃草稿。");
    }
    Rect PresetBar=>new(Left+(preview.width-618)*.5f,11,618,34);
    Rect PresetButton(int i)=>new(PresetBar.x+54+i*108+(i>2?20:0),PresetBar.y+2,i==2?124:104,28);
    string PresetHint()
    {
        if(Anisotropy.Contains(pointer) || gesture==Gesture.Anisotropy)
            return "只有相函数代码读取 g 时滑块才会生效。预设使用 HG-Draine，可以改写水滴直径和角度缩放。";
        if(preview.Contains(pointer))return "按住左键旋转预览，滚轮缩放。";
        if(!PresetBar.Contains(pointer))return null;
        for(int i=0;i<CloudMethods.Names.Length;i++)
        {
            if(!PresetButton(i).Contains(pointer))continue;
            string detail=CloudMethods.Mode(i) switch{
                5=>"只计算太阳直射的一次散射",
                2=>"用四项逐渐减弱的散射近似云内补光",
                3=>"按角度和厚度调节 Beer-Powder 粉末增益",
                4=>"用三维光场补充间接光",
                _=>"按光场置信度混合间接光与高阶散射"
            };
            return CloudMethods.Code(i)+"  "+detail+"。保留塑形与原积木，只切换本云的相函数和散射。";
        }
        return null;
    }
    void DrawPresets()
    {
        Rect bar=PresetBar;
        int sourceIndex=CloudMethods.Index(graph.presetMode);
        bool changed=sourceIndex>=0 && ChangedPreset();
        Label(new Rect(bar.x+1,bar.y,46,32),changed?"基于 "+CloudMethods.Code(sourceIndex):"预设",
            12,changed?Accent[2]:Secondary,true,TextAnchor.MiddleCenter);
        for(int i=0;i<CloudMethods.Names.Length;i++)
        {
            Rect r=PresetButton(i);
            bool active=i==sourceIndex;
            if(r.Contains(pointer))Box(r,Card,2);
            Label(r,CloudMethods.Names[i],14,active?Focus:Text,active,TextAnchor.MiddleCenter);
            if(active)Box(new Rect(r.x+10,r.yMax+3,r.width-20,2),Focus);
        }
    }
    bool ViewDown()
    {
        if(help.Contains(pointer)){OpenManual();return true;}
        if(!parameters && selected!=null && reference.Contains(pointer)){OpenManual(selected.kind);return true;}
        if(PresetBar.Contains(pointer))
        {
            for(int i=0;i<CloudMethods.Names.Length;i++)
                if(PresetButton(i).Contains(pointer)){UsePreset(CloudMethods.Mode(i));break;}
            return true;
        }
        if(preview.Contains(pointer))
        {
            gesture=Gesture.View;
            initialAngles=Angles;
            return true;
        }
        if(compare.Contains(pointer)){gesture=Gesture.Compare;return true;}
        if(play.Contains(pointer)){Playing=!Playing;return true;}
        if(resetView.Contains(pointer)){ResetView();return true;}
        if(expand.Contains(pointer)){expanded=!expanded;Layout();return true;}
        if(!expanded && home.Contains(pointer)){pan=Vector2.zero;return true;}
        if(!expanded && arrange.Contains(pointer)){ArrangeNodes();return true;}
        return false;
    }
    void OrbitView()
    {
        Vector2 d=(pointer-down)*.46f;
        Angles=new Vector2(initialAngles.x-d.x,Mathf.Clamp(initialAngles.y+d.y,-84,84));
    }
    void DrawPreview()
    {
        if(Compare || previewError!=null || status!="实时预览")
        {
            var tag=new Rect(Left+12,preview.y+12,140,30);
            Box(tag,Ink,2);
            Label(tag,Compare?"应用前":status,14,previewError!=null?Error:Focus,false,TextAnchor.MiddleCenter);
        }
        float y=preview.yMax;
        Box(new Rect(Left,y,preview.width,40),Panel);
        Box(new Rect(Left,y+39,preview.width,1),Ink);
        if(!expanded)
        {
            ActionLabel(arrange,"自动排列",Text);
            ActionLabel(home,"归位",Text);
            Box(new Rect(Left+140,y+10,1,20),Line);
        }
        else Label(new Rect(Left+15,y,135,40),"拖动旋转   滚轮缩放",13,Secondary);
        Rect track=Anisotropy;
        bool active=track.Contains(pointer) || gesture==Gesture.Anisotropy;
        CodeLabel(new Rect(Left+149,y,55,40),"g "+graph.g.ToString("0.00"),13,active?Focus:Text);
        Box(new Rect(track.x,y+19,track.width,2),Ruler);
        Box(new Rect(track.center.x,y+15,1,10),Ruler);
        float pos=track.x+Mathf.InverseLerp(-.95f,.95f,graph.g)*track.width;
        Box(new Rect(pos-3,y+13,6,14),active?Focus:Text,1);
        ActionLabel(resetView,"重置视角",Text);
        ActionLabel(play,Playing?"暂停":"看翻滚",Playing?Focus:Text);
        ActionLabel(compare,"按住对比",Compare?Focus:Text);
        ActionLabel(expand,expanded?"还原":"放大",Text);
    }
}
