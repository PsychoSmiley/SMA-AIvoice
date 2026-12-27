using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace StudioVoice;

// UI and saved levels are one-based. The native job manager is zero-based.
internal sealed class JobLevels {
    static readonly string[] hospital={
        "General check-up","Abdominal imaging or clinical breast exam",
        "Mammography or temperature measurement","Digital rectal or vaginal exam",
        "Anoscopy or vaginal wall inspection","Proctoscopy or cervical inspection",
        "Rectoscopy or vaginal fornix inspection","Video rectoscopy or vaginoscopy"
    };
    static string Title(JobCatalog.Job job)=>job.Location switch {
        "hospital" when job.Level<hospital.Length=>hospital[job.Level],
        "spa" when job.Level==0=>"1 client",
        "spa"=>(1+2*job.Level)+" clients",
        _=>"Photo assignment "+(job.Level+1)
    };
    static string PathName=>Path.Combine(Room.Home,"levels.json");
    readonly Dictionary<string,int> preferred=new();
    readonly Dictionary<string,JobCatalog.Job> available=new();
    public JRaw Menu {get;private set;}
    public string Queued {get;private set;}
    string remember;
    public JobLevels(){
        try{
            if(File.Exists(PathName)){
                var values=JsonConvert.DeserializeObject<Dictionary<string,int>>(File.ReadAllText(PathName));
                if(values!=null)foreach(var p in values)
                    if(JobCatalog.ActionFor(p.Key,p.Value)!=null)preferred[p.Key]=p.Value;
            }
        }catch(Exception e){StudioLog.Note("Levels","Ignoring saved selection. "+e.Message);}
    }
    int Preferred(string key)=>preferred.TryGetValue(key,out var n)&&available.ContainsKey(JobCatalog.ActionFor(key,n))?n:1;
    public void Refresh(string guest,bool sandbox){
        if(!JobCatalog.Ready)return;
        var entries=JobCatalog.Choices(guest,sandbox).ToArray();
        available.Clear();
        foreach(var job in entries)available.Add(job.Action,job);
        var menu=entries.GroupBy(j=>j.Location).Select(g=>new{
            key=g.Key,name=g.Key=="hospital"?"Hospital":g.Key=="spa"?"Spa":"Photoshoot",
            preferred=Preferred(g.Key),
            levels=g.Select(j=>new{number=j.Level+1,title=Title(j),rehearsal=j.Rehearsal})
        });
        Menu=new JRaw(JsonConvert.SerializeObject(menu));
    }
    public string Launch(string fallback){
        if(Queued!=null)return Queued;
        if(fallback==null||!available.TryGetValue(fallback,out var entry))return fallback;
        return JobCatalog.ActionFor(entry.Location,Preferred(entry.Location));
    }
    public JobCatalog.Job Resolve(string op){
        var parts=op.Split(':');
        if(parts.Length!=3||parts[0]!="level"||!int.TryParse(parts[2],out int n)||n<1||parts[2]!=n.ToString())return null;
        var action=JobCatalog.ActionFor(parts[1],n);
        return action!=null&&available.TryGetValue(action,out var job)?job:null;
    }
    public void Queue(JobCatalog.Job target){Queued=target.Action;}
    public void QueueLaunch(string route,int level){
        Queued=JobCatalog.ActionFor(route,level);
    }
    public int PreferredLevel(string route)=>preferred.TryGetValue(route,out int n)?n:1;
    public void Cancel(){Queued=remember=null;}
    public void Starting(string action){
        if(action==Queued)remember=Queued;
        Queued=null;
    }
    public void SaveOnArrival(Story story){
        if(remember==null||story.Starting||story.Busy)return;
        var key=story.Location;
        bool matched=remember==JobCatalog.ActionFor(key,story.Level);
        remember=null;
        if(!matched||preferred.TryGetValue(key,out var previous)&&previous==story.Level)return;
        preferred[key]=story.Level;
        try{
            string path=PathName;
            File.WriteAllText(path+".new",JsonConvert.SerializeObject(preferred));
            if(File.Exists(path))File.Replace(path+".new",path,null);else File.Move(path+".new",path);
            StudioLog.Note("Levels","Remembered "+key+" level "+story.Level);
        }catch(Exception e){StudioLog.Note("Levels","Could not save selection. "+e.Message);}
    }
}
