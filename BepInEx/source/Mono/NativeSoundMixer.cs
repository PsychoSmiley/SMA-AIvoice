using System;
using System.Threading;

namespace StudioVoice;

// The render callback owns playback, the transport writes signed little-endian
// mono PCM. One bounded ring also keeps enough remote speech for Repeat.
internal sealed class NativeSoundMixer {
    const int Rate=24000, Mask=(1<<19)-1;
    readonly float[] samples=new float[Mask+1],reference=new float[2048];
    readonly float[] target=new float[8],gains=new float[8];
    readonly int outputRate;
    readonly float gainStep;
    readonly double increment;
    long written,read,lastWord,replay,replayEnd,clearAt=-1;
    int preRoll,playTone,repeat,tone;
    bool started;
    double phase;
    int down,count;
    float sum,preVolume,filtered;
    float energy,low,mid,high,hiss;
    int frames;
    Split bass=new(470),voice=new(1250),bright=new(3200);
    public readonly NativeSoundEcho Echo=new();
    public volatile float Lip;
    public volatile int Viseme;
    public volatile float X,Z=1,Distance=1,Facing=1,Volume=1.5f;
    public volatile bool Direct;

    public NativeSoundMixer(int rate){
        outputRate=rate;
        increment=(double)Rate/rate;gainStep=1f/(.02f*rate);
    }
    public void Push(byte[] pcm){
        if(pcm==null||pcm.Length==0||pcm.Length>2*Mask)return;
        long cursor=Interlocked.Read(ref written);
        for(int i=1;i<pcm.Length;i+=2){
            samples[(int)(cursor++&Mask)]=(short)(pcm[i-1]|(pcm[i]<<8))*(1f/32768);
        }
        Interlocked.Exchange(ref written,cursor);
    }
    public void Repeat()=>Interlocked.Exchange(ref repeat,1);
    public void Test()=>Interlocked.Exchange(ref playTone,1);
    public void Clear()=>Interlocked.Exchange(ref clearAt,Interlocked.Read(ref written));

