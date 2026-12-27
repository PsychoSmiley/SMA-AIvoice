using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using Assets.TValle.Pro.Entrevista.Runtime.Trabajos;
using Assets.TValle.Pro.Entrevista.Runtime.Trabajos.Clases;
using Assets.TValle.Tools.Runtime.SMA.Moddding.Jobs.Maps;
using Assets._ReusableScripts;
using Assets._ReusableScripts.Globales;
using Assets.TValle.Pro.Entrevista.Runtime.Modelaje.DialogueSystem;
using Assets.TValle.Pro.Entrevista.Runtime.Actividades;
using Data=Assets.TValle.Pro.Entrevista.Runtime.General.Memoria.MemoriaDeSMAModelosFemeninas;

namespace StudioVoice;

// The same model contract, interest, prerequisite and XP checks as Talent Deployment.
// Recompute on dispatch because a conversation may have changed career eligibility.
internal static class JobCatalog {
    internal sealed class Job {
        public readonly string Action,Location,Id;
        public readonly int Level;
        public readonly float Pay;
        public readonly bool Rehearsal;
        public string Description=>"Visit "+Location+" · level "+(Level+1)+(Rehearsal?" · sandbox rehearsal (no income)":"");
        public Job(string action,string location,string id,int level,float pay,bool rehearsal){
            Rehearsal=rehearsal;
            Action=action;Location=location;Id=id;Level=level;Pay=pay;
        }
    }
    static readonly (string action,string location,string id)[] jobs={
        ("goHospital","hospital","tvalle.jobs.standardizedpatient"),
        ("goSpa","spa","tvalle.jobs.spa"),("goShoot","photoshoot","tvalle.jobs.photoshoot")
    };
    public static bool Ready=>AsyncSingleton<JobsManager>.instanceInitiated&&AsyncSingleton<JobsGetter>.instanceInitiated;
    public static int LevelCount(string route){
        if(Ready){
            foreach(var job in jobs)
                if(route==job.location&&AsyncSingleton<JobsGetter>.instance.jobsDisponibles.TryGetValue(job.id,out var map))
                    return map.levels.Count;
        }
        // The job database is loaded with the office. SMA 0.25 menu defaults.
        return route switch{"hospital"=>8,"spa"=>3,"photoshoot"=>6,_=>0};
    }
    public static bool IsRoute(string key){
        if(key==null)return false;
        foreach(var job in jobs)if(key.StartsWith(job.action,StringComparison.Ordinal))return true;
        return false;
    }
    public static string ActionFor(string location,int level){
        if(level<1)return null;
        foreach(var job in jobs)if(job.location==location)
            return level==1?job.action:job.action+level;
        return null;
    }
    // Only keep native XP earned in this local studio. Never replace a campaign save.
    static string Profile(string guest)=>Path.Combine(Room.Home,"Progress",Guid.Parse(guest).ToString()+".json");
    public static void Checkpoint(string guest,bool restore){
        try{
            var path=Profile(guest);
            var saved=File.Exists(path)?JsonConvert.DeserializeObject<Dictionary<string,float>>(File.ReadAllText(path)):null;
            saved??=new Dictionary<string,float>();
            bool changed=false;
            foreach(var (_,_,id) in jobs){
                float xp=Data.TryGetJobExp(guest,id,0);
                if(!saved.TryGetValue(id,out var prior)||!float.IsFinite(prior)||prior<0)prior=0;
                if(restore&&prior>xp&&float.IsFinite(prior))Data.SetJobExp(guest,id,prior);
                else if(!restore&&xp>prior&&float.IsFinite(xp)){saved[id]=xp;changed=true;}
            }
            if(changed){
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path+".new",JsonConvert.SerializeObject(saved));
                if(File.Exists(path))File.Replace(path+".new",path,null);else File.Move(path+".new",path);
            }
            StudioLog.Note("Job progress",restore?"Loaded "+saved.Count+" job records":"Recorded "+saved.Count+" jobs");
        }catch(Exception e){StudioLog.Note("Job progress","Checkpoint failed: "+e.Message);}
    }
    public static IEnumerable<Job> Choices(string guest,bool sandbox){
        if(!Ready)yield break;
        var memory=GlobalSingletonV2<MemoriaJson>.instance;
        var available=AsyncSingleton<JobsGetter>.instance.jobsDisponibles;
        // Interest scores require multiple trait lookups. Only advanced assignments use them.
        bool interestsRead=false;
        float general=0,soft=0,hard=0;
        foreach(var (action,location,id) in jobs){
            if(!available.TryGetValue(id,out var map)||map.otherPlayerType!=SMAJobMap.OtherPlayerType.selfAdmin)continue;
            var xp=Data.TryGetJobExp(guest,id,0);
            float? incomeMod=null;
            for(int index=0;index<map.levels.Count;index++){
                bool eligible=index<=xp+.0001f;
                if(!sandbox&&!eligible)break;
                var l=map.levels[index];
                bool career=l.requiresEroticModeling?Data.AceptoErotico(memory,guest):
                    l.requiresLingerieModeling?Data.AceptoLingerie(memory,guest):
                    !l.requiresModelingCareer||Data.AceptoModelar(memory,guest);
                eligible&=career;
                if(l.requiresNonSexualInterest||l.requiresSoftcoreInterest||l.requiresHardcoreInterest){
                    if(!interestsRead){
                        Data.GetJobIntereses(memory,guest,out general,out soft,out hard);
                        interestsRead=true;
                    }
                    eligible&=(l.requiresNonSexualInterest?general:l.requiresSoftcoreInterest?soft:hard)>0;
                }
                if(!string.IsNullOrWhiteSpace(l.requiresJobId)&&l.requiresJobLvl>0&&
                    Data.TryGetJobExp(guest,l.requiresJobId,0)<=l.requiresJobLvl-1)eligible=false;
                if(!eligible&&!sandbox)continue;
                bool rehearsal=!eligible;
                incomeMod??=CalculadorDeIncomeDeJobSession.GetIncomeMod(guest,id);
                yield return new Job(ActionFor(location,index+1),location,id,index,
                    rehearsal?0:l.incomePerSession*incomeMod.Value,rehearsal);
            }
        }
    }
    public static void Career(string guest,Actividad activity,Action<string,string,Func<string>> add){
        var model=activity.mainNonPlayerCharacter;
        if(!model||model.ID_UnicoString!=guest)return;
        var root=model.transform.root;
        var memory=GlobalSingletonV2<MemoriaJson>.instance;
        string conversation;
        if(!Data.HabloSobreTipoDeModelaje(memory,guest)){
            var check=root.GetComponentInChildren<PreferencesIsGrayOut>();
            if(check&&check.isGreyOut)return;
            conversation="Escenas/Entrevista/Preferencias/Carrera";
        }else{
            if(Data.AceptoModelar(memory,guest)||!Data.AceptoFotografias(memory,guest))return;
            var check=root.GetComponentInChildren<AskToForPosingIsGrayOut>();
            if(check&&check.isGreyOut)return;
            conversation="Escenas/Entrevista/Preferencias/FotosAPoses";
        }
        add("careerTalk","Discuss modeling preferences and photo work",()=>
            Assets.__ICharacterConversador_EXT.TrySerConversarzado(model,activity.mainPlayerCharacter,conversation)?
                "Career discussion started.":"Career discussion unavailable.");
    }
    public static bool Assign(string guest,Job job){
        var memory=GlobalSingletonV2<MemoriaJson>.instance;
        if(!Data.IsNPCHired(memory,guest)&&!Data.TryWriteNPCAsHired(memory,guest,100f,30f))return false;
        memory.LeerDeep("root/Hired/"+guest,true).AddData("wasAssigned","True",true);
        Data.SetJobToFemale(memory,guest,job.Id);
        Data.SetJobLevelAssigned(guest,job.Id,job.Level);
        Data.SetNextJobIncome(guest,job.Id,job.Pay);
        var now=Singleton<TiempoDeJuego>.instance.now;
        Data.SetJobLastDate(guest,job.Id,now);
        Data.SetJobLastDate(job.Id,now);
        Data.SetJobLastDate(memory,guest,now);
        return true;
    }
}
