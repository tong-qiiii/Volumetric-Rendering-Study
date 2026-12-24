using UnityEngine;

// Use the audio DSP clock rather than an Update countdown. Each strike owns
// its own scheduled voice, so a later flash need not cut off a rolling tail.
internal sealed class CloudWeatherAudio : System.IDisposable
{
    public const float SoundSpeed=343f;
    sealed class Voice
    {
        public AudioSource source;
        public AudioLowPassFilter filter;
        public double onset,end,wait;
        public bool held;
    }
    readonly GameObject root;
    readonly AudioSource bed;
    readonly AudioClip[] thunder;
    readonly Voice[] voices=new Voice[5];
    bool frozen;
    int next;
    public bool Active { get; private set; }

    public CloudWeatherAudio(Transform stage)
    {
        root=new GameObject("Cloud weather audio"){hideFlags=HideFlags.DontSave};
        root.transform.SetParent(stage,false);
        bed=Source("Rain");
        bed.loop=true;
        bed.clip=Resources.Load<AudioClip>("RainBed");
        bed.volume=0;
        thunder=new[]{Resources.Load<AudioClip>("Thunder1"),Resources.Load<AudioClip>("Thunder2")};
        if(!bed.clip || !thunder[0] || !thunder[1])Debug.LogWarning("天气音频资源不完整，请检查 Resources。");
    }
    AudioSource Source(string name)
    {
        var go=new GameObject(name){hideFlags=HideFlags.DontSave};
        go.transform.SetParent(root.transform,false);
        var s=go.AddComponent<AudioSource>();
        s.playOnAwake=false;
        s.dopplerLevel=0;
        return s;
    }
    Voice CreateVoice()
    {
        var s=Source("Thunder");
        s.spatialBlend=.85f;
        s.spread=46;
        // Distance attenuation is applied once below, independently of panning.
        s.rolloffMode=AudioRolloffMode.Linear;
        s.minDistance=2000;
        s.maxDistance=2100;
        return new Voice{source=s,filter=s.gameObject.AddComponent<AudioLowPassFilter>()};
    }
    static void Schedule(Voice v,double now)
    {
        v.onset=now+v.wait;
        v.end=v.onset+v.source.clip.length/v.source.pitch;
        v.source.PlayScheduled(v.onset);
        v.wait=0;
    }
    public void Strike(Vector3 position,float distance,float energy)
    {
        var v=voices[next%voices.Length]??=CreateVoice();
        var s=v.source;
        s.Stop();
        s.clip=thunder[next++%thunder.Length];
        if(!s.clip)return;
        s.transform.position=position;
        s.pitch=Mathf.Lerp(.92f,1.04f,Mathf.InverseLerp(.92f,1.32f,energy));
        s.volume=.68f*Mathf.Clamp(energy,.85f,1.08f)/(1+distance/560);
        v.filter.cutoffFrequency=Mathf.Lerp(11500,1350,Mathf.InverseLerp(0,720,distance));
        v.wait=distance/SoundSpeed;
        v.held=false;
        v.onset=v.end=0;
        if(!frozen){Schedule(v,AudioSettings.dspTime);Active=true;}
    }
    public void Tick(bool pause,float intensity,float local,float distant)
    {
        double now=AudioSettings.dspTime;
        if(pause!=frozen)
        {
            frozen=pause;
            if(pause)bed.Pause();else bed.UnPause();
            foreach(var v in voices)
            {
                if(v==null)continue;
                if(pause)
                {
                    if(v.onset>now)
                    {
                        v.wait=v.onset-now;
                        v.source.Stop();
                        v.onset=v.end=0;
                    }
                    else if(v.end>now)
                    {
                        v.held=true;
                        v.source.Pause();
                        v.end-=now;
                    }
                }
                else if(v.held)
                {
                    v.held=false;
                    v.end+=now;
                    v.source.UnPause();
                }
                else if(v.wait>0)Schedule(v,now);
            }
        }
        Active=false;
        if(frozen)return;
        float target=intensity*Mathf.Lerp(Mathf.Min(.42f,1.25f*distant),.54f,local);
        bed.volume=Mathf.MoveTowards(bed.volume,target,Time.unscaledDeltaTime*1.5f);
        if(bed.volume>.0001f && bed.clip)
        {
            if(!bed.isPlaying)bed.Play();
            Active=true;
        }
        else if(bed.isPlaying)bed.Stop();
        foreach(var v in voices)if(v!=null && v.end>now)Active=true;
    }
    public void Silence()
    {
        if(!frozen && !Active)return;
        if(bed){bed.Stop();bed.volume=0;}
        foreach(var v in voices)
        {
            if(v==null)continue;
            if(v.source)v.source.Stop();
            v.onset=v.end=v.wait=0;
            v.held=false;
        }
        frozen=Active=false;
    }
    public void Dispose()
    {
        Silence();
        if(root)Object.Destroy(root);
    }
}
