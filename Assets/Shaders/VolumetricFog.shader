Shader "Custom/VolumetricFog"
{
    Properties
    {
        [HideInInspector] _SkyViewTex ("Sky view", 2D) = "black" {}
        [HideInInspector] _SkyViewBlend ("Sky mix", Float) = 0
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
        [Enum(LegacyDoubleHG,0,MiePhase,1,Octaves,2,BeerPowder,3,LightVolume,4,SingleMie,5)] _CloudLightingMode ("Cloud Lighting Model", Float) = 0
        [Enum(Original,0,Peaked,1,CloudBanks,2,DetailedBanks,3)] _CloudSculpt ("Cloud shape", Float) = 0
        [Enum(Uniform,0,Near,1,Integrated,2,Midpoint,3)] _RefineView ("Ray integration", Float) = 0
        _BeamStrength ("Sun shaft strength", Range(0,6)) = 0
        [HideInInspector] _SunVisibility ("Direct light in air", 3D) = "" {}
        [HideInInspector] _BeamAxis ("Light space", Vector) = (0,1,0,1)
        [HideInInspector] _BeamReady ("Visibility ready", Float) = 0
        [HideInInspector] _RidgeReady ("Ridge field ready", Float) = 0
        [HideInInspector] _RidgeLight ("Ridge solar visibility", 3D) = "" {}
        [HideInInspector] _LightField ("Cloud transport", 3D) = "" {}
        [HideInInspector] _FieldReady ("Light volume ready", Float) = 0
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
            // Editor comparison only; production materials leave this keyword disabled.
            #pragma shader_feature_local_fragment _ FOG_VALIDATE_IGNORE_DEPTH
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
                float _CloudLightingMode;
                float _CloudSculpt, _FieldReady, _SkyViewBlend, _RefineView;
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

            #include "CumulusDensity.hlsl"
            #include "NubisCloudDensity.hlsl"
            #include "CloudScattering.hlsl"
            #define SKY_BLEND_IN_MATERIAL
            #include "AerialPerspective.hlsl"

            float SampleDensity(float3 positionOS, float3 windOffset, bool sampleDetail)
            {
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
            }

            float RelativeHenyeyGreenstein(float cosTheta, float anisotropy)
            {
                float g = clamp(anisotropy, -0.8, 0.8);
                float denominator = max(1.0 + g * g - 2.0 * g * cosTheta, 0.001);
                // Divide the phase function by the isotropic value, 1/(4*pi).
                return (1.0 - g * g) / (denominator * sqrt(denominator));
            }

            float CloudOpticalDepth(float3 positionOS, float3 sampleDirOS, float3 windOffset, int steps)
            {
                if (steps == 0)
                    return 0.0;

                float entry;
                float exit;
                if (!IntersectVolume(positionOS, sampleDirOS, entry, exit) || exit <= 0.0)
                    return 0.0;

                if (_CumulusMode > 0.5) exit=min(exit,100.0);
                float stepLength = exit / steps;
                float opticalDepth = 0.0;
                [loop]
                for (int i = 0; i < steps; i++)
                {
                    float a=exit*pow((float)i/steps,2.0);
                    float b=exit*pow((float)(i+1)/steps,2.0);
                    float distance = _CumulusMode > .5 ? (a+b)*.5 : (i+.5)*stepLength;
                    float weight = _CumulusMode > .5 ? b-a : stepLength;
                    float3 sampleOS = positionOS + sampleDirOS * distance;
                    opticalDepth += SampleDensity(sampleOS, windOffset, false) * weight;
                }
                return opticalDepth;
            }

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

                // The capture tool can request a dense midpoint reference. Keep
                // the interactive slider and all ordinary modes capped at 256.
                int maxSamples = (int)clamp(_ViewSteps,16.0,_RefineView>2.5 ? 768.0 : 256.0);
                int sampleCount = (int)clamp(ceil((exit - entry) / max(_StepSize, 0.001)), 1.0, (float)maxSamples);
                float uniformStep = (exit - entry) / sampleCount;
                Light mainLight = GetMainLight();
                float3 lightDirOS = TransformWorldToObjectDir(mainLight.direction, false);
                float cosTheta = clamp(dot(rayDir, mainLight.direction), -1.0, 1.0);
                float phase = RelativeHenyeyGreenstein(cosTheta, _Anisotropy);
                phase = lerp(phase, RelativeHenyeyGreenstein(cosTheta, _SecondaryAnisotropy), _PhaseBlend);
                bool mieLighting = _CloudLightingMode > 0.5;
                bool fieldMode = _CloudLightingMode > 3.5 && _CloudLightingMode < 4.5;
                bool useField = fieldMode && _FieldReady > 0.5 && _NubisShape > 0.5;
                bool powder = _CloudLightingMode > 2.5 && _CloudLightingMode < 3.5;
                bool multiScattering = (_CloudLightingMode > 1.5 && _CloudLightingMode < 2.5)
                    || (fieldMode && !useField);
                float4 octavePhase = 0;
                float4 extinctionScale = 1;
                float4 scatteringRatio = 1;
                if (mieLighting)
                {
                    float4 parameters = CloudMieParameters(_MieDiameter);
                    float angularScale = 1.0;
                    float e = 1.0;
                    float s = saturate(_ScatteringAlbedo);
                    // Frostbite / Wrenninge-style octaves: sigma_s*a^n, sigma_t*b^n.
                    // a<=b keeps every effective octave's scattering albedo <=1.
                    float b = clamp(_MSExtinction, 0.1, 0.95);
                    float a = min(saturate(_MSContribution), b);
                    [unroll] for (int order=0; order<4; order++)
                    {
                        octavePhase[order] = CloudRelativeMie(cosTheta, parameters, angularScale);
                        extinctionScale[order] = e;
                        scatteringRatio[order] = s / e;
                        angularScale *= saturate(_MSPhase);
                        e *= b;
                        s *= a * saturate(_ScatteringAlbedo);
                    }
                    phase = octavePhase.x;
                }
                float3 sunColor = mainLight.color * mainLight.distanceAttenuation;
                int lightSteps = _LightExtinction > 0.0 ? (int)clamp(_LightSteps, 0.0, 8.0) : 0;
                float3 skyDirOS = TransformWorldToObjectDir(float3(0.0, 1.0, 0.0), false);
                float3 skyColor = _SkyFillColor.rgb * _SkyFillStrength;
                int skySteps = (int)clamp(_SkySteps,1.0,3.0);
                float3 wind = _WindDirection.xyz / max(1e-4, length(_WindDirection.xyz));
                float3 windOffset = wind * (_Time.y * _NoiseSpeed);
                float transmittance = 1.0;
                float3 multiViewTransmittance = 1.0;
                float3 accumulatedColor = 0.0;
                float cloudDistanceSum = 0.0;
                float cloudDistanceWeight = 0.0;

                float jitter = _CumulusMode > .5 ? frac(52.9829189*frac(dot(input.positionHCS.xy,float2(.06711056,.00583715)))) : .5;
                // Remap interval boundaries with f(t)=t*(1-k+k*t). Its exact differences
                // sum to the original path length, including the depth-clipped final segment.
                float k = _RefineView>0.5 ? 0.65 : 0;
                if (k>0) jitter=lerp(0.5,jitter,0.45);
                // Anchor cells to camera distance so adjacent rays cannot move
                // every sample when they hit different depths. Clip both ends below.
                bool midpoint = _RefineView>1.5 && _NubisShape>0.5 && _CumulusMode>0.5;
                bool stableGrid = midpoint && _RefineView<2.5;
                if (midpoint) jitter=0.5;
                float growth = 1.0;
                if (stableGrid)
                {
                    sampleCount = maxSamples * 2;
                    float gridScale = max(2.0*_ProjectionParams.z,exit);
                    growth = exp2(log2(1.0+gridScale/45.0)/sampleCount);
                }
                bool shafts = useField && _BeamReady>0.5 && _BeamStrength>0.0 && mainLight.direction.y>0;
                float3 beamOrigin = originWS - sin(windOffset+_CloudWindPhase.xyz)*8.0;
                // Mountains stay in world space while clouds move in the wind.
                float3 ridgeOrigin=mul(_WorldToRidge,float4(originWS,1)).xyz;
                float3 ridgeDirection=mul((float3x3)_WorldToRidge,rayDir);
                float beamEnergy=0;
                float boundary = 0.0;
                [loop]
                for (int i = 0; i < sampleCount; i++)
                {
                    float stepLength = uniformStep*(1.0-k+k*(2*i+1)/sampleCount);
                    float start = entry + uniformStep*i*(1.0-k+k*i/sampleCount);
                    if (stableGrid)
                    {
                        float next = (i+1==sampleCount) ? exit : (boundary+45.0)*growth-45.0;
                        start = max(boundary,entry);
                        stepLength = min(next,exit)-start;
                        boundary = next;
                        if(start>=exit)break;
                        if(stepLength<=0)continue;
                    }
                    int parts = stableGrid ?
                        (int)clamp(ceil(stepLength/1.05),1.0,maxSamples<64 ? 2.0 : 4.0) : 1;
                    // Integrate extinction within the cell first. Reuse its first
                    // moment to place the more expensive lighting evaluation.
                    float sum = 0, moment = 0;
                    [loop] for (int j=0; j<parts; j++)
                    {
                        float t = (j+jitter)/parts;
                        float3 pointOS = originOS+directionOS*(start+t*stepLength);
                        float d = SampleDensity(pointOS,windOffset,true);
                        sum += d;
                        moment += d*t;
                    }
                    // Use the same receiver for direct sunlight in clouds and air.
                    float ridgeLight=1;
                    if(useField && _RidgeReady>.5 && (shafts || sum>0))
                    {
                        float3 uvw=ridgeOrigin+ridgeDirection*(start+.5*stepLength);
                        float edge=.5-max(max(abs(uvw.x-.5),abs(uvw.y-.5)),abs(uvw.z-.5));
                        if(edge>0)
                        {
                            float light=SAMPLE_TEXTURE3D_LOD(_RidgeLight,sampler_LinearClamp,uvw,0).r;
                            ridgeLight=lerp(1,light,smoothstep(0,.035,edge));
                        }
                    }
                    // Clear air contributes even when cloud density is zero.
                    // The same depth-clipped cell and front-to-back attenuation
                    // keep rays behind opaque terrain and dense cloud out of view.
                    if (shafts)
                    {
                        float dist = start+.5*stepLength;
                        float3 p = beamOrigin + rayDir*dist;
                        float s=dot(p.xz,_BeamAxis.xy);
                        float u=dot(p.xz,float2(_BeamAxis.y,-_BeamAxis.x));
                        float v=p.y-s*_BeamAxis.z;
                        float3 uvw=float3((u+144.0)/288.0,(v+32.0)/96.0,(s+32.0)/320.0);
                        float fade=smoothstep(4.0,32.0,dist)*(1-smoothstep(130.0,220.0,dist))
                            *smoothstep(0.0,0.06,min(min(uvw.y,1.0-uvw.y),min(uvw.z,.5-abs(uvw.x-.5))));
                        if(fade>0)
                        {
                            float lit=SAMPLE_TEXTURE3D_LOD(_SunVisibility,sampler_SunVisibility,uvw,0).r;
                            float haze=exp(-max(p.y-24.0,0.0)*.035-dist*.006);
                            beamEnergy+=fade*transmittance*exp(-.5*sum/parts*stepLength)*lit*haze*stepLength*ridgeLight;
                        }
                    }
                    if (sum<=0) continue;
                    float density = sum/parts;
                    float distanceAlongRay = start + (parts>1 ? moment/sum : jitter)*stepLength;
                    float3 sampleOS = originOS + directionOS * distanceAlongRay;

                    float sunDepth = CloudOpticalDepth(sampleOS, lightDirOS, windOffset, lightSteps);
                    float sunTransmittance = exp(-sunDepth * _LightExtinction);
                    // A broader, less attenuated lobe approximates light scattered into the cloud interior.
                    float fill = _CloudBounce * max(0.0, sqrt(sunTransmittance) - sunTransmittance);
                    // Explicit scattering octaves replace the old ad-hoc bounce term.
                    if (_CloudLightingMode > 1.5) fill = 0;
                    if (powder)
                    {
                        // Artist comparison: a density-dependent powder response, strongest away from the sun.
                        float powderTerm = 2.0*(1.0-exp(-2.0*sunDepth*_LightExtinction));
                        sunTransmittance *= lerp(1.0,powderTerm,saturate(0.5-0.5*cosTheta));
                    }
                    if (useField)
                    {
                        float3 advectedOS = sampleOS - TransformWorldToObjectDir(
                            sin(windOffset+_CloudWindPhase.xyz)*8.0,false);
                        float4 field = SAMPLE_TEXTURE3D_LOD(_LightField,sampler_LightField,advectedOS+0.5,0);
                        // G is the broad, indirect incoming source. Its albedo is applied at this collision below.
                        fill = max(field.g,0.0);
                    }
                    float lighting = phase * sunTransmittance * ridgeLight + fill;
                    float sceneShadow = 1.0;
                    if (_SceneShadows > 0.5)
                    {
                        float3 sampleWS = originWS + rayDir * distanceAlongRay;
                        float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(sampleWS));
                        shadow = lerp(shadow, 1.0, GetMainLightShadowFade(sampleWS));
                        sceneShadow = shadow;
                        lighting *= shadow;
                    }
                    float3 ambient = _AmbientStrength;
                    if (_SkyFillStrength > 0.0)
                    {
                        // An upward trace approximates sky occlusion, without integrating the whole hemisphere.
                        float skyDepth = CloudOpticalDepth(sampleOS, skyDirOS, windOffset, skySteps);
                        ambient += skyColor * exp(-0.65 * skyDepth);
                    }
                    float3 sourceColor = _FogColor.rgb * (ambient + sunColor * lighting);
                    if (mieLighting) sourceColor *= scatteringRatio.x;
                    float stepTransmittance = exp(-density * stepLength);
                    float visibleWeight = transmittance * (1.0 - stepTransmittance);
                    cloudDistanceSum += visibleWeight * distanceAlongRay;
                    cloudDistanceWeight += visibleWeight;
                    accumulatedColor += visibleWeight * sourceColor;
                    if (multiScattering)
                    {
                        // Reuse the measured sun optical depth, but integrate each
                        // thinner effective medium on BOTH sun and view paths.
                        [unroll] for (int order=1; order<4; order++)
                        {
                            float localT = exp(-density * stepLength * extinctionScale[order]);
                            float sunT = exp(-sunDepth * _LightExtinction * extinctionScale[order]);
                            float3 incoming = sunColor * sceneShadow * octavePhase[order] * sunT;
                            accumulatedColor += _FogColor.rgb * incoming * scatteringRatio[order]
                                * multiViewTransmittance[order-1] * (1.0-localT);
                            multiViewTransmittance[order-1] *= localT;
                        }
                    }
                    transmittance *= stepTransmittance;
                    if (multiScattering ? multiViewTransmittance.z < 0.01 : transmittance < 0.01)
                        break;
                }

                float opacity = 1.0-transmittance;
                if (_AerialMode > 0.5 && cloudDistanceWeight > 1e-6)
                {
                    float distance = cloudDistanceSum/cloudDistanceWeight;
                    accumulatedColor = ApplyAerialPerspective(accumulatedColor,opacity,distance,rayDir,
                        originWS.y,_AerialDensity,_AerialExtinctionRGB.rgb,_AerialStart,_AerialScaleHeight,
                        _AerialHorizon.rgb,_AerialZenith.rgb,_AerialSunDirection.xyz,_AerialSunColor.rgb);
                }
                if (shafts)
                {
                    float aerosol=RelativeHenyeyGreenstein(cosTheta,.72);
                    accumulatedColor+=beamEnergy*_BeamStrength*.013*aerosol*sunColor;
                }
                return half4(accumulatedColor, opacity);
            }
            ENDHLSL
        }
    }
}
