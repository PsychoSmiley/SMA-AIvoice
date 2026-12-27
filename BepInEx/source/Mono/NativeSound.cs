using System;
using System.Reflection;
using UnityEngine;
using U=UnityEngine.Object;

namespace StudioVoice;

// Attached to a dedicated child. This callback runs on Unity's audio thread.
// The clip provides the channel layout, the mixer replaces every sample.
internal sealed class NativeSoundOutput:MonoBehaviour {
    public volatile NativeSoundMixer Mixer;
    void OnAudioFilterRead(float[] data,int channels){
        var m=Mixer;
        if(m==null)Array.Clear(data,0,data.Length);
        else m.Render(data,channels);
    }
}

internal sealed class NativeSound:IDisposable {
    const int Block=NativeSoundEcho.Block;
    readonly GameObject owner;
    readonly float[] mono=new float[Block];
    GameObject output;
    NativeSoundOutput filter;
    AudioSource source;
    AudioClip silence,mic;
    volatile NativeSoundMixer mixer;
    Action<byte[]> send;
    float[] capture;
    byte[] packet;
    int position,step,bytes,sampleRate,channels,volume=150;
    string mode="auto";
    float lastInput,stopAt,previous,dc,noise=.0006f,gain=1;
    Type spatialType;
    PropertyInfo x,z,distance,facing;
    public NativeSound(GameObject owner){this.owner=owner;}
    public float Lip=>mixer?.Lip??0;
    public int Viseme=>mixer?.Viseme??0;

