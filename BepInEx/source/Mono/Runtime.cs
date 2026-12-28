using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace StudioVoice;

public sealed class Runtime:MonoBehaviour {
    NativeSession voice;
    Room room;
    StudioPanel panel;
    Actor actor;
    bool priorBackground,connected;
    bool hasSnapshot;
    float lip,nextScan,nextState,stabilize,videoRetry;
    readonly Lens lens=new();
    readonly StudioMirror mirror=new();
    readonly RoomLight grade=new();
    readonly ModelView view=new();
    void Awake(){
        priorBackground=Application.runInBackground;
        Application.logMessageReceived+=StudioLog.Errors;
        panel=gameObject.AddComponent<StudioPanel>();
        panel.Lens=lens;
        try{room=new Room();}
        catch(Exception e){panel.Problem="Unable to prepare room ("+e.GetType().Name+"). Check the game version and saved models.";return;}
        panel.Attach(room,view);
        try{voice=new NativeSession(gameObject,lens.Cue,lens.Strip,Execute);}
        catch(Exception e){panel.Problem="Cannot initialize voice ("+e.GetType().Name+").";return;}
        panel.RememberKey=voice.RememberKey;
        Debug.Log("StudioVoice in-process runtime ready");
    }
    void Leave(){
        ReplyPanel.Restore();lens.Strip(null);
        voice?.Leave();
        var leaving=actor;
        actor=panel.Current=null;hasSnapshot=false;panel.ClearScene();
        connected=false;
        lip=nextState=videoRetry=0;
        mirror.Clear();view.Clear();grade.Clear();lens.Clear();
        leaving?.Leave();
    }
    void Bind(float now){
        if(actor!=null||now<nextScan)return;
        nextScan=now+.65f;
        actor=panel.Current=Actor.Find(room);
        if(actor==null)return;
        room.Arrived();
        stabilize=now+1.5f;
        if(room.Sandbox)grade.Start(Actor.SourceCamera());
    }
    string Execute(JObject m){
        if(!panel.Live||actor==null||actor.Id!=(string)m["id"]||!actor.Present||
           (long?)m["expires"]<=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())return "Command expired. No action.";
        nextState=0;
        string action=(string)m["action"];
        if(!actor.Matches(action,(string)m["spaTurn"],(int?)m["amountRevision"]??0))return "Scene changed. No action.";
        if(Story.Travel(action))return Travel(action,Time.unscaledTime)?"Travel started.":"Destination unavailable.";
        try{return actor.Execute(action,(bool?)m["shoes"]==true,(int?)m["raise"]??0,(int?)m["pull"]??0,(int?)m["twist"]??0,(int?)m["amount"]??0);}
        catch(Exception e){Debug.LogWarning("StudioVoice input "+e.GetType().Name);return "Game rejected input";}
    }
    bool Travel(string destination,float now){
        if(!room.Manage(destination))return false;
        Leave();nextScan=now+1;return true;
    }
    public void ReturnedToMenu(){
        panel.Command=null;panel.Close();
        Lines.ClearScene();
        try{Leave();}finally{room?.ReturnedToMenu();}
        if(room!=null)panel.RefreshEntry();
        nextScan=0;
    }
    void Update(){
        view.Restore();
        if(room==null)return;
        var now=Time.unscaledTime;
        try{
            bool background=priorBackground||panel.Live||room.Sandbox;
            if(Application.runInBackground!=background)Application.runInBackground=background;
            if(room.Exiting){
                if(actor!=null){Lines.ClearScene();Leave();}
                voice?.Tick(panel,null,null,now);
                return;
            }
            room.Tick(now);
            if(actor!=null&&(!actor.Present||actor.Identity!=room.Guest||(!room.Sandbox&&!panel.Live&&!panel.Open)))Leave();
            if(room.Sandbox||panel.Live)actor?.Update();
            if(room.Sandbox||panel.Live||panel.Open)Bind(now);
            if(panel.ChangeSession()){
                panel.Command=null;panel.Close();
                Lines.ClearScene();Leave();nextScan=now+1;
                return;
            }
            if(panel.Command!=null){
                var op=panel.Command;panel.Command=null;
                if(panel.AcceptCommand(actor)){
                    if(Travel(op,now)){panel.Close();return;}
                    panel.CommandCompleted(op);
                }
                nextState=0;
            }
            object scene=null;
            if(!panel.Open)Lines.Advance(connected&&actor!=null);
            else ReplyPanel.Restore();
            if(actor!=null&&now>=stabilize&&(room.Sandbox||panel.Live||panel.Inspect)){
                if(room.Story.AutoStart){
                    // Don't open a paid session with the temporary office cast.
                    if(!room.CanTravel){room.Preparing();voice?.Tick(panel,null,null,now);return;}
                    if(Travel(room.LaunchAction,now))return;
                    room.LaunchFailed();
                    StudioLog.Note("Travel","Start destination unavailable. Staying in office.");
                }
                if(!panel.Open)view.Control(actor,this);
                if(now>=nextState){
                    var state=actor.State();
                    if(panel.Inspect)panel.InspectState(state);
                    hasSnapshot=room.Sandbox||panel.Live;
                    if(panel.Live)scene=state;
                    nextState=now+.25f;
                }
            }
            voice?.Tick(panel,actor,scene,now);
            if(connected&&voice?.Connected!=true){actor?.Stop();lens.Clear();}
            connected=voice?.Connected==true;
            lip=voice?.Lip??0;
            if(room.Sandbox||panel.Live)actor?.Speak(lip,voice?.Viseme??0);
        }catch(Exception e){Debug.LogWarning("StudioVoice update "+e);Leave();nextScan=now+3;}
    }
    void LateUpdate(){
        if(actor==null||room.Exiting||(!room.Sandbox&&!panel.Live&&!panel.Preview))return;
        try{
            if(room.Sandbox||panel.Live)actor.Late();
            if(hasSnapshot&&room.Sandbox){
                view.Draw(actor,lip);
                if(!room.Story.InJob&&Locations.HasMirror)mirror.Start(Actor.SourceCamera(),actor);
                actor.MirrorReady=mirror.Ready;
                mirror.Draw(view.CameraForPlayer);
            }
            bool transmit=voice?.Video==true&&panel.Live&&panel.Video;
            if((transmit||panel.Preview)&&Time.unscaledTime>=videoRetry){
                bool texture=transmit&&voice.UseTexture;
                byte[] frame=lens.Tick(actor,mirror,transmit&&!texture,panel.SlowCamera&&!panel.Preview);
                if(texture&&lens.Fresh)voice.Frame(lens.Preview);
                if(frame!=null)voice?.Frame(frame);
            }else if(!transmit&&!panel.Preview&&lens.Preview)lens.Clear();
        }catch(Exception e){Debug.LogWarning("StudioVoice render "+e);lens.Clear();view.Clear();videoRetry=Time.unscaledTime+2;}
    }
    void OnDestroy(){
        Application.logMessageReceived-=StudioLog.Errors;Application.runInBackground=priorBackground;
        room?.RestoreSelections();
        Leave();voice?.Dispose();
    }
}
