using System;
using System.IO;
using System.Globalization;
using System.Linq;
using Assets;
using Assets._ReusableScripts;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StudioVoice;

[DefaultExecutionOrder(-100)]
internal sealed partial class StudioPanel:MonoBehaviour {
    public sealed class Status {
        public int revision {get;set;}
        public string provider {get;set;}="gemini";
        public bool configured {get;set;}
        public bool connected {get;set;}
        public bool enabled {get;set;}
        public bool video {get;set;}
        public bool logging {get;set;}
        public double limit {get;set;}=1;
        public bool free {get;set;}
        public bool turns {get;set;}
        public double spent {get;set;}
        public string lastAction {get;set;}
        public string error {get;set;}
        public string recent {get;set;}
        public string brief {get;set;}
        public bool traceError {get;set;}
    }
    public bool Open {get;private set;}
    public string Problem,Command;
    public Actor Current;
    public sealed class Change {
        public int revision,speakerTest,repeatRequest,volume;
        public string provider,key,output,search;
        public bool enabled,logging,video,clear,free,turns;
        public double limit;
    }
    public Change Pending {get;private set;}
    public bool Live=>Online&&status.enabled&&!stopping;
    public bool Video=>status.video;
    public Action<string> RememberKey;
    public Lens Lens;
    public bool Preview=>Open&&(video||Live&&Video);
    public bool SlowCamera=>status.provider=="gemini";
    public bool Logging=>status.logging;
    bool Online=>Problem==null&&seen>=0&&Time.unscaledTime-seen<3;
    Status status=new();
    int revision,tab;
    float seen=-1;
    float hintUntil;
    Room room;
    ModelView view;
    string notice,key,guest,provider="gemini",limit="1";
    bool remember,stored,video,stopping,freeKey,liveOne;
    string Preferences=>Path.Combine(Room.Home,"voice.txt");
    public void Attach(Room active,ModelView modelView){
        room=active;view=modelView;hintUntil=Time.unscaledTime+8;
        RestoreAudio();Models.Load();
        if(!File.Exists(Preferences))return;
        try{
            var fields=File.ReadAllLines(Preferences);
            provider=fields[0]=="openai"?"openai":"gemini";
            limit=fields[1];
            freeKey=fields.Length>2&&fields[2]=="free";
            liveOne=fields.Length>3&&fields[3]=="live-1";
            if(!ReadLimit(out var dollars)){limit="1";dollars=1;}
            stored=remember=VoiceKeys.Stored(provider);
            // Restoring a saved credential never starts capture.
            Submit(provider,false,false,dollars,false,VoiceKeys.Load(provider));
        }catch(Exception){notice="Saved settings could not be opened. Paste the key again.";}
    }
    void Submit(string provider,bool enabled,bool video,double limit,bool logging,string key=null,bool clear=false){
        stopping=!enabled;
        Pending=new Change{revision=++revision,provider=provider,enabled=enabled,video=video,limit=limit,
            logging=logging,key=key,clear=clear,free=freeKey,turns=liveOne,search=modelSearch,volume=voiceVolume,output=voiceOutput,
            speakerTest=speakerTest,repeatRequest=repeatRequest};
    }
    public void Accept(Status incoming){
        seen=Time.unscaledTime;
        if(incoming.revision<status.revision)return;
        incoming.recent??=status.recent;
        status=incoming;
        StudioLog.Enabled=status.logging;
        if(status.revision<revision)return;
        Pending=null;stopping=false;revision=status.revision;
    }
    void Select(string next){
        if(provider==next)return;
        provider=next;key=null;notice=null;
        stored=remember=VoiceKeys.Stored(provider);
    }
    void Paste(string value){
        if(Pending!=null||Problem!=null)return;
        value=value?.Trim();
        var target=VoiceKeys.Valid(value,"gemini")?"gemini":VoiceKeys.Valid(value,"openai")?"openai":null;
        if(target==null){notice="Paste a Gemini or OpenAI project key.";return;}
        bool persist=remember;
        Select(target);
        remember=persist;
        key=value;
        Apply();
    }
    bool ReadLimit(out double dollars)=>double.TryParse(limit.Replace(',','.'),NumberStyles.AllowDecimalPoint,
        CultureInfo.InvariantCulture,out dollars)&&dollars>=0&&dollars<=10000;
    void Apply(){
        if(!ReadLimit(out var dollars)){notice="Enter a limit between 0 and 10000 USD.";return;}
        try{
            var value=key??VoiceKeys.Load(provider);
            if(!remember)VoiceKeys.Forget(provider);
            else if(key!=null)VoiceKeys.Save(provider,key);
            else if(value==null)RememberKey?.Invoke(provider);
            stored=VoiceKeys.Stored(provider);
            SavePreferences(dollars);
            Submit(provider,dollars>0,video,dollars,status.logging,value);
            key=null;notice=dollars==0?"Voice blocked by zero spending limit.":null;
        }catch(Exception){notice="Unable to update protected storage. Clear the saved key and try again.";}
    }
    void SavePreferences(double dollars)=>
        File.WriteAllLines(Preferences,new[]{provider,dollars.ToString(CultureInfo.InvariantCulture),freeKey?"free":"",liveOne?"live-1":""});
    void ToggleFree(){
        freeKey=!freeKey;
        try{SavePreferences(ReadLimit(out var dollars)?dollars:status.limit);}catch(IOException){}
        Submit(status.provider,status.enabled,status.video,status.limit,status.logging);
        notice=null;
    }
    void ClearKey(){
        key=null;remember=false;
        Submit(provider,false,false,status.limit,status.logging,clear:true);
        try{VoiceKeys.Forget(provider);stored=false;notice="Voice off. Selected key cleared.";}
        catch(Exception){notice="Unable to delete the saved key. Check configuration access.";}
    }
    void LogToggle(){
        StudioLog.Drain();
        Submit(status.provider,status.enabled,status.video,status.limit,!status.logging);
    }
    CursorLockMode previousLock;
    bool previousVisible;
    GameObject blocker;
    EventSystem priorEvents;
    GameObject priorSelection;
    PlayerInputProxy proxy;
    ModificadorDeBool control;
    void Show(){
        previousLock=Cursor.lockState;previousVisible=Cursor.visible;
        Open=true;hintUntil=0;
        if(Logging)StudioLog.Note("Marker","F9 · "+view.Mode+" · "+room.Note);
        guest=room?.Sandbox==true?room.Guest:room?.Favorite??room?.Guests.Keys.FirstOrDefault();
        priorEvents=EventSystem.current;
        priorSelection=priorEvents?priorEvents.currentSelectedGameObject:null;
        if(priorSelection)priorEvents.SetSelectedGameObject(null);
        blocker=new GameObject("StudioVoice / Menu",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster),typeof(Image));
        DontDestroyOnLoad(blocker);
        var canvas=blocker.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder=short.MaxValue;
        blocker.GetComponent<Image>().color=Color.clear;
        LockInput();
    }
    void LockInput(){
        var current=Singleton<PlayerInputProxy>.IsInScene?Singleton<PlayerInputProxy>.instance:null;
        if(current!=proxy){
            control?.TryRemoverDeOwner(true);control=null;proxy=current;
        }
        if(proxy&&control==null){
            control=proxy.activoModificableOverallAND.ObtenerModificadorNotNull(this);
            control.valor.valor=false;
        }
        Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
    }
    public void Close(){
        if(!Open)return;
        Open=false;key=null;notice=null;sessionOp=null;
        video=Pending?.video??status.video;
        liveOne=Pending?.turns??status.turns;choosing=false;
        Select(Pending?.provider??status.provider);
        remember=stored=VoiceKeys.Stored(provider);
        limit=(Pending?.limit??status.limit).ToString(CultureInfo.InvariantCulture);
        if(blocker){blocker.SetActive(false);Destroy(blocker);}
        control?.TryRemoverDeOwner(true);control=null;proxy=null;
        Cursor.lockState=previousLock;Cursor.visible=previousVisible;
        if(priorEvents&&priorEvents==EventSystem.current&&!priorEvents.currentSelectedGameObject&&
           priorSelection&&priorSelection.activeInHierarchy&&!priorEvents.alreadySelecting)
            priorEvents.SetSelectedGameObject(priorSelection);
        priorSelection=null;priorEvents=null;
    }
    void OnDisable()=>Close();
    void Update(){
        if(!Application.isFocused||!Input.GetKeyDown(KeyCode.F9))return;
        if(Open)Close();else Show();
    }
    void LateUpdate(){if(Open)LockInput();}
}
