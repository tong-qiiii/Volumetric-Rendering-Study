using System;
using System.Collections.Generic;
using System.Text;
using static CloudStudioStyle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// The project runs with the Input System only. Draw the board in OnGUI, but
// process input once in Update, including in standalone builds without legacy IMGUI events.
public sealed partial class CloudBlockBoard : IDisposable
{
    enum Gesture { None, Template, Move, Pan, Cable, SelectText, Anisotropy, View, Compare, Slider }
    const int MaxBlocks=48,MaxCode=4096;
    const float Left=192,Right=368,Top=124,Header=56,Bottom=36,NodeWidth=176;
    static readonly Vector2 OutputPosition=new(516,88);
    static readonly string[] Kinds={"云体塑形","相函数","散射"};
    static readonly string[] Variables={
        "mask  包络    noise  噪声    h  相对高度\nx, y, z   箱内局部坐标，各轴 −1 到 1",
        "mu   夹角余弦      g   各向异性滑块\norder   当前散射项，取 0、1、2、3",
        "phase  相函数    tau  光学厚度    mu  夹角余弦\nfill  间接光    order  项号    confidence  置信度"
    };
    static readonly Color[] Accent={Hex("95BBAF"),Hex("B0ABCE"),Hex("DDB583")};
    static readonly Color Text=Paper,Secondary=Dim,Border=Line,Sky=Paper,
        Grid=Hex("1E1F20"),GridBold=Hex("292A2B");
    Rect Anisotropy=>new(Left+205,preview.yMax+5,133,30);
    static readonly Rect Standard=new(12,66,77,36),Shared=new(92,66,89,36);
    Texture2D mark,formSamples;
    public Texture2D Mark=>mark?mark:(mark=Contours());

    CloudGraph graph;
    CloudBlock[] templates;
    readonly List<(int owner,CloudBlock block)> library=new();
    bool fromCloud;
    int firstBlock,paletteKind;
    CloudBlock selected,source;
    Func<CloudGraph,string> apply;
    string cloudName,message;
    bool warning,editing;
    Gesture gesture;
    Vector2 pan,pointer,offset,down;
    Keyboard keyboard;
    readonly StringBuilder typed=new();
    readonly CodeEditor code=new();
    Font font,mono;
    GUIStyle label,formula,sourceFont;
    float scale,width,height;
    Rect canvas,editor,copy,remove,applyButton,cancelButton;
    public bool IsOpen {get;private set;}

