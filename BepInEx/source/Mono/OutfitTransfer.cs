using System;
using System.Collections.Generic;
using Assets.Productos.Juegos.Reception;
using Assets.TValle.Pro.Entrevista.Runtime.Actividades;
using Assets._ReusableScripts;
using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.Ropa;
using Assets._ReusableScripts.Globales;
using UnityEngine;

namespace StudioVoice;

// The interview starts the outfit coroutine without awaiting it. Unloading its
// animator early leaves the remaining addressable garments at the scene origin.
internal sealed class OutfitTransfer {
    Character guest,player;
    ConjuntoDeRopaLoader modelWear,playerWear;
    int settledFrame;
    float nextReport;
    bool logged;

    static ConjuntoDeRopaLoader Loader(Character actor)=>
        actor?actor.transform.root.GetComponentInChildren<ConjuntoDeRopaLoader>():null;
    static bool Bound(Character actor,ConjuntoDeRopaLoader loader,bool requireOutfit){
        if(!actor||!actor.loaded||!loader||loader.character!=actor||!loader.isActiveAndEnabled||
           !loader.isStared||loader.isLoadingConjunto||loader.conjuntoToLoad!=null)return false;
        var items=loader.piezasPuestasPorId;
        if(items==null||requireOutfit&&items.Count==0)return false;
        var root=actor.transform.root;
        foreach(var item in items.Values){
            if(!item||!item.skinIsAdded||!item.owner||item.owner.transform.root!=root||
               !item.skinnedMeshRenderer||!item.skinnedMeshRenderer.sharedMesh)return false;
        }
        // The player can use a temporary ScriptableObject that Unity already released.
        return !requireOutfit||Complete(loader.loadedConjunto,items);
    }
    static bool Complete(IConjuntoDeRopa outfit,IReadOnlyDictionary<string,PiezaDeRopaBase> items){
        if(outfit?.piezas==null||outfit.piezas.Count==0)return false;
        foreach(var piece in outfit.piezas)
            if(piece==null||string.IsNullOrEmpty(piece.ropaIDString)||!items.ContainsKey(piece.ropaIDString))return false;
        return true;
    }
    public bool Ready(Actividad activity,string id){
        if(!activity||!activity.mainNonPlayerCharacter||!activity.mainPlayerCharacter)return false;
        if(guest!=activity.mainNonPlayerCharacter||player!=activity.mainPlayerCharacter||!modelWear||!playerWear){
            guest=activity.mainNonPlayerCharacter;player=activity.mainPlayerCharacter;
            modelWear=Loader(guest);playerWear=Loader(player);
            settledFrame=0;logged=false;
        }
        if(guest.ID_UnicoString!=id||!Bound(guest,modelWear,true)||!Bound(player,playerWear,false)){
            settledFrame=0;
            if(Time.unscaledTime>=nextReport){
                nextReport=Time.unscaledTime+5;
                StudioLog.Note("Wardrobe transfer","Waiting for outfit binding. Guest pieces "+modelWear?.piezasPuestasPorId?.Count+
                    ", player pieces "+playerWear?.piezasPuestasPorId?.Count);
            }
            return false;
        }
        if(settledFrame==0)settledFrame=Time.frameCount;
        return Time.frameCount-settledFrame>=2;
    }
    public bool Commit(Actividad activity,string id){
        if(!Ready(activity,id))return false;
        var memory=GlobalSingletonV2<MemoriaJson>.instance;
        // The native completion callback can miss an import. Transfer the outfit
        // that actually loaded, including material selections, for this guest only.
        LoaderDeNpcFemeninos.SaveFemaleRopaToMemory(memory,id,modelWear.loadedConjunto);
        var saved=LoaderDeNpcFemeninos.LoadFemaleRopaFromMemory(memory,id);
        if(!Complete(saved,modelWear.piezasPuestasPorId)||saved.piezas.Count!=modelWear.loadedConjunto.piezas.Count){
            StudioLog.Note("Wardrobe transfer","Outfit readback failed. Stayed in the office.");
            return false;
        }
        if(!logged){
            StudioLog.Note("Wardrobe transfer","Verified "+saved.piezas.Count+" guest pieces before travel");
            logged=true;
        }
        return true;
    }
    public static bool Loading(Actividad activity){
        if(!activity)return false;
        bool Pending(ConjuntoDeRopaLoader l)=>l&&(l.isLoadingConjunto||l.conjuntoToLoad!=null);
        return Pending(Loader(activity.mainPlayerCharacter))||Pending(Loader(activity.mainNonPlayerCharacter));
    }
}