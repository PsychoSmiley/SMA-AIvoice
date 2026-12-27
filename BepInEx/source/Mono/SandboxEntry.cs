using System;
using Assets.Productos.Juegos.Reception.Scripts.Entrevistas;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using Assets.TValle.BeachGirl.UI.Runtime.Globales;
using Assets.TValle.Pro.Entrevista.Runtime.Actividades;
using Assets._ReusableScripts.Scenes;
using HarmonyLib;
using UnityEngine.SceneManagement;
using U=UnityEngine.Object;

namespace StudioVoice;

internal sealed partial class Room {
    // Capture the validated portrait before leaving the current scene. Never
    // change the save hooks while the campaign is still in memory.
    sealed class Entry {
        public readonly string Id,Route;
        public readonly int Level,Office;
        public readonly byte[] Portrait;
        public Entry(string id,string route,int level,int office){
            Id=id;Route=route;Level=level;Office=office;
            Portrait=Room.Portrait(id);
        }
    }
    Entry pendingEntry;
    static bool Loading=>!Singleton<SceneLoader>.IsInScene||Singleton<SceneLoader>.instance.isLoading;
    public bool AtMenu=>SceneManager.GetSceneByName("MainMenu").isLoaded;
    public int PreferredLevel(string route)=>levels.PreferredLevel(route);
    public bool CanChangeSession=>!Exiting&&!Loading&&(AtMenu?!Sandbox:
        Singleton<ActividadesManager>.IsInScene&&!Activities.isloadingActividad&&(!Sandbox||entered&&!Story.Busy));

    public bool Enter(string id,string route,int level,int office){
        if(Sandbox||!CanChangeSession||pendingEntry!=null||id==null||!Guests.ContainsKey(id))return false;
        int count=JobCatalog.LevelCount(route);
        if(count>0&&(level<1||level>count))return false;
        var entry=new Entry(id,route,level,office);
        FavoriteGuest(id);
        if(AtMenu){
            StartSandbox(entry);
            return true;
        }
        pendingEntry=entry;
        try{
            if(!ReturnToMenu())return false;
            Note="Leaving the campaign. Opening sandbox…";
            return true;
        }finally{
            if(!Exiting)pendingEntry=null;
        }
    }

    public bool ReturnToMenu(){
        if(!CanChangeSession||AtMenu)return false;
        var handler=U.FindObjectOfType<GoBackToMainMenuHandler>(true);
        if(!handler)return false;
        var options=handler.GetComponent<PanelGameOptions>();
        if(!options)return false;
        var field=AccessTools.Field(typeof(GoBackToMainMenuHandler),"m_PanelGameOptions");
        if(handler.isActiveAndEnabled&&field.GetValue(handler)!=null)options.MainMenuGO();
        else{
            // The options panel may never have opened, so its OnEnable event
            // subscription and cached component do not exist yet.
            field.SetValue(handler,options);
            AccessTools.Method(typeof(GoBackToMainMenuHandler),"M_PanelGameOptions_onGoingBackToMainMenu")
                .Invoke(handler,new object[]{options});
        }
        Exiting=Loading;
        return Exiting;
    }
}