    static float Root(float f)=>(float)Math.Sqrt(f);
    static float Limit(float v){
        float amplitude=Math.Abs(v);
        return amplitude<=.72f?v:Math.Sign(v)*(.72f+.2f*(float)Math.Tanh((amplitude-.72f)*5));
    }
    // Unity 5.1 order is L R C LFE SL SR. Leave bass management to the receiver.
    static readonly int[] ring={4,0,2,1,5,4};
    static readonly float[] angles={-110,-30,0,30,110,250};
    float Route(int channels){
        Array.Clear(target,0,target.Length);
        if(Direct){target[0]=target[1]=1;return 1;}
        float x=X,z=Z,front=.5f+.5f*Math.Max(-1,Math.Min(1,Facing));
        float angle=(float)(Math.Atan2(x,z)*180/Math.PI);
        float gain=(.74f+.26f*front)*Math.Min(1.05f,1f/(.8f+.28f*Math.Max(0,Distance-.65f)));
        float rear=z<0?.85f:1;
        if(channels>=6){
            if(angle<angles[0])angle+=360;
            int k=1;while(k<angles.Length-1&&angle>angles[k])k++;
            double a=(angle-angles[k-1])/(angles[k]-angles[k-1])*Math.PI*.5;
            target[ring[k-1]]=gain*(float)Math.Cos(a);
            target[ring[k]]=gain*(float)Math.Sin(a);
            float leak=target[2]*.54f;
            for(int i=0;i<2;i++)target[i]=Root(target[i]*target[i]+leak*leak);
            target[2]*=.6456f;
        }else if(channels==1)target[0]=gain*rear;
        else{
            float pan=(float)Math.Sin(angle*Math.PI/180);
            target[0]=Root(.5f*(1-pan))*gain*rear;
            target[1]=Root(.5f*(1+pan))*gain*rear;
        }
        return 1f-(float)Math.Exp(-2*Math.PI*rear*(4100+11800*front)/outputRate);
    }
    void Prepare(long end,int length){
        long boundary=Interlocked.Exchange(ref clearAt,-1);
        if(boundary>=0){
            // Samples for the next turn can arrive before this audio block.
            read=boundary;lastWord=replayEnd=0;started=false;preRoll=0;phase=0;
        }
        if(end-read>4*Rate){read=end-Rate/10;phase=0;}
        if(!started&&end>read){
            preRoll+=length;
            if(end-read>=Rate/25||preRoll>=outputRate/15)started=true;
        }
        if(Interlocked.Exchange(ref repeat,0)!=0&&lastWord>0){
            replayEnd=Math.Min(read,lastWord+Rate/8);
            replay=Math.Max(Math.Max(0,end-Mask+Rate),replayEnd-9*Rate);
            while(replay<replayEnd&&Math.Abs(samples[(int)(replay&Mask)])<.008f)replay++;
            replay=Math.Max(0,replay-Rate/100);
        }
        if(Interlocked.Exchange(ref playTone,0)!=0)tone=outputRate/2;
    }
    float Sample(long end){
        bool playing=started&&read<end;
        // Full duplex: silence may arrive throughout a replay. New speech wins.
        if(playing&&replay<replayEnd&&Math.Abs(samples[(int)(read&Mask)])>.008f)replay=replayEnd;
        long at=replay<replayEnd?replay:read;
        if(!playing&&replay>=replayEnd){started=false;preRoll=0;phase=0;return 0;}
        float a=samples[(int)(at&Mask)],b=at+1<end?samples[(int)((at+1)&Mask)]:a;
        float value=a+(float)phase*(b-a);
        phase+=increment;
        int n=(int)phase;phase-=n;
        if(replay<replayEnd)replay+=n;
        else if(Math.Abs(value)>.008f)lastWord=read;
        if(playing)read=Math.Min(end,read+n);
        return value;
    }
    public void Render(float[] data,int channels){
        if(channels<1||channels>8){Array.Clear(data,0,data.Length);return;}
        long end=Interlocked.Read(ref written);
        Prepare(end,data.Length/channels);
        float alpha=Route(channels),volume=Volume;
        int refs=0;
        for(int offset=0;offset<data.Length;offset+=channels){
            float dry=Sample(end);
            filtered+=alpha*(dry-filtered);
            float value=Limit(filtered*volume);
            if(tone>0){
                float t=.5f-(float)tone--/outputRate;
                int hz=t<.23f?440:660;
                if(t>=.23f)t-=.23f;
                value+=(float)(.085*Math.Sin(2*Math.PI*hz*t)*Math.Min(1,t*120)*Math.Exp(-22*t));
            }
            float power=0;
            for(int i=0;i<channels;i++){
                float g=gains[i]+=gainStep*(target[i]-gains[i]);
                data[offset+i]=value*g;power+=g*g;
            }
            sum+=value*Root(power);preVolume+=dry;count++;
            down+=16000;
            if(down>=outputRate){
                down-=outputRate;
                Analyze(preVolume/count);
                reference[refs++]=sum/count;
                count=0;sum=preVolume=0;
                if(refs==reference.Length){Echo.Render(reference,refs);refs=0;}
            }
        }
        if(refs>0)Echo.Render(reference,refs);
    }
    // Filter the dry remote signal so muting the speakers does not freeze the jaw.
    void Analyze(float x){
        energy+=x*x;
        float a=bass.Low(x,out var rest);
        float b=voice.Low(rest,out rest);
        float c=bright.Low(rest,out var noise);
        low+=a*a;mid+=b*b;high+=c*c;hiss+=noise*noise;
        if(++frames<NativeSoundEcho.Block)return;
        float rms=Root(energy/frames);
        low=Root(low);mid=Root(mid);high=Root(high);
        Viseme=rms<=.003f?0:Root(hiss)>(low+mid+high)*.62f?4:
            high>(low+mid)*.55f?3:low>mid*1.6f&&high<low*.32f?2:1;
        Lip=Math.Min(1,Root(Math.Max(0,(rms-.003f)*11)));
        energy=low=mid=high=hiss=0;frames=0;
    }
    struct Split {
        readonly float g,d;
        float s1,s2;
        public Split(int hz){
            g=(float)Math.Tan(Math.PI*hz/16000);
            d=1/(1+g*(g+1.414214f));s1=s2=0;
        }
        public float Low(float sample,out float high){
            float band=d*(s1+g*(sample-s2)),low=s2+g*band;
            s1=2*band-s1;s2=2*low-s2;
            high=sample-1.414214f*band-low;
            return low;
        }
    }
}
