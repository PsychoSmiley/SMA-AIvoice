using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace StudioVoice;

internal sealed partial class StudioPanel {
    int sandboxPage,consentScore;
    string commandOwner,consentOwner,jobScope,jobType;
    int jobLevel;
    JRaw jobSource;
    JArray jobs=new();
    bool Ready=>room.Sandbox&&!room.Busy&&Command==null&&Current?.Present==true;
    bool InOffice=>Ready&&!room.Story.InJob;
    static readonly string[] routes={"studio","story","hospital","spa","photoshoot","director","manual"};
    static readonly string[] modeNames={"Sandbox","Story","Hospital","Spa","Photoshoot","Alex directs","You direct"};
    static readonly string[] offices={"Back alley","Basic","Bright","Spacious","Executive"};
    int startMode,startLevel=1,startOffice=Locations.Office;
    public void RefreshEntry(){
        startLevel=room.PreferredLevel(routes[startMode]);
        startOffice=Locations.Office;
        sandboxPage=0;
    }
    string sessionOp,entryGuest,entryActor;
    bool fromMenu;
    void SessionButton(string op){
        if(sessionOp!=null)return;
        // Opening F9 can bind a fresh Actor wrapper to the same campaign guest.
        fromMenu=room.AtMenu;entryGuest=guest;entryActor=room.Guest;
        sessionOp=op;notice=null;
    }
    public bool ChangeSession(){
        if(sessionOp==null)return false;
        var op=sessionOp;sessionOp=null;
        if(!Open||fromMenu!=room.AtMenu||entryActor!=room.Guest||!room.CanChangeSession){
            notice="The scene changed. Wait for loading to finish.";return false;
        }
        try{
            if(op=="exit"){
                if(room.Sandbox&&room.ReturnToMenu())return true;
            }else if(!room.Sandbox){
                if(entryGuest==null&&Current?.Present==true){
                    room.KeepModel(Current);
                    guest=entryGuest=room.Guest;
                }
                if(room.Enter(entryGuest,routes[startMode],startLevel,startOffice))return true;
            }
            notice="Couldn't change scenes. Try again when the game is ready.";
        }catch(Exception e){
            notice="Couldn't start this session. Check the saved model.";
            Debug.LogWarning("StudioVoice scene switch "+e.GetType().Name);
        }
        return false;
    }
    void StartOptions(){
        int previous=startMode;
        if(Press(24,213,51,"<"))startMode=(startMode+routes.Length-1)%routes.Length;
        if(Press(483,213,51,">"))startMode=(startMode+1)%routes.Length;
        string route=routes[startMode];
        Text(88,213,385,modeNames[startMode],Color.white);
        int count=JobCatalog.LevelCount(route);
        if(count>0){
            if(previous!=startMode)startLevel=room.PreferredLevel(route);
            startLevel=Mathf.Clamp(startLevel,1,count);
            if(Press(24,258,51,"<",false,count>1))startLevel=startLevel==1?count:startLevel-1;
            if(Press(483,258,51,">",false,count>1))startLevel=startLevel%count+1;
            Text(88,258,385,$"Level {startLevel} of {count}",Accent);
        }else{
            if(Press(24,258,51,"<"))startOffice=(startOffice+offices.Length-1)%offices.Length;
            if(Press(483,258,51,">"))startOffice=(startOffice+1)%offices.Length;
            Text(88,258,385,"Office  ·  "+offices[startOffice],Accent);
        }
        bool current=Current?.Present==true;
        if(current&&Press(24,305,510,"Save current model")){
            try{room.KeepModel(Current);guest=room.Guest;notice="Local model saved.";}
            catch(Exception){notice="Wait for the model to finish loading.";}
        }
        bool menu=room.AtMenu;
        var warning=menu?"Campaign saves pause in sandbox. Return to the main menu to resume regular play.":
            "This leaves the campaign without saving. Unsaved progress will be lost.";
        if(guest==null&&!current)warning="Open F9 during an interview to save your first model.";
        Text(24,344,510,warning,menu?Soft:Alert,67);
        string launch=menu?"Enter sandbox":guest==null?"Save model and leave campaign":"Leave campaign and enter sandbox";
        if(Press(24,424,510,launch,true,room.CanChangeSession&&(guest!=null||current)))SessionButton("enter");
    }
    string PlayerRole=>room.Story.Native?"Story":room.Guided?"Alex directs":room.Lead?"She leads":"You direct";
    void Request(string op){Command=op;commandOwner=Current?.Id;notice=null;}
    public bool AcceptCommand(Actor actor){
        if(commandOwner==actor?.Id&&room.Sandbox&&!room.Busy)return true;
        notice="The scene changed. Check the selection and try again.";return false;
    }
    public void CommandCompleted(string op){
        // Manage returns false both for rejected travel and for successful in-place edits.
        if(op=="keep"||op=="strict"||op.StartsWith("consent:",StringComparison.Ordinal))notice=room.Note;
        else notice="That change is unavailable. Wait for the room to finish loading.";
    }
    void SandboxTab(){
        bool active=room.Sandbox;
        if(!active)sandboxPage=0;
        if(Press(24,113,121,"Cast",sandboxPage==0)){sandboxPage=0;notice=null;}
        if(Press(154,113,121,"Roleplay",sandboxPage==1,active)){sandboxPage=1;notice=null;}
        if(Press(284,113,121,"Jobs",sandboxPage==2,active)){sandboxPage=2;notice=null;}
        if(Press(413,113,121,"Cheats",sandboxPage==3,active)){sandboxPage=3;notice=null;}
        if(sandboxPage==3)CheatsPage();
        else if(sandboxPage==1)Roleplay();
        else if(sandboxPage==2)JobsPage();
        else Cast(active);
    }
    void Cast(bool active){
        var ids=room.Guests.Keys.ToArray();
        int selected=Math.Max(0,Array.IndexOf(ids,guest));
        if(Press(24,166,51,"<",false,ids.Length>1))selected=(selected+ids.Length-1)%ids.Length;
        if(Press(483,166,51,">",false,ids.Length>1))selected=(selected+1)%ids.Length;
        guest=ids.Length>0?ids[selected]:null;
        Text(88,168,385,guest==null?Current?.Name??"No saved models":room.Guests[guest]+"   ·   "+(selected+1)+" / "+ids.Length+
            (guest==room.Favorite?"   ·   Favorite":""),Color.white);
        if(!active){
            StartOptions();
        }else{
            bool swap=!room.Busy&&!room.Story.InJob&&Command==null;
            if(Press(24,215,164,"Save favorite",false,InOffice))Request("keep");
            if(Press(197,215,164,"Next model",false,swap&&ids.Length>1))Request("next");
            if(Press(370,215,164,"Load selected",false,swap&&guest!=null&&guest!=room.Guest))Request("recall:"+guest);
            Text(24,264,510,$"Current   ·   {Current?.Name??"Waiting"}    /    {PlayerRole}",Accent);
            Text(24,300,510,Hint(),Color.white,68);
            Text(24,374,510,room.Outcome??"Campaign saves are paused until you return to the main menu.",Alert,37);
            if(Press(24,424,510,"Leave sandbox for main menu",false,room.CanChangeSession))SessionButton("exit");
        }
    }
    void Roleplay(){
        if(room.Story.InJob){
            Text(24,174,510,"Return to the office to change roles and direction settings.",Soft,50);
            if(Press(24,245,510,"Back to office",false,Ready&&room.Story.CanExit))Request("goOffice");
            return;
        }
        if(Press(24,161,249,room.Guided?"Play photographer":"Play model",false,InOffice))Request("room");
        if(room.Guided){
            if(Press(282,161,252,"Change view",false,InOffice))view.TogglePreview();
        }else if(Press(282,161,252,room.Lead?"Direct her":"Let her lead",false,InOffice))Request("initiative");
        if(Press(24,205,164,"Stand up",false,InOffice))Current.ResetPose();
        if(Press(197,205,164,"Mirror",false,InOffice&&Current.MirrorReady))Current.MirrorKey();
        if(Press(370,205,164,room.Story.Native?"Story active":"Start story",room.Story.Native,InOffice&&!room.Story.Native&&room.CanSwitch))Request("startStory");
        if(Press(24,255,249,room.Strict?"Strict direction  ·  On":"Strict direction  ·  Off",room.Strict,InOffice))Request("strict");
        Text(284,257,250,PlayerRole,Accent);
        int? current=scene?.Value<float?>("consent") is float score?Mathf.RoundToInt(score):(int?)null;
        if(scene!=null&&consentOwner!=Current?.Id){
            consentOwner=Current?.Id;
            consentScore=room.Consent>=0?room.Consent:current??100;
        }
        string mode=room.Consent<0?"Natural":"Set to "+room.Consent;
        Text(24,301,510,$"NPC consent     {mode}     ·     Current {current?.ToString()??"—"}",Color.white);
        consentScore=Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(27,352,235,20),consentScore,0,100));
        Text(273,342,58,consentScore.ToString(),Accent);
        if(Press(327,340,86,"Set",false,InOffice))Request("consent:"+consentScore);
        if(Press(421,340,113,"Natural",false,InOffice&&room.Consent>=0))Request("consent:-1");
        Text(24,385,510,"This setting adjusts the fictional character’s in-game score for this visit. A pass or stop always cancels a direction.",Soft,68);
    }
    void JobsPage(){
        var story=room.Story;
        string scope=Current?.Id+"/"+story.Location+"/"+story.Level;
        if(jobSource!=room.JobMenu){
            jobSource=room.JobMenu;
            jobs=jobSource==null?new JArray():JArray.Parse((string)jobSource.Value);
        }
        if(scope!=jobScope){jobScope=scope;jobType=story.Location;jobLevel=story.Level;}
        Text(24,157,510,Progress(),Color.white,39);
        if(jobs.Count>0){
            int index=jobs.TakeWhile(x=>(string)x["key"]!=jobType).Count();
            if(index==jobs.Count)index=0;
            if(Press(24,203,51,"<",false,Ready&&jobs.Count>1))index=(index+jobs.Count-1)%jobs.Count;
            if(Press(483,203,51,">",false,Ready&&jobs.Count>1))index=(index+1)%jobs.Count;
            var job=jobs[index];
            string selected=(string)job["key"];
            if(selected!=jobType)jobLevel=selected==story.Location?story.Level:(int)job["preferred"];
            jobType=selected;
            Text(88,204,385,(string)job["name"],Accent);
            var levels=(JArray)job["levels"];
            int n=levels.TakeWhile(x=>(int)x["number"]!=jobLevel).Count();
            if(n==levels.Count)n=0;
            if(Press(24,252,51,"<",false,Ready&&levels.Count>1))n=(n+levels.Count-1)%levels.Count;
            if(Press(483,252,51,">",false,Ready&&levels.Count>1))n=(n+1)%levels.Count;
            var level=levels[n];jobLevel=(int)level["number"];
            bool current=story.Location==jobType&&story.Level==jobLevel;
            Text(88,244,385,$"L{jobLevel}   ·   {level["title"]}",Color.white,48);
            Text(24,298,510,(bool)level["rehearsal"]?"Rehearsal  ·  No income":"Career assignment",Soft);
            string launch=current?"Current level":story.InJob?"Switch level":"Start level";
            if(Press(24,337,249,launch,false,Ready&&room.CanSwitch&&!current))Request("level:"+jobType+":"+jobLevel);
        }else Text(24,209,510,"No assignments available. Wait for the room to load or check story eligibility.",Soft,76);
        if(Press(282,337,252,"Back to office",false,Ready&&story.CanExit))Request("goOffice");
        string info=room.Busy?"Waiting for the studio…":!room.CanSwitch?"Finish the dialogue or wait for loading to finish.":
            story.InJob?"Switching ends this run. "+Hint():room.Outcome??"The studio remembers your level for each job.";
        Text(24,383,510,info,story.InJob||room.Outcome!=null?Alert:Soft,80);
    }
    string Progress(){
        var story=room.Story;
        if(!story.InJob)return "In office   ·   "+(Current?.Name??"Waiting for a model");
        string heading=story.Location+"   ·   Level "+story.Level;
        if(!(scene?["goals"] is JObject goals))return heading;
        if(goals.Value<bool>("rehearsal"))heading="Rehearsal   ·   "+heading;
        if(!(goals["spa"] is JObject spa))return heading+$"   ·   {goals["done"]}/{goals["required"]} objectives";
        var phase=scene.Value<string>("stage");
        var detail=phase?.StartsWith("enPhase",StringComparison.Ordinal)==true?"   ·   Phase "+phase.Substring(7)+"/3":"";
        int seconds=spa.Value<int?>("seconds")??0;
        return heading+$"   ·   Client {spa["client"]}/{spa["clients"]}"+detail+(seconds>0?"   ·   "+seconds+"s":"");
    }
}
