using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace StudioVoice;

internal sealed class VoiceJournal {
    readonly Queue<string> rows=new();
    readonly Dictionary<string,StringBuilder> turns=new();
    static readonly Regex privateData=new(@"(?:sk-|AIza|AQ\.|ghp_|github_pat_)[A-Za-z0-9._-]+|Bearer\s+\S+",RegexOptions.IgnoreCase);
    readonly string folder=Path.Combine(Room.Home,"Traces");
    string log;
    public bool Enabled{get;private set;}
    public bool Failed{get;private set;}
    public string Recent=>Enabled?string.Join("\n",rows):"";
    public void Enable(bool on){
        if(on==Enabled)return;
        if(!on){Flush();Enabled=false;return;}
        try{
            Directory.CreateDirectory(folder);
            log=Path.Combine(folder,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".txt");
            File.WriteAllText(Path.Combine(folder,"Latest.txt"),"");
            rows.Clear();Failed=false;Enabled=true;Write("Trace","Recording local dialogue and game events");
        }catch{Failed=true;Enabled=false;}
    }
    public void Write(string kind,object data){
        if(!Enabled)return;
        try{
            string msg=data is string line?line:JsonConvert.SerializeObject(data);
            msg=privateData.Replace(msg,"[redacted]").Replace('\r',' ').Replace('\n',' ');
            string row=DateTime.Now.ToString("HH:mm:ss.fff")+"  "+kind+"  "+msg.Substring(0,Math.Min(1600,msg.Length));
            rows.Enqueue(row);while(rows.Count>32)rows.Dequeue();
            File.AppendAllText(log,row+Environment.NewLine);
            File.AppendAllText(Path.Combine(folder,"Latest.txt"),row+Environment.NewLine);
        }catch{Enabled=false;Failed=true;}
    }
    public void Speech(string who,string delta){
        if(!Enabled||string.IsNullOrEmpty(delta))return;
        if(!turns.TryGetValue(who,out var text))turns[who]=text=new StringBuilder();
        text.Append(delta);
        if(text.Length>=700||".?!\n".IndexOf(delta[delta.Length-1])>=0)Flush(who);
    }
    public void Flush(string speaker=null){
        foreach(var entry in turns){
            if(entry.Value.Length==0||speaker!=null&&entry.Key!=speaker)continue;
            Write(entry.Key,entry.Value.ToString());entry.Value.Clear();
        }
    }
    public void Game(){
        var debug=StudioLog.Drain();
        if(!Enabled||debug==null)return;
        foreach(var msg in debug){
            var ev=JObject.FromObject(msg);
            if((string)ev["kind"]=="Marker")Flush();
            Write("Unity "+(string)ev["kind"],(string)ev["message"]??"");
        }
    }
}
