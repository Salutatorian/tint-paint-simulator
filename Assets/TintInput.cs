using UnityEngine;

public sealed partial class PaintCounter
{
    bool looking,pendingLarge;
    float touchSpeed,tipExpires,buttonsUntil,dragX,dragZ;
    string hint="",colorInput="";
    Color candidate;
    Vector2 lastPointer;
    GUIStyle text,smallText,batchText,keycapText;
    readonly Color panelTone=new Color(.04f,.073f,.078f,.91f), mint=new Color(.02f,.42f,.40f,1);
    static float ScaleFor(float width,float height)=>Mathf.Clamp(Mathf.Min(width/1330f,height/815f),.69f,1.7f);
    float UIScale=>ScaleFor(Screen.width,Screen.height);
    bool ShowBatchButton=>op==Operation.Mark&&!looking&&!wiping&&!computer&&!custom&&!menuVisible;
    static Rect BatchArea(float width,float height)=>new Rect(width-208,height-76,188,54);
    static Rect ToastArea(float width,float height,float measured,bool finished){
        float tw=Mathf.Min(width-20,measured+38);
        var area=new Rect((width-tw)*.5f,height-70,tw,42);
        var button=BatchArea(width,height);
        if(finished&&area.xMax>button.x-16){
            if(button.x-tw>32)area.x=(button.x-tw-4)*.5f;
            else area.y=button.y-53;
        }
        return area;
    }
    static bool BatchHit(Vector2 pointer,float width,float height){
        float s=ScaleFor(width,height);
        return BatchArea(width/s,height/s).Contains(new Vector2(pointer.x/s,(height-pointer.y)/s));
    }
    bool HandleBatchRequest(bool eKey,bool clicked,Vector2 pointer,float width,float height){
        if(!eKey&&!(clicked&&ShowBatchButton&&BatchHit(pointer,width,height)))return false;
        ShowComputer();return true;
    }
    void Hint(string message,float seconds=1.8f){hint=message;tipExpires=Time.unscaledTime+seconds;}
    void Unlock(){
        looking=false;Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
    }
    void Lock(){
        if(looking||!Application.isFocused||checkMode||computer||menuVisible||lens!=Lens.Free)return;
        Cursor.lockState=CursorLockMode.Locked;Cursor.visible=false;looking=true;
    }
    void OnApplicationFocus(bool focus){
        pausedByFocus=!focus;
        if(!focus){dragControl=-1;Unlock();FinishWipe();if(sounds!=null)sounds.Stop();}
    }
    void OnDisable(){if(!checkMode)Unlock();}
    void ShowComputer(){
        Unlock();FinishWipe();menuVisible=custom=false;computer=true;buttonsUntil=0;pendingLarge=largePail;
        sounds.Stop();Cue("computer");Hint("Pick a size, then click a color   ·   Esc to step back",3.1f);
        AimLive();
    }
    void LeaveComputer(){
        custom=computer=false;
        if(pendingLarge!=largePail){pendingLarge=largePail;rig.PreviewCapacity(largePail);}
        Cue("close");tipExpires=0;AimLive();
    }
    bool ScreenHit(Vector3 screenPoint,out Vector2 uv){
        uv=Vector2.zero;
        if(!rig.monitor)return false;
        var ray=cam.ScreenPointToRay(screenPoint);
        Transform monitor=rig.monitor;
        if(Physics.Raycast(ray,out var info,5f,~0,QueryTriggerInteraction.Collide)){
            if(info.transform!=monitor&&!info.transform.IsChildOf(monitor)&&!computer)return false;
        }
        Plane p=new Plane(monitor.forward,monitor.position);
        if(!p.Raycast(ray,out float t)||t>5||Vector3.Dot(ray.direction,monitor.forward)<.025f)return false;
        var d=monitor.InverseTransformPoint(ray.GetPoint(t));uv=new Vector2(.5f+d.x/.420f,.5f+d.y/.249f);
        return uv.x>=0&&uv.y>=0&&uv.x<=1&&uv.y<=1;
    }
    void Choose(int slot){
        if(slot>=0&&slot<18){BeginLive(Rig.Palette[slot]);return;}
        if(slot==18||slot==19){
            pendingLarge=slot==18;Cue("select");
            if(op==Operation.Idle){largePail=pendingLarge;ResetMaterial();}
            else rig.PreviewCapacity(pendingLarge);
            Hint(pendingLarge?"5 gallon pail":"1 gallon can",1.1f);
            return;
        }
        if(slot==20){OpenCustom();return;}
        if(slot==21){BeginLive(chosenColor);return;}
    }
    void ChangeView(Lens next){
        Unlock();FinishWipe();menuVisible=false;lens=next;
        Cue("camera");AimLive();Hint(next==Lens.Free?"Walk   ·   Click to look   ·   Esc to release":LensNames[(int)next],1.35f);
    }
    void NextView(){ChangeView((Lens)((int)effective>=8?1:(int)effective+1));}
    void ToggleMenu(){
        Unlock();FinishWipe();menuVisible=!menuVisible;Cue("click");tipExpires=0;
    }
    void Pause(){
        if(!Running)return;
        livePaused=!livePaused;sounds.Stop();Cue("click");Hint(livePaused?"Paused   ·   Space to resume":"Resumed");
    }
    bool ProjectLid(Vector3 at,out float x,out float z){
        x=z=0;
        var r=cam.ScreenPointToRay(at);
        if(r.direction.y>-.001f)return false;
        float t=((float)Roof-r.origin.y)/r.direction.y;
        if(t<=0)return false;
        var p=r.GetPoint(t)-bottom.Physical;
        x=p.x;z=p.z;
        return x*x+z*z<CanR*CanR*.87;
    }
    void DownCard(float x,float z){
        dragX=x;dragZ=z;wiping=true;wet.Stroke(x,z,true);
        if(!checkMode)Cursor.visible=false;
        tipExpires=buttonsUntil=0;
    }
    void DragCard(float x,float z){
        if(!wiping)return;
        float dx=x-dragX,dz=z-dragZ;
        if(dx*dx+dz*dz<.00000032f)return;
        wet.Stroke(x,z,true);dragX=x;dragZ=z;hasMark=true;Cue("swipe");
    }
    void FinishWipe(){
        if(!wiping)return;
        wet.Stroke(dragX,dragZ,false);wiping=false;Cue("lift");
        if(!checkMode)Cursor.visible=true;
        if(hasMark)Hint("Backspace   ·   Clean lid",2.7f);
    }
    void InputStep(){
        var point=Input.mousePosition;
        if(looking&&Cursor.lockState!=CursorLockMode.Locked)Unlock();
        if(Input.GetKeyDown(KeyCode.Escape)){
            if(custom){custom=false;return;}
            if(computer){LeaveComputer();return;}
            if(menuVisible){ToggleMenu();return;}
            if(wiping){FinishWipe();return;}
            if(looking){Unlock();Hint("Click to look   ·   Tab for cameras");return;}
            if(lens!=Lens.Free){ChangeView(Lens.Free);return;}
            ToggleMenu();return;
        }
        if(custom){PickerInput(point,Screen.width,Screen.height,Input.GetMouseButtonDown(0),Input.GetMouseButton(0));return;}
        if(Input.GetKeyDown(KeyCode.M)){sounds.Mute();Hint(sounds.muted?"Sound off":"Sound on");}
        if(computer){
            if(Input.GetMouseButtonDown(0)){
                if(ScreenHit(point,out Vector2 uv))Choose(rig.MonitorChoice(uv));
                else LeaveComputer();
            }
            return;
        }
        if(Input.GetKeyDown(KeyCode.Tab)){ToggleMenu();return;}
        if(Input.GetKeyDown(KeyCode.C)){NextView();return;}
        if(Input.GetKeyDown(KeyCode.F)){ChangeView(Lens.Free);return;}
        bool click=Input.GetMouseButtonDown(0);
        if(HandleBatchRequest(Input.GetKeyDown(KeyCode.E),click,point,Screen.width,Screen.height))return;
        if(Input.GetKeyDown(KeyCode.Space)){Pause();return;}
        if(Input.GetKeyDown(KeyCode.R)){ResetGame();return;}
        if(Input.GetKeyDown(KeyCode.Backspace)&&op==Operation.Mark){FinishWipe();hasMark=false;wet.ClearStroke();Cue("clean");return;}
        for(int i=0;i<=8;i++)if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha0+i))||Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad0+i))){ChangeView((Lens)i);return;}
        if(menuVisible)return;
        bool overButtons=point.y>Screen.height-64*UIScale&&point.x>Screen.width-292*UIScale;
        if(!looking&&!wiping&&(((Vector2)point-lastPointer).sqrMagnitude>3||overButtons&&buttonsUntil>Time.unscaledTime)){
            buttonsUntil=Time.unscaledTime+1.85f;lastPointer=point;
        }
        if(!looking&&click&&buttonsUntil>Time.unscaledTime&&overButtons)return;
        if(CanMark){
            bool inside=ProjectLid(point,out float u,out float z);
            if(click&&inside)DownCard(u,z);
            if(wiping){if(!Input.GetMouseButton(0)||!inside)FinishWipe();else DragCard(u,z);}
            return;
        }
        if(lens!=Lens.Free)return;
        if(click&&ScreenHit(looking?new Vector3(Screen.width*.5f,Screen.height*.5f):point,out var unused)){ShowComputer();return;}
        float side=Input.GetAxisRaw("Horizontal"),advance=Input.GetAxisRaw("Vertical");
        bool fresh=Input.GetKeyDown(KeyCode.W)||Input.GetKeyDown(KeyCode.S)||Input.GetKeyDown(KeyCode.A)||Input.GetKeyDown(KeyCode.D)
            ||Input.GetKeyDown(KeyCode.UpArrow)||Input.GetKeyDown(KeyCode.DownArrow)||Input.GetKeyDown(KeyCode.LeftArrow)||Input.GetKeyDown(KeyCode.RightArrow);
        if(!looking&&(fresh||click)){Lock();tipExpires=0;}
        if(looking){
            yaw+=Input.GetAxisRaw("Mouse X")*1.67f;
            pitch=Mathf.Clamp(pitch-Input.GetAxisRaw("Mouse Y")*1.67f,-87,87);
        }
        float dt=Mathf.Min(.045f,Time.deltaTime);
        Vector3 v=looking?Vector3.ClampMagnitude(new Vector3(side,0,advance),1):Vector3.zero;
        v=Quaternion.Euler(0,yaw,0)*v*(Input.GetKey(KeyCode.LeftShift)?2.5f:1.45f)*dt;
        v+=Quaternion.Euler(0,yaw,0)*Vector3.forward*Input.mouseScrollDelta.y*.124f;
        float h=Input.GetKey(KeyCode.PageUp)?1:Input.GetKey(KeyCode.PageDown)?-1:0;
        float desired=Input.GetKey(KeyCode.LeftControl)?.72f:1.245f;
        if(h!=0)touchSpeed=Mathf.Clamp(touchSpeed+h*dt,-.78f,.69f);
        float py=player.transform.position.y;
        v.y=Mathf.MoveTowards(py,Mathf.Clamp(desired+touchSpeed,.38f,2.1f),dt*1.55f)-py;
        if(v.sqrMagnitude>.00000001f)player.Move(v);
        Vector3 position=player.transform.position;
        var safe=new Vector3(Mathf.Clamp(position.x,-2.43f,2.43f),position.y,Mathf.Clamp(position.z,-3.32f,1.50f));
        if((position-safe).sqrMagnitude>0)player.transform.position=safe;
    }
    static void Solid(Rect r,Color c){
        var old=GUI.color;GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=old;
    }
    bool ControlAt(Rect b,string caption,bool on=false){
        bool hovered=b.Contains(Event.current.mousePosition);
        Solid(b,on?mint:hovered?new Color(.16f,.22f,.22f,.97f):panelTone);
        GUI.Label(b,caption,smallText);return GUI.Button(b,GUIContent.none,GUIStyle.none);
    }
    static void RoundedFill(Rect area,Color tone,float radius){
        GUI.DrawTexture(area,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,tone,0f,radius);
    }
    void DrawBatchButton(float w,float h,bool hover){
        Rect b=BatchArea(w,h);
        Color edge=hover?new Color32(175,255,233,255):new Color32(252,255,254,245);
        RoundedFill(new Rect(b.x-2,b.y+1,b.width+4,b.height+4),new Color(0,.1f,.095f,.22f),9);
        RoundedFill(b,edge,8);
        RoundedFill(new Rect(b.x+1.4f,b.y+1.4f,b.width-2.8f,b.height-2.8f),
            hover?new Color32(3,130,114,255):new Color32(0,94,86,255),7);
        Rect key=new Rect(b.x+11,b.y+10,35,34);
        RoundedFill(key,edge,5);
        GUI.Label(key,"E",keycapText);
        GUI.Label(new Rect(b.x+46,b.y,b.width-51,b.height),"New batch",batchText);
    }
    void OnGUI(){
        if(checkMode&&!renderCheckUI)return;
        float s=UIScale,w=Screen.width/s,h=Screen.height/s;
        GUI.matrix=Matrix4x4.Scale(Vector3.one*s);
        if(text==null){
            text=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=17,fontStyle=FontStyle.Normal};
            text.normal.textColor=Color.white;smallText=new GUIStyle(text){fontSize=15,fontStyle=FontStyle.Bold};
            batchText=new GUIStyle(smallText){fontSize=19};
            keycapText=new GUIStyle(batchText){fontSize=18};
            keycapText.normal.textColor=new Color32(0,79,72,255);
        }
        if(custom){
            DrawPicker();
            return;
        }
        if(menuVisible){
            float bx=w-335,by=19;
            for(int i=0;i<10;i++){
                int column=i%2,row=i/2;
                if(ControlAt(new Rect(bx+column*157,by+row*46,154,43),(i==9?"F":i.ToString())+"   "+LensNames[i],lens==(Lens)i))ChangeView((Lens)i);
            }
            if(ControlAt(new Rect(bx,by+236,154,42),Running?(livePaused?"Resume":"Pause"):"Use computer")){menuVisible=false;if(Running)Pause();else ShowComputer();}
            if(ControlAt(new Rect(bx+157,by+236,154,42),"Reset batch"))ResetGame();
            if(ControlAt(new Rect(bx,by+282,154,42),sounds.muted?"Sound off":"Sound on"))sounds.Mute();
            if(ControlAt(new Rect(bx+157,by+282,154,42),"Close"))ToggleMenu();
            return;
        }
        if(!looking&&!computer&&!wiping&&buttonsUntil>Time.unscaledTime){
            if(ControlAt(new Rect(w-287,20,149,39),"Cameras   Tab"))ToggleMenu();
            if(ControlAt(new Rect(w-135,20,115,39),"Next   C"))NextView();
        }
        if(ShowBatchButton)DrawBatchButton(w,h,checkMode?checkHover:BatchHit(Input.mousePosition,Screen.width,Screen.height));
        if(!wiping&&(Time.unscaledTime<tipExpires||livePaused)){
            string t=livePaused?"Paused    /    Space to resume":hint;
            Rect area=ToastArea(w,h,text.CalcSize(new GUIContent(t)).x,ShowBatchButton);
            Solid(area,panelTone);GUI.Label(area,t,text);
        }
    }
}
