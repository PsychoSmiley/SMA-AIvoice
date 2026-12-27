using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Base.CustomMonoBehaviours.Runtime;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using Assets.TValle.BeachGirl.Runtime;
using Assets.TValle.IU.Runtime.Globales;
using Assets.TValle.Pro.Entrevista.Runtime.Actividades;
using Assets.TValle.Pro.Entrevista.Runtime.Trabajos;
using Assets.TValle.Pro.Entrevista.Runtime.Trabajos.Jobs;
using Assets.TValle.Pro.Entrevista.Runtime.Trabajos.Jobs.Spa.Globales;
using Assets.TValle.Tools.Runtime.SMA.Jobs;
using Assets._ReusableScripts;
using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.Characters.Controladores.ControlladoresDeColoDePrioridad;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Controllers.Interacciones;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.DialogueSystem;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.ScenaManagers;
using Assets._ReusableScripts.CuchiCuchi.Ropa;
using Assets._ReusableScripts.UI;
using HarmonyLib;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using TValleCustomClases;
using AddChoice=System.Action<string,string,System.Func<string>>;

namespace StudioVoice;

// Private menu callbacks in SMA 0.25 share the native availability checks.
// Limit reflection to this adapter. Never set game progress or completion flags.
internal sealed class JobControls {
    static readonly Dictionary<(Type,string),FieldInfo> fields=new();
    static object Field(object obj,string name){
        if(obj==null)return null;
        var key=(obj.GetType(),name);
        if(!fields.TryGetValue(key,out var field))fields[key]=field=AccessTools.Field(key.Item1,name);
        return field?.GetValue(obj);
    }
    static bool Available(ISMAJob job,MethodInfo check){
        if(check==null)return false;
        var args=new EsGreyOutEventArgs();
        check.Invoke(job,new object[]{args,null});
        return !args.esGreyOut;
    }
    static bool Changed(ISMAJob job)=>DialogueManager.IsConversationActive||job!=AsyncSingleton<JobsManager>.instance.current;
    public static string Stage(ISMAJob job)=>Field(job,"m_estadoEspecifico")?.ToString()??"active";
    static string[] Objectives(ISMAJob job,string field){
        var tasks=Field(job,field) as IEnumerable<GameplayObjectives.Objective>;
        return tasks?.Where(t=>t.status.ToString()!="completed")
            .Select(t=>Field(t,"m_description") as string).Where(t=>!string.IsNullOrEmpty(t)).Take(5).ToArray();
    }
    public static object Goals(JobsManager jobs,JobCatalog.Job assignment){
        jobs.objectives.Status(out int required,out int done,out int optional,out int extra);
        return new {level=assignment.Level+1,rehearsal=assignment.Rehearsal,required,done,optional,extra,
            remaining=Objectives(jobs.current,"m_actividadObjectivesRequired"),
            bonus=Objectives(jobs.current,"m_actividadObjectivesOptional"),
            spa=jobs.current is SpaJob spa?SpaState(spa):null};
    }
    static int TimerId(object timer)=>timer==null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(timer);
    public static string SpaTurn(ISMAJob job)=>job is SpaJob spa?
        Stage(spa)+"/"+Field(spa,"m_clientsToGo")+"/"+TimerId(Field(spa,"m_currentCountDown")):null;
    static object SpaState(SpaJob spa){
        var timer=Field(spa,"m_currentCountDown");
        int? seconds=null;
        if(Field(timer,"startTime") is float start&&start>0&&Field(timer,"duration") is float duration)
            seconds=Math.Max(0,Mathf.CeilToInt(start+duration-Time.time));
        int clients=(int)Field(spa,"m_clientsCount"),remainingClients=(int)Field(spa,"m_clientsToGo");
        return new {clients,remainingClients,timerId=TimerId(timer),client=Math.Min(clients,clients-remainingClients+1),seconds,
            tipTotal=Field(spa,"m_totalJobTipTotalAmount"),tipCost=7.5f,
            advancing=Field(timer,"m_flagedToStop") is true};
    }

