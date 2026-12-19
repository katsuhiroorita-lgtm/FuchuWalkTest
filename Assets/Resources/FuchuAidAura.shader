Shader "Fuchu/Aid Aura" {
 Properties { [MainColor] _Color("Color",Color)=(1,1,1,1) }
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10"}
 Pass {
 ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 half4 _Color;
 struct V {float4 pos:SV_POSITION; float2 uv:TEXCOORD0;};
 V Vert(float3 p:POSITION,float2 uv:TEXCOORD0){
    V o;o.uv=uv;
    p.xz*=.88+.22*uv.y+.04*sin(_Time.y*5+uv.x*25.13);
    o.pos=TransformObjectToHClip(p);return o;
 }
 half4 Frag(V i):SV_Target{
    float h=i.uv.y;
    float lane=i.uv.x*32;
    float seed=frac(sin(floor(lane)*78.23)*4375.4);
    float pulse=frac(_Time.y*(.7+seed*.55)+seed*6-h*.94);
    float ray=(1-smoothstep(.08,.32,abs(frac(lane)-.5)))*(1-smoothstep(.01,.4,pulse));
    float ring=1-smoothstep(.01,.04,abs(h-.05));
    float alpha=saturate((.38+ray*1.8)*(1-h)*(1-h)+ring*.58);
    return half4(_Color.rgb*(1+ray)+.19*ring,alpha);
 }
 ENDHLSL
 }
 }
}
