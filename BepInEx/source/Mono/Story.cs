using System;
using System.Linq;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using Assets.TValle.Pro.Entrevista.Runtime.Actividades;
using Assets.TValle.Pro.Entrevista.Runtime.Actividades.Loaders;
using Assets.TValle.Pro.Entrevista.Runtime.General.Memoria;
using Assets.TValle.Pro.Entrevista.Runtime.Trabajos;
using Assets.TValle.Pro.Entrevista.Runtime.Trabajos.Jobs;
using HarmonyLib;
using PixelCrushers.DialogueSystem;
using UnityEngine;

namespace StudioVoice;

// The activity loader owns the scene. Wait for the empty office before restoring a meeting.
internal sealed class Story {
    enum Phase { Studio, Starting, Running, Returning }
    Phase phase;
    readonly JobControls controls=new();
    readonly string launchRole=Environment.GetEnvironmentVariable("STUDIO_ROLE");
    JobCatalog.Job assignment;
    int transition;
    bool recover;
    float deadline,missingSince;
    static JobsManager Jobs=>AsyncSingleton<JobsManager>.instance;
    static ActividadesManager Activities=>Singleton<ActividadesManager>.instance;
    public bool InJob=>phase!=Phase.Studio;
    public bool Starting=>phase==Phase.Starting;
    public bool Returning=>phase==Phase.Returning;
    public bool Native;
    public bool AutoStart;
    public string AutoAction=>launchRole switch{"hospital"=>"goHospital","spa"=>"goSpa","photoshoot"=>"goShoot",_=>null};
    // On a negative-emotion exit the normal diagnosis cleanup never runs.
    // Avoid resuming the doctor's light polling coroutine after actor teardown.
    public static void Hook(Harmony harmony){
        var light=AccessTools.Method(typeof(StandardizedPatientJob),"controlDeLuzDocAuto");
        if(light!=null)harmony.Patch(light,postfix:new HarmonyMethod(typeof(Story),nameof(GuardLight)));
    }
    static void GuardLight(StandardizedPatientJob __instance,ref System.Collections.IEnumerator __result){
        __result=WhileExamActive(__instance,__result);
    }
    static System.Collections.IEnumerator WhileExamActive(StandardizedPatientJob job,System.Collections.IEnumerator routine){
        try{
            while(job&&job.isActiveAndEnabled&&job.mainPlayerCharacter&&job.mainNonPlayerCharacter&&
                  job.mainPlayerCharacter.gameObject.activeInHierarchy&&job.mainNonPlayerCharacter.gameObject.activeInHierarchy&&
                  JobControls.Stage(job).StartsWith("examinando",StringComparison.Ordinal)&&routine.MoveNext())
                yield return routine.Current;
        }finally{(routine as IDisposable)?.Dispose();}
    }
    public string Location=>assignment?.Location??"studio";
    public int Level=>assignment==null?0:assignment.Level+1;
    // PhotoshootJob.Introduce awaits its dialogue before the loader calls back.
    // The guest must be able to speak and receive replies inside that wait.
    bool Welcoming=>Starting&&Activities.current is JobActivity activity&&activity.mainNonPlayerCharacter&&
        activity.mainPlayerCharacter&&DialogueManager.IsConversationActive;
    public bool Busy=>!Singleton<ActividadesManager>.IsInScene||Returning||((Starting||Activities.isloadingActividad)&&!Welcoming);
    public string Stage=>!InJob?null:Returning?"leaving":Starting?(Welcoming?"welcoming":"loading"):JobControls.Stage(Jobs.current);
    public object Goals()=>!InJob||Starting||Busy||Jobs.current==null?null:JobControls.Goals(Jobs,assignment);
    public Story(){Native=launchRole=="story";AutoStart=AutoAction!=null;}
    public string SpaTurn=>InJob&&Location=="spa"&&!Busy?JobControls.SpaTurn(Jobs.current):null;
    public bool CanGo=>!InJob&&!Busy&&(Activities.current is EntrevistaScoreFemaleFromPool||Activities.current is MeetingHiredFemaleModel)
        &&!DialogueManager.IsConversationActive&&JobCatalog.Ready&&!Jobs.isloadingJob;
    public static bool Travel(string key)=>key=="goOffice"||key=="startStory"||key?.StartsWith("visitOffice")==true||JobCatalog.IsRoute(key);

