using System;
using UnityEngine;
using System.IO;
using System.Collections;
public sealed partial class PaintCounter{
    bool checkMode,renderCheckUI,checkHover;
    void StartChecks(){
#if TINT_QA
        string[] args=Environment.GetCommandLineArgs();
        int i=Array.IndexOf(args,"-tintCheck");
        if(i>=0&&i+1<args.Length){
            checkMode=true;Application.runInBackground=true;sounds.muted=true;qualityPath=Path.GetFullPath(args[i+1]);Directory.CreateDirectory(qualityPath);
            controlsOnly=Array.IndexOf(args,"-tintControls")>=0;
            StartCoroutine(Proof());
        }
#endif
    }
#if TINT_QA
    string qualityPath;bool controlsOnly;
    void Snap(string label,int w=1152,int h=648){
        cam.aspect=w/(float)h;AimLive();
        var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        cam.targetTexture=rt;
        cam.Render();
        var im=new Texture2D(w,h,TextureFormat.RGB24,false);
        RenderTexture.active=rt;im.ReadPixels(new Rect(0,0,w,h),0,0);im.Apply();
        File.WriteAllBytes(Path.Combine(qualityPath,label+".png"),im.EncodeToPNG());
        if(label.Contains("-mix-")||label.EndsWith("-open")||label.EndsWith("-16-mark"))MeasureRepeat(im,label);
        RenderTexture.active=null;cam.targetTexture=null;cam.ResetAspect();RenderTexture.ReleaseTemporary(rt);Destroy(im);
    }
    readonly System.Collections.Generic.Dictionary<string,Color32[]> references=new System.Collections.Generic.Dictionary<string,Color32[]>();
    Color32[] previousDye;
    void CheckDye(string label){
        RenderTexture source=null;
        foreach(var renderer in rig.vessel.GetComponentsInChildren<Renderer>()){
            var material=renderer.sharedMaterial;
            if(!material||material.shader.name!="TINT/WetCoating"||!material.HasProperty("_Distribution"))continue;
            var rt=material.GetTexture("_Distribution") as RenderTexture;
            if(rt&&rt.IsCreated()){source=rt;break;}
        }
        Require(source,"active pigment field");
        var save=RenderTexture.active;RenderTexture.active=source;
        var im=new Texture2D(source.width,source.height,TextureFormat.RGBA32,false,true);
        im.ReadPixels(new Rect(0,0,source.width,source.height),0,0,false);im.Apply(false,false);
        var px=im.GetPixels32();RenderTexture.active=save;Destroy(im);
        double total=0,variance=0,meanWork=0,diff=0;
        int n=0;
        for(int j=1;j<source.height;j+=3)for(int i=1;i<source.width;i+=3){
            double x=2.0*i/source.width-1,z=2.0*j/source.height-1;
            if(x*x+z*z>.96)continue;
            int k=j*source.width+i;var p=px[k];
            double occupancy=(p.r+p.g+p.b)/255.0;
            total+=occupancy;variance+=occupancy*occupancy;meanWork+=p.a/255.0;n++;
            if(previousDye!=null){
                var a=previousDye[k];
                diff+=Math.Abs(p.r-a.r)+Math.Abs(p.g-a.g)+Math.Abs(p.b-a.b);
            }
        }
        Require(total>n*.005&&variance>0,"pigment survived");
        if(previousDye!=null)Require(diff>0,"pigment moved across frames");
        previousDye=px;
        File.AppendAllText(Path.Combine(qualityPath,"pigment.csv"),string.Format(
            System.Globalization.CultureInfo.InvariantCulture,"{0},{1},{2:F5},{3:F5},{4:F5},{5:F5}\n",
            label,source.width,total/n,variance/n-(total/n)*(total/n),meanWork/n,diff/n));
    }
    void MeasureRepeat(Texture2D im,string label){
        var data=new Color32[48*32];
        var pixels=im.GetPixels32();
        bool inside=label.EndsWith("inside");
        for(int y=0;y<32;y++)for(int x=0;x<48;x++){
            int col=(int)(im.width*(.05+(x+.5)*.90/48));
            int row=(int)(im.height*(.07+(y+.5)*(inside?.57:.86)/32));
            data[y*48+x]=pixels[row*im.width+col];
        }
        if(label[0]=='a'||label[0]=='b'){references[label]=data;return;}
        string match=(label[0]=='c'?"a":"b")+label.Substring(1);
        if(!references.TryGetValue(match,out Color32[] prior))return;
        double mean=0;int different=0;
        for(int i=0;i<data.Length;i++){
            var u=data[i];var v=prior[i];
            int error=Math.Abs(u.r-v.r)+Math.Abs(u.g-v.g)+Math.Abs(u.b-v.b);
            mean+=error/3.0;if(error>30)different++;
        }
        File.AppendAllText(Path.Combine(qualityPath,"repeats.csv"),
            string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0},{1},{2:F3},{3:F1}\n",match,label,mean/data.Length,different*100.0/data.Length));
    }
    static void Require(bool yes,string msg){if(!yes)throw new Exception("QA error "+msg);}
    void CaptureLens(string file,Lens view){
        Lens original=lens;lens=view;Snap(file);lens=original;AimLive();
    }
    void PickerTest(int width,int height){
        float scale=PickerScale(width,height);var b=PickerBox(width,height,scale);
        Require(b.x>=4&&b.y>=4,"picker fits");
        System.Action<int,float,float> choose=(i,u,v)=>{
            Rect r=PickerControl(i,b);
            Vector2 at=new Vector2((r.x+r.width*u)*scale,height-(r.y+r.height*v)*scale);
            PickerInput(at,width,height,true,true);
            Require(dragControl==i,"picker targets");
            PickerInput(at,width,height,false,false);
        };
        choose(0,1,0);choose(1,0,.5f);Require(colorInput=="FF0000","red");
        choose(1,1f/3,.5f);Require(colorInput=="00FF00","green");
        choose(1,2f/3,.5f);Require(colorInput=="0000FF","blue");
        choose(0,0,0);Require(colorInput=="FFFFFF","white");
        choose(1,.77f,.5f);float h=hue;
        Require(ReadHex("#808080")&&h==hue&&ReadHex("#000000")&&h==hue&&ReadHex("FFFFFF")&&h==hue,"neutral hue memory");
        choose(0,1,0);Require(Mathf.Abs(hue-.77f)<.001f,"restored hue");
        choose(2,1,.5f);choose(3,0,.5f);choose(4,0,.5f);Require(colorInput=="FF0000"&&value==1&&saturation==1&&hue==0,"RGB sync");
        var box=PickerControl(0,b);
        var start=new Vector2(box.center.x*scale,height-box.center.y*scale);
        PickerInput(start,width,height,true,true);
        PickerInput(new Vector2(-15,-15),width,height,false,true);
        Require(colorInput=="000000"&&value==0,"clamped drag beyond box");
        PickerInput(start,width,height,false,false);
        Require(!ReadHex("#GG4313")&&!ValidHex&&ReadHex("#6b31ce")&&colorInput=="6B31CE","hex validation");
    }
    void BatchTest(int width,int height){
        float s=ScaleFor(width,height),w=width/s,h=height/s;
        Rect b=BatchArea(w,h);
        Require(!b.Overlaps(ToastArea(w,h,321,true))&&b.x>0&&b.y>0&&b.xMax<w&&b.yMax<h,"button location");
        float bottomPercent=0;cam.aspect=width/(float)height;AimLive();
        for(int i=0;i<32;i++){
            var rim=bottom.Physical+new Vector3((float)(CanR*Math.Sin(i*PI/16)),(float)CanH+.006f,(float)(CanR*Math.Cos(i*PI/16)));
            var u=cam.WorldToViewportPoint(rim);
            bottomPercent=Mathf.Max(bottomPercent,1-u.y);
        }
        cam.ResetAspect();AimLive();
        Require(b.y>=bottomPercent*h,"button clears lid");
        Vector2 hit=new Vector2(b.center.x*s,height-b.center.y*s);
        Require(!BatchHit(Vector2.zero,width,height)&&BatchHit(hit,width,height),"batch hit");
        Require(ShowBatchButton,"new batch persistent");
        double time=clockSec;bool paint=hasMark,large=largePail;
        Require(HandleBatchRequest(false,true,hit,width,height)&&computer&&!ShowBatchButton,"mouse opens computer");
        Choose(large?19:18);LeaveComputer();
        Require(ShowBatchButton&&time==clockSec&&paint==hasMark&&largePail==large&&!wiping,"escape restores batch");
        Require(HandleBatchRequest(true,false,Vector2.zero,width,height)&&computer&&!ShowBatchButton,"E opens computer");
        LeaveComputer();Require(ShowBatchButton&&time==clockSec&&paint==hasMark,"keyboard return");
        menuVisible=true;Require(!ShowBatchButton,"menu");menuVisible=false;
        looking=true;Require(!ShowBatchButton,"look");looking=false;
    }
    IEnumerator UICaptures(){
        renderCheckUI=!Application.isBatchMode;buttonsUntil=0;cam.ResetAspect();AimLive();
        for(int i=0;i<4&&renderCheckUI;i++){
            if(i==0)Hint("Backspace   ·   Clean lid",2);
            if(i==1){tipExpires=0;checkHover=true;}
            if(i==2){checkHover=false;ShowComputer();Choose(20);ReadHex("#6B31CE");}
            if(i==3){ReadHex("#17DA96");}
            yield return null;yield return new WaitForEndOfFrame();
            try{
                var t=ScreenCapture.CaptureScreenshotAsTexture();
                if(t!=null){
                    string file=new[]{"ui-batch","ui-hover","ui-spectrum","ui-green"}[i];
                    File.WriteAllBytes(Path.Combine(qualityPath,file+".png"),t.EncodeToPNG());Destroy(t);
                }
            }catch(Exception ex){Debug.LogWarning("UI check frame unavailable "+ex.Message);}
        }
        renderCheckUI=false;
        File.WriteAllText(Path.Combine(qualityPath,"pass.txt"),"Passed monitor rays at 16:9, 4:3 and 9:16, batch action position, click + E and safe return, color picker primaries and RGB/HSV/hex sync, hue memory, mixing, 8 cameras, pause, clamped shaking, internal liquid, dip and drag.");
        Debug.Log("TINT_CHECK_PASS");Application.Quit(0);
    }
    void CheckMonitorRays(float aspect){
        cam.aspect=aspect;AimLive();Physics.SyncTransforms();
        for(int j=0;j<22;j++){
            float x=j<18?83+106*(j%6):j==18?714:j==19?882:834;
            float y=j<18?229+131*(j/6):j<20?51:j==20?427:513;
            var target=rig.monitor.TransformPoint(new Vector3((x*.001f-.5f)*.420f,(.5f-y/592)*.249f,0));
            var location=cam.WorldToViewportPoint(target);
            Require(location.x>0&&location.x<1&&location.y>0&&location.y<1&&location.z>0,"monitor visible "+j);
            Require(ScreenHit(cam.WorldToScreenPoint(target),out var contact)&&rig.MonitorChoice(contact)==j,"monitor hit "+j);
        }
        cam.ResetAspect();AimLive();
    }
    IEnumerator WalkPerformance(){
        const int warmup=36,count=240;
        const int w=1760,h=990;
        var samples=new double[count];
        var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var pixel=new Texture2D(1,1,TextureFormat.RGB24,false);
        double start=0,last=0;
        cam.targetTexture=target;
        float travel=0;
        for(int i=-warmup;i<count;i++){
            float phase=i*Mathf.PI*2/count;
            var v=new Vector3(.0102f*Mathf.Cos(phase),0,.0061f*Mathf.Sin(phase));
            var prev=player.transform.position;player.Move(v);
            travel+=Vector3.Distance(player.transform.position,prev);
            yaw=11.4f-16*Mathf.Sin(phase);pitch=10.35f-5.1f*Mathf.Cos(phase);
            AimLive();
            if(i==0)start=last=Time.realtimeSinceStartupAsDouble;
            cam.Render();
            if(i%12==11){
                RenderTexture.active=target;pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);RenderTexture.active=null;
            }
            yield return null;
            double now=Time.realtimeSinceStartupAsDouble;
            if(i>=0)samples[i]=(now-last)*1000;
            last=now;
        }
        cam.targetTexture=null;RenderTexture.ReleaseTemporary(target);Destroy(pixel);ResetView();AimLive();
        Array.Sort(samples);
        string report=string.Format("Moving CharacterController, yaw and pitch, 4x MSAA, D3D11, {0} x {1}, {2} frames after warmup. Motion {3:F2} m. Elapsed {4:F3}s, {5:F1} rendered frames/s. Median {6:F2} ms, p95 {7:F2} ms, max {8:F2} ms. Explicit camera render per frame with GPU readback every 12th frame in hidden player. No window presentation or input latency measured.",w,h,count,travel,last-start,count/(last-start),samples[count/2],samples[count*95/100],samples[count-1]);
        Debug.Log(report);File.WriteAllText(Path.Combine(qualityPath,"motion.txt"),report);
    }
    IEnumerator MixingPerformance(){
        const int w=1760,h=990;
        var frames=new System.Collections.Generic.List<double>(1050);
        var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var pixel=new Texture2D(1,1,TextureFormat.RGB24,false);
        ShowComputer();Choose(18);Choose(6);
        for(int i=0;i<1200&&op!=Operation.Shake;i++)Advance(1.0/40);
        cam.targetTexture=target;
        yield return null;
        int count=0;double last=Time.realtimeSinceStartupAsDouble,begin=last;
        double phaseStart=clockSec;int insideCount=0,lidCount=0;
        while((op==Operation.Shake||op==Operation.Brake)&&count<1300){
            Advance(count==0?1.0/120:Math.Min(.08,Math.Max(.001,Time.unscaledDeltaTime)));
            AimLive();
            if(effective==Lens.Inside)insideCount++;
            if(effective==Lens.Top)lidCount++;
            cam.Render();
            if(++count%12==0){
                RenderTexture.active=target;pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);RenderTexture.active=null;
            }
            yield return null;
            double now=Time.realtimeSinceStartupAsDouble;frames.Add((now-last)*1000);last=now;
        }
        cam.targetTexture=null;RenderTexture.ReleaseTemporary(target);Destroy(pixel);
        if(frames.Count<100||insideCount<10||lidCount<10||op!=Operation.Unclamp){
            File.WriteAllText(Path.Combine(qualityPath,"check-failed.txt"),"Mix timing did not span a full spin-up, mixing and braking cycle.");
            Application.Quit(2);yield break;
        }
        frames.Sort();
        string report=string.Format("Full live 5-gallon mix and brake, 4x MSAA, D3D11, {0}x{1}. {2} frames in {3:F3}s, {4:F1} rendered frames/s. Median {5:F2} ms, p95 {6:F2} ms, max {7:F2} ms. {8} inside, {9} overhead, {10:F3} simulated seconds. Includes fluid updates, visible meshes, automatic camera transitions and readback every 12 frames. Hidden player, excludes input and presentation latency.",w,h,count,last-begin,count/(last-begin),frames[count/2],frames[count*95/100],frames[count-1],insideCount,lidCount,clockSec-phaseStart);
        Debug.Log(report);File.WriteAllText(Path.Combine(qualityPath,"mixing-fps.txt"),report);
        ResetGame();StartCoroutine(UICaptures());
    }
    IEnumerator Proof(){
        yield return null;yield return null;yield return null;
        if(!controlsOnly)yield return WalkPerformance();
        try{
            File.WriteAllText(Path.Combine(qualityPath,"repeats.csv"),"reference,repeat,mean_abs_rgb_error_255,pct_pixels_over_10\n");
            File.WriteAllText(Path.Combine(qualityPath,"pigment.csv"),"phase,field,occupancy,variance,mixing,transport\n");
            Require(Shader.Find("TINT/WetTransport")&&Shader.Find("TINT/WetTransport").isSupported,"GPU paint transport");
            Physics.SyncTransforms();Snap("00-room");
            Require(!ShowBatchButton,"no new batch at idle");
            ShowComputer();Choose(20);
            PickerTest(1760,990);PickerTest(900,680);PickerTest(420,740);
            CommitCustom();Require(Running&&ColorUtility.ToHtmlStringRGB(chosenColor)=="6B31CE"&&!ShowBatchButton,"custom shade committed");
            ResetGame();
            Require(ScreenHit(cam.WorldToScreenPoint(rig.monitor.position),out Vector2 hit),"monitor not clickable from start");
            for(int n=1;n<=8;n++){ChangeView((Lens)n);Snap("idle-"+n+"-"+effective);}
            NextView();Require(lens==Lens.Wide,"camera eight wrap");ChangeView(Lens.Free);
            for(int variant=0;variant<(controlsOnly?1:4);variant++){
                string key="abcd"[variant]+"-";bool big=variant%2==0;
                previousDye=null;
                ShowComputer();
                CheckMonitorRays(16f/9f);CheckMonitorRays(4f/3f);CheckMonitorRays(9f/16f);
                Choose(big?18:19);
                Snap(key+"00-monitor");
                if(variant==0)Snap(key+"00-monitor-portrait",740,960);
                AimLive();
                int target=big?0:3;
                var hits=new bool[22];
                for(int r=0;r<80;r++)for(int col=0;col<140;col++){
                    var uv=new Vector2((col+.5f)/140,(r+.5f)/80);
                    int id=rig.MonitorChoice(uv);
                    if(id>=0)hits[id]=true;
                }
                Require(hits[target]&&hits[18]&&hits[19]&&hits[20],"in-world controls missing");
                if(controlsOnly){Choose(20);ReadHex("#6B31CE");CommitCustom();}else Choose(target);
                Snap(key+"dose-start");
                Require(lens==Lens.Auto&&effective==Lens.Nozzle&&op==Operation.Dose,"paint selection handoff");
                float[] samples={.58f,2.84f,5.8f,7.1f,9.3f,11.2f,13.35f,15.5f,16.9f,18.6f,20.5f,23f,25.5f};
                int sample=0,detail=0,milestone=0;
                int[] times={3,10,20,35,50,68,77,90,98};
                bool braking=false,stopped=false,switched=false;
                double[] tails={.064,.16,big?.215:.247,.273,.43};
                bool first=false,pool=false;
                bool capturedInside=false,capturedLock=false,capturedOpen=false,capturedSide=false,dip=false,lift=false,tailDrop=false;
                double before=clockSec;bool held=false;
                for(int f=0;f<2300&&Running;f++){
                    Advance(tintIndex==0&&op<=Operation.Settle?.008:(op==Operation.Shake||op==Operation.Brake)?1.0/60:.04);AimLive();
                    if(op==Operation.Shake){
                        Require(Math.Abs(bottom.X-RightX-vx)<.000001&&Math.Abs(bottom.Y-.379-vy)<.000001&&Math.Abs(vy)<=.007001&&Math.Abs(vx)<=.013001,"tray drive");
                        if(milestone<times.Length&&homogeneous*100>=times[milestone]){
                            int fraction=times[milestone++];
                            string id=key+"mix-"+fraction.ToString("00")+"-";
                            CheckDye(id);
                            CaptureLens(id+"inside",Lens.Inside);
                            CaptureLens(id+"overhead",Lens.Top);
                        }
                        if(!switched&&homogeneous>=.46){
                            switched=true;
                            double t=clockSec,phase=angle,weight=homogeneous;
                            Pause();Snap(key+"hold-before");
                            for(int i=0;i<9;i++){NextView();Advance(.04);}
                            ChangeView(Lens.Auto);Snap(key+"hold-after");
                            Require(phase==angle&&weight==homogeneous&&t==clockSec&&livePaused,"frozen while viewing");
                            Pause();
                        }
                    }
                    if(!braking&&op==Operation.Brake&&opTime>=.4){braking=true;CaptureLens(key+"mix-brake-inside",Lens.Inside);}
                    if(!stopped&&op==Operation.Unclamp&&opTime>=.56){stopped=true;CaptureLens(key+"mix-stop-inside",Lens.Inside);CaptureLens(key+"mix-stop-overhead",Lens.Top);}
                    if(!first&&op==Operation.Dose&&opTime>=(big?.088:.112)){first=true;CaptureLens(key+"impact",Lens.Rim);}
                    if(tintIndex==0&&op==Operation.Settle&&detail<tails.Length&&opTime>=tails[detail]){
                        CaptureLens(key+"drip-"+detail,Lens.Rim);detail++;
                    }
                    if(tintIndex==2&&op==Operation.Settle&&!pool&&opTime>=.43){pool=true;CaptureLens(key+"pool",Lens.Top);}
                    if(f==12){
                        before=clockSec;Pause();Advance(.04);Require(clockSec==before,"pause");
                        NextView();Require(clockSec==before&&lens!=Lens.Auto,"camera continuity");
                        ChangeView(Lens.Auto);Pause();held=true;
                    }
                    if(variant<2&&sample<samples.Length&&clockSec>=samples[sample]){Snap(key+(sample+1).ToString("00")+"-"+op+"-"+effective);sample++;}
                    if(!tailDrop&&op==Operation.Settle&&opTime>.125){tailDrop=true;Snap(key+"last-drop");}
                    if(!capturedLock&&op==Operation.Shake&&homogeneous>.05){
                        Require(grip==1&&hatch==0&&seat==1,"interlock");capturedLock=true;Snap(key+"shaker");}
                    if(!capturedInside&&op==Operation.Shake&&effective==Lens.Inside){capturedInside=true;Snap(key+"inside");}
                    if(!capturedSide&&op==Operation.Shake&&effective==Lens.Onboard){capturedSide=true;Snap(key+"onboard");}
                    if(!capturedOpen&&op==Operation.Inspect){capturedOpen=true;Snap(key+"open");}
                    if(!dip&&op==Operation.Inspect&&progress>=.47){dip=true;Snap(key+"dip");}
                    if(!lift&&op==Operation.Inspect&&progress>=.63){lift=true;Snap(key+"lift");}
                }
                Require(held&&capturedSide&&capturedOpen&&capturedInside&&capturedLock&&op==Operation.Mark&&homogeneous>=1&&seat==1,"run incomplete");
                Require(largePail==big&&braking&&stopped&&switched&&milestone==times.Length,"size or phase missing");
                Require(ColorUtility.ToHtmlStringRGB(chosenColor)==(controlsOnly?"6B31CE":ColorUtility.ToHtmlStringRGB(Rig.Palette[target])),"swatch color changed");
                BatchTest(1760,990);BatchTest(900,680);BatchTest(420,740);
                Snap(key+"14-lid");
                for(int step=0;step<45;step++){
                    float u=(step/44f-.5f)*1.21f;
                    var targetPoint=bottom.Physical+new Vector3((float)CanR*u,(float)CanH+.006f,(float)CanR*(u*.39f));
                    Require(ProjectLid(cam.WorldToScreenPoint(targetPoint),out float x,out float z),"lid projection");
                    if(step==0){DownCard(x,z);Require(!ShowBatchButton,"hidden while painting");}else DragCard(x,z);
                    if(step==28)Snap(key+"15-card");
                }
                FinishWipe();Require(hasMark&&!wiping,"card release");
                tipExpires=0;BatchTest(1760,990);BatchTest(420,740);
                Snap(key+"16-mark");
            }
            if(controlsOnly)StartCoroutine(UICaptures());else StartCoroutine(MixingPerformance());
        }catch(Exception error){Debug.LogException(error);File.WriteAllText(Path.Combine(qualityPath,"check-failed.txt"),error.ToString());Application.Quit(2);}
    }
#endif
}
