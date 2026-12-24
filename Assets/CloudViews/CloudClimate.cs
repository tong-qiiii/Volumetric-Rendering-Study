using System;
using UnityEngine;

// One table drives the forecast shown in the UI and the actual cloud groups.
// Counts are the starting abundance at 58% coverage, not probabilities.
public static class CloudClimate
{
    public readonly struct Forecast
    {
        public readonly int main,count,secondary,extras;
        public Forecast(int main,int count,int secondary=0,int extras=0)
        {
            this.main=main;this.count=count;this.secondary=secondary;this.extras=extras;
        }
    }
    public static readonly string[] Weather={"自然","晴朗","阴湿","强风","雷暴"};
    static readonly string[] Forms={"","层云","碎积云","云街","砧状积雨云","实验云",
        "羽状卷云","淡积云","层积云","荚状云","旗云","浓积云","低雾","弧状云"};
    static readonly Forecast[,] Table={
        // Natural             Fair             Damp            Wind            Storm
        {new(6,5),            new(6,2),        new(8,3,6,3),  new(6,8),       new(4,1,6,4)},   // Desert
        {new(7,12),           new(7,6,6,2),    new(1,7,12,3), new(3,4,7,4),   new(4,2,13,2)},  // Grassland
        {new(8,8),            new(2,5),        new(1,8,8,4),  new(3,5),       new(13,3,4,2)},  // Ocean
        {new(11,4,7,6),       new(7,6,2,2),    new(8,6,12,4), new(10,4,3,2),  new(4,2,11,4)},  // Islands
        {new(9,4,10,3),       new(10,3,6,2),   new(1,6,12,5), new(9,5,6,4),   new(4,2,10,4)},  // Alps
        {new(11,6,12,6),      new(7,8,12,3),   new(12,8,1,5), new(10,6,11,4), new(4,3,13,3)}   // Rainforest
    };
    public static Forecast Resolve(int biome,int weather)=>Table[biome-5,weather];
    public static Forecast Resolve(CloudSeed recipe)
    {
        int kind=CloudTerrain.Kind(recipe);
        // When no position is supplied for a regional world, report its centre.
        if(kind==CloudTerrain.Mixed)kind=new CloudTerrain(recipe).Weights(0,0).Dominant;
        return Resolve(kind,recipe.weather);
    }
    public static string Label(CloudSeed recipe)
    {
        if(CloudTerrain.Kind(recipe)==CloudTerrain.Mixed)return "随地形变化";
        return Label(CloudTerrain.Kind(recipe),recipe.weather);
    }
    public static string Label(int biome,int weather)
    {
        var f=Resolve(biome,weather);
        return Forms[f.main]+(f.extras>0?" + "+Forms[f.secondary]:"");
    }
    public static CloudBlock Form(int id,bool original=false,bool detail=true,bool detailedBiome=false)
    {
        if(detailedBiome && detail && !original)
            return new CloudBlock{kind=0,title=Forms[id],code=BiomeCode(id)};
        string code=id switch{
            6=>original?Cirrus:Filaments,7=>original?Humilis:FairPuffs,
            8=>original?Stratocumulus:MarineBank,9=>original?Lenticular:WaveCloud,
            10=>original?Streamer:WindPlume,11=>original?Congestus:Convective,12=>Mist,13=>Shelf,
            _=>throw new ArgumentOutOfRangeException(nameof(id))};
        if(detail && !original && id>=6 && id<=11)
        {
            // Keep climate layout and mask logic editable. Use the scene
            // noise stack as the animated input, even on a custom fragment.
            string scales=id switch{
                6=>"0.58,0.65,1.05",9=>"0.45,0.63,0.65",10=>"1.25,0.9,1.20",
                8=>"0.95,1.04,0.88",_=>"1,1,1"};
            code="float noise = cloudDetail("+scales+");\n"+code;
        }
        return new CloudBlock{kind=0,title=Forms[id],code=code};
    }

