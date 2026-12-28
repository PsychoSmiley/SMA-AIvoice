using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace StudioVoice;

internal sealed class NativeSession : IDisposable {
    readonly StudioPanel.Status status=new();
    readonly VoiceMeter meter=new();
    readonly VoiceJournal trace=new();
    readonly NativeSound sound;
    readonly Dictionary<string,string> keys=new();
    readonly ConcurrentQueue<Action> callbacks=new();
    readonly Action<string> lens,strip;
    readonly Func<JObject,string> execute;
    VoiceTransport transport;
    ConversationWorker worker;
    CancellationTokenSource cancel;
    string actorId,identity,actorName;
    float nextPulse,connectingSince;
    int speakerTest,repeat;
    long queued;
    public float Lip=>status.connected?sound.Lip:0;
    public int Viseme=>sound.Viseme;
    public bool Connected=>status.connected;
    public bool Video=>status.connected&&status.video;
    public bool UseTexture=>Video&&!Gemini;
    public void RememberKey(string provider){
        if(keys.TryGetValue(provider,out var key))VoiceKeys.Save(provider,key);
    }
    bool Gemini=>status.provider=="gemini";
    // Duplex allows a few free calls a day. Continue on Live 1 when they run out.
    bool standIn;
    bool Turns=>Gemini&&(status.turns||standIn);
    string VoiceRole=>!Gemini?"gpt":Turns?"live":"duplex";
    int models;
    async Task Find(StudioPanel panel,string provider,string key){
        string[] ids=null;
        try{ids=await Models.Voices(provider=="gemini",key);}catch(Exception){}
        panel.VoicesFound(provider,ids,"Couldn't list the provider's models. Check the key and connection.");
    }

