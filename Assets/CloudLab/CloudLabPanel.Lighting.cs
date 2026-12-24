using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static CloudLab;

public sealed partial class CloudLabPanel
{
    const float Rail = 308, TrackY = 786;
    static float TrackX(int i) => 40 + i*350;
    static readonly string[] SliderNames = { "主光强度", "环境光", "太阳方位角", "太阳高度角" };
    static readonly string[] Limits = { "0 – 8", "0 – 1", "0° – 360°", "−90° – 90°" };
    static readonly float[] Units = { .01f,.001f,1,1 };
    static readonly float[] High = { MaxSun,1,360,90 };
    readonly Text[] values = new Text[4];
    readonly RectTransform[] fills = new RectTransform[4], knobs = new RectTransform[4];
    int draggingLight = -1;
    float dragOffset;
    bool previewing;

    Vector2 Pointer(Mouse mouse)
    {
        var p = mouse.position.ReadValue();
        return (new Vector2(p.x,height-p.y)-new Vector2(width-1440*scale,height-810*scale)*.5f)/scale;
    }

    float Value(int i) => i switch {
        0 => lab.SunStrength, 1 => lab.Ambient, 2 => lab.Azimuth, _ => lab.Elevation
    };
    static float Low(int i) => i==3 ? -90 : 0;

    // Give small fill values more travel. The wheel always takes one linear step.
    float Position(int i)
    {
        float t = Mathf.InverseLerp(Low(i),High[i],Value(i));
        return Rail * (i==1 ? Mathf.Sqrt(t) : t);
    }

    void DrawLightSliders()
    {
        for(int i=0;i<4;i++)
        {
            float x = TrackX(i);
            Color tint = i<2 ? Mint : Gold;
            Label(new Rect(x-8,745,110,29),SliderNames[i],17,Ink);
            Label(new Rect(x+100,745,130,29),Limits[i],14,Muted);
            values[i] = Label(new Rect(x+224,745,92,29),"",18,tint,TextAnchor.MiddleRight,true);
            Box(new Rect(x,TrackY-2,Rail,4),Line);
            fills[i] = Box(new Rect(x,TrackY-2,0,4),tint).rectTransform;
            knobs[i] = Box(new Rect(x,TrackY-8,12,16),tint).rectTransform;
            SyncSlider(i);
        }
    }

    void SyncSlider(int i)
    {
        float t = Position(i);
        fills[i].sizeDelta = new Vector2(t,4);
        knobs[i].anchoredPosition = new Vector2(TrackX(i)+t-6,8-TrackY);
        values[i].text = i<2 ? Value(i).ToString(i==0 ? "F2" : "F3") : Value(i).ToString("F0")+"°";
    }

    bool PollLightSliders()
    {
        var mouse = Mouse.current;
        if(draggingLight>=0 && (mouse==null || !mouse.leftButton.isPressed))
        {
            draggingLight = -1;
            if(previewing)
            {
                previewing = false;
                ConditionsChanged();
            }
            return true;
        }
        if(mouse==null) return false;
        Vector2 p = Pointer(mouse);
        if(draggingLight<0)
        {
            if(sliding || p.y<744 || p.y>806) return false;
            int i = Mathf.FloorToInt((p.x-20)/350);
            if(i<0 || i>=4 || Mathf.Abs(p.x-TrackX(i)-Rail*.5f)>Rail*.5f+12) return false;
            float wheel = mouse.scroll.ReadValue().y;
            if(wheel!=0)
            {
                if(AdjustLight(i,Value(i)+Mathf.Sign(wheel)*Units[i])) ConditionsChanged();
                return true;
            }
            if(!mouse.leftButton.wasPressedThisFrame || p.y<770) return false;
            draggingLight = i;
            panning = false;
            float offset = p.x-TrackX(i)-Position(i);
            dragOffset = Mathf.Abs(offset)<=7 ? offset : 0;
        }

        int index = draggingLight;
        float t = Mathf.Clamp01((p.x-TrackX(index)-dragOffset)/Rail);
        bool custom = lab.CustomDirection;
        if(AdjustLight(index,Mathf.Lerp(Low(index),High[index],index==1 ? t*t : t)))
        {
            // The first edit clears the previous measurement. During a drag,
            // keep the UI and render targets alive and defer readback to release.
            bool rebuild = !previewing || custom!=lab.CustomDirection;
            previewing = true;
            if(rebuild) Draw();
            else
            {
                SyncSlider(index);
                if(view==Difference || view==Wipe || view==Metrics)
                    lab.Inspect(view!=Wipe,split,view==Metrics ? 4 : gain);
            }
        }
        return true;
    }

    bool AdjustLight(int i, float value)
    {
        int precision = i==0 ? 100 : i==1 ? 1000 : 1;
        value = Mathf.Round(Mathf.Clamp(value,Low(i),High[i])*precision)/precision;
        if(Mathf.Approximately(value,Value(i))) return false;
        lab.SetLight(i==0 ? value : lab.SunStrength,i==1 ? value : lab.Ambient,
            i==2 ? value : lab.Azimuth,i==3 ? value : lab.Elevation);
        return true;
    }
}
