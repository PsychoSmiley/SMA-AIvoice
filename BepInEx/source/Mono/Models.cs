using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace StudioVoice;

// Providers rename and retire models faster than this mod updates. Every model can be
// replaced in F9 or in BepInEx/config/StudioVoice/models.txt.
internal static class Models {
    sealed class Entry {public string Id,Family,Use;}
    static readonly Dictionary<string,Entry> known=new(){
        ["duplex"]=new(){Id="gemini-live-duplex-1",Family="gemini-live-duplex-",Use="Gemini voice that talks and listens at once"},
        ["live"]=new(){Id="gemini-live-1",Family="gemini-live-",Use="Gemini voice that takes turns"},
        ["gpt"]=new(){Id="gpt-live-1.2",Family="gpt-live-",Use="OpenAI voice"},
        ["gemini-actions"]=new(){Id="gemini-3.5-flash-lite",Family="gemini-*-flash-lite",Use="picks her action with a Google key"},
        ["gpt-actions"]=new(){Id="gpt-6.3-astra",Use="picks her action with an OpenAI key"},
        ["gpt-quick"]=new(){Id="gpt-6-luna",Use="handles short orders with an OpenAI key"}
    };
    static readonly Dictionary<string,string> chosen=new();
    static readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(12)};
    static string Path=>System.IO.Path.Combine(Room.Home,"models.txt");
    public static int Revision {get;private set;}
    public static string Default(string role)=>known[role].Id;
    public static string Id(string role)=>chosen.TryGetValue(role,out var id)?id:known[role].Id;
    public static bool Custom(string role)=>chosen.ContainsKey(role);
    // The conversation rules name the built-in helpers. Resolve them to the current choice.
    public static string Resolve(string id)=>known.FirstOrDefault(k=>k.Value.Id==id).Key is string role?Id(role):id;
    static bool Valid(string id)=>id!=null&&Regex.IsMatch(id,@"^[A-Za-z0-9][A-Za-z0-9._:-]{2,90}$");
    public static void Load(){
        chosen.Clear();
        try{
            if(!File.Exists(Path)){Save();return;}
            foreach(var line in File.ReadAllLines(Path)){
                var pair=line.Split(new[]{'='},2);
                var role=pair[0].Trim();
                if(pair.Length==2&&known.ContainsKey(role)&&Valid(pair[1].Trim())&&pair[1].Trim()!=known[role].Id)chosen[role]=pair[1].Trim();
            }
        }catch(IOException){}
    }
    static void Save(){
        // Unchanged models stay commented out, so a mod update can still move them.
        Directory.CreateDirectory(Room.Home);
        File.WriteAllLines(Path,new[]{"# Remove the # and change the name to use another model. Restart the game after editing."}
            .Concat(known.SelectMany(k=>new[]{"","# "+k.Value.Use,(Custom(k.Key)?"":"# ")+k.Key+" = "+Id(k.Key)})));
    }
    public static bool Set(string role,string id){
        id=id?.Trim();
        if(string.IsNullOrEmpty(id))id=known[role].Id;
        if(!Valid(id))return false;
        if(id==Id(role))return true;
        if(id==known[role].Id)chosen.Remove(role);else chosen[role]=id;
        Revision++;
        try{Save();}catch(IOException){}
        return true;
    }
    public static string Label(string role){
        var id=Id(role);
        foreach(var (prefix,name) in new[]{("gemini-live-duplex-","Gemini Duplex "),("gemini-live-","Gemini Live "),("gpt-live-","GPT-Live ")})
            if(id.StartsWith(prefix,StringComparison.Ordinal)){id=name+id.Substring(prefix.Length);break;}
        return id.Length>19?id.Substring(0,18)+"…":id;
    }
    static string Pick(IEnumerable<string> ids,string family){
        var pattern=family.Contains("*")?"^"+Regex.Escape(family).Replace("\\*",@"(\d+(?:\.\d+)*)")+"$":"^"+Regex.Escape(family)+@"(\d+(?:\.\d+)*)(?:-preview.*)?$";
        return ids.Select(id=>(id,match:Regex.Match(id,pattern))).Where(x=>x.match.Success)
            .OrderByDescending(x=>Version.Parse(x.match.Groups[1].Value.Contains(".")?x.match.Groups[1].Value:x.match.Groups[1].Value+".0"))
            .ThenBy(x=>x.id.Length).Select(x=>x.id).FirstOrDefault();
    }
    // Listing models is free on both providers.
    static async Task<string[]> Ids(bool google,string key){
        using var request=new HttpRequestMessage(HttpMethod.Get,google?"https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000":"https://api.openai.com/v1/models");
        if(google)request.Headers.Add("x-goog-api-key",key);else request.Headers.Add("Authorization","Bearer "+key);
        using var response=await http.SendAsync(request);
        if(!response.IsSuccessStatusCode)throw new HttpRequestException("HTTP "+(int)response.StatusCode);
        var data=JObject.Parse(await response.Content.ReadAsStringAsync());
        return (google?data["models"]:data["data"])?.Select(m=>((string)(google?m["name"]:m["id"]))?.Replace("models/","")).Where(x=>x!=null).ToArray()??Array.Empty<string>();
    }
    public static async Task<string> Newest(string role,string key)=>Pick(await Ids(role!="gpt",key),known[role].Family);
    public static string RoleOf(string id)=>id.StartsWith("gpt",StringComparison.Ordinal)?"gpt":id.StartsWith(known["duplex"].Family,StringComparison.Ordinal)?"duplex":"live";
    static Version Number(string id)=>Version.TryParse(Regex.Match(id,@"\d+(?:\.\d+)*").Value is var v&&v.Contains(".")?v:v+".0",out var n)?n:new Version(0,0);
    // Voice models this key can use, newest first. Older Live names use another protocol.
    public static async Task<string[]> Voices(bool google,string key)=>(await Ids(google,key)).Where(id=>Regex.IsMatch(id,google?
        @"^gemini-live-(?:duplex-)?\d+(?:\.\d+)*(?:-preview.*)?$":@"^gpt-live-\d+(?:\.\d+)*(?:-[a-z].*)?$")).ToArray();
    public static string[] Menu(bool google,string[] found)=>(google?new[]{"duplex","live"}:new[]{"gpt"})
        .SelectMany(r=>new[]{Default(r),Id(r)}).Concat(found??Array.Empty<string>()).Distinct()
        .OrderBy(RoleOf,StringComparer.Ordinal).ThenByDescending(Number).ThenBy(id=>id.Length).ToArray();
}

