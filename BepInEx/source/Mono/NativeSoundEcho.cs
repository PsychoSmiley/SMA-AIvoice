using System;
using System.Threading;

namespace StudioVoice;

// Echo canceller for open speakers. A partitioned frequency-domain Kalman filter
// learns the whole path from game audio to microphone, 600 ms with room reverb,
// and stays stable while both people talk. A spectral stage then removes what a
// linear model cannot explain, such as speaker distortion.
internal sealed class NativeSoundEcho {
    public const int Block=320;
    const int Mask=16383,Size=2*Block,Bins=Block+1,Parts=30,Margin=400,Bands=8;
    const float Keep=.998f;
    readonly float[] history=new float[Mask+1];
    readonly float[] xr=new float[Parts*Bins],xi=new float[Parts*Bins],wr=new float[Parts*Bins],wi=new float[Parts*Bins],doubt=new float[Parts*Bins];
    readonly float[] re=new float[Size],im=new float[Size],yr=new float[Bins],yi=new float[Bins],near=new float[Bins],unsure=new float[Bins];
    readonly float[] lastError=new float[Block],lastEcho=new float[Block],error=new float[Block],echo=new float[Block],overlap=new float[Block],window=new float[Size];
    readonly float[] er=new float[Bins],ei=new float[Bins],echoPower=new float[Bins],prior=new float[Bins],meanError=new float[Bins],meanEcho=new float[Bins];
    readonly float[] cross=new float[Bands],square=new float[Bands];
    readonly Fourier fft=new();
    // Speaker and microphone clocks differ by a few parts per million. Kept between calls.
    static double drift;
    readonly float[] sinc=new float[65*8];
    double next,rate=drift,sn,st,sy,stt,sty;
    long end,origin;
    int count;
    int newest,tidy,bad,active;
    bool aligned;
    float lag,calm=1;

