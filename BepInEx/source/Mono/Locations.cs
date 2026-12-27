using System;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using Assets.TValle.Pro.Entrevista.Runtime.General.Memoria;
using Assets.TValle.Pro.Entrevista.Runtime.Oficinas;
using Assets._ReusableScripts;
using Assets._ReusableScripts.Globales;

namespace StudioVoice;

// Office IDs match the game's loader indices, including the starting office (0).
// The dressing mirror uses coordinates calibrated for the modern office only.
internal static class Locations {
    const string Prefix="visitOffice";
    public static int Office { get; private set; }=StartOffice();
    public static void StartAt(int office){if(office>=0&&office<=4)Office=office;}
    public static bool HasMirror=>Office==4;
    static int StartOffice(){
        var value=Environment.GetEnvironmentVariable("STUDIO_OFFICE");
        return int.TryParse(value,out int office)&&office>=0&&office<=4?office:4;
    }
    static bool Available(int index)=>index>=0&&index<=4&&Singleton<OficinaManager>.IsInScene&&
        Singleton<OficinaManager>.instance.Contains(index)&&Singleton<OficinaManager>.instance.GetOficinaData(index).isValid;
    public static bool Choose(string action){
        if(action?.Length!=Prefix.Length+1||!action.StartsWith(Prefix,StringComparison.Ordinal))return false;
        int target=action[Prefix.Length]-'0';
        if(target==Office||!Available(target))return false;
        MemoriaDeSMAGamePlay.SetCurrentOfficeLvl(GlobalSingletonV2<MemoriaJson>.instance,target);
        Office=target;
        StudioLog.Note("Travel","Loading office "+target);
        return true;
    }
    public static void Choices(Action<string,string,Func<string>> add){
        for(int i=0;i<=4;i++){
            if(i==Office||!Available(i))continue;
            var office=Singleton<OficinaManager>.instance.GetOficinaData(i);
            add(Prefix+i,"Visit office "+i+(string.IsNullOrWhiteSpace(office.inGameName)?"":" · "+office.inGameName),()=>"Travel");
        }
    }
}
