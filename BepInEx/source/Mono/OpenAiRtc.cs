#if STUDIO_WEBRTC
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Unity.WebRTC;

namespace StudioVoice;

// The peer and media objects live on the Unity thread. Only microphone frames
// may arrive on another thread. Exchange SDP with OpenAI directly over HTTPS.
internal sealed class OpenAiRtc : IDisposable {
    readonly Action<JObject> receive;
    readonly Action<string> failure;
    readonly Action<byte[]> play;
    readonly Queue<byte[]> microphone=new();
    readonly OpenAiSocket protocol=new();
    readonly CancellationTokenSource cancel=new();
    readonly TaskCompletionSource<bool> finished=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly JObject config;
    readonly float[] samples=new float[480];
    string key;
    float[] input;
    VoiceRtcPump pump;
    RTCPeerConnection peer;
    RTCDataChannel channel;
    AudioStreamTrack local,remote;
    VideoStreamTrack video;
    RenderTexture camera;
    float nextPlayback,disconnectSince,lastFrame;
    volatile bool ready,closed;
    public OpenAiRtc(string key,JObject config,Action<JObject> receive,Action<string> failure,Action<byte[]> play){
        this.key=key;
        this.config=(JObject)config.DeepClone();this.config["model"]=Models.Id("gpt");
        this.receive=receive;
        this.failure=failure;
        this.play=play;
    }
    public Task Run(){
        if(pump||closed)throw new InvalidOperationException("Voice connection already used.");
        var host=new GameObject("Studio Voice / WebRTC"){hideFlags=HideFlags.HideAndDontSave};
        UnityEngine.Object.DontDestroyOnLoad(host);
        pump=host.AddComponent<VoiceRtcPump>();
        pump.StartCoroutine(Loop());
        return finished.Task;
    }
    IEnumerator Loop(){
        var run=Negotiate();
        while(!closed){
            object step;
            try{
                if(!run.MoveNext())break;
                step=run.Current;
            }catch(Exception){Fail("WebRTC unavailable. Check the Unity WebRTC plugin and H.264 support.");break;}
            yield return step;
        }
    }
    IEnumerator Negotiate(){
        WebRTCBootstrap.Initialize();
        var codecs=RTCRtpSender.GetCapabilities(TrackKind.Video).codecs
            .Where(c=>string.Equals(c.mimeType,"video/H264",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(codecs.Length==0){Fail("H.264 unavailable. Select microphone only or use Gemini for video.");yield break;}
        peer=new RTCPeerConnection();
        peer.OnTrack=e=>{if(!closed&&e.Track is AudioStreamTrack incoming)remote=incoming;};
        channel=peer.CreateDataChannel("oai-events");
        channel.OnMessage=Event;
        channel.OnClose=()=>Fail("The GPT-Live control channel closed.");
        channel.OnError=e=>Fail("The GPT-Live control channel failed.");
        local=new AudioStreamTrack();
        peer.AddTrack(local);
        camera=new RenderTexture(640,360,0,WebRTC.GetSupportedGraphicsFormat(SystemInfo.graphicsDeviceType)){
            hideFlags=HideFlags.HideAndDontSave
        };
        camera.Create();
        Graphics.Blit(Texture2D.blackTexture,camera);
        video=new VideoStreamTrack(camera);
        var xc=peer.AddTransceiver(video);
        xc.Direction=RTCRtpTransceiverDirection.SendOnly;
        if(xc.SetCodecPreferences(codecs)!=RTCErrorType.None){
            Fail("Could not select H.264. Use microphone only or Gemini video.");yield break;
        }
        pump.StartCoroutine(WebRTC.Update());
        var offer=peer.CreateOffer();
        yield return offer;
        if(offer.IsError){Fail("Could not create a WebRTC offer.");yield break;}
        var sd=offer.Desc;
        var set=peer.SetLocalDescription(ref sd);
        yield return set;
        if(set.IsError){Fail("Could not start the local WebRTC peer.");yield break;}
        var until=Time.realtimeSinceStartup+4;
        while(peer.GatheringState!=RTCIceGatheringState.Complete&&Time.realtimeSinceStartup<until)yield return null;
        sd=peer.LocalDescription;
        if(!sd.sdp.Contains("H264")||!sd.sdp.Contains("a=candidate:")){
            Fail("WebRTC requires H.264 and an active network interface.");yield break;
        }
        var pending=Offer(sd.sdp);
        while(!pending.IsCompleted)yield return null;
        if(pending.IsCanceled||pending.IsFaulted){
            _=pending.Exception;
            Fail("GPT-Live signaling failed. Check project access and network.");yield break;
        }
        var answer=pending.Result;
        if(answer.StartsWith("HTTP ",StringComparison.Ordinal)){Fail("GPT-Live signaling failed ("+answer+").");yield break;}
        if(!answer.StartsWith("v=0",StringComparison.Ordinal)||!answer.Contains("m=video ")||answer.Contains("m=video 0 ")){
            Fail("GPT-Live rejected the camera connection.");yield break;
        }
        sd=new RTCSessionDescription{type=RTCSdpType.Answer,sdp=answer};
        set=peer.SetRemoteDescription(ref sd);
        yield return set;
        if(set.IsError){Fail("Invalid GPT-Live WebRTC answer.");yield break;}
        var sender=xc.Sender;
        var parameters=sender.GetParameters();
        if(parameters.encodings?.Length>0){
            foreach(var layer in parameters.encodings){layer.maxFramerate=10;layer.maxBitrate=1600000;}
            sender.SetParameters(parameters);
        }
        disconnectSince=Time.realtimeSinceStartup;
        while(!closed){
            float now=Time.realtimeSinceStartup;
            var state=peer.ConnectionState;
            if(state!=RTCPeerConnectionState.Disconnected)disconnectSince=now;
            if(state==RTCPeerConnectionState.Failed||state==RTCPeerConnectionState.Closed||now-disconnectSince>5){
                Fail("The GPT-Live WebRTC peer disconnected.");yield break;
            }
            if(ready){
                if(now-lastFrame>16){Fail("The camera stopped updating. Voice stopped.");yield break;}
                PumpAudio(now);
            }
            yield return null;
        }
    }
    async Task<string> Offer(string sdp){
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(16)};
        http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",key);
        key=null;
        using var body=new StringContent(JsonConvert.SerializeObject(new{session=config,transport=new{type="webrtc",sdp}}),
            Encoding.UTF8,"application/json");
        using var result=await http.PostAsync("https://api.openai.com/v1/live/sessions",body,cancel.Token).ConfigureAwait(false);
        if(!result.IsSuccessStatusCode)return "HTTP "+(int)result.StatusCode;
        var data=JObject.Parse(await result.Content.ReadAsStringAsync().ConfigureAwait(false));
        return (string)data["transport"]?["sdp"]??"";
    }
    void Event(byte[] bytes){
        if(closed)return;
        try{
            if(bytes.Length>1024*1024){Fail("Oversized WebRTC event.");return;}
            var ev=protocol.Event(JObject.Parse(Encoding.UTF8.GetString(bytes)),_=>{});
            if(ev==null)return;
            string type=(string)ev["type"];
            if(type=="error"){Fail("OpenAI "+(string)ev["reason"]);return;}
            if(type=="session.started"){
                if(ready)return;
                ready=true;
                nextPlayback=lastFrame=Time.realtimeSinceStartup;
            }
            receive(ev);
        }catch(Exception){Fail("Invalid WebRTC event.");}
    }
    public void Send(JObject ev){
        if(closed||!ready||ev==null)return;
        var command=protocol.Command(ev);
        if(command==null)return;
        if(channel?.ReadyState!=RTCDataChannelState.Open||channel.BufferedAmount>262144){
            Fail("GPT-Live control channel unavailable.");return;
        }
        channel.Send(command.ToString(Formatting.None));
    }
    public void Video(RenderTexture frame){
        if(!closed&&ready&&camera&&frame&&frame.IsCreated()){
            Graphics.Blit(frame,camera);
            lastFrame=Time.realtimeSinceStartup;
        }
    }
    public void Audio(byte[] pcm){
        if(closed||!ready||pcm==null||pcm.Length==0||pcm.Length>16000||(pcm.Length&1)!=0)return;
        lock(microphone){
            if(closed)return;
            if(microphone.Count>=10)microphone.Dequeue();
            microphone.Enqueue((byte[])pcm.Clone());
        }
    }
    void PumpAudio(float now){
        for(int i=0;i<10;i++){
            byte[] pcm;
            lock(microphone){if(microphone.Count==0)break;pcm=microphone.Dequeue();}
            if(input?.Length!=pcm.Length/2)input=new float[pcm.Length/2];
            for(int j=0;j<input.Length;j++)input[j]=(short)(pcm[2*j]|pcm[2*j+1]<<8)/32768f;
            local.SetData(input,1,16000);
        }
        if(remote==null){nextPlayback=now;return;}
        if(nextPlayback<now-.08f)nextPlayback=now-.08f;
        while(nextPlayback<=now){
            WebRTCBootstrap.ReadAudio(remote,samples);
            var pcm=new byte[samples.Length*2];
            for(int j=0;j<samples.Length;j++){
                var sample=(short)Mathf.Clamp(samples[j]*32768,-32768,32767);
                pcm[2*j]=(byte)sample;pcm[2*j+1]=(byte)(sample>>8);
            }
            play(pcm);
            nextPlayback+=.02f;
        }
    }
    void Fail(string reason){
        if(closed)return;
        failure(reason);
        Dispose();
    }
    public void Dispose(){
        if(closed)return;
        closed=true;ready=false;key=null;
        cancel.Cancel();cancel.Dispose();
        lock(microphone)microphone.Clear();
        if(pump)pump.StopAllCoroutines();
        try{
            if(channel?.ReadyState==RTCDataChannelState.Open)channel.Send("{\"type\":\"session.close\"}");
        }catch{}
        channel?.Dispose();peer?.Dispose();local?.Dispose();video?.Dispose();
        // Unity may still have queued an end-of-frame blit into this texture.
        if(camera)UnityEngine.Object.Destroy(camera);
        if(pump)UnityEngine.Object.Destroy(pump.gameObject);
        finished.TrySetResult(true);
    }
}
internal sealed class VoiceRtcPump : MonoBehaviour {}
#endif