    int Begin(Phase next){
        Cancel();recover=false;phase=next;missingSince=0;deadline=Time.unscaledTime+90;
        return ++transition;
    }
    void Failed(Exception error){
        Begin(Phase.Returning);recover=true;
        StudioLog.Note("Travel","Transition failed. "+error.Message);
    }
    public bool Go(string id,string action){
        if(!CanGo)return false;
        AutoStart=false;
        var target=JobCatalog.Choices(id,!Native).FirstOrDefault(j=>j.Action==action);
        if(target==null||!JobCatalog.Assign(id,target))return false;
        if(Activities.current is EntrevistaScoreFemaleFromPool interview)interview.FlagModelWasHired();
        Jobs.GetMemory(target.Id);
        Activities.FlagForceNoReciclarScenas();
        assignment=target;
        int token=Begin(Phase.Starting);
        StudioLog.Note("Travel","Loading "+Location+" level "+Level+" · expected income "+target.Pay);
        try{
            Jobs.StartJob(target.Id,target.Level,Guid.Empty,Guid.Parse(id),e=>{
                if(token!=transition)return;
                if(e!=null){Failed(e);return;}
                phase=Phase.Running;
                StudioLog.Note("Job",Location+" loaded");
            });
            return true;
        }catch(Exception e){
            Begin(Phase.Studio);assignment=null;
            StudioLog.Note("Travel","Could not start job. "+e.Message);
            return false;
        }
    }
    public bool CanExit=>phase==Phase.Running&&!Busy&&!Jobs.isloadingJob&&Jobs.current!=null;
    public bool Back(){
        if(!CanExit)return false;
        int token=Begin(Phase.Returning);
        try{
            // The exam coroutine treats a closed question as permission to enter
            // the next phase. Stop it before closing dialogue and removing its actors.
            if(Jobs.current is StandardizedPatientJob hospital){
                AccessTools.Method(typeof(StandardizedPatientJob),"StopAllStates").Invoke(hospital,null);
            }
            if(Jobs.current is SpaJob spa)
                AccessTools.Method(typeof(SpaJob),"StopAllStates").Invoke(spa,null);
            if(DialogueManager.IsConversationActive)DialogueManager.StopConversation();
            Jobs.AbortCurrentJob(e=>{
                if(token!=transition)return;
                if(e!=null){Failed(e);return;}
                StudioLog.Note("Travel","Returning to the office");
            });
            return true;
        }catch(Exception e){
            Begin(Phase.Running);StudioLog.Note("Travel",e.Message);return false;
        }
    }
    public bool AtOffice(){
        if(!InJob||Starting||Activities.isloadingActividad||Jobs.isloadingJob||Jobs.current!=null||
            !(Activities.current is EntrevistaComenzarATrabajar))return false;
        Begin(Phase.Studio);assignment=null;return true;
    }
    public void Cancel()=>controls.Cancel();
    public void Detach(){transition++;Cancel();}
    public void Tick(float now){
        if(!InJob)return;
        if((Starting||Returning)&&(recover||now>deadline)&&!Activities.isloadingActividad&&!Jobs.isloadingJob){
            Begin(Phase.Returning);
            StudioLog.Note("Travel","Recovering interrupted job transition");
            try{
                if(Jobs.current!=null)Jobs.AbortCurrentJob();
                else if(!(Activities.current is EntrevistaComenzarATrabajar))
                    Activities.StartActividad("ComenzarATrabajar",GetLoaderDeNivelDeOficina.Empty(MemoriaDeSMAGamePlay.GetCurrentOfficeLvl()),null,null,true);
            }catch(Exception e){StudioLog.Note("Travel","Recovery failed. "+e.Message);}
        }
        if(Busy){Cancel();return;}
        // A self-dismissal hides the model and leaves a manual "end session"
        // menu. The voice connection has already closed by then. Give a normal
        // native conclusion time to finish before invoking its fallback exit.
        if(Jobs.current is PhotoshootJob photo&&photo.mainNonPlayerCharacter&&
            !photo.mainNonPlayerCharacter.gameObject.activeInHierarchy&&!DialogueManager.IsConversationActive){
            if(missingSince==0)missingSince=now;
            else if(now-missingSince>4f){
                StudioLog.Note("Travel","Photo model left. Closing the unattended session.");
                Back();
            }
            return;
        }
        missingSince=0;
        controls.Tick(now,Jobs.current);
    }
    public void Choices(string guest,Action<string,string,Func<string>> add){
        if(!InJob){
            if(!CanGo)return;
            if(!Native)add("startStory","Begin a native interview",()=>"Travel");
            else JobCatalog.Career(guest,Activities.current,add);
            foreach(var entry in JobCatalog.Choices(guest,!Native))
                add(entry.Action,entry.Description,()=>"Travel");
            return;
        }
        if(!CanExit)return;
        add("goOffice","Leave the job and return to the office",()=>"Travel");
        if(!DialogueManager.IsConversationActive)controls.Choices(Jobs.current,Activities.current,add);
    }
}
