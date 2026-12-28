using System;
using UnityEngine;
using Random=System.Random;
public sealed class CounterAudio {
    const int Rate=32000;
    readonly AudioSource speaker;
    public bool muted;
    readonly System.Collections.Generic.Dictionary<string,AudioClip[]> clips = new System.Collections.Generic.Dictionary<string,AudioClip[]>();
    int variant;
    float lastSwipe;
    public CounterAudio(GameObject g){
        muted=PlayerPrefs.GetInt("TINT.muted",0)==1;
        speaker=g.AddComponent<AudioSource>();speaker.playOnAwake=false;speaker.loop=false;speaker.spatialBlend=0;speaker.volume=.57f;
        foreach(string cue in new[]{"jet","pump","drop","motor","slowmotor","camera","seat","latch","pry","door","actuator","place","computer","click","mix","swipe","lift","clean","select","close"}){
            var set=new AudioClip[3];
            for(int i=0;i<3;i++){
                float[] values=BuildCue(cue,i*111333+2948);
                set[i]=AudioClip.Create(cue,values.Length,1,Rate,false);set[i].SetData(values,0);
            }
            clips.Add(cue,set);
        }
    }
    public void Cue(string name){
        if(muted||!clips.TryGetValue(name,out AudioClip[] choices))return;
        if(name=="swipe"){if(Time.unscaledTime-lastSwipe<.064f)return;lastSwipe=Time.unscaledTime;}
        float gain=name=="motor"||name=="slowmotor"?.71f:name=="jet"?.78f:name=="swipe"?.84f:1f;
        speaker.PlayOneShot(choices[(++variant)%3],gain);
    }
    public void Stop(){speaker.Stop();}
    public void Mute(){muted=!muted;if(muted)speaker.Stop();PlayerPrefs.SetInt("TINT.muted",muted?1:0);PlayerPrefs.Save();}
    static float[] BuildCue(string name,int seed)
    {
        Random r=new Random(seed);
        double p=.92+r.NextDouble()*.16,amp=.90+.16*r.NextDouble(),d=r.NextDouble();
        double duration=name=="actuator"?.66:name=="door"?.52:name=="motor"?.31:name=="jet"?.31:name=="seat"?.45:name=="pry"?.46:name=="clean"?.47:name=="mix"?.52:
            name=="swipe"?.19:name=="computer"?.34:name=="close"?.28:.224;
        Synth s=new Synth(duration,unchecked((uint)seed+9361));
        switch(name){
            case "jet":
                s.Add(0,.284,1080*p,792*p,.106,Source.Noise,.036,.65);
                s.Add(0,.27,236*p,192*p,.035,Source.Triangle,.029,.70);
                break;
            case "motor":
                s.Add(0,.275,85*p,79*p,.085,Source.Sine,.025,.64);
                s.Add(0,.264,445*p,503*p,.084,Source.Noise,.032,.66);
                s.Add(.029,.168,166*p,105*p,.047,Source.Triangle,.012,.23);
                s.Add(.085,.151,1040*p,436*p,.081,Source.Noise,.016,.19);
                break;
            case "slowmotor":
                s.Add(0,.204,91*p,67*p,.062,Source.Sine,.025,.63);
                s.Add(0,.212,613*p,355*p,.055,Source.Noise,.032,.58);break;
            case "seat":
                s.Add(.0,.39,670*p,148*p,.146,Source.Noise,.031,.57);
                s.Add(.0,.39,490*p,281*p,.021,Source.Sine,.041,.39);break;
            case "drop":s.Splash(.008,.77);break;
            case "pump":
                s.Click(.0,1.23,.58);
                s.Add(.006,.203,920*p,232*p,.099,Source.Sine,.010,.33);
                s.Add(.015,.196,1875*p,498*p,.032,Source.Sine,.013,.30);
                s.Add(.02,.186,3120*p,712*p,.12,Source.Noise,.017,.32);break;
            case "latch":s.Click(0,.85,.81);s.Click(.079,1.3,.43);break;
            case "place":
                s.Add(0,.218,144*p,64*p,.15,Source.Sine,.004,.18);s.Click(.005,.47,.78);break;
            case "pry":
                s.Click(.0,1.58,.56);s.Click(.16,1.78,.52);s.Click(.31,1.66,.62);
                s.Add(.19,.24,103*p,205*p,.065,Source.Sine,.017,.25);break;
            case "actuator":
                s.Add(0,.65,293*p,146*p,.056,Source.Triangle,.035,.76);
                s.Add(.01,.63,1361*p,560*p,.093,Source.Noise,.059,.76);break;
            case "door":
                s.Add(0,.421,513*p,294*p,.071,Source.Noise,.044,.70);
                s.Click(.022,1.29,.46);break;
            case "computer":
                s.Click(0,1.14*p,.30);
                s.Add(.018,.19,428*p,1471*p,.073,Source.Noise,.022,.45);
                s.Add(.011,.14,167*p,338*p,.023,Source.Triangle,.018,.3);
                s.Add(.106,.11,346*p,277*p,.039,Source.Sine,.002,.11);
                s.Click(.109,1.47*p,.15);
                break;
            case "close":
                s.Add(.002,.144,1350*p,260*p,.071,Source.Noise,.016,.38);
                s.Add(.043,.127,189*p,111*p,.059,Source.Sine,.005,.14);
                s.Click(.072,.85*p,.24);
                break;
            case "select":
                // A damped button and a small wet pip from the color well.
                s.Click(0,1.08*p,.13);
                s.Add(.009,.069,380*p,806*p,.047*amp,Source.Sine,.003,.19);
                s.Add(.017,.084,976*p,1864*p,.024,Source.Noise,.006,.12);
                s.Add(.026,.069,1090*p,1610*p,.007,Source.Sine,.004,.08);
                break;
            case "mix":
                s.Click(.001,.7,.63);
                s.Add(.011,.214,170*p,76*p,.112,Source.Sine,.006,.22);
                s.Add(.047,.27,340*p,890*p,.106,Source.Noise,.033,.3);
                s.Add(.05,.265,88*p,179*p,.039,Source.Triangle,.021,.49);
                s.Click(.173,1.3*p,.21);
                s.Add(.164,.22,1010*p,310*p,.057,Source.Noise,.006,.28);
                break;
            case "camera":
                s.Add(.001,.066,2260*p,880*p,.082,Source.Noise,.001,.17);
                s.Add(.002,.086,322*p,210*p,.041,Source.Triangle,.001,.06);
                s.Click(.026+.008*d,1.13*p,.23);
                s.Add(.041,.068,827*p,471*p,.029,Source.Noise,.003,.22);
                break;
            case "click":
                s.Click(0,1.21*p,.21);
                s.Add(.021,.052,1690*p,640*p,.03,Source.Noise,.002,.15);
                break;
            case "swipe":
                // Short, overlapping grains. Only motion renews the layer.
                s.Add(0,.173,1470*p,860*p,.093*amp,Source.Noise,.021,.55);
                s.Add(.002,.174,472*p,661*p,.129*amp,Source.Noise,.026,.45);
                s.Add(.007,.146,3290*p,2280*p,.025*amp,Source.Noise,.022,.41);
                for(int j=0;j<8;j++){
                    double time=.006+j*.013+r.NextDouble()*.009;
                    s.Add(time,.026,(820+1270*r.NextDouble())*p,420*p,.04*r.NextDouble(),Source.Noise,.002,.14);
                }
                break;
            case "lift":
                s.Add(0,.068,572*p,1570*p,.091,Source.Noise,.005,.26);
                s.Add(.013,.064,207*p,443*p,.071,Source.Sine,.003,.17);
                s.Add(.028,.057,570*p,880*p,.016,Source.Sine,.003,.11);
                s.Add(.026,.103,1120*p,326*p,.064,Source.Noise,.009,.16);
                break;
            case "clean":
                s.Add(0,.215,650*p,2310*p,.083,Source.Noise,.036,.55);
                s.Add(.031,.192,275*p,543*p,.101,Source.Noise,.027,.42);
                s.Add(.148,.27,2130*p,550*p,.081,Source.Noise,.04,.44);
                s.Add(.151,.207,426*p,205*p,.094,Source.Noise,.032,.47);
                break;
            case "undo":
                s.Add(0,.12,1850*p,670*p,.076,Source.Noise,.017,.34);
                s.Add(.019,.077,471*p,206*p,.036,Source.Sine,.003,.22);
                s.Click(.07,1.31*p,.13);
                break;
        }
        double dc=0;
        for(int i=0;i<s.Mix.Length;i++){
            double dry=s.Mix[i],v=dry;
            if(i>=373)v+=s.Mix[i-373]*.073;
            if(i>=701)v+=s.Mix[i-701]*.036;
            dc+=.004*(v-dc);
            s.Mix[i]=(float)((v-dc)*amp);
        }
        return s.Mix;
    }

