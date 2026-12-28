using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// All dimensions are in metres. The two builds share the shop drawing's
// front elevations (X right, Y up). P converts its depth to Unity's -Z.
public sealed class Rig : MonoBehaviour
{
    public Transform vessel, cover, monitor;
    const float LeftX=-.441f, RightX=.401f, RimShelf=-.941f, ShelfTop=.526f;
    const double PI=Math.PI;
    static readonly Vector3 Front=Vector3.back, Up=Vector3.up;
    double origin;
    bool largePail=true;
    Transform metalTin, plasticPail, metalCap, plasticCap, rackShift, workLift, pedestalHeight;
    Transform carriageShift, padShift, hinge, bridge;
    Color32 selected = new Color32(35,132,126,255);
    readonly List<UnityEngine.Object> owned=new List<UnityEngine.Object>();
    T Own<T>(T x) where T:UnityEngine.Object { owned.Add(x);return x; }
    void OnDestroy(){ foreach(var asset in owned) if(asset!=null)Destroy(asset); }
    Vector3 P(double x,double y,double depth){return new Vector3((float)(x+origin),(float)y,(float)-depth);}
    static Color32 RGB(int c){return new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255);}

    // Each rigid assembly is batched by surface finish. Colour is sampled
    // from the centre of a single swatch in a shared point-filtered atlas.
    sealed class Batch
    {
        public readonly List<Vector3> points=new List<Vector3>(), normals=new List<Vector3>();
        public readonly List<Vector2> uv=new List<Vector2>();
        public readonly List<int> indices=new List<int>();
        public Vector2 tone;
        public void V(Vector3 p,Vector3 n){points.Add(p); normals.Add(n); uv.Add(tone);}
        public void Tri(int i,int j,int k,Vector3 normal){
            Vector3 a=points[i], area=Vector3.Cross(points[j]-a,points[k]-a);
            float dot=Vector3.Dot(area,normal);
            if(dot==0)return;
            indices.Add(i);indices.Add(dot>0?j:k);indices.Add(dot>0?k:j);
        }
    }
    readonly Dictionary<int,Batch> batches=new Dictionary<int,Batch>();
    readonly Dictionary<int,Vector2> colors=new Dictionary<int,Vector2>();
    readonly Material[] finishes=new Material[6];
    Texture2D atlas;
    void Finish(int i,string title,float metal,float gloss)
    {
        var m=Own(new Material(Shader.Find("Standard")){name=title,mainTexture=atlas,color=Color.white});
        m.SetFloat("_Metallic",metal);m.SetFloat("_Glossiness",gloss);
        m.SetFloat("_GlossMapScale",gloss); finishes[i]=m;
    }
    Batch Mesh(int hex,int gloss=0,bool pc=false)
    {
        if(!batches.TryGetValue(gloss,out var m))batches.Add(gloss,m=new Batch());
        if(!colors.TryGetValue(hex,out m.tone)){
            int i=colors.Count;
            atlas.SetPixel(i,0,RGB(hex)); m.tone=new Vector2((i+.5f)/atlas.width,.5f);colors.Add(hex,m.tone);
        }
        return m;
    }
    static Transform Node(string title, Transform parent){
        var t=new GameObject(title).transform; t.SetParent(parent,false);return t;
    }
    static void Hitbox(Transform target,Vector3 center,Vector3 size){
        var box=target.gameObject.AddComponent<BoxCollider>();box.center=center;box.size=size;
    }
    void Mount(Transform t, Mesh mesh, Material material, bool shadow=true){
        t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=t.gameObject.AddComponent<MeshRenderer>(); renderer.sharedMaterial=material;
        renderer.receiveShadows=shadow;
        renderer.shadowCastingMode=shadow?ShadowCastingMode.On:ShadowCastingMode.Off;
    }
    Transform Make(string title, Transform parent, Action fabricate)
    {
        origin=0;batches.Clear();
        var g=Node(title,parent);fabricate();
        foreach(var kv in batches){
            var b=kv.Value; Material finish=finishes[kv.Key];
            var geom=Own(new UnityEngine.Mesh{name=title+" / "+finish.name});
            if(b.points.Count>65534)geom.indexFormat=IndexFormat.UInt32;
            geom.SetVertices(b.points);geom.SetNormals(b.normals);geom.SetUVs(0,b.uv);
            geom.SetTriangles(b.indices,0,true);geom.UploadMeshData(true);
            Mount(Node(finish.name,g),geom,finish,kv.Key!=5);
        }
        origin=0;batches.Clear();return g;
    }
    static void Strip(Batch m,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 n1,Vector3 n2){
        int i=m.points.Count; m.V(a,n1);m.V(b,n2);m.V(c,n2);m.V(d,n1);
        m.Tri(i,i+1,i+2,n2);m.Tri(i,i+2,i+3,n1);
    }
    static void Face(Batch m,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 n){Strip(m,a,b,c,d,n,n);}
    static void Triangle(Batch m,Vector3 a,Vector3 b,Vector3 c,Vector3 n){
        int i=m.points.Count;m.V(a,n);m.V(b,n);m.V(c,n);m.Tri(i,i+1,i+2,n);
    }
    void Box(double x,double y,double z,double w,double h,double d,int hex,int gloss=0,bool pc=false)
    {
        var m=Mesh(hex,gloss,pc);
        Vector3 a=P(x-w/2,y-h/2,z+d/2),r=Vector3.right*(float)w,u=Up*(float)h,t=-Front*(float)d;
        Vector3 b=a+r,c=a+r+u,k=a+u;
        Face(m,a,b,c,k,Front); Face(m,a+t,b+t,c+t,k+t,-Front);
        Face(m,a,a+t,k+t,k,Vector3.left); Face(m,b,b+t,c+t,c,Vector3.right);
        Face(m,k,c,c+t,k+t,Up); Face(m,a,b,b+t,a+t,-Up);
    }
    void Rounded(double x,double y,double z,double w,double h,double d,double radius,int hex,int gloss=0,bool pc=false)
    {
        var m=Mesh(hex,gloss,pc); int count=radius>=.02?9:4;
        double r=Math.Min(Math.Min(w,d)/2,radius);
        Vector3 center=P(x,y,z),half=Up*(float)(h*.5);
        Vector3 prev=Vector3.zero,last=Vector3.zero;
        for(int i=0;i<=4*(count+1);i++){
            int side=i/(count+1)%4; double a=(side+i%(count+1)/(double)count)*PI*.5;
            var n=new Vector3((float)Math.Cos(a),0,(float)-Math.Sin(a));
            var pt=P(x+(side==0||side==3?1:-1)*(w*.5-r),y,z+(side<2?1:-1)*(d*.5-r))+n*(float)r;
            if(i!=0){
                Strip(m,prev-half,pt-half,pt+half,prev+half,last,n);
                Triangle(m,center+half,prev+half,pt+half,Up);
                Triangle(m,center-half,prev-half,pt-half,-Up);
            }
            prev=pt;last=n;
        }
    }
    void Rod(Vector3 a,Vector3 b,double r,int hex,int gloss=1,int pieces=16,double tip=0,bool pc=false)
    {
        if(tip==0)tip=r;
        Batch m=Mesh(hex,gloss,pc);Vector3 axis=(b-a).normalized;
        Vector3 u=Vector3.Cross(axis,Math.Abs(axis.y)>.8?Front:Up).normalized;
        Vector3 v=Vector3.Cross(axis,u),prev=u,slope=axis*(float)((r-tip)/(b-a).magnitude);
        for(int j=1;j<=pieces;j++){
            double theta=j*(2*PI/pieces);
            Vector3 next=u*(float)Math.Cos(theta)+v*(float)Math.Sin(theta);
            Vector3 a0=a+prev*(float)r,a1=a+next*(float)r,b0=b+prev*(float)tip,b1=b+next*(float)tip;
            Strip(m,a0,a1,b1,b0,(prev+slope).normalized,(next+slope).normalized);
            Triangle(m,b,b0,b1,axis);Triangle(m,a,a1,a0,-axis);prev=next;
        }
    }
    void Wire(Vector3 a,Vector3 b,Vector3 c,Vector3 d,double r,int hex)
    {
        Vector3 prev=a;
        for(int i=1;i<=26;i++){
            float s=i/26f,t=1-s;
            Vector3 p=a+(b-a)*(3*t*t*s)+(c-a)*(3*t*s*s)+(d-a)*(s*s*s);
            Rod(prev,p,r,hex,hex==0x777D7D?3:0,8);prev=p;
        }
    }
    // Open revolved profiles. The path wraps back down the inside after
    // crossing the lip, leaving the centre clear for the live paint.
    int Enamel(int hex,double gloss,bool chrome=false){return hex|((chrome?3:gloss>40?4:1)<<24);}
    void Turned(int finish,double scale,params double[] profile)
    {
        var m=Mesh(finish&0xFFFFFF,finish>>24);
        int segments=scale>.1?112:96;
        for(int k=2;k<profile.Length;k+=2){
            double r0=profile[k-2],y0=profile[k-1],r1=profile[k],y1=profile[k+1];
            double dr=r1-r0,dh=y1-y0;
            if(dr==0&&dh==0)continue;
            double inv=1/Math.Sqrt(dr*dr+dh*dh);
            Vector3 a=P(r0,y0,0),b=P(r1,y1,0),n=new Vector3((float)(dh*inv),(float)(-dr*inv),0);
            for(int j=1;j<=segments;j++){
                double angle=2*PI*j/segments,x=Math.Cos(angle),z=Math.Sin(angle);
                Vector3 n1=new Vector3((float)(x*dh*inv),(float)(-dr*inv),(float)(-z*dh*inv));
                Vector3 a1=P(r0*x,y0,r0*z),b1=P(r1*x,y1,r1*z);
                Strip(m,a,a1,b1,b,n,n1);a=a1;b=b1;n=n1;
            }
        }
    }


    public void Build()
    {
        if(vessel!=null)return;
        atlas=Own(new Texture2D(256,1,TextureFormat.RGBA32,false,false){
            filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,name="Counter / stock colours"});
        Finish(0,"Rubber",.015f,.21f); Finish(1,"Powder coat",.046f,.38f);
        Finish(2,"Brushed alloy",.48f,.52f); Finish(3,"Rolled steel",.74f,.71f);
        Finish(4,"Satin enamel",.024f,.53f);
        var clear=Shader.Find("Legacy Shaders/Transparent/Diffuse");
        if(clear!=null)finishes[5]=Own(new Material(clear){name="Safety glass",color=new Color(.56f,.74f,.76f,.138f)});
        var dispenser=Make("Soruda / dispenser",transform,Soruda);
        var mixer=Make("Harbil / shaker",transform,Harbil);
        Hitbox(dispenser,new Vector3(LeftX,.57f,0),new Vector3(.616f,1.14f,.662f));
        Hitbox(mixer,new Vector3(RightX,.58f,0),new Vector3(.710f,1.16f,.710f));
        // Raised support shelf for the loose cap, outside the nozzle path.
        var shelf=Make("Cap rest",transform,delegate {
            Rounded(RimShelf,ShelfTop-.012,.206,.355,.020,.352,.014,0xAFB5B4,2);
            Rounded(RimShelf,ShelfTop-.001,.206,.341,.002,.335,.009,0x4A5454);
            Box(-.761,.489,.206,.033,.077,.284,0x777F7F,1);
            for(int i=-1;i<=1;i+=2)
            {
                Rod(P(-.746,.354,.206+i*.087),P(-1.016,.506,.206+i*.087),.011,0x868E8C,2);
                Screw(-.765,.477,.348);
            }
        });
        rackShift=Make("Retractable loading tray",transform,delegate {
            Rounded(0,-.010,0,.331,.014,.368,.008,0x616667,2);
            Rounded(0,-.0015,0,.334,.003,.368,.008,0xB9B8B5,2);
            Box(0,-.009,.183,.324,.013,.004,0xDDDCD6,2);
            Box(0,-.009,.1852,.098,.005,.001,0x676E6A);

        });
        workLift=Make("Sample counter",transform,delegate {
            Rounded(-.152,-.029,.85,.756,.026,.414,.031,0x778685,2);
            Rounded(-.152,-.008,.85,.761,.016,.419,.033,0x778584,1);
            Rounded(-.152,-.043,.85,.726,.006,.389,.027,0x293634,1);
            Box(-.152,-.024,1.057,.666,.004,.001,0x006865);


        });
        pedestalHeight=Make("Lift cylinders",transform,delegate {
            Rounded(-.152,.014,.850,.591,.028,.301,.058,0x687573,1);
            Rounded(-.152,.033,.850,.547,.015,.264,.043,0xACB0B0,2);
            for(int sign=-1;sign<=1;sign+=2)
            {
                double at=-.152+sign*.211;
                Rounded(at,.259,.85,.083,.47,.113,.014,0x959E9B,2);
                Rounded(at,.491,.85,.088,.019,.118,.018,0x32403E,1);
                Rounded(at,.594,.85,.056,.207,.086,.012,0xC0C7C5,2);
            }
        });
        Hitbox(shelf,new Vector3(RimShelf,.504f,-.206f),new Vector3(.35f,.05f,.35f));
        bridge=Make("Shaker approach slide",transform,delegate {
            Rounded(0,-.0015,0,.306,.003,.274,.008,0xA7B0B0,2);
            for(int sign=-1;sign<=1;sign+=2)Box(sign*.119,-.0035,0,.013,.001,.272,0x556061,2);
        });
        carriageShift=Make("Orbital carriage",transform,ShakerCarriage);
        padShift=Make("Floating pressure plate",carriageShift,PressurePlate);
        hinge=Node("Interlock hinge",transform);
        hinge.localPosition=new Vector3(RightX+.218f,.638f,-.349f);
        Make("Sliding catch and guard",hinge,DoorParts).localPosition=-hinge.localPosition;
        vessel=Node("Paint",transform); cover=Node("Lid",transform);
        metalTin=Make("Steel tin",vessel,()=>MakeVessel(false));
        plasticPail=Make("Five gallon pail",vessel,()=>MakeVessel(true));
        metalCap=Make("Press lid",cover,()=>MakeCap(false));
        plasticCap=Make("Snap lid",cover,()=>MakeCap(true));
        atlas.Apply(false,true);
        BuildScreen();SetContainer(true);
    }
    void Glass(){
        if(finishes[5]!=null){
            var m=Mesh(0xFFFFFF,5);
            Vector3 a=P(-.207,.342,.344),b=P(.207,.342,.344),c=P(.207,.91,.344),d=P(-.207,.91,.344);
            Face(m,a,b,c,d,Front); Face(m,d,c,b,a,-Front);
        }
    }
    public void SetContainer(bool large)
    {
        largePail=large;
        // Never replace vessel or cover. The fluid system owns their other children.
        plasticPail.gameObject.SetActive(large);plasticCap.gameObject.SetActive(large);
        metalTin.gameObject.SetActive(!large);metalCap.gameObject.SetActive(!large);
        PoseHardware(new Vector3(LeftX,large?.096f:.226f,-.152f),0,0,0,0,0);
        RefreshScreen();
    }
    static float Ease(float v){v=Mathf.Clamp01(v);return v*v*(3-2*v);}
    public void PoseHardware(Vector3 bottom,float lid,float door,float clamp,float dx,float dy)
    {
        float h=largePail?.370f:.195f;
        vessel.localPosition=bottom;
        float extension=Mathf.Clamp(-bottom.z-.152f,0,.213f)*Mathf.Clamp01(1-Mathf.Abs(bottom.x-LeftX)/.22f);
        rackShift.localPosition=new Vector3(LeftX,largePail?.096f:.226f,-.152f-extension);
        // The lowered sample cart receives the bucket from the dispenser
        // drawer. Its telescoping columns lift it to the shaker deck, then
        // to the working counter. Remain parked while the motor is running.
        bool parked=bottom.x>.12f && bottom.z>-.649f;
        float side=parked?RightX:bottom.x;
        float level=parked?.379f:bottom.y;
        float depth=Mathf.Min(-.65f,bottom.z);
        // Wait for the safety door to pass before opening the side leaves.
        float extend=Ease(((-depth-.65f)*5-.73f)/.27f);
        float sw=Mathf.Lerp(.40f,1,extend),sd=Mathf.Lerp(.48f,1,extend);
        float centerX=side+.152f*sw*(1-extend),centerZ=depth+.85f*sd;
        workLift.localPosition=new Vector3(centerX,level,centerZ);
        workLift.localScale=new Vector3(sw,1,sd);
        pedestalHeight.localPosition=new Vector3(centerX,0,centerZ);
        pedestalHeight.localScale=new Vector3(sw,Mathf.Max(.025f,(level-.046f)/.694f),sd);
        float slide=Ease((door-.68f)/.20f);
        bridge.localPosition=new Vector3(RightX,.348f+.031f*Ease((door-.88f)/.12f),-.1355f-.276f*slide);
        carriageShift.localPosition=new Vector3(RightX+dx,.379f+dy,-.095f);
        padShift.localPosition=Up*Mathf.Lerp(.472f,h+.006f,clamp);
        hinge.localRotation=Quaternion.Euler(0,-100*Mathf.Clamp01(door),0);
        float seat=bottom.y+h+.006f;
        bool bench=bottom.y>.55f;
        if(!bench && bottom.x<-.2f && bottom.z>-.52f)lid=0;
        float u=Mathf.Clamp01(lid);
        if(u>=1){
            cover.localRotation=Quaternion.identity;
            cover.localPosition=new Vector3(bottom.x,seat,bottom.z);
        }else{
            float x=bench?-.332f:RimShelf,z=bench?-.850f:-.206f;
            float y=(bench?.740f:ShelfTop)+(largePail?.017f:.008f);
            float rise=Ease(u/.37f),lower=Ease((u-.76f)/.24f);
            float cross=Ease((u-.36f)/.407f), approach=Ease((u-.072f)/.29f);
            float crest=Mathf.Max(y+.069f,seat+.084f);
            cover.localPosition=new Vector3(Mathf.Lerp(x,bottom.x,cross),y+(crest-y)*rise-(crest-seat)*lower,Mathf.Lerp(z,bottom.z,approach));
            cover.localRotation=Quaternion.Euler(0,0,(-16+4*Mathf.Sin(2*Mathf.PI*u))*rise*(1-lower));
        }
    }


    // Compact 5x7 display firmware. No OS fonts or external images.
    const string Keys=" ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789#-/.";
    static readonly string[] Glyph={
        "00000000000000","0E11111F111111","1E11111E11111E","0F10101010100F",
        "1E11111111111E","1F10101E10101F","1F10101E101010","0F10101711110F",
        "1111111F111111","1F04040404041F","0702020212120C","11121418141211",
        "1010101010101F","111B1515111111","11191513111111","0E11111111110E",
        "1E11111E101010","0E11111115120D","1E11111E141211","0F10100E01011E",
        "1F040404040404","1111111111110E","11111111110A04","11111115151B11",
        "11110A040A1111","11110A04040404","1F01020408101F",
        "0E11131519110E","040C040404040E","0E11010204081F","1E01010E01011E",
        "02060A121F0202","1F101E0101110E","0608101E11110E","1F010204080808",
        "0E11110E11110E","0E11110F01020C","0A0A1F0A1F0A0A","0000001F000000",
        "01010204081010","00000000000606"
    };
    static void Ink(string word,Action<int,int,int> draw){
        for(int i=0;i<word.Length;i++){
            int index=Keys.IndexOf(word[i]);if(index<=0)continue;
            string data=Glyph[index];
            for(int y=0;y<7;y++){
                int row=Convert.ToInt32(data.Substring(y*2,2),16);
                int start=-1;
                for(int k=0;k<=5;k++){
                    if((row&(32>>k+1))!=0){if(start<0)start=k;}
                    else if(start>=0){draw(6*i+start,y,k-start);start=-1;}
                }
            }
        }
    }
    void Stamp(string word,double x,double y,double depth,double w,int hex){
        double step=w/(6*word.Length-1);var m=Mesh(hex);
        Ink(word,(a,b,count)=>{
            double l=x-w*.5+a*step,r=l+count*step,t=y+(3.5-b)*step;
            Face(m,P(l,t,depth),P(r,t,depth),P(r,t-step,depth),P(l,t-step,depth),Front);
        });
    }
    public static readonly Color32[] Palette={
        RGB(0x952D37),RGB(0xDE655E),RGB(0xDE8059),RGB(0xF0B94E),RGB(0xA9B573),RGB(0x488968),
        RGB(0x18716D),RGB(0x74BFB3),RGB(0x86B7D3),RGB(0x325587),RGB(0x66568D),RGB(0xAB779E),
        RGB(0xEFE8D9),RGB(0xD4BBA2),RGB(0xB58059),RGB(0x8F9C9B),RGB(0x55595E),RGB(0x232A2F)
    };
    const int W=1000,H=592;
    Texture2D screen;
    Color32[] pixels=new Color32[W*H];
    void BuildScreen(){
        monitor=Node("Colour terminal",transform);
        monitor.localPosition=new Vector3(LeftX,1.38f,-.284f);
        Hitbox(monitor,new Vector3(0,0,.002f),new Vector3(.420f,.249f,.004f));
        screen=Own(new Texture2D(W,H,TextureFormat.RGBA32,true,false){
            name="Live terminal",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,anisoLevel=4});
        var shader=Shader.Find("Unlit/Texture");
        var mat=Own(new Material(shader!=null?shader:Shader.Find("Standard")){mainTexture=screen,name="LCD"});
        if(shader==null){
            mat.color=new Color(.18f,.18f,.18f);
            mat.SetTexture("_EmissionMap",screen);mat.SetColor("_EmissionColor",Color.white*.90f);
            mat.EnableKeyword("_EMISSION");
        }
        var mesh=Own(new UnityEngine.Mesh{name="Display"});
        mesh.vertices=new[]{new Vector3(-.21f,-.1245f),new Vector3(-.21f,.1245f),new Vector3(.21f,.1245f),new Vector3(.21f,-.1245f)};
        mesh.uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
        mesh.normals=new[]{Front,Front,Front,Front};
        mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateBounds();
        Mount(monitor,mesh,mat,false);
    }
    static RectInt Control(int i){
        if(i<18)return new RectInt(35+106*(i%6),169+131*(i/6),96,119);
        switch(i){
            case 18:return new RectInt(638,20,151,61);
            case 19:return new RectInt(801,20,162,61);
            case 20:return new RectInt(706,393,257,68);
            default:return new RectInt(706,476,257,74);
        }
    }
    public int MonitorChoice(Vector2 uv){
        var p=new Vector2Int(Mathf.FloorToInt(uv.x*W),Mathf.FloorToInt((1f-uv.y)*H));
        for(int i=0;i<=21;i++)if(Control(i).Contains(p))return i;
        return -1;
    }
    void Fill(int x,int y,int w,int h,Color32 c){
        for(int row=y;row<y+h;row++){
            int at=(H-1-row)*W+x;
            for(int j=0;j<w;j++)pixels[at+j]=c;
        }
    }
    void Type(string text,int x,int y,int scale,int rgb){
        Color32 c=RGB(rgb);
        Ink(text,(a,b,n)=>Fill(x+a*scale,y+b*scale,n*scale,scale,c));
    }
    void Button(int item,string text,bool active){
        var r=Control(item); const int sc=4;
        Fill(r.x,r.y,r.width,r.height,RGB(active?0x08776D:0xD6E1E1));
        Type(text,r.x+(r.width-(text.Length*6-1)*sc)/2,r.y+(r.height-7*sc)/2,sc,active?0xFFFFFF:0x17312E);
    }
    public void SetColor(Color c){
        Color32 value=c;
        if(selected.Equals(value))return;
        selected=value;RefreshScreen();
    }
    public void PreviewCapacity(bool large){RefreshScreen(large);}
    void RefreshScreen(bool? pending=null){
        if(screen==null)return;
        Fill(0,0,W,H,RGB(0xF4F5F2)); Fill(0,0,W,100,RGB(0x192F30));
        Type("TINT",35,26,7,0xFFFFFF);Type("DISPENSER",247,40,3,0x9EDACD);
        Button(18,"5 GAL",pending??largePail);Button(19,"1 GAL",!(pending??largePail));
        Type("CHOOSE A COLOR",35,127,3,0x293E3F);Type("SELECTED",706,127,3,0x293E3F);
        for(int i=0;i<Palette.Length;i++){
            var r=Control(i);
            if(selected.Equals(Palette[i])){
                Fill(r.x-4,r.y-4,r.width+8,r.height+8,RGB(0x16292A));
                Fill(r.x,r.y,r.width,r.height,RGB(0xFFFFFF));
                Fill(r.x+4,r.y+4,r.width-8,r.height-8,Palette[i]);
            }else Fill(r.x,r.y,r.width,r.height,Palette[i]);
        }
        Fill(706,169,257,146,selected);
        Type("#"+selected.r.ToString("X2")+selected.g.ToString("X2")+selected.b.ToString("X2"),706,339,4,0x2D4142);
        Button(20,"CUSTOM",false);Button(21,"MIX",true);
        screen.SetPixels32(pixels);screen.Apply(true,false);
    }

    void Feet(double w,double d)
    {
        foreach(int i in new int[]{-1,1}) foreach(int j in new int[]{-1,1})
        {
            double a=i*w,b=j*d;
            Rod(P(a,.001,b),P(a,.006,b),.033,0x262A2C);
            Rod(P(a,.006,b),P(a,.016,b),.033,0xA8A59C,2,20,.018);
            Rod(P(a,.016,b),P(a,.060,b),.011,0x777B78,2);
            Rod(P(a,.028,b),P(a,.036,b),.017,0xBAB9AF,2,6);
        }
    }
    void StopButton(double x,double y,double z)
    {
        Rod(P(x,y,z),P(x,y,z+.007),.023,0x512A0A);
        Rod(P(x,y,z+.007),P(x,y,z+.013),.022,0xEDB513,1,24);
        Rod(P(x,y,z+.013),P(x,y,z+.028),.013,0x971810);
        Rod(P(x,y,z+.028),P(x,y,z+.038),.018,0xD22B1C,1,24,.0175);
    }
    void Screw(double a,double b,double c)
    {
        Rod(P(a,b,c),P(a,b,c+.0028),.0048,0x787A77,2,10);
        Box(a,b,c+.003,.005,.001,.0003,0x272D31);
    }
    void Soruda()
    {
        origin=LeftX;
        const int shell=0xF0EBDE, dark=0x232428, black=0x121419, back=0xB6B1A6;
        Feet(.22,.249);
        Rounded(0,.056,0,.616,.036,.662,.076,shell,1);
        Rounded(0,.326,-.196,.614,.51,.27,.071,shell,1);
        Rounded(0,.858,0,.616,.480,.662,.076,shell,1);
        Rounded(0,.584,-.196,.614,.070,.27,.071,shell,1);
        Rounded(0,1.1,0,.619,.006,.666,.075,black);
        Rounded(0,1.119,0,.621,.034,.666,.078,dark,1);
        Rounded(0,1.138,0,.611,.006,.655,.079,0x37383A,1);
        Box(0,.315,-.056,.412,.478,.014,back);
        Box(0,.309,-.046,.396,.002,.014,0x726F6B);
        Rod(P(0,.425,-.05),P(0,.425,-.041),.014,0x85887E);
        Rod(P(0,.425,-.041),P(0,.425,-.038),.01,black);
        foreach(int sign in new int[]{-1,1})
        {
            double a=sign*.247;
            Rounded(a,.346,.108,.122,.544,.446,.055,shell,1);
            Box(sign*.203,.346,.136,.039,.544,.384,shell);
            Box(sign*.183,.346,.137,.003,.542,.372,0xC8C3B6);
            for(int k=0;k<7;k++)
            {
                Box(sign*.174,.113+k*.043,.124,.016,.019,.352,dark);
                Box(sign*.179,.126+k*.043,.124,.008,.007,.352,black);
            }
            for(int k=0;k<8;k++) Box(sign*.3086,.748+.014*k,-.09,.001,.004,.147,0x807F76);
        }
        // The lower lip follows a shallow arch across the opening.
        double first=-.19;
        for(int i=0;i<28;i++)
        {
            double l=first+i*.38/28,r=l+.38/28;
            double lo=.617-.067*l*l/(.19*.19),hi=.617-.067*r*r/(.19*.19);
            Face(Mesh(shell,1),P(l,lo,.331),P(r,hi,.331),P(r,.618,.331),P(l,.618,.331),Front);
            var normal=new Vector3((float)((hi-lo)/(r-l)),-1,0); normal.Normalize();
            Face(Mesh(0xC6C0B2),P(l,lo,.331),P(r,hi,.331),P(r,hi,-.064),P(l,lo,-.064),normal);
        }
        // Extend the cavity into the center cover so its arch has real depth.
        Rod(P(0,.622,.152),P(0,.57,.152),.041,0x666965,2,28);
        Rod(P(0,.57,.152),P(0,.535,.152),.025,0xB8B8AF,2,26);
        Rod(P(0,.535,.152),P(0,.514,.152),.022,0x9D9F98,2,24,.016);
        Rod(P(0,.514,.152),P(0,.503,.152),.011,dark,2);
        Rod(P(0,.505,.152),P(0,.502,.152),.0114,0x8E9896,2,36,.0104);
        Rod(P(0,.502,.152),P(0,.5006,.152),.007,0x464F4D,2,32,.005);
        Rod(P(0,.5006,.152),P(0,.4965,.152),.005,0x292C2D,2,40);
        Rod(P(0,.4965,.152),P(0,.496,.152),.0053,0x737D7C,3,40);
        Stamp("SORUDA",0,.790,.3315,.222,0x077AB0);
        Stamp("AUTOMATIC DISPENSER",0,.747,.3315,.149,0x4E5F61);
        StopButton(.245,.955,.328);
        Screw(.247,1.023,.330); Screw(.247,1.051,.330);
        Rounded(0,1.163,.237,.12,.082,.081,.012,black);
        Box(0,1.036,.346,.117,.205,.061,dark,1);
        Box(0,1.205,.236,.107,.126,.064,dark,1);
        Box(0,1.377,.263,.443,.279,.041,black,1,true);
        Box(0,1.38,.236,.38,.221,.016,dark,1,true);
        Box(0,1.386,.211,.21,.162,.037,dark,1,true);
        Stamp("SORUDA",0,1.246,.284,.042,0xFFFFFF);
        Box(.195,1.246,.284,.005,.0018,.001,0x44D8BF);
        for(int i=0;i<21;i++) Box(-.093+.0093*i,1.437,.192,.004,.023,.002,black);
        Wire(P(-.169,1.245,.246),P(-.19,1.184,.215),P(-.138,1.137,.185),P(-.045,1.14,.211),.0035,black);
        Wire(P(.135,1.244,.243),P(.20,1.175,.218),P(.115,1.14,.247),P(.033,1.14,.226),.003,black);
        Box(0,.966,.396,.256,.025,.127,dark);
        Rounded(0,.988,.431,.413,.016,.154,.01,black,1,true);
        for(int row=0;row<6;row++)
        {
            for(int col=0;col<20;col++)
            {
                if(row==5 && col>3 && col<10) continue;
                bool space=row==5 && col==3;
                double a=-.187+col*.0194+(space?.0582:0)+(col>=16?.005:0);
                Box(a,1.001,.373+.0227*row,space?.133:.0168,.01,.017,0x383B3F,1,true);
                if(!space)Box(a,1.0064,.371+.0227*row,.004,.0004,.0023,0xA6AAAA,0,true);
            }
        }
        Box(.283,.847,.327,.042,.043,.041,dark);
        Rounded(.322,.868,.383,.145,.009,.134,.016,black,1,true);
        Rounded(.328,.881,.384,.059,.021,.094,.028,dark,1,true);
        Rounded(.328,.894,.378,.054,.008,.067,.022,dark,1,true);
        Box(.328,.899,.359,.004,.004,.018,0x656863,1,true);
        Wire(P(.328,.889,.335),P(.205,.75,.406),P(.151,.858,.414),P(.168,.984,.389),.0026,black);
        // Rear service cover and vents remain visible when walking around.
        Box(0,.601,-.333,.413,.899,.007,0xD5D2C7);
        Box(0,.601,-.338,.407,.891,.006,0xE3DFD2);
        for(int k=0;k<9;k++) Box(0,.235+k*.013,-.342,.194,.005,.002,0x6B6E6C);
        Box(-.13,.414,-.344,.069,.047,.012,black);
    }
    void Harbil()
    {
        origin=RightX;
        const int casing=0xA9A9A7, silver=0xC2C2BF, edge=0x6C706E, steel=0x8F9390, deep=0x32393B;
        Feet(.316,.309);
        Rounded(0,.173,0,.710,.259,.710,.011,casing,2);
        Rounded(0,.304,0,.711,.009,.711,.011,silver,2);
        Box(0,.723,-.216,.645,.828,.198,steel,1);
        Box(0,.639,-.115,.485,.635,.012,0x676A69,1);
        Box(0,.651,-.098,.420,.586,.006,0x777875,1);
        Box(0,1.045,0,.645,.183,.632,casing,1);
        Box(0,1.139,0,.651,.007,.639,edge);
        Rounded(0,1.150,0,.653,.012,.642,.009,silver,2);
        Box(0,.325,0,.644,.035,.63,steel,1);
        for(int i=-1;i<=1;i+=2)
        {
            double s=i*.267;
            Box(s,.720,.096,.111,.825,.44,casing,1);
            Box(i*.3225,.720,-.001,.004,.824,.636,0xB4B5B1,2);
            Box(i*.213,.644,.094,.009,.593,.421,0x474E50);
            // Fixed witness scales behind the travelling screw shafts.
            foreach(double at in new double[]{.03,.15}){
                Box(i*.2079,.633,at,.001,.445,.026,0xA2ACA8,2);
                for(int j=0;j<=42;j++){
                    bool major=j%5==0;
                    Box(i*.2072,.423+j*.010,at-.003,.0005,major?.0028:.0014,major?.019:.010,
                        major?0x202C2C:0x394A49);
                }
                Box(i*.207,.756,at,.0007,.005,.025,0xC99C42);
            }
            Box(i*.219,.641,.315,.011,.605,.012,deep,1);
            for(int j=0;j<5;j++)
            {
                double u=.356+j*.183;
                Screw(i*.303,u,.316);
                Rod(P(i*.324,u,.270),P(i*.327,u,.270),.005,edge,2,8);
                Rod(P(i*.324,u,-.269),P(i*.327,u,-.269),.005,edge,2,8);
            }
            for(int j=0;j<3;j++) Screw(i*(.071+j*.12),.078,.355);
        }
        Box(0,.929,.325,.445,.033,.025,silver,2);
        Box(0,.956,.317,.432,.007,.009,deep,1);
        Box(0,1.031,.331,.389,.122,.039,edge,1);
        Box(0,1.036,.355,.386,.101,.013,steel,2);
        Box(0,1.091,.358,.386,.012,.021,silver,2);
        StopButton(-.133,1.051,.361);
        int[] keycols={0x0A7062,0xA42722,0x118671,0x272D30};
        for(int j=0;j<4;j++)
        {
            double a=-.067+j*.052;
            Box(a,1.053,.369,.035,.028,.016,deep,1);
            Box(a,1.053,.380,.026,.018,.009,keycols[j],1);
        }
        Rod(P(.15,1.053,.36),P(.15,1.053,.38),.014,deep);
        Box(.15,1.062,.381,.002,.008,.002,silver);
        Stamp("HARBIL 5G-HD",0,1.003,.362,.185,0x16262A);
        Box(-.263,1.035,.3174,.092,.146,.002,0xF9FAF6);
        Box(-.263,1.098,.3186,.092,.019,.001,0x207EB2);
        Stamp("OPERATING GUIDE",-.263,1.098,.3195,.080,0xFFFFFF);
        for(int i=0;i<16;i++){
            double w=.074-(i*491%33)*.001;
            Box(-.300+w*.5,1.079-i*.007,.319,w,i%4==0?.003:.001,.001,0x405058);
        }
        Box(.266,1.067,.317,.084,.091,.002,0xF9F8F7);
        Stamp("CAUTION",.266,1.101,.3186,.062,0xBB342A);
        for(int i=0;i<28;i++){
            double a=i*2*PI/28,b=(i+1)*2*PI/28;
            Rod(P(.266+.023*Math.Cos(a),1.063+.023*Math.Sin(a),.319),
                P(.266+.023*Math.Cos(b),1.063+.023*Math.Sin(b),.319),.0018,0xBD3E31,0,6);
        }
        Rod(P(.25,1.079,.319),P(.282,1.047,.319),.0018,0xBD3E31,0,6);
        Stamp("LOCK DOOR",.266,1.030,.3186,.056,0x445157);
        Box(.226,.638,.333,.021,.577,.029,steel,2);
        for(int j=0;j<8;j++)
        {
            double b=.384+j*.073;
            Rod(P(.218,b,.349),P(.218,b+.046,.349),.008,silver,2,12);
            Screw(.228,b+.021,.349);
        }
        Screw(-.184,.93,.338); Screw(.184,.93,.338); Screw(0,.93,.338);
        Box(0,.718,-.318,.545,.754,.009,edge);
        Box(0,.718,-.324,.541,.748,.006,casing,2);
        Box(0,.514,-.33,.171,.078,.01,deep);
        for(int j=0;j<5;j++) Box(0,.897+j*.015,-.328,.256,.005,.003,edge);
    }

    void ShakerCarriage()
    {
        Rounded(0,-.015,0,.365,.014,.357,.012,0x646765,2);
        Rounded(0,-.0055,0,.364,.005,.355,.012,0xA5AAA8,2);
        Rounded(0,-.0015,0,.348,.003,.345,.009,0x656D6B,1);
        for(int sign=-1;sign<=1;sign+=2)
        {
            double a=sign*.175;
            Rod(P(a,.001,-.072),P(a,.532,-.072),.009,0x484D4B,2,12);
            for(int j=0;j<39;j++)
                Rod(P(a,.008+j*.013,-.072),P(a,.011+j*.013,-.072),.010,0xA8A9A6,2,8);
            Rod(P(a,-.009,-.072),P(a,.026,-.072),.014,0x707570,2,12);
            Rod(P(a,.511,-.072),P(a,.534,-.072),.015,0x858785,2,12);
            Box(sign*.166,.264,-.157,.025,.525,.021,0x707572,2);
        }
        Box(0,.532,-.101,.369,.026,.138,0x69716E,1);
        Rod(P(0,.526,-.093),P(0,.494,-.093),.045,0x383C3A,2,24);

    }
    void PressurePlate()
    {
        Rounded(0,.003,.001,.322,.006,.313,.021,0xBDAB89);
        Rounded(0,.0145,.001,.327,.017,.322,.022,0x8B918F,2);
        Rounded(0,.025,.001,.314,.004,.307,.017,0xBDC0BC,2);
        Box(0,.029,-.102,.319,.017,.093,0x69716D,2);
        for(int sign=-1;sign<=1;sign+=2)
        {
            double a=sign*.175;
            Box(a,.022,-.072,.025,.030,.059,0x646D68,2);
            Rod(P(a,.004,-.072),P(a,.043,-.072),.017,0x777E7B,2,12);
            Screw(sign*.117,.015,.162);
        }
    }
    void DoorParts()
    {
        origin=RightX;
        Box(-.226,.628,.345,.026,.550,.043,0x464F4E,1);
        Box(-.230,.628,.369,.023,.544,.012,0xC2C2BF,2);
        Box(0,.336,.342,.437,.011,.014,0x596361,2);
        Box(0,.914,.342,.437,.009,.014,0x75807D,2);
        for(int sign=-1;sign<=1;sign+=2)
        {
            Box(sign*.210,.626,.341,.006,.574,.013,0x455955,2);
            Box(sign*.210,.626,.348,.003,.574,.001,0xA9BDBA,1);
        }
        for(int i=0;i<7;i++)
            Rod(P(.218,.432+i*.073,.349),P(.218,.455+i*.073,.349),.008,0x666F6E,2,12);
        Glass();
    }

    // Capacity and batch marks are printed on the actual tapered side.
    // Splitting at the column edges keeps the type flush around the curve.
    static Vector3 LabelPoint(double angle,double y,bool large)
    {
        double r=(large?.128+.0494*(y-.013):.082)+.00027;
        return new Vector3((float)(r*Math.Sin(angle)),(float)y,(float)(-r*Math.Cos(angle)));
    }
    void CanType(bool large,string word,double middle,double y,double width,int hex)
    {
        var m=Mesh(hex,1);
        double step=width/(6*word.Length-1),arc=step/(large?.136:.082);
        Ink(word,(col,row,n)=>{
            double a=middle+(col-(6*word.Length-1)*.5)*arc;
            double t=y+(3.5-row)*step;
            for(int i=0;i<n;i++){
                Vector3 normal=new Vector3((float)Math.Sin(a+arc*.5),large?-.0494f:0,(float)-Math.Cos(a+arc*.5)).normalized;
                Face(m,LabelPoint(a,t,large),LabelPoint(a+arc,t,large),LabelPoint(a+arc,t-step,large),LabelPoint(a,t-step,large),normal);
                a+=arc;
            }
        });
    }
    void PrintCan(bool large){
        double q=large?1:.57;
        CanType(large,"TINT",0,.17*q,.105*q,0x18383A);
        CanType(large,large?"5 GAL / 18.9 L":"1 GAL / 3.79 L",0,.135*q,.103*q,0x385657);
        CanType(large,"INTERIOR",1.42,.178*q,.084*q,0x274F52);
        CanType(large,"SATIN",1.42,.157*q,.050*q,0x496767);
        CanType(large,"BASE",0,.201*q,.035*q,0x65817D);
        var m=Mesh(0x34484B,1);
        for(int i=0;i<48;i++){
            double a=-1.81+i*.016, b=a+.003+(i*41%6)*.0019;
            double t=.177*q, end=t-(i<2||i>45?.049:.044)*q;
            Face(m,LabelPoint(a,t,large),LabelPoint(b,t,large),LabelPoint(b,end,large),LabelPoint(a,end,large),
                new Vector3((float)Math.Sin(a),large?-.0494f:0,(float)-Math.Cos(a)).normalized);
        }
    }
    void MakeVessel(bool large)
    {
        PrintCan(large);
        var chrome=Enamel(0xA1A4A3,69,true);
        var pearl=Enamel(0xE8EAE9,62);
        var milk=Enamel(0xF3F1E9,58);
        var gray=Enamel(0x8B9190,24);
        var band=Enamel(0x006461,42);
        if(large)
        {
            // Injection-moulded wall, stiffening ribs and two hollow rim seats.
            Turned(pearl,.151,0,0,.123,0,.129,.002,.130,.006,.130,.011,
                .128,.013,.13833,.222);
            Turned(band,.151,.13833,.222,.13917,.239);
            Turned(pearl,.151,.13917,.239,.141,.276,.144,.283,.145,.290,.145,.305);
            Turned(milk,.151,.145,.305,.150,.305,.151,.306,.151,.310,.149,.311,.145,.311,
                .145,.321,.150,.321,.151,.322,.151,.325,.149,.327,.145,.327,
                .145,.339,.150,.339,.151,.340,.151,.344,.149,.345,.145,.345,.145,.356);
            Turned(gray,.151,.1452,.313,.1452,.314);
            Turned(milk,.151,.145,.356,.150,.358,.151,.360,.151,.368,.149,.370,
                .147,.370,.1465,.368,.1445,.368,.144,.37,.141,.37,.140,.369,.140,.344);
            Turned(Enamel(0xB3B8B2,29),.151,.140,.344,.124,.011,.122,.005,0,.005);
            for(int sign=-1;sign<=1;sign+=2)
            {
                Rod(P(sign*.142,.293,0),P(sign*.154,.293,0),.016,0xD6D8D6,1,20);
                Rod(P(sign*.154,.293,0),P(sign*.157,.293,0),.009,0xA8AAA7,2,16);
                Rod(P(sign*.157,.293,0),P(sign*.16,.293,0),.004,0x656663,1,12);
                Wire(P(sign*.157,.293,0),P(sign*.158,.158,.053),P(sign*.124,.092,.159),P(sign*.046,.092,.159),.00215,0x777D7D);
            }
            Rod(P(-.049,.092,.159),P(.049,.092,.159),.0081,0xD8DBD7,1,20);
            Rod(P(-.05,.092,.159),P(-.046,.092,.159),.0088,0xB9BFBC,1,20);
            Rod(P(.046,.092,.159),P(.05,.092,.159),.0088,0xB9BFBC,1,20);
        }
        else
        {
            Turned(chrome,.084,0,0,.082,0,.084,.002,.084,.006,.082,.009,.082,.012);
            Turned(chrome,.084,.082,.172,.082,.184,
                .084,.185,.084,.194,.083,.195,.081,.195,.080,.193,.078,.193,.077,.195,.075,.195,
                .074,.194,.074,.174);
            Turned(Enamel(0x8E9391,48,true),.084,.074,.174,.079,.171,.079,.007,.078,.005,0,.005);
            Turned(pearl,.084,.082,.012,.082,.117);
            Turned(pearl,.084,.082,.130,.082,.172);
            Turned(band,.084,.082,.117,.082,.130);
            for(int sign=-1;sign<=1;sign+=2)
            {
                Rod(P(sign*.081,.159,0),P(sign*.088,.159,0),.008,0x878B89,2);
                Rod(P(sign*.087,.159,0),P(sign*.089,.159,0),.004,0x525956,1);
            }
            Vector3 prev=P(-.089,.159,0);
            for(int j=1;j<=28;j++)
            {
                double phase=j*PI/28;
                Vector3 n=P(-.089*Math.Cos(phase),.159-.104*Math.Sin(phase),.089*Math.Sin(phase));
                Rod(prev,n,.00155,0x878B89,2,6); prev=n;
            }
        }
    }
    void MakeCap(bool large)
    {
        var coating=large ? Enamel(0xCDCFCD,63):Enamel(0xADAFAE,60,true);
        var inner=large ? Enamel(0xB3B8B4,30):Enamel(0x777D7B,43,true);
        if(large)
        {
            Turned(inner,.154,0,-.003,.139,-.003,.139,-.005,.1513,-.005,.1513,-.017);
            Turned(coating,.154,.1513,-.017,.154,-.017,.154,-.004,.153,-.001,
                .151,0,.147,0,.146,-.002,.143,-.002,.142,0,.138,0,0,0);
        }
        else
        {
            Turned(inner,.084,0,-.003,.074,-.003,.074,-.005,.078,-.005,.078,-.008);
            Turned(coating,.084,.078,-.008,.080,-.008,.080,-.005,.084,-.004,.084,-.002,.083,0,
                .081,0,.080,-.0015,.078,-.0015,.077,0,.075,0,.074,-.001,.073,-.001,.072,0,0,0);
        }
    }
}


