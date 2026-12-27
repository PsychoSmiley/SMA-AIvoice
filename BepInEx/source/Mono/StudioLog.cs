using System.Collections.Generic;
using UnityEngine;
namespace StudioVoice;

// Drain on the next local heartbeat. Never send these events to the model.
internal static class StudioLog {
    static readonly Queue<object> events=new();
    public static bool Enabled;
    public static void Note(string kind,string message){
        if(!Enabled)return;
        if(events.Count>=48)events.Dequeue();
        events.Enqueue(new{kind,message,frame=Time.frameCount});
    }
    public static object[] Drain(){
        if(events.Count==0)return null;
        var batch=events.ToArray();events.Clear();return batch;
    }
    public static void Errors(string message,string stack,LogType type){
        if(!Enabled||string.IsNullOrEmpty(message)||
            type!=LogType.Exception&&type!=LogType.Error&&!message.StartsWith("StudioVoice "))return;
        Note(type.ToString(),message.Substring(0,System.Math.Min(480,message.Length)));
    }
}