    public NativeSession(GameObject owner,Action<string> cue,Action<string> body,Func<JObject,string> action){
        strip=body;
        sound=new NativeSound(owner);lens=cue;execute=action;
    }
    public void Leave(){
        var old=transport;
        transport=null;
        if(worker!=null){
            worker.Dispose();worker=null;
            cancel?.Cancel();cancel?.Dispose();cancel=null;
            trace.Flush();trace.Write("Session","Ended");
        }
        old?.Dispose();
        if(status.connected||old!=null)sound.Stop();
        meter.End();
        status.connected=false;actorId=identity=actorName=null;
        status.brief=null;
    }
    const string StandIn="Duplex has no free calls left today. Using Gemini Live 1.";
    void Lost(string reason){
        if(!Gemini||!reason.Contains("quota")){
            Fail(Models.Custom(VoiceRole)?reason+" Model "+Models.Id(VoiceRole)+" may not exist. Pick the default in F9 > Voice > Model.":reason);return;
        }
        if(Turns){Fail("No free Gemini calls left on this key today. They return at midnight Pacific time.");return;}
        trace.Write("Voice",StandIn);
        standIn=true;Leave();status.error=StandIn;
    }
    void Fail(string reason){
        status.enabled=false;status.error=reason;
        trace.Write("Error",reason);Leave();
    }
    void Configure(StudioPanel.Change change){
        if(change==null||change.revision<=status.revision)return;
        status.revision=change.revision;
        string provider=change.provider;
        if(provider!="openai"&&provider!="gemini"){Fail("Unknown voice provider.");return;}
        if(!status.enabled||change.turns!=status.turns)standIn=false;
        bool reset=models!=Models.Revision||provider!=status.provider||change.turns!=status.turns||change.video!=status.video||!change.enabled||change.clear;
        if(change.clear)keys.Remove(provider);
        else if(!string.IsNullOrEmpty(change.key)){
            if(!VoiceKeys.Valid(change.key,provider)){Fail("Invalid project key.");return;}
            if(!keys.TryGetValue(provider,out var prior)||prior!=change.key)reset=true;
            keys[provider]=change.key;
        }
        models=Models.Revision;
        if(reset)Leave();
        status.provider=provider;status.configured=keys.ContainsKey(provider);
        status.free=meter.Free=change.free;meter.Select(provider=="gemini");
        status.limit=meter.Limit=change.limit>=0&&change.limit<=10000?change.limit:0;
        status.enabled=change.enabled&&status.configured;
        status.video=change.video;status.turns=change.turns;
        status.error=standIn?StandIn:null;
        trace.Enable(change.logging);
        sound.Settings(change.volume,change.output);
        if(change.speakerTest!=speakerTest){speakerTest=change.speakerTest;sound.Test();}
        if(change.repeatRequest!=repeat){repeat=change.repeatRequest;if(Connected)sound.Repeat();}
        if(change.enabled&&!status.configured)Fail("Paste a project key.");
        else if(status.enabled&&meter.Exhausted)Fail(meter.Reached);
    }
    string MemoryFile=>Path.Combine(Room.Home,"hand-memory.ndjson");
    JToken Recall(){
        if(identity==null||!File.Exists(MemoryFile))return null;
        JToken pose=null;
        foreach(var line in File.ReadLines(MemoryFile)){
            try{var item=JObject.Parse(line);if((string)item["key"]==identity)pose=item["pose"];}catch(JsonException){}
        }
        return pose;
    }
    void Remember(JToken pose){
        if(identity==null||pose==null)return;
        int? h=(int?)pose["raise"],p=(int?)pose["pull"],t=(int?)pose["twist"];
        if(!(h>=-2&&h<=3&&p>=-2&&p<=3&&t>=0&&t<=3))return;
        if(!JToken.DeepEquals(Recall(),pose))
            File.AppendAllText(MemoryFile,JsonConvert.SerializeObject(new{key=identity,pose})+Environment.NewLine);
    }
    void Start(JObject state,float now){
        string id=(string)state["localIdentity"];
        if(!string.IsNullOrEmpty(id)){
            using var sha=SHA256.Create();
            identity=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("studio-gesture-v1:"+id))).Replace("-","").ToLowerInvariant();
        }
        state.Remove("localIdentity");
        actorId=(string)state["id"];actorName=(bool?)state["guided"]==true?"Alex":"NPC";
        status.lastAction=null;connectingSince=now;
        cancel=new CancellationTokenSource();
        worker=new ConversationWorker(Room.Module);
        worker.Post(new{type="start",state,provider=status.provider,turns=Turns,video=status.video,practice=Recall()});
        trace.Write("Session",new{status.provider,model=Models.Id(VoiceRole),status.video});
    }
    void Connect(JObject config){
        if(transport!=null||worker==null)return;
        var current=worker;
        var lifetime=cancel.Token;
        void Queue(Action action){
            if(lifetime.IsCancellationRequested)return;
            if(Interlocked.Increment(ref queued)>256){
                Interlocked.Decrement(ref queued);current.Problem="Voice event queue full.";return;
            }
            callbacks.Enqueue(()=>{if(worker==current)action();});
        }
        var remote=new VoiceTransport(status.provider,keys[status.provider],config,status.video,Turns,
            ev=>Queue(()=>Event(ev)),err=>Queue(()=>Lost(err)),
            pcm=>Queue(()=>sound.Push(pcm)));
        transport=remote;
        meter.Begin(Gemini,status.video,Turns);
        _=remote.Run();
    }
    void Event(JObject ev){
        string name=(string)ev["type"];
        if(name=="session.started"){
            if(status.connected)return;
            status.connected=true;
            sound.Start(transport.Audio);
            trace.Write("Voice","Connected");
        }
        if(name=="session.usage"||name=="session.closed"){
            if(Gemini)meter.Account(ev["usage"]);
            if(name=="session.closed")Fail("Voice session ended. Press Resume voice to reconnect.");
            return;
        }
        if(name=="session.input_transcript.delta")trace.Speech("You",(string)ev["delta"]);
        if(name=="session.output_transcript.delta")trace.Speech(actorName,(string)ev["delta"]);
        if(name=="session.interrupted")sound.ClearPlayback();
        worker?.Post(new{type="event",@event=ev});
    }
    async Task Respond(ConversationWorker current,JObject message){
        var seq=(int)message["seq"];
        try{
            var result=await meter.Direct((JObject)message["body"],keys[Gemini?"gemini":"openai"],Gemini,cancel.Token);
            if(worker==current)current.Post(new{type="result",seq,result});
        }catch(Exception e){
            if(worker!=current)return;
            trace.Write("Director",e.GetType().Name);
            current.Post(new{type="result",seq,error="Action check unavailable."});
        }
    }
    void Message(JObject m){
        switch((string)m["type"]){
            case "connect":Connect((JObject)m["config"]);break;
            case "send":transport?.Send((JObject)m["event"]);break;
            case "trace":trace.Write((string)m["kind"],m["value"]);break;
            case "strip":strip((string)m["text"]);trace.Write("Body sense",m["text"]);break;
            case "practice":Remember(m["pose"]);break;
            case "brief":status.brief=(string)m["brief"];lens((string)m["lens"]);break;
            case "director":_ = Respond(worker,m);break;
            case "action":
                if(!status.enabled||!status.connected||actorId!=(string)m["id"])break;
                var active=worker;
                string result=execute(m);
                if(worker!=active)return;
                status.lastAction=(string)m["label"];
                trace.Write("Action",new{status.lastAction,result});
                active.Post(new{type="result",seq=(int)m["seq"],result});
                break;
        }
    }
    public void Frame(byte[] frame){
        if(!Video)return;
        transport?.Video(frame);worker?.Post(new{type="frame"});
    }
    public void Frame(RenderTexture frame){
        if(!UseTexture||!frame)return;
        transport?.Video(frame);worker?.Post(new{type="frame"});
    }
    public void Tick(StudioPanel panel,Actor actor,object scene,float now){
        try{
            var change=panel.Pending;
            bool fresh=change!=null&&change.revision>status.revision;
            Configure(change);
            if(fresh&&change.search!=null&&keys.TryGetValue(status.provider,out var lookup))_=Find(panel,change.search,lookup);
            if(worker!=null&&(!status.enabled||actor?.Id!=actorId))Leave();
            if(status.enabled&&meter.Exhausted)Fail(meter.Reached);
            if(status.enabled&&scene!=null&&actor!=null){
                var data=JObject.FromObject(scene);
                int age=(int?)data["age"]??0;
                if(age<18||age>=110||actor.Id!=(string)data["id"]){Leave();return;}
                if(worker==null){
                    if(!panel.Open&&!actor.Guided&&(bool?)data["lead"]==true&&(bool?)data["story"]!=true&&data["line"]?.Type!=JTokenType.Object&&
                       data["proximity"] is JObject proximity&&(bool?)proximity["controls"]!=true)return;
                    Start(data,now);
                }else{
                    data.Remove("localIdentity");
                    worker.Post(new{type="state",state=data});
                }
            }
            for(int i=0;i<32&&callbacks.TryDequeue(out var callback);i++){
                Interlocked.Decrement(ref queued);callback();
            }
            sound.Tick(actor?.Spatial);
            trace.Game();
            if(worker==null)return;
            if(worker.Problem!=null){Fail(worker.Problem);return;}
            if(!Connected&&now-connectingSince>30){Fail("Voice connection timed out.");return;}
            if(now>=nextPulse){
                nextPulse=now+.2f;
                worker.Post(new{type="pulse",playing=Lip>.04f});
            }
            for(int i=0;i<32&&worker!=null&&worker.TryRead(out var message);i++)Message(message);
        }catch(InvalidOperationException e) when(e.Message.StartsWith(VoiceMeter.Limited,StringComparison.Ordinal)){Fail(e.Message);}
        catch(Exception e){Fail("Voice stopped ("+e.GetType().Name+"). Check microphone, provider and connection.");}
        finally{
            status.spent=meter.Spent;status.logging=trace.Enabled;status.traceError=trace.Failed;
            if(panel.TraceOpen)status.recent=trace.Recent;
            panel.Accept(status);
        }
    }
    public void Dispose(){
        Leave();keys.Clear();meter.Dispose();sound.Dispose();trace.Enable(false);
    }
}
