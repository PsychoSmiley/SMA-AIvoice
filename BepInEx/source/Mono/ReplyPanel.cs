using HarmonyLib;
using PixelCrushers.DialogueSystem;
using UnityEngine;

namespace StudioVoice;

// Default to the game's clickable panel. Voice-only display is opt-in.
// A lost connection or an unmapped menu always returns control to the game.
internal static class ReplyPanel {
    static readonly System.Reflection.FieldInfo Ui=AccessTools.Field(typeof(ConversationView),"ui");
    static CanvasGroup hidden;
    static float alpha;
    static bool interactable,raycasts,created;
    public static bool VoiceOnly {get;set;}
    public static void Restore(){
        if(!hidden)return;
        hidden.alpha=alpha;hidden.interactable=interactable;hidden.blocksRaycasts=raycasts;
        if(created)Object.Destroy(hidden);
        hidden=null;
    }
    public static void Update(ConversationView owner,bool waiting,bool connected){
        if(!VoiceOnly||!connected||!waiting||owner==null){Restore();return;}
        var ui=Ui?.GetValue(owner) as UnityUIDialogueUI;
        var menu=ui?ui.dialogue?.responseMenu:null;
        var holder=menu?.buttonTemplateHolder;
        var target=holder?holder:menu?.panel;
        if(!target){Restore();return;}
        if(!hidden||hidden.gameObject!=target.gameObject){
            Restore();
            hidden=target.GetComponent<CanvasGroup>();
            created=!hidden;
            if(created)hidden=target.gameObject.AddComponent<CanvasGroup>();
            alpha=hidden.alpha;interactable=hidden.interactable;raycasts=hidden.blocksRaycasts;
            StudioLog.Note("Dialogue","Voice owns reply list");
        }
        hidden.alpha=0;hidden.interactable=false;hidden.blocksRaycasts=false;
    }
}
