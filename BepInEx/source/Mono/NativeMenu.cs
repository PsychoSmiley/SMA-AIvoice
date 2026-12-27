using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Assets.TValle.IU.Runtime.Interacciones.THS.Donas;
using Assets._ReusableScripts.UI.Modales;
using HarmonyLib;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using Row=Assets.TValle.IU.Runtime.Interacciones.THS.Donas.THSDonaController.RadialItemData;

namespace StudioVoice;

// Original game requests. Invoke the same selection and Accept callbacks as a wheel click.
internal sealed class NativeMenu {
    readonly Transform root;
    LoaderDeTHSDona[] loaders;
    readonly Dictionary<string,(string label,Func<string> run)> entries=new();
    static readonly Regex simple=new("[^a-zA-Z0-9]+");
    static readonly Regex space=new(@"\s+");
    static readonly Regex markup=new("<[^>]+>");
    static readonly HashSet<string> groups=new(){
        "Caress Multiple","Poke Multiple","Kiss Multiple","Lick Multiple","Dry Hump Multiple",
        "Chat(Clone)","Servicing(Clone)","Look At","Expressions","PosesV2(Clone)","Cambiar","GoTos(Clone)","PorCrubrinedo"
    };
    static readonly System.Reflection.FieldInfo current=AccessTools.Field(typeof(THSDonaController),"m_CurrentUserData");
    static readonly System.Reflection.MethodInfo click=AccessTools.Method(typeof(THSDonaController),"OnRadialButtonClicked");
    static THSDonaController.CurrentUserData Data(THSDonaController menu)=>
        menu&&menu.enUso?current.GetValue(menu) as THSDonaController.CurrentUserData:null;
    float refresh,rescan,amountUntil;
    NumberInputDialog amount;
    int amountRevision;
    bool Asking=>amount&&amount.isActiveAndEnabled;
    public int Revision=>Asking?amountRevision:0;
    public object Question=>Asking?new{revision=amountRevision,min=amount.minValue,max=amount.maxValue}:null;
    public void Cancel(){
        var dialog=amount;
        amount=null;amountUntil=0;
        if(dialog&&dialog.isActiveAndEnabled&&dialog.cancelar.IsInteractable())dialog.cancelar.onClick.Invoke();
    }
    public bool PaymentOptions(Action<string,string,Func<string>> add,int value){
        // Some native interactions create the input modal on the next frame.
        if(!Asking&&amountUntil>Time.unscaledTime)FindAmount();
        if(!Asking)return false;
        var dialog=amount;
        add("gameAmount","Enter the explicitly spoken fictional amount",()=>{
            if(!Asking||amount!=dialog||value<amount.minValue||value>amount.maxValue)return "Amount outside the game's range.";
            amount.SetValor(value);
            if(amount.ObtenerValor()!=value||!amount.aceptar.IsInteractable())return "Amount not confirmed.";
            Lines.Request(()=>dialog.aceptar.onClick.Invoke());
            amount=null;amountUntil=Time.unscaledTime+1;
            return "Submitted in-game amount. Await the game response.";
        });
        add("cancelAmount","Cancel in-game amount",()=>{Cancel();return "Cancelled.";});
        return true;
    }
    void FindAmount(){
        var dialog=UnityEngine.Object.FindObjectOfType<NumberInputDialog>();
        if(!dialog||!dialog.isActiveAndEnabled)return;
        amount=dialog;amountRevision++;amountUntil=0;
    }
    public NativeMenu(Transform root){this.root=root;}
    static string Text(Row r)=>space.Replace(r.text??""," ").Trim();
    static bool Enabled(Row r)=>r!=null&&!r.hidden&&!r.grayOut&&(r.onClicked!=null||r.onSelectedStateChanged!=null)&&!string.IsNullOrEmpty(r.key);
    static string Group(LoaderDeTHSDona l)=>l.transform.parent?.name??"";
    public void Choices(Action<string,string,Func<string>> add){
        if(Time.unscaledTime>=refresh){
            entries.Clear();refresh=Time.unscaledTime+.85f;
            if(loaders==null||Time.unscaledTime>=rescan||loaders.Any(l=>!l)){
                rescan=Time.unscaledTime+4f;
                loaders=root.GetComponentsInChildren<LoaderDeTHSDona>(true).Where(l=>groups.Contains(Group(l))).ToArray();
            }
            foreach(var l in loaders){
                if(!l||!l.isActiveAndEnabled)continue;
                try{Index(l);}catch(Exception e){StudioLog.Note("menu error",Group(l)+" "+e.Message);}
            }
        }
        foreach(var p in entries)add(p.Key,p.Value.label,p.Value.run);
    }
    void Index(LoaderDeTHSDona loader){
        var group=Group(loader);
        var data=loader.ObtenerModelo();if(data?.radialItemsData==null)return;
        foreach(var item in data.radialItemsData){
            if(!Enabled(item))continue;
            var target=(item.onClicked?.Target??item.onSelectedStateChanged?.Target) as Component;
            var name=target?target.name:"";
            var label=Text(item);
            if(label.Length==0||name.StartsWith("Cheat",StringComparison.OrdinalIgnoreCase)||name=="UpdatePortrait"||name.StartsWith("SayHello"))continue;
            bool contact=group.EndsWith(" Multiple");
            string family=group.Replace("(Clone)","").Replace(" Multiple","");
            if(!contact&&group!="GoTos(Clone)"&&target?.GetType().Name.IndexOf("Dialog",StringComparison.OrdinalIgnoreCase)<0)continue;
            if(!contact&&target?.GetType()==typeof(GenericOpcionDeTHSDona))continue;
            var id="native_"+simple.Replace(family,"")+"_"+simple.Replace(contact?item.key:name,"");
            if(group=="GoTos(Clone)")id="native_Move_"+simple.Replace(label,"");
            if(group=="PorCrubrinedo"){
                family="Expose";
                id="native_Expose_"+simple.Replace(item.key,"");
            }
            if(group=="Cambiar"&&item.key=="0"&&label=="Load")continue;
            if(entries.ContainsKey(id))id+="_"+simple.Replace(item.key,"");
            if(entries.ContainsKey(id))id+="_"+loader.GetInstanceID().ToString("X");
            var key=item.key;
            entries[id]=("Request "+family+" · "+markup.Replace(label,""),()=>Invoke(loader,key,label));
        }
    }
    string Invoke(LoaderDeTHSDona loader,string key,string text){
        var menu=THSDonaController.instance;
        if(!menu||menu.enUso||DialogueManager.IsConversationActive||!loader||!loader.isActiveAndEnabled||!loader.transform.IsChildOf(root))
            return "Game interaction is busy.";
        refresh=0;
        if(UnityEngine.Object.FindObjectOfType<NumberInputDialog>())return "Another game input is open.";
        if(!loader.Draw(null))return "No menu available.";
        var data=Data(menu);
        try{
            if(data?.user!=loader||!data.radialItemsData.Any(r=>Enabled(r)&&r.key==key&&Text(r)==text))return "Menu choice changed.";
            Lines.Request(()=>{
                if(!data.config.usaAceptarBoton||!data.radialsSelectedSet.Contains(key))
                    click.Invoke(menu,new object[]{key});
                if(data.config.usaAceptarBoton&&Data(menu)==data&&data.radialsSelectedSet.Contains(key))menu.EmulateAccept();
            });
            amountUntil=Time.unscaledTime+1;FindAmount();
            if(Asking){
                return "The game asks for an amount. Ask for the exact fictional amount or cancel. Do not select one.";
            }
            return "Native request sent: "+text+". Check the game reply before claiming an outcome.";
        }finally{
            if(data?.user==loader&&Data(menu)==data)menu.StopDrawing();
        }
    }

