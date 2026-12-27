using System;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace StudioVoice;

internal sealed partial class StudioPanel {
    public bool TraceOpen=>Open&&tab==4;
    public bool Inspect=>Open&&(tab==2||tab==3);
    JObject scene;
    Vector2 actionsScroll,traceScroll;
    string actionsText,existingTrace;
    int actionCount;
    bool followTrace=true;
    static readonly Regex ReplyPrefix=new(@"^Reply \d+ · ");
    static readonly Regex WordBreak=new(@"([a-z])([A-Z])");
    public void ClearScene(){
        scene=null;actionsText=null;actionsScroll=Vector2.zero;actionCount=0;
        jobScope=consentOwner=null;
    }
    // Called at the same cadence as the broker snapshot. Never run game commands from this list.
    public void InspectState(object data){
        scene=JObject.FromObject(data);
        if(tab!=3)return;
        var choices=(JObject)scene["choices"];
        var ids=scene["actions"].Values<string>().ToArray();
        var labels=ids.Select(id=>{
            string name=(string)choices[id];
            if(string.IsNullOrEmpty(name))name=WordBreak.Replace(id,"$1 $2");
            return id.StartsWith("reply",StringComparison.Ordinal)?ReplyPrefix.Replace(name,""):name;
        }).ToArray();
        // Keep dialogue and game wheel responses in their original order.
        if(!ids.Any(id=>id.StartsWith("reply",StringComparison.Ordinal)||id.StartsWith("menu",StringComparison.Ordinal)))
            Array.Sort(labels,StringComparer.Ordinal);
        actionCount=labels.Length;
        actionsText=string.Join("\n\n",labels.Select(text=>"•  "+text));
    }
    string Hint(){
        if(scene==null)return Current==null?"Waiting for a model.":"Reading current choices…";
        var line=scene["line"] as JObject;
        bool Has(string id)=>scene["choices"]?[id]!=null;
        if(line!=null){
            if(line.Value<bool>("waiting")){
                if(room.Story.Location=="hospital"&&room.Story.Level==1&&
                    scene.Value<string>("stage")=="seleccionandoExamen"&&
                    scene["choices"].Values<string>().Any(x=>Regex.IsMatch(x,"check.?up|general exam|routine (?:exam|check)",RegexOptions.IgnoreCase)))
                    return "You play the trainee doctor. Try “Just a routine check-up today.”";
                return "Answer in your own words. Close F9 first to use the game’s reply buttons.";
            }
            return "Close F9 to let the current dialogue continue.";
        }
        if(room.Story.InJob){
            if(Has("spaTable"))return "Say “use the massage table” to move into position.";
            if(Has("spaChange"))return "Say “change my clothes” when your character is ready.";
            if(Has("spaNext"))return "Wait or say “next phase”."+(Has("spaTip")?" “Leave a tip” spends 7.50 in the game.":"");
            if(Has("symptoms"))return "Try “What brings you here today?”";
            if(Has("diagnose"))return "Say “give my diagnosis” to open the next choices.";
            if(Has("endShoot"))return "Ask for an available pose or say “finish the photo session”.";
            return "Ask “What’s next?” for objectives, or say “Back to the office” to leave.";
        }
        var alex=scene["alex"] as JObject;
        if(alex?.Value<string>("phase")=="blocked")return alex.Value<string>("outcome")??"Motion blocked.";
        if(!string.IsNullOrEmpty(alex?.Value<string>("action")))
            return $"Alex  ·  {alex["phase"]}  ·  {alex.Value<float>("distance"):0.0} m away. Say “stop” to interrupt.";
        if(room.Story.Native)return room.Sandbox?"Try “Talk about modeling” or “List maps”.":"Ask about modeling or greet the model.";
        if(!string.IsNullOrEmpty(status.brief))return status.brief;
        if(room.Lead)return "She leads. Respond naturally, ask to switch maps or say “start story mode”.";
        if(room.Guided)return "You play the model. WASD moves, mouse looks, Q/E turn. Open Roleplay for a pose preview.";
        return "You direct. Try “Come closer and look left” or “What else can we try?”";
    }
    void Feed(Rect area,string content,ref Vector2 offset,bool trace=false){
        Fill(area,new Color(.054f,.075f,.103f));
        float width=area.width-38;
        var row=new GUIContent(content);
        float height=Mathf.Max(area.height,label.CalcHeight(row,width)+18);
        if(trace&&content!=existingTrace){
            if(followTrace)offset.y=height-area.height;
            existingTrace=content;
        }
        offset=GUI.BeginScrollView(area,offset,new Rect(0,0,width+16,height),false,true);
        label.normal.textColor=Soft;
        GUI.Label(new Rect(9,8,width,height-16),row,label);
        GUI.EndScrollView();
        if(trace)followTrace=offset.y+area.height>=height-20;
    }
    void ActionsTab(){
        Text(24,113,510,$"Available now  ·  {actionCount}     {Current?.Name}",Accent);
        Text(24,148,510,Hint(),Color.white,63);
        Feed(new Rect(24,220,510,238),string.IsNullOrEmpty(actionsText)?"No available actions in this scene.":actionsText,ref actionsScroll);
    }
    void DiagnosticsTab(){
        var helper=Online?"Ready":"Offline";
        Text(24,110,510,$"{helper}   ·   {status.provider}   ·   Video {(Live&&Video?"on":"off")}   ·   {view.Mode}",Soft);
        var action=string.IsNullOrEmpty(status.lastAction)?"None":status.lastAction;
        Text(24,142,510,"Last action  ·  "+action,Color.white,41);
        if(Press(24,195,249,Logging?"Stop local trace":"Start local trace",Logging,Online&&Pending==null))LogToggle();
        if(Press(282,195,252,ReplyPanel.VoiceOnly?"Show game replies":"Hide replies while live",ReplyPanel.VoiceOnly))
            ReplyPanel.VoiceOnly=!ReplyPanel.VoiceOnly;
        Text(24,237,510,status.traceError?"Trace write failed. Check access to the local configuration folder.":
            "Save local transcripts and game events. F9 adds a marker while tracing. Read Traces/Latest.txt for the full session.",status.traceError?Alert:Soft,48);
        var journal=string.IsNullOrEmpty(status.recent)?(Logging?"Waiting for the first event…":"Local tracing is off."):status.recent;
        Feed(new Rect(24,295,510,164),journal,ref traceScroll,true);
    }
}
