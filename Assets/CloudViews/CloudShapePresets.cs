using System;
using UnityEngine;

// Both the native scene functions and the earlier editable approximations
// use the same parameter names, slider ranges and local brush coordinates.
public static class CloudShapePresets
{
    public const int Count=5;
    // Keep the original five brush slots stable. IDs 6–13 are the
    // generator's editable climate forms.
    public const int LastId=13;
    // Distance below the centre, in half-heights, to the default profile's
    // cloud base. Match CloudSceneShapes and the CW5 climate sliders. Wisps,
    // noise and individual edits may extend below this reference plane.
    public static float BaseDepth(int shape)=>shape switch{
        1=>33f/54, 2=>.32f, 3=>.40f, 4=>62f/118, 5=>.56f,
        6=>.27f, 7=>.48f, 8=>.47f, 9=>.43f, 10=>.49f,
        11=>.70f, 12=>.49f, 13=>.63f, _=>.5f};
    public static readonly string[] Names={"落日云海","晴空积云群","海上云街","风暴砧云","实验云团"};
    public static readonly string[] ShortNames={"云海","积云群","海上云街","风暴砧云","实验云"};
    public static readonly string[] Hints={
        "连片云底与起伏云顶",
        "错列生长，云顶随风倾斜",
        "平行云带与下层薄云",
        "底座、上升塔和砧状云顶",
        "合并九球，切平云底"
    };
    public static readonly string[] Tuning={
        "增大 lift 让云顶起伏更明显",
        "增大 shear 让云顶更向右倾斜",
        "减小 spacing 让云街相互靠近",
        "增大 spread 让砧顶向两侧伸展",
        "增大 erosion 使边缘更破碎"
    };
    // Suggested half extents in metres for a single stamp. A blueprint
    // change on an existing cloud never silently resizes the user's box.
    public static Vector3 Size(int index)=>index switch{
        0=>new(202,40,98),1=>new(172,52,96),2=>new(163,34,100),
        3=>new(168,84,77),4=>new(78,39,46),
        _=>throw new ArgumentOutOfRangeException(nameof(index))};

    public static CloudBlock Block(int index,bool detail=true)
    {
        string code=index switch{
            0=>Deck,1=>Fair,2=>Marine,3=>Storm,4=>Lab,
            _=>throw new ArgumentOutOfRangeException(nameof(index))};
        if(detail)
        {
            // Keep the parameter declarations identical between the two
            // variants. The editable call is part of the saved graph.
            string call=index switch{
                0=>"sceneDeck(lift,topY,roughness)",1=>"sceneFair(shear,cellSize,roughness)",
                2=>"sceneMarine(spacing,bend,crestY)",3=>"sceneStorm(spread,drift,pillar)",
                _=>"sceneLab(erosion,floorCut,crown)"};
            int end=code.LastIndexOf("slider(",StringComparison.Ordinal);
            code=code.Substring(0,code.IndexOf(';',end)+1)+"\nfloat cloud = "+call+";\nreturn cloud;";
        }
        return new CloudBlock{kind=0,title=Names[index],code=code};
    }

    // One-based in a stroke, so missing fields in old saves mean freehand.
    public static CloudGraph Recipe(int mode,int shapePreset,bool original=false,bool detail=true,bool detailedBiome=false)
    {
        var graph=CloudGraph.Preset(mode);
        if(shapePreset==0)return graph;
        var form=graph.blocks.Find(b=>b.id==graph.OutputBlock.shape);
        var scene=shapePreset<=Count?Block(shapePreset-1,detail):CloudClimate.Form(shapePreset,original,detail,detailedBiome);
        form.title=scene.title;
        form.code=scene.code;
        return graph;
    }

    const string Deck=@"float lift = slider(0.65,0,2,0.01);
float topY = slider(0.12,-0.3,0.55,0.01);
float roughness = slider(1.45,0,3,0.01);
float w = fbm(2.6*x, 0.17, 1.8*z);
float bank = fbm(5*x, 1.4, 3*z);
float channel = noise3(6*x+z, 4, z);
float top = topY + lift*(w-0.5)
          + 0.62*(bank-0.5);
top -= 0.25*smoothstep(
               0.5,0.8,channel);
float depth = top - y;
float shell = 1-smoothstep(0,0.48,
                         abs(depth));
float rolls = (noise-0.5)*roughness;
float cloud = smoothstep(-0.12,0.12,
                  depth + shell*rolls);
float base = smoothstep(-0.69,-0.45,y);
return base * cloud;";

