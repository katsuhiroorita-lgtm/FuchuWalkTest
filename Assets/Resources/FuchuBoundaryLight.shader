Shader "Fuchu/Boundary Light"
{
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+50" "RenderType"="Transparent"}
 Pass {
 Cull Off ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct V {float4 position:SV_POSITION;float3 world:TEXCOORD0;};
 V Vert(float4 p:POSITION){V o;o.position=TransformObjectToHClip(p.xyz);o.world=TransformObjectToWorld(p.xyz);return o;}
 half4 Frag(V i):SV_Target {
 float distanceToCamera=distance(i.world,_WorldSpaceCameraPos);
 float near=1-smoothstep(60,650,distanceToCamera);
 float lightBand=1-smoothstep(.015,.06,abs(frac(i.world.y/12)-.5));
 float pulse=.96+.04*sin(_Time.y*1.4);
 return half4(1,1,1,(.035+.16*near+.07*lightBand*near)*pulse);
 }
 ENDHLSL
 }
 }
}

