Shader "Fuchu/Streamed Wall Detail"
{
 Properties { _DetailTex("Detail",2D)="white"{} _OriginalTex("Original",2D)="white"{} }
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Geometry+5"}
 Pass {
 ZWrite Off ZTest Equal Blend DstColor Zero Cull Back
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 TEXTURE2D(_DetailTex); SAMPLER(sampler_DetailTex);
 TEXTURE2D(_OriginalTex); SAMPLER(sampler_OriginalTex);
 float4x4 _WorldToField;
 struct V { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float2 uv:TEXCOORD2; };
 V Vert(float4 p:POSITION,float3 n:NORMAL,float2 uv:TEXCOORD0) {V o; o.pos=TransformObjectToHClip(p.xyz);o.world=TransformObjectToWorld(p.xyz);o.normal=TransformObjectToWorldNormal(n);o.uv=uv;return o;}
 half4 Frag(V i):SV_Target {
 float3 n=normalize(mul((float3x3)_WorldToField,i.normal)); clip(0.4-abs(n.y));
 float3 p=mul(_WorldToField,float4(i.world,1)).xyz;
 float2 uv=(abs(n.x)>abs(n.z)?p.zy:p.xy)/4;
 half3 original=SAMPLE_TEXTURE2D(_OriginalTex,sampler_OriginalTex,i.uv).rgb;
 // Dark baked window pixels retain their original appearance; this is deliberately conservative.
 half mask=smoothstep(0.25,0.55,dot(original,half3(.2126,.7152,.0722)));
 half3 detail=SAMPLE_TEXTURE2D(_DetailTex,sampler_DetailTex,uv).rgb;
 return half4(lerp(half3(1,1,1),half3(.88,.88,.88)+detail*.12,mask),1);
 }
 ENDHLSL
 }
 }
}
