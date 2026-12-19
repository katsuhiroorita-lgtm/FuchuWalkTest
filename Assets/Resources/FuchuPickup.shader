Shader "Fuchu/Pickup" {
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
 Pass {
 HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
 struct V {float4 pos:SV_POSITION; half3 tint:COLOR;};
 V Vert(float3 p:POSITION,float3 n:NORMAL,half4 color:COLOR){
    V o;
    float a=_Time.y*1.4;
    float2x2 rot=float2x2(cos(a),-sin(a),sin(a),cos(a));
    p.xz=mul(rot,p.xz);n.xz=mul(rot,n.xz);
    p.y+=.08*sin(a*2);
    o.pos=TransformObjectToHClip(p);
    half3 c=color.rgb;
    #ifndef UNITY_COLORSPACE_GAMMA
    c=SRGBToLinear(c);
    #endif
    o.tint=c*(.82+.32*dot(n,float3(.4,.8,.42)));
    return o;
 }
 half4 Frag(V i):SV_Target{return half4(i.tint,1);}
 ENDHLSL
 }
 }
}
