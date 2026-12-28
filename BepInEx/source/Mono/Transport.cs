using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace StudioVoice;

internal interface IVoiceWire {
    Uri Endpoint {get;}
    JObject Start(JObject config);
    JObject Audio(byte[] pcm);
    JObject Command(JObject data);
    JObject Event(JObject data,Action<byte[]> play);
}

// One connection per character. Exactly one task owns each side of the socket.
// Callbacks run on the thread pool. Queue events before touching Unity objects.
internal sealed class VoiceTransport : IDisposable {
    const int MaxMessage=1024*1024;
    readonly ClientWebSocket socket;
    readonly CancellationTokenSource lifetime=new();
    readonly SemaphoreSlim wake=new(0,1);
    readonly Queue<JObject> commands=new();
    readonly Queue<byte[]> audio=new();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Action<JObject> receive;
    readonly Action<string> failure;
    readonly Action<byte[]> play;
    readonly IVoiceWire wire;
#if STUDIO_WEBRTC
    readonly OpenAiRtc rtc;
#endif
    readonly JObject start;
    readonly bool video;
    byte[] image;
    int buffered;
    long nextFrame;
    volatile bool ready,stopping;
    bool running;
    string problem;
    string Label=>wire is GeminiSocket?"Gemini":"OpenAI";

