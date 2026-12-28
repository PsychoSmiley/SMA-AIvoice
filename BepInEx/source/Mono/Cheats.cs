using System;
using UnityEngine;
using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.AI;
using Assets.TValle.Pro.Entrevista.Runtime.Economia;

namespace StudioVoice;

// Sandbox only. The sandbox never writes the campaign save, so neither do these.
internal static class Cheats {
    public static readonly string[] Names={"Joy","Arousal","Anger","Fear","Boredom"};
    static CharacterWallet Wallet=>MainChar.current?MainChar.current.transform.root.GetComponentInChildren<CharacterWallet>(true):null;
    public static float? Money=>Wallet is CharacterWallet w&&w?w.Current("fiat"):(float?)null;
    public static bool AddMoney(float amount){
        var wallet=Wallet;
        if(!wallet)return false;
        wallet.Change("fiat",amount,"Sandbox");
        return true;
    }
    public static float[] Read(EmocionesFemeninas e)=>e?new[]{
        e.alegria?.value.value??0,e.arousal?.value.value??0,e.rage?.value.value??0,e.fear?.value.value??0,e.boredom?.value.value??0}:null;
    public static void Write(EmocionesFemeninas e,float[] mood){
        if(!e||mood==null)return;
        var now=Read(e);
        bool Off(int i)=>Math.Abs(now[i]-mood[i])>.9f;
        if(e.alegria&&Off(0))e.alegria.SetValueNextUpdate(mood[0]);
        if(e.arousal&&Off(1))e.arousal.SetValueNextUpdate(mood[1]);
        if(e.rage&&Off(2))e.rage.SetValueNextUpdate(mood[2]);
        if(e.fear&&Off(3))e.fear.SetValueNextUpdate(mood[3]);
        if(e.boredom&&Off(4))e.boredom.SetValueNextUpdate(mood[4]);
    }
}

internal sealed partial class StudioPanel {
    readonly float[] mood={50,0,0,0,0};
    string moodOwner;
    void CheatsPage(){
        bool here=room.Sandbox&&!room.Busy&&Current?.Present==true;
        var money=Cheats.Money;
        Text(24,163,220,"Money   "+(money.HasValue?"$"+money.Value.ToString("N0"):"—"),Color.white);
        foreach(var (x,amount) in new[]{(250,1000),(348,10000),(446,100000)})
            if(Press(x,160,88,"+"+(amount/1000)+"k",false,here&&money.HasValue))
                notice=Cheats.AddMoney(amount)?null:"Your wallet isn't available in this scene.";
        var live=Current?.Mood;
        if(live!=null&&moodOwner!=Current.Id){moodOwner=Current.Id;Array.Copy(room.HeldMood??live,mood,mood.Length);}
        for(int i=0;i<mood.Length;i++){
            float y=211+i*35;
            Text(24,y,100,Cheats.Names[i],Color.white);
            mood[i]=Mathf.Round(GUI.HorizontalSlider(new Rect(130,y+8,270,20),mood[i],0,100));
            Text(414,y,120,mood[i]+"   now "+(live==null?"—":live[i].ToString("F0")),Accent);
        }
        if(room.HeldMood!=null)Array.Copy(mood,room.HeldMood,mood.Length);
        if(Press(24,392,164,"Set mood",false,here))Current.SetMood(mood);
        if(Press(197,392,164,"Calm her",false,here)){
            mood[0]=Mathf.Max(mood[0],60);mood[2]=mood[3]=mood[4]=0;Current.SetMood(mood);
        }
        if(Press(370,392,164,room.HeldMood!=null?"Keep mood  ·  On":"Keep mood  ·  Off",room.HeldMood!=null,here))
            room.HeldMood=room.HeldMood==null?(float[])mood.Clone():null;
        Text(24,436,510,"Keep mood holds these values in the office and in jobs.",Soft,34);
    }
}