    // CW5. The first five forms run at ray precision without a spatial LUT.
    // Towers and mist use a scalar LUT with the sculpted mask and relief.
    // The arced shelf still needs a spatial LUT for its editable front.
    static string BiomeCode(int id)=>id switch{
        6=>@"float curl = slider(0.30,-0.6,0.6,0.01);
float veil = slider(0.54,0.1,1,0.01);
float fray = slider(0.86,0,1.5,0.01);
float cloud = ecoCirrus(curl,veil,fray);
return cloud;",
        7=>@"float floorH = slider(0.26,0.12,0.55,0.01);
float shear = slider(0.26,-0.8,0.8,0.01);
float ragged = slider(1.02,0,1.7,0.01);
float cloud = ecoCumulus(floorH,shear,ragged);
return cloud;",
        8=>@"float cells = slider(2.10,1,3.5,0.05);
float gaps = slider(0.45,0,0.8,0.01);
float crestY = slider(0.42,0.12,0.75,0.01);
float cloud = ecoBank(cells,gaps,crestY);
return cloud;",
        9=>@"float layers = slider(0.39,0.25,0.62,0.01);
float rim = slider(0.16,0.04,0.28,0.01);
float ragged = slider(0.72,0,1.6,0.01);
float cloud = ecoLens(layers,rim,ragged);
return cloud;",
        10=>@"float tilt = slider(0.18,-0.6,0.6,0.01);
float tail = slider(0.22,0,0.48,0.01);
float fray = slider(0.94,0,1.6,0.01);
float cloud = ecoPlume(tilt,tail,fray);
return cloud;",
        11=>@"float foot = slider(0.16,0.04,0.40,0.01);
float rolls = slider(1.64,0,2.5,0.01);
float edgeLoss = slider(0.13,0,0.50,0.01);
float n = ecoRelief(1.0,1.0,1.2);
float shell = 1-smoothstep(0.27,0.85,mask);
float d = mask + (n-0.5)*rolls*(0.34+0.66*shell);
float cut = shell*edgeLoss*(1-smoothstep(0.32,0.61,n));
float base = smoothstep(foot-0.06,foot+0.02,h+0.09*(n-0.5));
return base*smoothstep(0.13,0.46,d-cut);",
        12=>@"float amount = slider(0.46,0.08,1,0.01);
float feather = slider(0.53,0.1,0.8,0.01);
float n = ecoRelief(0.45,0.86,0.32);
float layer = abs(y+0.12-0.32*(n-0.5));
float patch = smoothstep(0.16,0.78,0.5*mask+0.65*n);
return amount*patch*(1-smoothstep(0,feather,layer));",
        13=>"float noise = ecoRelief(0.84,1,0.92);\n"+Shelf,
        _=>throw new ArgumentOutOfRangeException(nameof(id))};

    // Keep cheap mask/noise/height LUTs for the cumulus families. The
    // turbulent shell recedes into the volume without hollowing out the core.
    const string Convective=@"float foot = slider(0.17,0.04,0.4,0.01);
float rolls = slider(1.72,0,2.5,0.01);
float edgeLoss = slider(0.14,0,0.5,0.01);
float n = noise-0.5;
float skin = 1-smoothstep(0.28,0.88,mask);
float erosion = edgeLoss*skin*
    (1-smoothstep(0.31,0.63,noise));
float d = mask+n*rolls*(0.3+0.7*skin);
float mass = smoothstep(0.09,0.49,d-erosion);
float base = smoothstep(foot-0.08,foot+0.04,
    h+0.095*n);
return mass*base;";
    const string FairPuffs=@"float floorH = slider(0.32,0.1,0.6,0.01);
float ragged = slider(1.55,0,2.5,0.01);
float n = noise-0.5;
float shell = 1-smoothstep(0.3,0.88,mask);
float d = mask + n*ragged*(0.45+0.55*shell);
return smoothstep(0.19,0.55,d)
     * smoothstep(floorH-0.08,floorH,h+0.07*n);";

    // A continuous warped field breaks the regular cell grid. Broad moist
    // patches bridge adjacent cells. Animated noise moves their edges.
    const string MarineBank=@"float cells = slider(2.55,1,3.5,0.05);
float gaps = slider(0.54,0,0.8,0.01);
float u = x*cells+0.5*noise3(2*x,1,3*z);
float v = z*cells+0.7*noise3(x,4,2*z);
float bank = fbm(u+5,0.65,v-3);
float peak = noise3(1.68*u,y,1.42*v+4);
float air = 0.52*bank+0.48*peak-gaps;
float top = 0.16+1.66*air;
float base = -0.39-0.2*bank;
float d = min(top-y,y-base);
float cover = min(d,2.36*air+0.06);
return smoothstep(-0.1,0.19,
    cover+(noise-0.5)*1.34);";
    const string WaveCloud=@"float layers = slider(0.47,0.3,0.7,0.01);
float rim = slider(0.14,0.04,0.27,0.01);
float r = 1.05*x*x+z*z;
float v = y+0.26*r-0.13*x+
    0.14*(noise3(x*2,2,z*3)-0.5);
float middle = 0.33*(1-1.18*r)-abs(v);
float u = x+0.19;
float cap = 0.19*(1-2*u*u-2.5*z*z)
    -abs(v-layers-0.08*z);
float tail = 0.11*(1-2*r+0.8*x)
    -abs(v+layers+0.13*x);
float d = smoothmax(middle,max(cap,tail),0.09);
return smoothstep(-rim,rim,
    d+(noise-0.5)*(0.25+0.48*r));";
    const string WindPlume=@"float tilt = slider(0.24,-1,1,0.01);
float tail = slider(0.29,0,0.55,0.01);
float wake = noise3(1.8*x,2,4*z)-0.5;
float v = y-tilt*x+0.19*wake+0.06*sin(4*x);
float r = 0.52-tail*x;
float d = r-length3(0.38*x,v,z*0.76);
float trail = fbm(1.3*x,3*v,4*z);
float shear = smoothstep(-0.78,0.86,x);
float billow = 0.47*wake+(0.48+0.46*shear)
    *(trail-0.5)+(noise-0.5)*1.28;
return smoothstep(-0.19,0.21,d+billow)
    *(0.94-0.45*shear);";
    const string Filaments=@"float curl = slider(0.31,-0.6,0.6,0.01);
float veil = slider(0.51,0.1,1,0.01);
float v = z+curl*x*x+0.17*x;
float fall = y+0.47*x+0.21*x*x+0.18*z;
float core = 1-smoothstep(0,0.48,abs(fall));
float streak = fbm(1.18*x,2,6.8*v);
float fringe = noise3(1.7*x,1,3.2*v+1);
float air = 0.72*streak+0.35*fringe+
    (noise-0.5)*0.64;
return veil*core*smoothstep(0.33,0.76,air);";

