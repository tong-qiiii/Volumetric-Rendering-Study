using System;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class CloudWorld
{
    const float OrbitRadius=88;
    readonly CloudBlockBoard board=new();
    readonly CloudAtlas atlas=new();
    CloudOrbitGuide orbit;
    Vector3 sunOrigin,moveStart,grab;
    Vector2 movePixel;
    float moveDepth;
    int selected=-1;
    bool editing=true,rings=true,moving,editingBox;
    CloudSculpture.Stroke Selected=>Drawing!=null && selected>=0 && selected<Drawing.Items.Count &&
        Drawing.Items[selected].strength>0 ? Drawing.Items[selected] : null;
    void OnGUI(){if(board.Visible)board.Draw();}
    void Help()
    {
        CancelGesture();
        if(looking)Look(false);
        board.ShowHelp();
    }
    void CancelGesture()
    {
        aimBrush=false;
        stroke=null;
        moving=editingBox=false;
        drag=-1;
        if(orbit)orbit.CancelDrag();
    }
    void SwitchTool(bool edit,bool subtract)
    {
        CancelGesture();
        erase=subtract;
        editing=edit;
        valid=false;
        if(editing)SelectCloud(selected);
    }
    void SelectCloud(int index,int dir=1)
    {
        CancelGesture();
        selected=-1;
        int count=Drawing.Items.Count;
        if(count==0)return;
        for(int n=0;n<count;n++)
        {
            int i=(index+n*dir+count*2)%count;
            if(Drawing.Items[i].strength<=0)continue;
            selected=i;
            Selected.Fit();
            return;
        }
    }
    void CycleCloud(int step)
    {
        SelectCloud(selected+step,step);
        if(!Drawing.Regional || Selected==null)return;
        var delta=Selected.center-transform.position;
        delta.y=0;
        if(delta.magnitude>CloudSculpture.ClearRadius)FocusCloud();
    }
    void UndoEdit(bool redo)
    {
        CancelGesture();
        var before=Drawing.Recipe;
        if(redo)Drawing.Redo();else Drawing.Undo();
        if(before.MapScale!=Drawing.Recipe.MapScale ||
           (Drawing.Regional && before.seed!=Drawing.Recipe.seed))
        {
            Home();
            SelectCloud(Drawing.Regional?NearbyCloud():0);
            return;
        }
        SelectCloud(Mathf.Clamp(selected,0,Mathf.Max(0,Drawing.Items.Count-1)));
    }
    void DeleteSelected()
    {
        if(Selected==null)return;
        Drawing.Delete(selected);
        SelectCloud(selected);
    }
    void FocusCloud()
    {
        var s=Selected;
        if(s==null)return;
        float distance=Mathf.Max(OrbitRadius*2.55f,2.4f*Mathf.Max(s.halfSize.magnitude,40));
        if(Drawing.Regional)distance=Mathf.Min(305,distance);
        pitch=12;
        yaw=0;
        var rotation=Quaternion.Euler(pitch,yaw,0);
        var p=s.center-rotation*Vector3.forward*distance-Vector3.right*(distance*.20f);
        p.x=Mathf.Clamp(p.x,-flyLimit,flyLimit);
        p.z=Mathf.Clamp(p.z,-flyLimit,flyLimit);
        p.y=Mathf.Clamp(p.y,4,420);
        if(Physics.Raycast(new Vector3(p.x,500,p.z),Vector3.down,out var hit,600))
            p.y=Mathf.Max(p.y,hit.point.y+15);
        Vector3 dir=(s.center-p).normalized;
        yaw=Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg-10;
        pitch=-Mathf.Asin(dir.y)*Mathf.Rad2Deg;
        transform.SetPositionAndRotation(p,Quaternion.Euler(pitch,yaw,0));
    }
    // Each press/drag is a single history entry, even with many updates.
    void ChangeBox(Action<CloudSculpture.Stroke> edit)
    {
        if(Selected==null)return;
        if(!editingBox){Drawing.Edit(selected);editingBox=true;}
        edit(Selected);
        Selected.center=Drawing.Bounds.ClosestPoint(Selected.center);
        Drawing.Replay();
    }
    void EditInput(Vector2 pixel,Mouse m,Keyboard k)
    {
        bool down=m.leftButton.wasPressedThisFrame,held=m.leftButton.isPressed;
        if(moving)
        {
            if(!held){moving=editingBox=false;return;}
            if((pixel-movePixel).sqrMagnitude>9 || editingBox)
            {
                Vector3 delta=eye.ScreenToWorldPoint(new Vector3(pixel.x,pixel.y,moveDepth))-grab;
                ChangeBox(s=>s.center=moveStart+delta);
            }
            return;
        }
        if(Selected!=null && rings && (orbit.Dragging || !k.shiftKey.isPressed))
        {
            float a=stage.Azimuth,e=stage.Elevation;
            if(orbit.Handle(pixel,down,held,ref a,ref e))
            {
                stage.SetSun(a,e,stage.sun.intensity);
                return;
            }
        }
        if(!down)return;
        Ray ray=eye.ScreenPointToRay(pixel);
        float limit=Physics.Raycast(ray,out var hit,1250)?hit.distance:1250;
        float t=Drawing.Pick(ray,limit,out int id);
        if(t<=0 || id<0){Notify("点选云体，或用左右按钮切换");return;}
        SelectCloud(id);
        if(Selected==null)return;
        moving=true;
        movePixel=pixel;
        moveStart=Selected.center;
        grab=ray.GetPoint(t);
        moveDepth=eye.WorldToScreenPoint(grab).z;
    }
    void EditLastCloud()
    {
        if(Selected==null){Notify("请先画一朵云");return;}
        if(!editing)SwitchTool(true,false);
        OpenBoard();
    }
    public void OpenBoard()
    {
        if(board.Visible)return;
        if(Selected==null){Notify("请先选择一朵云");return;}
        CancelGesture();
        if(looking)Look(false);
        int target=selected;
        var s=Selected;
        var graph=s.custom?s.graph:s.StockGraph(s.presetMode);
        board.Open(graph,$"云团 {target+1:00}",g=>ApplyGraph(target,g),Drawing.Items,target);
        BeginPreview();
    }
    public string ApplyGraph(int index,CloudGraph draft)
    {
        if(Drawing.PreviewingWorld)return "请先应用或取消云场预览";
        if(index<0 || index>=Drawing.Items.Count || Drawing.Items[index].strength<=0)
            return "所选云团不存在";
        if(!Drawing.Items[index].custom)
        {
            int count=0;
            foreach(var s in Drawing.Items)if(s.custom)count++;
            if(count>=CloudAtlas.Limit)return $"最多同时启用 {CloudAtlas.Limit} 朵自定义云";
        }
        try
        {
            // Compile the complete, connected output before committing any edit.
            if(draft==null)return "蓝图为空";
            var bake=draft.Bake(previewing && selected==index?live:Drawing.Items[index].bake);
            var graph=CloudGraph.Clone(draft);
            var target=Drawing.Edit(index);
            if(CloudMethods.Index(graph.presetMode)>=0)target.presetMode=graph.presetMode;
            target.graph=graph;
            target.bake=bake;
            target.custom=true;
            Drawing.Replay();
            Notify($"云团 {index+1:00} 已应用独立蓝图");
            return null;
        }
        catch(Exception e) when(e is FormatException || e is ArithmeticException)
        {
            return e.Message;
        }
    }
    void SetDefault(int mode)
    {
        stage.SetMode(mode);
        Notify("新云默认使用 "+CloudMethods.Label(mode));
    }
    void UseDefault()
    {
        if(Selected==null)return;
        if(!Selected.custom && Selected.presetMode==stage.Mode)
        {
            if(Selected.graph?.OutputBlock!=null)
            {
                string error=ApplyGraph(selected,Selected.graph);
                if(error!=null)Notify(error);
            }
            else Notify("当前云已经使用该方案");
            return;
        }
        var s=Drawing.Edit(selected);
        s.custom=false;
        s.presetMode=stage.Mode;
        Drawing.Replay();
        Notify($"云团 {selected+1:00} 已套用默认方案，可撤销");
    }
}