internal sealed partial class StudioPanel {
    bool choosing;
    string voicesFor,modelSearch;
    string[] voices;
    float menuScroll;
    string Role=>provider=="openai"?"gpt":liveOne?"live":"duplex";
    void ModelRow(){
        Text(24,354,60,"Model",Color.white);
        if(Press(82,352,452,Models.Id(Role)+(Models.Custom(Role)?"":"   ·   default")+"   ▼",choosing)){
            choosing=true;menuScroll=0;notice=null;
            if(status.configured&&status.provider==provider&&voicesFor!=provider&&Pending==null){
                modelSearch=provider;
                Submit(status.provider,status.enabled,status.video,status.limit,status.logging);
            }
        }
        Text(24,393,510,"Mic, scene data and game video go to the provider. Charges may apply.",Soft);
    }
    // Opens upward over the tab. The controls below it are disabled while it is open.
    void ModelMenu(){
        var ids=Models.Menu(provider=="gemini",voicesFor==provider?voices:null);
        const int rows=6;
        int shown=Math.Min(rows,ids.Length);
        float top=352-shown*36-30;
        var area=new Rect(82,top,452,352-top);
        var e=Event.current;
        if(e.type==EventType.MouseDown&&!area.Contains(e.mousePosition)||e.type==EventType.KeyDown&&e.keyCode==KeyCode.Escape){choosing=false;e.Use();return;}
        if(e.type==EventType.ScrollWheel){menuScroll=Mathf.Clamp(menuScroll+Mathf.Sign(e.delta.y),0,Math.Max(0,ids.Length-rows));e.Use();}
        Fill(new Rect(area.x-2,area.y-2,area.width+4,area.height+4),Accent);Fill(area,Ink);
        Text(94,top+3,430,modelSearch!=null?"Looking for models...":voicesFor==provider?"Models your key can use":"Paste a key to see newer models",Soft);
        for(int i=0;i<shown;i++){
            var id=ids[i+(int)menuScroll];
            var role=Models.RoleOf(id);
            if(Press(86,top+30+i*36,444,id+(id==Models.Default(role)?"   ·   default":""),role==Role&&id==Models.Id(role)))Choose(role,id);
        }
    }
    void Choose(string role,string id){
        choosing=false;
        if(role!="gpt")liveOne=role=="live";
        Models.Set(role,id);
        try{SavePreferences(status.limit);}catch(IOException){}
        // A running call moves to the new model.
        Submit(provider,status.enabled&&status.provider==provider,status.video,status.limit,status.logging);
        notice=null;
    }
    public void VoicesFound(string owner,string[] ids,string error){
        modelSearch=null;
        if(ids!=null){voices=ids;voicesFor=owner;}
        else notice=error;
    }
}
