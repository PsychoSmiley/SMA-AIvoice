using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.Chars.Controladores;
using Assets._ReusableScripts.CuchiCuchi.Controllers.Discursos;
using UnityEngine;
namespace StudioVoice;

// Feed the game's speech mixer before it resolves facial expressions and IK.
// It interpolates the weights and drives the lips, teeth, tongue and jaw together.
internal sealed class SpeechFace {
    readonly ControladorDeLipSync speech;
    readonly ControladorDeJawV2 jaw;
    int channel;
    float previous,applied;
    public SpeechFace(FemaleChar body){
        var root=body.transform.root;
        speech=root.GetComponentInChildren<ControladorDeLipSync>();
        jaw=root.GetComponentInChildren<ControladorDeJawV2>();
        StudioLog.Note("Speech",speech?"Native lip mixer ready":"Native lip mixer unavailable");
    }
    public float Degrees=>jaw?Mathf.Abs(Mathf.DeltaAngle(0,jaw.controlladorAngles.x)):0;
    public object Report{
        get{
            if(!speech||!speech.isActiveAndEnabled)return null;
            var w=speech.delegados;
            if(w?.A1==null||w.B1==null||w.C1==null||w.D1==null)return null;
            float weight=Mathf.Max(Mathf.Max(w.A1.weight,w.D1.weight),Mathf.Max(w.B1.weight,w.C1.weight));
            return new {channel,level=Mathf.RoundToInt(weight*100),degrees=Mathf.Round(Degrees*10)/10};
        }
    }
    static ref float Target(ControladorDeLipSync.Valores v,int index){
        switch(index){
            case 2:return ref v.D1;
            case 3:return ref v.B1;
            case 4:return ref v.C1;
            default:return ref v.A1;
        }
    }
    public void Release(){
        if(channel==0)return;
        if(speech&&speech.targets!=null){
            ref float value=ref Target(speech.targets,channel);
            if(Mathf.Approximately(value,applied))value=previous;
        }
        channel=0;
    }
    public void Drive(float level,int shape){
        Release();
        if(!(level>.01f)||!speech||!speech.isActiveAndEnabled||speech.targets==null||Time.timeScale<=0)return;
        // A native dialogue already animating the same mixer owns these targets.
        if(!speech.aplicarWeightsADelegados||speech.estaHablando)return;
        if(jaw&&jaw.estaObstruido)return;
        channel=shape>=1&&shape<=4?shape:1;
        ref float value=ref Target(speech.targets,channel);
        previous=value;
        value=applied=Mathf.Max(previous,Mathf.Clamp01(level));
    }
}
