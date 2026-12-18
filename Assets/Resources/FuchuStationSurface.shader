Shader "Fuchu/Station Surface"
{
    Properties
    {
        _BaseMap("Original texture", 2D) = "white" {}
        _BaseColor("Original color", Color) = (1,1,1,1)
        _Metallic("Metallic", Range(0,1)) = 0
        _Smoothness("Smoothness", Range(0,1)) = 0.16
        _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Normal scale", Float) = 1
        _OcclusionMap("Occlusion", 2D) = "white" {}
        _OcclusionStrength("Occlusion strength", Float) = 1
        _EmissionMap("Emission", 2D) = "white" {}
        _EmissionColor("Emission color", Color) = (0,0,0,0)
        _SpecColor("Specular", Color) = (0.2,0.2,0.2,1)
        _Cutoff("Cutoff", Float) = 0.5
        _Cull("Cull", Float) = 2
        _Surface("Surface", Float) = 0
        _StationMap("Station texture", 2D) = "white" {}
        _RegistrationMap("Registration mask", 2D) = "black" {}
        _SidewalkMask("Sidewalk mask", 2D) = "black" {}
        [HideInInspector] _StationRect("Station rect", Vector) = (100,-280,160,140)
        [HideInInspector] _StationKind("Surface kind", Float) = 0
        [HideInInspector] _TileMeters("Tile metres", Float) = 6
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            TEXTURE2D(_StationMap); SAMPLER(sampler_StationMap);
            TEXTURE2D(_RegistrationMap); SAMPLER(sampler_RegistrationMap);
            TEXTURE2D(_SidewalkMask); SAMPLER(sampler_SidewalkMask);
            float4x4 _WorldToStation;
            float4 _StationRect;
            float _StationKind, _TileMeters;
            float MeadowHash(float2 cell)
            {
                float3 h = frac(cell.xyx * float3(.1031,.1030,.0973));
                h += dot(h, h.yzx + 33.33);
                return frac((h.x + h.y) * h.z);
            }
            float MeadowNoise(float2 p)
            {
                float2 cell = floor(p), t = frac(p);
                t = t*t*(3-2*t);
                return lerp(lerp(MeadowHash(cell), MeadowHash(cell+float2(1,0)), t.x),
                            lerp(MeadowHash(cell+float2(0,1)), MeadowHash(cell+1), t.x), t.y);
            }
            // Short tapered leaves, with pixel-footprint filtering at grazing angles.
            float Leaves(float2 p, float footprint)
            {
                float seed = MeadowHash(floor(p));
                float2 q = frac(p)-.5;
                q.x += q.y*(seed-.5)*1.45;
                float d = max(abs(q.x)-(.075-.12*q.y), abs(q.y)-.38);
                return (1-smoothstep(-.01, .02+footprint, d))*(seed-.28);
            }
            half3 Meadow(float2 p)
            {
                float pixel = max(length(ddx(p)), length(ddy(p)));
                float patchMix = .6*MeadowNoise(p*.23)+.4*MeadowNoise(p*1.31);
                half3 grass = lerp(half3(.045,.105,.035), half3(.215,.305,.082), patchMix);
                float grain = MeadowNoise(p*14)-.5;
                grass *= 1 + grain*.65*(1-smoothstep(.025,.14,pixel));
                float2 rotated = float2(.8*p.x+.6*p.y, -.6*p.x+.8*p.y);
                float leaves = Leaves(p*float2(26,9),pixel*13)
                             + Leaves(rotated*float2(35,12)+.37,pixel*17);
                return grass*(1+leaves*.85*(1-smoothstep(.006,.035,pixel)));
            }
            void StationSurface(float2 uv, float3 world, float3 normal, out SurfaceData surface)
            {
                InitializeStandardLitSurfaceData(uv, surface);
                float3 p = mul(_WorldToStation, float4(world,1)).xyz;
                float2 areaUV = (p.xz - _StationRect.xy) / _StationRect.zw;
                float inside = step(0,areaUV.x)*step(areaUV.x,1)*step(0,areaUV.y)*step(areaUV.y,1);
                if (_StationKind > 0.5 && _StationKind < 1.5)
                {
                    surface.albedo = Meadow(p.xz);
                    surface.smoothness = .06;
                    inside *= SAMPLE_TEXTURE2D(_SidewalkMask,sampler_SidewalkMask,areaUV).r;
                }
                if (inside <= 0) return;
                float3 n = normalize(mul((float3x3)_WorldToStation, normal));
                float2 tileUV = p.xz / _TileMeters;
                if (_StationKind > 1.5)
                {
                    tileUV = (abs(n.x)>abs(n.z) ? p.zy : p.xy) / _TileMeters;
                    inside *= 1-step(0.4,abs(n.y)); // Roofs remain unchanged.
                }
                half3 albedo = SAMPLE_TEXTURE2D(_StationMap,sampler_StationMap,tileUV).rgb;
                surface.albedo = lerp(surface.albedo,albedo,inside);
                surface.smoothness = lerp(surface.smoothness,0.16,inside);
                // Registration appears in a few widely spaced strips, at a fraction of gameplay emission.
                float strip = 1-step(1.0, fmod(abs(p.x + p.z),32.0));
                half mark = SAMPLE_TEXTURE2D(_RegistrationMap,sampler_RegistrationMap,tileUV).r;
                surface.emission += half3(0.082,0.157,0.185)*mark*strip*inside;
            }
            #define InitializeStandardLitSurfaceData(uv,surface) StationSurface(uv,input.positionWS,input.normalWS,surface)
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Universal Render Pipeline/Lit"
}
