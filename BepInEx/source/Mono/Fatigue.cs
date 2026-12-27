using Assets._ReusableScripts.CuchiCuchi.Dependentes.BuffAndDebuff;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Scenas.BuffAndDebuff.Clases;
using HarmonyLib;
using UnityEngine;

namespace StudioVoice;

// SMA 0.25 Apply selects a different collection for fatigue. Remove always uses
// the general oxygen collection. Handle only the specific modifier we can verify.
internal static class Fatigue {
    const string Demand="Tvalle.Buff.OxygenDemandByFatigue.DemandByFatigue";
    public static void Hook(Harmony harmony){
        var method=AccessTools.Method(typeof(BuffOnOxygenGainEffecto),"Remove");
        if(method!=null)harmony.Patch(method,prefix:new HarmonyMethod(typeof(Fatigue),nameof(Remove)));
    }
    static bool Remove(object __0,ArgumentoDeEfecto __1,object __3){
        if(!(__1 is BuffOnOxygenGainArg a)||!a.justForCansamiento||
           !(__3 is BuffEvento effect)||effect.id!=Demand||!(__0 is MonoBehaviour body)||!body)return true;
        var breathing=body.transform.root.GetComponentInChildren<ICharacterRespirador>(true);
        if(breathing==null||!breathing.demandaDeOxigenoAntesDeCansanrseModificable.TryRemoverModificador(effect.id))return true;
        StudioLog.Note("Fatigue","Removed the native stamina modifier");
        return false;
    }
}