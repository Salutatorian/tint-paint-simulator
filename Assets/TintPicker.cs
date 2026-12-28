using UnityEngine;

public sealed partial class PaintCounter
{
    const float PickerW=560,PickerH=566;
    float hue=.48f,saturation,value,cachedHue=-1;
    int dragControl=-1;
    bool swatchesDirty;
    Texture2D rainbow,toneField,ring;
    readonly Texture2D[] ramps=new Texture2D[3];
    readonly string[] channelNames={"Red","Green","Blue"};
    readonly Color32[] fieldPixels=new Color32[161*101],railPixels=new Color32[65];
    GUIStyle pickerTitle,entryStyle,channelStyle;
    static float PickerScale(float w,float h){
        return Mathf.Max(.05f,Mathf.Min(Mathf.Clamp(h/799f,.96f,1.62f),Mathf.Min((w-28)/PickerW,(h-28)/PickerH)));
    }
    static Rect PickerBox(float width,float height,float scale){
        return new Rect((width/scale-PickerW)/2,(height/scale-PickerH)/2,PickerW,PickerH);
    }
    static Rect PickerControl(int i,Rect b){
        if(i==0)return new Rect(b.x+24,b.y+77,512,219);
        if(i==1)return new Rect(b.x+24,b.y+315,512,28);
        return new Rect(b.x+96,b.y+374+(i-2)*42,374,14);
    }
    void SetPaintInput(Color color){
        color.a=1;
        candidate=(Color32)color;
        colorInput=ColorUtility.ToHtmlStringRGB(candidate);
        swatchesDirty=true;
    }
    void FromRGB(Color color){
        SetPaintInput(color);
        Color.RGBToHSV(candidate,out float h,out float s,out float v);
        // Value zero has no intrinsic saturation. Neutral grays have no hue.
        if(s>0.0001f&&v>0.0001f)hue=h;
        if(v>0.0001f)saturation=s;
        value=v;
    }
    void FromHSV(float h,float s,float v){
        hue=Mathf.Clamp01(h);saturation=Mathf.Clamp01(s);value=Mathf.Clamp01(v);
        SetPaintInput(Color.HSVToRGB(hue,saturation,value));
    }
    bool ReadHex(string input){
        input=input.Trim().ToUpperInvariant();
        if(input.StartsWith("#"))input=input.Substring(1);
        colorInput=input;
        if(input.Length!=6||!ColorUtility.TryParseHtmlString("#"+input,out Color c))return false;
        FromRGB(c);return true;
    }
    bool ValidHex=>colorInput.Length==6&&ColorUtility.TryParseHtmlString("#"+colorInput,out Color _);
    void OpenCustom(){
        custom=true;dragControl=-1;FromRGB(chosenColor);Cue("click");
    }
    void CommitCustom(){
        if(!ValidHex)return;
        dragControl=-1;BeginLive(candidate);
    }
    void PickerInput(Vector2 raw,float width,float height,bool down,bool held){
        float scale=PickerScale(width,height);
        Vector2 p=new Vector2(raw.x/scale,(height-raw.y)/scale);
        Rect b=PickerBox(width,height,scale);
        if(down){
            dragControl=-1;
            for(int i=0;i<5;i++){
                Rect r=PickerControl(i,b);
                float dh=i>=2?11:6;
                if(new Rect(r.x-8,r.y-dh,r.width+16,r.height+2*dh).Contains(p)){dragControl=i;break;}
            }
        }
        if(!held&&!down){dragControl=-1;return;}
        if(dragControl<0)return;
        Rect hit=PickerControl(dragControl,b);
        float u=Mathf.Clamp01((p.x-hit.x)/hit.width);
        float v=Mathf.Clamp01(1-(p.y-hit.y)/hit.height);
        if(dragControl==0)FromHSV(hue,u,v);
        else if(dragControl==1)FromHSV(u,saturation,value);
        else {var c=candidate;c[dragControl-2]=u;FromRGB(c);}
    }
    Texture2D SpectrumTexture(int w,int h){
        return new Texture2D(w,h,TextureFormat.RGBA32,false,false){
            filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.DontSave};
    }
    void Spectrum(){
        if(!rainbow){
            rainbow=SpectrumTexture(361,1);
            for(int i=0;i<=360;i++)rainbow.SetPixel(i,0,Color.HSVToRGB(i/360f,1,1));
            rainbow.Apply(false,true);
            toneField=SpectrumTexture(161,101);
            for(int i=0;i<3;i++)ramps[i]=SpectrumTexture(65,1);
            ring=SpectrumTexture(64,64);
            for(int j=0;j<64;j++)for(int i=0;i<64;i++){
                float x=i-31.5f,y=j-31.5f,r=Mathf.Sqrt(x*x+y*y);
                float light=Mathf.Clamp01(Mathf.Min(r-20,27-r));
                float a=Mathf.Clamp01(Mathf.Min(31-r,r-16));
                ring.SetPixel(i,j,new Color(light,light,light,a));
            }
            ring.Apply(false,true);
        }
        if(cachedHue!=hue){
            cachedHue=hue;
            Color side=Color.HSVToRGB(hue,1,1);
            for(int i=0;i<=160;i++){
                var line=Color.Lerp(Color.white,side,i/160f);
                for(int j=0;j<=100;j++){
                    float v=j*.01f;
                    fieldPixels[j*161+i]=new Color(line.r*v,line.g*v,line.b*v,1);
                }
            }
            toneField.SetPixels32(fieldPixels);toneField.Apply(false,false);
        }
        if(!swatchesDirty)return;
        for(int i=0;i<3;i++){
            Color c=candidate;
            for(int j=0;j<65;j++){c[i]=j/64f;railPixels[j]=c;}
            ramps[i].SetPixels32(railPixels);ramps[i].Apply(false,false);
        }
        swatchesDirty=false;
    }
    void HandleAt(float x,float y,float d){
        GUI.DrawTexture(new Rect(x-d*.5f,y-d*.5f,d,d),ring);
    }
    void DrawPicker(){
        float s=PickerScale(Screen.width,Screen.height);
        GUI.matrix=Matrix4x4.Scale(Vector3.one*s);
        Rect b=PickerBox(Screen.width,Screen.height,s);
        float x=b.x,y=b.y;
        if(pickerTitle==null){
            pickerTitle=new GUIStyle(batchText){fontSize=22,alignment=TextAnchor.MiddleLeft};
            channelStyle=new GUIStyle(text){alignment=TextAnchor.MiddleLeft};
            entryStyle=new GUIStyle(GUI.skin.textField){fontSize=20,alignment=TextAnchor.MiddleCenter};
            entryStyle.normal.textColor=entryStyle.hover.textColor=entryStyle.focused.textColor=Color.white;
        }
        if(dragControl>=0)GUIUtility.keyboardControl=0;
        Solid(new Rect(0,0,Screen.width/s,Screen.height/s),new Color(.019f,.058f,.062f,.76f));
        RoundedFill(new Rect(x-3,y+2,PickerW+6,PickerH+6),new Color(0,.05f,.05f,.23f),13);
        RoundedFill(b,new Color32(19,40,42,255),12);
        GUI.Label(new Rect(x+22,y+16,190,43),"Custom color",pickerTitle);
        RoundedFill(new Rect(x+207,y+16,87,43),new Color32(175,194,192,255),6);
        RoundedFill(new Rect(x+208,y+17,85,41),candidate,5);
        GUI.Label(new Rect(x+301,y+16,76,43),"HEX  #",smallText);
        string edited=GUI.TextField(new Rect(x+375,y+16,161,43),colorInput,7,entryStyle);
        if(edited!=colorInput)ReadHex(edited);
        Spectrum();
        var field=PickerControl(0,b);
        GUI.DrawTexture(field,toneField);
        HandleAt(field.x+saturation*field.width,field.y+(1-value)*field.height,25);
        var hueBar=PickerControl(1,b);
        GUI.DrawTexture(hueBar,rainbow);
        HandleAt(hueBar.x+hue*hueBar.width,hueBar.center.y,30);
        for(int i=0;i<3;i++){
            var rail=PickerControl(2+i,b);
            GUI.Label(new Rect(x+24,rail.center.y-16,73,32),channelNames[i],channelStyle);
            GUI.DrawTexture(rail,ramps[i]);
            HandleAt(rail.x+candidate[i]*rail.width,rail.center.y,23);
            GUI.Label(new Rect(x+483,rail.center.y-16,55,32),Mathf.RoundToInt(candidate[i]*255).ToString(),smallText);
        }
        Solid(new Rect(x+24,y+483,512,1),new Color(.64f,.76f,.73f,.24f));
        if(ControlAt(new Rect(x+24,y+502,145,43),"Back"))custom=false;
        if(ValidHex){
            if(ControlAt(new Rect(x+182,y+502,354,43),"Mix this color",true))CommitCustom();
        }else GUI.Label(new Rect(x+182,y+502,354,43),"Enter six hex digits",text);
    }
}
