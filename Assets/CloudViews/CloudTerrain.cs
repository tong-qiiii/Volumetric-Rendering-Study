using UnityEngine;

// An immutable height field shared by the terrain mesh, the collider and
// the cloud generator. It can be sampled before creating any scene objects.
public readonly partial struct CloudTerrain
{
    public readonly int seed,kind;
    public float MapScale{get;}
    internal readonly bool raisedRidges;
    readonly RegionLayout layout;
    readonly float offsetX,offsetZ,cos,sin,phase,amplitude,breadth;
    public static readonly string[] Names={"经典山谷","山脊","峡谷","丘陵","盆地",
        "沙漠","平原","海洋","岛屿","高山","雨林","多生态"};

    // Keep random streams separate from draw order and UnityEngine.Random.
    internal static float Sample(int seed,int id,int channel)
    {
        unchecked
        {
            uint h=(uint)seed+0x9e3779b9u*(uint)(id+1)+0x632be5abu*(uint)channel;
            h=(h^(h>>16))*0x7feb352du;
            h=(h^(h>>15))*0x846ca68bu;
            return ((h^(h>>16))>>8)*(1f/16777216f);
        }
    }
    public static int Kind(CloudSeed recipe)=>recipe.version switch{
        2=>recipe.terrain==0?1+(int)(Sample(recipe.seed,0,61)*4):recipe.terrain,
        3=>recipe.terrain==0?5+(int)(Sample(recipe.seed,0,69)*6):4+recipe.terrain,
        4 or 5 or 6 or 7=>recipe.terrain==0?Mixed:4+recipe.terrain,
        _=>0};
    public CloudTerrain(CloudSeed recipe)
    {
        kind=Kind(recipe);
        MapScale=recipe.MapScale;
        raisedRidges=recipe.version>=6 && (kind==Mixed || kind==6 || kind==9);
        seed=kind==0?0:recipe.seed;
        layout=kind==Mixed?new RegionLayout(seed):default;
        float theta=(Sample(seed,0,62)-.5f)*.88f;
        cos=Mathf.Cos(theta);
        sin=Mathf.Sin(theta);
        phase=Sample(seed,0,63)*Mathf.PI*2;
        offsetX=40+132*Sample(seed,0,64);
        offsetZ=40+132*Sample(seed,0,65);
        amplitude=.86f+.24f*Sample(seed,0,66);
        breadth=.82f+.36f*Sample(seed,0,67);
    }

    float Noise(float x,float z,float wavelength)=>
        Mathf.PerlinNoise(x/wavelength+offsetX,z/wavelength+offsetZ);
    static float Ramp(float start,float end,float v)
    {
        float t=Mathf.InverseLerp(start,end,v);
        return t*t*(3-2*t);
    }
    static float Island(float u,float v,float a,float b)
    {
        float x=u/a,z=v/b;
        return 1-Mathf.Sqrt(x*x+z*z);
    }
    public float Height(float x,float z)
    {
        // Unseeded drawings and CW1 worlds retain their original geometry.
        if(kind==0)return MeadowTerrain.Height(x,z);
        if(kind==Mixed)return MixedSample(x,z,out _);
        float u=cos*x-sin*z,v=sin*x+cos*z;
        float bend=(Noise(u,v,145)-.5f)*99;
        float broad=Noise(u-28,v+19,112);
        float mid=Noise(u+41,v,47);
        float small=Noise(u,v+31,17);
        float folds=.65f*broad+.25f*mid+.10f*small;
        float fold=2*Noise(u+.68f*bend,v,94)-1;
        float crags=1-Mathf.Sqrt(fold*fold+.025f);
        float radius=Mathf.Sqrt(x*x+z*z);
        float outlying=Ramp(305,535,radius)*(30+69*folds);
        float relief;
        switch(kind)
        {
            case 5:
                // The long side and the slip face have different slopes.
                float arg=(v+.36f*u+.64f*bend)/16+phase+1.6f*Mathf.Sin(u/59);
                float dune=.5f+.5f*Mathf.Cos(arg+.49f*Mathf.Sin(arg+.84f));
                float terrace=Ramp(271,431,radius)*Ramp(.29f,.57f,broad);
                return 3+amplitude*(11*folds+dune*(12+35*folds)+
                    69*terrace+2.6f*small+outlying*.36f);
            case 6:
                return 2+15*folds+4*Mathf.Sin(u/83+phase)*Mathf.Sin(v/64)+
                    1.8f*small+outlying*(raisedRidges?.58f:.37f);
            case 7:
                return -52+24*folds;
            case 8:
                // Intersect a single zero-height sea with multiple warped
                // cones. The very same shorelines guide cloud placement.
                float a=u+.44f*bend+29*Mathf.Cos(phase);
                float b=v+25*(mid-.5f)+18*Mathf.Sin(phase);
                float island=Island(a-51,b-65,109*breadth,93);
                island=Mathf.Max(island,Island(a+153,b-139,89,103*breadth));
                island=Mathf.Max(island,Island(a-214,b+47,70,82));
                island=Mathf.Max(island,Island(a+91,b+87,54,47));
                island=Mathf.Max(island,Island(a-112,b-258,102,64));
                island=Mathf.Max(island,Island(a+273,b+74,71,68));
                island+=.27f*(mid-.5f)+.13f*(small-.5f);
                return Mathf.Max(-42,island*(island<0?53:19+48*folds+21*island)*amplitude);
            case 9:
                float crest=Mathf.Abs(v-148+42*Mathf.Cos(u/79+phase)+.78f*bend);
                float range=Mathf.Clamp01(1-crest/(177*breadth));
                float buttress=Ramp(119,265,Mathf.Abs(u+.21f*v+.55f*bend));
                float ridgeWeight=Mathf.Max(range,buttress*(.36f+.54f*crags));
                if(raisedRidges)ridgeWeight*=1+.16f*Ramp(.18f,.9f,ridgeWeight);
                return 9+18*folds+amplitude*ridgeWeight*(94+81*folds+65*crags*crags+17*mid)+.58f*outlying;
            case 10:
                float channel=Mathf.Abs(x-37*Mathf.Sin(z/58+phase)-.78f*bend);
                float flanks=Ramp(15,137,channel);
                return -4+Ramp(7,21,channel)*(7+12*folds)+
                    flanks*(14+63*folds+18*crags)+.8f*outlying;
            case 1:
                // A broken crest with secondary, crossing spurs.
                float ridge=Mathf.Abs(v-154-44*Mathf.Sin(u/83+phase)+bend);
                float spine=Mathf.Clamp01(1-ridge/(149*breadth));
                float spur=Ramp(84,226,Mathf.Abs(u+.38f*v+bend))*(.31f+.53f*crags);
                float peaks=Mathf.Max(spine,spur);
                relief=4+18*folds+peaks*(54+98*folds+44*crags*crags+17*(mid-.5f));
                break;
            case 2:
                // Winding floor, ledges and steep sidewalls.
                float river=u-42*Mathf.Sin(v/83+phase)-.65f*bend;
                float bank=Mathf.Abs(river)/(breadth*(.91f+.23f*broad));
                float wall=.19f*Ramp(33,64,bank)+.61f*Ramp(62,97,bank)+.2f*Ramp(101,138,bank);
                relief=3+10*folds+wall*(53+99*folds+34*crags);
                break;
            case 3:
                float roll=.5f+.5f*Mathf.Sin((u+bend)/43+phase+.55f*Mathf.Sin(v/65));
                relief=2+46*folds+23*roll+15*(broad-.5f)+outlying*.24f;
                break;
            default:
                // An eccentric, open bowl. Low air can pool inside the rim.
                float edge=Mathf.Sqrt(u*u*.78f+(v-33)*(v-33)*1.24f)+.65f*bend;
                float rim=Ramp(85,219*breadth,edge)*(1-.63f*Ramp(243,387,edge));
                relief=1+10*folds+rim*(44+93*folds+27*crags);
                break;
        }
        return Mathf.Max(0,amplitude*relief+outlying);
    }
}
