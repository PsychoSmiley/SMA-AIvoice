using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace StudioVoice;

// One script instance per actor, on a dedicated thread. Only strings and plain
// JSON cross the boundary. All Unity state stays on the main thread.
internal sealed class ConversationWorker : IDisposable {
    readonly BlockingCollection<string> input=new(128);
    readonly ConcurrentQueue<JObject> output=new();
    readonly string folder;
    volatile bool stopped;
    public volatile string Problem;
    public ConversationWorker(string root){
        folder=root;
        Task.Factory.StartNew(Run,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
    }
    void Run(){
        try{
            using var rules=new ManagedScript(folder,text=>{
                if(output.Count>=128)throw new InvalidOperationException("Command queue full");
                output.Enqueue(JObject.Parse(text));
            });
            while(!stopped){
                if(input.TryTake(out var message,25))rules.Call(message);
                rules.Tick();
            }
        }catch(Exception e){Problem="Conversation engine failed ("+e.GetType().Name+").";}
        finally{input.Dispose();}
    }
    public void Post(object message){
        if(stopped||Problem!=null)return;
        try{
            if(!input.TryAdd(JsonConvert.SerializeObject(message)))Problem="Conversation queue full.";
        }catch(InvalidOperationException){Problem="Conversation closed.";}
    }
    public bool TryRead(out JObject message)=>output.TryDequeue(out message);
    public void Dispose()=>stopped=true;
}