    const string TableId="TValle.Camilla.Main";
    const RopaCubre SpaOutfit=(RopaCubre)2048; // WaitForPlayerToGetNakedAndToTheStretcherRutine
    static readonly int RestId="tvalle.inter.MaleRestCamilla".GetHashCode();
    GenericUsable pendingTable;
    Transform tableUser;
    float tableDeadline;
    public void Cancel(){pendingTable=null;tableUser=null;}
    public void Tick(float now,ISMAJob job){
        if(!pendingTable)return;
        var player=MainChar.current;
        if(!player||player.transform!=tableUser||!(job is SpaJob)||!TablePhase(Stage(job))||DialogueManager.IsConversationActive){
            Cancel();return;
        }
        if(now>tableDeadline){Cancel();StudioLog.Note("Table","Out of range");return;}
        var usable=pendingTable;
        var table=usable.GetComponentInParent<Interaccion>();
        if(!table||table.owner==null||!usable.activado)return;
        var actions=player.transform.root.GetComponentInChildren<IInteraccionesDeCharacterMale>();
        if(actions==null||!actions.Contiene(RestId))return;
        Cancel();
        if(actions.EstaEjecutandose(RestId))return;
        ((IUsable)usable).OnUsado(player.transform);
        StudioLog.Note("Table","In range. Requested native table pose");
    }
    static bool TablePhase(string phase)=>phase=="esperandoCamilla"||phase=="esperandoRopaYCamilla";
    void SpaSetup(SpaJob spa,AddChoice add){
        var player=MainChar.current;
        if(!player)return;
        var phase=Stage(spa);
        if(!TablePhase(phase))return;
        var root=player.transform.root;
        var actions=root.GetComponentInChildren<IInteraccionesDeCharacterMale>();
        bool onTable=actions!=null&&actions.EstaEjecutandose(RestId);
        if(!pendingTable&&!onTable){
            var table=InstantiatedSingleton<ColleccionDeCamillas>.instance.GetCamilla(TableId,true);
            var usable=table?table.GetComponentInChildren<GenericUsable>():null;
            if(usable&&usable.isActiveAndEnabled&&usable.activado)
                add("spaTable","Use the massage table",()=>{
                    if(Changed(spa)||!usable||!usable.activado||Stage(spa)!=phase)return "Table unavailable.";
                    var mark=table.GetGoTo("GOTO.Massage.CamillaMain.MaleOff");
                    if(!mark||!mark.data.isValid)return "Table location unavailable.";
                    Singleton<GoToScenaManager>.instance.Apply(player,false,mark.data);
                    pendingTable=usable;tableUser=player.transform;tableDeadline=Time.unscaledTime+4;
                    return "Table interaction requested. Wait for movement.";
                });
        }
        var clothing=root.GetComponentInChildren<IRopaManager>();
        if(clothing!=null&&!clothing.isLoadingConjunto&&(clothing.cubriendoFlags&SpaOutfit)!=0)
            add("spaChange","Change my character for the spa",()=>{
                if(Changed(spa)||Stage(spa)!=phase||clothing.isLoadingConjunto)return "Outfit changed.";
                clothing.OcultarPiezasCubriendo(SpaOutfit,true,null);
                return "Player outfit change requested. Await the next stage.";
            });
    }
    static readonly MethodInfo nextCheck=AccessTools.Method(typeof(SpaJob),"MenuMoveOnIsGrayOut");
    static readonly MethodInfo tipCheck=AccessTools.Method(typeof(SpaJob),"MenuTipIsGrayOut");
    static bool TipReady(SpaJob spa)=>Field(spa,"m_TipCoolDonw") is CoolDown cooldown&&!cooldown.isOn&&Available(spa,tipCheck);
    static void SpaPhase(SpaJob spa,AddChoice add){
        var timer=Field(spa,"m_currentCountDown");
        if(timer==null||!Available(spa,nextCheck))return;
        bool Current()=>!Changed(spa)&&ReferenceEquals(timer,Field(spa,"m_currentCountDown"))&&Available(spa,nextCheck);
        add("spaNext","Move on to the next spa phase",()=>{
            if(!Current())return "Spa phase changed.";
            AccessTools.Method(typeof(SpaJob),"OnMenuMoveOnPhaseClicked").Invoke(spa,new object[4]);
            return Field(timer,"m_flagedToStop") is true?"Next phase requested.":"Next phase not confirmed.";
        });
        if(TipReady(spa))add("spaTip","Give one in-game tip of 7.50",()=>{
            if(!Current()||!TipReady(spa))return "Tip unavailable.";
            var before=Field(spa,"m_totalJobTipTotalAmount");
            AccessTools.Method(typeof(SpaJob),"OnMenuTipClicked").Invoke(spa,new object[4]);
            return Equals(before,Field(spa,"m_totalJobTipTotalAmount"))?"Tip not confirmed.":"In-game tip of 7.50 sent.";
        });
    }
    static void Exam(StandardizedPatientJob job,Actividad activity,AddChoice add){
        if(Field(job,"m_estadoGeneral")?.ToString()!="examinando"||!activity.mainNonPlayerCharacter)return;
        void Menu(string id,string label,string method)=>add(id,label,()=>{
            if(Changed(job))return "Job changed.";
            AccessTools.Method(typeof(StandardizedPatientJob),method).Invoke(job,new object[4]);
            return DialogueManager.IsConversationActive?"Game dialogue started.":"Request sent. Wait for the game.";
        });
        var mouth=activity.mainNonPlayerCharacter.transform.root.GetComponentInChildren<ControladorDeGestosDeBoca>();
        if(mouth){
            bool open=mouth.Gestuandose()==TiposDeGestosDeBoca.examinarBoca;
            Menu(open?"closeMouth":"openMouth",open?"Finish the mouth check":"Open mouth for examination","OnMenuOpenBocaClicked");
        }
        if(Field(job,"m_yaPreguntoSintomas") is false)Menu("symptoms","Ask about symptoms","OnMenuSintomasClicked");
        else if(Field(Field(job,"m_LuaListener"),"diagnosticada") is false)Menu("diagnose","Discuss a diagnosis","OnMenuDiagnosticarClicked");
    }
    public void Choices(ISMAJob job,Actividad activity,AddChoice add){
        if(job is SpaJob spa){SpaSetup(spa,add);SpaPhase(spa,add);}
        else if(job is StandardizedPatientJob patient)Exam(patient,activity,add);
        else if(job is PhotoshootJob photo&&activity.mainNonPlayerCharacter)
            add("endShoot","Finish this photo session",()=>{
                if(Changed(photo))return "Job changed.";
                AccessTools.Method(typeof(PhotoshootJob),"M_mainMenuModel_onModelDismissed").Invoke(photo,null);
                return DialogueManager.IsConversationActive?"Closing conversation started.":"Closing not confirmed.";
            });
    }
}
