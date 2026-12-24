Shader "Custom/VolumetricFog"
{
    Properties
    {
        [HideInInspector] _SkyViewTex ("Sky view", 2D) = "black" {}
        [HideInInspector] _SkyViewBlend ("Sky mix", Float) = 0
        [HideInInspector] _WeatherStrike ("Lightning position and energy", Vector) = (0,0,0,0)
        _FogColor ("Fog Color", Color) = (0.8, 0.9, 1.0, 1.0)
        _Density ("Density", Range(0, 2)) = 1.0
        _StepSize ("Step Size", Range(0.005, 0.1)) = 0.02

        _NoiseScale ("Noise Scale", Range(0.5, 10)) = 3.0
        _NoiseSpeed ("Noise Speed", Range(0, 2)) = 0.1
        [HideInInspector] _CloudWindPhase ("Cloud Wind Phase", Vector) = (0,0,0,0)
        _NoiseThreshold ("Base Noise Threshold", Range(0, 1)) = 0.35
        _Coverage ("Coverage", Range(0, 1)) = 0.80
        _CloudBase ("Cloud Base", Range(0, 0.95)) = 0.08
        _CloudTop ("Cloud Top", Range(0.05, 1)) = 0.90
        _DetailScale ("Detail Scale", Range(1, 12)) = 3.0
        _Erosion ("Edge Erosion", Range(0, 1)) = 0.45
        [ToggleUI] _UseBakedDensity ("Use Cached 3D Density", Float) = 0
        [NoScaleOffset] _CumulusDensityTex ("Cached Cumulus Density", 3D) = "" {}
        [ToggleUI] _CumulusMode ("Rounded Cumulus Volumes", Float) = 0
        [ToggleUI] _NubisShape ("Continuous Perlin-Worley Cloud Sea", Float) = 0
        [NoScaleOffset] _NubisNoiseTex ("Perlin-Worley Shape and Detail", 3D) = "" {}
        _CloudBillow ("Billowing Shape", Range(0, 1)) = 0
        [ToggleUI] _UseWeatherMap ("Use Weather Map", Float) = 0
        [NoScaleOffset] _WeatherMap ("Weather Map (R Coverage, G Top Height, B Base Height)", 2D) = "black" {}
        _WindDirection ("Local Wind Direction", Vector) = (1, 0, 0.5, 0)

        _Anisotropy ("Scattering Anisotropy", Range(-0.8, 0.8)) = 0.42
        _SecondaryAnisotropy ("Secondary Anisotropy", Range(-0.8, 0.8)) = -0.22
        _PhaseBlend ("Secondary Phase Weight", Range(0, 1)) = 0
        _HybridStyle("Hybrid indirect light bias", Range(0,1))=0.5
        [Enum(CloudLightingModel)] _CloudLightingMode ("Cloud Lighting Model", Float) = 0
        [Enum(CloudSculptModel)] _CloudSculpt ("Cloud shape", Float) = 0
        [Enum(Uniform,0,Near,1,Integrated,2,Midpoint,3)] _RefineView ("Ray integration", Float) = 0
        _BeamStrength ("Sun shaft strength", Range(0,6)) = 0
        [HideInInspector] _SunVisibility ("Direct light in air", 3D) = "" {}
        [HideInInspector] _BeamAxis ("Light space", Vector) = (0,1,0,1)
        [HideInInspector] _BeamReady ("Visibility ready", Float) = 0
        [HideInInspector] _RidgeReady ("Ridge field ready", Float) = 0
        [HideInInspector] _RidgeLight ("Ridge solar visibility", 3D) = "" {}
        [HideInInspector] _LightField ("Cloud transport", 3D) = "" {}
        [HideInInspector] _FieldReady ("Light volume ready", Float) = 0
        [HideInInspector] _ShowcaseFast ("Showcase sampling", Float) = 0
        [HideInInspector] _ActiveReady ("Occupied cells ready", Float) = 0
        [HideInInspector] _ActiveCells ("Cloud occupancy", 3D) = "white"{}
        [HideInInspector] _ActiveSize ("Occupied grid dimensions", Vector) = (0,0,0,0)
        _MieDiameter ("Mean Droplet Diameter (micrometres)", Range(5,50)) = 10
        _ScatteringAlbedo ("Single Scattering Albedo", Range(0,1)) = 1
        _MSContribution ("Multiple Scattering Contribution", Range(0,0.9)) = 0.45
        _MSExtinction ("Multiple Scattering Extinction", Range(0.1,0.95)) = 0.60
        _MSPhase ("Multiple Scattering Phase Retention", Range(0,0.9)) = 0.45
        [Enum(Off,0,CloudOnly,1,CloudAndScene,2)] _AerialMode ("Air Perspective", Float) = 0
        _AerialDensity ("Air Extinction per metre", Range(0,0.01)) = 0.0025
        _AerialExtinctionRGB ("Relative Air Extinction RGB", Vector) = (0.75,1,1.3,0)
        _AerialStart ("Clear Near Range (metres)", Float) = 20
        _AerialScaleHeight ("Haze Scale Height (metres)", Float) = 200
        [HideInInspector] _AerialHorizon ("Air Horizon", Color) = (0.72,0.38,0.22,1)
        [HideInInspector] _AerialZenith ("Air Zenith", Color) = (0.16,0.18,0.38,1)
        [HideInInspector] _AerialSunDirection ("Air Sun Direction", Vector) = (0,0.1,1,0)
        [HideInInspector] _AerialSunColor ("Air Sun Color", Color) = (2.5,1.3,0.55,1)
        _AmbientStrength ("Ambient Strength", Range(0, 1)) = 0.32
        _SkyFillColor ("Sky Fill Color", Color) = (0.68, 0.81, 1.0, 1.0)
        _SkyFillStrength ("Sky Fill Strength", Range(0, 1)) = 0
        [IntRange] _LightSteps ("Light Steps", Range(0, 8)) = 4
        _LightExtinction ("Light Extinction", Range(0, 4)) = 1.8
        [IntRange] _ViewSteps ("Base View Steps (Integrated x2)", Range(16,256)) = 128
        [IntRange] _SkySteps ("Sky Step Budget", Range(1,3)) = 3
        _CloudBounce ("Diffuse Light Fill", Range(0, 1)) = 0
        [ToggleUI] _ForestFog ("Forest Height Fog", Float) = 0
        _FogHeightFalloff ("Forest Height Falloff", Range(0.05, 2)) = 0.3
        [ToggleUI] _SceneShadows ("Receive Tree Shadows", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Front
            ZTest Always

            HLSLPROGRAM

            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            // Keep the lab's deliberately incorrect control available in players.
            #pragma multi_compile_local_fragment _ FOG_VALIDATE_IGNORE_DEPTH CLOUD_GRID_SHADOWS CLOUD_PAINT
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            // Volumetric samples must read the shadow atlas at their own 3D positions.
            #define _SURFACE_TYPE_TRANSPARENT 1

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            TEXTURE3D(_SunVisibility);
            TEXTURE3D(_RidgeLight);
            SAMPLER(sampler_SunVisibility);
            TEXTURE3D(_LightField);
            TEXTURE3D(_ActiveCells);
            SAMPLER(sampler_LightField);
            TEXTURE3D(_CumulusDensityTex);
            SAMPLER(sampler_CumulusDensityTex);
            TEXTURE3D(_NubisNoiseTex);
            SAMPLER(sampler_NubisNoiseTex);
            TEXTURE2D(_WeatherMap);
            SAMPLER(sampler_WeatherMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _FogColor;
                float _Density;
                float _StepSize;

                float _NoiseScale;
                float _NoiseSpeed;
                float4 _CloudWindPhase;
                float4 _WeatherStrike;
                float _NoiseThreshold;
                float _Coverage;
                float _CloudBase;
                float _CloudTop;
                float _DetailScale;
                float _Erosion;
                float _CloudBillow;
                float _CumulusMode;
                float _NubisShape;
                float _UseBakedDensity;
                float _UseWeatherMap;
                float4 _WindDirection;
                float _Anisotropy;
                float _SecondaryAnisotropy;
                float _PhaseBlend;
                float _CloudLightingMode, _HybridStyle;
                float _CloudSculpt, _FieldReady, _SkyViewBlend, _RefineView;
                float _ShowcaseFast, _ActiveReady;
                float4 _ActiveSize;
                float4 _BeamAxis;
                float _BeamStrength, _BeamReady;
                float _RidgeReady;
                float4x4 _WorldToRidge;
                float _MieDiameter;
                float _ScatteringAlbedo;
                float _MSContribution;
                float _MSExtinction;
                float _MSPhase;
                float _AerialMode;
                float _AerialDensity;
                float4 _AerialExtinctionRGB;
                float _AerialStart;
                float _AerialScaleHeight;
                float4 _AerialHorizon;
                float4 _AerialZenith;
                float4 _AerialSunDirection;
                float4 _AerialSunColor;
                float _AmbientStrength;
                float4 _SkyFillColor;
                float _SkyFillStrength;
                float _LightSteps;
                float _LightExtinction;
                float _CloudBounce;
                float _ViewSteps;
                float _SkySteps;
                float _ForestFog;
                float _FogHeightFalloff;
                float _SceneShadows;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;

                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                // Use the proxy only for pixel coverage. The ray interval and
                // scene depth determine visibility, even if the box exit is beyond the far plane.
                output.positionHCS.z = 0.5 * output.positionHCS.w;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);

                return output;
            }

            #include "CloudNoise.hlsl"

            float WorleyNoise(float3 position)
            {
                float3 cell = floor(position);
                float3 offset = frac(position);
                float distanceSquared = 3.0;

                [loop]
                for (int index = 0; index < 27; index++)
                {
                    float3 neighbor = float3(index % 3, (index / 3) % 3, index / 9) - 1.0;
                    float3 feature = 0.2 + 0.6 * HashCell(cell + neighbor);
                    float3 delta = neighbor + feature - offset;
                    distanceSquared = min(distanceSquared, dot(delta, delta));
                }

                return saturate(sqrt(distanceSquared));
            }

            // The proxy is a unit cube. Keep the transformed direction unnormalized
            // so that the interval and sample lengths remain in world units.
            bool IntersectVolume(float3 origin, float3 direction, out float entry, out float exit)
            {
                entry = -1e20;
                exit = 1e20;
                [unroll]
                for (int axis = 0; axis < 3; axis++)
                {
                    if (abs(direction[axis]) < 1e-8)
                    {
                        if (abs(origin[axis]) > 0.5)
                            return false;
                        continue;
                    }

                    float a = (-0.5 - origin[axis]) / direction[axis];
                    float b = (0.5 - origin[axis]) / direction[axis];
                    entry = max(entry, min(a, b));
                    exit = min(exit, max(a, b));
                }

                return exit > entry;
            }

            #ifdef CLOUD_PAINT
            #include "PaintedCloud.hlsl"
            #endif
            #include "CumulusDensity.hlsl"
            #include "NubisCloudDensity.hlsl"
            #include "CloudScattering.hlsl"
            #define SKY_BLEND_IN_MATERIAL
            #include "AerialPerspective.hlsl"

            float SampleDensity(float3 positionOS, float3 windOffset, bool sampleDetail)
            {
                #ifdef CLOUD_PAINT
                return _Density*PaintedDensity(positionOS+.5,TransformObjectToWorld(positionOS),_CloudWindPhase.w);
                #else
                if (_Coverage <= 0.0)
                    return 0.0;

                if (_CumulusMode > 0.5)
                {
                    if (_NubisShape > 0.5)
                        return NubisCloudDensity(positionOS, windOffset);
                    return CumulusDensity(positionOS, windOffset);
                }

                if (_ForestFog > 0.5)
                {
                    float3 world = TransformObjectToWorld(positionOS);
                    float3 p = world * 0.13 - windOffset * 6.0;
                    float noise = PerlinFbm(p);
                    float pockets = smoothstep(0.23, 0.78, noise);
                    // A continuous, thin medium plus drifting denser pockets near the floor.
                    float lowLayer = exp(-max(world.y - 0.2, 0.0) * _FogHeightFalloff);
                    float wisps = lerp(0.24, 1.0, pockets);
                    if (sampleDetail && _Erosion > 0.0)
                        wisps *= 1.0 - _Erosion * WorleyNoise(p * _DetailScale);
                    float edge = 1.0 - smoothstep(0.38, 0.50, max(abs(positionOS.x), abs(positionOS.z)));
                    float topFade = 1.0 - smoothstep(0.32, 0.50, positionOS.y);
                    // A clearer entrance lets foreground roots frame the denser forest interior.
                    // This is a fixed spatial envelope, not a camera-dependent depth fade.
                    float entrance = lerp(0.22, 1.0, smoothstep(-0.33, -0.17, positionOS.z));
                    return _Density * _Coverage * (0.12 + lowLayer * wisps) * edge * topFade * entrance;
                }

                float height = positionOS.y + 0.5;
                float layerHeight = max(0.05, _CloudTop - _CloudBase);
                float layer = (height - _CloudBase) / layerHeight;
                if (layer <= 0.0 || layer >= 1.0)
                    return 0.0;

                float3 advectedPosition = positionOS - windOffset;
                float heightMask = smoothstep(0.0, 0.22, layer) * (1.0 - smoothstep(0.55, 1.0, layer));
                float horizontalMask = 1.0 - smoothstep(0.24, 0.5, length(positionOS.xz));
                if (horizontalMask <= 0.0)
                    return 0.0;

                float threshold = lerp(0.86, _NoiseThreshold, _Coverage);
                float3 noisePosition = advectedPosition * _NoiseScale;
                if (_UseWeatherMap > 0.5)
                {
                    // A small, height-dependent offset breaks up vertical walls from the 2D footprint.
                    float3 warpPosition = advectedPosition * float3(8.0, 7.0, 8.0);
                    float2 warp = float2(PerlinNoise(warpPosition + float3(7.3, 2.6, 9.1)),
                        PerlinNoise(warpPosition + float3(3.1, 8.8, 4.2))) - 0.5;
                    float2 weatherUV = positionOS.xz + 0.5 + warp * float2(0.066, 0.060);
                    float3 weather = SAMPLE_TEXTURE2D_LOD(_WeatherMap, sampler_WeatherMap, weatherUV, 0).rgb;
                    float coverage = smoothstep(0.03, 0.90, weather.r);
                    if (coverage <= 0.0)
                        return 0.0;

                    float baseHeight = weather.b;
                    float thickness = max(0.05, weather.g - baseHeight);
                    float relativeHeight = (layer - baseHeight) / thickness;
                    // Narrow the horizontal cross-section near both ends of the cloud.
                    float verticalDistance = (relativeHeight - 0.44) / (relativeHeight < 0.44 ? 0.44 : 0.56);
                    float outlineDistance = length(float2(1.0 - weather.r, verticalDistance));
                    heightMask = 1.0 - smoothstep(0.33, 1.0, outlineDistance);
                    horizontalMask *= coverage;
                    threshold += lerp(0.15, -0.035, coverage);
                    noisePosition *= float3(1.85, 1.12, 1.15);
                }
                else if (_CloudBillow > 0.0)
                {
                    // A slower 2D field controls where towers form and how high they rise.
                    float weather = PerlinNoise(float3(advectedPosition.xz * float2(4.9, 3.1), 7.37));
                    float tower = smoothstep(0.28, 0.72, weather);
                    float top = lerp(0.46, 1.0, tower);
                    float billowMask = smoothstep(0.0, 0.15, layer)
                        * (1.0 - smoothstep(top * 0.52, top, layer));
                    heightMask = lerp(heightMask, billowMask, _CloudBillow);
                    threshold += _CloudBillow * lerp(0.14, -0.10, tower);
                    noisePosition *= lerp(float3(1.0, 1.0, 1.0), float3(1.85, 0.92, 1.15), _CloudBillow);
                }

                float envelope = heightMask * horizontalMask;
                if (envelope <= 0.0)
                    return 0.0;

                float baseNoise = PerlinFbm(noisePosition);
                float shape = smoothstep(threshold, threshold + 0.22, baseNoise) * envelope;
                if (shape <= 0.0)
                    return 0.0;

                if (sampleDetail && _Erosion > 0.0)
                {
                    float detail = WorleyNoise(noisePosition * _DetailScale + float3(9.1, 4.2, 1.7));
                    float edgeWeight = 1.0 - shape;
                    shape = saturate(shape - _Erosion * detail * edgeWeight);
                }
                return _Density * shape;
                #endif
            }

            float RelativeHenyeyGreenstein(float cosTheta, float anisotropy)
            {
                float g = clamp(anisotropy, -0.8, 0.8);
                float denominator = max(1.0 + g * g - 2.0 * g * cosTheta, 0.001);
                // Divide the phase function by the isotropic value, 1/(4*pi).
                return (1.0 - g * g) / (denominator * sqrt(denominator));
            }

            #include "CloudRaymarch.hlsl"

            half4 frag(Varyings input) : SV_Target
            {
                float3 cameraForward = GetViewForwardDir();
                float3 originWS = GetCameraPositionWS();
                float3 rayDir = normalize(input.positionWS - originWS);
                bool perspective = IsPerspectiveProjection();
                if (!perspective)
                {
                    rayDir = cameraForward;
                    originWS = input.positionWS - rayDir * dot(input.positionWS - originWS, rayDir);
                }

                float3 originOS = TransformWorldToObject(originWS);
                float3 directionOS = TransformWorldToObjectDir(rayDir, false);
                float entry;
                float exit;
                if (!IntersectVolume(originOS, directionOS, entry, exit))
                    return 0;

                float forwardProjection = dot(rayDir, cameraForward);
                entry = max(entry, _ProjectionParams.y / forwardProjection);
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float eyeDepth = perspective
                    ? LinearEyeDepth(rawDepth, _ZBufferParams)
                    : LinearDepthToEyeDepth(rawDepth);
                exit = min(exit, _ProjectionParams.z / forwardProjection);
                #if !defined(FOG_VALIDATE_IGNORE_DEPTH)
                    exit = min(exit, eyeDepth / forwardProjection);
                #endif
                if (exit <= entry)
                    return 0;

                return MarchCloud(originOS,directionOS,originWS,rayDir,entry,exit,input.positionHCS.xy,false);
            }
            ENDHLSL
        }
    }
}
