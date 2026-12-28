using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Jint;
using Jint.Native;

namespace StudioVoice;

// Run only registered modules. No CLR import, directory loader or network API.
internal sealed class ManagedScript : IDisposable {
    static readonly string[] Modules={
        "native-session","conversation","controls","director","stage","room-actions",
        "alex","initiative","reaction","story","shoot","turns","wardrobe","senses"
    };
    readonly Engine engine=new();
    readonly JsValue dispatch,pump;
    readonly Stopwatch clock=Stopwatch.StartNew();
    double next=double.PositiveInfinity;
    bool closed;

    public ManagedScript(string folder,Action<string> outbound){
        try{
            engine.SetValue("outbound",outbound);
            engine.SetValue("__now",new Func<double>(()=>clock.Elapsed.TotalMilliseconds));
            engine.SetValue("__schedule",new Action<double>(at=>next=Math.Min(next,at)));
            engine.SetValue("__id",new Func<string>(()=>Guid.NewGuid().ToString("D")));
            engine.SetValue("__size",new Func<string,int>(Encoding.UTF8.GetByteCount));
            engine.SetValue("__prompt",new Func<string,string>(name=>name switch{
                "./live.txt" or "./director.txt" or "./story.txt" or "./model-lead.txt" =>
                    File.ReadAllText(Path.Combine(folder,name.Substring(2)),Encoding.UTF8),
                _ => throw new InvalidOperationException("Unknown prompt")
            }));
            engine.Execute(Host);
            engine.Modules.Add("node:fs","export const readFileSync=url=>__prompt(url.href)");
            engine.Modules.Add("node:crypto","export const randomUUID=__id");
            foreach(string name in Modules){
                var path=name+".mjs";
                engine.Modules.Add("./"+path,File.ReadAllText(Path.Combine(folder,path),Encoding.UTF8));
            }
            dispatch=engine.Modules.Import("./native-session.mjs").Get("dispatch");
            pump=engine.GetValue("__pump");
        }catch{Dispose();throw;}
    }
    public void Call(string json){
        if(closed)return;
        engine.Invoke(dispatch,json);
        engine.Advanced.ProcessTasks();
    }
    public void Tick(){
        if(closed||clock.Elapsed.TotalMilliseconds<next)return;
        next=double.PositiveInfinity;
        engine.Invoke(pump);
        engine.Advanced.ProcessTasks();
    }
    public void Dispose(){
        if(closed)return;
        closed=true;
        engine.Dispose();
    }

    // Timers and promise continuations run on the script owner's thread.
    const string Host=@"
        const performance={now:__now},Buffer={byteLength:__size};
        const console={log(){},warn(){},error(){}};
        class URL{constructor(relative){this.href=relative}}
        const timers=new Map();
        let serial=0;
        function setTimeout(fn,delay=0,...args){
            const id=++serial,at=__now()+Math.max(0,+delay||0);
            timers.set(id,{fn,at,args});
            __schedule(at);
            return id;
        }
        function clearTimeout(id){timers.delete(id)}
        function __pump(){
            const now=__now();
            for(const [id,t] of Array.from(timers)){
                if(t.at>now){__schedule(t.at);continue}
                if(timers.delete(id))t.fn(...t.args)
            }
        }
    ";
}
