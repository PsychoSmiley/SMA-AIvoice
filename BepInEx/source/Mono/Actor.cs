using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.AI;
using Assets._ReusableScripts.CuchiCuchi.Controllers;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Ai.Interpretadores;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Ai.Navigation;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.ControllerPoses;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Controllers.Interacciones;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.ScenaManagers;
using Assets._ReusableScripts.CuchiCuchi.Ropa;
using Pose=Assets._ReusableScripts.CuchiCuchi.Dependentes.Controllers.Interacciones.InteraccionPrimariaName;
using Secondary=Assets._ReusableScripts.CuchiCuchi.Dependentes.Controllers.Interacciones.InteraccionSegundariaName;
using U=UnityEngine.Object;

namespace StudioVoice;
internal sealed class Actor {
    readonly Room room;
    readonly SeatedFit fit=new();
    readonly FemaleChar body;
    readonly InterpretadorDeFemales info;
    readonly SimpleFemalePoseLoader legs;
    readonly SimpleFemaleNavigation nav;
    readonly InteraccionesBasicasDeFemale poses;
    readonly EmocionesFemeninas emotions;
    float moodAt;
    public float[] Mood=>Cheats.Read(emotions);
    public void SetMood(float[] mood)=>Cheats.Write(emotions,mood);
    readonly Personalidad personality;
    readonly Rig rig;
    readonly SpeechFace speech;
    readonly Alex alex;
    readonly ModelSignals signals;
    Transform mark;
    readonly Dictionary<Interaccion,float> directed=new();
    string DirectedCover=>directed.Keys.FirstOrDefault(x=>x&&x.ejecutandose&&x.name.StartsWith("Tapar"))?.name;
    public bool MirrorReady {get;set;}
    public bool InMirror {get;set;}
    public bool Looking=>MirrorReady&&Time.unscaledTime<lookUntil&&Free&&Vector3.Dot(body.rotacion*Vector3.forward,Vector3.back)>.65f;
    float lookUntil,autoStandAt,standSince;
    bool hadContact,waitForSeparation;
    int resetCount,mirrorCount;
    bool walkAfterStand;
    readonly Dictionary<string,string> labels=new();
    readonly Dictionary<string,Func<string>> run=new();
    readonly Wardrobe wardrobe;
    readonly NativeMenu native;
    public readonly string Id=Guid.NewGuid().ToString("N");
    public readonly string Identity;
    public string Name=>body.nombre;
    public int Age=>(int)info.age;
    float endStep,lastEdit;
    Vector2 step;
    int previous=-1;
    float? original;
    bool ownNav,walking;
    public bool Present=>body&&body.gameObject.activeInHierarchy&&body.isBinded&&body.ID_UnicoString==Identity&&info&&info.age>=18&&info.age<110;
    public float Jaw=>speech?.Degrees??0;
    public object Mouth=>speech?.Report;
    public void Speak(float lip,int viseme)=>speech?.Drive(lip,viseme);
    public Vector3 Eye=>body.worldFirstPersonViewPoint;
    public Quaternion Eyes=>Quaternion.Euler(5+rig.Pitch,body.rotacion.eulerAngles.y+rig.Yaw,0);
    public Vector3 View=>Looking?StudioMirror.Sight(Eye).normalized:body.worldViewDirection;
    public bool Guided=>room.Guided;
    public object Spatial {get;private set;}
    public static Camera SourceCamera(){
        var cam=Camera.main;
        if(cam&&cam.isActiveAndEnabled&&!cam.targetTexture)return cam;
        return Camera.allCameras.Where(c=>c&&c.enabled&&!c.targetTexture&&!c.name.StartsWith("StudioVoice")).OrderByDescending(c=>c.pixelWidth).FirstOrDefault();
    }
    public static Actor Find(Room room){
        if(!room.Entered||room.Story.Busy)return null;
        foreach(var f in U.FindObjectsOfType<FemaleChar>()){
            if(!f.isBinded||f.ID_UnicoString!=room.Guest||!f.isAILoaded||!f.apareienciaFisicaLoaded)continue;
            var age=f.transform.root.GetComponentInChildren<InterpretadorDeFemales>();
            if(!age)continue;
            if(age.age<1)age.ActualizarInfo();
            if(age.age<18||age.age>=110)continue;
            return new Actor(room,f,age);
        }
        return null;
    }
    Actor(Room settings,FemaleChar f,InterpretadorDeFemales age){
        room=settings;body=f;info=age;Identity=f.ID_UnicoString;
        var root=f.transform.root;
        legs=root.GetComponentInChildren<SimpleFemalePoseLoader>();
        nav=root.GetComponentInChildren<SimpleFemaleNavigation>();
        poses=root.GetComponentInChildren<InteraccionesBasicasDeFemale>();
        native=new NativeMenu(root);
        var outfit=root.GetComponentInChildren<IRopaManager>();
        wardrobe=new Wardrobe(outfit);
        emotions=root.GetComponentInChildren<EmocionesFemeninas>();
        personality=root.GetComponentInChildren<Personalidad>();
        rig=new Rig(body);
        if(!Guided)speech=new SpeechFace(body);
        if(Guided)alex=new Alex(body);
        if(room.Lead)signals=new ModelSignals(body,outfit);
        Debug.Log($"StudioVoice bound {body.nombre} age={age.age} poses={poses!=null} walk={legs!=null} nav={nav!=null}");
    }
    bool Free=>Time.timeScale>0&&(!nav||!(nav.isNavigating||nav.isGoingToNavite))&&!Lines.Active;
    bool Standing=>legs&&legs.currentPose==TipoDePose.dePieRigida&&legs.tipoDePose==TipoDePose.dePieRigida&&
        (!poses||poses.ObtenerFirstEjecutandosePrimaria()==null);

