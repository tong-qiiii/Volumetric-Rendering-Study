using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Build one mesh for the entire discharge. All return strokes follow the
// same channel. Only the camera-facing extrusion and radiance change later.
internal sealed class CloudLightning : System.IDisposable
{
    readonly Mesh mesh=new Mesh { name="Forked lightning",hideFlags=HideFlags.HideAndDontSave };
    readonly Material material;
    readonly List<Vector3> points=new(1024), tangents=new(1024);
    readonly List<Vector2> bands=new(1024);
    readonly List<int> indices=new(3072);
    readonly Vector3[] path=new Vector3[65], branch=new Vector3[33], twig=new Vector3[9];
    readonly System.Random random;
    Vector3 across;
    float Range(float lo,float hi)=>Mathf.Lerp(lo,hi,(float)random.NextDouble());
    float Sign()=>random.Next(2)==0?-1:1;

    public CloudLightning(System.Random rng)
    {
        random=rng;
        var shader=Resources.Load<Shader>("CloudLightning");
        if(shader && shader.isSupported)material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
    }

    void Channel(Vector3[] line,Vector3 a,Vector3 b,float energy,bool trunk=false)
    {
        int last=line.Length-1;
        line[0]=a;
        line[last]=b;
        Vector3 axis=b-a;
        float span=axis.magnitude;
        Vector3 normal=Vector3.Cross(axis,across).normalized;
        Vector3 side=Vector3.Cross(normal,axis).normalized;
        // Midpoint displacement on successively shorter intervals.
        float amplitude=span*.16f;
        for(int h=last/2;h>=1;h/=2)
        {
            for(int i=h;i<last;i+=h*2)
                line[i]=(line[i-h]+line[i+h])*.5f+
                    (side*Range(-1,1)+normal*Range(-.65f,.65f))*amplitude;
            amplitude*=.59f;
        }
        for(int i=0;i<=last;i++)
        {
            var tangent=line[Mathf.Min(i+1,last)]-line[Mathf.Max(0,i-1)];
            float f=(float)i/last;
            float brightness=energy*Range(.82f,1.12f);
            if(!trunk)brightness*=1-f*f;
            else brightness*=Mathf.SmoothStep(0,1,f*7);
            int k=points.Count;
            points.Add(line[i]);points.Add(line[i]);
            tangents.Add(tangent);tangents.Add(tangent);
            bands.Add(new Vector2(-1,brightness));bands.Add(new Vector2(1,brightness));
            if(i==0)continue;
            indices.Add(k-2);indices.Add(k);indices.Add(k-1);
            indices.Add(k-1);indices.Add(k);indices.Add(k+1);
        }
    }

    public void Build(Vector3 source,Vector3 end,Vector3 right)
    {
        across=right;
        points.Clear();tangents.Clear();bands.Clear();indices.Clear();
        Channel(path,source,end,1,true);
        Vector3 axis=end-source;
        float length=axis.magnitude;
        int forks=random.Next(5,10);
        for(int j=0;j<forks;j++)
        {
            int at=random.Next(7,50);
            Vector3 a=path[at];
            Vector3 b=a+axis*Range(.05f,.21f)+across*(Sign()*length*Range(.06f,.25f));
            Channel(branch,a,b,Range(.19f,.52f));
            if(j%2==0)
            {
                Vector3 c=branch[random.Next(8,21)];
                Channel(twig,c,c+(b-a)*.29f+across*(Sign()*.05f*length),.14f);
            }
        }
        mesh.Clear();
        mesh.SetVertices(points);
        mesh.SetNormals(tangents);
        mesh.SetUVs(0,bands);
        mesh.SetTriangles(indices,0);
    }
    // The first audible pressure front comes from the nearest part of the
    // main channel, which is not necessarily the ground contact or the cloud.
    public Vector3 ClosestPoint(Vector3 ear)
    {
        Vector3 closest=path[0];
        float best=(ear-closest).sqrMagnitude;
        for(int i=1;i<path.Length;i++)
        {
            var a=path[i-1];
            var ab=path[i]-a;
            float t=Mathf.Clamp01(Vector3.Dot(ear-a,ab)/Mathf.Max(.00001f,ab.sqrMagnitude));
            Vector3 p=a+t*ab;
            float d=(ear-p).sqrMagnitude;
            if(d<best){best=d;closest=p;}
        }
        return closest;
    }
    public void Draw(RasterCommandBuffer cmd,float energy)
    {
        if(!material || energy<=0)return;
        material.SetFloat("_Energy",energy);
        cmd.DrawMesh(mesh,Matrix4x4.identity,material,0,0);
    }
    public void Dispose()
    {
        Object.Destroy(mesh);
        if(material)Object.Destroy(material);
    }
}