    static int ChannelCount()=>AudioSettings.speakerMode switch{
        AudioSpeakerMode.Mono=>1,AudioSpeakerMode.Mode5point1=>6,AudioSpeakerMode.Mode7point1=>8,_=>2
    };
    void OpenOutput(){
        sampleRate=AudioSettings.outputSampleRate;
        if(sampleRate<16000)throw new InvalidOperationException("No suitable game audio output.");
        channels=ChannelCount();
        output=new GameObject("Studio Voice audio");
        output.transform.SetParent(owner.transform,false);
        source=output.AddComponent<AudioSource>();
        source.playOnAwake=false;source.loop=true;source.spatialBlend=0;
        source.ignoreListenerPause=true;source.bypassReverbZones=true;source.priority=0;
        filter=output.AddComponent<NativeSoundOutput>();
        silence=AudioClip.Create("Studio Voice",1024,channels,sampleRate,false);
        filter.Mixer=mixer=new NativeSoundMixer(sampleRate){Volume=volume*.01f,Direct=mode!="surround"};
        source.clip=silence;
        source.Play();
    }
    void CloseOutput(){
        mixer=null;
        if(filter)filter.Mixer=null;
        if(source){source.Stop();source.clip=null;}
        if(silence)U.Destroy(silence);
        if(output)U.Destroy(output);
        output=null;silence=null;source=null;filter=null;
    }
    public void Start(Action<byte[]> sender){
        if(sender==null)throw new ArgumentNullException(nameof(sender));
        Stop();
        try{
            if(Microphone.devices.Length==0)throw new InvalidOperationException("Microphone not found. Check desktop microphone access.");
            if(Microphone.IsRecording(null))throw new InvalidOperationException("Another game component is using the microphone.");
            OpenOutput();
            mic=Microphone.Start(null,true,2,16000);
            if(!mic||mic.frequency<8000||mic.channels<1)throw new InvalidOperationException("Could not start the default microphone.");
            step=mic.frequency/50;
            capture=new float[step*mic.channels];
            position=bytes=0;packet=new byte[Block*4];send=sender;
            previous=dc=0;noise=.0006f;gain=1;
            lastInput=Time.realtimeSinceStartup;
        }catch{Stop();throw;}
    }
    // Called from transport workers. No Unity APIs on this path.
    public void Push(byte[] pcm24k)=>mixer?.Push(pcm24k);
    public void ClearPlayback()=>mixer?.Clear();
    public void Repeat()=>mixer?.Repeat();
    public void Settings(int volume,string output){
        this.volume=Math.Min(200,Math.Max(0,volume));mode=output??"auto";
        if(mixer!=null)mixer.Volume=this.volume*.01f;
    }
    public void Test(){
        if(mixer==null)OpenOutput();
        stopAt=Time.realtimeSinceStartup+.85f;
        mixer.Test();
    }
    void Spatial(object value){
        mixer.Direct=mode=="front"||mode=="auto"&&value==null;
        if(value==null){mixer.X=0;mixer.Z=mixer.Distance=mixer.Facing=1;return;}
        if(spatialType!=value.GetType()){
            spatialType=value.GetType();
            x=spatialType.GetProperty("x");z=spatialType.GetProperty("z");
            distance=spatialType.GetProperty("distance");facing=spatialType.GetProperty("facing");
        }
        mixer.X=(float)(x?.GetValue(value)??0f);
        mixer.Z=(float)(z?.GetValue(value)??1f);
        mixer.Distance=(float)(distance?.GetValue(value)??1f);
        mixer.Facing=(float)(facing?.GetValue(value)??1f);
    }
    public void Tick(object spatial){
        if(mixer==null)return;
        float now=Time.realtimeSinceStartup;
        if(send==null&&now>=stopAt){CloseOutput();return;}
        if(sampleRate!=AudioSettings.outputSampleRate||channels!=ChannelCount()||!source){
            CloseOutput();OpenOutput();
        }
        Spatial(spatial);
        if(send==null)return;
        if(!mic)throw new InvalidOperationException("Microphone disconnected.");
        int end=Microphone.GetPosition(null);
        int backlog=end<0?0:(end-position+mic.samples)%mic.samples;
        if(backlog<step){
            if(now-lastInput>2)throw new InvalidOperationException("Microphone stopped. Check input device and permissions.");
            return;
        }
        lastInput=now;
        if(backlog>step*25){
            // After a long loading freeze, don't replay stale commands.
            backlog=step*4;position=(end+mic.samples-backlog)%mic.samples;bytes=0;
        }
        while(send!=null&&backlog>=step){
            if(!mic.GetData(capture,position))throw new InvalidOperationException("Could not read microphone samples.");
            position=(position+step)%mic.samples;backlog-=step;
            Encode(mic.channels,backlog*Block/step);
        }
    }
    void Encode(int n,int pending){
        // Downmix first. Unity normally returns the requested 16 kHz.
        for(int i=0;i<Block;i++){
            int at=i*step/Block,until=Math.Max(at+1,(i+1)*step/Block);
            float value=0;
            for(int j=at*n;j<until*n;j++)value+=capture[j];
            value/=n*(until-at);
            dc=value-previous+.975f*dc;
            previous=value;mono[i]=dc;
        }
        mixer.Echo.Filter(mono,pending);
        float power=0;
        foreach(float sample in mono)power+=sample*sample;
        float rms=(float)Math.Sqrt(power/Block);
        noise+=(rms-noise)*(rms<noise?.12f:.0006f);
        float threshold=Math.Max(.0008f,Math.Min(.004f,noise*2));
        // Soft attenuation only. Keep the 40 ms PCM cadence during silence.
        float level=rms<threshold?.28f:.86f;
        if(rms>threshold*2)level=Math.Min(3,.085f/rms);
        gain+=(level-gain)*(level<gain?.65f:.12f);
        foreach(float sample in mono){
            int pcm=(int)(Math.Max(-1,Math.Min(1,sample*gain))*32767);
            packet[bytes++]=(byte)pcm;packet[bytes++]=(byte)(pcm>>8);
        }
        if(bytes!=packet.Length)return;
        var ready=packet;bytes=0;packet=new byte[Block*4];
        send(ready);
    }
    public void Stop(){
        send=null;packet=null;capture=null;
        try{if(mic)Microphone.End(null);}
        finally{
            if(mic)U.Destroy(mic);
            mic=null;CloseOutput();
        }
    }
    public void Dispose()=>Stop();
}
