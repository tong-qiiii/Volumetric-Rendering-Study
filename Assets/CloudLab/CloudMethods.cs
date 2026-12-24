using System;
using UnityEngine;

// Values are stored in materials and compared directly by the shaders.
public enum CloudLightingModel { LegacyDoubleHG, MiePhase, Octaves, BeerPowder, LightVolume, SingleMie, Hybrid = 8 }

public static class CloudMethods
{
    // UI order differs from shader IDs. Pre-existing diffusion results used C for a different method.
    public static readonly string[] Names = { "A  单次散射", "B  四阶近似", "C  Beer-Powder", "D  三维光场", "F  混合散射" };
    static readonly CloudLightingModel[] modes = {
        CloudLightingModel.SingleMie, CloudLightingModel.Octaves, CloudLightingModel.BeerPowder,
        CloudLightingModel.LightVolume, CloudLightingModel.Hybrid
    };
    public static string Code(int index) => Names[index].Substring(0,1);
    public static bool UsesField(int mode) => mode==4 || mode==8;
    public static int Mode(int index) => (int)modes[index];
    public static int Index(int mode) => Array.IndexOf(modes,(CloudLightingModel)mode);
    public static string Label(int mode) => Index(mode)>=0 ? Names[Index(mode)] :
        mode switch { 0 => "双瓣 HG", 1 => "HG–Draine", _ => "未知方法" };

    public static void Select(Material m,int mode,bool research=false)
    {
        m.SetFloat("_CloudLightingMode",mode);
        if(m.HasProperty("_MarineWind"))
        {
            if(research)m.EnableKeyword("CLOUD_MARINE_RESEARCH");
            else m.DisableKeyword("CLOUD_MARINE_RESEARCH");
        }
        else m.DisableKeyword("CLOUD_GRID_SHADOWS");
    }

    public static void ResearchProfile(Material m)
    {
        m.SetFloat("_ViewSteps",96);
        m.SetFloat("_RefineView",2);
        m.SetFloat("_LightSteps",8);
        m.SetFloat("_SkySteps",3);
        m.SetFloat("_LightExtinction",1);
        m.SetFloat("_ScatteringAlbedo",1);
        m.SetFloat("_MieDiameter",10);
        m.SetFloat("_MSContribution",.45f);
        m.SetFloat("_MSExtinction",.6f);
        m.SetFloat("_MSPhase",.45f);
        m.SetFloat("_HybridStyle",.5f);
        m.SetFloat("_BeamStrength",0);
        if(m.HasProperty("_FogColor"))
        {
            m.SetColor("_FogColor",Color.white);
            m.SetFloat("_AerialMode",0);
            m.SetFloat("_SceneShadows",0);
            m.SetFloat("_CloudBounce",0);
        }
    }
}
