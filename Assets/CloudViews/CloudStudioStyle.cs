using UnityEngine;

// Shared by the overlay canvas and the immediate-mode node editor.
internal static class CloudStudioStyle
{
    public static Color Hex(string rgb)
    {
        ColorUtility.TryParseHtmlString("#"+rgb,out var color);
        return color;
    }
    public static readonly Color
        Ink=Hex("191A1B"), Panel=Hex("292A2B"), Card=Hex("323334"), Tile=Hex("3A3B3C"),
        Line=Hex("494A4B"), Dim=Hex("ACADAB"), Paper=Hex("EAE9E4"), Focus=Hex("EAB769"),
        Error=Hex("F19882"), Ruler=Hex("7C7E7E"), Active=Hex("534637");

    // Four rising contour lines. Rasterize once at high resolution for both
    // renderer paths so the mark doesn't depend on an installed icon font.
    public static Texture2D Contours()
    {
        const int w=144,h=108;
        var tex=new Texture2D(w,h,TextureFormat.RGBA32,true,true){
            hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp,
            filterMode=FilterMode.Trilinear,name="Cloud contours"};
        var a=new Color32[w*h];
        for(int x=0;x<w;x++)
        {
            float u=x/(w-1f);
            for(int level=0;level<4;level++)
            {
                float left=.025f+level*.036f, right=.97f-level*.032f;
                float opacity=Mathf.Clamp01((Mathf.Min(u-left,right-u)+.025f)*56);
                float hill=.22f+level*.084f;
                float cy=10+level*15+37*Mathf.Exp(-Mathf.Pow((u-.62f)/hill,2))
                    +12*Mathf.Exp(-Mathf.Pow((u-.28f)/.155f,2));
                for(int y=(int)cy-5;y<=(int)cy+5;y++)
                {
                    if(y<0 || y>=h)continue;
                    byte alpha=(byte)(255*opacity*Mathf.Clamp01(4.4f-Mathf.Abs(cy-y)));
                    a[x+y*w]=new Color32(255,255,255,alpha);
                }
            }
        }
        tex.SetPixels32(a);tex.Apply(true,true);
        return tex;
    }
}