    public void Open(CloudGraph original,string name,Func<CloudGraph,string> commit,
        IReadOnlyList<CloudSculpture.Stroke> clouds=null,int target=-1)
    {
        graph=CloudGraph.Clone(original??CloudGraph.Default());
        cloudName=name;
        templates=CloudGraph.Templates();
        fromCloud=false;
        firstBlock=paletteKind=0;
        string currentShape=ConnectedBlock(0)?.title;
        climatePage=Array.Exists(climateBlocks,b=>b.title==currentShape);
        var shapeCode=ConnectedBlock(0)?.code;
        simpleLibrary=Array.Exists(ShapeLibrary(true),b=>b.code==shapeCode) &&
            !Array.Exists(ShapeLibrary(false),b=>b.code==shapeCode);
        library.Clear();
        if(clouds!=null)
            for(int i=0;i<clouds.Count;i++)
                if(i!=target && clouds[i].custom)
                    foreach(var b in clouds[i].graph.blocks)
                        library.Add((i+1,b));
        apply=commit;
        gesture=Gesture.None;
        pan=Vector2.zero;
        message=null;
        warning=false;
        typed.Clear();
        IsOpen=true;
        StartView();
        Listen(Keyboard.current);
        Layout();
        var output=graph.OutputBlock;
        Select(Find(output?.shape??0)??output??(graph.blocks.Count>0?graph.blocks[0]:null));
        // Migrate the tall three-block layout used by the previous editor.
        if(graph.blocks.Count==3 && output?.position==new Vector2(272,180) &&
           Find(output.shape)?.position==new Vector2(32,90) && Find(output.phase)?.position==new Vector2(32,300))
            ArrangeNodes();
        if(selected!=null && !canvas.Contains(canvas.position+selected.position+new Vector2(80,50)))
            pan=canvas.size*.5f-selected.position-new Vector2(80,50);
    }
    void Listen(Keyboard device)
    {
        if(keyboard==device)return;
        if(keyboard!=null)keyboard.onTextInput-=OnType;
        keyboard=device;
        if(device!=null)device.onTextInput+=OnType;
    }
    void OnType(char c)
    {
        if((editing || renaming || configuring!=null) && !char.IsControl(c) && typed.Length<MaxCode)typed.Append(c);
    }
    void Close()
    {
        ClearParameters();
        Listen(null);
        IsOpen=false;
        renaming=false;
        graph=null;
        apply=null;
        selected=source=null;
        library.Clear();
        gesture=Gesture.None;
        editing=false;
        typed.Clear();
    }
    public void Dispose()
    {
        Close();
        if(mark)UnityEngine.Object.Destroy(mark);
        if(font)UnityEngine.Object.Destroy(font);
        if(mono)UnityEngine.Object.Destroy(mono);
        label=formula=sourceFont=null;
    }
    void Layout()
    {
        scale=Mathf.Max(.01f,Mathf.Min(Screen.width/1280f,Screen.height/720f));
        width=Screen.width/scale;
        height=Screen.height/scale;
        float x=width-Right;
        copy=new Rect(x+216,68,72,33);
        remove=new Rect(x+295,68,57,33);
        editor=new Rect(x+8,172,Right-16,height-416);
        LayoutView();
        cancelButton=new Rect(width-245,11,93,34);
        applyButton=new Rect(width-144,11,126,34);
    }
    CloudBlock Find(int id)=>id>0?graph.blocks.Find(b=>b.id==id):null;
    void Notice(string text,bool error=false){message=text;warning=error;}
    void Select(CloudBlock b)
    {
        editing=false;
        renaming=false;
        typed.Clear();
        if(b!=selected)
        {
            code.Reset();
            SelectParameters(b);
        }
        selected=b;
    }
    void Commit()
    {
        FinishSlider();
        FinishName();
        try
        {
            string error=apply(graph);
            if(string.IsNullOrEmpty(error))Close();
            else Notice(error,true);
        }
        catch(Exception ex) when(ex is FormatException || ex is ArithmeticException)
        {
            Notice(ex.Message,true);
        }
    }
    static Rect Node(CloudBlock b)=>new(b.position.x,b.position.y,NodeWidth,b.kind==2?136:108);
    static Rect Result=>new(OutputPosition.x,OutputPosition.y,170,98);
    static Vector2 Out(CloudBlock b)=>b.position+new Vector2(NodeWidth,b.kind==2?84:75);
    static Vector2 In(CloudBlock b,int kind)=>b==null?OutputPosition+new Vector2(0,62):
        b.position+new Vector2(0,kind==0?68:104);
    static int Read(CloudBlock b,int kind)=>kind==0?b.shape:b.phase;
    void Assign(CloudBlock destination,int kind,int id)
    {
        if(kind==2)graph.output=id;
        else if(kind==0)destination.shape=id;
        else destination.phase=id;
        Notice(id==0?"连接已断开，可从积木右侧重新连线":"已连接 "+Kinds[kind]+" 积木");
    }
    void Delete()
    {
        if(selected==null)return;
        int id=selected.id;
        foreach(var b in graph.blocks)
        {
            if(b.shape==id)b.shape=0;
            if(b.phase==id)b.phase=0;
        }
        if(graph.output==id)graph.output=0;
        graph.blocks.Remove(selected);
        Select(Find(graph.output)??(graph.blocks.Count>0?graph.blocks[^1]:null));
        Notice("积木及其连线已移除");
    }
    // Preserve the active chain when arranging. Place alternatives below it.
    void ArrangeNodes()
    {
        pan=Vector2.zero;
        var main=Find(graph.output);
        var shape=Find(main?.shape??0);
        var phase=Find(main?.phase??0);
        int spare=0;
        foreach(var b in graph.blocks)
        {
            if(b==main)b.position=new Vector2(272,66);
            else if(b==shape)b.position=new Vector2(32,16);
            else if(b==phase)b.position=new Vector2(32,152);
            else
            {
                b.position=new Vector2(32+220*(spare%3),(main==null?22:280)+162*(spare/3));
                spare++;
            }
        }
        Notice(spare>0?"备选积木已排在下方，滚轮可查看":"积木已排列");
    }
    Vector2 FreePosition(int kind)
    {
        // Search in view coordinates so insertion also works after panning.
        for(float y=14;y+146<canvas.height;y+=36)
            for(float x=24;x+NodeWidth+10<canvas.width;x+=54)
            {
                Rect space=new(x-10-pan.x,y-10-pan.y,NodeWidth+20,kind==2?156:128);
                if(space.Overlaps(Result) || graph.blocks.Exists(b=>space.Overlaps(Node(b))))continue;
                return new Vector2(x,y)-pan;
            }
        // Do not cover a connected socket with a newly inserted node.
        var result=new Vector2(32,280);
        while(graph.blocks.Exists(b=>Node(b).Overlaps(new Rect(result,new Vector2(196,150)))))
            result.y+=158;
        pan=new Vector2(0,canvas.height-156-result.y);
        return result;
    }
    int FreeBlockId()
    {
        int id=1;
        while(Find(id)!=null)id++;
        return id;
    }
    void Add(CloudBlock prototype,Vector2? at=null)
    {
        if(expanded){expanded=false;Layout();}
        if(graph.blocks.Count>=MaxBlocks){Notice("画布最多放置 48 个积木，请先删除不用的积木",true);return;}
        // Only a duplicate in this graph can reuse references to input IDs.
        bool duplicate=graph.blocks.Contains(prototype);
        var b=new CloudBlock{id=FreeBlockId(),kind=prototype.kind,title=prototype.title,code=prototype.code,
            position=at??FreePosition(prototype.kind),shape=duplicate?prototype.shape:0,
            phase=duplicate?prototype.phase:0};
        graph.blocks.Add(b);
        Select(b);
        Notice("已添加 "+b.title+"，拖动右侧端口连接到同色输入");
    }
    static bool Near(Vector2 a,Vector2 b)=>(a-b).sqrMagnitude<=15*15;
    Rect rename=>new(width-Right+151,68,58,33);
    bool renaming;
    string newName;
    void FinishName()
    {
        if(!renaming)return;
        renaming=false;
        if(selected!=null && !string.IsNullOrWhiteSpace(newName))
            selected.title=newName.Trim();
        typed.Clear();
        Notice("可继续改写积木代码。");
    }
    void EditName(Keyboard k)
    {
        if(k.escapeKey.wasPressedThisFrame){newName="";FinishName();return;}
        if(k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
        {FinishName();return;}
        if(k.backspaceKey.wasPressedThisFrame && newName.Length>0)
            newName=newName.Substring(0,newName.Length-1);
        bool ctrl=k.ctrlKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed;
        if(ctrl && k.aKey.wasPressedThisFrame)newName="";
        string input=ctrl?(k.vKey.wasPressedThisFrame?GUIUtility.systemCopyBuffer:""):typed.ToString();
        foreach(char c in input??"")
        {
            if(newName.Length>=12)break;
            if(!char.IsControl(c) && !char.IsSurrogate(c))newName+=c;
        }
        typed.Clear();
    }
    void NewCustom(int kind)
    {
        InsertActive(new CloudBlock{kind=kind,title=new[]{"自写塑形","自写相函数","自写散射"}[kind],
            code=DIYExample(kind)});
    }
    Vector2 SparePosition()
    {
        for(int i=0;;i++)
        {
            var point=new Vector2(32+220*(i%3),280+162*(i/3));
            Rect space=new(point,new Vector2(196,150));
            if(!graph.blocks.Exists(b=>Node(b).Overlaps(space)))return point;
        }
    }
    // Clicking a template auditions it immediately. Dragging one onto the
    // canvas still creates a disconnected alternative for manual wiring.
    void InsertActive(CloudBlock fresh)
    {
        if(graph.blocks.Count>=MaxBlocks){Notice("已达到 48 块上限，请先删除不用的积木",true);return;}
        int kind=fresh.kind;
        var output=graph.OutputBlock;
        var old=kind==2?output:output==null?null:Find(Read(output,kind));
        Add(fresh,old?.position);
        if(kind==2 && old!=null){selected.shape=old.shape;selected.phase=old.phase;}
        if(kind==2 || output!=null)
        {
            Assign(kind==2?null:output,kind,selected.id);
            if(old!=null)
            {
                old.position=SparePosition();
                pan=canvas.size*.5f-selected.position-new Vector2(88,60);
                if(selected.position.x>=0 && selected.position.x+176<canvas.width &&
                    selected.position.y>=0 && selected.position.y+136<=canvas.height)pan=Vector2.zero;
            }
            Notice("已接入「"+selected.title+"」，可在右侧改名和写代码。"+(old==null?"":"原积木保留在画布下方。"));
        }
    }
    // Draw and hit-test the same sockets, including the fixed output sink.
    bool Socket(Vector2 local,int kind,out CloudBlock destination)
    {
        destination=null;
        if(kind==2)return Near(local,In(null,2));
        for(int i=graph.blocks.Count-1;i>=0;i--)
        {
            var b=graph.blocks[i];
            if(b.kind==2 && Near(local,In(b,kind))){destination=b;return true;}
        }
        return false;
    }
    void BeginCanvas(Vector2 local)
    {
        for(int kind=0;kind<3;kind++)
            if(Socket(local,kind,out var dest))
            {
                int value=kind==2?graph.output:Read(dest,kind);
                if(value>0)Assign(dest,kind,0);
                else Notice("从同色积木右侧的端口拖到这里");
                return;
            }
        for(int i=graph.blocks.Count-1;i>=0;i--)
        {
            var b=graph.blocks[i];
            bool wire=Near(local,Out(b));
            if(!wire && !Node(b).Contains(local))continue;
            Select(b);
            source=b;
            graph.blocks.RemoveAt(i);
            graph.blocks.Add(b);
            gesture=wire?Gesture.Cable:Gesture.Move;
            offset=local-b.position;
            return;
        }
        if(Result.Contains(local))
        {
            if(Find(graph.output) is CloudBlock b)Select(b);
            else Notice("拖动散射积木的右侧端口接入云体输出");
            return;
        }
        gesture=Gesture.Pan;
        offset=pointer-pan;
    }
    void Drag(Vector2 local,bool release)
    {
        switch(gesture)
        {
            case Gesture.Slider:
                DragParameter(release);
                break;
            case Gesture.View:
                OrbitView();
                break;
            case Gesture.Move:
                source.position=local-offset;
                break;
            case Gesture.Pan:
                pan=pointer-offset;
                break;
            case Gesture.Anisotropy:
                graph.g=Mathf.Round(Mathf.Lerp(-.95f,.95f,(pointer.x-Anisotropy.x)/Anisotropy.width)*100)*.01f;
                break;
            case Gesture.Template:
                if(release)
                {
                    if(canvas.Contains(pointer))Add(source,local-new Vector2(NodeWidth/2,48));
                    else if((down-pointer).sqrMagnitude<80)
                    {
                        if(!fromCloud && ConnectedBlock(source.kind) is CloudBlock active && active.code==source.code)
                        {
                            Select(active);
                            Notice("已选中正在使用的「"+active.title+"」。拖到画布可另建副本。");
                        }
                        else if(!fromCloud && source.kind==0)UseShape(source);
                        else InsertActive(source);
                    }
                }
                break;
            case Gesture.Cable:
                if(release)
                {
                    if(canvas.Contains(pointer) && Socket(local,source.kind,out var target))
                        Assign(target,source.kind,source.id);
                    else Notice("连接未生效，请拖到左侧的同色端口",true);
                }
                break;
            case Gesture.SelectText:
                code.Click(selected.code,pointer-editor.position,true);
                break;
        }
        if(release){gesture=Gesture.None;source=null;}
    }
    void Down(Vector2 local,bool shift)
    {
        bool confirm=renaming && rename.Contains(pointer);
        FinishName();
        if(confirm)return;
        down=pointer;
        editing=false;
        if(cancelButton.Contains(pointer)){Close();return;}
        if(applyButton.Contains(pointer)){Commit();return;}
        if(selected!=null && ParameterDown())return;
        if(ViewDown())return;
        if(Anisotropy.Contains(pointer)){gesture=Gesture.Anisotropy;return;}
        if(Standard.Contains(pointer) || Shared.Contains(pointer))
        {
            fromCloud=Shared.Contains(pointer);
            firstBlock=0;
            Notice(fromCloud?"点击其他云团的积木可直接试用，修改副本不会影响来源。":"点击积木直接接入预览，拖到画布可手动连线。");
            return;
        }
        if(canvas.Contains(pointer)){BeginCanvas(local);return;}
        if(pointer.x<Left)
        {
            Palette(true);
            return;
        }
        if(selected==null)return;
        if(rename.Contains(pointer))
        {
            renaming=true;
            newName="";
            typed.Clear();
            Notice("输入新名称，按 Enter 确认。也可以用 Ctrl + V 粘贴，Esc 取消改名。");
            return;
        }
        if(copy.Contains(pointer)){Add(selected);return;}
        if(remove.Contains(pointer)){Delete();return;}
        if(!parameters && editor.Contains(pointer))
        {
            editing=true;
            gesture=Gesture.SelectText;
            code.Click(selected.code,pointer-editor.position,shift);
        }
    }
    public void Tick()
    {
        if(!Visible)return;
        Layout();
        if(IsOpen)Listen(Keyboard.current);
        var m=Mouse.current;
        var k=Keyboard.current;
        if(!Application.isFocused && !Application.isBatchMode)
        {
            FinishSlider();
            gesture=Gesture.None;
            typed.Clear();
            return;
        }
        if(m!=null)
        {
            var v=m.position.ReadValue();
            pointer=new Vector2(v.x,Screen.height-v.y)/scale;
        }
        if(manualOpen){ManualInput(m,k);return;}
        if(configuring!=null){ConfigurationInput(m,k);return;}
        if(k!=null && k.f1Key.wasPressedThisFrame){FinishSlider();FinishName();OpenManual();return;}
        if(renaming && k!=null && (m==null || !m.leftButton.wasPressedThisFrame))
        {EditName(k);return;}
        if(k!=null && k.escapeKey.wasPressedThisFrame){Close();return;}
        bool ctrl=k!=null && (k.ctrlKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed);
        bool shift=k!=null && k.shiftKey.isPressed;
        if(m!=null)
        {
            Vector2 local=pointer-canvas.position-pan;
            if(gesture==Gesture.None && m.leftButton.wasPressedThisFrame)Down(local,shift);
            if(!IsOpen || manualOpen || renaming || configuring!=null)return;
            if(gesture!=Gesture.None)Drag(local,!m.leftButton.isPressed);
            float scroll=m.scroll.ReadValue().y;
            if(scroll!=0)
            {
                if(preview.Contains(pointer))Zoom=Mathf.Clamp(Zoom*(scroll>0?1.13f:1/1.13f),.4f,4);
                else if(parameters && pointer.x>width-Right && gesture==Gesture.None)ScrollParameters(scroll>0?-1:1);
                else if(!parameters && editor.Contains(pointer))code.Scroll(scroll>0?-3:3);
                else if(pointer.x<Left && fromCloud)
                    firstBlock=Mathf.Clamp(firstBlock+(scroll>0?-2:2),0,Math.Max(0,library.Count-VisibleBlocks));
                else if(canvas.Contains(pointer))pan+=(shift?Vector2.right:Vector2.up)*(scroll>0?58:-58);
            }
        }
        if(k!=null)
        {
            if(ctrl && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame))
            {Commit();return;}
            if(editing && selected!=null)
            {
                if(code.Edit(k,ctrl,shift,typed,ref selected.code))Notice("代码超过 4096 字符，未插入",true);
            }
            else if(selected!=null && gesture==Gesture.None)
            {
                if(ctrl && (k.zKey.wasPressedThisFrame || k.yKey.wasPressedThisFrame))
                    code.Edit(k,true,shift,typed,ref selected.code);
                else if(ctrl && k.dKey.wasPressedThisFrame)Add(selected);
                else if(k.deleteKey.wasPressedThisFrame)Delete();
            }
        }
        typed.Clear();
    }

