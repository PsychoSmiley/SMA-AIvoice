using System;
using System.Collections.Generic;
using UnityEngine;
using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.Dependentes.Controllers.Interacciones;
using Bone=UnityEngine.HumanBodyBones;
namespace StudioVoice;
internal sealed class Rig {
    readonly FemaleChar body;
    readonly InteraccionController interactions;
    bool HandBusy=>interactions&&interactions.isActiveAndEnabled&&
        interactions.InteractuandoEnLayers(RootMotion.FinalIK.FullBodyBipedEffector.RightHand,Assets.IKLayerFlag.todos);
    public bool Gesturing=>gesture!=null;
    public void ReleaseHand(){gesture=null;weight=until=0;framed=shape=false;}
    readonly Transform head,upper,lower,hand;
    readonly Transform[,] fingers=new Transform[5,3];
    readonly List<(Transform bone,Quaternion local)> saved=new();
    float yaw,pitch,dy,dp,until,weight;
    int raise,pull,twist;
    int nextRaise,nextPull,nextTwist;
    bool available,framed,shape;
    string gesture;
    public int Yaw=>Mathf.RoundToInt(dy);
    public int Pitch=>Mathf.RoundToInt(dp);
    public bool Face {get;private set;}
    public object Hand=>weight<.5f||gesture==null?null:new {gesture,framed,shape,height=raise,inward=pull,turn=twist};
    public Rig(FemaleChar f){
        interactions=f.transform.root.GetComponentInChildren<InteraccionController>();
        body=f;head=f.bones?.head?.transform;
        var a=f.bodyAnimator;if(!a||!a.isHuman)return;
        if(!head)head=a.GetBoneTransform(Bone.Head);
        upper=a.GetBoneTransform(Bone.RightUpperArm);lower=a.GetBoneTransform(Bone.RightLowerArm);hand=a.GetBoneTransform(Bone.RightHand);
        if(!upper||!lower||!hand)return;
        for(int i=0;i<5;i++)for(int j=0;j<3;j++){
            fingers[i,j]=a.GetBoneTransform((Bone)((int)Bone.RightThumbProximal+i*3+j));
            if(!fingers[i,j])return;
        }
        available=true;
    }
    public void Choices(Action<string,string,Func<string>> add){
        if(head){
            foreach(var key in new[]{"lookRight","lookLeft","lookUp","lookDown","center","observe"})
                add(key,key=="observe"?"Visual practice":key,()=>Command(key));
        }
        if(!available||!upper||!lower||!hand||HandBusy)return;
        foreach(var key in new[]{"peace","wave","point","fist","pinch","flatPalm","grip","openPalm","relaxHand"})
            add(key,key=="peace"?"Peace sign":key,()=>Command(key));
        if(Hand!=null)foreach(var key in new[]{"handUp","handDown","handIn","handOut","handTurn"})add(key,key,()=>Command(key));
    }
    public void Center(){yaw=pitch=0;}
    public void Look(float x,float y){
        yaw=Mathf.Clamp(yaw+x,-62,62);
        pitch=Mathf.Clamp(pitch-y,-32,45);
    }
    public void SetOffsets(int r,int p,int t){nextRaise=Mathf.Clamp(r,-2,3);nextPull=Mathf.Clamp(p,-2,3);nextTwist=Mathf.Clamp(t,0,3);}
    string Command(string key){
        switch(key){
            case "lookRight":yaw+=20;break;
            case "lookLeft":yaw-=20;break;
            case "lookUp":pitch-=14;break;
            case "lookDown":pitch+=14;break;
            case "center":yaw=pitch=0;break;
            case "handUp":raise++;break;
            case "handDown":raise--;break;
            case "handIn":pull++;break;
            case "handOut":pull--;break;
            case "handTurn":twist=(twist+1)%4;break;
            case "relaxHand":ReleaseHand();return "Hand released.";
            case "observe":return "Look at the current image.";
            default:
                gesture=key;until=Time.unscaledTime+(key=="peace"?14:4);
                raise=key=="peace"?nextRaise:2;pull=key=="peace"?nextPull:1;twist=nextTwist;
                shape=framed=false;return "Hand gesture started";
        }
        yaw=Mathf.Clamp(yaw,-62,62);pitch=Mathf.Clamp(pitch,-32,32);
        raise=Mathf.Clamp(raise,-2,3);pull=Mathf.Clamp(pull,-2,3);
        return "Input applied. Check the next view.";
    }
    void Save(Transform b)=>saved.Add((b,b.localRotation));
    public void Restore(){
        foreach(var item in saved)if(item.bone)item.bone.localRotation=item.local;
        saved.Clear();
    }
    public void Reset(){Restore();ReleaseHand();yaw=pitch=dy=dp=0;}
    void Aim(Transform a,Transform b,Vector3 direction){
        Save(a);
        var target=Quaternion.FromToRotation(b.position-a.position,direction)*a.rotation;
        a.rotation=Quaternion.Slerp(a.rotation,target,weight);
    }
    public void Draw(Vector3? sight=null){
        float dt=Time.unscaledDeltaTime;
        var right=Vector3.Cross(Vector3.up,body.worldViewDirection).normalized;
        dy=Mathf.MoveTowards(dy,yaw,dt*120);dp=Mathf.MoveTowards(dp,pitch,dt*90);
        if(head&&(dy!=0||dp!=0)){
            Save(head);head.rotation=Quaternion.AngleAxis(dy,Vector3.up)*Quaternion.AngleAxis(dp,right)*head.rotation;
        }
        if(head&&sight.HasValue){
            // Apply the same look direction to the visible head and eye camera.
            if(dy==0&&dp==0)Save(head);
            head.rotation=Quaternion.FromToRotation(body.worldViewDirection,sight.Value)*head.rotation;
        }
        if(gesture!=null&&HandBusy){ReleaseHand();StudioLog.Note("Hand","Native animation took over");}
        weight=Mathf.MoveTowards(weight,Time.unscaledTime<until?1:0,dt*3.2f);
        if(!available||weight<=0||!upper||!lower||!hand){ReleaseHand();return;}
        for(int i=0;i<5;i++)for(int j=0;j<3;j++)if(!fingers[i,j]){
            available=false;ReleaseHand();return;
        }
        var front=Vector3.ProjectOnPlane(body.rotacion*Vector3.forward,Vector3.up).normalized;
        right=Vector3.Cross(Vector3.up,front);
        Aim(upper,lower,front*.68f+right*(.36f-pull*.17f)-Vector3.up*(.38f-raise*.17f));
        Aim(lower,hand,Vector3.up+front*.18f+right*(gesture=="wave"?.25f*Mathf.Sin(Time.unscaledTime*7):.04f));
        Save(hand);
        var dir=fingers[2,0].position-hand.position;
        var across=fingers[1,0].position-fingers[4,0].position;
        var normal=Vector3.Cross(dir,across);
        var palm=Quaternion.AngleAxis(twist*45,Vector3.up)*front;
        if(normal.sqrMagnitude>1e-10f){
            var dest=Quaternion.LookRotation(palm,Vector3.up)*Quaternion.Inverse(Quaternion.LookRotation(normal,dir))*hand.rotation;
            hand.rotation=Quaternion.Slerp(hand.rotation,dest,weight);
        }
        for(int i=1;i<=4;i++){
            bool fold=gesture=="fist"||gesture=="grip"||gesture=="point"&&i>1||gesture=="peace"&&i>2;
            // Positive rotation about the palm normal points toward the index.
            float spread=gesture=="peace"?(i==1?14:i==2?-12:0):gesture=="flatPalm"?0:4*(2-i);
            float curl=fold?55:gesture=="pinch"&&i==1?42:0;
            var up=Quaternion.AngleAxis(spread,palm)*Vector3.up;
            var hinge=Vector3.Cross(up,palm);
            for(int j=0;j<3;j++){
                var a=fingers[i,j];var b=fingers[i,Math.Min(j+1,2)];
                var aim=Quaternion.AngleAxis(curl*(j==0?1:j==1?2.45f:3.3f),hinge)*up;
                if(j<2)Aim(a,b,aim);
                else{Save(a);a.rotation=Quaternion.AngleAxis(curl*.8f*weight,hinge)*a.rotation;}
            }
        }
        if(gesture=="pinch")Aim(fingers[0,0],fingers[0,1],fingers[1,2].position-fingers[0,0].position);
    }
    public void Inspect(Camera c,bool mirror){
        bool Visible(Transform t){
            if(!t)return false;
            var point=t.position;
            if(mirror&&!StudioMirror.ReflectInPane(c.transform.position,ref point))return false;
            var p=c.WorldToViewportPoint(point);
            return p.z>.065f&&p.x>.02f&&p.x<.98f&&p.y>.02f&&p.y<.98f;
        }
        Face=Visible(head);
        if(!available||weight<.96f){framed=shape=false;return;}
        framed=Visible(hand)&&Visible(fingers[1,2])&&Visible(fingers[2,2]);
        float Bend(int i)=>Vector3.Angle(fingers[i,1].position-fingers[i,0].position,fingers[i,2].position-fingers[i,1].position);
        var separation=fingers[1,0].position-fingers[2,0].position;
        var tips=fingers[1,2].position-fingers[2,2].position;
        shape=Bend(1)<36&&Bend(2)<36&&Bend(3)>40&&Vector3.Dot(tips,separation)>separation.sqrMagnitude&&
            Vector3.Angle(fingers[1,2].position-fingers[1,0].position,fingers[2,2].position-fingers[2,0].position)>8;
    }
}