    enum Source { Sine, Triangle, Noise }
    sealed class Synth
    {
        public readonly float[] Mix;
        public Synth(double length=1,uint initial=927) {
            seed=initial;Mix=new float[(int)Math.Ceiling(Rate*length)];
        }
        uint seed = 927;

        // Swept excitation through a damped state-variable bandpass for friction,
        // or a decaying pitched transient for a small moving part hitting a stop.
        public void Add(double time, double length, double from, double to, double level,
            Source source = Source.Sine, double attack = .004, double hold = .18)
        {
            int start = (int)Math.Round(time * Rate);
            int n = Math.Min((int)Math.Round(length * Rate), Mix.Length - start);
            if (n < 2) return;
            int rise = Math.Max(1, (int)Math.Min(attack * Rate, .18 * n));
            int release = Math.Max(rise, (int)(hold * n));
            double decay = Math.Exp(-7.0 / (n - release));
            double step = from / Rate, slope = Math.Pow(to / from, 1.0 / n);
            double phase = 0, low = 0, band = 0, gain = level;
            for (int i = 0; i < n; i++)
            {
                double v;
                if (source == Source.Noise)
                {
                    seed = unchecked(1664525u * seed + 1013904223u);
                    double noise = unchecked((int)seed) / 2147483648.0;
                    double f = Math.Min(.86,2 * Math.PI * step);
                    low += f * band;
                    band += f * (noise - low - .92 * band);
                    v = band;
                }
                else
                {
                    v = source == Source.Triangle ?
                        1 - 4 * Math.Abs(phase - .5) : Math.Sin(phase * (2 * Math.PI));
                    phase += step;
                    if (phase >= 1) phase -= 1;
                }
                if (i > release) gain *= decay;
                Mix[start + i] += (float)(v * (i < rise ? level * i / rise : gain));
                step *= slope;
            }
        }