    void InitStyles()
    {
        if(label!=null)return;
        formSamples=Resources.Load<Texture2D>("CloudFormSamples");
        font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","PingFang SC","Noto Sans CJK SC","Arial"},18);
        mono=Font.CreateDynamicFontFromOSFont(new[]{"Consolas","Menlo","DejaVu Sans Mono","Microsoft YaHei UI"},16);
        label=new GUIStyle{font=font,clipping=TextClipping.Clip};
        formula=new GUIStyle{font=mono,fontSize=14,alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip};
        formula.normal.textColor=Text;
        sourceFont=new GUIStyle(formula){fontSize=13};
    }
    static void Box(Rect area,Color tint,float radius=0)
    {
        GUI.DrawTexture(area,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,tint,0,radius);
    }
    static Rect Inset(Rect r,float size)=>new(r.x+size,r.y+size,r.width-2*size,r.height-2*size);
    void Label(Rect r,string value,int size,Color tint,bool bold=false,TextAnchor anchor=TextAnchor.MiddleLeft)
    {
        label.fontSize=size;
        label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        label.normal.textColor=tint;
        label.alignment=anchor;
        GUI.Label(r,value,label);
    }
    void Button(Rect r,string title,Color ink,bool primary=false)
    {
        bool hover=r.Contains(pointer);
        if(primary)Box(r,hover?Color.Lerp(Focus,Color.white,.13f):Focus,2);
        else
        {
            Box(r,hover?Ruler:Line,2);
            Box(Inset(r,1),hover?Color.Lerp(Tile,Text,.07f):Tile,1);
        }
        Label(r,title,14,primary?Ink:ink,primary,TextAnchor.MiddleCenter);
    }
    void ActionLabel(Rect r,string title,Color tint)
    {
        bool over=r.Contains(pointer);
        if(over)Box(r,Tile,2);
        Label(r,title,14,over?Paper:tint,false,TextAnchor.MiddleCenter);
    }
    void TabLabel(Rect r,string title,bool active)
    {
        if(r.Contains(pointer))Box(r,Tile,1);
        Label(r,title,15,active?Text:Secondary,active,TextAnchor.MiddleCenter);
        if(active)Box(new Rect(r.x+5,r.yMax-2,r.width-10,2),Focus);
    }
    void CodeLabel(Rect r,string title,int size,Color tint,TextAnchor align=TextAnchor.MiddleLeft)
    {
        var was=label.font;
        label.font=mono;
        Label(r,title,size,tint,false,align);
        label.font=was;
    }
    // Rotate in screen coordinates. IMGUI's nested group offset otherwise
    // rotates together with every segment and breaks the curve on HiDPI.
    void Segment(Vector2 a,Vector2 b,Color tint,float thickness)
    {
        Vector2 d=b-a;
        float first=0,last=1;
        for(int axis=0;axis<2;axis++)
        {
            float lo=canvas.min[axis]+1-a[axis],hi=canvas.max[axis]-1-a[axis];
            if(Mathf.Abs(d[axis])<.00001f){if(lo>0 || hi<0)return;continue;}
            float t=lo/d[axis],u=hi/d[axis];
            first=Mathf.Max(first,Mathf.Min(t,u));
            last=Mathf.Min(last,Mathf.Max(t,u));
        }
        if(last<=first)return;
        a+=d*first;
        var matrix=GUI.matrix;
        GUI.matrix=matrix*Matrix4x4.TRS(a,Quaternion.Euler(0,0,Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg),Vector3.one);
        Box(new Rect(-.35f,-thickness*.5f,d.magnitude*(last-first)+.7f,thickness),tint);
        GUI.matrix=matrix;
    }
    void Cable(Vector2 from,Vector2 to,Color tint,float thickness)
    {
        float dx=Mathf.Clamp(Mathf.Abs(to.x-from.x)*.46f,36,155);
        Vector2 previous=from;
        for(int i=1;i<=24;i++)
        {
            float t=i/24f,q=1-t;
            Vector2 p=Vector2.Lerp(from,to,t*t*(3-2*t))+Vector2.right*(3*t*q*(q-t)*dx);
            Segment(previous,p,tint,thickness);
            previous=p;
        }
    }
    void SocketIcon(Vector2 point,int kind,bool linked,bool input)
    {
        var tint=Accent[kind];
        bool active=gesture==Gesture.Cable && input && kind==source.kind || Near(pointer-canvas.position,point);
        float r=active?8:5.5f;
        Box(new Rect(point.x-r-2,point.y-r-2,2*r+4,2*r+4),Ink,r+2);
        Box(new Rect(point.x-r,point.y-r,2*r,2*r),tint,r);
        if(!linked || active)Box(new Rect(point.x-r+3,point.y-r+3,2*r-6,2*r-6),Ink,r-3);
    }
    int VisibleBlocks=>Math.Max(1,(int)((height-Bottom-Top-28)/55));
    void Palette(bool hitTest)
    {
        float y=Top;
        if(!fromCloud){TemplatePalette(hitTest);return;}
        if(!hitTest && library.Count==0)
            Label(new Rect(18,y+10,Left-30,96),"其他云团应用蓝图后，\n这里会列出它们的积木。",13,Secondary);
        for(int i=firstBlock;i<Math.Min(library.Count,firstBlock+VisibleBlocks);i++,y+=55)
        {
            var (owner,b)=library[i];
            Rect tile=new(13,y,Left-26,49);
            if(hitTest)
            {
                if(!tile.Contains(pointer))continue;
                source=b;
                gesture=Gesture.Template;
                return;
            }
            if(tile.Contains(pointer))Box(tile,Tile,2);
            Box(new Rect(13,y+5,3,39),Accent[b.kind],2);
            Label(new Rect(24,y+2,144,20),$"云团 {owner:00}   ·   {Kinds[b.kind]}",12,Accent[b.kind]);
            Label(new Rect(24,y+21,144,25),b.title+"  #"+b.id,14,Text);
        }
        if(!hitTest && library.Count>VisibleBlocks)
            Label(new Rect(17,canvas.yMax-28,Left-24,25),$"滚轮翻阅   {firstBlock+1} / {library.Count}",13,Secondary);
    }
    void CardView(CloudBlock b,Vector2 origin)
    {
        Rect node=Node(b);
        node.position+=origin;
        if(!new Rect(Vector2.zero,canvas.size).Overlaps(Inset(node,-12)))return;
        float x=node.x,y=node.y;
        var color=Accent[b.kind];
        bool on=b==selected;
        Box(new Rect(x+2,y+4,node.width,node.height),new Color(0,0,0,.27f),3);
        Box(node,on?Focus:node.Contains(pointer-canvas.position)?Secondary:Line,3);
        Box(Inset(node,on?2:1),Panel,2);
        Box(new Rect(x+2,y+2,node.width-4,33),Card);
        Box(new Rect(x+2,y+35,node.width-4,1),Ink);
        Box(new Rect(x+12,y+15,7,7),color,1);
        Label(new Rect(x+26,y+1,node.width-57,34),b.title,b.title.Length>9?12:14,Text,true);
        CodeLabel(new Rect(x+node.width-35,y+1,24,34),b.id.ToString("00"),13,Secondary,TextAnchor.MiddleRight);
        if(b.kind==2)
        {
            for(int k=0;k<2;k++)
            {
                var p=origin+In(b,k);
                SocketIcon(p,k,Read(b,k)>0,true);
                Label(new Rect(p.x+14,p.y-14,80,28),k==0?"密度":"相函数",14,Text);
            }
            Label(new Rect(x+88,y+68,74,32),"光照",14,Text,false,TextAnchor.MiddleRight);
        }
        else
        {
            Label(new Rect(x+13,y+40,126,24),Kinds[b.kind],13,Secondary);
            CodeLabel(new Rect(x+13,y+67,108,24),b.kind==0?"x y z   h":"mu   g",13,Dim);
            Label(new Rect(x+107,y+61,55,28),b.kind==0?"密度":"权重",14,Text,false,TextAnchor.MiddleRight);
        }
        SocketIcon(origin+Out(b),b.kind,true,false);
    }
    void DrawGrid()
    {
        Box(new Rect(Vector2.zero,canvas.size),Grid);
        for(float x=pan.x%96;x<canvas.width;x+=96)Box(new Rect(x,0,1,canvas.height),GridBold);
        for(float y=pan.y%96;y<canvas.height;y+=96)Box(new Rect(0,y,canvas.width,1),GridBold);
        for(float x=pan.x%96;x<canvas.width;x+=96)
            for(float y=pan.y%96;y<canvas.height;y+=96)
            {
                Box(new Rect(x-3,y,7,1),Line);
                Box(new Rect(x,y-3,1,7),Line);
            }
    }
    void DrawConnections()
    {
        Vector2 origin=canvas.position+pan;
        foreach(var b in graph.blocks)
        {
            if(b.kind!=2)continue;
            bool active=b.id==graph.output;
            // Preserved alternatives may share the selected shape. Their cables
            // should not cross the visible graph while they are off screen.
            var node=Node(b);
            node.position+=origin;
            if(!active && !canvas.Overlaps(node))continue;
            for(int k=0;k<2;k++)
            {
                var start=Find(Read(b,k));
                if(start!=null)Cable(origin+Out(start),origin+In(b,k),
                    active?Accent[k]:Color.Lerp(Ink,Accent[k],.4f),active?2:1.3f);
            }
        }
        var final=Find(graph.output);
        if(final!=null)Cable(origin+Out(final),origin+In(null,2),Accent[2],2f);
    }
    void DrawNodes()
    {
        Vector2 origin=pan;
        var final=Find(graph.output);
        Rect sink=Result;
        sink.position+=origin;
        Box(sink,final==null?Border:Ruler,3);
        Box(Inset(sink,1),Panel,2);
        Box(new Rect(sink.x+1,sink.y+1,sink.width-2,34),Card);
        Label(new Rect(sink.x+15,sink.y+1,138,34),"云体输出",14,Paper,true);
        Label(new Rect(sink.x+15,sink.y+46,138,32),final==null?"连接散射积木":"光照",14,Text);
        if(final!=null)CodeLabel(new Rect(sink.x+86,sink.y+46,70,32),"IN  "+final.id.ToString("00"),13,Secondary,TextAnchor.MiddleRight);
        SocketIcon(origin+In(null,2),2,final!=null,true);
        foreach(var b in graph.blocks)CardView(b,origin);
    }
    void Inspector()
    {
        float x=canvas.xMax;
        Box(new Rect(x,Header,Right,height-Header),Panel);
        Box(new Rect(x,Header,1,height-Header),Ink);
        Box(new Rect(x+16,104,Right-32,1),Line);
        if(selected==null)
        {
            Label(new Rect(x+18,78,180,42),"积木参数",17,Text,true);
            Label(new Rect(x+18,135,Right-36,48),"从左侧添加积木后，在这里编辑公式。",14,Secondary);
            return;
        }
        ActionLabel(copy,"复制块",Secondary);
        ActionLabel(remove,"删除",remove.Contains(pointer)?Error:Secondary);
        ActionLabel(rename,renaming?"确认":"改名",Secondary);
        TabLabel(ParameterTab,"参数",parameters);
        TabLabel(CodeTab,"代码",!parameters);
        Color tint=Focus;
        string title=renaming?newName+"|":selected.title;
        Label(new Rect(x+18,118,215,42),title,title.Length>10?16:21,Text,true);
        Label(new Rect(width-135,120,117,38),Kinds[selected.kind]+"   "+selected.id.ToString("00"),13,Secondary,false,TextAnchor.MiddleRight);
        if(parameters){DrawParameters(tint);return;}
        Box(editor,editing?tint:Border,2);
        Box(Inset(editor,1),Ink,1);
        code.Draw(selected.code,editor,sourceFont,editing);
        float y=editor.yMax+5;
        Label(new Rect(x+17,y,206,25),"Ctrl + A / C / V / Z / Y",13,Secondary);
        Label(new Rect(width-125,y,105,25),selected.code.Length+" / "+MaxCode,13,Secondary,false,TextAnchor.MiddleRight);
        Label(new Rect(x+18,y+34,Right-36,22),"输入变量",14,Text,true);
        Label(new Rect(x+18,y+60,Right-36,47),Variables[selected.kind],14,Text);
        Button(reference,"查看变量与逐行解读",Text);
        DescribeCode(x+16,y+148,tint);
    }
    public void Draw()
    {
        if(!Visible || Event.current.type!=EventType.Repaint)return;
        InitStyles();
        Layout();
        var matrix=GUI.matrix;
        var color=GUI.color;
        try
        {
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            GUI.color=Color.white;
            if(!IsOpen){DrawManual();return;}
            if(!expanded)
            {
                GUI.BeginGroup(canvas);
                try{DrawGrid();}finally{GUI.EndGroup();}
                DrawConnections();
                GUI.BeginGroup(canvas);
                try{DrawNodes();}finally{GUI.EndGroup();}
                if(gesture==Gesture.Cable)Cable(canvas.position+pan+Out(source),pointer,Accent[source.kind],3);
            }
            DrawPreview();
            Box(new Rect(0,Header,Left,height-Header),Panel);
            Box(new Rect(Left-1,Header,1,height-Header),Ink);
            Box(new Rect(12,104,Left-24,1),Line);
            TabLabel(Standard,"积木库",!fromCloud);
            TabLabel(Shared,"其他云团",fromCloud);
            Palette(false);
            Inspector();
            Box(new Rect(0,0,width,Header),Ink);
            Box(new Rect(0,Header-1,width,1),Line);
            GUI.color=Focus;
            GUI.DrawTexture(new Rect(16,15,32,24),Mark);
            GUI.color=Color.white;
            Label(new Rect(55,0,51,Header),"云境",18,Text,true);
            Label(new Rect(102,0,85,Header),cloudName,14,Secondary);
            DrawPresets();
            ActionLabel(help,"使用手册",Secondary);
            ActionLabel(cancelButton,"取消",Text);
            Button(applyButton,"应用蓝图",Ink,true);
            float bottom=height-Bottom;
            Box(new Rect(0,bottom,width,Bottom),Ink);
            Box(new Rect(0,bottom,width,1),Line);
            Label(new Rect(17,bottom,55,Bottom),"积木",13,Secondary);
            CodeLabel(new Rect(56,bottom,122,Bottom),graph.blocks.Count+" / "+MaxBlocks,14,Text);
            label.wordWrap=true;
            string info=gesture==Gesture.Cable?"松开鼠标，连接到同色输入口":previewError??(warning?message:ParameterHint()??PresetHint())??message??
                "单击替换积木，拖到画布可手动连线。";
            Label(new Rect(Left+12,bottom,width-Left-207,Bottom),info,13,warning || previewError!=null?Error:Secondary);
            label.wordWrap=false;
            CodeLabel(new Rect(width-198,bottom,178,Bottom),"Esc   /   Ctrl + Enter",13,Dim,TextAnchor.MiddleRight);
            if(gesture==Gesture.Template)
            {
                Rect ghost=new(pointer.x-83,pointer.y-17,166,34);
                Box(ghost,Accent[source.kind],5);
                Label(ghost,source.title,14,Ink,true,TextAnchor.MiddleCenter);
            }
            if(configuring!=null)DrawConfiguration();
            if(manualOpen)DrawManual();
        }
        finally { GUI.matrix=matrix;GUI.color=color; }
    }

