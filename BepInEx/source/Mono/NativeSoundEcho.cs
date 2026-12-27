using System;
using System.Threading;

namespace StudioVoice;

// The render and microphone clocks are independent. Locate the acoustic path
// in the last 360 ms, then track its impulse response at 16 kHz. A low
// correlation freezes adaptation so the caller can talk over the model.
internal sealed class NativeSoundEcho {
    public const int Block=320;
    const int Mask=16383, Search=5760, Taps=192, Lead=12;
    readonly float[] history=new float[Mask+1],filter=new float[Taps];
    readonly float[] span=new float[Taps+Block],output=new float[Block];
    long end,next;
    int retry;

    // One writer, the Unity audio callback. Publish a completed block in one step.
    public void Render(float[] samples,int count){
        var at=Interlocked.Read(ref end);
        for(int i=0;i<count;i++)history[(int)(at++ & Mask)]=samples[i];
        Interlocked.Exchange(ref end,at);
    }

    float Match(float[] mic,long at,int step,float power,out float gain){
        float dot=0,energy=1e-8f;
        int pos=(int)at;
        for(int i=0;i<Block;i+=step){
            float sample=history[(pos+i)&Mask];
            dot+=sample*mic[i];energy+=sample*sample;
        }
        gain=dot/energy;
        if(energy*step<.0004f||Math.Abs(gain)>5)return 0;
        return dot*dot*step/(power*energy);
    }

    // 'pending' is newer audio still in the microphone's ring. Moving the read
    // head back by that much keeps a late Unity frame from changing echo delay.
    public void Filter(float[] mic,int pending){
        long available=Interlocked.Read(ref end);
        long head=available-pending-Block;
        if(head<0||pending>Mask-Search-Block-Taps){next=0;return;}
        float power=1e-8f;
        for(int i=0;i<Block;i++)power+=mic[i]*mic[i];
        long best=next;
        if(best<=0||best>available-Block||Math.Abs(head-best)>Search)best=0;
        float gain=0,score=best==0?0:Match(mic,best,1,power,out gain);
        if(power>.00015f&&score<.34f&&--retry<=0){
            retry=4;
            long coarse=head;
            float peak=0;
            for(long at=head;at>=Math.Max(0,head-Search);at-=4){
                float s=Match(mic,at,4,power,out _);
                if(s>peak){peak=s;coarse=at;}
            }
            if(peak>.15f){
                for(long at=Math.Max(coarse-5,0);at<=Math.Min(coarse+5,available-Block);at++){
                    float s=Match(mic,at,1,power,out float scale);
                    if(s>Math.Max(.38f,score+.08f)){score=s;gain=scale;best=at;}
                }
            }
        }
        if(best==0){next=0;return;}
        if(next!=best){
            Array.Clear(filter,0,Taps);
            filter[Lead]=gain;
        }
        next=best+Block;
        // Linearize the short window once rather than wrap each FIR tap.
        long origin=best+Lead-Taps+1;
        float norm=.0001f;
        for(int i=0;i<span.Length;i++){
            long absolute=origin+i;
            float x=absolute<0||absolute>=available?0:history[(int)(absolute&Mask)];
            span[i]=x;
            if(i<Taps)norm+=x*x;
        }
        float error=0;
        float adapt=score>.62f?.28f:score>.42f?.055f:0;
        for(int i=0;i<Block;i++){
            int t=i+Taps-1;
            float estimate=0;
            for(int j=0;j<Taps;j++)estimate+=span[t-j]*filter[j];
            float residual=mic[i]-estimate;
            output[i]=residual;error+=residual*residual;
            if(adapt>0&&norm>.001f){
                float scale=adapt*residual/norm;
                for(int j=0;j<Taps;j++)filter[j]+=scale*span[t-j];
            }
            norm+=span[t+1]*span[t+1]-span[i]*span[i];
        }
        if(error>power*1.1f){
            // A louder near-end source can briefly decorrelate the waveform.
            // Keep the learned path until a better delay is actually measured.
            retry=0;return;
        }
        float trim=score>.66f&&error<power*.04f?.28f:1;
        for(int i=0;i<Block;i++)mic[i]=output[i]*trim;
    }
}
