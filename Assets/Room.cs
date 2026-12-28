using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public sealed class Room
{
    readonly Transform root;
    readonly Dictionary<string,Material> finishes=new Dictionary<string,Material>();
    public Room(Transform parent){
        root=new GameObject("White lacquer studio").transform;
        root.SetParent(parent,false);
    }
    static Color Col(int hex){return new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255);}
    Material M(int color,float gloss,bool glow=false){
        string key=color+"."+gloss+"."+glow;
        if(finishes.TryGetValue(key,out var m))return m;
        m=new Material(Shader.Find(glow?"Unlit/Color":"Standard")){color=Col(color)};
        if(!glow){m.SetFloat("_Glossiness",gloss);m.SetFloat("_Metallic",0);}
        finishes.Add(key,m);return m;
    }
    GameObject Block(string n,float x,float y,float z,float w,float h,float d,int color,float gloss=.12f,bool cast=true,bool glow=false){
        var g=GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.Destroy(g.GetComponent<Collider>());g.name=n;
        g.transform.SetParent(root,false);
        g.transform.localPosition=new Vector3(x,y,z);
        g.transform.localScale=new Vector3(w,h,d);
        var renderer=g.GetComponent<Renderer>();
        renderer.sharedMaterial=M(color,gloss,glow);
        if(!cast)renderer.shadowCastingMode=ShadowCastingMode.Off;
        return g;
    }
    public Transform Shadow(string n,float x,float z,float w,float d,float density,float shape=2){
        var g=GameObject.CreatePrimitive(PrimitiveType.Quad);Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(root,false);g.name=n;
        var r=g.GetComponent<Renderer>();
        r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
        var mat=new Material(Shader.Find("TINT/SoftContact"));
        mat.color=new Color(.07f,.093f,.098f,density);mat.SetFloat("_Shape",shape);r.sharedMaterial=mat;
        g.transform.localScale=new Vector3(w,d,1);g.transform.rotation=Quaternion.Euler(90,0,0);
        g.transform.position=new Vector3(x,.0013f,z);return g.transform;
    }
    Light LightAt(string title,Vector3 p,Vector3 target,float power,int color,LightType kind){
        var go=new GameObject(title);go.transform.SetParent(root,false);go.transform.position=p;go.transform.LookAt(target);
        var l=go.AddComponent<Light>();l.type=kind;l.color=Col(color);l.intensity=power;l.range=5.2f;l.renderMode=LightRenderMode.ForcePixel;
        return l;
    }
    public void Build(){
        QualitySettings.antiAliasing=4;QualitySettings.pixelLightCount=5;QualitySettings.anisotropicFiltering=AnisotropicFiltering.Enable;
        QualitySettings.shadows=ShadowQuality.All;QualitySettings.shadowResolution=ShadowResolution.VeryHigh;
        QualitySettings.shadowDistance=9;QualitySettings.shadowCascades=2;
        QualitySettings.shadowProjection=ShadowProjection.StableFit;
        RenderSettings.fog=false;RenderSettings.skybox=null;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.619f,.648f,.687f);RenderSettings.ambientEquatorColor=new Color(.563f,.588f,.610f);
        RenderSettings.ambientGroundColor=new Color(.373f,.382f,.380f);
        RenderSettings.reflectionIntensity=.67f;
        const float side=2.62f, back=1.69f, front=-3.51f, center=-.91f, ceiling=3.12f;
        Block("Mineral floor",0,-.048f,center,5.34f,.095f,5.32f,0xCACECB,.16f,false);
        for(int i=-3;i<=3;i++)for(int j=-3;j<=3;j++){
            int shade=((17*i+81*j+42)&3);
            Block("Porcelain slab",i*.86f,-.009f,center+j*.86f,.8588f,.018f,.8588f,0xDCDEDB+0x010101*shade,.26f,false);
        }
        for(int s=-1;s<=1;s+=2){
            float end=(s==1?back:front);
            Block("Satin wall",0,ceiling*.5f,end+.041f*s,5.36f,ceiling+.03f,.082f,s==1?0xF1F1EC:0xE9EEED,.10f,false);
            Block("Side wall",s*(side+.041f),ceiling*.5f,center,.082f,ceiling+.03f,5.36f,0xF4F5F4,.11f,false);
            Block("Base rail",0,.043f,end-.010f*s,5.24f,.086f,.021f,0xC4CBC8,.39f,false);
            Block("Base rail",s*(side-.010f),.043f,center,.021f,.086f,5.20f,0xC4CBC8,.39f,false);
            Block("Rail inset",0,.092f,end-.003f*s,5.24f,.009f,.008f,0xA6B0AD,.12f,false);
            Block("Rail inset",s*(side-.003f),.092f,center,.008f,.009f,5.20f,0xA6B0AD,.12f,false);
            Block("Ceiling reveal",0,ceiling-.028f,end-.005f*s,5.24f,.028f,.014f,0xC0C7C4,.1f,false);
            Block("Ceiling reveal",s*(side-.005f),ceiling-.028f,center,.014f,.028f,5.20f,0xC0C7C4,.1f,false);
            Shadow("Wall contact",0,end,6.7f,.33f,.17f,6);Shadow("Wall contact",side*s,center,.33f,6.6f,.15f,6);
            for(int k=0;k<2;k++){
                float zz=.04f-1.95f*k,xx=1.14f*s;
                Block("Recessed light frame",xx,ceiling-.022f,zz,.49f,.044f,1.39f,0xCAD1CD,.34f,false);
                Block("Frosted diffuser",xx,ceiling-.049f,zz,.454f,.016f,1.35f,0xFFFDF5,.2f,false,true);
            }
        }
        Block("Ceiling",0,ceiling+.026f,center,5.34f,.055f,5.35f,0xF3F2EF,.07f,false);
        Block("Vent",1.75f,2.64f,back-.017f,.56f,.195f,.034f,0xE3E6E3,.25f,false);
        for(int i=0;i<9;i++)Block("Vent louvre",1.75f,2.565f+i*.018f,back-.036f,.49f,.008f,.008f,0xABB4AF,.15f,false);
        Shadow("Dispenser shadow",-.441f,0,1.07f,1.03f,.31f,2.7f);
        Shadow("Dispenser contact",-.441f,0,.79f,.87f,.51f,5);
        Shadow("Shaker shadow",.401f,0,1.11f,1.13f,.33f,2.7f);
        Shadow("Shaker contact",.401f,0,.85f,.88f,.54f,5);
        var key=LightAt("Window light",new Vector3(-1.59f,3.2f,-1.64f),new Vector3(0,.62f,0),.861f,0xFFFAF5,LightType.Directional);
        key.shadows=LightShadows.Soft;key.shadowStrength=.66f;key.shadowBias=.013f;key.shadowNormalBias=.19f;key.shadowNearPlane=.05f;
        LightAt("Broad fill",new Vector3(1.26f,2.83f,-.70f),Vector3.zero,1.03f,0xE1EFFD,LightType.Point);
        LightAt("Back wash",new Vector3(-1.68f,2.61f,.87f),Vector3.zero,.86f,0xFFF9EE,LightType.Point);
        LightAt("Counter bounce",new Vector3(-.29f,1.26f,-2.26f),Vector3.zero,.62f,0xFAFCFF,LightType.Point);
        var probe=new GameObject("Studio reflection").AddComponent<ReflectionProbe>();
        probe.transform.SetParent(root,false);probe.transform.position=new Vector3(0,1.45f,-1.1f);
        probe.boxProjection=true;probe.size=new Vector3(5.24f,3.13f,5.2f);
        probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        probe.resolution=128;probe.clearFlags=ReflectionProbeClearFlags.SolidColor;probe.backgroundColor=Color.white;
        probe.intensity=.55f;probe.RenderProbe();
    }
}
