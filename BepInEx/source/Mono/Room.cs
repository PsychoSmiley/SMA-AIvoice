using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using BepInEx;
using Assets._ReusableScripts;
using Assets._ReusableScripts.Globales;
using HarmonyLib;
using Assets.TValle.Pro.Entrevista.Runtime.Modelaje.DialogueSystem;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Assets.Productos.Juegos.Reception.Scripts.Entrevistas;
using Assets._ReusableScripts.Memorias.Archivos;
using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Ai.Interpretadores;
using Assets._ReusableScripts.CuchiCuchi.Ropa;
using U=UnityEngine.Object;
using Assets.TValle.Pro.Entrevista.Runtime.General.UI;
using Assets.TValle.Pro.Entrevista.Runtime.General.UI.Modelos;
using Assets.TValle.Pro.Entrevista.Runtime.General.Memoria;
using Assets.TValle.Pro.Entrevista.Runtime.Actividades;
using Assets.TValle.Pro.Entrevista.Runtime.Actividades.Loaders;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;

namespace StudioVoice;
internal sealed partial class Room {
    public static string Home=>Path.Combine(Paths.ConfigPath,"StudioVoice");
    public static string Module {get;set;}
    static string Folder=>Path.Combine(Home,"Guests");
    static string StartPath=>Path.Combine(Folder,"start.json");
    public bool Sandbox {get;private set;}
    public bool Exiting {get;private set;}
    static Room activeSandbox;
    public float[] HeldMood;
    Harmony sandboxHooks;
    readonly Dictionary<string,string> originalStrings=new();
    int? originalInterviewMode;
    public string Favorite {get;private set;}
    void FavoriteGuest(string id){
        if(id==null||!Guests.ContainsKey(id))throw new InvalidOperationException();
        File.WriteAllText(StartPath,JsonConvert.SerializeObject(new{guest=id}));
        Favorite=id;
    }
    const string Marker="StudioVoice-Local";
    static byte[] record;
    public readonly Dictionary<string,string> Guests=new();
    public string Guest {get;private set;}
    public string Note {get;private set;}="Waiting for the main menu";
    float readyAt,scan;
    bool started,entered,priorGuided;
    // The interview loader clears unhired guests on exit. Preserve only actual
    // career answers for this visit, never create a new agreement on a map change.
    readonly Dictionary<string,Dictionary<string,string>> career=new();
    static readonly string[] careerKeys={"TalkedAboutModeling","ModelingPics","ModelingPoses","ModelingUndress","ModelingEro"};
    void RememberCareer(){
        if(Hired)return;
        var node=GlobalSingletonV2<MemoriaJson>.instance.LeerDeep("root/NPC/"+Guest+"/Memorias",false);
        if(node==null)return;
        var answers=new Dictionary<string,string>();
        foreach(var key in careerKeys)if(node.FindData(key) is string value)answers[key]=value;
        career[Guest]=answers;
    }
    void RestoreCareer(){
        if(!career.TryGetValue(Guest,out var answers))return;
        if(!Hired&&answers.Count>0){
            var node=GlobalSingletonV2<MemoriaJson>.instance.LeerDeep("root/NPC/"+Guest+"/Memorias",true);
            foreach(var pair in answers)node.AddData(pair.Key,pair.Value,true);
        }
        career.Remove(Guest);
    }
    public bool Entered=>entered;
    static ActividadesManager Activities=>Singleton<ActividadesManager>.instance;
    bool Hired=>MemoriaDeSMAModelosFemeninas.IsNPCHired(GlobalSingletonV2<MemoriaJson>.instance,Guest);
    public bool Guided=Environment.GetEnvironmentVariable("STUDIO_ROLE")=="director";
    bool initiative=Environment.GetEnvironmentVariable("STUDIO_ROLE")!="manual";
    public Story Story {get;private set;}=new();
    JobLevels levels=new();
    public JRaw JobMenu=>levels.Menu;
    public string Outcome=>outcome;
    public bool Busy=>!entered||Exiting||Story.Busy||Story.AutoStart||Story.Starting;
    public bool CanSwitch=>switchEnabled&&!Exiting&&!Busy&&!Loading&&
        (!Story.InJob||Story.CanExit&&!OutfitTransfer.Loading(Activities.current));
    string outcome;
    void DialogueStarted(string path){
        if(!Story.InJob||path==null)return;
        var reason=path switch{
            "SP/MaxRage/Start"=>"anger",
            "SP/MaxFear/Start"=>"fear",
            "SP/MaxPain/Start"=>"pain",
            _=>null
        };
        if(reason==null)return;
        outcome="Hospital visit ended · "+Guests[Guest]+" reached maximum "+reason+".";
        StudioLog.Note("Job outcome",outcome);
    }
    public string LaunchAction=>levels.Launch(Story.AutoAction);
    float refreshJobs,prepareUntil;
    bool switchEnabled;
    bool CanSwitchLevel=>entered&&!Story.AutoStart&&!Story.Starting&&!Story.Busy&&
        (Story.InJob?Story.CanExit&&!OutfitTransfer.Loading(Activities.current):CanTravel);
    public void LaunchFailed(){
        Story.AutoStart=false;levels.Cancel();prepareUntil=0;
        Note="Level unavailable. Choose a job from the office.";
    }
    readonly OutfitTransfer outfits=new();
    public bool CanTravel=>Sandbox&&Story.CanGo&&outfits.Ready(Activities.current,Guest);
    public void Preparing(){
        if(prepareUntil==0)prepareUntil=Time.unscaledTime+20;
        if(Time.unscaledTime>prepareUntil){
            LaunchFailed();
            Note="The outfit did not finish loading. Check clothing mods or choose another model.";
            return;
        }
        Note="Preparing "+Guests[Guest]+" · waiting for clothing to finish loading";
    }
    public bool Lead=>!Story.InJob&&!Story.Native&&!Guided&&initiative;
    public bool Strict=true;
    public int Consent=-1;
    public bool Manage(string op){
        if(!Sandbox||Exiting||!entered||Story.Busy||string.IsNullOrEmpty(op))return false;
        if(op.StartsWith("level:",StringComparison.Ordinal)){
            if(!CanSwitch||!CanSwitchLevel)return false;
            if(!Story.InJob)levels.Refresh(Guest,!Story.Native);
            var target=levels.Resolve(op);
            if(target==null||target.Location==Story.Location&&target.Level+1==Story.Level)return false;
            if(Story.InJob){
                if(!Story.Back())return false;
                switchEnabled=false;
                levels.Queue(target);
                Note="Switching to "+target.Location+" level "+(target.Level+1);
                return true;
            }
            if(!CanTravel)return false;
            levels.Queue(target);
            op=target.Action;
        }
        if(op=="goOffice")return !OutfitTransfer.Loading(Activities.current)&&Story.Back();
        if(Story.InJob)return false;
        if(op.StartsWith("visitOffice",StringComparison.Ordinal)){
            if(!CanTravel||!Locations.Choose(op))return false;
            RememberCareer();Launch(Hired);return true;
        }
        if(op=="startStory"){
            if(!Story.CanGo||Story.Native)return false;
            Guided=false;Story.Native=true;Arrived();return true;
        }
        if(Story.Travel(op)){
            if(!CanTravel||!outfits.Commit(Activities.current,Guest)||!Story.Go(Guest,op)){
                levels.Cancel();return false;
            }
            levels.Starting(op);outcome=null;switchEnabled=false;prepareUntil=0;
            priorGuided=Guided;Guided=false;Note="Loading "+Story.Location;return true;
        }
        if(op=="keep"){
            FavoriteGuest(Guest);
            Note=Guests[Guest]+" saved for the next shoot";return false;
        }
        if(op=="room"){Story.Native=false;Guided=!Guided;Note=Guided?"Alex directs the shoot":"You're the photographer";return true;}
        if(op=="initiative"&&!Guided){initiative=!Lead;Story.Native=false;Arrived();return true;}
        if(op=="strict"){Strict=!Strict;return false;}
        if(op.StartsWith("consent:")&&int.TryParse(op.Substring(8),out int value)&&value>=-1&&value<=100){
            Consent=value;return false;
        }
        var keys=Guests.Keys.ToList();
        string id=op=="next"?keys[(keys.IndexOf(Guest)+1)%keys.Count]:op.StartsWith("recall:")?op.Substring(7):null;
        if(id==null||!Guests.ContainsKey(id)||id==Guest||Singleton<ActividadesManager>.instance.isloadingActividad)return false;
        if(OutfitTransfer.Loading(Activities.current))return false;
        var selected=Portrait(id);
        RememberCareer();
        if(PixelCrushers.DialogueSystem.DialogueManager.IsConversationActive)PixelCrushers.DialogueSystem.DialogueManager.StopConversation();
        Guest=id;record=selected;outcome=null;Consent=-1;Launch(Hired);return true;
    }
    void Launch(bool meeting=false){
        Note="Loading "+Guests[Guest]+" · office "+Locations.Office;
        if(!(Activities.current is EntrevistaComenzarATrabajar))Activities.FlagForceNoReciclarScenas();
        int level=MemoriaDeSMAGamePlay.GetCurrentOfficeLvl();
        if(meeting){
            PlayerPrefs.SetString("SelectedModelToMeet",Guest);
            Activities.StartActividad("MeetingInOffice",GetLoaderDeNivelDeOficina.Meeting(level),null,null,true);
            return;
        }
        PlayerPrefs.SetString("SelectedModelToInterview",Marker);
        PlayerPrefs.SetInt("SelectedModelToInterviewMode",1);
        Activities.StartActividad("Entrevista&Calificacion",GetLoaderDeNivelDeOficina.Interviewing(level),null,null,true);
    }
    public void Arrived(){
        if(!Sandbox){Note="Interview connected";return;}
        if(!Story.InJob){
            RestoreCareer();JobCatalog.Checkpoint(Guest,true);
            levels.Refresh(Guest,!Story.Native);
            refreshJobs=Time.unscaledTime+2;
        }
        var role=Story.Native?"Story":Guided?"Alex directs":Lead?"She leads · you play the man":"You direct";
        Note=Guests[Guest]+" · "+(Story.InJob?Story.Location:"Office "+Locations.Office+" · "+role);
    }
    public Room(){
        Directory.CreateDirectory(Folder);
        // Consume an existing request from 1.4 only once. F9 never writes one.
        var oldRequest=Path.Combine(Home,"sandbox.next");
        bool requested=Environment.GetEnvironmentVariable("AGENCY_SANDBOX")=="1"||File.Exists(oldRequest);
        if(File.Exists(oldRequest))File.Delete(oldRequest);
        foreach(string path in Directory.GetFiles(Folder,"*.json")){
            if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"D",out var id))continue;
            try{
                var data=JObject.Parse(File.ReadAllText(path));
                int age=(int?)data["age"]??0;
                if(age>=18&&age<110&&(string)data["id"]==id.ToString()&&data["nodes"] is JArray nodes&&nodes.Count>=3)
                    Guests[id.ToString()]=(string)data["name"]??"Guest";
            }catch(Exception e){StudioLog.Note("Guest","Skipped invalid profile "+id+" · "+e.Message);}
        }
        Lines.Hook(new Harmony("local.studio.voice.dialogue"));
        try{
            var pick=File.Exists(StartPath)?(string)JObject.Parse(File.ReadAllText(StartPath))["guest"]:null;
            if(pick!=null&&Guests.ContainsKey(pick))Favorite=pick;
        }catch(Exception){StudioLog.Note("Guest","Ignoring unreadable startup selection.");}
        if(!requested||Guests.Count==0){
            Guided=false;Story.Native=true;Story.AutoStart=false;
            Note=requested?"No saved models. Use F9 during an interview.":"Start an interview or a meeting";
            return;
        }
        string idToStart=Favorite??Guests.Keys.First();
        try{StartSandbox(new Entry(idToStart,Environment.GetEnvironmentVariable("STUDIO_ROLE")??"studio",0,Locations.Office));}
        catch(Exception){
            Guest=null;Guided=false;Story.Native=true;Story.AutoStart=false;
            Note="Invalid model. Save it again in an interview.";return;
        }
    }
    void StartSandbox(Entry entry){
        if(Sandbox||activeSandbox!=null)throw new InvalidOperationException("Sandbox already active.");
        originalStrings.Clear();
        originalInterviewMode=null;
        foreach(var name in new[]{"SelectedModelToMeet","SelectedModelToInterview"})
            originalStrings[name]=PlayerPrefs.HasKey(name)?PlayerPrefs.GetString(name):null;
        if(PlayerPrefs.HasKey("SelectedModelToInterviewMode"))
            originalInterviewMode=PlayerPrefs.GetInt("SelectedModelToInterviewMode");
        levels=new JobLevels();
        levels.QueueLaunch(entry.Route,entry.Level);
        Guided=entry.Route=="director";
        initiative=entry.Route!="manual";
        Story=new Story{Native=entry.Route=="story",AutoStart=levels.Queued!=null||entry.Level==0&&JobCatalog.ActionFor(entry.Route,1)!=null};
        sandboxHooks=new Harmony("local.studio.voice.sandbox");
        try{InstallSandbox(sandboxHooks);}
        catch{
            sandboxHooks.UnpatchSelf();Lines.Guided=null;Lines.Started=null;
            Guided=false;Story.Native=true;Story.AutoStart=false;
            throw;
        }
        Locations.StartAt(entry.Office);
        started=entered=Exiting=priorGuided=switchEnabled=false;
        readyAt=scan=refreshJobs=prepareUntil=0;outcome=null;Strict=true;Consent=-1;
        Guest=entry.Id;record=entry.Portrait;
        activeSandbox=this;
        Sandbox=true;
        Note="Opening sandbox with "+Guests[Guest];
        Debug.Log("StudioVoice starting sandbox · "+entry.Route+" "+entry.Level);
    }
    void InstallSandbox(Harmony h){
        // The initial menu is visible briefly while the game's loaders warm up.
        // Prevent a simultaneous Continue or New Game from racing sandbox startup.
        foreach(var option in new[]{"continue","start","single","designer"})
            h.Patch(AccessTools.Method(typeof(PanelMainMenu),"M_model_"+option+"Clicked"),
                prefix:new HarmonyMethod(typeof(Room),nameof(AllowCampaign)));
        h.Patch(AccessTools.Method(typeof(GoBackToMainMenuHandler),"M_PanelGameOptions_onGoingBackToMainMenu"),
            prefix:new HarmonyMethod(typeof(Room),nameof(BeginReturn)));
        var original=AccessTools.Method(typeof(SaveLoadCharacters),"Cargar",new[]{typeof(string),typeof(Texture2D).MakeByRefType(),typeof(byte[]).MakeByRefType()});
        h.Patch(original,prefix:new HarmonyMethod(typeof(Room),nameof(ReadPortrait)));
        foreach(string method in new[]{"SaveToDisk","SaveToDiskDefaultFile"}){
            var save=AccessTools.Method(typeof(Assets._ReusableScripts.MemoriaJson),method);
            if(save==null)throw new MissingMethodException(method);
            h.Patch(save,prefix:new HarmonyMethod(typeof(Room),nameof(KeepCampaignSeparate)));
        }
        h.Patch(AccessTools.Method(typeof(ActividadesManager),"ShowDefaultEndSessionPanel"),
            prefix:new HarmonyMethod(typeof(Room),nameof(SkipReport)));
        // Use the same office for the initial physics scene and imported shoot.
        h.Patch(AccessTools.Method(typeof(MemoriaDeSMAGamePlay),"SetCurrentOfficeLvl",new[]{typeof(int)}),
            prefix:new HarmonyMethod(typeof(Room),nameof(ChooseRoom)));
        Lines.Guided=()=>entered&&(Guided||Lead);
        Lines.Started=DialogueStarted;
        ModelSignals.Hook(h);Fatigue.Hook(h);Story.Hook(h);UnlockLevels(h);
        h.Patch(AccessTools.Method(typeof(Assets._ReusableScripts.UI.Modales.Globales.ModalWindow),"AcumularErrores",new[]{typeof(string),typeof(UnityEngine.Object)}),
            prefix:new HarmonyMethod(typeof(Room),nameof(LogMissingScript)));
    }
    // Wheel options that need campaign job levels. She keeps her own preferences and
    // the campaign keeps its rules.
    static void UnlockLevels(Harmony h){
        foreach(var gate in new[]{typeof(ExpresionsIsGrayOut),typeof(MakeoverGrayOut),typeof(ServicingGrayOut),typeof(ForceChangeOutfitIsGrayOut),typeof(GetNakedGrayOut)})
            h.Patch(AccessTools.PropertyGetter(gate,"isGreyOut"),prefix:new HarmonyMethod(typeof(Room),nameof(SkipLevel)));
    }
    static bool SkipLevel(object __instance,ref bool __result){
        if(activeSandbox==null)return true;
        __result=__instance is GetNakedGrayOut&&activeSandbox.Story.Location!="photoshoot";
        return false;
    }
    // Some clothing mods target another game build. The item still loads without its
    // extra script, so keep this out of the player's way.
    static bool LogMissingScript(string __0){
        if(activeSandbox==null||__0?.StartsWith("Could not load custom modding script",StringComparison.Ordinal)!=true)return true;
        Debug.LogWarning("StudioVoice clothing mod made for another game build. "+__0);
        return false;
    }
    static bool AllowCampaign()=>activeSandbox==null;
    static void BeginReturn(){
        var room=activeSandbox;if(room==null)return;
        room.Exiting=true;
        room.Story.Detach();
        Lines.Guided=null;Lines.Started=null;
    }
    public void RestoreSelections(){
        if(!Sandbox)return;
        foreach(var item in originalStrings){
            if(item.Value==null)PlayerPrefs.DeleteKey(item.Key);
            else PlayerPrefs.SetString(item.Key,item.Value);
        }
        if(originalInterviewMode.HasValue)PlayerPrefs.SetInt("SelectedModelToInterviewMode",originalInterviewMode.Value);
        else PlayerPrefs.DeleteKey("SelectedModelToInterviewMode");
    }
    // GoBackToMainMenuHandler unloads the old scenes and calls ResetLoadedMemoria
    // before loading MainMenu. Keep the save guards installed until that point.
    public void ReturnedToMenu(){
        Guest=null;entered=Exiting=false;
        Note="Start an interview or a meeting";
        if(!Sandbox){
            if(pendingEntry!=null){
                var entry=pendingEntry;pendingEntry=null;
                try{StartSandbox(entry);}
                catch(Exception e){Note="Could not start sandbox.";Debug.LogWarning("StudioVoice start "+e.GetType().Name);}
            }
            return;
        }
        RestoreSelections();
        activeSandbox=null;record=null;Sandbox=Exiting=Guided=false;
        Lines.Guided=null;Lines.Started=null;
        Story.Detach();Story=new Story{Native=true,AutoStart=false};
        Consent=-1;switchEnabled=false;career.Clear();levels.Cancel();
        sandboxHooks.UnpatchSelf();sandboxHooks=null;
    }
    // Archive one guest using the game's own memory serializers. Never copy a campaign.
    public void KeepModel(Actor actor){
        if(Sandbox||actor?.Present!=true||actor.Identity!=Guest||!Guid.TryParseExact(Guest,"D",out var id))
            throw new InvalidOperationException();
        var memory=GlobalSingletonV2<MemoriaJson>.instance;
        var npc=memory.LeerDeep("root/NPC/"+Guest,false);
        JObject NodeFor(string type){
            var item=Guid.Parse(npc.FindData(type));
            return JObject.Parse(memory.LeerDeep("root/"+type+"/"+item,false).Save());
        }
        var nodes=new JArray(JObject.Parse(npc.Save()),NodeFor("AparienciaFisica"),NodeFor("Personalidad"));
        var blob=JsonConvert.SerializeObject(new{id,name=actor.Name,age=actor.Age,nodes});
        var path=Path.Combine(Folder,id+".json");
        File.WriteAllText(path+".new",blob);
        if(File.Exists(path))File.Replace(path+".new",path,null);else File.Move(path+".new",path);
        Guests[Guest]=actor.Name;
    }
    static void ChooseRoom(ref int __0){if(record!=null)__0=Locations.Office;}
    static System.Collections.IEnumerator NoReport(){yield return null;}
    static bool SkipReport(ref System.Collections.IEnumerator __result){__result=NoReport();return false;}
    static bool KeepCampaignSeparate()=>activeSandbox==null;
    static bool ReadPortrait(string __0,ref Texture2D __1,ref byte[] __2){
        if(__0!=Marker||record==null)return true;
        __1=null;__2=record;Debug.Log("StudioVoice local portrait supplied");return false;
    }
    static JObject Node(string id,JToken child)=>new JObject{
        ["m_id"]=id,["m_data"]=new JObject{["keys"]=new JArray(),["values"]=new JArray()},["m_children"]=new JArray(child)};
    internal static byte[] Portrait(string id){
        var json=JObject.Parse(File.ReadAllText(Path.Combine(Folder,Guid.Parse(id).ToString()+".json")));
        if((string)json["id"]!=id||(int?)json["age"] is not int age||age<18||age>=110)
            throw new InvalidDataException("Invalid guest.");
        var n=(JArray)json["nodes"];var root=Node("root",Node("NPC",n[0]));
        ((JArray)root["m_children"]).Add(Node("AparienciaFisica",n[1]));
        ((JArray)root["m_children"]).Add(Node("Personalidad",n[2]));
        var keys=n[0]["m_data"]["keys"].ToObject<string[]>();
        int outfit=Array.IndexOf(keys,"Outfit");
        if(outfit>=0)root["ropa"]=JObject.Parse((string)n[0]["m_data"]["values"][outfit]);
        return Encoding.UTF8.GetBytes(root.ToString(Formatting.None));
    }
    public void Tick(float now){
        if(!Sandbox){
            var current=Singleton<ActividadesManager>.IsInScene&&!Activities.isloadingActividad?Activities.current:null;
            var model=current is EntrevistaScoreFemaleFromPool||current is MeetingHiredFemaleModel?
                current.mainNonPlayerCharacter:null;
            var id=model&&model.gameObject.activeInHierarchy?model.ID_UnicoString:null;
            if(id!=Guest){
                Guest=id;entered=!string.IsNullOrEmpty(id);
                Note=entered?"Waiting for model":"Start an interview or a meeting";
            }
            return;
        }
        Story.Tick(now);
        if(now<scan)return;
        if(entered){
            scan=now+.35f;
            switchEnabled=CanSwitchLevel;
            levels.SaveOnArrival(Story);
            if(Story.AtOffice()){
                Guided=priorGuided;
                Story.AutoStart=levels.Queued!=null;
                JobCatalog.Checkpoint(Guest,false);
                var panelBack=U.FindObjectOfType<PanelComenzarATrabajar>();
                if(panelBack)panelBack.Hide();
                Launch(Hired);
            }else if(!Story.InJob&&Story.CanGo&&(levels.Menu==null||Story.Native&&now>=refreshJobs)){
                levels.Refresh(Guest,!Story.Native);
                refreshJobs=now+2;
            }
            return;
        }
        if(started){
            scan=now+.35f;
            var office=U.FindObjectOfType<PanelComenzarATrabajar>();
            if(!office||!Singleton<ActividadesManager>.IsInScene||Singleton<ActividadesManager>.instance.isloadingActividad)return;
            if(readyAt==0){readyAt=now+1;return;}
            if(now<readyAt||OutfitTransfer.Loading(Activities.current))return;
            entered=true;
            office.Hide();
            Launch();
            return;
        }
        scan=now+.5f;
        var panel=U.FindObjectOfType<PanelMainMenu>();if(!panel||Loading)return;
        started=true;Note="Loading "+Guests[Guest];
        Debug.Log("StudioVoice loading single-model room");
        var starter=(PanelNewGameMenu)AccessTools.Field(typeof(PanelMainMenu),"m_PanelNewGameMenu").GetValue(panel);
        var field=AccessTools.Field(typeof(PanelNewGameMenu),"m_model");
        var data=(NewGameModel)field.GetValue(starter)??new NewGameModel();
        data.mainCharName="Alex";data.money=3;
        field.SetValue(starter,data);
        readyAt=0;
        AccessTools.Method(typeof(PanelNewGameMenu),"LoadStart").Invoke(starter,null);
    }
}
[BepInPlugin("local.studio.voice","Studio Voice","1.4.0")]
public sealed class Plugin:BaseUnityPlugin {
    void Awake(){
        if(Environment.GetEnvironmentVariable("AGENCY_NORMAL")=="1")return;
        Room.Module=Path.GetDirectoryName(Info.Location);
        UnityEngine.SceneManagement.SceneManager.sceneLoaded+=Attach;
        Logger.LogInfo("Studio Voice registered");
    }
    static void Attach(UnityEngine.SceneManagement.Scene scene,UnityEngine.SceneManagement.LoadSceneMode mode){
        if(scene.name!="MainMenu")return;
        var runtime=U.FindObjectOfType<Runtime>();
        if(runtime){runtime.ReturnedToMenu();return;}
        var go=new GameObject("StudioVoice"); U.DontDestroyOnLoad(go);go.AddComponent<Runtime>();
    }
}
