using System;
using System.Linq;
using UnityEngine;

namespace StudioVoice;

internal sealed partial class StudioPanel {
    const float Width=558,Height=540;
    static readonly Color Ink=new(.08f,.106f,.14f),Surface=new(.143f,.185f,.234f),
        Accent=new(.39f,.876f,.76f),Soft=new(.71f,.78f,.84f),Alert=new(1f,.75f,.5f);
    GUIStyle title,label,button,entry;
    void Styles(){
        if(title!=null)return;
        label=new GUIStyle(GUI.skin.label){fontSize=14,richText=false,wordWrap=true,alignment=TextAnchor.MiddleLeft};
        title=new GUIStyle(label){fontSize=22,fontStyle=FontStyle.Bold};
        button=new GUIStyle(label){fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false};
        entry=new GUIStyle(GUI.skin.textField){fontSize=17,alignment=TextAnchor.MiddleCenter};
    }
    static void Fill(Rect area,Color color){
        var old=GUI.color;GUI.color=color;GUI.DrawTexture(area,Texture2D.whiteTexture);GUI.color=old;
    }
    void Text(float x,float y,float width,string text,Color color,float height=30){
        label.normal.textColor=color;GUI.Label(new Rect(x,y,width,height),text??"",label);
    }
    bool Press(float x,float y,float width,string caption,bool selected=false,bool active=true){
        var rect=new Rect(x,y,width,34);
        bool hover=active&&rect.Contains(Event.current.mousePosition);
        Fill(rect,selected?Accent:hover?Surface*1.35f:Surface);
        var color=selected?Ink:active?Color.white:Color.gray;
        button.normal.textColor=button.hover.textColor=button.active.textColor=color;
        return GUI.Button(rect,caption,button)&&active;
    }
    string State=>!Online?"Offline":Pending!=null?"Updating":status.connected?"Connected":
        status.enabled?"Waiting for model":"Voice off";
    void CameraPane(Rect pane){
        Fill(pane,Ink);
        var image=new Rect(pane.x+16,pane.y+48,pane.width-32,(pane.width-32)*9/16);
        var frame=Current!=null?Lens?.Preview:null;
        bool sending=Live&&status.connected&&Video&&frame;
        Text(pane.x+16,pane.y+9,220,room?.Guided==true?"Photographer view":"Model view",Color.white);
        Text(pane.xMax-154,pane.y+9,146,sending?"Live game video":"Local preview",sending?Accent:Soft);
        Fill(image,Color.black);
        if(frame)GUI.DrawTexture(image,frame,ScaleMode.ScaleToFit,false);
        else Text(image.x+20,image.center.y-16,image.width-40,Current==null?"Waiting for a model":"Waiting for a camera frame",Soft);
    }
    void OnGUI(){
        bool failed=Problem!=null||!string.IsNullOrEmpty(status.error);
        if(!Open&&Time.unscaledTime>hintUntil&&!Live&&!failed)return;
        Styles();
        var matrix=GUI.matrix;var depth=GUI.depth;
        GUI.depth=-10000;
        bool side=Preview&&Screen.width>Screen.height*1.25f;
        const float sideWidth=480,sideHeight=316,stackHeight=360;
        float fullWidth=Width+(side?sideWidth+10:0);
        float fullHeight=Height+(Preview&&!side?stackHeight+10:0);
        float scale=Mathf.Min(Screen.width/(fullWidth+18),Screen.height/(fullHeight+18),Mathf.Max(1f,Screen.height/980f));
        GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
        var w=Screen.width/scale;var h=Screen.height/scale;
        if(!Open){
            var hint=failed?"Voice error":!Live?"Voice off":!status.connected?"Mic armed":Video?"Mic + video":"Mic live";
            Fill(new Rect(w-251,17,234,37),Ink);
            Text(w-241,20,219,"F9  ·  Studio Voice  /  "+hint,failed?Alert:Live?Accent:Soft);
            GUI.matrix=matrix;GUI.depth=depth;return;
        }
        Fill(new Rect(0,0,w,h),new Color(.015f,.024f,.05f,.47f));
        float left=(w-fullWidth)/2,top=(h-fullHeight)/2;
        if(Preview)CameraPane(side?new Rect(left+Width+10,top,sideWidth,sideHeight):
            new Rect(left,top+Height+10,Width,stackHeight));
        GUI.BeginGroup(new Rect(left,top,Width,Height));
        try{
            Fill(new Rect(0,0,Width,Height),Ink);
            title.normal.textColor=Color.white;
            GUI.Label(new Rect(23,14,208,37),"Studio Voice",title);
            Text(244,19,179,State,Live?Accent:Soft);
            if(Press(441,15,93,"F9  Close")){Close();return;}
            Tab(24,80,"Voice",0);
            Tab(110,84,"Sound",1);
            Tab(200,100,"Sandbox",2);
            Tab(306,94,"Actions",3);
            Tab(406,128,"Diagnostics",4);
            if(room==null)return;
            if(tab==0)VoiceTab();
            else if(tab==1)AudioTab();
            else if(tab==2)SandboxTab();
            else if(tab==3)ActionsTab();
            else DiagnosticsTab();
        }finally{
            var issue=Problem??notice;
            if(string.IsNullOrEmpty(issue))issue=Online?status.error:"Waiting for voice.";
            Text(24,472,510,string.IsNullOrEmpty(issue)?room?.Note:issue,string.IsNullOrEmpty(issue)?Soft:Alert,56);
            GUI.EndGroup();GUI.matrix=matrix;GUI.depth=depth;
        }
    }
    void VoiceTab(){
        bool gemini=provider=="gemini";
        var e=Event.current;
        if(e.type==EventType.KeyDown&&e.control&&e.keyCode==KeyCode.V&&GUI.GetNameOfFocusedControl()!="VoiceLimit"){
            Paste(GUIUtility.systemCopyBuffer);
            e.Use();
        }
        if(Press(24,121,164,"Gemini Duplex 1",gemini&&!liveOne)){Select("gemini");liveOne=false;}
        if(Press(197,121,164,"Gemini Live 1",gemini&&liveOne)){Select("gemini");liveOne=true;}
        if(Press(370,121,164,"GPT-Live 1.2",!gemini))Select("openai");
        string keyState=key!=null?"••••••••   New key":stored?"••••••••   Stored key":
            status.configured&&status.provider==provider?"••••••••   Key ready":"Project API key";
        Text(24,173,225,keyState,Color.white);
        if(Press(261,170,135,"Paste & start",false,Pending==null&&Problem==null))Paste(GUIUtility.systemCopyBuffer);
        if(Press(405,170,129,"Clear key",false,Pending==null))ClearKey();
        if(Press(24,217,248,remember?"Remember key  ·  On":"Remember key  ·  Off",remember))remember=!remember;
        if(Press(281,217,253,video?"Mic + game video":"Microphone only",video,Pending==null)){
            video=!video;
            if(!video&&status.enabled&&status.video)
                Submit(status.provider,true,false,status.limit,status.logging);
        }
        Text(24,263,178,"Session limit  ·  USD",Color.white);
        GUI.SetNextControlName("VoiceLimit");
        limit=GUI.TextField(new Rect(207,262,103,34),limit,9,entry);
        Text(328,263,206,gemini&&freeKey?"Free key, no cap":"Estimated  $"+status.spent.ToString("0.000"),Soft);
        if(gemini){
            if(Press(24,305,248,freeKey?"Free Google key  ·  On":"Free Google key  ·  Off",freeKey,Pending==null))ToggleFree();
            Text(283,305,251,"Turn on if your key has no billing. The limit is then ignored.",Soft,49);
        }else Text(24,303,510,"Approximate cap for this game run. Set 0 to block voice. Saved keys use Windows account protection.",Soft,49);
        Text(24,352,510,"Pasting a key selects Google or OpenAI and starts voice with the active model. Mic, scene data and optional game video go to that provider. Charges may apply.",Soft,59);
        bool ready=Online&&Pending==null;
        bool configured=stored||key!=null||status.configured&&status.provider==provider;
        if(Press(24,425,326,status.enabled?"Apply voice settings":configured?"Resume voice":"Paste a key to start",ready&&configured,ready&&configured))Apply();
        if(Press(359,425,175,"Stop voice",false,!stopping&&(status.enabled||Pending!=null))){
            Submit(status.provider,false,false,status.limit,status.logging);notice=null;
        }
    }
    void Tab(float x,float width,string name,int id){
        if(Press(x,66,width,name,tab==id)){tab=id;notice=null;}
    }
}
