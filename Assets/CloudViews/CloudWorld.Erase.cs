using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public sealed partial class CloudWorld
{
    ComputeShader picker;
    int pickKernel;
    RenderTexture brushHit;
    RenderTexture surfaceCopy;
    Bounds beforeBounds;
    Texture2D hitPixel;
    bool aimBrush,brushPress,brushHeld,readingHit;
    Vector2 brushPixel,lastDab;
    Vector4 hoverHit;
    int hoverRevision=-1;
    AsyncGPUReadbackRequest hitRequest;
    int requestRevision;
    Vector2 requestPixel,hoverPixel;
    float eraserRadius=22,eraserWidth=1,eraserHeight=1,eraserHeading;
    Vector3 EraserSize=>new(eraserRadius*eraserWidth,Mathf.Max(5,eraserRadius*eraserHeight),eraserRadius);

    int attachedOwner;
    void BrushInput(Vector2 pixel,Mouse m,Keyboard k)
    {
        aimBrush=true;
        brushPixel=pixel;
        brushPress=m.leftButton.wasPressedThisFrame;
        brushHeld=m.leftButton.isPressed;
        float wheel=m.scroll.y.ReadValue();
        if(wheel==0 || stroke!=null)return;
        float factor=Mathf.Pow(1.09f,Mathf.Sign(wheel)*Mathf.Clamp(Mathf.Abs(wheel)/120,1,4));
        if(erase)eraserRadius=Mathf.Clamp(eraserRadius*factor,8,100);
        else if(k.shiftKey.isPressed)radius=Mathf.Clamp(radius*factor,8,100);
        else depth=Mathf.Clamp(depth*factor,12,brushReach);
    }

    void InitBrushPicker()
    {
        picker=Instantiate(Resources.Load<ComputeShader>("CloudTransport"));
        pickKernel=picker.FindKernel("BrushPick");
        brushHit=new RenderTexture(1,1,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear)
        {
            name="Cloud brush hit",enableRandomWrite=true,filterMode=FilterMode.Point,
            hideFlags=HideFlags.HideAndDontSave
        };
        brushHit.Create();
        clouds.SetTexture("_BrushHit",brushHit);
        picker.SetTexture(pickKernel,"_PickResult",brushHit);
        picker.SetTexture(pickKernel,"_NubisNoiseTex",clouds.GetTexture("_NubisNoiseTex"));
        hitPixel=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true){hideFlags=HideFlags.HideAndDontSave};
    }

    // A negative owner means a new cloud on the saved camera plane.
    Vector4 SkyPoint()
    {
        Vector3 p=eye.ScreenToWorldPoint(new Vector3(brushPixel.x,brushPixel.y,depth));
        if(!Drawing.Bounds.Contains(p) || (Drawing.Regional &&
           Vector3.ProjectOnPlane(p-transform.position,Vector3.up).sqrMagnitude>=450*450))return default;
        var ray=eye.ScreenPointToRay(brushPixel);
        if(Physics.Raycast(ray,Vector3.Distance(p,ray.origin),Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))return default;
        return new Vector4(p.x,p.y,p.z,-1);
    }
    bool TraceBrush()
    {
        var ray=eye.ScreenPointToRay(brushPixel);
        var bounds=surfaceCopy?beforeBounds:Drawing.Window;
        float end=(eye.farClipPlane-eye.nearClipPlane)/Mathf.Max(.001f,Vector3.Dot(ray.direction,transform.forward));
        if(Physics.Raycast(ray,out var hit,end,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            end=hit.distance;
        float begin=0;
        for(int i=0;i<3;i++)
        {
            float d=ray.direction[i],o=ray.origin[i];
            if(Mathf.Abs(d)<1e-7f)
            {
                if(o<bounds.min[i] || o>bounds.max[i])return false;
                continue;
            }
            float a=(bounds.min[i]-o)/d,b=(bounds.max[i]-o)/d;
            begin=Mathf.Max(begin,Mathf.Min(a,b));
            end=Mathf.Min(end,Mathf.Max(a,b));
        }
        if(end<=begin)return false;
        if(!picker)InitBrushPicker();
        atlas.BindSeed(picker,pickKernel);
        picker.SetTexture(pickKernel,"_PaintMask",surfaceCopy?surfaceCopy:Drawing.Mask);
        picker.SetVector("_PickEye",ray.origin);
        picker.SetVector("_PickDirection",ray.direction);
        picker.SetVector("_PickMin",bounds.min);
        picker.SetVector("_PickInvSize",new Vector3(1/bounds.size.x,1/bounds.size.y,1/bounds.size.z));
        picker.SetVector("_PickRange",new Vector4(begin,end,0,0));
        picker.SetVector("_PickFallback",erase || surfaceCopy ? Vector4.zero : SkyPoint());
        picker.SetFloat("_Scale",clouds.GetFloat("_Density"));
        picker.SetFloat("_RollPhase",time/120);
        picker.Dispatch(pickKernel,1,1,1);
        return true;
    }

    // The preview reads the GPU pixel directly. Its delayed CPU copy only
    // labels the distance. Never commit a stale ray from another frame.
    Vector4 ReadDab()
    {
        var old=RenderTexture.active;
        try
        {
            RenderTexture.active=brushHit;
            hitPixel.ReadPixels(new Rect(0,0,1,1),0,0,false);
            return hitPixel.GetPixel(0,0);
        }
        finally {RenderTexture.active=old;}
    }
    void RefreshBrush()
    {
        clouds.SetFloat("_EraseEnabled",0);
        clouds.SetFloat("_AddStrength",0);
        if(surfaceCopy && (stroke==null || !aimBrush || !brushHeld || brushPress))ReleaseSurface();
        if(readingHit && hitRequest.done)
        {
            readingHit=false;
            hoverHit=hitRequest.hasError?Vector4.zero:hitRequest.GetData<Vector4>()[0];
            hoverRevision=requestRevision;
            hoverPixel=requestPixel;
        }
        if(!aimBrush || editing || hidden || looking || board.Visible || Drawing.PreviewingWorld)
        {
            hoverRevision=-1;
            return;
        }
        valid=false;
        // A new sky stroke must not start snapping to itself. An attached
        // stroke tracks the surface as it was at mouse-down.
        if(brushHeld && !brushPress)
        {
            if(stroke==null)return;
            if(!erase && attachedOwner==0)
            {
                var next=SkyPoint();
                if(next.w==0){stroke=null;return;}
                cursor=next;
                Drawing.Extend(stroke,cursor);
                atlas.Bind(clouds,Drawing);
                return;
            }
            if((brushPixel-lastDab).sqrMagnitude<4)return;
        }
        if(!TraceBrush()){stroke=null;return;}
        if(brushPress || brushHeld)
        {
            var point=ReadDab();
            int owner=Mathf.RoundToInt(point.w);
            if(!erase && brushPress && owner<0)
            {
                attachedOwner=0;
                cursor=point;
                stroke=Drawing.Begin(cursor,Radii,heading,amount,stage.Mode,shapePreset);
                selected=Drawing.Items.Count-1;
                atlas.Bind(clouds,Drawing);
                return;
            }
            if(owner<1 || owner>Drawing.Items.Count || Drawing.Items[owner-1].strength<=0 ||
               (!brushPress && (stroke==null || attachedOwner!=owner)))
            {
                stroke=null;
                return;
            }
            cursor=point;
            if(brushPress)
            {
                attachedOwner=owner;
                surfaceCopy=Drawing.RememberSurface(owner,out beforeBounds);
                if(erase)stroke=Drawing.Begin(cursor,EraserSize,eraserHeading,-1,stage.Mode,eraseOwner:owner);
                else
                {
                    stroke=Drawing.BeginAddition(owner,cursor,Radii,heading,amount);
                    selected=owner-1;
                }
            }
            else
            {
                // A gap to a disconnected lobe must not sweep across the sky.
                Vector3 last=erase?stroke.points[^1]:stroke.Transform.MultiplyPoint3x4(stroke.lobes[^1].points[^1]);
                var delta=Quaternion.Euler(0,erase?stroke.heading:heading,0)*(cursor-last);
                var size=erase?stroke.radii:Radii;
                var step=new Vector3(delta.x/size.x,delta.y/size.y,delta.z/size.z);
                if(step.sqrMagnitude>2.25f){stroke=null;return;}
                if(erase)Drawing.Extend(stroke,cursor);
                else Drawing.ExtendAddition(stroke,cursor);
            }
            lastDab=brushPixel;
            atlas.Bind(clouds,Drawing);
            return;
        }
        var axes=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,erase?-eraserHeading:-heading,0),erase?EraserSize:Radii);
        clouds.SetMatrix("_BrushFrame",axes.inverse);
        if(erase)clouds.SetFloat("_EraseEnabled",1);
        else clouds.SetFloat("_AddStrength",amount);
        if(SystemInfo.supportsAsyncGPUReadback)
        {
            if(!readingHit)
            {
                hitRequest=AsyncGPUReadback.Request(brushHit,0);
                requestPixel=brushPixel;
                requestRevision=Drawing.Revision;
                readingHit=true;
            }
            if(hoverRevision!=Drawing.Revision || (hoverPixel-brushPixel).sqrMagnitude>24*24)return;
        }
        else hoverHit=ReadDab();
        valid=hoverHit.w>0 || (!erase && hoverHit.w<0);
        if(valid)cursor=hoverHit;
    }

    void ReleaseSurface()
    {
        if(!surfaceCopy)return;
        RenderTexture.ReleaseTemporary(surfaceCopy);
        surfaceCopy=null;
    }
    void DisposeBrushPicker()
    {
        ReleaseSurface();
        if(!picker)return;
        if(readingHit && !hitRequest.done)hitRequest.WaitForCompletion();
        brushHit.Release();
        Destroy(brushHit);
        Destroy(hitPixel);
        Destroy(picker);
    }
}
