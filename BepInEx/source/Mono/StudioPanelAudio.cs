using System;
using System.IO;
using UnityEngine;

namespace StudioVoice;

internal sealed partial class StudioPanel {
    int voiceVolume=150,speakerTest,repeatRequest;
    string voiceOutput="auto";
    string SoundFile=>Path.Combine(Room.Home,"audio.txt");

    void RestoreAudio(){
        if(!File.Exists(SoundFile))return;
        try{
            var fields=File.ReadAllLines(SoundFile);
            if(fields.Length!=2||!int.TryParse(fields[0],out int gain))return;
            voiceVolume=Mathf.Clamp(gain,0,200);
            voiceOutput=fields[1] is "front" or "surround"?fields[1]:"auto";
            Submit(provider,false,false,1,false);
        }catch(IOException){notice="Unable to restore sound settings.";}
    }
    void SendAudio(bool save){
        if(!Online||Pending!=null)return;
        Submit(status.provider,status.enabled,status.video,status.limit,status.logging);
        if(!save)return;
        try{File.WriteAllLines(SoundFile,new[]{voiceVolume.ToString(),voiceOutput});}
        catch(Exception){notice="Sound changed for this session only.";}
    }
    void AudioTab(){
        bool ready=Online&&Pending==null;
        Text(24,118,280,"Voice volume",Color.white);
        Text(459,118,75,voiceVolume+"%",Accent);
        voiceVolume=5*Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(27,161,500,24),voiceVolume,0,200)/5);
        Text(24,194,510,"Speaker output",Color.white);
        if(Press(24,230,164,"Automatic",voiceOutput=="auto"))voiceOutput="auto";
        if(Press(197,230,164,"Direct",voiceOutput=="front"))voiceOutput="front";
        if(Press(370,230,164,"Spatial",voiceOutput=="surround"))voiceOutput="surround";
        Text(24,273,510,voiceOutput switch{
            "front"=>"Play the voice through the front speakers.",
            "surround"=>"Follow the character in stereo or 5.1, depending on your Windows audio device.",
            _=>"Use spatial audio for the model and front speakers for the photographer."
        },Soft,53);
        if(Press(24,335,510,"Apply sound",true,ready)){SendAudio(true);notice="Sound settings applied.";}
        if(Press(24,385,248,"Test speakers",false,ready)){
            speakerTest++;SendAudio(false);notice="Listen for two quiet tones on the default output.";
        }
        if(Press(281,385,253,"Repeat",false,ready&&status.connected)){
            repeatRequest++;SendAudio(false);notice="Replaying recent speech.";
        }
        Text(24,427,510,"Speaker echo control runs in the game.",Soft,42);
    }
}
