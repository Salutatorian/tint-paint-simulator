using System;
using System.Collections;
using UnityEngine;

public sealed partial class PaintCounter : MonoBehaviour
{
    enum Operation { Idle,Dose,Settle,Withdraw,Seal,Door,Carry,Load,Shut,ClampDown,Shake,Brake,Unclamp,ExitDoor,Unload,Shelf,Open,Inspect,Reseat,Mark }
    enum Lens { Auto,Wide,Nozzle,Rim,Track,Chamber,Onboard,Inside,Top,Free }
    static readonly string[] LensNames={"Auto","Counter","Nozzle","Rim","Follow can","Shaker","Onboard","Inside","Lid","Walk"};
    struct Position {
        public double X,Y,Z;
        public Position(double x,double y,double z){X=x;Y=y;Z=z;}
        public Vector3 Physical{get{return World(X,Y,Z);}}
    }
    const double LeftX=-.441,RightX=.401,PI=Math.PI;
    readonly double[] doses=new double[3];
    Operation op;
    Lens lens=Lens.Free,effective;
    Camera cam;
    CharacterController player;
    Rig rig;
    WetPaint wet;
    CounterAudio sounds;
    Transform canShade,cartShade,lidShade;
    Color chosenColor=new Color32(0,104,101,255);
    Position bottom;
    bool largePail=true,livePaused,computer,wiping,hasMark,menuVisible,custom,pausedByFocus;
    double clockSec,progress,opTime,seat,hatch,grip,vx,vy,shakeLevel,angle,homogeneous,tintFlow,clackAfter;
    System.Random loadSample;
    double frequency,nominal,riseTime,coastTime,loadTrim,nextLoad,bearing,orbitX,orbitY,tilt;
    int tintIndex,activeFlow;
    float yaw,pitch;
    double CanH => largePail?.370:.195;
    double CanR => largePail?.151:.084;
    double Level => largePail?.345:.179;
    double ShelfY => largePail?.096:.226;
    double Roof => bottom.Y+CanH+.006;
    bool Running => op!=Operation.Idle&&op!=Operation.Mark;
    bool CanMark => op==Operation.Mark&&(effective==Lens.Top || effective==Lens.Track)&&!menuVisible&&!computer;
    static double Soft(double t){t=Math.Max(0,Math.Min(1,t));return t*t*(3-2*t);}
    static double Between(double a,double b,double t){return a+(b-a)*Soft(t);}
    void Awake(){
        QualitySettings.vSyncCount=0;Application.targetFrameRate=120;
        Application.runInBackground=false;
        cam=new GameObject("Live camera").AddComponent<Camera>();cam.tag="MainCamera";cam.farClipPlane=16;
        cam.backgroundColor=Color.white;cam.clearFlags=CameraClearFlags.SolidColor;
        cam.allowMSAA=true;cam.allowHDR=false;cam.gameObject.AddComponent<AudioListener>();
        var room=new Room(transform);room.Build();
        cartShade=room.Shadow("Cart contact",0,0,.5f,.48f,.52f,3.5f);
        canShade=room.Shadow("Container contact",0,0,.5f,.5f,.72f);
        lidShade=room.Shadow("Cover contact",0,0,.5f,.5f,.61f);
        rig=gameObject.AddComponent<Rig>();rig.Build();
        wet=gameObject.AddComponent<WetPaint>();wet.Build(rig.vessel,rig.cover);
        player=new GameObject("Walk").AddComponent<CharacterController>();player.radius=.135f;player.height=.32f;player.stepOffset=.005f;player.skinWidth=.01f;
        sounds=new CounterAudio(gameObject);
        ResetGame();
        StartChecks();
    }
    void ResetView(){
        player.enabled=false;touchSpeed=0;
        player.transform.position=new Vector3(-.51f,1.245f,-2.215f);yaw=11.4f;pitch=10.35f;
        player.enabled=true;
    }
    void ResetGame(){
        Unlock();FinishWipe();sounds.Stop();
        lens=Lens.Free;op=Operation.Idle;computer=custom=menuVisible=false;lastPointer=Input.mousePosition;buttonsUntil=0;
        ResetView();ResetMaterial();AimLive();
        Hint("Click to look   ·   WASD to walk   ·   E to use the computer",5.5f);
    }
    void ResetMaterial(){
        seat=hatch=grip=vx=vy=shakeLevel=homogeneous=angle=progress=opTime=clockSec=0;
        livePaused=hasMark=false;tintIndex=0;activeFlow=-1;tintFlow=0;
        Array.Clear(doses,0,doses.Length);
        bottom=new Position(LeftX,ShelfY,.152);
        rig.SetContainer(largePail);rig.SetColor(chosenColor);
        wet.ResetBatch(largePail,chosenColor);RenderWorld();
    }
    void BeginLive(Color shade){
        if(computer)largePail=pendingLarge;
        FinishWipe();Unlock();computer=custom=menuVisible=false;
        chosenColor=shade;chosenColor.a=1;lens=Lens.Auto;ResetMaterial();
        loadSample=new System.Random(Guid.NewGuid().GetHashCode());
        nominal=(largePail?4.65:5.15)*(.982+.036*loadSample.NextDouble());
        frequency=nominal*.55;
        angle=2*PI*loadSample.NextDouble();
        bearing=2*PI*loadSample.NextDouble();
        riseTime=.68+.11*loadSample.NextDouble();coastTime=.88+.11*loadSample.NextDouble();
        orbitX=.0124+.00060*loadSample.NextDouble();orbitY=.00665+.00035*loadSample.NextDouble();
        tilt=(loadSample.NextDouble()-.5)*.083;
        nextLoad=loadTrim=0;
        SetOperation(Operation.Dose);RenderWorld();AimLive();
        Hint("C  Next camera     ·     Tab  All cameras     ·     F  Walk",2.9f);
    }
    void RenderWorld(){
        rig.PoseHardware(bottom.Physical,(float)seat,(float)hatch,(float)grip,(float)vx,(float)vy);
        float side=bottom.X>.12 && bottom.Z<.649?(float)RightX:(float)bottom.X;
        float extra=Mathf.Clamp01(((float)bottom.Z-.65f)*5);
        cartShade.position=new Vector3(side-.152f*extra,.001f,-Mathf.Max(.65f,(float)bottom.Z));
        cartShade.localScale=new Vector3(Mathf.Lerp(.48f,.97f,extra),Mathf.Lerp(.46f,.70f,extra),1);
        canShade.position=bottom.Physical+Vector3.up*.00055f;
        canShade.localScale=new Vector3((float)CanR*2.83f,(float)CanR*2.83f,1);
        bool onTable=seat<.058;
        lidShade.gameObject.SetActive(onTable);
        if(onTable){
            lidShade.position=rig.cover.position-Vector3.up*(largePail?.0164f:.0074f);
            lidShade.localScale=new Vector3((float)CanR*2.63f,(float)CanR*2.63f,1);
        }
        wet.Drive((float)vx,(float)vy,(float)angle);
        wet.Tick((float)clockSec,(float)doses[0],(float)doses[1],(float)doses[2],activeFlow,(float)tintFlow,(float)homogeneous,(float)shakeLevel,(float)(.496-bottom.Y));
    }
    void Cue(string name){sounds.Cue(name);}
    void Update(){
        if(checkMode)return;
        if(!Application.isFocused||pausedByFocus)return;
        InputStep();
        if(Running&&!livePaused&&!computer)Advance(Math.Min(.08,Time.deltaTime));
        AimLive();
    }
    void SetOperation(Operation next){
        op=next;progress=opTime=0;clackAfter=0;
        if(op==Operation.Dose){activeFlow=tintIndex;tintFlow=1;Cue("pump");}
        if(op==Operation.Settle){activeFlow=-1;tintFlow=0;}
        if(op==Operation.Open)Cue("pry");
        if(op==Operation.Door||op==Operation.Shut||op==Operation.ExitDoor)Cue("door");
        if(op==Operation.ClampDown||op==Operation.Unclamp)Cue("actuator");
        if(op==Operation.Seal||op==Operation.Reseat)Cue("seat");
        if(op==Operation.Mark){
            lens=Lens.Auto;Unlock();Hint("Drag across the lid to leave a swatch",6);
        }
    }
    bool Travel(double seconds,double dt){progress=Math.Min(1,progress+dt/seconds);return progress>=1;}
    void TurnShaker(double dt){
        // A small variation in the load and crank alignment follows the actual
        // motion of the tray. The motor responds gradually rather than jittering.
        bool braking=op==Operation.Brake;
        int steps=Math.Max(1,(int)Math.Ceiling(dt*180));
        double step=dt/steps;
        for(int n=1;n<=steps;n++){
            double t=opTime-(steps-n)*step;
            shakeLevel=braking?1-Soft(t/coastTime):Soft(t/riseTime);
            nextLoad-=step;
            if(nextLoad<=0){loadTrim=(loadSample.NextDouble()-.5)*.044;nextLoad=.18+.24*loadSample.NextDouble();}
            double response=.55+.45*shakeLevel;
            double drive=nominal*response*(1+loadTrim+.021*Math.Sin(angle+bearing));
            frequency+=(drive-frequency)*(1-Math.Exp(-step/(largePail?.083:.062)));
            angle+=step*2*PI*frequency;
            if(!braking)homogeneous=Math.Min(1,homogeneous+step*shakeLevel*frequency/(largePail?31:29));
        }
        vx=orbitX*shakeLevel*Math.Sin(angle);
        vy=orbitY*shakeLevel*Math.Cos(angle+tilt);
        bottom.X=RightX+vx;bottom.Y=.379+vy;
    }
    void Advance(double dt){
        if(!Running||livePaused||computer)return;
        clockSec+=dt;opTime+=dt;
        bool done=false;
        vx=vy=0;
        switch(op){
            case Operation.Dose:
                double period=(largePail?1:.81)*(tintIndex==0?1.55:tintIndex==1?1.16:.83);
                tintFlow=.96+.04*Math.Cos(opTime*41);
                doses[tintIndex]=Math.Min(1,doses[tintIndex]+dt*tintFlow/period);
                if(opTime>=clackAfter){Cue("jet");clackAfter=opTime+.19;}
                if(doses[tintIndex]>=1)SetOperation(Operation.Settle);
                break;
            case Operation.Settle:
                if(clackAfter==0&&opTime>=(largePail?.216:.247)){Cue("drop");clackAfter=1;}
                if(opTime>.65){
                    if(tintIndex<2){tintIndex++;SetOperation(Operation.Dose);}
                    else SetOperation(Operation.Withdraw);
                }break;
            case Operation.Withdraw:
                done=Travel(1.14,dt);bottom.Z=Between(.152,.65,progress);break;
            case Operation.Seal:
                done=Travel(.84,dt);seat=Soft(progress);if(done)Cue("latch");break;
            case Operation.Door:
                done=Travel(.75,dt);hatch=Soft(progress);break;
            case Operation.Carry:
                done=Travel(1.58,dt);bottom.X=Between(LeftX,RightX,progress);
                bottom.Y=Between(ShelfY,.379,progress)+.068*Math.Sin(progress*PI);break;
            case Operation.Load:
                done=Travel(1.01,dt);bottom.Z=Between(.65,.095,progress);if(done)Cue("place");break;
            case Operation.Shut:
                done=Travel(.77,dt);hatch=1-Soft(progress);if(done)Cue("latch");break;
            case Operation.ClampDown:
                done=Travel((.851-(.385+CanH))/.22+.39,dt);grip=Soft(progress);if(done)Cue("place");break;
            case Operation.Shake:
            case Operation.Brake:
                TurnShaker(dt);
                if(opTime>=clackAfter&&shakeLevel>.02){Cue(shakeLevel<.55?"slowmotor":"motor");clackAfter=opTime+.17;}
                if(op==Operation.Shake){
                    if(homogeneous>=1)SetOperation(Operation.Brake);
                }else if(shakeLevel<.0001){done=true;bottom.X=RightX;bottom.Y=.379;vx=vy=shakeLevel=0;}
                break;
            case Operation.Unclamp:
                done=Travel(.82,dt);grip=1-Soft(progress);break;
            case Operation.ExitDoor:
                done=Travel(.82,dt);hatch=Soft(progress);break;
            case Operation.Unload:
                done=Travel(1.05,dt);bottom.Z=Between(.095,.65,progress);break;
            case Operation.Shelf:
                done=Travel(1.45,dt);bottom.X=Between(RightX,0,progress);bottom.Y=Between(.379,.740,progress);bottom.Z=Between(.65,.850,progress);
                hatch=1-Soft((progress-.26)/.74);if(done)Cue("place");break;
            case Operation.Open:
                done=Travel(1.16,dt);seat=1-Soft((progress-.16)/.84);break;
            case Operation.Inspect:
                done=Travel(2.25,dt);wet.Dip((float)progress);
                if(opTime>.89&&clackAfter==0){Cue("drop");clackAfter=1;}
                if(done)wet.Dip(1f);break;
            case Operation.Reseat:
                done=Travel(1.03,dt);seat=Soft(progress);if(done)Cue("latch");break;
        }
        if(done)SetOperation((Operation)((int)op+1));
        RenderWorld();
    }

