using UnityEngine;

public readonly partial struct CloudTerrain
{
    public const int Mixed=11;

    // The same continuous mixture drives the surface, vegetation and clouds.
    // Dominant is only a label. No elevation or tint switches at the label boundary.
    public readonly struct Blend
    {
        readonly float sand,grass,water,archipelago,alpine,forest;
        public Blend(float d,float p,float o,float i,float a,float f)
        {
            sand=d;grass=p;water=o;archipelago=i;alpine=a;forest=f;
        }
        public float this[int id]=>id switch{
            5=>sand,6=>grass,7=>water,8=>archipelago,9=>alpine,10=>forest,_=>0};
        public int Dominant
        {
            get
            {
                int best=5;
                for(int id=6;id<=10;id++)if(this[id]>this[best])best=id;
                return best;
            }
        }
    }

    readonly struct RegionLayout
    {
        public readonly float yaw,cosine,sine,mirror,shore,crest,tilt,basin,dry,wet,bay,headland;
        public readonly Vector4 a,b,c,d;
        public RegionLayout(int seed)
        {
            float Pick(int channel,float min,float max)=>Mathf.Lerp(min,max,Sample(seed,0,channel));
            yaw=Pick(139,-180,180);
            cosine=Mathf.Cos(yaw*Mathf.Deg2Rad);
            sine=Mathf.Sin(yaw*Mathf.Deg2Rad);
            mirror=Sample(seed,0,140)<.5f?1:-1;
            shore=Pick(141,-118,-66);
            crest=Pick(142,172,232);
            tilt=Pick(143,-.31f,.31f);
            basin=Pick(144,-63,63);
            dry=Pick(145,-159,-85);
            wet=Pick(146,74,147);
            bay=Pick(147,-176,176);
            headland=Pick(148,-.21f,.21f);
            // Offset and resize each island independently. The same domain
            // warp as the coast makes some of them become peninsulas.
            Vector4 IslandAt(int k,float u,float v,float radius)=>new(
                u+Pick(k,-25,25),v+Pick(k+1,-24,24),
                radius*Pick(k+2,.77f,1.27f),radius*Pick(k+3,.54f,1.04f));
            a=IslandAt(151,-226,-202,43);
            b=IslandAt(155,-99,-246,61);
            c=IslandAt(159,54,-194,55);
            d=IslandAt(163,202,-241,49);
        }
    }

    public float InlandYaw=>layout.yaw;
    public Blend Weights(float x,float z)
    {
        if(kind!=Mixed)return new Blend(kind==5?1:0,kind==6?1:0,kind==7?1:0,
            kind==8?1:0,kind==9?1:0,kind==10?1:0);
        MixedSample(x,z,out var weights,false);
        return weights;
    }

    static float ShoreDistance(float u,float v,Vector4 island)=>
        Island(u-island.x,v-island.y,island.z,island.w)*Mathf.Min(island.z,island.w);
    public float MixedSample(float x,float z,out Blend weights,bool includeDetail=true)
    {
        var l=layout;
        // Biome boundaries, the river and all islands share the seeded
        // regional coordinates. Only horizontal distances grow with the map.
        if(MapScale>1){x/=MapScale;z/=MapScale;}
        float px=(x*l.cosine-z*l.sine)*l.mirror,pz=x*l.sine+z*l.cosine;
        float radial=Mathf.Sqrt(x*x+z*z);
        float broad=Noise(px,pz,153),mid=Noise(px+31,pz+72,52),fine=Noise(px-19,pz,19);
        float rolls=.62f*broad+.28f*mid+.10f*fine;
        float u=px+89*(broad-.5f)+21*(fine-.5f);
        float v=pz+92*(Noise(px+83,pz,131)-.5f)+33*(mid-.5f)+9*(fine-.5f);
        float coast=l.shore+32*Mathf.Sin(u/74+phase)+l.headland*u+
            55*Ramp(136,0,Mathf.Abs(u-l.bay));
        float inland=v-coast;
        float offshore=Mathf.Max(Mathf.Max(ShoreDistance(u,v,l.a),ShoreDistance(u,v,l.b)),
            Mathf.Max(ShoreDistance(u,v,l.c),ShoreDistance(u,v,l.d)));
        float rim=Ramp(398,607,radial+164*(broad-.5f)+56*(mid-.5f)+.12f*Mathf.Abs(u));
        float landMix=Ramp(-32,28,inland)*(1-rim);
        float isles=(1-landMix)*Ramp(-29,3,offshore);
        float ridge=v-l.crest-l.tilt*u-37*Mathf.Cos(u/67+phase);
        float saddle=Ramp(104,0,Mathf.Abs(u-2*l.basin-38*Mathf.Sin(v/55+phase)));
        float peak=Ramp(176,10,Mathf.Abs(ridge))*(.65f+.35f*Ramp(.21f,.65f,broad))*
            (1-.59f*saddle)*(1-.51f*Ramp(220,413,Mathf.Abs(u)));
        float watercourse=l.wet+55+32*Mathf.Sin(pz/63+phase)+.28f*(u-px);
        float channel=Mathf.Abs(px-watercourse);
        float valley=Ramp(62,4,channel)*Ramp(194,81,v);
        float alpine=peak*Ramp(23,185,inland)*(1-valley*.62f);
        float wetness=u+l.tilt*v*.61f+l.basin*Mathf.Cos(v/91+phase)+76*(mid-.5f);
        float forest=Mathf.Max(Ramp(l.wet-81,l.wet+58,wetness),valley*.95f);
        float dunes=Ramp(l.dry+74,l.dry-59,wetness)*(1-forest);
        float lowland=landMix*(1-alpine);
        weights=new Blend(dunes*lowland,Mathf.Max(0,1-forest-dunes)*lowland,
            Mathf.Max(0,1-landMix-isles),isles,alpine*landMix,forest*lowland);

        float noise=Noise(u+11,v-23,79);
        float folds=1-Mathf.Abs(2*noise-1);
        float sandPhase=(v+.29f*u)/12+phase+.78f*Mathf.Sin(u/37);
        float sand=.5f+.5f*Mathf.Cos(sandPhase+.43f*Mathf.Sin(sandPhase+.73f));
        float floor=4+14*rolls+2.4f*Mathf.Sin((u-v)/61+phase);
        float hills=forest*(7+28*rolls+11*folds)+dunes*(4+sand*(9+18*rolls));
        float rock=62+54*rolls+34*folds*folds+16*mid;
        float bulk=floor+hills+alpine*(rock-.84f*hills)*amplitude;
        // Incise one meandering river down to the same sea level used by
        // the entire coast. Fade it out in the upper reaches of the valley.
        float river=Ramp(22,6,channel)*Ramp(151,51,v);
        bulk=Mathf.Lerp(bulk*(1-.57f*valley),-3.8f,river);
        float mainland=Mathf.Lerp(-41,0,Ramp(-96,0,inland))+
            Ramp(0,59,inland)*bulk+Mathf.Clamp(inland*.16f,-4,4);
        mainland-=river*Ramp(0,36,inland)*4;
        float islandY=offshore*(.56f+.31f*rolls)+Ramp(1,43,offshore)*(9+16*mid);
        float h=Mathf.Max(mainland,islandY);
        h=Mathf.Lerp(h,-43,rim);
        // Lift only inland ridges. Applying the gain after shoreline and
        // river carving keeps sea level, valley floors and biome weights fixed.
        if(raisedRidges && h>42)
            h+=22*Ramp(42,130,h)*Ramp(.1f,.75f,alpine)*(1-valley);
        if(MapScale>1 && includeDetail && h>1)
        {
            // Outside the editing area the mesh gets coarser toward the
            // ocean. Fade small ridges out before they become undersampled.
            float detail=1-Ramp(384,465,Mathf.Max(Mathf.Abs(x),Mathf.Abs(z)));
            h+=detail*LocalRelief(px*MapScale,pz*MapScale,h,weights);
        }
        return h;
    }

    // Work in metres so hills, dune faces and secondary ridges remain
    // legible from the ground. Blend amplitudes across the same boundaries
    // as the surface materials and leave the waterline untouched.
    float LocalRelief(float x,float z,float h,Blend w)
    {
        float roll=Noise(x,z,97)-.5f;
        float grain=Noise(x+31,z-27,38)-.5f;
        float ridge=1-Mathf.Abs(2*Noise(x+72*roll,z,84)-1);
        float arc=(z+.32f*x)/18+phase+3.7f*roll;
        float dune=Mathf.Sin(arc+.44f*Mathf.Sin(arc));
        float relief=8*roll+3.6f*grain+
            w[5]*5.6f*dune+(w[8]+w[10])*(13*roll+6*grain)+
            w[9]*(38*(ridge*ridge-.55f)+12*roll+8*grain);
        // Reduce hollows near sea level without cutting flat terraces.
        if(relief<0)relief/=1-relief/h;
        return relief*Ramp(1,11,h);
    }
}