    public NativeSoundEcho(){
        for(int i=0;i<Size;i++)window[i]=(float)Math.Sin(Math.PI*(i+.5)/Size);
        for(int p=0;p<=64;p++)for(int k=0;k<8;k++){
            double x=k-3-p/64.0,edge=Math.Cos(Math.PI*x/8);
            sinc[p*8+k]=(float)(Math.Abs(x)<1e-9?1:Math.Sin(Math.PI*x)/(Math.PI*x)*edge*edge);
        }
        Reset();
    }
    // One writer, the Unity audio callback. Publish a completed block in one step.
    public void Render(float[] samples,int count){
        var at=Interlocked.Read(ref end);
        for(int i=0;i<count;i++)history[(int)(at++ & Mask)]=samples[i];
        Interlocked.Exchange(ref end,at);
    }
    void Reset(){
        Array.Clear(wr,0,wr.Length);Array.Clear(wi,0,wi.Length);
        for(int i=0;i<doubt.Length;i++)doubt[i]=.05f;
        for(int b=0;b<Bands;b++){cross[b]=.5f*(square[b]=1e-6f);}
        bad=0;
    }
    // Load the newest pair of game audio blocks as partition zero.
    void Advance(){
        next+=Block*(1+rate);
        newest=(newest+Parts-1)%Parts;
        float power=0;
        for(int i=0;i<Size;i++){
            double at=next+(i-Block)*(1+rate);
            float x=0;
            if(at>=4){
                long whole=(long)at;double part=(at-whole)*64;int row=(int)part;float mix=(float)(part-row);row*=8;
                for(int k=0;k<8;k++)x+=history[(int)((whole+k-3)&Mask)]*(sinc[row+k]+mix*(sinc[row+8+k]-sinc[row+k]));
            }
            re[i]=x;
            im[i]=0;power+=x*x;
        }
        active=power>1e-6f?Parts+1:Math.Max(0,active-1);
        fft.Run(re,im);
        Array.Copy(re,0,xr,newest*Bins,Bins);Array.Copy(im,0,xi,newest*Bins,Bins);
    }
    // Sound cards run on separate clocks. Follow the drift a few samples at a time and
    // move the learned response with it, so the direct sound never leaves the filter.
    void Slide(int by){
        var response=new float[Parts*Block];
        for(int p=0;p<Parts;p++){
            Array.Copy(wr,p*Bins,yr,0,Bins);Array.Copy(wi,p*Bins,yi,0,Bins);
            fft.Back(yr,yi,re,im);Array.Copy(re,0,response,p*Block,Block);
        }
        for(int p=0;p<Parts;p++){
            for(int i=0;i<Size;i++){
                int from=p*Block+i-by;
                re[i]=i<Block&&from>=0&&from<response.Length?response[from]:0;im[i]=0;
            }
            fft.Run(re,im);
            Array.Copy(re,0,wr,p*Bins,Bins);Array.Copy(im,0,wi,p*Bins,Bins);
        }
        next+=by-(Parts+1)*Block*(1+rate);
        for(int p=0;p<=Parts;p++)Advance();
    }
    // 'pending' is newer audio still in the microphone's ring. Moving the read
    // head back by that much keeps a late Unity frame from changing echo delay.
    public void Filter(float[] mic,int pending){
        long available=Interlocked.Read(ref end),head=available-pending-Block-Margin;
        if(head<0||pending>Block*15){aligned=false;return;}
        int steps=1;
        double gap=head-next-Block*(1+rate);
        if(!aligned||Math.Abs(gap)>Block*4){
            // Audio was skipped, usually by a loading freeze. The room is still the same.
            aligned=true;next=head-(Parts+1)*Block*(1+rate);lag=0;steps=Parts+1;
            origin=head;count=0;sn=st=sy=stt=sty=0;
        }
        else{
            lag+=((float)gap-lag)*.004f;
            // Fit a line through reference time against microphone time. Trust it as it grows.
            double t=++count,y=head-origin-t*Block;
            sn++;st+=t;sy+=y;stt+=t*t;sty+=t*y;
            if(count>250){
                double slope=(sn*sty-st*sy)/(sn*stt-st*st)/Block,trust=Math.Min(1,t*t/9e6);
                rate=Math.Max(-4e-4,Math.Min(4e-4,trust*slope+(1-trust)*drift));
                if(count>4000)drift=rate;
            }
        }
        while(steps-->0)Advance();
        if(Math.Abs(lag)>40){int by=(int)lag;Slide(by);lag-=by;}
        if(active==0){
            // Nothing played in the last 600 ms. Leave the caller untouched.
            Array.Copy(mic,error,Block);Array.Clear(echo,0,Block);Array.Clear(unsure,0,Bins);
            Clean(mic);return;
        }

        Array.Clear(yr,0,Bins);Array.Clear(yi,0,Bins);Array.Clear(unsure,0,Bins);
        for(int p=0;p<Parts;p++){
            int x=(newest+p)%Parts*Bins,w=p*Bins;
            for(int k=0;k<Bins;k++){
                float a=xr[x+k],b=xi[x+k],c=wr[w+k],d=wi[w+k];
                yr[k]+=a*c-b*d;yi[k]+=a*d+b*c;unsure[k]+=.5f*doubt[w+k]*(a*a+b*b);
            }
        }
        fft.Back(yr,yi,re,im);
        float before=1e-9f,after=0;
        for(int i=0;i<Block;i++){
            echo[i]=re[Block+i];error[i]=mic[i]-echo[i];
            before+=mic[i]*mic[i];after+=error[i]*error[i];
        }
        Learn();
        // A moved speaker or microphone. Forget the old room after a second of harm.
        bad=after>before*1.6f&&before>1e-3f?bad+1:Math.Max(0,bad-1);
        if(bad>40)Reset();
        Clean(mic);
    }
    void Learn(){
        Array.Clear(re,0,Size);Array.Clear(im,0,Size);
        Array.Copy(error,0,re,Block,Block);
        fft.Run(re,im);
        Array.Copy(re,er,Bins);Array.Copy(im,ei,Bins);
        for(int k=0;k<Bins;k++){
            float power=er[k]*er[k]+ei[k]*ei[k];
            near[k]=Math.Max(power,near[k]*.8f+power*.2f);
            im[k]=1/(unsure[k]+near[k]+1e-7f);
        }
        const float forget=Keep*Keep;
        for(int p=0;p<Parts;p++){
            int x=(newest+p)%Parts*Bins,w=p*Bins;
            for(int k=0;k<Bins;k++){
                float a=xr[x+k],b=xi[x+k],gain=doubt[w+k]*im[k];
                float r=wr[w+k]+=gain*(a*er[k]+b*ei[k]),i=wi[w+k]+=gain*(a*ei[k]-b*er[k]);
                doubt[w+k]=forget*Math.Max(0,1-.5f*gain*(a*a+b*b))*doubt[w+k]+(1-forget)*(r*r+i*i)+1e-9f;
            }
        }
        // Keep each partition causal. Spread this cost over several blocks.
        for(int n=0;n<5;n++){
            int w=tidy*Bins;tidy=(tidy+1)%Parts;
            Array.Copy(wr,w,yr,0,Bins);Array.Copy(wi,w,yi,0,Bins);
            fft.Back(yr,yi,re,im);
            Array.Clear(im,0,Size);Array.Clear(re,Block,Block);
            fft.Run(re,im);
            Array.Copy(re,0,wr,w,Bins);Array.Copy(im,0,wi,w,Bins);
        }
    }
    // Two real frames fit in one complex transform: what is left, and the echo estimate.
    void Clean(float[] mic){
        for(int i=0;i<Block;i++){
            re[i]=lastError[i]*window[i];im[i]=lastEcho[i]*window[i];
            re[Block+i]=error[i]*window[Block+i];im[Block+i]=echo[i]*window[Block+i];
        }
        Array.Copy(error,lastError,Block);Array.Copy(echo,lastEcho,Block);
        fft.Run(re,im);
        for(int k=0;k<Bins;k++){
            int m=(Size-k)%Size;
            float ar=.5f*(re[k]+re[m]),ai=.5f*(im[k]-im[m]),br=.5f*(im[k]+im[m]),bi=.5f*(re[m]-re[k]);
            er[k]=ar;ei[k]=ai;
            float left=ar*ar+ai*ai,heard=br*br+bi*bi;
            echoPower[k]=Math.Max(heard,echoPower[k]*.6f);
            // Echo that still leaks rises and falls with the estimate. The caller does not.
            float a=left-meanError[k],b=heard-meanEcho[k];
            meanError[k]+=.03f*a;meanEcho[k]+=.03f*b;
            int band=Band(k);
            cross[band]+=a*b;square[band]+=b*b;
        }
        for(int b=0;b<Bands;b++){cross[b]*=.985f;square[b]=square[b]*.985f+1e-9f;}
        for(int k=0;k<Bins;k++){
            int band=Band(k);
            float leak=Math.Max(.003f,Math.Min(1,cross[band]/square[band]));
            float left=er[k]*er[k]+ei[k]*ei[k],rest=2.5f*leak*echoPower[k]+.5f*unsure[k]+1e-8f;
            float ratio=left/rest;
            float snr=.86f*prior[k]+.14f*Math.Max(0,ratio-1);
            float g=Math.Max(.03f,snr/(1+snr));
            prior[k]=Math.Min(1e4f,g*g*ratio);
            yr[k]=er[k]*g;yi[k]=ei[k]*g;
        }
        // Almost all echo. Lower the whole block so the later gain cannot raise it again.
        float kept=0,total=1e-9f;
        for(int k=6;k<150;k++){float p=er[k]*er[k]+ei[k]*ei[k];total+=p;kept+=yr[k]*yr[k]+yi[k]*yi[k];}
        calm+=((kept<total*.12f?.15f:1)-calm)*(kept<total*.12f?.35f:.8f);
        for(int k=0;k<Bins;k++){yr[k]*=calm;yi[k]*=calm;}
        fft.Back(yr,yi,re,im);
        for(int i=0;i<Block;i++){
            mic[i]=overlap[i]+re[i]*window[i];
            overlap[i]=re[Block+i]*window[Block+i];
        }
    }
    static int Band(int k)=>k<10?0:k<20?1:k<36?2:k<60?3:k<96?4:k<150?5:k<220?6:7;

