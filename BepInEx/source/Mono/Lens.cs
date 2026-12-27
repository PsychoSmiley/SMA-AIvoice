using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using U=UnityEngine.Object;
namespace StudioVoice;

// A separate render path avoids sending the desktop, UI or a real camera.
internal sealed class Lens {
    const int W=640,H=360;
    Camera camera;
    RenderTexture target;
    float capturedAt;
    public bool Fresh{get;private set;}
    public RenderTexture Preview=>target&&target.IsCreated()&&Time.unscaledTime-capturedAt<1.5f?target:null;
    Texture2D buffer;
    Transform rig;
    Camera source;
    float next,rotation,aim,zoom=1,zoomTarget=1;
    Vector3 framedSubject,framedView;
    bool established;
    public void Cue(string cue){
        switch(cue){
            case "left":aim=-18;zoomTarget=.86f;break;
            case "right":aim=18;zoomTarget=.89f;break;
            case "wide":aim=0;zoomTarget=1.16f;break;
            case "close":aim=6;zoomTarget=.72f;break;
            default:aim=0;zoomTarget=1;break;
        }
    }
    void Init(Camera source){
        this.source=source;
        var obj=new GameObject("StudioVoice lens");rig=obj.transform;
        camera=obj.AddComponent<Camera>();camera.enabled=false;camera.CopyFrom(source);camera.enabled=false;
        var hd=source.GetComponent<HDAdditionalCameraData>();
        if(hd)hd.CopyTo(obj.AddComponent<HDAdditionalCameraData>());
        target=new RenderTexture(W,H,24){hideFlags=HideFlags.DontUnloadUnusedAsset};target.Create();
        buffer=new Texture2D(W,H,TextureFormat.RGB24,false){hideFlags=HideFlags.DontUnloadUnusedAsset};
        camera.targetTexture=target;camera.allowMSAA=false;camera.allowDynamicResolution=false;
        camera.stereoTargetEye=StereoTargetEyeMask.None;camera.aspect=W/(float)H;
        camera.nearClipPlane=.065f;camera.rect=new Rect(0,0,1,1);
        camera.ResetWorldToCameraMatrix();camera.ResetProjectionMatrix();camera.ResetCullingMatrix();
    }
    public byte[] Tick(Actor actor,StudioMirror mirror,bool upload,bool slow){
        Fresh=false;
        var main=Actor.SourceCamera();
        if(!main||actor.View.sqrMagnitude<.1f)return null;
        if(source!=main||!camera||!target||!buffer||!target.IsCreated()){Clear();Init(main);}
        rotation=Mathf.MoveTowards(rotation,aim,Time.unscaledDeltaTime*18);
        zoom=Mathf.MoveTowards(zoom,zoomTarget,Time.unscaledDeltaTime*.32f);
        if(actor.Guided){
            var subject=actor.Eye-Vector3.up*.42f;
            Vector3 offset=Vector3.ProjectOnPlane(main.transform.position-subject,Vector3.up);
            if(offset.sqrMagnitude<.2f)offset=Vector3.ProjectOnPlane(actor.View,Vector3.up);
            var view=Quaternion.AngleAxis(rotation,Vector3.up)*offset.normalized;
            if(!established){framedSubject=subject;framedView=view;established=true;}
            var smooth=1-Mathf.Exp(-6*Time.unscaledDeltaTime);
            if((subject-framedSubject).sqrMagnitude>.0004f)framedSubject=Vector3.Lerp(framedSubject,subject,smooth);
            if(Vector3.Angle(framedView,view)>.6f)framedView=Vector3.Slerp(framedView,view,smooth).normalized;
            var at=framedSubject+framedView*(2.15f*zoom)+Vector3.up*.43f;
            rig.SetPositionAndRotation(at,Quaternion.LookRotation(framedSubject-at));
            camera.fieldOfView=55;
        }else{
            var normal=actor.Looking?StudioMirror.InspectionFov(actor.Eye):85f;
            camera.fieldOfView=Mathf.MoveTowards(camera.fieldOfView,normal,Time.unscaledDeltaTime*110);
            rig.SetPositionAndRotation(actor.Eye+actor.View.normalized*.035f,Quaternion.LookRotation(actor.View,Vector3.up));
        }
        if(Time.unscaledTime<next)return null;
        next=Time.unscaledTime+(slow?1f:.125f);
        try{
            actor.InMirror=mirror.ForLens(camera);
            actor.Inspect(camera);
            camera.Render();
            capturedAt=Time.unscaledTime;
            Fresh=true;
        }finally{mirror.Restore();}
        if(!upload||!buffer||!target||!target.IsCreated())return null;
        var old=RenderTexture.active;
        try{
            // JPEG reads CPU pixels. Uploading them back to the GPU wastes a full frame copy.
            RenderTexture.active=target;buffer.ReadPixels(new Rect(0,0,W,H),0,0,false);
            return ImageConversion.EncodeToJPG(buffer,78);
        }finally{RenderTexture.active=old;}
    }
    public void Clear(){
        if(camera){camera.enabled=false;camera.targetTexture=null;U.Destroy(camera.gameObject);}
        if(target){target.Release();U.Destroy(target);}
        if(buffer)U.Destroy(buffer);
        source=camera=null;target=null;buffer=null;next=rotation=aim=0;zoom=zoomTarget=1;established=false;
    }
}