        public void Click(double time, double pitch, double scale = 1)
        {
            Add(time, .105, 260 * pitch, 81 * pitch, .196 * scale, Source.Triangle, .002, .09);
            Add(time, .072, 2430 * pitch, 620 * pitch, .168 * scale, Source.Noise, .001, .11);
            Add(time + .008, .081, 773 * pitch, 732 * pitch, .036 * scale, Source.Sine, .001, .04);
        }

        public void Splash(double time, double scale)
        {
            Add(time, .135, 142, 275, .143 * scale, Source.Sine, .008, .2);
            Add(time + .015, .165, 1150, 395, .19 * scale, Source.Noise, .011, .25);
            Add(time + .056, .078, 344, 527, .043 * scale, Source.Sine, .003, .16);
            Add(time + .104, .098, 640, 1030, .067 * scale, Source.Noise, .007, .13);
        }

        public void Pump(double time, double length)
        {
            // Brief descending valve chirp against the longer hiss of the tint stream.
            double pulse = Math.Min(.24, length * .52);
            double pitch=length>1?.94:length>.6?1.045:1.135;
            Click(time, 1.22*pitch, .42);
            Add(time+.006,pulse*.97,945*pitch,267*pitch,.095,Source.Sine,.010,.30);
            Add(time + .011, pulse, 921*pitch, 262*pitch, .039, Source.Triangle, .012, .36);
            Add(time + .017, pulse, 1878*pitch, 524*pitch, .021, Source.Sine, .012, .24);
            Add(time, pulse, 3450, 890, .124, Source.Noise, .01, .33);
            Add(time + .01, length, 1270, 486, .125, Source.Noise, .035, .80);
            Add(time, length, 213, 112, .045, Source.Triangle, .038, .70);
            Splash(time+.105,.63);
            Add(time+length-.075,.114,690*pitch,224*pitch,.055,Source.Sine,.007,.3);
            Add(time+length-.067,.101,2680*pitch,563*pitch,.087,Source.Noise,.004,.36);
            Add(time + length * .95, .055, 460, 100, .108, Source.Triangle, .002);
            Click(time + length, .9, .30);
        }
    }


}