    // 640 points, five interleaved radix-2 transforms of 128.
    sealed class Fourier {
        const int Q=128;
        readonly float[] c=new float[Size],s=new float[Size],a=new float[Size],b=new float[Size];
        readonly int[] order=new int[Q];
        public Fourier(){
            for(int i=0;i<Size;i++){c[i]=(float)Math.Cos(2*Math.PI*i/Size);s[i]=-(float)Math.Sin(2*Math.PI*i/Size);}
            for(int i=0;i<Q;i++)for(int j=0;j<7;j++)if((i>>j&1)!=0)order[i]|=64>>j;
        }
        public void Run(float[] re,float[] im){
            for(int r=0;r<5;r++){
                int o=r*Q;
                for(int n=0;n<Q;n++){a[o+order[n]]=re[5*n+r];b[o+order[n]]=im[5*n+r];}
                for(int half=1;half<Q;half*=2){
                    int turn=Size/(2*half);
                    for(int j=0;j<half;j++){
                        float wc=c[j*turn],ws=s[j*turn];
                        for(int i=o+j;i<o+Q;i+=2*half){
                            int m=i+half;
                            float tr=a[m]*wc-b[m]*ws,ti=a[m]*ws+b[m]*wc;
                            a[m]=a[i]-tr;b[m]=b[i]-ti;a[i]+=tr;b[i]+=ti;
                        }
                    }
                }
            }
            for(int k=0;k<Size;k++){
                int j=k&(Q-1);float sr=a[j],si=b[j];
                for(int r=1;r<5;r++){
                    int t=r*k%Size,m=r*Q+j;
                    sr+=a[m]*c[t]-b[m]*s[t];si+=a[m]*s[t]+b[m]*c[t];
                }
                re[k]=sr;im[k]=si;
            }
        }
        // Real signal from half a spectrum.
        public void Back(float[] hr,float[] hi,float[] re,float[] im){
            for(int k=0;k<Bins;k++){re[k]=hr[k];im[k]=-hi[k];}
            for(int k=Bins;k<Size;k++){re[k]=hr[Size-k];im[k]=hi[Size-k];}
            Run(re,im);
            const float scale=1f/Size;
            for(int i=0;i<Size;i++)re[i]*=scale;
        }
    }
}
