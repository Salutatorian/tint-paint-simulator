Shader "TINT/SoftContact"
{
    Properties { _Color ("Shadow",Color) = (0.024,0.031,0.035,0.5) _Shape("Shape",Float)=2 }
    SubShader
    {
        Tags { "Queue"="Transparent-30" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct input { float4 pos:POSITION; float2 uv:TEXCOORD0;};
            struct value { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            fixed4 _Color;
            float _Shape;
            value vert(input p){value o;o.pos=UnityObjectToClipPos(p.pos);o.uv=abs(p.uv);return o;}
            fixed4 frag(value i):SV_Target{
                float2 d=abs(i.uv*2-1);
                float q=pow(d.x,_Shape)+pow(d.y,_Shape);
                float t=saturate(1-q);
                return fixed4(_Color.rgb,_Color.a*t*t);
            }
            ENDCG
        }
    }
}
