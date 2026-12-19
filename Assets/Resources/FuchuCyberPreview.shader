Shader "Fuchu/Cyber Preview"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On ZTest LEqual Cull Back
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4x4 _WorldToField;
            float2 _PlayerXZ;
            struct V { float4 pos:SV_POSITION; float3 p:TEXCOORD0; float2 bary:TEXCOORD1; half4 tint:COLOR; };
            V Vert(float4 position:POSITION, float2 uv:TEXCOORD0, half4 tint:COLOR)
            {
                V o;
                float3 world = TransformObjectToWorld(position.xyz);
                o.pos = TransformWorldToHClip(world);
                o.p = mul(_WorldToField, float4(world,1)).xyz;
                o.bary = uv;
                o.tint = tint;
                return o;
            }
            float hash(float2 p)
            {
                float3 a = frac(p.xyx * float3(.1031,.103,.0973));
                a += dot(a,a.yzx+33.33);
                return frac((a.x+a.y)*a.z);
            }
            float2 grid(float2 uv)
            {
                float2 w = max(fwidth(uv),.0001);
                float2 d = abs(frac(uv+.5)-.5);
                return (1-smoothstep(.0,1.15,d/w))*(1-smoothstep(.25,.8,w));
            }
            half4 Frag(V i):SV_Target
            {
                float3 p=i.p;
                float3 n=abs(normalize(cross(ddx(p),ddy(p))));
                float2 uv=n.y>.72 ? p.xz : float2(n.x>n.z?p.z:p.x,p.y);
                float2 lines=grid(uv/float2(1.45,3.15));
                float2 fine=grid(uv/float2(.29,.63));
                float3 bary=float3(i.bary,1-i.bary.x-i.bary.y);
                float3 px=bary/max(fwidth(bary),.00001);
                float edge=min(px.x,min(px.y,px.z));
                float distanceXZ=length(p.xz-_PlayerXZ);
                float3 mint=float3(.045,1,.58);
                float3 blue=float3(.025,.42,1);
                float3 col=float3(.002,.014,.024);
                col+=lerp(blue,mint,.72)*(.78*exp2(-edge*1.65)+.14*exp2(-edge*.26));
                [branch] if (distanceXZ < 300)
                {
                    col+=mint*(lines.x*.28+lines.y*.21)*(1-smoothstep(265,300,distanceXZ));
                    [branch] if (distanceXZ < 100)
                    {
                        float seed=hash(float2(floor(uv.x/.29),17));
                        float phase=frac(uv.y/14-_Time.y*(.08+.16*seed)+seed*47);
                        float flow=pow(phase,9)*step(.69,seed);
                        float cell=hash(floor(uv/float2(.29,.63)));
                        float3 detail=float3(.002,.035,.032)*(cell*.6+seed*.4);
                        detail+=mint*(fine.y*.08+fine.x*(.09+flow*.9));
                        detail+=lerp(blue,mint,seed)*(flow*.36+step(.962,cell)*(.16+.12*sin(_Time.y+cell*250)));
                        detail+=float3(.45,1,.76)*fine.x*fine.y*step(.68,cell);
                        col+=detail*(1-smoothstep(85,100,distanceXZ));
                    }
                }
                // Preserve the brightness pattern while changing the entire light palette.
                float energy = max(col.g, col.b);
                float3 owned = i.tint.rgb * energy + .055 * energy * energy;
                col = lerp(col, owned, i.tint.a);
                return half4(col, lerp(.85, 1.0, saturate(energy)));
            }
            ENDHLSL
        }
    }
}