    void Add(string id,string label,Func<string> action){labels[id]=label;run[id]=action;}
    void PoseChoice(Pose name,string id,string label){
        if(!poses||!poses.TryObtenerSiEsValida(name,out var motion)||!motion||motion.ejecutandose||!motion.PuedeEjecutarse())return;
        Add(id,label,()=>{
            Halt();
            return motion.Ejecutar(int.MaxValue,-1f,Assets._ReusableScripts.ControllerPrioridadConfig.prioridad,1f,1f,true)
                ?"Pose requested. Check the next state.":"Pose unavailable.";
        });
    }
    void SecondaryChoice(Secondary name,string id,string label){
        if(poses && poses.TryObtenerSiEsValida(name,out var motion)&&motion&&!motion.ejecutandose&&motion.PuedeEjecutarse())
            Add(id,label,()=>{
                if(!motion.Ejecutar(1,6f,Assets._ReusableScripts.ControllerPrioridadConfig.prioridad,1f,1f,true))
                    return "Gesture unavailable.";
                directed[motion]=Time.time;
                rig.ReleaseHand();
                return "Gesture requested.";
            });
    }
    string Move(Vector2 input){
        step=Vector2.ClampMagnitude(input,1);endStep=Time.unscaledTime+.36f;
        return "Step started. Check position.";
    }
    string Approach(){
        var cam=SourceCamera();if(!cam)return "Camera position unknown.";
        var v=Vector3.ProjectOnPlane(cam.transform.position-body.posicion,Vector3.up);
        if(v.magnitude<1.05f)return "Already within conversation distance.";
        var local=Quaternion.Inverse(body.rotacion)*v.normalized;
        return Move(new Vector2(local.x,local.z));
    }
    string ComeOver(float clearance){
        var man=MainChar.current;
        if(!man||!nav)return "Player or navigation unavailable.";
        var delta=Vector3.ProjectOnPlane(man.posicion-body.posicion,Vector3.up);
        if(delta.magnitude<clearance+.2f)return "Already nearby.";
        if(!mark)mark=new GameObject("StudioVoice / approach mark").transform;
        mark.position=man.posicion-delta.normalized*clearance;
        nav.NavToTarget(mark,false,.74f,1f,false,delta.normalized);ownNav=true;
        return "Approach started. Check distance after walking.";
    }
    string CheckMirror(bool walk){
        rig.Center();mirrorCount++;
        lookUntil=Time.unscaledTime+18;
        if(!nav||!Standing)return "Check the current sightline.";
        ownNav=true;
        var target=StudioMirror.StandPoint;
        if(walk&&Vector3.Distance(body.posicion,target)>.4f){
            if(!mark)mark=new GameObject("StudioVoice / approach mark").transform;
            mark.position=target;nav.NavToTarget(mark,false,.74f,1f,false,Vector3.back);
            return "Walking to the mirror.";
        }
        nav.TurnTo(Vector3.back,false);
        return "Turning toward the mirror.";
    }
    public void MirrorKey(){
        if(!MirrorReady||!nav||!legs||signals?.Paired==true)return;
        if(!Standing){ResetPose();walkAfterStand=true;return;}
        Stop();CheckMirror(true);
    }
    void StandNow(){
        poses?.ObtenerFirstEjecutandosePrimaria()?.instancia?.Detener(false);
        legs.SetDefaultPose();legs.UpdatePoseConfig(true);
        standSince=Time.unscaledTime;
        StudioLog.Note("Pose recovery","Standing requested");
    }
    public string ResetPose(){
        if(!Present||!legs)return "Standing unavailable.";
        Lines.Reset();Stop();resetCount++;
        if(signals?.Paired==true){
            waitForSeparation=true;
            StudioLog.Note("Pose recovery","Waiting for separation");
            return "Waiting for separation.";
        }
        if(!Standing)StandNow();
        return "Standing requested.";
    }
    void Recovery(float now){
        if(!legs)return;
        if(signals?.Paired==true){hadContact=true;autoStandAt=0;return;}
        if(hadContact){
            hadContact=false;
            var pose=legs.currentPose.ToString();
            if(room.Lead&&(pose.StartsWith("doggy")||pose.StartsWith("sitGround")||pose.StartsWith("kneel")))
                autoStandAt=now+3.5f;
        }
        if(waitForSeparation||autoStandAt>0&&now>=autoStandAt){
            var mirrorRequested=walkAfterStand;
            if(!Standing)ResetPose();
            else if(mirrorRequested)CheckMirror(true);
            walkAfterStand=mirrorRequested&&standSince!=0;
            autoStandAt=0;waitForSeparation=false;
        }
        if(standSince==0)return;
        if(Standing&&Free&&Eye.y-body.posicion.y>1.2f){
            StudioLog.Note("Pose recovery","Upright and unlocked");standSince=0;
            if(walkAfterStand){walkAfterStand=false;CheckMirror(true);}
        }else if(now-standSince>8){
            StudioLog.Note("Pose recovery","Stand did not complete");standSince=0;walkAfterStand=false;
        }
    }
    void Options(int amount=0){
        foreach(var p in directed.ToArray()){
            var motion=p.Key;float age=Time.time-p.Value;
            if(!motion||age>8f||age>.65f&&!motion.ejecutandose||signals?.CoverCause!=null&&motion.name.StartsWith("Tapar"))
                directed.Remove(motion);
        }
        labels.Clear();run.Clear();wardrobe.Read();
        Add("stop","Hold still",()=>{Lines.Reset();Stop();return "Stopped.";});
        if(native.PaymentOptions(Add,amount))return;
        var travel=room.CanTravel;
        if(room.Story.InJob||travel)room.Story.Choices(Identity,Add);
        if(travel)Locations.Choices(Add);
        if(room.Story.InJob){
            if(Lines.Active){Lines.Actions(labels,run);return;}
            if(room.Story.Location!="photoshoot")return;
        }
        if(legs)Add("resetPose","Return to normal standing pose without changing the outfit",ResetPose);
        if(Guided&&alex!=null)alex.Choices(Add);
        if(Lines.Active){Lines.Actions(labels,run);return;}
        if((!Guided&&!room.Lead&&Lines.Wheel(body.transform.root,labels,run))||!Free)return;
        if(!room.Story.InJob&&!Guided&&!room.Lead&&MainChar.current!=null)Add("greet","Introduce yourself · original greeting",()=>
            Assets.__ICharacterConversador_EXT.TrySerConversarzado(body.self,MainChar.current,"Escenas/Oficina/Hello/inicio")?"Greeting started.":"Unable to start a greeting now.");
        if(legs&&!Standing)Add("stand","Stand up",ResetPose);
        if(MirrorReady&&Standing&&nav){
            Add("goMirror","Walk to the dressing mirror and face it",()=>CheckMirror(true));
            Add("lookMirror","Turn to inspect your reflection",()=>CheckMirror(false));
        }
        if(Standing&&endStep==0){
            Add("stepLeft","One step left",()=>Move(Vector2.left));
            Add("stepRight","One step right",()=>Move(Vector2.right));
            Add("stepForward","One step forward",()=>Move(Vector2.up));
            Add("stepBack","One step back",()=>Move(Vector2.down));
            Add("approach","One step toward the photographer",Approach);
            if(room.Lead&&nav&&MainChar.current){
                Add("comeOver","Walk over to the player and face him",()=>ComeOver(1.14f));
                Add("comeClose","Step within arm's reach and face him",()=>ComeOver(.52f));
            }
            if(nav){
                void Turn(string id,string label,float degrees)=>Add(id,label,()=>{
                    nav.TurnTo(Quaternion.AngleAxis(degrees,Vector3.up)*body.rotacion*Vector3.forward,false);
                    ownNav=true;return "Turn requested.";
                });
                Turn("turnLeft","Turn left", -30);Turn("turnRight","Turn right",30);Turn("turnAround","Turn around",175);
                if(Singleton<GoToScenaManager>.IsInScene){
                    var mgr=Singleton<GoToScenaManager>.instance;
                    foreach(var mark in mgr.registrados.Where(x=>x!=null&&x.isValid&&x.transform&&x.transform.gameObject.activeInHierarchy)){
                        var name=mark.Id;
                        if(name.IndexOf("player",StringComparison.OrdinalIgnoreCase)>=0||name.IndexOf("male_",StringComparison.OrdinalIgnoreCase)==0)continue;
                        Add("mark_"+name,"Walk to "+name.Replace("_GoTo","").Replace("_"," "),()=>{
                            mgr.NavTo(nav,false,mark,.8f,1f,false);ownNav=true;return "Walking to "+name;
                        });
                    }
                }
            }
        }
        PoseChoice(Pose.sitOnGround,"sitOnGround","Sit on the floor");
        if(!run.ContainsKey("sitOnGround"))PoseChoice(Pose.sentarseEnSuelo,"sitOnGround","Sit on the floor");
        PoseChoice(Pose.kneel,"kneel","Kneel");
        PoseChoice(Pose.layOnGround,"layOnGround","Lie on the floor");
        PoseChoice(Pose.forwardBend,"forwardBend","Bend forward");
        PoseChoice(Pose.inclinarHaciaAdelanteDePieSacandoCola,"lean","Lean forward");
        PoseChoice(Pose.doggyA,"doggyA","On all fours");
        SecondaryChoice(Secondary.cruzarBrazos,"crossArms","Cross your arms");
        SecondaryChoice(Secondary.descanzarManoDerechaEnVientre,"handWaist","Rest right hand on waist");
        SecondaryChoice(Secondary.taparSenosConManoIzquierda,"coverChestL","Cover chest with left hand");
        SecondaryChoice(Secondary.taparSenosConManoDerecha,"coverChestR","Cover chest with right hand");
        SecondaryChoice(Secondary.taparColaConManoIzquierda,"coverRearL","Cover backside with left hand");
        SecondaryChoice(Secondary.taparColaConManoDerecha,"coverRearR","Cover backside with right hand");
        SecondaryChoice(Secondary.taparVagConManoIzquierda,"coverFrontL","Cover crotch with left hand");
        SecondaryChoice(Secondary.taparVagConManoDerecha,"coverFrontR","Cover crotch with right hand");
        SecondaryChoice(Secondary.mirarAtrasAbajoIzquierda,"overShoulderL","Look over left shoulder");
        SecondaryChoice(Secondary.mirarAtrasAbajoDerecha,"overShoulderR","Look over right shoulder");
        if(directed.Count>0||rig.Gesturing)
            Add("releasePose","Relax directed arm gestures",()=>{ReleaseDirected();return "Release requested.";});
        wardrobe.Choices(Add);
        if(!Guided&&!room.Lead)native.Choices(Add);
        rig.Choices(Add);
    }
    public string Execute(string action,bool requireShoes,int raise,int pull,int twist,int amount=0){
        if(!Present)return "Guest changed.";
        Options(amount);
        if(requireShoes&&!wardrobe.Has("Shoes"))return "No verified shoes.";
        if(!run.TryGetValue(action,out var execute))return "No longer available.";
        if((action.StartsWith("look")&&action!="lookMirror")||action.StartsWith("step")||action.StartsWith("turn")||
           action.StartsWith("mark_")||action=="center"||action=="comeOver"||action=="comeClose"||action=="approach")lookUntil=0;
        autoStandAt=0;
        if(alex!=null&&alex.Active&&!action.StartsWith("alex"))alex.Stop();
        if(action=="alexOral"||action=="alexPartner"){
            bool oral=action=="alexOral";
            string pose=oral?"sitOnGround":"doggyA";
            if(!oral&&(wardrobe.Has("Underwear")||alex.ClothingBlocked))return "Wardrobe blocks this interaction. No action was started.";
            bool ready=legs&&legs.currentPose.ToString().StartsWith(oral?"sitGround":"doggy",StringComparison.OrdinalIgnoreCase);
            rig.Center();
            if(!ready){
                if(!run.TryGetValue(pose,out var prepare))return "Required pose not available.";
                var setup=prepare();
                if(!setup.StartsWith("Pose requested",StringComparison.Ordinal))return setup;
            }
        }
        rig.SetOffsets(raise,pull,twist);
        return execute();
    }
    public bool Matches(string action,string spaTurn,int amountRevision){
        if(action.StartsWith("spa",StringComparison.Ordinal)&&room.Story.SpaTurn!=spaTurn)return false;
        if((action=="gameAmount"||action=="cancelAmount")&&(native.Revision==0||amountRevision!=native.Revision))return false;
        if(Story.Travel(action)&&native.Question!=null)return false;
        return true;
    }
    public object State(){
        Options();
        var tags=new List<string>();var p=personality;
        if(p){if(p.amable)tags.Add("warm");if(p.timido)tags.Add("shy");if(p.extrovertido)tags.Add("outgoing");if(p.grosero)tags.Add("blunt");if(p.optimista)tags.Add("optimistic");}
        var poseName=legs?legs.currentPose.ToString():"standing";
        fit.Update(body,room.Story.Location=="hospital",poseName);
        var m=emotions;
        var secondary=poses?poses.interaccionesSegundarias.Where(x=>x.instancia&&x.instancia.ejecutandose).Select(x=>x.instancia.name).ToArray():Array.Empty<string>();
        signals?.KeepCause(secondary.Any(x=>x.StartsWith("Tapar")));
        return new{id=Id,spaTurn=room.Story.SpaTurn,office=Locations.Office,location=room.Story.Location,stage=room.Story.Stage,story=room.Story.Native,goals=room.Story.Goals(),directedCover=DirectedCover,coverCause=signals?.CoverCause,localIdentity=Identity,name=body.nombre,age=info.age,traits=string.Join(", ",tags),
            mood=m?$"joy {m.alegria?.value.value:F0}, fear {m.fear?.value.value:F0}, anger {m.rage?.value.value:F0}, boredom {m.boredom?.value.value:F0}":"",
            consent=m?.consentToHero?.value.value,strict=room.Strict,guided=Guided,lead=room.Lead,proactive=room.Lead,proximity=signals?.State,mono=true,
            mirror=MirrorReady?new{count=mirrorCount,looking=Looking,inView=InMirror,position="wall behind the photographer at spawn"}:null,
            recovery=new{count=resetCount,waiting=waitForSeparation,returning=standSince>0},
            alex=alex?.Report,secondary,
            clothes=wardrobe.Visible,wardrobeReady=wardrobe.Ready,shoes=wardrobe.Has("Shoes"),top=wardrobe.Has("Top"),
            pose=poseName,movementLocked=!Standing||!Free,
            position=new[]{body.posicion.x,body.posicion.z},heading=body.rotacion.eulerAngles.y,face=rig.Face,hand=rig.Hand,
            yaw=rig.Yaw,pitch=rig.Pitch,actions=labels.Keys.ToArray(),choices=labels,line=Lines.State,amount=native.Question,restriction=""};
    }
    public void InputModel(Vector2 axis,Vector2 look,int turn,bool center){
        if(!Guided)return;
        if(axis.sqrMagnitude>.1f||turn!=0)alex?.Stop();
        if(center)rig.Center();
        if(look.sqrMagnitude>.0001f)rig.Look(look.x*2.4f,look.y*2.4f);
        if(turn!=0){
            Halt();
            var id=turn<0?"turnLeft":"turnRight";
            StudioLog.Note("turn",id+" · "+Execute(id,false,0,0,0));return;
        }
        bool moving=axis.sqrMagnitude>.1f;
        if(!moving){
            if(walking)Halt();
            return;
        }
        if(!Free||!Standing){if(walking)Halt();return;}
        if(!walking||axis!=step)StudioLog.Note("walk",axis.ToString());
        walking=true;Move(axis);
    }
    public void Update(){
        rig.Restore();alex?.Restore();
        if(!Present)return;
        Recovery(Time.unscaledTime);
        var consent=emotions?.consentToHero;
        if(consent&&Time.unscaledTime>lastEdit+.5f){
            if(room.Consent>=0){
                original??=consent.value.value;
                if(previous!=room.Consent||Math.Abs(consent.value.value-room.Consent)>.9f)consent.SetValueNextUpdate(room.Consent);
            }else if(previous>=0&&original.HasValue){consent.SetValueNextUpdate(original.Value);original=null;}
            previous=room.Consent;lastEdit=Time.unscaledTime;
        }
        if(room.HeldMood!=null&&Time.unscaledTime>moodAt){moodAt=Time.unscaledTime+.4f;Cheats.Write(emotions,room.HeldMood);}
        if(endStep==0)return;
        if(Time.unscaledTime>=endStep||!Free||!Standing){Halt();return;}
        legs.Strafe(step.x,step.y,.65f);
    }
    public void Late(){
        rig.Draw(Looking?StudioMirror.Sight(Eye).normalized:null);
        alex?.Tick();signals?.Observe();
        var cam=SourceCamera();if(!cam)return;
        var delta=Eye-cam.transform.position;
        var local=Quaternion.Inverse(cam.transform.rotation)*delta;
        Spatial=Guided?null:new{x=local.x,z=local.z,distance=delta.magnitude,facing=Vector3.Dot(View.normalized,-delta.normalized)};
    }
    public void Inspect(Camera c)=>rig.Inspect(c,Looking&&InMirror&&!Guided);
    void Halt(){if(legs&&endStep!=0)legs.StopMoving();if(walking)StudioLog.Note("walk","released");walking=false;endStep=0;}
    void ReleaseDirected(){
        rig.ReleaseHand();
        foreach(var p in directed)if(p.Key&&p.Key.ejecutandose&&Time.time-p.Value<=8&&
            !(signals?.CoverCause!=null&&p.Key.name.StartsWith("Tapar")))p.Key.Detener(false);
        directed.Clear();
    }
    public void Stop(){room.Story.Cancel();ReleaseDirected();speech?.Release();lookUntil=standSince=autoStandAt=0;waitForSeparation=hadContact=walkAfterStand=false;alex?.Stop();native.Cancel();Halt();if(ownNav&&nav&&(nav.isNavigating||nav.isGoingToNavite))nav.Interrupt();ownNav=false;rig.Reset();}
    public void Leave(){fit.Clear();signals?.Detach();if(mark)U.Destroy(mark.gameObject);mark=null;Lines.Reset();Stop();alex?.Leave();if(original.HasValue&&body&&emotions&&emotions.consentToHero)emotions.consentToHero.SetValueNextUpdate(original.Value);}
}
