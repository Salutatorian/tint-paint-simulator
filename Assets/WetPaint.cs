using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// One simulation in can-local metres. The moving rig supplies both parents.
// All geometry, wet surfaces and tint concentrations are generated at runtime.
public sealed class WetPaint : MonoBehaviour
{
    public Color[] Tints=new Color[3];
    const int Rings=68, Sides=112, Res=224;
    const double Tau=Math.PI*2;
    Transform pot,lid,cardboard;
    Mesh skin;
    Texture2D film;
    Material pigment,liquid,kraft,edge;
    Shader coating;
    double tintLoad=1,tintBalance=.5;
    readonly Vector3[] points=new Vector3[Rings*Sides+1],norms=new Vector3[Rings*Sides+1];
    readonly double[] ux=new double[Rings*Sides+1],uz=new double[Rings*Sides+1],dist=new double[Rings*Sides+1];
    readonly Color32[] tintMap=new Color32[Res*Res];
    readonly List<Mesh> permanent=new List<Mesh>();
    readonly List<Material> finishes=new List<Material>();
    readonly List<Mesh> trails=new List<Mesh>();
    readonly List<GameObject> filmObjects=new List<GameObject>();
    double radius,level;
    bool big;
    Color paint=new Color32(0,104,101,255);
    static double Clip(double t){return t<=0?0:t>=1?1:t;}
    static double Ease(double t){t=Clip(t);return t*t*(3-2*t);}
    static Vector3 V(double x,double y,double z){return new Vector3((float)x,(float)y,-(float)z);}
    static Color32 Col(int n){return new Color32((byte)(n>>16),(byte)(n>>8),(byte)n,255);}
    static int Pack(Color c){Color32 a=c;return a.r<<16|a.g<<8|a.b;}
    void Pigments()
    {
        float max=Mathf.Max(paint.r,Mathf.Max(paint.g,paint.b));
        float chroma=max-Mathf.Min(paint.r,Mathf.Min(paint.g,paint.b));
        tintLoad=.33+.67*Math.Sqrt(Clip(chroma*.98+(1-max)*.86));
        tintBalance=.19+.55*Clip(paint.b*.62+paint.g*.48+(1-paint.r)*.21);
        if(Pack(paint)==0x006865){
            Tints[0]=Col(0x123d84);Tints[1]=Col(0x006b62);Tints[2]=Col(0xd4920c);return;
        }
        float gray=.44f*Mathf.Min(paint.r,Mathf.Min(paint.g,paint.b));
        Color dark=new Color(paint.r-gray,paint.g-gray,paint.b-gray,1);
        Color a=paint.b>=paint.r?Col(0x153b87):Col(0xa2271b);
        Color b=paint.b>paint.g&&paint.r>paint.g?Col(0xb64679):Col(0xe79911);
        if(Mathf.Max(paint.r,Mathf.Max(paint.g,paint.b))-gray/.44f<.082f){a=Col(0x3e4244);b=Col(0x9f734f);}
        Tints[0]=Color.Lerp(dark,a,.58f);Tints[1]=Color.Lerp(dark,paint,.35f);Tints[2]=Color.Lerp(dark,b,.73f);
    }
    static void SetDye(Material mat,Color col)
    {
        if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",col);
        if(mat.HasProperty("_Color"))mat.SetColor("_Color",col);
    }
    Material Finish(Color color,float gloss,int kind=-1)
    {
        if(kind>=0&&coating){
            Material m0=new Material(coating);
            m0.SetFloat("_Kind",kind);m0.SetColor("_Color",color);
            finishes.Add(m0);return m0;
        }
        Shader shader=Shader.Find(GraphicsSettings.currentRenderPipeline==null?"Standard":"Universal Render Pipeline/Lit");
        if(!shader)shader=Shader.Find("Standard");
        if(!shader)shader=Shader.Find("Universal Render Pipeline/Lit");
        if(!shader)shader=Shader.Find("Legacy Shaders/Diffuse");
        if(!shader)shader=Shader.Find("Unlit/Texture");
        var m=new Material(shader);finishes.Add(m);SetDye(m,color);
        if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",0f);
        if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",gloss);
        if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",gloss);
        return m;
    }
    static Transform Node(Transform parent,string label){
        var obj=new GameObject(label);obj.layer=parent.gameObject.layer;
        obj.transform.SetParent(parent,false);return obj.transform;
    }
    static MeshRenderer Attach(Transform parent,Mesh mesh,Material m,string label)
    {
        GameObject obj=Node(parent,label).gameObject;
        obj.AddComponent<MeshFilter>().sharedMesh=mesh;
        MeshRenderer r=obj.AddComponent<MeshRenderer>();
        r.sharedMaterial=m;r.shadowCastingMode=ShadowCastingMode.Off;
        r.receiveShadows=false;
        return r;
    }
    // Z is reflected to face the Unity operator. Reverse winding with it.
    static void Tri(List<int> indices,int a,int b,int c){indices.Add(a);indices.Add(c);indices.Add(b);}
    static void Quad(List<int> idx,int a,int b,int c,int d){Tri(idx,a,b,c);Tri(idx,a,c,d);}
    public void Build(Transform vessel,Transform cover)
    {
        if(pot&&lid){pot.SetParent(vessel,false);lid.SetParent(cover,false);return;}
        pot=Node(vessel,"Liquid and tint");lid=Node(cover,"Wet lid sample");
        coating=Shader.Find("TINT/WetCoating");
        if(coating&&!coating.isSupported)coating=null;
        liquid=Finish(Color.white,.79f,0);
        Shader stirShader=Shader.Find("TINT/WetTransport");
        if(coating&&stirShader&&stirShader.isSupported&&SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)){
            transport=new Material(stirShader);finishes.Add(transport);
        }
        if(!coating){
        film=new Texture2D(Res,Res,TextureFormat.RGBA32,true,false);
        film.wrapMode=TextureWrapMode.Clamp;film.filterMode=FilterMode.Trilinear;
        film.name="Live concentrations";
        if(liquid.HasProperty("_BaseMap"))liquid.SetTexture("_BaseMap",film);
        if(liquid.HasProperty("_MainTex"))liquid.SetTexture("_MainTex",film);
        // A little transmitted light keeps dark concentrates readable under the cover.
        if(liquid.HasProperty("_EmissionMap")&&liquid.HasProperty("_EmissionColor")){
            liquid.EnableKeyword("_EMISSION");liquid.SetTexture("_EmissionMap",film);
            liquid.SetColor("_EmissionColor",new Color(.042f,.042f,.042f));
        }
        }
        pigment=Finish(paint,.81f,2);kraft=Finish(Col(0xb18050),.14f);edge=Finish(Col(0x75451e),.21f);
        for(int j=0;j<3;j++)colours[j]=Finish(Color.black,.83f,1);
        skin=new Mesh{name="Viscous paint surface"};skin.MarkDynamic();permanent.Add(skin);
        Vector2[] uv=new Vector2[points.Length];uv[0]=new Vector2(.5f,.5f);
        var ix=new List<int>(Rings*Sides*6);
        for(int j=1;j<=Rings;j++){
            double f=j/(double)Rings,r=.52*f+.48*(1-Math.Cos(f*Math.PI))*.5;
            for(int k=0;k<Sides;k++){
                int i=1+(j-1)*Sides+k,next=1+(j-1)*Sides+(k+1)%Sides;
                double a=k*Tau/Sides;
                ux[i]=Math.Cos(a)*r;uz[i]=Math.Sin(a)*r;dist[i]=r;
                uv[i]=new Vector2((float)(.5+.498*ux[i]),(float)(.5+.498*uz[i]));
                if(j==1)Tri(ix,0,next,i);else Quad(ix,i-Sides,next-Sides,next,i);
            }
        }
        skin.vertices=points;skin.uv=uv;skin.SetTriangles(ix,0);
        Attach(pot,skin,liquid,"Surface");
        ResetBatch(big,paint);
    }
    public void ResetBatch(bool large,Color chosen)
    {
        big=large;paint=chosen;paint.a=1;Pigments();
        radius=big?.140:.074;level=big?.345:.179;
        if(!pot)return;
        foreach(Jet j in jets)Release(j);
        ClearStroke();inFlight.Clear();jets.Clear();current=null;
        last=oldShade=-1;impact=-100;velocity=oldMotion=0;
        dipX=dipZ=dipPress=0;dipStage=0;
        ResetFlow();
        ResetTransport();
        SetDye(pigment,paint);
        for(int i=0;i<3;i++){feed[i]=px[i]=pz[i]=spread[i]=0;SetDye(colours[i],Tints[i]);}
        if(coating){
            liquid.SetVector("_Goal",paint.linear);
            liquid.SetVector("_Pigment0",Tints[0].linear);
            liquid.SetVector("_Pigment1",Tints[1].linear);
            liquid.SetVector("_Pigment2",Tints[2].linear);
            liquid.SetVector("_Card",Vector4.zero);
        }
        if(!coating&&textureR[0]==0){
            for(int y=0,k=0;y<Res;y++)for(int x=0;x<Res;x++,k++){
                double a=(x+.5)*2/Res-1,b=(y+.5)*2/Res-1;
                textureR[k]=Math.Sqrt(a*a+b*b);
            }
        }
        for(int i=0;i<points.Length;i++){
            meniscus[i]=.00185*Math.Exp(-(big?46:31)*(1-dist[i]));
            norms[i]=Vector3.up;
        }
        Surface(0,level,0,0,0);Texture(0,0,0);
    }
    // Simulated fluid, expressed in metres and seconds. The mesh, colour
    // field and incoming stream share the can's object-space coordinates.
    static readonly double[] Table=Sines();
    static double[] Sines(){
        double[] a=new double[8192];for(int i=0;i<a.Length;i++)a[i]=Math.Sin(i*Tau/8192);return a;
    }
    static double S(double x){return Table[((int)(x*1303.7972938088067))&8191];}
    static double C(double x){return Table[(((int)(x*1303.7972938088067))+2048)&8191];}
    static double Bell(double x){return x*x>12?0:Math.Exp(-x*x);}
    static int Lerp(int a,int b,double u)
    {
        if(u<=0)return a;if(u>=1)return b;
        double v=1-u;
        return (int)(((a>>16)&255)*v+((b>>16)&255)*u)<<16|
               (int)(((a>>8)&255)*v+((b>>8)&255)*u)<<8|
               (int)((a&255)*v+(b&255)*u);
    }

    readonly double[] height=new double[Rings*Sides+1],meniscus=new double[Rings*Sides+1];
    readonly double[] feed=new double[3],px=new double[3],pz=new double[3],spread=new double[3];
    readonly double[] textureR=new double[Res*Res];
    readonly List<Jet> jets=new List<Jet>();
    readonly Queue<Dose> inFlight=new Queue<Dose>(48);
    readonly Material[] colours=new Material[3];
    double last=-1,impact=-100,oldShade=-1,oldMotion,velocity,lastMapTime;
    bool textureDirty,meshDirty,mapPending;
    Jet current;
    struct Dose{public double at,a,b,c;}
    // Flow history belongs to the can. No draws or camera switches consume
    // random numbers. Each new batch gets independent inlet and wetting bias.
    sealed class Patch
    {
        public double azimuth,phase,sx,sz,aspect,turn,drift,recovery,thickness,loading;
        public double impulseX,impulseZ,wet,extent,stretch,angle,delivered,sourceX,sourceZ;
        public double xAxis,zAxis,invSize,tail;
        public readonly double[] steer=new double[3];
    }
    readonly Patch[] patch={new Patch(),new Patch(),new Patch()};
    readonly double[] deposited=new double[3];
    System.Random perBatch;
    Vector4 stir;
    double flowX,flowZ,jetAngle,jetBreadth,residualX,residualZ;
    double Range(double lo,double hi){return lo+(hi-lo)*perBatch.NextDouble();}
    void ResetFlow()
    {
        perBatch=new System.Random(Guid.NewGuid().GetHashCode());
        stir=new Vector4(perBatch.Next(2)==1?1:-1,(float)Range(-3.1,3.1),(float)Range(.74,1.36),(float)Range(.73,1.27));
        flowX=flowZ=residualX=residualZ=jetAngle=0;jetBreadth=.061;
        Array.Clear(hits,0,hits.Length);nextHit=0;
        double load=.0;
        for(int i=0;i<3;i++){
            Patch p=patch[i];
            p.angle=p.azimuth=Range(-Math.PI,Math.PI);p.phase=Range(0,Tau);
            p.sx=C(p.azimuth);p.sz=S(p.azimuth);
            p.xAxis=p.sx;p.zAxis=p.sz;
            p.aspect=Range(1.055,1.25);p.turn=Range(-.72,.72);
            p.drift=Range(.15,.49);p.thickness=Range(.77,1.27);
            p.recovery=Range(.066,.15)*p.thickness;
            p.loading=Range(.84,1.16)*(i==0?.46:i==1?.34:.20);
            load+=p.loading;
            p.impulseX=p.impulseZ=p.wet=p.extent=p.stretch=p.delivered=0;
            p.invSize=p.sourceX=p.sourceZ=p.tail=deposited[i]=0;
            for(int j=0;j<3;j++)p.steer[j]=Range(-1.08,1.08);
        }
        for(int i=0;i<3;i++)patch[i].loading/=load;
    }
    double Fill(){
        return level+(big?.0026:.0018)*(patch[0].loading*feed[0]+patch[1].loading*feed[1]+patch[2].loading*feed[2]);
    }
    sealed class Bead
    {
        public Column column;
        public double release,r,stem,speed,x,z,mass,touch=-1,angle;
    }
    sealed class Jet
    {
        public int slot;
        public double top,start,stop=double.PositiveInfinity,rate,velocity,radius;
        public double x,z,phase,sway,depth;
        public Column body;
        public Bead drop,satellite;
        public bool direct;
    }
    const int Around=24,Sections=22;
    sealed class Column
    {
        public Mesh mesh;
        public MeshRenderer draw;
    }
    Column JetMesh(int slot,string label)
    {
        var mesh=new Mesh{name=label};mesh.MarkDynamic();mesh.vertices=linePos;
        var ix=new List<int>(Around*Sections*6);
        for(int k=0;k<Sections;k++)for(int j=0;j<Around;j++){
            int i=k*Around+j,n=k*Around+(j+1)%Around;
            Quad(ix,i,n,n+Around,i+Around);
        }
        mesh.SetTriangles(ix,0);var r=Attach(pot,mesh,slot<0?pigment:colours[slot],label);r.enabled=false;
        return new Column{mesh=mesh,draw=r};
    }
    static void ReleaseColumn(Column col){
        if(col.draw){col.draw.enabled=false;Destroy(col.draw.gameObject);}
        if(col.mesh)Destroy(col.mesh);
    }
    static void Release(Jet j){
        ReleaseColumn(j.body);ReleaseColumn(j.drop.column);
        if(j.satellite!=null)ReleaseColumn(j.satellite.column);
    }
    readonly Vector3[] linePos=new Vector3[Around*(Sections+1)],lineNorm=new Vector3[Around*(Sections+1)];
    readonly double[] profile=new double[Sections+1],ringY=new double[Sections+1];
    void DrawColumn(Column col,double high,double low,double top,double r,double speed,bool flying,bool detached,bool bead,double phase,Jet jet=null)
    {
        double length=high-low;
        if(length<.00001){
            col.draw.enabled=false;
            return;
        }
        for(int k=0;k<=Sections;k++){
            double f=.5-.5*C(Math.PI*k/Sections),y=high-length*f;
            double yTravel=Math.Max(0,top-y);
            // The free jet narrows as gravity increases its axial speed.
            double rr=r*Math.Sqrt(speed/Math.Sqrt(speed*speed+19.62*yTravel));
            rr*=1+.036*S(phase*41-f*4)+.019*S(phase*29+f*12);
            if(bead){
                rr=r*Math.Sqrt(Math.Max(0,4*f*(1-f)))*(.74+.48*f);
            }else{
                if(detached)rr*=Ease(f*19)*(.21+.83*Ease(f*3.2));
                else rr*=1+.5*Bell((top-y)/.0025);
                if(flying)rr=(rr+r*.82*Bell((1-f)*length/.0038))*Math.Sqrt(Ease((1-f)*length/.002));
                else rr*=1+1.08*Bell((1-f)*length/.0026);
            }
            ringY[k]=y;profile[k]=rr;
        }
        UploadColumn(col,jet,phase);
    }
    void UploadColumn(Column col,Jet jet,double phase)
    {
        for(int k=0;k<=Sections;k++){
            int p=Math.Max(0,k-1),q=Math.Min(Sections,k+1);
            double slope=(profile[q]-profile[p])/Math.Max(.0000001,ringY[p]-ringY[q]);
            double inv=1/Math.Sqrt(1+slope*slope),cx=0,cz=0;
            if(jet!=null)Axis(jet,phase,Clip((jet.top-ringY[k])/jet.depth),out cx,out cz);
            for(int j=0;j<Around;j++){
                double a=Tau*j/Around,cs=C(a),sn=S(a);int i=k*Around+j;
                linePos[i]=V(cx+cs*profile[k],ringY[k],cz+sn*profile[k]);
                lineNorm[i]=V(inv*cs,inv*slope,inv*sn);
            }
        }
        col.mesh.vertices=linePos;col.mesh.normals=lineNorm;col.mesh.RecalculateBounds();col.draw.enabled=true;
    }
    static double Flight(double h,double v){return (Math.Sqrt(v*v+19.62*Math.Max(0,h))-v)/9.81;}
    static double Fall(double t,double v){return (v+4.905*t)*t;}
    static void Axis(Jet j,double time,double d,out double x,out double z){
        double f=d*(1.36-.36*d),a=(time-j.start)*7.3-j.phase-d*.68;
        x=f*(j.x+j.sway*(.78*S(a)+.22*C(2.68*a)));
        z=f*(j.z+j.sway*(.67*C(1.09*a)+.33*S(2.29*a)));
    }
    // Viscous surface response. A finite impulse produces a shallow cavity,
    // displaced rim and one small recovery mound, with no periodic wave train.
    struct Impact {
        public double start,x,z,ax,az,depth,reach,stretch,decay,phase;
        public double crush,relief,width;
    }
    readonly Impact[] hits=new Impact[6];
    int nextHit;
    void Hit(double time,double force,double x=0,double z=0){
        ImpactAt(time,x,z,.003,force,.94,-.8,1.05);
    }
    void ImpactAt(double time,double x,double z,double dropR,double speed,double strength,double angle,double thickness){
        // The capillary-inertial time gives a scale, not a measured paint law.
        // Density, surface tension and the viscous relaxation are estimates.
        double tau=Math.Sqrt(1210*dropR*dropR*dropR/.036);
        double response=Clip((speed-.32)/1.2);
        double depth=dropR*(.46+.42*response)*strength/Math.Sqrt(thickness);
        var h=new Impact{start=time,x=x,z=z,ax=C(angle),az=S(angle),phase=S(angle*3.5),
            depth=depth,reach=(2.15+1.05*response)*dropR/radius,
            stretch=1.085+.074*S(angle*2.3),decay=(.010+tau*.87)*Math.Sqrt(thickness)};
        hits[nextHit]=h;nextHit=(nextHit+1)%hits.Length;
        impact=time;meshDirty=true;
    }
    int PrepareHits(double time){
        int active=0;
        for(int i=0;i<hits.Length;i++){
            Impact h=hits[i];
            if(h.depth==0)continue;
            double u=Math.Max(0,time-h.start)/h.decay;
            if(u>10){h.depth=0;hits[i]=h;continue;}
            h.crush=h.depth*(u+.09)*Math.Exp(1-1.18*u);
            h.relief=h.depth*.41*Bell((u-3.65)/1.39);
            h.width=h.reach*(.64+.47*Ease(u*.64)+.22*Ease(u*.19));
            hits[i]=h;active++;
        }
        return active;
    }
    double ImpactHeight(double x,double z){
        double y=0;
        for(int i=0;i<hits.Length;i++){
            Impact h=hits[i];if(h.depth==0)continue;
            double dx=x-h.x,dz=z-h.z,bound=h.width*2.5;
            if(Math.Abs(dx)>bound||Math.Abs(dz)>bound)continue;
            double u=(dx*h.ax+dz*h.az)/(h.width*h.stretch);
            double v=(dz*h.ax-dx*h.az)*h.stretch/h.width;
            double rr=Math.Sqrt(u*u+v*v);
            double d=rr+.09*v*Clip(1.45-rr)+.085*u*v*h.phase;
            double rim=Bell((d-1.02)/.35)*(.33+.063*u-.038*v);
            y+=h.crush*(rim-Bell(d/.69))+h.relief*(Bell(rr/.65)-.127*Bell((d-1.08)/.53));
        }
        return y;
    }
    // Advection is accumulated only as pigment reaches the surface. The
    // incoming load displaces older films by the change in wetted radius.
    void Land(int i,double amount,double x,double z,double speed)
    {
        Patch p=patch[i];amount=Clip(amount);
        if(amount<=feed[i])return;
        double delta=amount-feed[i];
        if(feed[i]<=0){px[i]=x;pz[i]=z;}
        double fraction=delta/amount;
        px[i]+=(x-px[i])*fraction*.23;pz[i]+=(z-pz[i])*fraction*.23;
        double scale=i==0?.226+.086*tintBalance:i==1?.258-.083*tintBalance:.163-.048*tintBalance;
        double weight=i==0?.46:i==1?.34:.20;
        double extent=scale*tintLoad*Math.Sqrt(p.loading/weight/p.thickness);
        double addition=extent*(Math.Sqrt(amount)-Math.Sqrt(feed[i]));
        double advect=addition*(.81+.26*Clip(speed/1.42));
        feed[i]=amount;p.extent+=addition;
        spread[i]+=.58*addition;
        p.wet=Clip(p.wet+delta*11);
        p.impulseX+=advect*(p.drift*p.sx+.18*residualX);
        p.impulseZ+=advect*(p.drift*p.sz+.18*residualZ);
        p.angle+=p.turn*delta;
        for(int k=0;k<3;k++){
            if(k==i||feed[k]<=0)continue;
            Patch old=patch[k];
            double dx=px[k]-x,dz=pz[k]-z;
            double dist=Math.Sqrt(dx*dx+dz*dz);
            double contact=Clip(1.22-dist/(old.extent+p.extent+.001));
            // Direction follows the local pressure gradient, with independent
            // lateral slip and memory of the swirl left by the previous shot.
            double ax=dx/(.047+dist)+.52*old.sx-.33*p.sx+.35*residualX;
            double az=dz/(.047+dist)+.52*old.sz-.33*p.sz+.35*residualZ;
            double deflect=old.steer[i]*(.94-.53*amount)+old.turn*.32;
            double push=advect*(.64+.56*contact)*(.78+.46*old.wet)/old.thickness;
            push/=Math.Max(.25,Math.Sqrt(ax*ax+az*az));
            double xx=(ax*C(deflect)-az*S(deflect))*push;
            double zz=(az*C(deflect)+ax*S(deflect))*push;
            old.impulseX+=xx;old.impulseZ+=zz;
            old.angle+=delta*(.36*deflect+.32*old.turn);
            old.stretch=Clip(old.stretch+delta*.58*contact);
            old.wet=Clip(old.wet+delta*contact*2.3);
        }
        residualX+=delta*(p.sx*.74-p.sz*p.turn*.42);
        residualZ+=delta*(p.sz*.74+p.sx*p.turn*.42);
        meshDirty=textureDirty=true;
    }
    void SetFeed(double a,double b,double c)
    {
        for(int i=0;i<3;i++){
            double delivered=i==0?a:i==1?b:c;
            Patch p=patch[i];
            p.delivered=Math.Max(p.delivered,delivered);
            double amount=p.delivered*(1-p.tail)+deposited[i];
            if(amount>feed[i])Land(i,amount,p.sourceX,p.sourceZ,big?1.08:1.37);
        }
    }
    void RelaxPatches(double dt){
        residualX*=Math.Exp(-dt*1.7);residualZ*=Math.Exp(-dt*1.7);
        for(int i=0;i<3;i++){
            if(feed[i]==0)continue;
            Patch p=patch[i];
            if(p.wet==0&&p.impulseX==0&&p.impulseZ==0&&spread[i]==p.extent)continue;
            double travel=1-Math.Exp(-dt/p.recovery);
            px[i]+=travel*p.impulseX;pz[i]+=travel*p.impulseZ;
            p.impulseX*=1-travel;p.impulseZ*=1-travel;
            spread[i]+=travel*(p.extent-spread[i]);
            p.wet*=Math.Exp(-dt*4.6/p.thickness);
            if(p.wet<.001&&Math.Abs(p.impulseX)+Math.Abs(p.impulseZ)<.00005){
                p.wet=p.impulseX=p.impulseZ=0;spread[i]=p.extent;
            }
            double len=Math.Sqrt(px[i]*px[i]+pz[i]*pz[i]);
            double maxCenter=Math.Max(.22,.933-spread[i]*1.44);
            if(len>maxCenter){px[i]*=maxCenter/len;pz[i]*=maxCenter/len;}
            p.xAxis=C(p.angle);p.zAxis=S(p.angle);
            p.invSize=1/Math.Max(.006,spread[i]);
            textureDirty=meshDirty=true;
        }
    }
    // Same bent, slightly lobed boundary as deposit() in the coating shader.
    double EdgeDistance(int i,double x,double z)
    {
        Patch p=patch[i];double u=x-px[i],v=z-pz[i],r=spread[i];
        if(Math.Abs(u)>r*1.7+.04||Math.Abs(v)>r*1.7+.04)return 1;
        double stretch=p.aspect+.14*p.stretch;
        double a=(u*p.xAxis+v*p.zAxis)*p.invSize/stretch;
        double b=(v*p.xAxis-u*p.zAxis)*p.invSize*stretch;
        b+=.128*S(a*3.45+p.phase)+.05*S(a*6.1+2.73*p.phase);
        a+=.069*S(b*2.8+.74*p.phase);
        double lobes=.048*S(3.34*a+2.47*b+p.phase)+.031*S(5.1*b-4.2*a+1.66*p.phase)+.011*S(9*a+7*b);
        return Math.Sqrt(a*a+b*b)/p.invSize-r*(1+lobes);
    }
    Vector4 Shape(int i){
        Patch p=patch[i];return new Vector4((float)p.xAxis,(float)p.zAxis,(float)(p.aspect+.14*p.stretch),(float)p.wet);
    }
    Jet StartJet(int slot,double top,double time,double rate,double surface){
        Patch p=patch[slot];
        double q=Range(0,Tau),side=Range(.00066,.00275);
        double size=(big?.0036:.00255)*(slot==2?.87:1)*(.5+.5*tintLoad);
        double pump=Range(.93,1.05);
        var j=new Jet{slot=slot,top=top,start=time,rate=rate,velocity=(.17+.21*rate)*pump,
            radius=size*Range(.935,1.04),x=side*C(q),z=side*S(q),phase=q,
            depth=top-surface,sway=Range(.00027,.00088),body=JetMesh(slot,"Tint stream")};
        double r=j.radius*Range(.82,1.04);
        double release=.116+.011*p.thickness+Range(-.005,.006);
        double bias=Range(0,Tau);
        j.drop=new Bead{column=JetMesh(slot,"Pendulous tint drop"),release=release,
            r=r,stem=r*Range(1.65,2.7),speed=Range(.038,.069),
            x=j.x*.73+.0017*C(bias),z=j.z*.73+.0017*S(bias),angle=bias};
        if(slot==1||perBatch.NextDouble()<.44){
            double small=r*Range(.34,.52),angle=Range(0,Tau);
            j.satellite=new Bead{column=JetMesh(slot,"Satellite bead"),release=release+Range(.028,.052),
                r=small,stem=small*1.68,speed=Range(.018,.052),
                x=-j.x*.59+.0013*C(angle),z=-j.z*.59+.0013*S(angle),angle=angle};
        }
        double total=p.loading*(big?.000135:.000031)*tintLoad;
        j.drop.mass=4*Math.PI*r*r*r/(3*total);
        if(j.satellite!=null)j.satellite.mass=j.drop.mass*Math.Pow(j.satellite.r/r,3);
        p.tail=j.drop.mass+(j.satellite==null?0:j.satellite.mass);
        return j;
    }
    // One continuous profile from pendant ligament through capillary necking,
    // gravitational fall and the flattening of the bead as it merges.
    bool BeadMotion(Jet j,Bead bead,double t,double surface,bool satellite){
        if(bead==null)return true;
        Patch p=patch[j.slot];
        double r=bead.r,tail=t-j.stop,birth=satellite?j.drop.release:0;
        double u=Clip((tail-birth)/(bead.release-birth));
        double free=tail-bead.release;
        if(u<=0)return false;
        double shell=2.19*r;
        double gap=j.top-surface-.00055-shell-bead.stem;
        double flight=Flight(gap,bead.speed);
        double reach=free-flight;
        if(reach>=0&&bead.touch<0){
            bead.touch=t-reach;
            double x=bead.x/radius,z=bead.z/radius;
            double v=bead.speed+9.81*flight;
            deposited[j.slot]+=bead.mass*p.delivered;
            Land(j.slot,p.delivered*(1-p.tail)+deposited[j.slot],x,z,v);
            p.wet=Clip(p.wet+(satellite?.19:.68));
            p.impulseX+=C(bead.angle)*r/radius*.43;
            p.impulseZ+=S(bead.angle)*r/radius*.43;
            ImpactAt(bead.touch,x,z,r,v,satellite?.74:1.23,bead.angle,p.thickness);
        }
        if(bead.touch>=0)reach=t-bead.touch;
        double merge=Clip(reach/(satellite?.017:.029));
        if(merge>=1){bead.column.draw.enabled=false;return true;}
        double falling=Math.Max(0,free),growth=.58+.42*Ease(u*1.66);
        double strand=bead.stem*(.21+.79*u*u)*(1-Ease(falling/.033));
        double thickness=Clip((1-u)*1.65);
        double tip=j.top-bead.stem-shell-Fall(falling,bead.speed);
        double bulb=shell*growth*(1+.14*Bell((falling-.008)/.019)*u);
        if(free<0)tip=j.top-strand-bulb;
        if(reach>=0){
            bulb=shell*(1-.64*Ease(merge));
            tip=surface+.00055-shell*(.84*Ease(merge*1.71)+.18*merge);
        }
        double high=tip+bulb+strand;
        double width=r*growth*(1+.26*Ease(merge*2.7));
        double fallRatio=Clip(falling/Math.Max(.001,flight));
        bead.column.draw.transform.localPosition=V(bead.x*fallRatio,0,bead.z*fallRatio);
        for(int k=0;k<=Sections;k++){
            double f=.5-.5*C(Math.PI*k/Sections),d=(bulb+strand)*f;
            double a=(d-strand)/bulb;
            double rr=width*Math.Sqrt(Math.Max(0,4*a*(1-a)))*(.91+.18*a);
            if(a<.4){
                double neck=width*(.142+.49*thickness)*Ease((.41-a)*4);
                if(free>=0)neck*=Ease(f*12)*(1-Ease(falling/.033));
                else neck+=width*.53*Bell(d/(r*.47));
                rr=Math.Sqrt(rr*rr+neck*neck);
            }
            profile[k]=rr;ringY[k]=high-d;
        }
        UploadColumn(bead.column,null,t);return false;
    }
    double Emit(double t,double a,double b,double c,int slot,double rate,double top,double surface)
    {
        bool on=slot>=0&&slot<3&&rate>.002&&top>level+.0005;
        Jet ending=null;
        if(current!=null&&(!on||current.slot!=slot)){ending=current;ending.stop=t;current=null;}
        if(on){
            if(current==null){current=StartJet(slot,top,t,rate,surface);jets.Add(current);}
            current.top=top;current.rate=rate;current.depth=Math.Max(.001,top-surface);
        }
        double forceAtSurface=0;
        for(int i=jets.Count-1;i>=0;i--){
            Jet j=jets[i];Patch p=patch[j.slot];
            double age=t-j.start,tail=Math.Max(0,t-j.stop);
            bool cut=t>=j.stop;
            double high=j.top-Fall(tail,j.velocity),low=j.top-Fall(Math.Max(0,age),j.velocity);
            double r=j.radius*Math.Sqrt(.18+.82*j.rate);
            double landing=surface+.00051*Clip(feed[j.slot]*8);
            if(low<=landing&&high>landing){
                double x,z;Axis(j,t,1,out x,out z);
                flowX=p.sourceX=x/radius;flowZ=p.sourceZ=z/radius;
                double speed=Math.Sqrt(j.velocity*j.velocity+19.62*(j.top-landing));
                jetAngle=j.phase+.22*S(age*5+j.phase);
                jetBreadth=(.0029+r*1.63)/radius;
                if(!j.direct){
                    ImpactAt(t,flowX,flowZ,r*.91,speed,.64,jetAngle,p.thickness);j.direct=true;
                }
                double modulation=.94+.035*S(age*17.7+jetAngle)+.025*C(age*27.1);
                double decay=cut?Ease((high-landing)/.018):1;
                forceAtSurface=Math.Max(forceAtSurface,modulation*decay*(.28+.72*j.rate)/Math.Sqrt(p.thickness));
            }
            DrawColumn(j.body,high,Math.Max(low,landing-.0035),j.top,r,j.velocity,low>landing,cut,false,t,j);
            if(!cut)continue;
            bool merged=BeadMotion(j,j.drop,t,surface,false);
            bool all=BeadMotion(j,j.satellite,t,surface,true);
            if(merged&&all){Release(j);jets.RemoveAt(i);}
        }
        Jet queueJet=current??ending;
        if(queueJet!=null){
            double travel=Flight(queueJet.top-surface,queueJet.velocity);
            inFlight.Enqueue(new Dose{at=t+travel,a=a,b=b,c=c});
        }
        while(inFlight.Count>0&&inFlight.Peek().at<=t){
            Dose d=inFlight.Dequeue();SetFeed(d.a,d.b,d.c);
        }
        if(current==null&&inFlight.Count==0)SetFeed(a,b,c);
        return forceAtSurface;
    }
    // Wet transport in normalized can coordinates. Two persistent layers carry
    // three pigment weights and a measure of how much work each parcel has
    // experienced. The orbit drives these same currents and the moving mesh.
    const int CellCount=12, DyeSize=448, MomentumSize=160;
    Material transport;
    RenderTexture surfaceDye,returnDye,surfaceSpare,returnSpare,prediction,flowField,flowSpare;
    bool engaged,driveConnected;
    double drivenX,drivenY,drivenPhase,previousPhase,formerX,formerY,formerLevel;
    double tiltX,tiltZ,tiltDX,tiltDZ,crossTilt,stretchTilt,crossSpeed,stretchSpeed;
    double momentum,driftX,driftZ,spin,recirc,shearU,shearV,wake;
    sealed class Cell
    {
        public double x,z,u,v,core,strength,spin,sign,pressure,slip,extra;
    }
    readonly Cell[] cells=new Cell[CellCount];
    readonly Vector4[] fieldCells=new Vector4[CellCount];
    public void Drive(float orbitX,float orbitY,float orbitPhaseRadians)
    {
        driveConnected=true;drivenX=orbitX;drivenY=orbitY;drivenPhase=orbitPhaseRadians;
    }
    void ResetTransport()
    {
        engaged=driveConnected=false;
        formerX=formerY=formerLevel=drivenX=drivenY=drivenPhase=previousPhase=0;
        tiltX=tiltZ=tiltDX=tiltDZ=crossTilt=stretchTilt=crossSpeed=stretchSpeed=0;
        momentum=driftX=driftZ=spin=recirc=shearU=shearV=wake=0;
        if(coating)liquid.SetFloat("_Carried",0);
        for(int i=0;i<CellCount;i++){
            var c=cells[i]??(cells[i]=new Cell());
            double a=Range(0,Tau),r=Range(.23,.78);
            c.x=r*C(a);c.z=r*S(a);
            c.u=c.v=c.spin=0;c.core=Range(.155,.35);c.core*=c.core;
            c.sign=(i%2==0?1:-1)*stir.x;
            c.strength=c.sign*Range(.152,.248);
            c.pressure=Range(-.86,.86);c.slip=Range(.59,1.18);c.extra=Range(.76,1.29);
        }
    }
    static RenderTexture Plane(string name,int edge)
    {
        var rt=new RenderTexture(edge,edge,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
        rt.name=name;rt.wrapMode=TextureWrapMode.Clamp;rt.filterMode=FilterMode.Bilinear;
        rt.useMipMap=false;rt.autoGenerateMips=false;rt.Create();return rt;
    }
    static void Discard(RenderTexture plane){
        if(plane){plane.Release();Destroy(plane);}
    }
    static void Flip(ref RenderTexture a,ref RenderTexture b){var saved=a;a=b;b=saved;}
    Vector4 Pool(int i){
        return new Vector4((float)px[i],(float)pz[i],(float)spread[i],(float)patch[i].phase);
    }
    void BeginTransport()
    {
        engaged=true;
        for(int n=0;n<3;n++){
            Patch p=patch[n];Cell c=cells[n];
            c.x=px[n]+.058*p.xAxis;c.z=pz[n]+.058*p.zAxis;
            c.core=spread[n]*spread[n]+.031;
            c.strength*=1.21/p.thickness;
            c.pressure=.68*p.turn+.38*c.pressure;
        }
        // Smaller return currents begin at the flanks of the slicks. They
        // subsequently follow the flow, winding around the broader crests.
        for(int n=8;n<CellCount;n++){
            int k=(n-8)%3;Patch p=patch[k];Cell c=cells[n];
            double side=n==11?-1:1;
            c.x=px[k]+side*spread[k]*p.zAxis;
            c.z=pz[k]-side*spread[k]*p.xAxis;
            c.core=Range(.105,.169);c.core*=c.core;
            c.strength=-cells[k].sign*Range(.082,.128);
            c.slip=Range(1.14,1.39);
        }
        if(!transport)return;
        if(!surfaceDye){
            surfaceDye=Plane("Top film",DyeSize);returnDye=Plane("Returning film",DyeSize);
            surfaceSpare=Plane("Top transport",DyeSize);returnSpare=Plane("Deep transport",DyeSize);
            prediction=Plane("Backtrace",DyeSize);flowField=Plane("Momentum",MomentumSize);flowSpare=Plane("Velocity",MomentumSize);
        }
        RenderTexture saved=RenderTexture.active;
        RenderTexture.active=flowField;GL.Clear(false,true,Color.clear);
        transport.SetVector("_PatchA",Pool(0));transport.SetVector("_ShapeA",Shape(0));
        transport.SetVector("_PatchB",Pool(1));transport.SetVector("_ShapeB",Shape(1));
        transport.SetVector("_PatchC",Pool(2));transport.SetVector("_ShapeC",Shape(2));
        transport.SetFloat("_Layer",0);
        Graphics.Blit(Texture2D.blackTexture,surfaceDye,transport,0);
        transport.SetFloat("_Layer",1);
        Graphics.Blit(Texture2D.blackTexture,returnDye,transport,0);
        RenderTexture.active=saved;
        liquid.SetTexture("_Distribution",surfaceDye);liquid.SetFloat("_Carried",1);
    }
    // Forced, damped first and second slosh modes. Parameters are bounded
    // for the two fill depths and headspaces. Vertical drive alters restoring
    // force, while horizontal acceleration excites the free surface.
    static void Oscillate(ref double state,ref double rate,double target,double w,double drag,double dt){
        rate+=(target-state)*w*w*dt;rate/=1+drag*w*dt;
        state+=dt*rate;
    }
    void Currents(double dt,double ax,double ay,double energy,double omega)
    {
        double w=Math.Sqrt(9.81*1.841/radius)*Math.Sqrt(Math.Max(.54,1-.34*ay));
        double lag=1-Math.Exp(-dt*3.48);
        momentum+=(energy-momentum)*lag;
        double left=0,right=0,side=0;
        for(int n=0;n<CellCount;n++){
            Cell c=cells[n];
            left+=c.spin*c.x;right+=c.spin*c.z;side+=c.u*c.z-c.v*c.x;
        }
        double gain=big?2.97:2.31;
        double qx=gain*ax+.16*tiltDZ/w+.26*left;
        double qz=(.85+.38*stir.z)*stir.x*ay-.25*tiltDX/w+.35*right+.36*ax*S(stir.y);
        Oscillate(ref tiltX,ref tiltDX,qx,w,.63,dt);
        Oscillate(ref tiltZ,ref tiltDZ,qz,w*.94,.57,dt);
        Oscillate(ref crossTilt,ref crossSpeed,.39*ay-.82*left+.32*tiltX*tiltZ,w*1.41,.52,dt);
        Oscillate(ref stretchTilt,ref stretchSpeed,.28*ax+.62*right+.28*(tiltX*tiltX-tiltZ*tiltZ),w*1.62,.64,dt);
        // Wash across the surface changes direction as the walls return it.
        // Slowly moving vorticity centres interact and are carried by their
        // neighbours. This is a reduced-order viscous flow, not a CFD solve.
        double push=1-Math.Exp(-dt*12.1);
        driftX+=push*(.42*tiltDZ/w-.37*right+.096*ax-driftX);
        driftZ+=push*(-.47*tiltDX/w+.39*left+.16*ay-driftZ);
        shearU+=push*(.47*stretchTilt+.19*right-.29*tiltX-shearU);
        shearV+=push*(.54*crossTilt+.46*left+.28*tiltZ-shearV);
        double swirlTarget=stir.x*momentum*(.365*stir.w+.074*omega/30)+.16*left-.057*side;
        spin+=(swirlTarget-spin)*lag;
        recirc+=(.41*spin+.19*right-recirc)*lag*.68;
        for(int n=0;n<CellCount;n++){
            Cell c=cells[n];double x=c.x,z=c.z,d=x*x+z*z,wall=1-d;
            double potential=driftX*x+driftZ*z+shearU*x*z+.5*shearV*(x*x-z*z)+spin;
            double du=driftX+shearU*z+shearV*x;
            double dv=driftZ+shearU*x-shearV*z;
            for(int k=0;k<CellCount;k++){
                if(k==n)continue;
                Cell other=cells[k];double a=x-other.x,b=z-other.z;
                double inv=1/(a*a+b*b+other.core);
                double psi=other.spin*other.core*inv;
                potential+=psi;du-=2*psi*a*inv;dv-=2*psi*b*inv;
            }
            double slip=.64*c.slip;
            double tx=slip*(2*z*potential-wall*dv);
            double tz=slip*(wall*du-2*x*potential);
            double turn=1-Math.Exp(-dt*7*c.extra);
            c.u+=(tx-c.u)*turn;c.v+=(tz-c.v)*turn;
        }
        for(int i=0;i<CellCount;i++){
            Cell c=cells[i];
            c.x+=c.u*dt;c.z+=c.v*dt;
            double r=Math.Sqrt(c.x*c.x+c.z*c.z);
            if(r>.812){
                c.x*=.812/r;c.z*=.812/r;
                double drift=(c.u*c.x+c.v*c.z)/(.812*.812);
                c.u-=c.x*drift;c.v-=c.z*drift;
            }
            double bearing=c.x*ax+c.z*ay;
            double shear=c.x*driftZ-c.z*driftX;
            double pump=c.strength*(momentum+.32*bearing+.47*shear);
            pump+=.135*c.pressure*(c.x*crossTilt+c.z*stretchTilt);
            c.spin+=(pump-c.spin)*(1-Math.Exp(-dt*(3.7+3.1*c.slip)));
            fieldCells[i]=new Vector4((float)c.x,(float)c.z,(float)c.core,(float)c.spin);
        }
        wake=Math.Max(momentum,Math.Abs(tiltX)+Math.Abs(tiltZ)+Math.Abs(crossTilt)+Math.Abs(stretchTilt));
    }
    void Advect(RenderTexture from,RenderTexture to,RenderTexture across,int layer){
        transport.SetFloat("_Layer",layer);transport.SetTexture("_Across",across);
        transport.SetTexture("_Prediction",Texture2D.blackTexture);
        Graphics.Blit(from,prediction,transport,2);
        transport.SetTexture("_Prediction",prediction);
        Graphics.Blit(from,to,transport,3);
    }
    void FollowDrive(double dt,double shake,double mix){
        if(!engaged&&shake>.000001)BeginTransport();
        if(!engaged||dt<=0)return;
        if(shake==0&&oldMotion==0&&wake<.00075){
            if(wake!=0){wake=0;meshDirty=true;}
            return;
        }
        int steps=Math.Max(1,(int)Math.Ceiling(dt*82));
        double step=dt/steps;
        double freq=big?4.65:5.15;
        double delta=driveConnected?drivenPhase-previousPhase:Tau*freq*(.55+.45*shake)*dt;
        if(Math.Abs(delta)>44*dt)delta=Tau*freq*(.55+.45*shake)*dt;
        double omega=Math.Abs(delta/dt);
        double end=driveConnected?drivenPhase:previousPhase+delta;
        double ampX=driveConnected?drivenX:.013*shake*S(end);
        double ampY=driveConnected?drivenY:.007*shake*C(end);
        bool carry=transport&&mix<1;
        RenderTexture saved=carry?RenderTexture.active:null;
        for(int k=0;k<steps;k++){
            double f=(k+.5)/steps;
            double levelNow=formerLevel+f*(shake-formerLevel);
            double phase=end-delta*(1-f);
            double x=formerX+f*(ampX-formerX);
            double y=formerY+f*(ampY-formerY);
            // Reconstruct the curved orbit between drive samples. Measured
            // travel still wins at both endpoints and at high frame rates.
            x+=.013*(levelNow*S(phase)-(formerLevel*S(end-delta)*(1-f)+shake*S(end)*f));
            y+=.007*(levelNow*C(phase)-(formerLevel*C(end-delta)*(1-f)+shake*C(end)*f));
            double ax=x*omega*omega/12,ay=y*omega*omega/6.45;
            double power=Clip(levelNow*omega/(freq*Tau));
            Currents(step,ax,ay,power,omega);
            if(!carry)continue;
            double work=levelNow*omega/(Tau*(big?31:29));
            transport.SetVector("_Step",new Vector4((float)step,(float)power,(float)ay,(float)work));
            transport.SetVector("_Drift",new Vector4((float)driftX,(float)driftZ,(float)spin,(float)recirc));
            transport.SetVector("_Shear",new Vector4((float)shearU,(float)shearV,(float)(10.8/patch[1].thickness),(float)wake));
            transport.SetVectorArray("_Cells",fieldCells);
            transport.SetTexture("_Velocity",Texture2D.blackTexture);
            Graphics.Blit(flowField,flowSpare,transport,1);
            Flip(ref flowField,ref flowSpare);transport.SetTexture("_Velocity",flowField);
            Advect(surfaceDye,surfaceSpare,returnDye,0);
            Advect(returnDye,returnSpare,surfaceDye,1);
            Flip(ref surfaceDye,ref surfaceSpare);Flip(ref returnDye,ref returnSpare);
        }
        if(carry){
            RenderTexture.active=saved;
            liquid.SetTexture("_Distribution",surfaceDye);
        }
        previousPhase=end;formerX=ampX;formerY=ampY;formerLevel=shake;meshDirty=true;
    }
    double Wave(double x,double z){
        double main=x*tiltX+z*tiltZ;
        double h=main+.78*(crossTilt*x*z+.5*stretchTilt*(x*x-z*z));
        double dynamic=0;
        for(int i=0;i<CellCount;i++){
            Cell c=cells[i];double dx=x-c.x,dz=z-c.z;
            double kernel=c.core/(c.core+dx*dx+dz*dz);
            dynamic+=kernel*(c.spin*(1.44+1.58*(dz*c.u-dx*c.v))-1.1*c.spin*c.spin);
        }
        h+=.91*dynamic+.46*(z*driftX-x*driftZ);
        // A soft bound leaves headroom under the crimp and inside camera.
        return (big?.0138:.0081)*h/Math.Sqrt(.78+h*h);
    }
    void Texture(double t,double mix,double shake)
    {
        if(coating){
            liquid.SetVector("_Pool0",Pool(0));liquid.SetVector("_Pool1",Pool(1));liquid.SetVector("_Pool2",Pool(2));
            liquid.SetVector("_Shape0",Shape(0));liquid.SetVector("_Shape1",Shape(1));liquid.SetVector("_Shape2",Shape(2));
            liquid.SetVector("_Inlet",new Vector4((float)flowX,(float)flowZ,(float)jetBreadth,(float)jetAngle));
            liquid.SetVector("_Motion",new Vector4((float)mix,(float)momentum,(float)velocity,(float)shake));
            lastMapTime=t;textureDirty=false;return;
        }
        // Basic material fallback on devices without the custom coating.
        const int cream=0xf4efe7;
        int goal=Pack(paint),c0=Pack(Tints[0]),c1=Pack(Tints[1]),c2=Pack(Tints[2]);
        for(int iy=0,k=0;iy<Res;iy++)for(int ix=0;ix<Res;ix++,k++){
            double z=(iy+.5)*2/Res-1,x=(ix+.5)*2/Res-1,r=textureR[k];
            int shade=cream;
            if(mix<1&&r<1.025){
                for(int j=0;j<3;j++){
                    if(feed[j]<=0)continue;
                    double edge=-EdgeDistance(j,x,z);
                    if(edge<-.015)continue;
                    shade=Lerp(shade,j==0?c0:j==1?c1:c2,Ease((edge+.012)/.022));
                }
            }
            shade=Lerp(shade,goal,Ease(mix));
            tintMap[k]=Col(Lerp(0x12191d,shade,1-.19*Ease((r-.882)*9)));
        }
        film.SetPixels32(tintMap);film.Apply(true,false);
        lastMapTime=t;textureDirty=false;
    }
    void Surface(double t,double fill,double mixing,double force,double shake)
    {
        int activeHits=PrepareHits(t);
        double scale=big?1.32:1;
        double nx0=C(jetAngle),nz0=S(jetAngle);
        for(int i=0;i<points.Length;i++){
            double x=ux[i],z=uz[i],r=dist[i];
            double y=fill+meniscus[i];
            if(force>.001&&r<.36){
                double u=(x-flowX)/jetBreadth,v=(z-flowZ)/jetBreadth;
                double a=(u*nx0+v*nz0)*.91,b=(v*nx0-u*nz0)*1.08;
                double d=Math.Sqrt(a*a+b*b)+.08*a+.042*b*S(2.3*a+jetAngle);
                double depth=force*(big?.00273:.00205);
                y+=depth*(-Bell(d/.84)+(.32+.049*a-.062*b)*Bell((d-1.27)/.46));
            }
            if(activeHits>0&&r<.69)y+=ImpactHeight(x,z);
            if(dipPress>.001){
                double dx=x-dipX,dz=z-dipZ;
                double edgeDist=Math.Abs(.71*dx-.704*dz);
                double sideDist=Math.Abs(.704*dx+.71*dz);
                y+=dipPress*.0014*Bell(edgeDist/.052)*Clip((halfCard/radius+.052-sideDist)*17);
            }
            if(mixing<.048&&r<.98){
                for(int j=0;j<3;j++){
                    if(feed[j]<=0)continue;
                    double d=EdgeDistance(j,x,z);
                    if(d<.033)y+=scale*(.00038*Ease((.033-d)/.056)+(.00011+.00012*patch[j].wet)*Bell(d/.020))*
                        (1-mixing/.048)*Clip(spread[j]*55);
                }
            }
            if(engaged&&wake>0)y+=Wave(x,z);
            height[i]=y;points[i]=V(x*radius,y,z*radius);
        }
        for(int j=0;j<Rings;j++)for(int k=0;k<Sides;k++){
            int i=j*Sides+k+1;
            int before=j*Sides+(k+Sides-1)%Sides+1,after=j*Sides+(k+1)%Sides+1;
            int lo=j==0?0:i-Sides,hi=j==Rings-1?i:i+Sides;
            double tx=(ux[after]-ux[before])*radius,ty=height[after]-height[before],tz=(uz[after]-uz[before])*radius;
            double ax=(ux[hi]-ux[lo])*radius,ay=height[hi]-height[lo],az=(uz[hi]-uz[lo])*radius;
            double nx=ty*az-tz*ay,ny=tz*ax-tx*az,nz=tx*ay-ty*ax;
            double inv=1/Math.Sqrt(nx*nx+ny*ny+nz*nz);
            norms[i]=V(nx*inv,ny*inv,nz*inv);
        }
        // The polar origin shares its slope with the surrounding film.
        // Forcing a vertical normal here creates a stationary spark in a wave.
        double diameter=dist[1]*radius*2;
        norms[0]=V(height[1+Sides/2]-height[1],diameter,
            height[1+3*Sides/4]-height[1+Sides/4]).normalized;
        skin.vertices=points;skin.normals=norms;skin.RecalculateBounds();
        meshDirty=false;
    }
    public void Tick(float seconds,float d1,float d2,float d3,int active,float flow,float mix,float shake,float nozzleY)
    {
        if(!pot)return;
        Simulate(seconds,d1,d2,d3,active,flow,mix,shake,nozzleY);
    }
    void Simulate(double seconds,double dose1,double dose2,double dose3,int active,double flow,double mix,double shake,double nozzleY)
    {
        double dt=last<0?0:Math.Min(.10,Math.Max(0,seconds-last));last=seconds;
        mix=Clip(mix);shake=Clip(shake);
        double fill=Fill();
        double force=Emit(seconds,Clip(dose1),Clip(dose2),Clip(dose3),active,Clip(flow),nozzleY,fill);
        RelaxPatches(dt);
        double prior=velocity;
        velocity+= (force-velocity)*(1-Math.Exp(-dt*(force>velocity?52:20)));
        if(velocity<.001)velocity=0;
        double previous=oldMotion;
        oldMotion=shake>=oldMotion?shake:shake+(oldMotion-shake)*Math.Exp(-dt*5.6);
        if(oldMotion<.001)oldMotion=0;
        FollowDrive(dt,shake,mix);
        bool changing=mix!=oldShade;
        if(coating&&(changing||textureDirty||velocity>0||prior>0||oldMotion>0||previous>0)){
            Texture(seconds,mix,oldMotion);mapPending=false;
        }else if(textureDirty||changing)mapPending=true;
        if((mapPending&&((mix==1||mix==0)||seconds-lastMapTime>.026))||
           (oldMotion>0&&mix>.001&&mix<.96&&seconds-lastMapTime>.035))
            {Texture(seconds,mix,oldMotion);mapPending=false;}
        if(meshDirty||changing||velocity>0||prior>0||oldMotion>0||previous>0||seconds-impact<1.52){
            fill=Fill();
            Surface(seconds,fill,mix,velocity,oldMotion);
        }
        oldShade=mix;
    }
    // Wet paint is laid down in 3D in local coordinates on the metal lid.
    const int Lanes=48,Stride=Lanes+1;
    sealed class Mark
    {
        public Mesh mesh;
        public List<Vector3> vertices=new List<Vector3>(2048),normals=new List<Vector3>(2048);
        public List<int> ids=new List<int>(12288);
        public double x,z,alongX=.88,alongZ=-.475,d,phase;
        public bool dry;
    }
    Mark mark;
    int strokeIndex;
    double halfCard;
    double dipX,dipZ,dipPress;
    int dipStage;
    MeshRenderer cardRenderer;
    bool loaded;
    Column dipThread;
    static Vector3 CardPoint(double along,double y,double side){return V(along+.52*y,y,side);}
    static void Face(List<Vector3> buf,List<int> triangles,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
    {
        int i=buf.Count;buf.Add(a);buf.Add(b);buf.Add(c);buf.Add(d);
        Quad(triangles,i,i+1,i+2,i+3);
    }
    static void CardLayer(List<Vector3> p,List<int> t,double d0,double d1,double y0,double y1,double w)
    {
        Vector3 a=CardPoint(d0,y0,-w),b=CardPoint(d0,y0,w),c=CardPoint(d0,y1,w),d=CardPoint(d0,y1,-w);
        Vector3 e=CardPoint(d1,y0,-w),f=CardPoint(d1,y0,w),g=CardPoint(d1,y1,w),h=CardPoint(d1,y1,-w);
        Face(p,t,a,b,c,d);Face(p,t,h,g,f,e);Face(p,t,a,d,h,e);Face(p,t,b,f,g,c);
        Face(p,t,a,e,f,b);Face(p,t,d,c,g,h);
    }
    void MakeCard()
    {
        cardboard=Node(lid,"Loaded cardboard");
        double h=big?.085:.063;
        var pos=new List<Vector3>();var tri=new List<int>();var tan=new List<int>();var wet=new List<int>();
        CardLayer(pos,tri,-.00083,.00083,.0004,h-.00015,halfCard*.996);
        CardLayer(pos,tan,-.00114,-.00083,.0002,h,halfCard);
        CardLayer(pos,tan,.00083,.00114,.0002,h,halfCard);
        double uptake=big?.0085:.0058;
        CardLayer(pos,wet,-.00146,.00146,0,uptake,halfCard*.997);
        // A rounded, uneven wetting line at the absorbent cut edge.
        for(int j=0;j<36;j++){
            double z0=halfCard*(j/18.0-1)*.996,z1=halfCard*((j+1)/18.0-1)*.996;
            double y0=uptake+.00068+.00036*C(j*.82)+.00032*S(j*1.84);
            double y1=uptake+.00068+.00036*C((j+1)*.82)+.00032*S((j+1)*1.84);
            Face(pos,wet,CardPoint(-.00148,uptake-.0009,z0),CardPoint(-.00148,uptake-.0009,z1),
                CardPoint(-.00115,y1,z1),CardPoint(-.00115,y0,z0));
            Face(pos,wet,CardPoint(.00115,y0,z0),CardPoint(.00115,y1,z1),
                CardPoint(.00148,uptake-.0009,z1),CardPoint(.00148,uptake-.0009,z0));
        }
        var grain=new System.Random(5628);
        for(int j=0;j<198;j++){
            double y=.001+grain.NextDouble()*(h-.003),z=(grain.NextDouble()*2-1)*(halfCard-.0008);
            double len=.00028+.001*grain.NextDouble();
            int at=pos.Count;
            pos.Add(CardPoint(-.001165,y,z));pos.Add(CardPoint(-.001165,y+.00008,z+.00011));
            pos.Add(CardPoint(-.001165,y+len,z+(grain.NextDouble()-.5)*.0008));
            Tri(tri,at,at+2,at+1);
        }
        for(int j=0;j<27;j++){
            double y=.001+(h-.002)*j/27;
            for(int side=-1;side<=1;side+=2){
                int at=pos.Count;
                pos.Add(CardPoint(-.0008,y,side*halfCard));pos.Add(CardPoint(.0008,y+.00075,side*halfCard));
                pos.Add(CardPoint(-.0008,y+.00155,side*halfCard));Tri(tri,at,at+1,at+2);
            }
        }
        Mesh mesh=new Mesh{name="Kraft card and wet edge"};trails.Add(mesh);
        mesh.SetVertices(pos);mesh.subMeshCount=3;mesh.SetTriangles(tan,0);mesh.SetTriangles(tri,1);mesh.SetTriangles(wet,2);
        mesh.RecalculateNormals();mesh.RecalculateBounds();
        cardboard.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        cardRenderer=cardboard.gameObject.AddComponent<MeshRenderer>();
        loaded=false;
        cardRenderer.sharedMaterials=new[]{kraft,edge,kraft};cardRenderer.shadowCastingMode=ShadowCastingMode.On;
        filmObjects.Add(cardboard.gameObject);
    }
    void LoadCard()
    {
        if(loaded)return;
        cardRenderer.sharedMaterials=new[]{kraft,edge,pigment};loaded=true;
    }
    // The same physical card travels into the can and then onto the lid.
    public void Dip(float progress)
    {
        if(!pot||mark!=null)return;
        double t=Clip(progress);
        if(t>=.99999){
            if(cardboard){
                cardboard.gameObject.SetActive(false);
                cardboard.SetParent(lid,false);
            }
            if(dipThread!=null)dipThread.draw.enabled=false;
            if(coating)liquid.SetVector("_Card",Vector4.zero);
            dipPress=0;meshDirty=true;return;
        }
        if(!cardboard)MakeCard();
        if(cardboard.parent!=pot)cardboard.SetParent(pot,false);
        cardboard.gameObject.SetActive(true);
        double enter=Ease(t/.34),pull=Ease((t-.33)/.17);
        double lift=Ease((t-.52)/.235),away=Ease((t-.755)/.245);
        dipX=1.83*(1-enter)+.145-.18*pull+.20*lift+2.52*away;
        dipZ=-.08+.135*pull-.09*lift-.22*away;
        double fill=Fill();
        double gap=(big?.128:.105)*(1-enter)-(big?.010:.0075)*enter+
            (big?.071:.052)*lift+(big?.15:.12)*away;
        cardboard.localRotation=Quaternion.Euler(0,(float)(-39-8*pull+15*lift),0);
        cardboard.localPosition=V(dipX*radius,fill+gap,dipZ*radius);
        dipPress=Clip((.0015-gap)/.006);
        if(coating)liquid.SetVector("_Card",new Vector4((float)dipX,(float)dipZ,(float)Clip((.032-gap)/.038),0));
        if(dipPress>0||dipStage==1)meshDirty=true;
        if(gap<-.001&&dipStage==0){dipStage=1;Hit(last,.68,dipX,dipZ);}
        if(gap<-(big?.0084:.0057))LoadCard();
        if(dipStage==1&&gap>0){dipStage=2;Hit(last,.78,dipX,dipZ);}
        if(dipStage==2&&gap<.031){
            if(dipThread==null){
                dipThread=JetMesh(-1,"Wet thread");
                permanent.Add(dipThread.mesh);
            }
            dipThread.draw.transform.localPosition=V(dipX*radius,0,dipZ*radius);
            double w=(big?.00245:.00185);
            if(gap<.014){
                DrawColumn(dipThread,fill+gap+.00055,fill-.001,fill+gap,w*(1-.58*gap/.014),.25,false,false,false,t);
            }else{
                double f=(gap-.014)/.017,y=fill+.009-.012*f*f,h=.005-.002*Ease(f*3);
                DrawColumn(dipThread,y+h,y-h,y+h,w*.88,.15,true,true,true,t);
            }
        }else if(dipThread!=null)dipThread.draw.enabled=false;
    }
    void PlaceCard()
    {
        cardboard.localPosition=V(mark.x,.00046,mark.z);
        cardboard.localRotation=Quaternion.Euler(0,(float)(Math.Atan2(mark.alongZ,mark.alongX)*180.0/Math.PI),0);
    }
    void Row(double lift)
    {
        Mark m=mark;
        int start=m.vertices.Count;
        double wet=1-.52*Clip(m.d/(radius*1.65));
        double h=big?.00077:.00062;
        double reach=radius*.949;
        for(int j=0;j<=Lanes;j++){
            double f=j/(double)Lanes,t=f*2-1,abs=Math.Abs(t);
            double grain=.52*S(j*.74+m.phase)+.26*C(j*1.31)+.22*S(j*2.176+m.phase);
            double ridge=Bell((abs-.94)*21),w=halfCard*(.92+.08*wet);
            double irregular= .00023*S(m.d*212+t*7)+.000095*S(m.d*369+t*2.3);
            double off=w*t+irregular;
            double lead=.0023*(grain+.5)+.0018*abs*abs;
            double tip=.0014*lift*(1+.41*C(t*11)+.17*grain);
            double pull=lead*Clip(1-m.d/.008)+tip;
            double x=m.x+m.alongX*pull-m.alongZ*off,z=m.z+m.alongZ*pull+m.alongX*off;
            double len=x*x+z*z;
            if(len>reach*reach){double inv=reach/Math.Sqrt(len);x*=inv;z*=inv;}
            double shape=(.93+.103*grain+.05*S(t*22+m.d*78)+.56*ridge)*wet;
            shape*=1+.2*Bell((m.d-.002)/.0014);
            if(lift>0)shape=(shape+.89*S(lift*Math.PI))*Clip((1-lift)*4.9);
            if(j==0||j==Lanes||start==0)shape=.012;
            m.vertices.Add(V(x,.000098+h*shape,z));
            double cross=.094*S(j*.91+m.phase)+.032*S(j*.61+m.d*39);
            if(abs>.85)cross+=.42*Math.Sign(t)*S((abs-.925)*26);
            double along=lift>0?-.48*C(lift*Math.PI):-.044*Bell(m.d/.002);
            double nx=m.alongX*along-m.alongZ*cross,nz=m.alongZ*along+m.alongX*cross;
            double norm=1/Math.Sqrt(nx*nx+1+nz*nz);
            m.normals.Add(V(nx*norm,norm,nz*norm));
            if(start>0&&j>0){
                int i=start+j-1,a=i-Stride;
                Tri(m.ids,a,a+1,i+1);Tri(m.ids,a,i+1,i);
            }
        }
    }
    void PublishMark()
    {
        mark.mesh.SetVertices(mark.vertices);mark.mesh.SetNormals(mark.normals);
        mark.mesh.SetTriangles(mark.ids,0);mark.mesh.RecalculateBounds();
    }
    void SlideTo(double x,double z)
    {
        double dx=x-mark.x,dz=z-mark.z,dist=Math.Sqrt(dx*dx+dz*dz);
        if(dist<.00037)return;
        double ax=dx/dist,az=dz/dist;
        if(mark.vertices.Count==0){
            mark.alongX=ax;mark.alongZ=az;Row(0);
        }
        double sign=ax*mark.alongX+az*mark.alongZ<0?-1:1;
        int parts=Math.Max(1,(int)Math.Ceiling(dist/.0027));
        for(int j=1;j<=parts;j++){
            double s=Math.Min(.42,dist/parts/.014);
            double a=(1-s)*mark.alongX+s*sign*ax,b=(1-s)*mark.alongZ+s*sign*az;
            double inv=1/Math.Sqrt(a*a+b*b);
            mark.alongX=a*inv;mark.alongZ=b*inv;
            mark.x+=dx/parts;mark.z+=dz/parts;mark.d+=dist/parts;
            Row(0);
        }
        PublishMark();PlaceCard();
    }
    void FinishStroke()
    {
        if(mark==null||mark.dry)return;
        if(mark.vertices.Count==0)SlideTo(mark.x+.004,mark.z-.002);
        for(int k=1;k<=6;k++)Row(k/6.0);
        PublishMark();mark.dry=true;
    }
    public void Stroke(float x,float z,bool down)
    {
        if(!lid)return;
        Swipe(x,-z,down);
    }
    void Swipe(double x,double z,bool down)
    {
        if(!down){
            if(mark==null)return;FinishStroke();cardboard.gameObject.SetActive(false);mark=null;return;
        }
        if(double.IsInfinity(x)||double.IsInfinity(z)||double.IsNaN(x)||double.IsNaN(z))return;
        double dist=Math.Sqrt(x*x+z*z);
        if(mark==null&&dist>radius*.98)return;
        if(dist>radius*.915){x*=radius*.915/dist;z*=radius*.915/dist;}
        if(mark==null){
            if(!cardboard)MakeCard();
            if(cardboard.parent!=lid)cardboard.SetParent(lid,false);
            LoadCard();
            mark=new Mark{x=x,z=z,phase=++strokeIndex*1.47,mesh=new Mesh{name="Wet sample"}};
            mark.mesh.MarkDynamic();trails.Add(mark.mesh);
            filmObjects.Add(Attach(lid,mark.mesh,pigment,"Raised swipe").gameObject);
            PlaceCard();cardboard.gameObject.SetActive(true);return;
        }
        if(mark.d>radius*2.65||mark.vertices.Count>56000){
            FinishStroke();mark.x=x;mark.z=z;PlaceCard();return;
        }
        SlideTo(x,z);
    }
    public void ClearStroke()
    {
        if(dipThread!=null&&dipThread.draw)dipThread.draw.enabled=false;
        if(coating&&liquid)liquid.SetVector("_Card",Vector4.zero);
        dipPress=0;dipStage=0;cardRenderer=null;loaded=false;meshDirty=true;
        foreach(var o in filmObjects)if(o){o.SetActive(false);Destroy(o);}
        foreach(var m in trails)if(m)Destroy(m);
        filmObjects.Clear();trails.Clear();mark=null;cardboard=null;halfCard=big?.024:.0155;
    }
    void OnDestroy()
    {
        Discard(flowField);Discard(flowSpare);Discard(prediction);
        Discard(surfaceDye);Discard(surfaceSpare);Discard(returnDye);Discard(returnSpare);
        foreach(var jet in jets)Release(jet);
        foreach(var mesh in permanent)if(mesh)Destroy(mesh);
        foreach(var mesh in trails)if(mesh)Destroy(mesh);
        foreach(var mat in finishes)if(mat)Destroy(mat);
        if(film)Destroy(film);if(pot)Destroy(pot.gameObject);if(lid)Destroy(lid.gameObject);
    }
}

