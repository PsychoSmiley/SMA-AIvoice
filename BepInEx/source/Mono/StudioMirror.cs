using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using U=UnityEngine.Object;

namespace StudioVoice;

internal sealed class StudioMirror {
    const float Width=5.24f,Height=2.65f;
    static readonly Vector3 Center=new(8.47f,62.88f,2.40f);
    static readonly int Map=Shader.PropertyToID("_EmissiveColorMap");
    GameObject frame;
    Mesh mesh;
    MeshRenderer surface;
    Material casework,trim,glass;
    Camera reflection,eyeReflection;
    RenderTexture screen,lens;
    float next;
    bool attempted,failed;
    const float W=Width*.5f-.02f,H=Height*.5f-.02f;
    static readonly Rect Pane=Rect.MinMaxRect(-W,-H,W,H);
    Rect screenView=Pane,activeView=Pane;
    Vector2[] uv;
    readonly Plane[] planes=new Plane[6];
    public static Vector3 Sight(Vector3 eye)=>new Vector3(Mathf.Clamp(eye.x,Center.x-Width*.5f+.18f,Center.x+Width*.5f-.18f),Center.y+.03f,Center.z)-eye;
    public static bool ReflectInPane(Vector3 eye,ref Vector3 point){
        float depth=point.z-Center.z,view=eye.z-Center.z;
        if(depth<=0||view<=0)return false;
        point.z=Center.z-depth;
        var hit=Vector3.Lerp(eye,point,view/(depth+view))-Center;
        return Mathf.Abs(hit.x)<W&&Mathf.Abs(hit.y)<H;
    }
    public static float InspectionFov(Vector3 eye)=>Mathf.Clamp(2*Mathf.Atan(1.33f/Mathf.Max(1f,2*(eye.z-Center.z)))*Mathf.Rad2Deg,20f,75f);
    public static Vector3 StandPoint=>new(9.32f,61.5f,4.63f);
    public bool Ready=>!failed&&frame&&surface&&reflection&&eyeReflection;
    static Material Unlit(Color color,float intensity=1f){
        var mat=new Material(Shader.Find("HDRP/Unlit")){hideFlags=HideFlags.DontSave};
        mat.SetColor("_UnlitColor",Color.black);
        mat.SetFloat("_EmissiveExposureWeight",0);
        color*=intensity;color.a=1;mat.SetColor("_EmissiveColor",color);return mat;
    }
    static RenderTexture Texture(int w,int h,bool hdr=false){
        var t=new RenderTexture(w,h,24,hdr?RenderTextureFormat.ARGBHalf:RenderTextureFormat.ARGB32,hdr?RenderTextureReadWrite.Linear:RenderTextureReadWrite.sRGB){wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.DontSave,filterMode=FilterMode.Bilinear};
        t.Create();return t;
    }
    public void Start(Camera source,Actor actor){
        if(attempted||!source||Mathf.Abs(actor.Eye.y-Center.y)>3)return;
        attempted=true;
        try{
            mesh=HospitalMirror.Create(Width,Height);mesh.MarkDynamic();uv=mesh.uv;
            frame=new GameObject("StudioVoice / Dressing mirror");
            frame.transform.position=Center;
            frame.AddComponent<MeshFilter>().sharedMesh=mesh;
            surface=frame.AddComponent<MeshRenderer>();surface.shadowCastingMode=ShadowCastingMode.Off;
            casework=Unlit(new Color(.07f,.05f,.04f));
            trim=Unlit(new Color(.72f,.55f,.34f));
            glass=Unlit(Color.white,1.3f);
            glass.EnableKeyword("_EMISSIVE_COLOR_MAP");
            screen=Texture(1920,960);lens=Texture(1152,576,true);
            glass.SetTexture(Map,screen);
            surface.sharedMaterials=new[]{casework,trim,glass};
            reflection=CreateCamera(source,true);eyeReflection=CreateCamera(source,false);
            var goLight=new GameObject("StudioVoice / Mirror light");goLight.transform.SetParent(frame.transform,false);
            goLight.transform.localPosition=new Vector3(.17f,.99f,.09f);
            goLight.transform.rotation=Quaternion.LookRotation(new Vector3(.27f,-.35f,1));
            var lamp=goLight.AddComponent<Light>();lamp.type=LightType.Spot;lamp.spotAngle=74;lamp.range=7;
            lamp.shadows=LightShadows.None;lamp.color=new Color(1f,.96f,.9f);
            goLight.AddComponent<HDAdditionalLightData>().SetIntensity(1150f,LightUnit.Lumen);
            StudioLog.Note("Mirror","Hospital mirror loaded");
        }catch(Exception e){Debug.LogWarning("StudioVoice mirror "+e);Clear();attempted=true;}
    }
    Camera CreateCamera(Camera source,bool display){
        var go=new GameObject(display?"StudioVoice / Player reflection":"StudioVoice / Eye reflection");go.transform.SetParent(frame.transform,false);
        var reflection=go.AddComponent<Camera>();reflection.enabled=false;reflection.CopyFrom(source);reflection.enabled=false;
        var hd=source.GetComponent<HDAdditionalCameraData>();
        if(hd){
            var data=go.AddComponent<HDAdditionalCameraData>();hd.CopyTo(data);
            data.antialiasing=HDAdditionalCameraData.AntialiasingMode.None;
            // The main camera and the NPC camera expose unlit objects differently.
            // Only the main player sees a display-referred texture. Keep lens input linear.
            data.customRenderingSettings=true;
            foreach(var field in new[]{FrameSettingsField.Postprocess,FrameSettingsField.ExposureControl,
                FrameSettingsField.SSR,FrameSettingsField.PlanarProbe,FrameSettingsField.MotionVectors,
                FrameSettingsField.DepthOfField,FrameSettingsField.Bloom}){
                bool on=display&&(field==FrameSettingsField.Postprocess||field==FrameSettingsField.ExposureControl);
                data.renderingPathCustomFrameSettings.SetEnabled(field,on);
                data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field]=true;
            }
        }
        reflection.useOcclusionCulling=false;reflection.stereoTargetEye=StereoTargetEyeMask.None;
        reflection.allowMSAA=false;reflection.allowDynamicResolution=false;
        reflection.rect=new Rect(0,0,1,1);reflection.aspect=2;
        reflection.ResetWorldToCameraMatrix();reflection.ResetCullingMatrix();
        return reflection;
    }
    bool Render(Camera eye,RenderTexture output){
        var reflection=output==screen?this.reflection:eyeReflection;
        if(!Ready||!eye)return false;
        Vector3 viewer=eye.transform.position;
        float d=viewer.z-Center.z;
        if(d<.04f)return false;
        GeometryUtility.CalculateFrustumPlanes(eye,planes);
        if(!GeometryUtility.TestPlanesAABB(planes,surface.bounds))return false;
        var crop=VisibleArea(d);
        if(!output.IsCreated())output.Create();
        // Camera behind the glass. The off-axis frustum runs through the four
        // physical corners of the pane. Its near plane clips the wall behind it.
        float x=Center.x-viewer.x,y=Center.y-viewer.y;
        float near=d+.02f,k=near/d,far=d+38;
        reflection.transform.SetPositionAndRotation(new Vector3(viewer.x,viewer.y,Center.z-d),Quaternion.identity);
        reflection.targetTexture=output;reflection.nearClipPlane=near;reflection.farClipPlane=far;
        reflection.cullingMask=eye.cullingMask;
        reflection.projectionMatrix=Matrix4x4.Frustum((x+crop.xMin)*k,(x+crop.xMax)*k,(y+crop.yMin)*k,(y+crop.yMax)*k,near,far);
        var old=RenderTexture.active;
        surface.forceRenderingOff=true;
        try{reflection.Render();}
        catch(Exception e){
            failed=true;surface.enabled=false;Debug.LogWarning("StudioVoice mirror disabled "+e.Message);return false;
        }finally{surface.forceRenderingOff=false;RenderTexture.active=old;}
        if(output==screen)screenView=crop;
        Bind(output,crop);
        return true;
    }
    // When the viewer is close, spend the texture resolution on the visible pane.
    readonly Vector3[] corners=new Vector3[12],clipped=new Vector3[12];
    Rect VisibleArea(float distance){
        // Clip the pane itself. At oblique angles a viewport corner can face away from the wall.
        var a=corners;var b=clipped;
        int n=4;
        for(int i=0;i<4;i++)a[i]=Center+new Vector3(i<2?-W:W,i==0||i==3?-H:H,0);
        foreach(var plane in planes){
            int count=0;
            var prev=a[n-1];float from=plane.GetDistanceToPoint(prev);
            for(int i=0;i<n;i++){
                float to=plane.GetDistanceToPoint(a[i]);
                if((from<0)!=(to<0))b[count++]=Vector3.Lerp(prev,a[i],from/(from-to));
                if(to>=0)b[count++]=a[i];
                prev=a[i];from=to;
            }
            if(count<3)return Pane;
            n=count;(a,b)=(b,a);
        }
        var lo=Pane.max;var hi=Pane.min;
        for(int i=0;i<n;i++){
            Vector2 p=a[i]-Center;
            lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);
        }
        var pad=Vector2.one*(.15f+.06f*distance);
        lo=Vector2.Max(lo-pad,Pane.min);hi=Vector2.Min(hi+pad,Pane.max);
        if(hi.x-lo.x<.05f||hi.y-lo.y<.05f)return Pane;
        return Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
    }
    void Bind(RenderTexture texture,Rect crop){
        glass.SetTexture(Map,texture);
        glass.SetColor("_EmissiveColor",texture==screen?new Color(1.3f,1.3f,1.3f):new Color(.94f,.94f,.94f));
        if(activeView==crop)return;
        activeView=crop;
        for(int i=0;i<4;i++){
            float x=i<2?-W:W,y=i==0||i==3?-H:H;
            uv[20+i]=new Vector2((x-crop.xMin)/crop.width,(y-crop.yMin)/crop.height);
        }
        mesh.uv=uv;
    }
    public void Draw(Camera eye){
        if(!Ready||Time.unscaledTime<next)return;
        next=Time.unscaledTime+1f/30;
        Render(eye,screen);
    }
    public bool ForLens(Camera eye)=>Render(eye,lens);
    public void Restore(){if(Ready)Bind(screen,screenView);}
    static void Release(RenderTexture t){if(t){t.Release();U.Destroy(t);}}
    public void Clear(){
        if(reflection)reflection.targetTexture=null;
        if(eyeReflection)eyeReflection.targetTexture=null;
        if(frame){frame.SetActive(false);U.Destroy(frame);}
        if(mesh)U.Destroy(mesh);
        foreach(var m in new[]{trim,glass,casework})if(m)U.Destroy(m);
        Release(screen);Release(lens);
        frame=null;reflection=eyeReflection=null;surface=null;glass=null;screen=lens=null;mesh=null;casework=trim=null;next=0;attempted=failed=false;uv=null;activeView=screenView=Pane;
    }
}