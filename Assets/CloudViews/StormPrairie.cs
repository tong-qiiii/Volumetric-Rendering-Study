using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Open sight line to the storm. The dirt tracks and wind farm establish
// perspective; only the rolling ground belongs to the walkable collider.
[ExecuteAlways, RequireComponent(typeof(MeshFilter),typeof(MeshRenderer),typeof(MeshCollider))]
public sealed class StormPrairie : MonoBehaviour
{
    readonly List<Vector3> vertices=new();
    readonly List<Color32> colors=new();
    readonly List<int> indices=new();
    Mesh landscape, ground;
    System.Random rng;
    float Range(float a,float b)=>Mathf.Lerp(a,b,(float)rng.NextDouble());
    static float Noise(float x,float z,float size)=>Mathf.PerlinNoise(51.1f+x/size,22.34f+z/size);
    static float Height(float x,float z)
    {
        float r=Mathf.Sqrt(x*x+z*z);
        float field=5*(Noise(x,z,51)-.54f)+.55f*Noise(x,z,12);
        float ridge=Noise(x,z,135)*.75f+Noise(x,z,47)*.2f+Noise(x,z,19)*.05f;
        return Mathf.SmoothStep(0,1,r/27)*field+
            Mathf.SmoothStep(0,1,(r-95)/410)*Mathf.Pow(ridge,1.72f)*73;
    }
    static float Road(float z)=>.29f*z+3*Mathf.Sin(.118f*z)-.004f*z*z;
    int Point(Vector3 p,Color c)
    {
        vertices.Add(p);colors.Add(c);return vertices.Count-1;
    }
    void Tri(int a,int b,int c){indices.Add(a);indices.Add(b);indices.Add(c);}
    void Quad(int a,int b,int c,int d){Tri(a,b,c);Tri(a,c,d);}
    static float Axis(int i)
    {
        float v=i/140f-1;
        return 23*v+26*v*v*v+620*Mathf.Pow(Mathf.Abs(v),6)*Mathf.Sign(v);
    }
    void Fields()
    {
        const int side=281;
        for(int j=0;j<side;j++)
        for(int i=0;i<side;i++)
        {
            float x=Axis(i),z=Axis(j),h=Height(x,z);
            float r=Mathf.Sqrt(x*x+z*z);
            float color=.67f*Noise(x,z,17)+.33f*Noise(x,z,3);
            var c=Color.Lerp(new Color(.077f,.092f,.027f),new Color(.63f,.375f,.086f),color);
            float verge=Mathf.Abs(x-Road(z));
            float track=1-Mathf.SmoothStep(0,1,(Mathf.Abs(verge-.75f)-.21f)/.34f);
            c=Color.Lerp(c,new Color(.49f,.345f,.195f),track*(1-Mathf.InverseLerp(31,65,z)));
            c=Color.Lerp(c,new Color(.065f,.082f,.059f),Mathf.InverseLerp(45,145,r));
            c=Color.Lerp(c,new Color(.09f,.127f,.177f),Mathf.InverseLerp(170,410,r));
            int k=Point(new Vector3(x,h,z),c);
            if(i>0 && j>0)Quad(k-side-1,k-1,k,k-side);
        }
    }
    void Wheat()
    {
        for(int i=0;i<19500;i++)
        {
            float a=Range(-Mathf.PI,Mathf.PI),r=Range(1,27);
            float x=r*Mathf.Sin(a),z=r*Mathf.Cos(a);
            float verge=Mathf.Abs(x-Road(z));
            if(Mathf.Abs(verge-.75f)<Range(.25f,.52f))continue;
            Vector3 p=new Vector3(x,Height(x,z)-.026f,z);
            var c=Color.Lerp(new Color(.23f,.18f,.045f),new Color(.79f,.48f,.13f),Range(.05f,1));
            float h=Range(.095f,.34f)*(verge<.6f?.38f:1);
            for(int j=0;j<3;j++)
            {
                Vector3 w=new Vector3(Range(.012f,.04f),0,Range(-.04f,.04f));
                Vector3 tip=p+new Vector3(Range(-.08f,.24f),h*Range(.73f,1.22f),Range(-.15f,.15f));
                Tri(Point(p-w,c*.53f),Point(p+w,c*.58f),Point(tip,c));
            }
        }
    }
    void Mast(Vector3 a,Vector3 b,float low,float high,Color color)
    {
        const int sides=9;
        int start=vertices.Count;
        for(int i=0;i<sides;i++)
        {
            float angle=2*Mathf.PI*i/sides;
            var v=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            Point(a+v*low,color*.72f);Point(b+v*high,color);
            int k=start+2*i,n=start+2*((i+1)%sides);
            Quad(k,k+1,n+1,n);
        }
    }
    void Turbine(float x,float z,float height)
    {
        Vector3 p=new Vector3(x,Height(x,z)-.4f,z);
        Vector3 hub=p+Vector3.up*height;
        var paint=new Color(.67f,.74f,.80f);
        Mast(p,hub,.023f*height,.012f*height,paint);
        Mast(hub-Vector3.up*.017f*height,hub+Vector3.up*.017f*height,height*.031f,height*.029f,paint);
        float phase=Range(0,2.09f);
        for(int i=0;i<3;i++)
        {
            float a=phase+i*2*Mathf.PI/3;
            var dir=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*height;
            var w=new Vector3(-dir.y,dir.x,0);
            Vector3 root=hub-Vector3.forward*height*.03f;
            int k=Point(root-w*.007f,paint);
            Point(root+w*.007f,paint);
            Point(root+dir*.12f+w*.023f,paint);
            Point(root+dir*.12f-w*.013f,paint);
            Point(root+dir*.42f+w*.006f,paint);
            Point(root+dir*.42f-w*.015f,paint);
            Quad(k,k+1,k+2,k+3);Quad(k+3,k+2,k+4,k+5);
            Tri(k+5,k+4,Point(root+dir*.47f-w*.008f,new Color(.57f,.13f,.05f)));
        }
    }
    Mesh MeshData(string title)
    {
        var mesh=new Mesh{name=title,hideFlags=HideFlags.DontSave,indexFormat=IndexFormat.UInt32};
        mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals();mesh.RecalculateBounds();
        return mesh;
    }
    void OnEnable()
    {
        rng=new System.Random(725);
        Fields();
        GetComponent<MeshCollider>().sharedMesh=ground=MeshData("Prairie hills");
        int stalkStart=vertices.Count;
        Wheat();
        int stalkEnd=vertices.Count;
        Turbine(47,77,10);Turbine(41,98,10);Turbine(36,125,10);Turbine(31,149,10);
        Turbine(-61,144,10);Turbine(-52,178,10);Turbine(-47,215,10);
        landscape=MeshData("Prairie wind farm");
        // Two-sided leaves receive light through the back as well. Blend
        // their normals towards the canopy to avoid a field of black facets.
        var normals=landscape.normals;
        for(int i=stalkStart;i<stalkEnd;i++)
            normals[i]=(Vector3.up+.38f*normals[i]).normalized;
        landscape.normals=normals;
        GetComponent<MeshFilter>().sharedMesh=landscape;
        vertices.Clear();colors.Clear();indices.Clear();
    }
    void OnDisable()
    {
        if(TryGetComponent<MeshFilter>(out var filter))filter.sharedMesh=null;
        if(TryGetComponent<MeshCollider>(out var collider))collider.sharedMesh=null;
        if(Application.isPlaying){Destroy(ground);Destroy(landscape);}
        else {DestroyImmediate(ground);DestroyImmediate(landscape);}
    }
}