    public VoiceTransport(string provider,string key,JObject config,bool video,bool turns,
                          Action<JObject> receive,Action<string> failure,Action<byte[]> onPcm){
        this.receive=receive;
        this.failure=failure;
        play=onPcm;
        this.video=video;
        if(!VoiceKeys.Valid(key,provider))throw new ArgumentException("Expected a project key for the selected provider.");
        switch(provider){
            case "gemini":
                wire=new GeminiSocket(turns);
                socket=new ClientWebSocket();
                socket.Options.SetRequestHeader("x-goog-api-key",key);
                break;
            case "openai":
                if(video){
#if STUDIO_WEBRTC
                    rtc=new OpenAiRtc(key,config,receive,failure,onPcm);
                    return;
#else
                    throw new NotSupportedException("GPT-Live video requires WebRTC. Select microphone only.");
#endif
                }
                wire=new OpenAiSocket();
                socket=new ClientWebSocket();
                socket.Options.SetRequestHeader("Authorization","Bearer "+key);
                break;
            default:throw new ArgumentException("Unsupported voice provider.");
        }
        start=wire.Start(config);
    }
    public Task Run(){
#if STUDIO_WEBRTC
        if(rtc!=null)return rtc.Run();
#endif
        lock(commands){
            if(running||stopping)throw new InvalidOperationException("Voice connection already used.");
            running=true;
            return Task.Run(Connect);
        }
    }
    async Task Connect(){
        var token=lifetime.Token;
        Task incoming=null,outgoing=null;
        try{
            lifetime.CancelAfter(20000);
            await socket.ConnectAsync(wire.Endpoint,token).ConfigureAwait(false);
            await Write(start).ConfigureAwait(false);
            incoming=Read();
            outgoing=Transmit();
            var first=await Task.WhenAny(incoming,outgoing).ConfigureAwait(false);
            await first.ConfigureAwait(false);
            if(first==outgoing&&stopping)await incoming.ConfigureAwait(false);
        }catch(OperationCanceledException){if(!stopping)problem=Label+" voice timed out.";}
        catch(WebSocketException){if(!stopping)problem=Label+" voice connection failed. Check network and project access.";}
        catch(Exception e){if(!stopping)problem=Label+" voice stream failed ("+e.GetType().Name+").";}
        finally{
            lock(commands){stopping=true;ready=false;}
            lifetime.Cancel();
            socket.Abort();
            foreach(var t in new[]{incoming,outgoing})if(t!=null)try{await t.ConfigureAwait(false);}catch{}
            socket.Dispose();wake.Dispose();lifetime.Dispose();
            if(problem!=null)failure(problem);
        }
    }
    void Signal(){if(wake.CurrentCount==0)wake.Release();}
    public void Send(JObject ev){
#if STUDIO_WEBRTC
        if(rtc!=null){rtc.Send(ev);return;}
#endif
        if((string)ev?["type"]=="session.close"){Dispose();return;}
        lock(commands){
            if(stopping||!ready||ev==null)return;
            var command=wire.Command(ev);
            if(command==null)return;
            if(commands.Count>=24){problem="Voice command queue full.";Dispose();return;}
            commands.Enqueue((JObject)command.DeepClone());Signal();
        }
    }
    // Raw 16 kHz PCM16 mono. Discard old input on a stalled connection.
    public void Audio(byte[] pcm){
#if STUDIO_WEBRTC
        if(rtc!=null){rtc.Audio(pcm);return;}
#endif
        if(!ready||stopping||pcm==null||pcm.Length==0||pcm.Length>16000||(pcm.Length&1)!=0)return;
        lock(commands){
            if(stopping)return;
            while(audio.Count>0&&(audio.Count>=24||buffered+pcm.Length>16000))buffered-=audio.Dequeue().Length;
            audio.Enqueue((byte[])pcm.Clone());buffered+=pcm.Length;Signal();
        }
    }
    public void Video(byte[] jpeg){
        if(!video||!ready||stopping||jpeg==null||jpeg.Length<4||jpeg.Length>550000||jpeg[0]!=255||jpeg[1]!=216)return;
        lock(commands){
            var now=clock.ElapsedMilliseconds;
            if(stopping||now<nextFrame)return;
            nextFrame=now+1000;
            image=(byte[])jpeg.Clone();Signal();
        }
    }
    public void Video(UnityEngine.RenderTexture texture){
#if STUDIO_WEBRTC
        rtc?.Video(texture);
#endif
    }
    async Task Write(JObject value){
        var bytes=Encoding.UTF8.GetBytes(value.ToString(Formatting.None));
        if(bytes.Length>MaxMessage)throw new InvalidDataException();
        await socket.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,lifetime.Token).ConfigureAwait(false);
    }
    async Task Transmit(){
        long last=clock.ElapsedMilliseconds;
        var silence=new byte[3200];
        while(!lifetime.IsCancellationRequested){
            JObject command=null;
            byte[] pcm=null,jpeg=null;
            lock(commands){
                if(stopping)break;
                if(ready){
                    if(commands.Count!=0)command=commands.Dequeue();
                    else if(audio.Count!=0){pcm=audio.Dequeue();buffered-=pcm.Length;}
                    else if(image!=null){jpeg=image;image=null;}
                    else if(clock.ElapsedMilliseconds-last>=100)pcm=silence;
                }
            }
            if(pcm!=null){command=wire.Audio(pcm);last=clock.ElapsedMilliseconds;}
            if(jpeg!=null)command=GeminiSocket.Frame(jpeg);
            if(command!=null)await Write(command).ConfigureAwait(false);
            else await wake.WaitAsync(100,lifetime.Token).ConfigureAwait(false);
        }
        if(ready&&!lifetime.IsCancellationRequested)
            await Write(wire.Command(new JObject{["type"]="session.close"})).ConfigureAwait(false);
    }
    async Task Read(){
        var chunk=new byte[16384];
        using var buffer=new MemoryStream();
        while(true){
            var item=await socket.ReceiveAsync(new ArraySegment<byte>(chunk),lifetime.Token).ConfigureAwait(false);
            if(item.MessageType==WebSocketMessageType.Close){
                if(!stopping)problem=Label+" ended the connection.";
                return;
            }
            // Google also sends UTF-8 JSON in binary WebSocket frames.
            if((item.MessageType!=WebSocketMessageType.Text&&wire is not GeminiSocket)||buffer.Length+item.Count>MaxMessage)
                throw new InvalidDataException();
            buffer.Write(chunk,0,item.Count);
            if(!item.EndOfMessage)continue;
            var data=JObject.Parse(new UTF8Encoding(false,true).GetString(buffer.GetBuffer(),0,(int)buffer.Length));
            buffer.SetLength(0);
            if(stopping&&((string)data["type"]=="session.closed"||(string)data["event_type"]=="interaction.completed"))return;
            if(stopping)continue;
            var mapped=wire.Event(data,Deliver);
            if(mapped==null)continue;
            string type=(string)mapped["type"];
            if(type=="error"){problem=Label+" "+(string)mapped["reason"];return;}
            if(type=="session.started"){
                if(ready)continue;
                lock(commands){
                    if(stopping)return;
                    lifetime.CancelAfter(Timeout.Infinite);
                    ready=true;Signal();
                }
            }
            if(!stopping)receive(mapped);
            if(type=="session.closed")return;
        }
    }
    void Deliver(byte[] data){if(!stopping&&ready)play(data);}
    internal static void Decode(JToken data,Action<byte[]> output){
        if(data?.Type!=JTokenType.String)return;
        var bytes=Convert.FromBase64String((string)data);
        if((bytes.Length&1)!=0)throw new InvalidDataException();
        if(bytes.Length!=0)output(bytes);
    }
    internal static JObject ProviderError(JObject data){
        string code=(string)data["error"]?["code"]??(string)data["error"]?["type"];
        var reason=code switch{
            "429" or "rate_limit_exceeded" or "quota_exceeded" or "too_many_requests" or "insufficient_quota"=>"quota or rate limit reached.",
            "401" or "403" or "invalid_api_key" or "authentication_error"=>"rejected the key or project.",
            _=>"rejected the voice session."
        };
        return new JObject{["type"]="error",["reason"]=reason};
    }
    public void Dispose(){
#if STUDIO_WEBRTC
        rtc?.Dispose();
#endif
        lock(commands){
            if(stopping)return;
            stopping=true;
            commands.Clear();audio.Clear();image=null;buffered=0;
            if(!running){socket?.Dispose();lifetime.Dispose();wake.Dispose();return;}
            if(ready){lifetime.CancelAfter(1800);Signal();}
            else lifetime.Cancel();
        }
    }
}
