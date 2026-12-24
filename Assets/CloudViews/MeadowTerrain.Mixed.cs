using UnityEngine;

public sealed partial class MeadowTerrain
{
    // The colour pass needs neighbouring heights to estimate the slope.
    // Retain weights from the height pass instead of evaluating the map twice.
    CloudTerrain.Blend[] vertexWeights;

    float MixedAxis(float offset)
    {
        // Cover the expanded editing box at regular 12 m spacing. Let the
        // cells grow only beyond the playable land, towards open sea.
        float step=world.MapScale>1?3.2f:2.9f;
        float t=Mathf.InverseLerp(120,HalfGrid,Mathf.Abs(offset));
        return offset*step+Mathf.Sign(offset)*(682-step*HalfGrid)*t*t;
    }
    static float Fade(float lo,float hi,float v)
    {
        float t=Mathf.InverseLerp(lo,hi,v);
        return t*t*(3-2*t);
    }

    Color MixedColor(Vector3 p,float slope,float grain,CloudTerrain.Blend w)
    {
        // Follow the actual waterline, even through a biome transition.
        float coast=Mathf.Clamp01(w[Ocean]+w[Islands]+.55f*w[Desert]);
        var wet=Color.Lerp(new Color(.19f,.135f,.072f),new Color(.56f,.43f,.232f),coast);
        if(p.y<=0)
        {
            var bottom=Color.Lerp(Seabed(p.y),wet,Fade(-5,0,p.y));
            bottom.a=.11f;
            return bottom;
        }
        var beach=Color.Lerp(new Color(.41f,.313f,.156f),new Color(.94f,.785f,.474f),coast);
        var shore=Color.Lerp(wet,beach,Fade(0,1.45f,p.y));
        float inland=Fade(.65f+coast,3.4f+2.9f*coast,p.y+(grain-.5f)*2);

        // Dry grass gives the transition to sand a straw-coloured middle.
        // Do not pick the strongest biome, which would leave polygon borders.
        float wood=Forest(p.x,p.z);
        float moisture=Mathf.Clamp01(w[Rainforest]+.54f*w[Islands]+.52f*w[Alpine]);
        float dry=Fade(.04f,.88f,w[Desert]+(grain-.5f)*.11f);
        float tone=.6f*grain+.4f*Noise(p.x,p.z,42);
        var meadow=Color.Lerp(new Color(.115f,.233f,.041f),new Color(.39f,.49f,.109f),tone);
        var forest=Color.Lerp(new Color(.094f,.216f,.047f),new Color(.018f,.084f,.043f),wood);
        var land=Color.Lerp(meadow,forest,Mathf.Clamp01(.23f*wood+1.2f*moisture));
        land=Color.Lerp(land,new Color(.514f,.411f,.134f),Fade(0,.62f,dry));
        var sand=Color.Lerp(new Color(.62f,.264f,.073f),new Color(.96f,.687f,.338f),tone);
        land=Color.Lerp(land,sand,Fade(.26f,.95f,dry));

        float level=p.y+14*(grain-.5f);
        float cliffs=Fade(.61f,1.34f,slope)*(1-.73f*dry);
        float stone=Mathf.Max(cliffs,Fade(49,83,level)*Fade(.03f,.62f,w[Alpine]));
        var rock=Color.Lerp(new Color(.104f,.121f,.139f),new Color(.36f,.36f,.343f),grain);
        rock=Color.Lerp(rock,new Color(.55f,.204f,.086f),dry);
        land=Color.Lerp(land,rock,stone);
        float snow=Fade(78,104,level-Mathf.Min(18,6*slope)-10*(1-w[Alpine]));
        land=Color.Lerp(land,new Color(.853f,.919f,.986f),snow);
        var tint=Color.Lerp(shore,land,inland);
        float smooth=Mathf.Max(snow,Mathf.Max(1-inland,dry));
        tint.a=.125f*Mathf.Lerp(.24f,.96f,smooth);
        return tint;
    }

    void PlantMixed()
    {
        // Jitter independent sites over the entire landmass. Keep trees
        // human-scale, with a fuller canopy in the wider rainforest.
        float scale=world.MapScale;
        int half=scale>1?122:52;
        for(int j=-half;j<half;j++)
        for(int i=-half;i<half;i++)
        {
            float x=PlantAxis(i,half)*scale,z=PlantAxis(j,half)*scale;
            float y=Surface(x,z,out float slopeSquared);
            if(y<=2.2f || y>=79 || slopeSquared>=.9f)continue;
            var w=world.Weights(x,z);
            float cover=Forest(x,z);
            float fertile=Fade(2.2f,4.2f+2*w[Islands],y)*(1-Fade(57,79,y))*(1-Fade(.42f,.9f,slopeSquared));
            if(Range(0,1)>=fertile)continue;
            var p=new Vector3(x,y-.35f,z);
            // One draw per site. Each species takes a share of the interval
            // proportional to local cover, leaving the rest as open ground.
            float pick=Range(0,1);
            pick-=w[Rainforest]*(.79f+.21f*cover);
            if(pick<0)
            {
                float h=Range(9,15)+5*cover+(Range(0,1)<.08f?7:0);
                if(scale>1)h+=2.5f;
                Broadleaf(p,h,true);
                continue;
            }
            pick-=w[Islands]*(.67f+.31f*cover)+w[Ocean]*.17f;
            if(pick<0)
            {
                if(Range(0,1)<1-Fade(6,15,y))
                {
                    if(Range(0,1)<.77f)Palm(p,Range(6,12));
                    else
                    {
                        Mass(p+Vector3.up*.74f,1.15f,.83f,new Color(.045f,.179f,.032f),5);
                        Fronds(p+Vector3.up*1.07f,Range(3.5f,5.3f));
                    }
                }
                else Broadleaf(p,Range(4,9)+3*cover,true);
                continue;
            }
            // Alpine weight peaks well above the treeline. Let pines occupy
            // the mixed foothill belt before the altitude fade takes over.
            pick-=Fade(.018f,.27f,w[Alpine])*(.45f+.55f*cover)*(1-Fade(.12f,.53f,w[Desert]));
            if(pick<0){Pine(x,z,Range(4,9)+3*cover);continue;}
            pick-=w[Plains]*(.015f+.13f*cover*cover);
            if(pick<0){Broadleaf(p,Range(5,10),false);continue;}
            if(pick<.057f*w[Desert])
            {
                if(slopeSquared<.27f && Range(0,1)<.48f)Cactus(p,Range(2.1f,5));
                else
                {
                    float r=Range(.65f,3.3f);
                    Mass(p+Vector3.up*(.35f*r),r,.72f*r,new Color(.44f,.141f,.053f),6);
                }
            }
        }
    }
}