    // Legacy ecological presets for CW3 and already saved drawings.
    // Local x follows the prevailing wind. Smooth the thin features across
    // at least two cells in the 24^3 spatial table.
    const string Cirrus=@"float curl = slider(0.24,-0.6,0.6,0.01);
float veil = slider(0.43,0.1,1,0.01);
float v = z + curl*x*x + 0.17*x;
float streak = 0.5+0.5*sin(18*v + 1.8*x);
float fall = y + 0.47*x + 0.21*x*x;
float core = 1-smoothstep(0,0.38,abs(fall));
float w = noise3(1.7*x,2,5*v);
float fibre = smoothstep(0.27,0.89,
    streak*0.64+w*0.46+(noise-0.5)*0.7);
return veil*core*(0.09+0.91*fibre);";
    const string Humilis=@"float floorH = slider(0.31,0.1,0.6,0.01);
float ragged = slider(1.1,0,2,0.01);
float d = mask+(noise-0.5)*ragged;
return smoothstep(0.17,0.57,d)
       *smoothstep(floorH-0.08,floorH,h);";
    const string Stratocumulus=@"float cells = slider(2.1,1,3,0.1);
float gaps = slider(0.42,0,0.8,0.01);
float row = floor(z*cells+0.5);
float u = x*cells+0.45*row;
float col = floor(u+0.5);
float peak = noise3(col,1.3,row);
float a = (u-col)*1.64;
float b = (z*cells-row)*1.64;
float crest = 0.58 + peak*0.46;
float d = crest-length3(a,(y+0.04)*1.55,b);
d += (noise-0.5)*0.94-gaps*0.61;
float sheet = 0.06-abs(y+0.22)
             + 0.38*(peak-gaps-0.42);
return smoothstep(-0.1,0.16,max(sheet,d))
       *smoothstep(-0.5,-0.23,y);";
    const string Lenticular=@"float layers = slider(0.52,0.3,0.7,0.01);
float rim = slider(0.11,0.04,0.27,0.01);
float r = x*x+z*z;
float v = y+0.24*r-0.11*x+0.03*sin(z*5);
float middle = 0.25*(1-1.15*r)-abs(v);
float cap = 0.16*(1-2.1*r)-abs(v-layers);
float low = 0.15*(1-1.6*r)-abs(v+layers);
float d = max(middle,max(cap,low));
return smoothstep(-rim,rim,
   d + (noise-0.5)*0.25);";
    const string Streamer=@"float tilt = slider(0.31,-1,1,0.01);
float tail = slider(0.31,0,0.55,0.01);
float r = 0.52-tail*x;
float v = y-tilt*x+0.11*sin(4*x);
float d = r-length3(0.38*x,v,z*0.72);
float body = smoothstep(-0.25,0.17,
                  d+(noise-0.5)*0.86);
return body*(0.79-0.21*x);";
    const string Congestus=@"float foot = slider(0.19,0.05,0.4,0.01);
float rolls = slider(1.4,0,2.5,0.01);
float d = mask+(noise-0.5)*rolls;
float mass = smoothstep(0.12,0.52,d);
return mass*smoothstep(foot-0.07,foot,h);";
    const string Mist=@"float amount = slider(0.48,0.08,1,0.01);
float feather = slider(0.49,0.1,0.8,0.01);
float core = 1-smoothstep(0,feather,abs(y));
return amount*core*smoothstep(0.11,0.89,noise);";
    const string Shelf=@"float arc = slider(0.64,0,1,0.01);
float lip = slider(0.28,0.14,0.6,0.01);
float front = x+arc*z*z-0.24;
float edge = 0.45-length3(front,
    1.24*(y+0.21),0.31*z);
float lower = lip-abs(y+0.4+front*0.35);
float back = min(0.05-front,lower);
float d = max(edge,back)+(noise-0.5)*0.66;
return smoothstep(-0.1,0.14,d);";
}