    public static bool Wheel(Transform root,Dictionary<string,string> list,Dictionary<string,Func<string>> run){
        var menu=THSDonaController.instance;
        var data=Data(menu);
        if(data==null||!data.user||!data.user.transform.IsChildOf(root))return false;
        bool Current()=>Data(menu)==data&&data.user&&data.user.transform.IsChildOf(root);
        foreach(var row in data.radialItemsData){
            if(row==null||row.hidden||row.grayOut||string.IsNullOrEmpty(row.key))continue;
            var id="menu"+data.user.GetInstanceID()+"_"+row.key;
            var key=row.key;var label=Text(row);
            list[id]=markup.Replace(label,"");
            run[id]=()=>{
                if(!Current()||row.hidden||row.grayOut||row.key!=key||Text(row)!=label||!data.radialItemsData.Contains(row))return "Menu changed.";
                Lines.Request(()=>click.Invoke(menu,new object[]{key}));
                return "Selected "+label;
            };
        }
        if(data.config.usaGoBackBoton&&data.onGoBack!=null){
            list["back"]="Back";
            run["back"]=()=>{if(!Current())return "Menu changed.";menu.EmulateGoBack();return "Back";};
        }
        if(data.config.usaAceptarBoton&&data.onAceptar!=null){
            list["accept"]="Accept current selection";
            run["accept"]=()=>{if(!Current())return "Menu changed.";Lines.Request(menu.EmulateAccept);return "Selection sent";};
        }
        return true;
    }
}
