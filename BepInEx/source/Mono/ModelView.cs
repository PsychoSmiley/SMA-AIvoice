using Assets;
using Assets._ReusableScripts;
using Assets._ReusableScripts.CuchiCuchi;
using Assets.SingletonesAndSystemasGlobales.AbstractLayer.Globales;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using U=UnityEngine.Object;

namespace StudioVoice;

// The original main camera stays on Alex. Guided play gets a separate player view.
internal sealed class ModelView {
    Camera eyes,source;
    Character actorBody;
    PlayerInputProxy proxy;
    float nextSpriteCheck;
    Renderer cover;
    bool previousCover,preview,positioned,applied;
    Transform jaw,head;
    Quaternion previousJaw,previousHead;
    float mouth,turn;
    ModificadorDeBool input;
    public Camera CameraForPlayer=>eyes&&eyes.enabled?eyes:Actor.SourceCamera();
    public string Mode=>eyes&&eyes.enabled?"Model eyes":preview?"Pose preview":"Photographer";
    public void TogglePreview(){preview=!preview;positioned=false;}
    public void Restore(){
        if(applied){
            if(jaw)jaw.localRotation=previousJaw;
            if(head)head.localRotation=previousHead;
        }
        applied=false;
    }
    public void Control(Actor actor,MonoBehaviour owner){
        var current=actor.Guided&&Singleton<PlayerInputProxy>.IsInScene?Singleton<PlayerInputProxy>.instance:null;
        if(proxy!=current||!current){
            input?.TryRemoverDeOwner(true);input=null;proxy=current;
        }
        if(!actor.Guided){if(eyes)eyes.enabled=false;return;}
        if(input==null&&proxy){
            input=proxy.activoModificableOverallAND.ObtenerModificadorNotNull(owner);
            input.valor.valor=false;
            StudioLog.Note("input","Model controls active. Native movement = "+proxy.movementActivado);
        }
        if(!proxy||!Application.isFocused||Time.timeScale<=0){
            actor.InputModel(Vector2.zero,Vector2.zero,0,false);return;
        }
        float Key(KeyCode key,KeyCode arrow)=>(Input.GetKey(key)||Input.GetKey(arrow))?1:0;
        var axis=new Vector2(Key(KeyCode.D,KeyCode.RightArrow)-Key(KeyCode.A,KeyCode.LeftArrow),
            Key(KeyCode.W,KeyCode.UpArrow)-Key(KeyCode.S,KeyCode.DownArrow));
        var look=new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y"));
        int body=Input.GetKeyDown(KeyCode.Q)?-1:Input.GetKeyDown(KeyCode.E)?1:0;
        actor.InputModel(Vector2.ClampMagnitude(axis,1),look,body,Input.GetKeyDown(KeyCode.C));
    }
    void Create(Camera main){
        if(eyes){eyes.enabled=false;U.Destroy(eyes.gameObject);}
        positioned=false;source=main;
        var obj=new GameObject("StudioVoice / Model eyes");
        eyes=obj.AddComponent<Camera>();eyes.enabled=false;
        eyes.CopyFrom(main);eyes.enabled=false;
        var hd=main.GetComponent<HDAdditionalCameraData>();
        if(hd)hd.CopyTo(obj.AddComponent<HDAdditionalCameraData>());
        eyes.targetTexture=null;eyes.stereoTargetEye=StereoTargetEyeMask.None;
        eyes.depth=main.depth+5;eyes.rect=new Rect(0,0,1,1);
        eyes.nearClipPlane=.09f;eyes.fieldOfView=66;
        eyes.ResetWorldToCameraMatrix();eyes.ResetProjectionMatrix();eyes.ResetCullingMatrix();
    }
    void Animate(Character alex,Actor actor,float lip){
        if(!(alex is AnimatorCharacter a))return;
        if(!jaw)jaw=a.bones?.jaw?.transform;
        if(!head)head=a.bones?.head?.transform;
        applied=true;
        var facing=Vector3.ProjectOnPlane(alex.rotacion*Vector3.forward,Vector3.up);
        var target=Vector3.ProjectOnPlane(actor.Eye-alex.worldHeadPosition,Vector3.up);
        turn=Mathf.MoveTowards(turn,Mathf.Clamp(Vector3.SignedAngle(facing,target,Vector3.up),-55,55),Time.unscaledDeltaTime*90);
        if(head){
            previousHead=head.localRotation;
            head.rotation=Quaternion.AngleAxis(turn,Vector3.up)*head.rotation;
        }
        if(jaw){
            previousJaw=jaw.localRotation;
            mouth=Mathf.MoveTowards(mouth,lip,Time.unscaledDeltaTime*13);
            jaw.rotation=Quaternion.AngleAxis(mouth*11,Vector3.Cross(Vector3.up,alex.worldViewDirection).normalized)*jaw.rotation;
        }
    }
    public void Draw(Actor actor,float lip){
        var alex=MainChar.current;
        var main=Actor.SourceCamera();
        if(actorBody!=alex){
            Restore();
            if(cover)cover.forceRenderingOff=previousCover;
            actorBody=alex;cover=null;jaw=head=null;mouth=turn=nextSpriteCheck=0;positioned=false;
        }
        if(!main||!alex){if(eyes)eyes.enabled=false;return;}
        if(!cover&&Time.unscaledTime>=nextSpriteCheck){
            nextSpriteCheck=Time.unscaledTime+1;
            foreach(var sprite in alex.transform.root.GetComponentsInChildren<SpriteRenderer>(true)){
                if(!sprite.transform.parent||sprite.transform.parent.name!="HideFace")continue;
                cover=sprite;previousCover=cover.forceRenderingOff;cover.forceRenderingOff=true;break;
            }
        }
        if(!actor.Guided)return;
        Animate(alex,actor,lip);
        if(!eyes||source!=main)Create(main);
        eyes.enabled=!preview;
        if(preview)return;
        var rotation=actor.Eyes;
        var desired=actor.Eye+rotation*Vector3.forward*.07f;
        var pos=eyes.transform.position;
        // Stabilize breathing without feeding the camera's own rotation back into the rig.
        if(!positioned||(desired-pos).sqrMagnitude>.8f)pos=desired;
        else if((desired-pos).sqrMagnitude>.000324f)pos=Vector3.Lerp(pos,desired,1-Mathf.Exp(-16*Time.unscaledDeltaTime));
        eyes.transform.SetPositionAndRotation(pos,rotation);
        positioned=true;
    }
    public void Clear(){
        Restore();preview=positioned=false;mouth=turn=0;jaw=head=null;
        if(cover)cover.forceRenderingOff=previousCover;
        cover=null;source=null;actorBody=null;nextSpriteCheck=0;
        input?.TryRemoverDeOwner(true);input=null;proxy=null;
        if(eyes){eyes.enabled=false;U.Destroy(eyes.gameObject);}
        eyes=null;
    }
}
