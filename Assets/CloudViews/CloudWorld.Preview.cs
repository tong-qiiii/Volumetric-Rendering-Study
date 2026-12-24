using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

// Preview uses the game camera and the production lighting path. Only the
// viewport, pose and transient atlas slot change. No duplicate cloud scene.
public sealed partial class CloudWorld
{
    bool previewing,queued;
    Rect savedRect;
    float savedFov,savedTime;
    Vector3 savedEye;
    Quaternion savedRotation;
    float beginBake;
    (int,int,int,string,string,string,float) lastRequest;
    CloudBake live;
    CancellationTokenSource bakeCancel;
    Task<(CloudBake result,string error)> worker;

    void BeginPreview()
    {
        savedRect=eye.rect;
        savedFov=eye.fieldOfView;
        savedEye=transform.position;
        savedRotation=transform.rotation;
        savedTime=time;
        previewing=true;
        live=atlas.For(Selected);
        lastRequest=board.Draft.Signature();
        queued=true;
        beginBake=0;
        board.PreviewStatus("正在预览");
    }
    void CancelBake()
    {
        if(bakeCancel!=null)
        {
            bakeCancel.Cancel();
            bakeCancel.Dispose();
            bakeCancel=null;
        }
        worker=null;
    }
    void EndPreview()
    {
        if(!previewing)return;
        CancelBake();
        atlas.Preview(-1,null);
        time=savedTime;
        live=null;
        lastRequest=default;
        previewing=false;
        if(!eye)return;
        eye.rect=savedRect;
        eye.fieldOfView=savedFov;
        transform.SetPositionAndRotation(savedEye,savedRotation);
    }
    void RefreshDraft()
    {
        var draft=board.Draft;
        var signature=draft.Signature();
        if(!lastRequest.Equals(signature))
        {
            bool slider=board.AdjustingParameter || signature.Item7!=lastRequest.Item7;
            lastRequest=signature;
            // While a slider is being dragged, finish the pending bake and sample
            // the newest slider value next. Typing invalidates previous work.
            if(!slider)CancelBake();
            if(!queued || !slider)beginBake=Time.realtimeSinceStartup+(slider?0:.15f);
            queued=true;
            board.PreviewStatus("正在更新");
        }
        if(worker!=null && worker.IsCompleted)
        {
            var result=worker.Result;
            CancelBake();
            if(result.result!=null)
            {
                live=result.result;
                if(!queued)board.PreviewStatus("实时预览");
            }
            else if(!queued)board.PreviewStatus("沿用上次效果",result.error);
        }
        if(!queued || worker!=null || Time.realtimeSinceStartup<beginBake)return;
        queued=false;
        if(!Selected.custom)
        {
            int count=0;
            foreach(var s in Drawing.Items)if(s.custom)count++;
            if(count>=CloudAtlas.Limit)
            {
                board.PreviewStatus("原始画面",$"最多同时启用 {CloudAtlas.Limit} 朵自定义云");
                return;
            }
        }
        var snapshot=CloudGraph.Clone(draft);
        var previous=live;
        bakeCancel=new CancellationTokenSource();
        var token=bakeCancel.Token;
        // The worker reads a private snapshot. Texture uploads, validation of
        // the current selection, and camera changes stay on Unity's main thread.
        worker=Task.Run<(CloudBake result,string error)>(()=>{
            try{return (snapshot.Bake(previous,token),null);}
            catch(OperationCanceledException){return (null,null);}
            catch(Exception e){return (null,e.Message);}
        });
    }
    void RefreshPreview()
    {
        if(!board.IsOpen){EndPreview();return;}
        if(!previewing || Selected==null)return;
        RefreshDraft();
        atlas.Preview(selected,board.Compare?null:live);
        var s=Selected;
        eye.rect=board.Viewport;
        eye.fieldOfView=42;
        var angles=board.Angles;
        var rot=Quaternion.Euler(angles.y,angles.x,0);
        float r=Mathf.Max(s.halfSize.x,s.halfSize.z);
        float extent=Mathf.Max(s.halfSize.y,r/Mathf.Max(.5f,eye.aspect));
        float dist=(extent*2.95f+r*.55f)/board.Zoom;
        Vector3 position=s.center-rot*Vector3.forward*dist;
        position.y=Mathf.Max(1,position.y);
        transform.SetPositionAndRotation(position,Quaternion.LookRotation(s.center-position,Vector3.up));
    }
}
