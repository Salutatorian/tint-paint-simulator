Shader "TINT/WetCoating"
{
    Properties
    {
        _Color("Wet color", Color) = (1,1,1,1)
        _Kind("Surface / Jet / Film", Float) = 0
        _Goal("Paint", Vector) = (0.06,0.4,0.4,1)
        _Pigment0("Dose A", Vector) = (0.1,0.12,0.45,1)
        _Pigment1("Dose B", Vector) = (0.1,0.45,0.4,1)
        _Pigment2("Dose C", Vector) = (0.8,0.42,0.03,1)
        _Pool0("Pool A", Vector) = (0,0,0,0)
        _Pool1("Pool B", Vector) = (0,0,0,0)
        _Pool2("Pool C", Vector) = (0,0,0,0)
        _Shape0("Flow A", Vector) = (1,0,1,0)
        _Shape1("Flow B", Vector) = (1,0,1,0)
        _Shape2("Flow C", Vector) = (1,0,1,0)
        _Inlet("Jet contact", Vector) = (0,0,.06,0)
        _Distribution("Advected pigments", 2D) = "black" {}
        _Carried("Transport active", Float) = 0
        _Motion("Mix / Momentum / Flow / Shake", Vector) = (0,0,0,0)
        _Card("Card contact", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float4 _Color, _Goal, _Pigment0, _Pigment1, _Pigment2;
            float4 _Pool0, _Pool1, _Pool2, _Motion, _Card;
            float4 _Shape0, _Shape1, _Shape2, _Inlet;
            sampler2D _Distribution;
            float _Kind,_Carried;
            struct inputData
            {
                float4 vertex:POSITION;
                float3 normal:NORMAL;
                float2 uv:TEXCOORD0;
            };
            struct v2f
            {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 normal:TEXCOORD1;
                float2 p:TEXCOORD2;
            };
            v2f vert(inputData v)
            {
                v2f o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.p=(v.uv-.5)/.498;
                return o;
            }
            float gauss(float x){return exp2(-1.4427*x*x);}
            // Each reflection is evaluated against the actual local surface
            // normal and the current camera, including on the bead and stream.
            float strip(float3 r,float3 aim,float3 tangent,float width,float span)
            {
                aim=normalize(aim);
                float3 across=normalize(cross(aim,tangent));
                float2 q=float2(dot(r,across),dot(r,cross(across,aim)));
                float2 aa=min(fwidth(q),_Kind>1.5?.16:.048)+float2(.006,.012);
                float2 band=1-smoothstep(float2(width,span)-aa,float2(width,span)+aa,abs(q));
                float coverage=width/max(width,.68*aa.x);
                return coverage*band.x*band.y*saturate(dot(aim,r)*3-2);
            }
            // Three overlapping pigment slicks that are displaced by the next
            // dose. Keep the boundary analytic even at the macro camera.
            void deposit(float2 p,float4 pool,float4 shape,float3 dye,inout float3 substrate,inout float2 grad)
            {
                float2 q=p-pool.xy;
                float r=max(.006,pool.z),phase=pool.w;
                float a=dot(q,shape.xy)/(r*shape.z);
                float b=dot(q,float2(-shape.y,shape.x))*shape.z/r;
                b+=.128*sin(a*3.45+phase)+.05*sin(a*6.1+2.73*phase);
                a+=.069*sin(b*2.8+.74*phase);
                float rough=.048*sin(3.34*a+2.47*b+phase)+.031*sin(5.1*b-4.2*a+1.66*phase)+.011*sin(9*a+7*b);
                float d=pool.z*(1+rough)-length(float2(a,b))*r;
                float aa=.0027+.0013*(1-shape.w)+min(.012,.7*fwidth(d));
                float coverage=smoothstep(-aa,aa,d)*saturate(pool.z*175);
                float lip=gauss((d-.007)/.013)*saturate(pool.z*100);
                grad+=q/max(.006,length(q))*lip*(.041+.039*shape.w);
                float vein=sin(7.4*a-4.7*b+phase+sin(3.5*b+phase));
                float body=1-.195*lip+.055*gauss((d-.019)/.02)+vein*(.022+.036*shape.w);
                float feather=gauss((d-.005)/.019)*.043;
                substrate=lerp(substrate,dye*body,coverage*(1-feather));
            }
            // The three colorants and mixing work are transported separately.
            // Sheared parcels tint a larger area as their pigment disperses.
            float3 carriedColor(float2 p,float fraction)
            {
                float4 ink=tex2D(_Distribution,.5+.5*p);
                float density=ink.r+ink.g+ink.b;
                float3 tint=(_Pigment0.rgb*ink.r+_Pigment1.rgb*ink.g+_Pigment2.rgb*ink.b)/max(.00001,density);
                float work=ink.a;
                float strength=21*smoothstep(.018,.6,work);
                float absorption=saturate(density*(1+strength)/(1+strength*density));
                absorption=lerp(absorption,smoothstep(.045,.91,absorption),.45);
                float3 cream=float3(.86,.815,.747);
                float3 local=lerp(cream,tint,absorption);
                float unresolved=1-smoothstep(.146,1.12,work);
                // Only the last fraction clears slow-moving material at the
                // wall. At rest both sizes resolve to the user's chosen color.
                unresolved*=1-smoothstep(.758,1,fraction);
                return lerp(_Goal.rgb,local,unresolved);
            }
            float4 frag(v2f i):SV_Target
            {
                float3 view=normalize(_WorldSpaceCameraPos.xyz-i.world);
                float3 n=normalize(i.normal);
                float3 pigment=_Color.rgb;
                float occlusion=1, sheen=0;
                if(_Kind>1.5)
                {
                    // Keep the loaded ridges readable as they become subpixel.
                    float roughness=length(fwidth(n));
                    n=normalize(lerp(n,normalize(i.normal+float3(0,.44,0)),smoothstep(.035,.24,roughness)));
                }
                if(_Kind<.5)
                {
                    float2 p=i.p;float radius=length(p);
                    float mix=_Motion.x,jet=_Motion.z;
                    float2 grad=0;
                    float initial=1-smoothstep(0,.12,mix);
                    if(mix>=1)
                        pigment=_Goal.rgb;
                    else if(_Carried>.5)
                        pigment=carriedColor(p,mix);
                    else
                    {
                        pigment=float3(.86,.815,.747);
                        deposit(p,_Pool0,_Shape0,_Pigment0.rgb,pigment,grad);
                        deposit(p,_Pool1,_Shape1,_Pigment1.rgb,pigment,grad);
                        deposit(p,_Pool2,_Shape2,_Pigment2.rgb,pigment,grad);
                        pigment=lerp(pigment,_Goal.rgb,smoothstep(.02,.995,mix));
                    }
                    n=normalize(n+float3(grad.x,0,-grad.y)*initial);
                    occlusion=(1-.31*smoothstep(.82,1,radius))*(1-.26*gauss((radius-.977)/.03));
                    occlusion*=1-.138*initial*gauss(radius/.43);
                    float throat=length(p-_Inlet.xy)/max(.012,_Inlet.z);
                    occlusion*=1-jet*.52*gauss(throat/1.14);
                    occlusion*=1-.11*_Motion.w*(.4+.6*radius);
                    occlusion*=1-_Card.z*.36*gauss(length(p-_Card.xy)/.24);
                }
                float v=saturate(dot(n,view));
                float3 r=reflect(-view,n);
                float3 key=normalize(float3(-.48,.83,-.42));
                float ndl=saturate(dot(key,n));
                float diffuse=.46+.45*ndl+.085*saturate(dot(n,normalize(float3(.61,.66,.42))));
                float fres=.035+.46*pow(1-v,4);
                // Soft ceiling strips and a lower side window. There is no
                // image reflection map. Sloping faces bend the light paths.
                float broad=strip(r,float3(-.27,.26,.935),float3(1,.19,0),.052,.32);
                float bright=strip(r,float3(-.27,.26,.935),float3(1,.19,0),.013,.256);
                float side=strip(r,float3(.51,.39,.76),float3(.58,-.39,0),.016,.175);
                float top=strip(r,float3(.04,.916,.4),float3(1,0,-.57),.022,.146);
                float spot=pow(saturate(dot(r,normalize(float3(-.38,.73,.56)))),135);
                float reflection=.14*broad+.56*bright+.38*side+.22*top+.42*spot;
                if(_Kind>.5&&_Kind<1.5)
                {
                    // Long narrow softboxes skim the viscous cylinder.
                    float3 right=normalize(cross(float3(0,1,0),view)+float3(.0001,0,0));
                    float s=dot(n,right);
                    float aa=min(.17,.55*fwidth(s));
                    float roll=1-smoothstep(.72,.98,abs(n.y));
                    reflection+=roll*(.11*gauss((s+.53)/.142)+.61*gauss((s+.575)/(.033+aa))+
                                     .29*gauss((s-.79)/(.046+aa)));
                    diffuse=.36+.61*ndl;
                }
                float ambient=(.024+.067*saturate(r.y))*(.36+fres);
                float3 color=pigment*occlusion*diffuse*(1-.61*fres);
                float reflected=reflection*(.83+fres);
                if(_Kind<.5)
                    reflected*=1-.695*smoothstep(.42,.88,dot(pigment,float3(.24,.64,.12)));
                if(_Kind>1.5) reflected*=.62;
                color+=(ambient+sheen+reflected)*float3(.992,.998,1)*lerp(.57,1,occlusion);
                return float4(color,1);
            }
            ENDCG
        }
    }
    Fallback "Standard"
}
