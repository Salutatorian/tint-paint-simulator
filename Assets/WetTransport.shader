Shader "TINT/WetTransport"
{
    Properties
    {
        _MainTex ("Previous state", 2D) = "black" {}
        _Velocity ("Surface and return velocities", 2D) = "black" {}
        _Prediction ("Upwind estimate", 2D) = "black" {}
        _Across ("Other layer", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Velocity, _Prediction, _Across;
        float4 _MainTex_TexelSize, _Velocity_TexelSize;
        float4 _PatchA, _PatchB, _PatchC, _ShapeA, _ShapeB, _ShapeC;
        float4 _Step;   // dt, current drive, measured vertical forcing, turnover rate
        float4 _Drift;  // first two slosh modes, angular circulation, return flow
        float4 _Shear;  // two secondary modes, wall drag, residual motion
        float4 _Cells[12]; // moving circulation centres x,z, core radius^2, strength
        float _Layer;

        float2 confine(float2 p)
        {
            return p*min(1,.995*rsqrt(max(.00001,dot(p,p))));
        }
        float2 uvOf(float2 p){ return .5+.5*confine(p); }
        float2 turn(float2 x){ return float2(-x.y,x.x); }
        float2 speedAt(float2 p)
        {
            float4 flow=tex2D(_Velocity,uvOf(p));
            return lerp(flow.xy,flow.zw,_Layer);
        }
        // The same bent edges as the analytic pre-mix paint, in can space.
        float coverage(float2 p,float4 pool,float4 shape)
        {
            float2 q=p-pool.xy;
            float r=max(.006,pool.z),phase=pool.w;
            float a=dot(q,shape.xy)/(r*shape.z);
            float b=dot(q,float2(-shape.y,shape.x))*shape.z/r;
            b+=.128*sin(a*3.45+phase)+.05*sin(a*6.1+2.73*phase);
            a+=.069*sin(b*2.8+.74*phase);
            float rough=.048*sin(3.34*a+2.47*b+phase)+.031*sin(5.1*b-4.2*a+1.66*phase)+.011*sin(9*a+7*b);
            float d=pool.z*(1+rough)-length(float2(a,b))*r;
            float aa=.004+min(.012,.7*fwidth(d))+.019*_Layer;
            return smoothstep(-aa,aa,d)*saturate(pool.z*175);
        }
        float4 seed(v2f_img i):SV_Target
        {
            float2 p=i.uv*2-1;
            float a=coverage(p,_PatchA,_ShapeA);
            float b=coverage(p,_PatchB,_ShapeB);
            float c=coverage(p,_PatchC,_ShapeC);
            return float4(a*(1-b)*(1-c),b*(1-c),c,0);
        }

        // Two coupled velocity fields. Differentiating a streamfunction
        // multiplied by 1-r^2 gives a tangent velocity at the round wall.
        // Visco-inertial lag, diffusion and backtracing retain momentum.
        float4 momentum(v2f_img i):SV_Target
        {
            float2 p=confine(i.uv*2-1);
            float r2=dot(p,p),wall=1-r2;
            float2 slow=_Drift.xy;
            float2 stretch=float2(p.x*p.y,.5*(p.x*p.x-p.y*p.y));
            float bulk=dot(slow,p)+dot(_Shear.xy,stretch);
            float2 grad=slow+_Shear.x*p.yx+_Shear.y*float2(p.x,-p.y);
            float2 v=turn(wall*grad-2*p*(bulk+_Drift.z));
            float2 down=turn(wall*grad-2*p*(bulk-_Drift.w))*(-.71);
            [unroll] for(int n=0;n<12;n++)
            {
                float4 c=_Cells[n];
                float2 q=p-c.xy;
                float inv=rcp(dot(q,q)+c.z);
                float psi=c.w*c.z*inv;
                float2 eddy=turn(-2*psi*(p+q*(wall*inv)));
                v+=eddy;
                down+=eddy*((n%2==0)?-.72:.39);
            }
            float4 aim=float4(v,down)*(1-.52*smoothstep(.76,.999,r2));
            float4 prev=tex2D(_MainTex,i.uv);
            float2 dx=float2(_MainTex_TexelSize.x,0),dy=float2(0,abs(_MainTex_TexelSize.y));
            float4 mean=(tex2D(_MainTex,i.uv+dx)+tex2D(_MainTex,i.uv-dx)+
                         tex2D(_MainTex,i.uv+dy)+tex2D(_MainTex,i.uv-dy))*.25;
            float4 adv=float4(tex2D(_MainTex,uvOf(p-.23*_Step.x*prev.xy)).xy,
                              tex2D(_MainTex,uvOf(p-.23*_Step.x*prev.zw)).zw);
            float4 w=lerp(adv,mean,min(.33,_Step.x*14));
            w=lerp(w,aim,1-exp(-_Step.x*_Shear.z));
            float wd=smoothstep(.86,.996,r2);
            w.xy-=p*dot(p,w.xy)*wd;
            w.zw-=p*dot(p,w.zw)*wd;
            return clamp(w,-2.4,2.4);
        }
        // Midpoint backtrace followed by a bounded MacCormack correction.
        // The last channel travels with the parcel and stores the local
        // fraction of unresolved bulk mixing, rather than a movie clock.
        float4 predict(v2f_img i):SV_Target
        {
            float2 p=confine(i.uv*2-1);
            float2 halfStep=p-.5*_Step.x*speedAt(p);
            return tex2D(_MainTex,uvOf(p-_Step.x*speedAt(halfStep)));
        }
        float4 correct(v2f_img i):SV_Target
        {
            float2 p=confine(i.uv*2-1);
            float2 v=speedAt(p);
            float2 foot=uvOf(p-_Step.x*speedAt(p-.5*_Step.x*v));
            float2 ahead=uvOf(p+_Step.x*speedAt(p+.5*_Step.x*v));
            float4 upstream=tex2D(_Prediction,i.uv);
            float4 err=tex2D(_MainTex,i.uv)-tex2D(_Prediction,ahead);
            float2 h=abs(_MainTex_TexelSize.xy);
            float2 corner=(floor(foot/h-.5)+.5)*h;
            float4 a=tex2D(_MainTex,corner),b=tex2D(_MainTex,corner+float2(h.x,0));
            float4 c=tex2D(_MainTex,corner+float2(0,h.y)),d=tex2D(_MainTex,corner+h);
            float4 lo=min(min(a,b),min(c,d)),hi=max(max(a,b),max(c,d));
            float4 parcel=clamp(upstream+.48*err,lo,hi);
            float4 current=tex2D(_Velocity,foot);
            float slip=length(current.xy-current.zw);
            float2 cell=2*abs(_Velocity_TexelSize.xy);
            float2 du=(speedAt(p+float2(cell.x,0))-v)/cell.x;
            float2 dv=(speedAt(p+float2(0,cell.y))-v)/cell.y;
            float strain=saturate(length(float2(du.x-dv.y,du.y+dv.x))*.17);
            float overturn=saturate(.46*slip+.37*strain+.17*abs(_Step.z));
            float4 lower=tex2D(_Across,foot);
            float exchange=(.039+.66*overturn*overturn)*_Step.y;
            parcel=lerp(parcel,lower,1-exp(-exchange*_Step.x));
            float diffusion=_Step.x*(.21+.54*strain)*_Step.y;
            parcel=lerp(parcel,(a+b+c+d)*.25,diffusion);
            parcel.rgb=saturate(parcel.rgb);
            parcel.rgb/=max(1,dot(parcel.rgb,float3(1,1,1)));
            float work=.61+.66*overturn+.32*strain+.16*saturate(length(v));
            parcel.a=min(1.6,parcel.a+_Step.x*_Step.w*work);
            return parcel;
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment seed
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment momentum
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment predict
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment correct
            ENDCG
        }
    }
    Fallback Off
}
