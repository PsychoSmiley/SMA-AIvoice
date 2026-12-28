using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace StudioVoice;

// https://aistudio.google.com/docs/live-api/live-interactions#wire-events
internal sealed class GeminiSocket : IVoiceWire {
    readonly Dictionary<string,string> streams=new();
    // Live 1 takes turns, but accepts text cues and calls its tool reliably.
    readonly bool turns;
    public GeminiSocket(bool turns=false){this.turns=turns;}
    public Uri Endpoint=>new("wss://generativelanguage.googleapis.com/v1beta/interactions/live");
    public JObject Start(JObject config){
        var settings=new JObject{
            ["event_type"]="interaction.create",["model"]=turns?"gemini-live-1":"gemini-live-duplex-1",["store"]=false,
            ["system_instruction"]=(string)config["instructions"]??"",
            ["generation_config"]=new JObject{
                ["thinking_level"]="medium",
                ["speech_config"]=new JArray(new JObject{["voice"]=(string)config["voice"]??"Fola",["language"]="en-US"}),
                ["audio_config"]=new JObject{["input_stream"]="audio/pcm;rate=16000"}
            }
        };
        if(config["tools"] is JArray tools&&tools.Count>0)settings["tools"]=tools.DeepClone();
        return settings;
    }
    public JObject Audio(byte[] pcm)=>new(){
        ["event_type"]="input.audio.append",["data"]=Convert.ToBase64String(pcm)
    };
    public static JObject Frame(byte[] jpeg)=>new(){
        ["event_type"]="input.video.append",["mime_type"]="image/jpeg",["data"]=Convert.ToBase64String(jpeg)
    };
    public JObject Command(JObject data)=>(string)data["type"] switch{
        "session.close"=>new JObject{["event_type"]="interaction.complete"},
        "function_result"=>new JObject{["event_type"]="function_result",["call_id"]=data["call_id"],
            ["name"]=data["name"],["result"]=data["result"],["is_error"]=(bool?)data["is_error"]??false},
        "session.input_text" when turns=>new JObject{["event_type"]="input",
            ["content"]=new JArray(new JObject{["type"]="text",["text"]=data["text"]})},
        _=>null // Duplex does not accept text injections mid-call.
    };
    public JObject Event(JObject data,Action<byte[]> play){
        var id=(string)data["transcript_id"];
        var type=(string)data["event_type"];
        switch(type){
            case "interaction.created":
            case "interaction.connected": return new JObject{["type"]="session.started"};
            case "output.audio.append":
                VoiceTransport.Decode(data["data"],play);return null;
            case "output.interrupted":return new JObject{["type"]="session.interrupted"};
            case "output.transcript.start":
                if(streams.Count>=128)streams.Clear();
                if(id!=null)streams[id]=(string)data["source"]??"model";
                return null;
            case "output.transcript.stop":
                if(id!=null)streams.Remove(id);
                return null;
            case "output.transcript.delta":
                if((string)data["transcription_type"]=="interim"||string.IsNullOrEmpty((string)data["text"]))return null;
                var source=id!=null&&streams.TryGetValue(id,out var owner)?owner:(string)data["source"];
                if(source!="user"&&source!="model")return null;
                return new JObject{["type"]=source=="user"?"session.input_transcript.delta":"session.output_transcript.delta",
                    ["delta"]=data["text"]};
            case "function_call":
                if(string.IsNullOrEmpty((string)data["call_id"])||(string)data["name"]!="stage")return null;
                return new JObject{["type"]="session.delegation.created",["delegation"]=new JObject{
                    ["id"]=data["call_id"],["name"]="stage",["arguments"]=data["arguments"]??new JObject()
                }};
            case "interaction.status_update":
                if((string)data["status"]=="failed")goto case "error";
                return data["usage"] is JObject?new JObject{["type"]="session.usage",["usage"]=data["usage"]}:null;
            case "interaction.requires_reconnection":
            case "interaction.completed":
            case "interaction.cancelled":
                return new JObject{["type"]="session.closed",["reason"]=type,["usage"]=data["usage"]};
            case "error": return VoiceTransport.ProviderError(data);
            default:return null;
        }
    }
}