    Lens AutoRig(){
        if(op==Operation.Idle)return Lens.Wide;
        if(op==Operation.Dose||op==Operation.Settle)return tintIndex==1?Lens.Rim:Lens.Nozzle;
        if(op==Operation.Withdraw||op==Operation.Seal||op==Operation.Door||op==Operation.Carry||op==Operation.Load)return Lens.Track;
        if(op==Operation.ClampDown&&progress>.76)return Lens.Onboard;
        if(op==Operation.Shake){
            if(homogeneous<.09)return Lens.Onboard;
            if(homogeneous>=.345&&homogeneous<.74)return Lens.Top;
            return Lens.Inside;
        }
        if(op==Operation.Unload||op==Operation.Shelf)return Lens.Track;
        if(op>=Operation.Open)return Lens.Top;
        return Lens.Chamber;
    }

    void RigView(Vector3 from,Vector3 at,double vertical,double near){
        cam.fieldOfView=(float)vertical;
        cam.nearClipPlane=(float)near;
        cam.transform.SetPositionAndRotation(from,Quaternion.LookRotation((at-from).normalized,Vector3.up));
    }
    static Vector3 World(double x,double y,double towardsUser){return new Vector3((float)x,(float)y,(float)-towardsUser);}
    void AimLive(){
        Lens requested=lens==Lens.Auto?AutoRig():lens;
        bool overhead=!computer&&requested==Lens.Top&&seat>=1&&op>=Operation.ClampDown&&op<=Operation.Unclamp;
        if(cam.orthographic!=overhead)cam.orthographic=overhead;
        if(computer){
            double monitorAngle=2*Math.Atan(.246/(.453*Math.Max(.21,cam.aspect)))*180/PI;
            RigView(World(LeftX,1.38,.737),World(LeftX,1.38,.284),Math.Max(38,monitorAngle),.004);return;
        }
        effective=requested;
        double r=CanR,h=CanH,px=bottom.X,py=bottom.Y,pz=bottom.Z;
        double surface=py+Level;
        if(effective==Lens.Free){
            cam.fieldOfView=54;cam.nearClipPlane=.016f;
            cam.transform.SetPositionAndRotation(player.transform.position,Quaternion.Euler(pitch,yaw,0));
            return;
        }
        if(effective==Lens.Wide){
            RigView(World(-.72,1.32,2.96),World(-.10,.80,.11),42,.016);
        }else if(effective==Lens.Nozzle){
            double lev=ShelfY+Level;
            double approach=lens==Lens.Auto&&op==Operation.Dose&&tintIndex==0?opTime/1.13:1;
            double near=largePail?.181:.218,raise=largePail?.489:.493;
            RigView(World(LeftX+Between(.054,.023,approach),Between(.544,raise,approach),.152+Between(.422,near,approach)),
                World(LeftX,Between(lev-.018,lev+(largePail?.012:.041),approach),.152),largePail?34:41,.0017);
        }else if(effective==Lens.Rim){
            if(seat>.05){
                RigView(World(px+.36*r,py+h-.005,pz+.43*r),World(px-.16*r,surface,pz),53,.0012);
            }else{
                RigView(World(px-.47*r,surface+.032,pz+.63*r),World(px,surface+.009,pz),42,.0012);
            }
        }else if(effective==Lens.Track){
            double shift=Soft((pz-.15)/.48);
            if(op==Operation.Mark)shift=1;
            RigView(World(px+.188,py+h*.63+.18+shift*.195,pz+.89),
                World(px,py+h*.54+.045,pz),40,.008);
        }else if(effective==Lens.Chamber){
            RigView(World(RightX+.014,.639,.978),World(RightX,.612,.11),41,.005);
        }else if(effective==Lens.Onboard){
            if(px<-.205&&pz<.485){
                RigView(World(px+.148,py+h*.64,pz+r+.131),World(px+.060,py+h*.61,pz),56,.0015);
            }else{
                RigView(World(px+r+.037,py+h*.54,pz+.115),World(px+r+.005,py+h*.6,pz-.076),62,.0015);
            }
        }else if(effective==Lens.Inside){
            RigView(World(px+.12*r,py+h-.002,pz+.578*r),World(px-.046*r,surface-.003,pz+.052*r),48,.00085);
        }else if(effective==Lens.Top){
            if(overhead){
                // Parallel rays just beneath the lid reveal a wider portion of
                // the actual wet mesh without clipping the can or the clamp.
                cam.nearClipPlane=.0006f;
                cam.orthographicSize=(float)(.862*r/Math.Sqrt(1+cam.aspect*cam.aspect));
                cam.transform.SetPositionAndRotation(World(px,py+h-.001,pz),Quaternion.Euler(90,0,0));
            }else if(op<=Operation.Settle||op==Operation.Withdraw&&pz<.44){
                RigView(World(px+.04*r,py+h+.018,pz+.62*r),World(px,surface,pz),57,.00085);
            }else if(op>=Operation.Load && op<=Operation.Unload){
                RigView(World(px+.075,py+h+.20,pz+.62),World(px,py+h-.043,pz),36,.002);
            }else{
                double vyCam=3.61*r, dz=1.55*r,offset=0;
                if(op>=Operation.Open&&op<Operation.Mark){
                    double lift=1-seat;
                    offset=-lift*.084;vyCam+=lift*.149;dz+=lift*.125;
                }
                double fit=op>=Operation.Open?Math.Max(1,.842/Math.Max(.2,cam.aspect)):1;
                double vertical=360/PI*Math.Atan(Math.Tan(39*PI/360)*fit);
                RigView(World(px+offset,Roof+vyCam,pz+dz),
                    World(px+offset,Roof-.004,pz),vertical,.002);
            }
        }
    }

}
