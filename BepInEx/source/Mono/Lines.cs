using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using PixelCrushers.DialogueSystem;
using UnityEngine;


namespace StudioVoice;
// Observe the actual response objects, not localized labels or screen coordinates.
internal static class Lines {
    static Response[] responses;
    static ConversationView owner;
    static Subtitle last;
    static float since;
    static int revision,spokenRevision;
    static readonly Regex markup=new(@"<[^>]+>|\[[^\]]+\]");
    static string Clean(string text){
        var raw=(text??"").Trim();
        var line=markup.Replace(raw,"").Trim();
        if(line.Length==0&&raw.StartsWith("[")&&raw.EndsWith("]"))line=raw.Trim('[',']').Trim();
        return line.Substring(0,Math.Min(360,line.Length));
    }
    public static Func<bool> Guided;
    public static Action<string> Started;
    static bool requested,dispatch;
    static bool HasVoiceReply()=>responses!=null&&Array.Exists(responses,
        r=>r!=null&&r.enabled&&Clean(r.formattedText?.text).Length>0);
    public static void Request(Action action){
        bool previous=dispatch;dispatch=true;
        try{action();}finally{dispatch=previous;}
    }
    public static void Reset(){
        if(requested&&DialogueManager.IsConversationActive)DialogueManager.StopConversation();
        requested=false;dispatch=false;
    }
    // Drop references when a scene ends without advancing or cancelling its dialogue.
    public static void ClearScene(){
        owner=null;last=null;responses=null;spokenRevision=0;revision++;
        requested=dispatch=false;
        ReplyPanel.Restore();
    }
    static bool Start(string __0){
        bool skip=Guided?.Invoke()==true;
        if(!skip){requested=dispatch;Started?.Invoke(__0);}
        StudioLog.Note(skip?"native dialogue blocked":"native dialogue",Clean(__0));
        return !skip;
    }
    public static void Hook(Harmony harmony){
        harmony.Patch(AccessTools.Method(typeof(DialogueSystemController),"StartConversation",
            new[]{typeof(string),typeof(Transform),typeof(Transform),typeof(int)}),
            prefix:new HarmonyMethod(typeof(Lines),nameof(Start)));
        void Prefix(string target,string method)=>harmony.Patch(AccessTools.Method(typeof(ConversationView),target),
            prefix:new HarmonyMethod(typeof(Lines),method));
        Prefix("StartResponses",nameof(Options));
        Prefix("SelectResponse",nameof(Clear));
        Prefix("Close",nameof(Closed));
        Prefix("StartSubtitle",nameof(Line));
    }
    static void Clear(ConversationView __instance){
        if(owner!=__instance)return;
        responses=null;last=null;spokenRevision=0;revision++;
    }
    static void Closed(ConversationView __instance){
        if(owner!=__instance)return;
        Clear(__instance);owner=null;requested=false;
    }
    static void Line(ConversationView __instance,Subtitle __0){
        StudioLog.Note("subtitle",Clean(__0?.formattedText?.text));
        if(owner!=__instance)spokenRevision=0;
        owner=__instance;last=__0;responses=null;since=Time.unscaledTime;revision++;
        if(Clean(last?.formattedText?.text).Any(char.IsLetterOrDigit))
            spokenRevision=last?.speakerInfo?.IsNPC==true?revision:0;
    }
    static void Options(ConversationView __instance,Subtitle __0,Response[] __1){
        StudioLog.Note("replies",string.Join(" | ",(__1??Array.Empty<Response>()).Where(r=>r!=null&&r.enabled).Select(r=>Clean(r.formattedText?.text))));
        if(owner!=__instance||responses!=null)spokenRevision=0;
        owner=__instance;last=__0;responses=__1;since=Time.unscaledTime;revision++;
    }
    public static bool Active=>owner!=null&&DialogueManager.IsConversationActive;
    public static object State=>!Active?null:new {revision,replyTo=spokenRevision,text=Clean(last?.formattedText?.text),
        npc=last?.speakerInfo?.IsNPC??false,waiting=responses!=null};
    public static void Advance(bool connected){
        ReplyPanel.Update(owner,Active&&HasVoiceReply(),connected);
        if(requested&&!DialogueManager.IsConversationActive)requested=false;
        if(Guided?.Invoke()==true){
            if(DialogueManager.IsConversationActive){
                StudioLog.Note("native dialogue cancelled",Clean(last?.formattedText?.text));
                DialogueManager.StopConversation();
            }
            return;
        }
        if(!connected||!Active||responses!=null||!owner.isWaitingForContinue)return;
        var text=last?.formattedText?.text??"";
        if(Time.unscaledTime-since<Mathf.Clamp(.65f+text.Length*.052f,1.1f,7f))return;
        since=Time.unscaledTime;
        owner.OnConversationContinueAll();
    }
    public static void Actions(Dictionary<string,string> list,Dictionary<string,Func<string>> run){
        if(!Active||responses==null)return;
        var current=responses;var view=owner;int ordinal=0,stamp=revision;
        for(int i=0;i<current.Length;i++){
            var r=current[i];if(r==null||!r.enabled)continue;
            var id="reply"+revision+"_"+i;
            var label=Clean(r.formattedText?.text);
            if(label.Length==0)continue;
            list[id]="Reply "+(++ordinal)+" · "+label;
            run[id]=()=>{
                if(stamp!=revision||current!=responses||owner!=view||!Active||!r.enabled||Clean(r.formattedText?.text)!=label)return "Line changed. Do not repeat.";
                view.SelectResponse(new SelectedResponseEventArgs(r));return "Game accepted reply.";
            };
        }
    }
    public static bool Wheel(Transform root,Dictionary<string,string> list,Dictionary<string,Func<string>> run)=>
        NativeMenu.Wheel(root,list,run);
}
