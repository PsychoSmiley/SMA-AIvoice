using System;
using Newtonsoft.Json.Linq;

namespace StudioVoice;

// https://developers.openai.com/api/docs/guides/voice-websockets?voice-api=live
internal sealed class OpenAiSocket : IVoiceWire {
    public Uri Endpoint=>new("wss://api.openai.com/v1/live/sessions");
    public JObject Start(JObject config){
        var session=(JObject)config.DeepClone();
        session["model"]=Models.Id("gpt");
        session["store"]=false;
        session["delegation"]=new JObject{["type"]="client"};
        var audio=session["audio"] as JObject??new JObject();
        audio["format"]=new JObject{["type"]="audio/pcm",["rate"]=24000};
        session["audio"]=audio;
        return new JObject{["type"]="session.start",["session"]=session};
    }

    // Audio format is shared between directions. Retain the last sample and
    // interpolation phase across packets from the 16 kHz microphone.
    int previous,phase;
    bool started;
    byte[] Resample(byte[] input){
        var output=new byte[(3*(input.Length/2)+1-phase)&~1];
        int pos=0;
        for(int i=0;i<input.Length;i+=2){
            int next=(short)(input[i]|input[i+1]<<8);
            if(!started){previous=next;started=true;}
            while(phase<3){
                int sample=previous+(next-previous)*phase/3;
                output[pos++]=(byte)sample;
                output[pos++]=(byte)(sample>>8);
                phase+=2;
            }
            phase-=3;previous=next;
        }
        return output;
    }
    public JObject Audio(byte[] pcm)=>new(){
        ["type"]="session.input_audio.append",["audio"]=Convert.ToBase64String(Resample(pcm))
    };
    public JObject Command(JObject data)=>(string)data["type"] switch{
        "session.close" or "session.commentary.append" or "session.thinking.append" or
        "session.instructions.append"=>data,
        _=>null
    };
    public JObject Event(JObject data,Action<byte[]> play){
        switch((string)data["type"]){
            case "session.output_audio.delta":
                VoiceTransport.Decode(data["delta"],play);return null;
            case "session.started":return new JObject{["type"]="session.started"};
            case "session.delegation.created":
            case "session.input_transcript.delta":
            case "session.output_transcript.delta":
            case "session.closed":return data;
            case "error":return VoiceTransport.ProviderError(data);
            default:return null;
        }
    }
}