    // Keep offsets in the original string. Soft wrapping never inserts newlines
    // into source code, so selections and pasted formulas preserve their meaning.
    sealed class CodeEditor
    {
        const int RowHeight=21,Pad=8,Gutter=26;
        readonly List<(int start,int end,string number)> rows=new();
        readonly List<(string text,int pos)> history=new();
        int cursor,anchor,scroll,visible=10,historyIndex;
        float cell=8;
        string layoutText;
        KeyControl repeating;
        float nextRepeat;
        int From=>Math.Min(anchor,cursor);
        int To=>Math.Max(anchor,cursor);
        int Row(int index)=>Math.Max(0,rows.FindLastIndex(r=>r.start<=index));
        public void Reset()
        {
            layoutText=null;
            cursor=anchor=scroll=historyIndex=0;
            history.Clear();
            repeating=null;
        }
        void Wrap(string text)
        {
            if(layoutText==text)return;
            layoutText=text;
            rows.Clear();
            int start=0,line=1;
            string number="1";
            int columns=Math.Max(1,(int)((Right-16-Gutter-2*Pad-7)/cell));
            for(int i=0;i<text.Length;i++)
            {
                if(text[i]=='\n')
                {
                    rows.Add((start,i,number));
                    start=i+1;
                    number=(++line).ToString();
                }
                else if(i-start>=columns)
                {
                    // Prefer a nearby break after a delimiter. This keeps a
                    // short expression's closing punctuation with its value.
                    int cut=i;
                    for(int j=i;j>start+columns*2/3;j--)
                        if(text[j-1] is ' ' or ',' or '('){cut=j;break;}
                    rows.Add((start,cut,number));
                    start=cut;
                    number=null;
                }
            }
            rows.Add((start,text.Length,number));
            Scroll(0);
        }
        public void Scroll(int delta)=>scroll=Mathf.Clamp(scroll+delta,0,Math.Max(0,rows.Count-visible));
        int At(int row,int col)
        {
            if(row<0)return 0;
            if(row>=rows.Count)return layoutText.Length;
            var span=rows[row];
            return Mathf.Clamp(span.start+col,span.start,span.end);
        }
        void Move(int index,bool extend)
        {
            cursor=Mathf.Clamp(index,0,layoutText.Length);
            if(!extend)anchor=cursor;
            scroll=Mathf.Clamp(scroll,Row(cursor)-visible+1,Row(cursor));
        }
        public void Click(string text,Vector2 point,bool extend)
        {
            Wrap(text);
            int row=scroll+Mathf.FloorToInt((point.y-Pad)/RowHeight);
            Move(At(row,Mathf.RoundToInt((point.x-Pad-Gutter)/cell)),extend);
        }
        bool Press(KeyControl key)
        {
            if(key.wasPressedThisFrame)
            {
                repeating=key;
                nextRepeat=Time.unscaledTime+.38f;
                return true;
            }
            if(repeating!=key || !key.isPressed || Time.unscaledTime<nextRepeat)return false;
            nextRepeat=Time.unscaledTime+.045f;
            return true;
        }
        // A drag can produce many transient sources but only one undo entry.
        public void Record(string before,string after,int position)
        {
            if(before==after)return;
            if(history.Count==0)history.Add((before,cursor));
            history.RemoveRange(historyIndex+1,history.Count-historyIndex-1);
            Wrap(after);
            Move(position,false);
            history.Add((after,cursor));
            if(history.Count>96)history.RemoveAt(0);
            historyIndex=history.Count-1;
        }
        public bool Edit(Keyboard k,bool ctrl,bool shift,StringBuilder typed,ref string text)
        {
            Wrap(text);
            int row=Row(cursor),col=cursor-rows[row].start;
            string insert=null;
            if(ctrl)
            {
                if(k.aKey.wasPressedThisFrame){anchor=0;Move(text.Length,true);}
                if(k.cKey.wasPressedThisFrame || k.xKey.wasPressedThisFrame)
                {
                    if(From!=To)GUIUtility.systemCopyBuffer=text.Substring(From,To-From);
                    if(k.xKey.wasPressedThisFrame && From!=To)insert="";
                }
                if(k.vKey.wasPressedThisFrame)
                    insert=(GUIUtility.systemCopyBuffer??"").Replace("\r\n","\n").Replace('\r','\n').Replace("\t","    ");
                if(history.Count!=0 && (k.zKey.wasPressedThisFrame || k.yKey.wasPressedThisFrame))
                {
                    bool redo=k.yKey.wasPressedThisFrame || shift;
                    historyIndex=Mathf.Clamp(historyIndex+(redo?1:-1),0,history.Count-1);
                    var entry=history[historyIndex];
                    text=entry.text;
                    Wrap(text);
                    Move(entry.pos,false);
                }
            }
            else if(typed.Length>0)insert=typed.ToString();
            else if(k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)insert="\n";
            else if(k.tabKey.wasPressedThisFrame)insert="    ";
            else if(Press(k.backspaceKey))
            {
                if(From==To && cursor>0)anchor--;
                insert="";
            }
            else if(Press(k.deleteKey))
            {
                if(From==To && cursor<text.Length)anchor++;
                insert="";
            }
            else if(Press(k.leftArrowKey))Move(shift || From==To?cursor-1:From,shift);
            else if(Press(k.rightArrowKey))Move(shift || From==To?cursor+1:To,shift);
            else if(Press(k.upArrowKey))Move(At(row-1,col),shift);
            else if(Press(k.downArrowKey))Move(At(row+1,col),shift);
            if(k.homeKey.wasPressedThisFrame)Move(ctrl?0:rows[row].start,shift);
            if(k.endKey.wasPressedThisFrame)Move(ctrl?text.Length:rows[row].end,shift);
            if(insert==null || insert.Length==0 && From==To)return false;
            if(text.Length-(To-From)+insert.Length>MaxCode)return true;
            string before=text;
            int end=From+insert.Length;
            text=text.Remove(From,To-From).Insert(From,insert);
            Record(before,text,end);
            return false;
        }
        public string Token(Vector2 p)
        {
            int line=scroll+Mathf.FloorToInt((p.y-Pad)/RowHeight);
            if(line<0 || line>=rows.Count || line>=scroll+visible)return null;
            var (a,b,_)=rows[line];
            int pos=a+Mathf.FloorToInt((p.x-Pad-Gutter)/cell);
            bool Part(char c)=>char.IsLetterOrDigit(c) || c=='_';
            if(pos<a || pos>=b || !Part(layoutText[pos]))return null;
            int lo=pos,hi=pos+1;
            while(lo>0 && Part(layoutText[lo-1]))lo--;
            while(hi<layoutText.Length && Part(layoutText[hi]))hi++;
            return layoutText.Substring(lo,hi-lo);
        }
        public void Draw(string text,Rect area,GUIStyle style,bool active)
        {
            visible=Math.Max(1,(int)(area.height-2*Pad)/RowHeight);
            float advance=style.CalcSize(new GUIContent("00000000000000000000")).x/20;
            if(advance>2 && !Mathf.Approximately(advance,cell)){cell=advance;layoutText=null;}
            Wrap(text);
            Scroll(0);
            int current=Row(cursor);
            Box(new Rect(area.x+Gutter,area.y+1,1,area.height-2),Card);
            for(int i=scroll;i<Math.Min(rows.Count,scroll+visible);i++)
            {
                var (a,b,number)=rows[i];
                float x=area.x+Gutter+Pad,y=area.y+Pad+(i-scroll)*RowHeight;
                if(active && current==i)Box(new Rect(area.x+1,y,area.width-2,RowHeight),Panel);
                if(number!=null)
                {
                    style.normal.textColor=active && current==i?Focus:Ruler;
                    style.alignment=TextAnchor.MiddleRight;
                    GUI.Label(new Rect(area.x,y,Gutter-5,RowHeight),number,style);
                    style.alignment=TextAnchor.MiddleLeft;
                    style.normal.textColor=Text;
                }
                if(active && From!=To && From<b && To>a)
                    Box(new Rect(x+Math.Max(From-a,0)*cell,y,(Math.Min(To,b)-Math.Max(From,a))*cell,RowHeight),Border);
                GUI.Label(new Rect(x,y,area.width-Gutter-Pad*2,RowHeight),text.Substring(a,b-a),style);
                if(active && current==i && Time.unscaledTime%1<.67f)
                    Box(new Rect(x+(cursor-a)*cell,y+2,1.5f,RowHeight-4),Focus);
            }
            if(rows.Count>visible)
            {
                float unit=(area.height-2*Pad)/rows.Count;
                Box(new Rect(area.xMax-7,area.y+Pad+scroll*unit,4,unit*visible),Secondary,2);
            }
        }
    }
}