    const string Fair=@"float shear = slider(0.28,-1,1,0.01);
float cellSize = slider(0.55,0.25,0.9,0.01);
float roughness = slider(0.79,0,2,0.01);
float row = floor(1.6*z + 0.5);
float u = x*2.35 + 0.5*row;
float col = floor(u + 0.5);
float seed = noise3(col, 2, row);
float up = y + 0.34 - 0.16*seed;
float a = (u-col)*2 - shear*max(0,up);
float b = (z*1.6-row)*2;
float size = cellSize + 0.34*seed;
float foot = 0.57*size -
    length3(0.84*a,1.7*up,b);
float tower = 0.48*size -
    length3(a+0.16,up-0.28*seed,b);
float side = 0.35*size -
    length3(a-0.32,up-0.12,b+0.13);
float d = max(foot,max(tower,side));
d += (noise-0.5)*roughness;
float floorY = smoothstep(-0.14,0,up);
return floorY *
       smoothstep(-0.12,0.13,d);";

    const string Marine=@"float spacing = slider(0.50,0.24,1,0.01);
float bend = slider(0.04,0,0.24,0.01);
float crestY = slider(0.39,0.1,0.9,0.01);
float wave = sin(3.14*z)*bend;
float t = (x+wave)/spacing;
float cross = frac(t+0.5)-0.5;
float street = 1-abs(cross)*4.9;
float w = fbm(4*x, 0.8, 3*z);
float mass = street + 1.1*(w-0.52);
float crest = crestY*mass + 0.08;
float swell = (noise-0.5)*0.74;
float depth = min(crest-y,y+0.14);
depth = min(depth, mass*0.48);
float body = smoothstep(-0.1,0.15,
                       depth+swell);
float low = 0.12-abs(y+0.34);
float shelf = smoothstep(-0.08,0.1,
        min(low,mass-0.25)+swell*0.5);
float veil = saturate(w-0.4) *
    (1-smoothstep(0,0.19,abs(y+0.13)));
float edge = smoothstep(
                -0.32,0.2,mass);
return edge * max(body,
           max(veil,0.76*shelf));";

    const string Storm=@"float spread = slider(128,50,210,1);
float drift = slider(24,-65,65,1);
float pillar = slider(57,30,100,1);
float v = 98 + 118*y;
float u = 256*x -
          drift*smoothstep(65,158,v);
float w = 108*z;
float core = 57*(1-length3(
    (u+29)/pillar,(v-92)/74,(w-4)/57));
float base = 27*(1-length3(
    (u+19)/114,(v-52)/27,(w-6)/61));
float side = 32*(1-length3(
    (u+109)/36,(v-66)/32,(w-4)/36));
base = max(base,side);
float tower = smoothmax(core,base,17);
float cap = 21*(1-length3(
    (u-34)/spread, (v-151)/21,
    (w-9)/60));
float tail = 10*(1-length3(
    (u-91)/92,(v-157)/10,(w-17)/46));
float d = smoothmax(tower,
                   max(cap,tail),15);
float floorY = 36 + 8*smoothstep(
                  38,164,abs(u+22));
float streak = smoothstep(0,165,u)
             * smoothstep(110,150,v);
d += (noise-0.5)*54*(1-0.63*streak);
d = smoothmin(d,v-floorY,9);
return smoothstep(-5,6,d)
     * (1-0.56*streak);";

    const string Lab=@"float erosion = slider(15,0,40,1);
float floorCut = slider(18,4,28,1);
float crown = slider(21,10,28,1);
float u = 65*x;
float v = 32*y;
float w = 38*z;
float d = crown-length3(u+6,v-4,w);
d = max(d,17-length3(u-13,v+1,w+3));
d = max(d,15.5-length3(u+24,v+5,w-2));
d = max(d,12.5-length3(u-29,v+6,w-3));
d = max(d,11-length3(u+36,v+9,w+2));
d = max(d,9-length3(u-39,v+10,w));
d = max(d,12-length3(u+12,v+6,w+14));
d = max(d,9-length3(u-5,v+7,w+16));
d = max(d,8-length3(u-24,v+9,w+12));
d = min(d,v+floorCut);
float edge = (noise-0.5)*erosion;
return smoothstep(-0.9,3.4,
                 d+clamp(edge,-5,5));";
}
