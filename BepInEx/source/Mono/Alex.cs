using System;
using System.Collections.Generic;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.ControllerPoses;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Controllers.Interacciones;
using UnityEngine;
using UnityEngine.AI;
using Assets;
using Assets.TValle.BeachGirl.Runtime;
using Assets._ReusableScripts.CuchiCuchi.Characters.Controladores.ControlladoresDeColoDePrioridad;
using Assets.Base.RootMotion.BeachGirl.Runtime.Controllers.SexoAt;
using Assets.Base.RootMotion.BeachGirl.Runtime.Controllers.AutoSex;
using Assets._ReusableScripts;
using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.Controllers;
using Assets._ReusableScripts.CuchiCuchi.Ropa;
using Assets._ReusableScripts.CuchiCuchi.LabiosMale;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Controllers;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using com.ootii.Actors;
using MaleLips=Assets.TValle.BeachGirl.Characters.Male.Runtime.Controllers.UserControllerLabiosMale;

namespace StudioVoice;

// Feed only the photographer's emulated axes. The player's input stays with the model.
internal sealed class Alex {
    readonly FemaleChar player;
    readonly Character man;
    readonly SimpleFemalePoseLoader poses;
    readonly InteraccionController interactions;
    bool HandBusy=>interactions&&interactions.isActiveAndEnabled&&
        interactions.InteractuandoEnLayers(RootMotion.FinalIK.FullBodyBipedEffector.RightHand,IKLayerFlag.todos);
    readonly List<(string id,PiezaDeRopaBase piece)> hidden=new();
    bool oldKiss,oldClose;
    float oldWeight;
    PlayerInputProxy proxy;
    readonly ActorController motor;
    readonly IRopaManager outfit,modelOutfit;
    readonly HolesControllersCollection areas;
    readonly Penis sensor;
    readonly PelvisMovementController hips;
    readonly MaleLips mouth;
    readonly Animator playerAnim,manAnim;
    readonly AnimatorCullingMode playerCulling,manCulling;
    readonly OralAtController oral;
    readonly SexoAtController partner;
    readonly ControlladorDeAutoSexV2 nativePair;
    readonly ControladorDeGestosDeBoca expression;
    readonly ControladorDeLabiosMale lips;
    ModificadorDeFloat x,z;
    Vector3 destination,via;
    Vector3[] route=Array.Empty<Vector3>();
    int corner;
    float began,settled,engaged,nearest,progressAt;
    bool waypoint,ownsHips,ownsLips,pairedController,repositioned;
    string action,phase="idle",outcome;
    int serial;
    float gap,total,lastHit,nextAim;
    static Vector3 Flat(Vector3 v)=>new(v.x,0,v.z);
    static float Now=>Time.unscaledTime;
    public bool Active=>action!=null;
    public bool Paired=>action=="alexOral"||action=="alexPartner";
    public bool Kissing=>action=="alexKissFace";
    static bool Valid(IRopaManager wear)=>wear!=null&&!(wear is UnityEngine.Object obj&&!obj)&&!wear.isLoadingConjunto;
    public bool ClothingBlocked=>!Valid(modelOutfit)||modelOutfit.Cubriendo(RopaCubre.vaginaHole);
    public object Report=>!man?null:new {action,phase,outcome,serial,x=Mathf.Round(man.posicion.x*100)/100,z=Mathf.Round(man.posicion.z*100)/100,
        heading=Mathf.Round(man.rotacion.eulerAngles.y),distance=Mathf.Round(Flat(man.posicion-player.posicion).magnitude*100)/100,
        gap=Mathf.Round(gap*1000)/1000,measuredSeconds=Mathf.Round(total*100)/100,contact=phase=="contact"&&Now-lastHit<.1f};
    public Alex(FemaleChar f){
        player=f;man=MainChar.current;if(!man)return;
        poses=f.transform.root.GetComponentInChildren<SimpleFemalePoseLoader>();
        playerAnim=f.bodyAnimator;manAnim=(man as AnimatorCharacter)?.bodyAnimator;
        if(playerAnim){playerCulling=playerAnim.cullingMode;playerAnim.cullingMode=AnimatorCullingMode.AlwaysAnimate;}
        if(manAnim){manCulling=manAnim.cullingMode;manAnim.cullingMode=AnimatorCullingMode.AlwaysAnimate;}
        var root=man.transform.root;
        motor=root.GetComponentInChildren<ActorController>();
        interactions=root.GetComponentInChildren<InteraccionController>();
        outfit=root.GetComponentInChildren<IRopaManager>();
        modelOutfit=f.transform.root.GetComponentInChildren<IRopaManager>();
        sensor=root.GetComponentInChildren<Penis>(true);
        expression=f.transform.root.GetComponentInChildren<ControladorDeGestosDeBoca>();
        nativePair=f.transform.root.GetComponentInChildren<ControlladorDeAutoSexV2>();
        partner=f.transform.root.GetComponentInChildren<SexoAtController>();
        oral=f.transform.root.GetComponentInChildren<OralAtController>();
        areas=f.transform.root.GetComponentInChildren<HolesControllersCollection>();
        hips=root.GetComponentInChildren<PelvisMovementController>();
        lips=root.GetComponentInChildren<ControladorDeLabiosMale>();
        mouth=root.GetComponentInChildren<MaleLips>();
    }
    public void Choices(Action<string,string,Func<string>> add){
        if(Active){add("alexStop","Alex stops his current movement",()=>{Stop();return "Alex stopped.";});return;}
        if(!man||man!=MainChar.current||!motor||!Singleton<PlayerInputProxy>.IsInScene||Time.timeScale<=0||hidden.Count>0)return;
        void Bind(string key,string label)=>add(key,"Alex "+label,()=>Start(key));
        Bind("alexNear","walks closer to the player");
        Bind("alexBack","steps away from the player");
        Bind("alexLeft","walks around to his left");
        Bind("alexRight","walks around to his right");
        Bind("alexFace","faces the player");
        if(mouth&&lips)Bind("alexKissFace","comes closer for a cheek kiss");
        if(manAnim&&manAnim.isHuman&&!HandBusy)Bind("alexCaressFace","comes closer and reaches for the cheek");
        if(poses&&hips&&sensor&&Valid(outfit)&&areas&&!sensor.isPenetrating){
            if(areas.bocaController&&areas.bocaController.hole)Bind("alexOral","joins the requested oral interaction using the game's contact controller");
            if(areas.vagController&&areas.vagController.holeController?.hole&&!ClothingBlocked)Bind("alexPartner","joins the requested partnered sex interaction using the game's contact controller");
        }
    }
    void Phase(string next,string reason=null){
        if(next==phase&&reason==outcome)return;
        phase=next;outcome=reason;serial++;
        StudioLog.Note("Alex",action+" "+next+" "+reason);
    }
    string Start(string key){
        if(Active||!player||!man||man!=MainChar.current)return "Actor changed.";
        if(hidden.Count>0)return "Wait for contact to end.";
        if(key=="alexPartner"&&ClothingBlocked)
            return "The current outfit blocks this action. Ask before changing it.";
        began=progressAt=Now;nearest=100;gap=settled=engaged=total=lastHit=0;repositioned=pairedController=waypoint=false;
        nextAim=0;
        var at=player.posicion;
        var offset=Flat(man.posicion-at);
        var outward=offset.sqrMagnitude>.04f?offset.normalized:-Flat(man.rotacion*Vector3.forward).normalized;
        var distance=offset.magnitude;
        switch(key){
            case "alexFace":destination=man.posicion;break;
            case "alexBack":destination=man.posicion+outward*1.1f;break;
            case "alexLeft":case "alexRight":
                destination=at+Quaternion.AngleAxis(key=="alexLeft"?44:-44,Vector3.up)*outward*Mathf.Clamp(distance,1.3f,2.1f);break;
            case "alexNear":destination=distance<=.85f?man.posicion:at+outward*Mathf.Clamp(distance-.9f,.85f,1.22f);break;
            default:
                var front=Flat(player.rotacion*Vector3.forward).normalized;
                var side=key=="alexPartner"?-front:front;
                if(Vector3.Dot(outward,side)<-.1f){
                    via=at+Vector3.Cross(Vector3.up,front)*1.12f;waypoint=true;
                }
                destination=at+side*.85f;break;
        }
        var first=waypoint?via:destination;
        route=Array.Empty<Vector3>();corner=0;
        var path=new NavMeshPath();
        if(Flat(first-man.posicion).magnitude>2.65f&&NavMesh.SamplePosition(man.posicion,out var start,1.2f,-1)&&NavMesh.SamplePosition(first,out var end,1.2f,-1)
            &&NavMesh.CalculatePath(start.position,end.position,-1,path)&&path.status==NavMeshPathStatus.PathComplete){
            route=path.corners;corner=1;
            StudioLog.Note("Alex path",string.Join(" ",Array.ConvertAll(route,v=>v.ToString())));
        }
        // Acquire the axes only once path setup has succeeded.
        proxy=Singleton<PlayerInputProxy>.instance;
        var em=proxy.emulables;
        try{
            x=em.xValorPromedio.ObtenerModificadorNotNull(motor);
            z=em.zValorPromedio.ObtenerModificadorNotNull(motor);
            Input(Vector3.zero);
        }catch{
            ReleaseInput();throw;
        }
        action=key;
        Phase("approaching");
        return "Alex started moving. Wait for the measured outcome.";
    }
    void ReleaseInput(){
        var horizontal=x;var vertical=z;
        x=z=null;proxy=null;
        try{horizontal?.TryRemoverDeOwner();}
        finally{vertical?.TryRemoverDeOwner();}
    }
    void Input(Vector3 world){
        var local=Quaternion.Inverse(man.rotacion)*world;
        x.valor.valor=Mathf.Clamp(local.x,-.94f,.94f);
        z.valor.valor=Mathf.Clamp(local.z,-.94f,.94f);
    }
    void Aim(Vector3 toward){
        var f=Flat(toward-man.posicion);
        if(f.sqrMagnitude>.001f&&Vector3.Angle(man.rotacion*Vector3.forward,f)>.8f)
            motor.SetRotation(Quaternion.RotateTowards(man.rotacion,Quaternion.LookRotation(f),Time.deltaTime*130));
    }
    bool Walk(Vector3 to,Vector3 toward,float radius){
        Aim(toward);
        var v=Flat(to-man.posicion);float d=v.magnitude;
        if(d<=radius){Input(Vector3.zero);return true;}
        if(d+.02f<nearest){nearest=d;progressAt=Now;}
        if(Now-progressAt>2.3f&&Paired&&d<.076f){Input(Vector3.zero);return true;}
        if(Now-progressAt>2.3f){Finish("blocked","Walking path blocked");return false;}
        // Strafe animation has a dead zone at walking speed. Settle the
        // final centimetres through the same collision-aware actor motor.
        if(d<.32f){
            Input(Vector3.zero);
            motor.Move(Vector3.ClampMagnitude(v,.4f*Time.deltaTime));
            return false;
        }
        var speed=Mathf.Clamp((d-radius)*2.1f,.6f,.96f);
        Input(v.normalized*speed);
        return false;
    }
    public void Tick(){
        if(!Active){RestoreOutfit();return;}
        try{Advance();}
        catch(Exception e){
            Finish("blocked","Movement interrupted");
            StudioLog.Note("Alex error",e.GetType().Name+" "+e.Message);
        }
    }
    void Advance(){
        if(!man||man!=MainChar.current||!player||!motor||!proxy||!Singleton<PlayerInputProxy>.IsInScene||
           proxy!=Singleton<PlayerInputProxy>.instance||Time.timeScale<=0||Now-began>45||
           (engaged==0&&settled==0&&Now-began>(repositioned?33:20))){
            Finish("blocked","Movement cancelled or timed out");return;
        }
        if(Paired){
            if(!poses||!hips||!areas||!sensor||!Valid(outfit)||action=="alexPartner"&&ClothingBlocked){
                Finish("blocked","Setup no longer available");return;
            }
            var pose=poses.currentPose.ToString();
            if(!pose.StartsWith(action=="alexOral"?"sitGround":"doggy",StringComparison.OrdinalIgnoreCase)){
                Input(Vector3.zero);
                if(settled>0||Now-began>6f)Finish("blocked","Required pose not confirmed");
                return;
            }
        }
        if(corner<route.Length-1){
            var next=route[corner];
            if(Walk(next,next,.18f)){corner++;nearest=100;progressAt=Now;}
            return;
        }
        if(waypoint){
            if(Walk(via,player.posicion,.15f)){waypoint=false;nearest=100;progressAt=Now;}
            return;
        }
        bool close=Kissing||Paired||action=="alexCaressFace";
        if(!close){
            if(Walk(destination,player.posicion,.14f)){
                var toward=Flat(player.posicion-man.posicion);
                if(toward.sqrMagnitude<.001f||Vector3.Angle(Flat(man.rotacion*Vector3.forward),toward)>9){
                    settled=0;
                    if(Now-progressAt>3f)Finish("blocked","Could not face the player");
                    return;
                }
                if(settled==0)settled=Now;
                if(Now-settled>.42f)Finish("done",action=="alexFace"?"Facing the player":"Reached mark");
            }else settled=0;
            return;
        }
        if(Now-began<(Paired?1.8f:.45f))return;
        if(Paired){Partner();return;}
        var cheek=player.worldHeadPosition+player.rotacion*new Vector3(-.055f,.015f,.085f);
        var direction=Flat(player.rotacion*Vector3.forward).normalized;
        var goal=cheek+direction*(Kissing?.21f:.42f);
        if(!Walk(goal,cheek,.065f))return;
        if(settled==0){settled=Now;Phase("reaching");}
        if(Kissing){
            if(!mouth||!lips||!lips.labiosSurface){Finish("blocked","Missing face target");return;}
            if(!ownsLips){
                oldWeight=mouth.kissingEnabledW;oldKiss=lips.kissing;oldClose=lips.cerrando;ownsLips=true;
            }
            mouth.kissingEnabledW=1;lips.kissing=true;lips.cerrando=true;
            gap=Vector3.Distance(lips.labiosSurface.position,cheek);
            if(lips.kissingAndOnSkin&&gap<.24f)Contact();
        }else Reach(cheek);
        if(!Active)return;
        if(engaged>0&&(Now-lastHit>.2f||Now-engaged>1.3f))Finish("done","Contact measured");
        else if(engaged==0&&Now-settled>3)Finish("blocked","Out of reach");
    }
    void Contact(){
        lastHit=Now;
        if(!Paired)total+=Mathf.Min(Time.deltaTime,.06f);
        if(engaged==0){engaged=Now;Phase("contact");}
    }
    void Partner(){
        var target=action=="alexOral"?areas.bocaController?.hole:areas.vagController?.holeController?.hole;
        if(!target||!target.entrada||!sensor.tipPhysics){Finish("blocked","Missing game target");return;}
        var point=target.entrada.position;
        var outward=Flat(player.rotacion*Vector3.forward).normalized*(action=="alexOral"?1:-1);
        // Use the player's floor reference for navigation. The moving target
        // belongs to the IK solver and must not also steer the walking controller.
        var goal=player.posicion+outward*.73f;
        if(action=="alexPartner"){
            // Stand a little off centre so both character colliders can settle.
            goal=player.posicion+outward*(repositioned?-.048f:.068f)-Vector3.Cross(Vector3.up,outward)*.046f;
        }
        if(settled==0){
            if(repositioned&&Now-progressAt<.6f)return;
            if(!Walk(goal,man.posicion-outward,action=="alexOral"?.032f:.025f))return;
            if(Flat(man.posicion-goal).magnitude>.08f)return;
            if(Vector3.Angle(Flat(man.rotacion*Vector3.forward),-outward)>12f){Aim(man.posicion-outward);return;}
            settled=Now;ownsHips=true;
            if(outfit.Cubriendo(RopaCubre.pene)){
                // Snapshot only visible pieces. Restore by identity if the same outfit remains.
                var ids=new List<string>();
                outfit.CantidadPiezasCubriendo(RopaCubre.pene,true,ids);
                foreach(var id in ids){
                    if(!outfit.piezasPuestasPorId.TryGetValue(id,out var piece)||!piece)continue;
                    if(outfit.OcultarPieza(id,true,null))hidden.Add((id,piece));
                }
                if(outfit.Cubriendo(RopaCubre.pene)){Finish("blocked","Outfit still blocks contact");return;}
            }
            Phase("aligning");
        }
        if(Now-settled<.45f)return;
        if(Flat(man.posicion-goal).magnitude>.14f&&engaged==0){
            hips.Control(Vector3.zero);settled=0;progressAt=Now;nearest=100;Phase("approaching");return;
        }
        if(sensor.IsBlocked()){Finish("blocked","Game reports blocked contact");return;}
        Aim(man.posicion-outward);
        if(!target.canBePenetrated){Finish("blocked","Native target unavailable");return;}
        var delta=point-sensor.tipPhysics.position;
        if(oral&&action=="alexOral"&&Now>=nextAim){
            nextAim=Now+.5f;
            if(expression&&engaged==0)expression.Gestuar(TiposDeGestosDeBoca.deseoOralNormal,1,100,ControllerPrioridadConfig.prioridad,.8f,false,()=>action=="alexOral");
            oral.BocaHacia(hips.effectorTransform,Vector3.zero,sensor.tipPhysics,Vector3.zero,.055f,.95f,.5f,Vector3.zero,
                LookAtControllerV2.LookAtType.fijamente,true,1f,1f,100,.7f,ControllerPrioridadConfig.prioridad,_=>action=="alexOral");
        }
        if(partner&&action=="alexPartner"&&Now>=nextAim&&gap>.1f&&Now-settled>7f){
            nextAim=Now+.5f;
            partner.HoleHacia(hips.effectorTransform,Vector3.zero,sensor.tipPhysics,Vector3.zero,FemalePenetracionTipo.vag,
                .85f,.5f,Vector3.zero,LookAtControllerV2.LookAtType.fijamente,true,1f,1f,100,.7f,ControllerPrioridadConfig.prioridad,_=>action=="alexPartner");
        }
        gap=delta.magnitude;
        bool hit=sensor.IsPenetratingHole(out var actual);
        if(hit&&actual!=target){Finish("blocked","Different contact target");return;}
        if(!hit&&engaged==0&&Now-lastHit>.1f)total=0;
        if(hit){
            lastHit=Now;total+=Mathf.Min(Time.deltaTime,.06f);
            if(!pairedController&&nativePair&&target.isPenetrated&&action=="alexPartner"&&total>=.35f){
                int ticket=serial;
                pairedController=nativePair.DoAutoSex(_=>action=="alexPartner"&&serial<=ticket+1&&sensor&&sensor.TryGetPenetratingHole()==target,
                    .55f,ParteDelCuerpoHumano.vag,ParteQuePuedeEstimular.pene,100,ControllerPrioridadConfig.prioridad,7);
                if(pairedController)StudioLog.Note("Alex","Native pair controller active");
            }
            if(total>=.35f)Contact();
        }
        // Allow one bounded alignment correction while both game targets remain
        // available. A stop, manual movement, or target change cancels it.
        if(action=="alexPartner"&&!repositioned&&!hit&&engaged==0&&Now-settled>8.5f){
            hips.Control(Vector3.zero);
            repositioned=true;pairedController=false;settled=0;progressAt=Now;nearest=100;
            Phase("repositioning");return;
        }
        if(engaged>0&&(Now-lastHit>2.5f||Now-engaged>7)){
            Finish("done","Native contact ended after "+total.ToString("F2")+" seconds measured");return;
        }
        if(engaged==0&&(Now-settled>13||gap>.95f)){Finish("blocked","No sustained contact detected");return;}
        if(hit&&sensor.penetratingWorldLength>.055f)return;
        var alignment=delta-target.worldOutHoleDirection*Mathf.Lerp(.058f,0,Mathf.InverseLerp(.04f,.11f,gap));
        if(hit)alignment=-target.worldOutHoleDirection*.048f;
        var offset=Quaternion.Inverse(man.rotacion)*alignment;
        if(!hit&&action=="alexPartner"){
            var t=Now-settled;
            var correction=Quaternion.Inverse(man.rotacion)*delta;
            if(t<6&&!repositioned){
                offset=correction-Quaternion.Inverse(man.rotacion)*target.worldOutHoleDirection*Mathf.Lerp(.046f,0,Mathf.InverseLerp(.045f,.115f,gap));
            }else if(t<6.7f&&engaged==0)offset.z=-.12f;
            else if(gap<.065f&&engaged==0)offset.y=correction.y+.012f;
        }
        // Respect the delayed response of the physics rig, including when FPS changes.
        var desired=hips.currentLocalTarget+offset*Mathf.Min(.25f,Time.deltaTime*(action=="alexOral"?3.8f:9f));
        desired.x=Mathf.Clamp(desired.x,hips.xRange.MinLimited(),hips.xRange.MaxLimited());
        desired.y=Mathf.Clamp(desired.y,hips.yRange.MinLimited(),hips.yRange.MaxLimited());
        desired.z=Mathf.Clamp(desired.z,hips.zRange.MinLimited(),hips.zRange.MaxLimited());
        hips.Control(Vector3.MoveTowards(hips.currentLocalTarget,desired,Time.deltaTime*(action=="alexOral"?.19f:.32f)));
    }
    Transform upper,lower,hand,finger;
    Quaternion u,l,h;
    bool arm;
    public void Restore(){
        if(arm){
            if(upper)upper.localRotation=u;
            if(lower)lower.localRotation=l;
            if(hand)hand.localRotation=h;
        }
        arm=false;
    }
    void Reach(Vector3 cheek){
        var a=((AnimatorCharacter)man).bodyAnimator;
        if(!a||!a.isHuman||HandBusy){Finish("blocked","Arm rig unavailable");return;}
        if(!upper||!lower||!hand){
            upper=a.GetBoneTransform(HumanBodyBones.RightUpperArm);
            lower=a.GetBoneTransform(HumanBodyBones.RightLowerArm);
            hand=a.GetBoneTransform(HumanBodyBones.RightHand);
            finger=a.GetBoneTransform(HumanBodyBones.RightMiddleIntermediate);
        }
        if(!upper||!lower||!hand)return;
        arm=true;u=upper.localRotation;l=lower.localRotation;h=hand.localRotation;
        var axis=(cheek-upper.position).normalized;
        var wrist=cheek-axis*(finger?Vector3.Distance(finger.position,hand.position):0);
        var to=wrist-upper.position;
        float len=(lower.position-upper.position).magnitude,fore=(hand.position-lower.position).magnitude;
        float d=Mathf.Clamp(to.magnitude,.01f,len+fore-.001f);
        float along=(len*len-fore*fore+d*d)/(2*d);
        var bend=Vector3.ProjectOnPlane(man.rotacion*new Vector3(.7f,-1,0),to).normalized;
        var elbow=to.normalized*along+bend*Mathf.Sqrt(Mathf.Max(0,len*len-along*along));
        var w=Mathf.SmoothStep(0,1,(Now-settled)/.7f);
        upper.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(lower.position-upper.position,elbow),w)*upper.rotation;
        lower.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(hand.position-lower.position,wrist-lower.position),w)*lower.rotation;
        if(finger)hand.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(finger.position-hand.position,axis),w)*hand.rotation;
        gap=Vector3.Distance(finger?finger.position:hand.position,cheek);
        if(gap<.055f)Contact();
    }
    void RestoreOutfit(bool leaving=false){
        if(hidden.Count==0||!Valid(outfit)||!leaving&&sensor&&sensor.isPenetrating)return;
        foreach(var (id,piece) in hidden){
            if(piece&&outfit.piezasPuestasPorId.TryGetValue(id,out var current)&&current==piece&&!outfit.Usando(id,true))
                outfit.OcultarPieza(id,false,null);
        }
        hidden.Clear();
    }
    public void Leave(){
        try{Stop();RestoreOutfit(true);}
        finally{
            Restore();
            if(playerAnim)playerAnim.cullingMode=playerCulling;
            if(manAnim)manAnim.cullingMode=manCulling;
        }
    }
    public void Stop(){if(Active)Finish("stopped","Stopped");}
    void Finish(string next,string reason){
        Restore();
        Phase(next,reason);action=null;
        ReleaseInput();
        if(ownsLips&&mouth)mouth.kissingEnabledW=oldWeight;
        if(ownsLips&&lips){lips.kissing=oldKiss;lips.cerrando=oldClose;}
        if(ownsHips&&hips)hips.Control(Vector3.zero);
        ownsLips=ownsHips=false;
        RestoreOutfit();
    }
}
