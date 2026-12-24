using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Reproducible terrain and foliage. Keep the collider free of decorative geometry.
[ExecuteAlways, RequireComponent(typeof(MeshFilter),typeof(MeshRenderer),typeof(MeshCollider))]
public sealed partial class MeadowTerrain : MonoBehaviour
{
    CloudTerrain world;
    const int HalfGrid=144;
    float[] axis=new float[2*HalfGrid+1];
    int Row=>axis.Length;
    Vector2 biomeOffset;
    Mesh ground, landscape;
    readonly List<Vector3> vertices=new();
    readonly List<int> triangles=new();
    readonly List<Color32> colors=new();
    System.Random random;
    float Range(float lo,float hi)=>Mathf.Lerp(lo,hi,(float)random.NextDouble());
    static float Noise(float x,float z,float scale)=>Mathf.PerlinNoise(x/scale+18.2f,z/scale+3.7f);
    internal static float Height(float x,float z)
    {
        float r=Mathf.Sqrt(x*x+z*z);
        float hills=3.7f*Noise(x,z,30)+1.1f*Noise(x,z,12)-1.6f;
        float mountain=Noise(x,z,123)*.68f+Noise(x,z,48)*.26f+Noise(x,z,14)*.06f;
        return Mathf.SmoothStep(0,1,r/25)*hills+
            Mathf.SmoothStep(0,1,(r-31)/162)*(mountain-.26f)*58+
            Mathf.SmoothStep(0,1,(r-165)/300)*Mathf.Pow(mountain,1.7f)*129;
    }
    int Point(Vector3 p,Color c){vertices.Add(p);colors.Add(c);return vertices.Count-1;}
    void Tri(int a,int b,int c){triangles.Add(a);triangles.Add(b);triangles.Add(c);}
    static float Axis(int i)
    {
        float u=i/112f-1;
        return 32*u+650*u*u*u;
    }
    // Preserve the original grid, palette and random sequence of the meadow
    // for standalone scenes and legacy saves.
    void ClassicTerrain()
    {
        for(int z=0;z<=224;z++)
        for(int x=0;x<=224;x++)
        {
            float a=Axis(x),b=Axis(z);
            float y=world.Height(a,b);
            var c=Color.Lerp(new Color(.073f,.138f,.029f),new Color(.41f,.45f,.089f),
                .76f*Noise(a,b,9)+.24f*Noise(a,b,2));
            float r=new Vector2(a,b).magnitude;
            c=Color.Lerp(c,new Color(.028f,.092f,.069f),Mathf.InverseLerp(20,98,r));
            c=Color.Lerp(c,new Color(.12f,.156f,.204f),Mathf.InverseLerp(110,290,r));
            c=Color.Lerp(c,new Color(.74f,.84f,.93f),Mathf.InverseLerp(73,86,y+Noise(a,b,11)*13));
            int i=Point(new Vector3(a,y,b),c);
            if(z>0 && x>0){Tri(i-226,i-1,i);Tri(i-226,i,i-225);}
        }
    }
    float Forest(float x,float z)
    {
        x+=biomeOffset.x;
        z+=biomeOffset.y;
        float wet=.72f*Noise(x,z,67)+.28f*Noise(x,z,18);
        return Mathf.InverseLerp(world.kind==3 ? .48f : .43f,.61f,wet);
    }
    void GeneratedTerrain()
    {
        if(world.kind==Ocean){OceanFloor();return;}
        bool mixed=world.kind==CloudTerrain.Mixed;
        // The water shader also visits this grid for both shadow rays.
        // Spend the extra resolution on land, without multiplying the
        // vertex count by the full increase in surface area.
        int half=mixed && world.MapScale>1?192:HalfGrid;
        if(Row!=2*half+1)axis=new float[2*half+1];
        if(mixed && (vertexWeights==null || vertexWeights.Length!=Row*Row))
            vertexWeights=new CloudTerrain.Blend[Row*Row];
        for(int i=0;i<Row;i++)
        {
            float u=(i-half)/(float)half;
            axis[i]=mixed?MixedAxis((i-half)*(HalfGrid/(float)half))*world.MapScale:u*(32+650*Mathf.Abs(u));
        }
        foreach(float z in axis)
        foreach(float x in axis)
        {
            float y=mixed?world.MixedSample(x,z,out vertexWeights[vertices.Count]):world.Height(x,z);
            int i=Point(new Vector3(x,y,z),Color.black);
            if(i>Row && i%Row!=0){Tri(i-Row-1,i-1,i);Tri(i-Row-1,i,i-Row);}
        }
        // Gradients use real spacing on the non-uniform grid. Steep cliffs
        // expose stone even below the treeline and retain much less snow.
        bool canyon=world.kind==2;
        var rock=canyon?new Color(.36f,.205f,.118f):new Color(.2f,.223f,.25f);
        var grass=world.kind==3?new Color(.46f,.465f,.115f):new Color(.33f,.377f,.081f);
        for(int i=0;i<vertices.Count;i++)
        {
            var p=vertices[i];
            var dx=vertices[i%Row==Row-1?i:i+1]-vertices[i%Row==0?i:i-1];
            var dz=vertices[i>=vertices.Count-Row?i:i+Row]-vertices[i<Row?i:i-Row];
            float slope=new Vector2(dx.y/dx.x,dz.y/dz.z).magnitude;
            float grain=Noise(p.x,p.z,13);
            if(mixed)
            {
                colors[i]=MixedColor(p,slope,grain,vertexWeights[i]);
                continue;
            }
            if(world.kind>=Desert)
            {
                var groundColor=BiomeColor(p,slope,grain);
                groundColor.a=world.kind==Desert?.125f:0;
                colors[i]=groundColor;
                continue;
            }
            float y=p.y+13*(grain-.5f);
            float wood=Forest(p.x,p.z)*(1-Mathf.InverseLerp(75,110,y));
            var turf=Color.Lerp(new Color(.085f,.175f,.05f),grass,.45f*grain+.55f*Noise(p.x,p.z,42));
            var c=Color.Lerp(turf,new Color(.021f,.087f,.055f),wood);
            float bare=Mathf.Max(Mathf.InverseLerp(.52f,1.22f,slope),Mathf.InverseLerp(90,129,y));
            c=Color.Lerp(c,rock*(.62f+.66f*grain),bare);
            float snow=Mathf.InverseLerp(canyon?143:125,canyon?167:148,y-12*slope);
            // Alpha zero marks generated ground for the rock/grass detail
            // pass. Legacy terrain and the vegetation retain their old tint.
            var tint=Color.Lerp(c,new Color(.78f,.85f,.93f),snow);
            tint.a=0;
            colors[i]=tint;
        }
    }
    // Anchor plants to the very triangles used for rendering and collision.
    // Resampling the continuous height function can leave distant trees floating.
    int Cell(float p)
    {
        int i=System.Array.BinarySearch(axis,p);
        return Mathf.Clamp(i<0?~i-1:i,0,Row-2);
    }
    float Surface(float x,float z,out float slopeSquared)
    {
        slopeSquared=0;
        if(world.kind==0)return world.Height(x,z);
        int col=Cell(x),row=Cell(z),i=row*Row+col;
        float dx=axis[col+1]-axis[col],dz=axis[row+1]-axis[row];
        float u=(x-axis[col])/dx,v=(z-axis[row])/dz;
        float a=vertices[i].y,d=vertices[i+Row+1].y;
        float riseX=u>=v?vertices[i+1].y-a:d-vertices[i+Row].y;
        float riseZ=d-a-riseX;
        slopeSquared=riseX*riseX/(dx*dx)+riseZ*riseZ/(dz*dz);
        return a+u*riseX+v*riseZ;
    }
    void Crown(Vector3 p,float radius,float height,Color c,int sides)
    {
        float yaw=Range(0,6.283f);
        int tip=Point(p+Vector3.up*height,c*1.25f);
        for(int k=0;k<sides;k++)
        {
            float a=yaw+6.283185f*k/sides;
            Point(p+new Vector3(Mathf.Cos(a),Range(-.21f,.21f),Mathf.Sin(a))*radius*Range(.78f,1.13f),c*Range(.49f,1f));
        }
        for(int k=0;k<sides;k++)Tri(tip,tip+1+(k+1)%sides,tip+1+k);
    }
    void Pine(float x,float z,float h)
    {
        float y=Surface(x,z,out float slope);
        if(world.kind!=0 && (slope>.68f || y>112-h))return;
        Vector3 p=new Vector3(x,y-.45f,z);
        Color leaf=Color.Lerp(new Color(.008f,.034f,.031f),new Color(.047f,.135f,.071f),Range(0,1));
        if(world.kind!=0 && x*x+z*z>10000)
        {
            Crown(p,h*.042f,h*.85f,new Color(.096f,.043f,.015f),4);
            Crown(p+Vector3.up*(.16f*h),h*.175f,h*.58f,leaf,6);
            Crown(p+Vector3.up*(.44f*h),h*.125f,h*.56f,leaf*1.2f,6);
            return;
        }
        Crown(p,h*.038f,h*.95f,new Color(.096f,.043f,.015f),5);
        for(int k=0;k<9;k++)
        {
            float f=k/9f;
            Vector3 level=p+Vector3.up*(.16f+k*.086f)*h;
            float width=h*(.155f-.126f*f);
            var tint=leaf*(.7f+.6f*f);
            Crown(level,width*.77f,h*(.31f-.14f*f),tint,8);
            if(x*x+z*z>4900)continue;
            for(int j=0;j<7;j++)
            {
                float a=j*.898f+k*2.41f;
                var branch=new Vector3(Mathf.Sin(a),Range(-.23f,.14f),Mathf.Cos(a))*width;
                Crown(level+branch*Range(.55f,.91f),width*Range(.29f,.54f),width*Range(.7f,1.42f),tint,5);
            }
        }
    }
    void ClassicPines()
    {
        for(int i=0;i<710;i++)
        {
            float a=Range(0,6.283185f),r=Range(33,148);
            float x=r*Mathf.Cos(a),z=r*Mathf.Sin(a);
            if(Noise(x,z,27)>.36f)Pine(x,z,Range(3,9));
        }
        Pine(-15,17,7);Pine(-13,19,5);Pine(-18,18,9);
        Pine(18,21,6);Pine(16,20,4);Pine(20,20,8);
    }
    void GeneratedPines()
    {
        // Cluster the trees in the same moisture patches as the forest tint.
        for(int i=0;i<2900;i++)
        {
            float a=Range(0,2*Mathf.PI),r=i<700?Range(20,118):Range(118,415);
            float x=r*Mathf.Cos(a),z=r*Mathf.Sin(a);
            float cover=Forest(x,z);
            if(Range(0,1)<cover)Pine(x,z,Range(3,8)+3*cover);
        }
    }
    void Grass(int count=9000)
    {
        for(int i=0;i<count;i++)
        {
            float a=Range(0,6.283185f),r=Range(1,17);
            float x=r*Mathf.Cos(a),z=r*Mathf.Sin(a);
            var p=new Vector3(x,Surface(x,z,out float slope)-.03f,z);
            if(slope>.62f || (world.kind>=Desert && p.y<=0))continue;
            var green=Color.Lerp(new Color(.085f,.19f,.02f),new Color(.48f,.53f,.075f),Range(0,1));
            for(int j=0;j<4;j++)
            {
                var width=new Vector3(Range(-.047f,.047f),0,Range(-.047f,.047f));
                var tip=p+new Vector3(Range(-.12f,.23f),Range(.12f,.42f),Range(-.16f,.16f));
                Tri(Point(p-width,green*.35f),Point(p+width,green*.35f),Point(tip,green));
            }
            if(i%13==0)
            {
                var stem=p+new Vector3(.1f,Range(.28f,.56f),.03f);
                Tri(Point(p,green),Point(p+Vector3.right*.022f,green),Point(stem,green));
                Crown(stem,.065f,.05f,i%3==0 ? new Color(1,.49f,.014f) : new Color(.97f,.91f,.82f),6);
            }
        }
    }
    Mesh CreateMesh(string label)
    {
        var m=new Mesh{name=label,hideFlags=HideFlags.DontSave,indexFormat=IndexFormat.UInt32};
        try
        {
            m.SetVertices(vertices);m.SetTriangles(triangles,0);m.SetColors(colors);
            m.RecalculateNormals();m.RecalculateBounds();
            return m;
        }
        catch{Release(m);throw;}
    }
    public void SetWorld(CloudSeed recipe)
    {
        var next=new CloudTerrain(recipe);
        if(next.kind==world.kind && next.seed==world.seed && next.raisedRidges==world.raisedRidges &&
            (next.kind!=CloudTerrain.Mixed || next.MapScale==world.MapScale))return;
        if(isActiveAndEnabled)Rebuild(next);
        else world=next;
    }
    void OnEnable()=>Rebuild(world);
    void Rebuild(CloudTerrain next)
    {
        var collider=GetComponent<MeshCollider>();
        var filter=GetComponent<MeshFilter>();
        var prior=world;
        Mesh surface=null,decorated=null;
        try
        {
            world=next;
            if(world.kind==0)
            {
                random=new System.Random(177);
                ClassicTerrain();
            }
            else
            {
                random=new System.Random(unchecked(world.seed*747796405+world.kind*289133645));
                biomeOffset=new Vector2(Range(0,10000),Range(0,10000));
                GeneratedTerrain();
            }
            surface=CreateMesh("Rolling hills");
            if(world.kind==CloudTerrain.Mixed)PlantMixed();
            else if(world.kind>=Desert)PlantBiome();
            else
            {
                if(world.kind==0)ClassicPines();
                else GeneratedPines();
                Grass();
            }
            // A bare ocean floor needs just one mesh for both components.
            decorated=vertices.Count==surface.vertexCount?surface:CreateMesh("Highland meadow");
            collider.sharedMesh=surface;
            filter.sharedMesh=decorated;
        }
        catch
        {
            world=prior;
            if(collider && collider.sharedMesh==surface)collider.sharedMesh=ground;
            if(filter && filter.sharedMesh==decorated)filter.sharedMesh=landscape;
            ReleaseTerrain(surface,decorated);
            throw;
        }
        finally
        {
            vertices.Clear();triangles.Clear();colors.Clear();
        }
        ReleaseTerrain(ground,landscape);
        ground=surface;landscape=decorated;
    }
    static void ReleaseTerrain(Mesh surface,Mesh decorated)
    {
        if(surface!=decorated)Release(decorated);
        Release(surface);
    }
    static void Release(Mesh mesh)
    {
        if(!mesh)return;
        if(Application.isPlaying)Destroy(mesh);
        else DestroyImmediate(mesh);
    }
    void OnDisable()
    {
        vertexWeights=null;
        if(TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh==landscape)filter.sharedMesh=null;
        if(TryGetComponent<MeshCollider>(out var collider) && collider.sharedMesh==ground)collider.sharedMesh=null;
        ReleaseTerrain(ground,landscape);
        ground=landscape=null;
    }
}
