using UnityEngine;
using System.Collections.Generic;
using HarmonyLib;
using Assets._ReusableScripts.CuchiCuchi.AI;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Ai.Reactores.Interacciones;
using Assets._ReusableScripts.CuchiCuchi.Skins;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using Assets._ReusableScripts;
using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.Controllers;
using Assets._ReusableScripts.CuchiCuchi.LabiosMale;
using Assets._ReusableScripts.CuchiCuchi.Ropa;

namespace StudioVoice;

// Read-only observations. The player's camera, hands, wardrobe and locomotion stay native.
internal sealed class ModelSignals {
    readonly FemaleChar woman;
    readonly HolesControllersCollection areas;
    readonly IRopaManager clothes;
    readonly List<(HitSkin skin,System.Action<Collision> handler)> hands=new();
    string touched,candidate,cause;
    float touchUntil,changed,coverUntil;
    static ModelSignals owner;
    public string CoverCause=>seenCover||Time.unscaledTime<coverUntil?cause:null;
    public void KeepCause(bool covering){
        // A native command may arrive just before the animation starts.
        if(covering&&cause!=null&&(seenCover||Time.unscaledTime<coverUntil)){
            seenCover=true;coverUntil=Time.unscaledTime+1.25f;
        }else if(!covering&&seenCover){
            seenCover=false;coverUntil=0;cause=null;
        }
    }
    public static void Hook(Harmony h){
        var observe=new HarmonyMethod(typeof(ModelSignals),nameof(Cover));
        foreach(var type in new[]{typeof(ReacctorCubrirPartesPrivadasAlSerTocado),typeof(ReacctorCubrirPartesPrivadasAlSerVistoPorMain),typeof(ReacctorCubrirPartesPrivadasAlSerDesvestido)}){
            var method=AccessTools.Method(type,"ReaccionarAEstimuloEnPartesPrivadas");
            if(method!=null)h.Patch(method,postfix:observe);
        }
    }
    static void Cover(Component __instance,object __0,bool __result){
        var current=owner;
        if(!__result||current==null||!current.woman||__instance.transform.root!=current.woman.transform.root||!(__0 is ICalculoDeEstimulo data)||!data.emocion)return;
        var reaction=data.emocion.reaccion.ToString();
        current.cause=reaction switch{"placer"=>"positive","dolor" or "miedo" or "rabia" or "decepcion"=>"negative",_=>null};
        current.seenCover=false;current.coverUntil=Time.unscaledTime+1.25f;
        StudioLog.Note("Native cover",reaction);
    }
    Character player;
    bool? controls;
    bool seenCover;
    Penis sensor;
    ControladorDeLabiosMale lips;
    public object State {get;private set;}
    public bool Paired {get;private set;}
    public ModelSignals(FemaleChar body,IRopaManager outfit){
        woman=body;clothes=outfit;
        areas=body.transform.root.GetComponentInChildren<HolesControllersCollection>();
        // Same collision layer and events as StopNavigationOnTuchingHandTouch.
        foreach(var skin in body.transform.root.GetComponentsInChildren<HitSkin>(true)){
            System.Action<Collision> handler=collision=>{
                if(!collision.collider||collision.collider.gameObject.layer!=ConfiguracionGlobal.layersStatic.touchingHand)return;
                var now=Time.unscaledTime;
                var region=Region(skin.hitParte);
                if(region!=candidate){candidate=region;changed=now;}
                if(now>=touchUntil||now-changed>=.16f)touched=region;
                touchUntil=now+.38f;
            };
            skin.onCollisionEnter+=handler;skin.onCollisionStay+=handler;
            hands.Add((skin,handler));
        }
        owner=this;
        StudioLog.Note("Hand sensors",hands.Count.ToString());
    }
    static string Region(HitPartEnum part)=>part switch{
        HitPartEnum.cabeza=>"head",HitPartEnum.torzo=>"torso",
        HitPartEnum.seno000_L or HitPartEnum.seno000_R or HitPartEnum.seno001_L or HitPartEnum.seno001_R=>"chest",
        HitPartEnum.brazo_L or HitPartEnum.brazo_R or HitPartEnum.anteBrazo_L or HitPartEnum.anteBrazo_R=>"arm",
        HitPartEnum.mano_L or HitPartEnum.mano_R=>"hand",
        HitPartEnum.canilla_L or HitPartEnum.canilla_R or HitPartEnum.pierna_L or HitPartEnum.pierna_R=>"leg",
        HitPartEnum.pie_L or HitPartEnum.pie_R=>"foot",_=>"body"
    };
    public void Detach(){
        foreach(var (skin,handler) in hands)if(skin){
            skin.onCollisionEnter-=handler;skin.onCollisionStay-=handler;
        }
        hands.Clear();if(owner==this)owner=null;
    }
    public void Observe(){
        var man=MainChar.current;
        if(!man){
            player=null;State=null;Paired=false;controls=null;
            sensor=null;lips=null;candidate=touched=null;touchUntil=0;return;
        }
        if(player!=man){
            if(player){candidate=touched=null;touchUntil=0;}
            player=man;
            sensor=man.transform.root.GetComponentInChildren<Penis>(true);
            lips=man.transform.root.GetComponentInChildren<ControladorDeLabiosMale>();
        }
        if(Singleton<PlayerInputProxy>.IsInScene){
            var input=Singleton<PlayerInputProxy>.instance;
            var enabled=input.movementActivado&&input.viewActivado;
            if(controls!=enabled){
                controls=enabled;
                StudioLog.Note("input","Male movement "+input.movementActivado+" · view "+input.viewActivado);
            }
        }
        else controls=null;
        var oral=areas&&areas.bocaController?areas.bocaController.hole:null;
        var partner=areas&&areas.vagController?areas.vagController.holeController?.hole:null;
        string contact=null;
        if(sensor&&sensor.IsPenetratingHole(out var hit)&&hit){
            if(hit==oral)contact="oral";
            else if(hit==partner)contact="partner";
            else contact="other";
        }else if(lips&&lips.kissingAndOnSkin&&Vector3.Distance(man.worldHeadPosition,woman.worldHeadPosition)<.5f)contact="kiss";
        Paired=contact!=null&&contact!="kiss";
        var delta=Vector3.ProjectOnPlane(man.posicion-woman.posicion,Vector3.up);
        var facing=Vector3.SignedAngle(Vector3.ProjectOnPlane(woman.rotacion*Vector3.forward,Vector3.up),delta,Vector3.up);
        var playerView=Quaternion.Inverse(man.rotacion)*-delta;
        State=new {controls,playerForward=Mathf.Round(playerView.z*100)/100,playerRight=Mathf.Round(playerView.x*100)/100,handTouch=Time.unscaledTime<touchUntil?touched:null,distance=Mathf.Round(delta.magnitude*100)/100,angle=Mathf.Round(facing),
            headHeight=Mathf.Round((woman.worldHeadPosition.y-woman.posicion.y)*100)/100,
            canKiss=lips&&lips.isActiveAndEnabled,canOral=sensor&&oral,canPartner=sensor&&partner,
            outfitBlocks=clothes==null||clothes is Object obj&&!obj||clothes.isLoadingConjunto||
                clothes.Cubriendo(RopaCubre.vaginaHole),contact};
    }
}
