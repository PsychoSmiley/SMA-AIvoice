using Assets._ReusableScripts.CuchiCuchi;
using Assets._ReusableScripts.CuchiCuchi.Ropa;
using UnityEngine;
using U=UnityEngine.Object;

namespace StudioVoice;

// Cheongsam 1.0.2 has about 1 mm clearance at the upper hip in the bind pose.
// Only the renderer gets a temporary copy. Skeleton, seams, length and outfit
// visibility remain under the game's control.
internal sealed class SeatedFit {
    const string Skirt="manniakk.clothing.cheongsambottom",Inner="manniakk.clothing.cheongsamunderwear";
    FemaleChar actor;
    PiezaDeRopaBase outer,inner;
    SkinnedMeshRenderer renderer;
    Mesh original,fitted;
    float next;
    string status;

    void Note(string message){
        if(status==message)return;
        status=message;
        StudioLog.Note("Seated fit",message);
    }
    public void Update(FemaleChar body,bool hospital,string pose){
        if(!hospital||!body||pose!="Anim_Sentada_ApoyoPelvis"&&pose!="Anim_Sentada_ApoyoPelvisManos"){
            if(actor||fitted)Clear();
            return;
        }
        if(actor!=body){Clear();actor=body;}
        if(fitted){
            if(renderer&&renderer.sharedMesh==fitted&&outer&&outer.isActiveAndEnabled&&inner&&inner.isActiveAndEnabled)return;
            Release();
        }
        if(Time.unscaledTime<next)return;
        next=Time.unscaledTime+1;
        var wear=body.GetComponentInChildren<ConjuntoDeRopaLoader>();
        if(!wear||wear.character!=body||wear.isLoadingConjunto||!wear.isStared){Note("Waiting for outfit");return;}
        var pieces=wear.piezasPuestasPorId;
        if(pieces==null||!pieces.TryGetValue(Skirt,out outer)||!pieces.TryGetValue(Inner,out inner)||
            !outer||!inner||!outer.isActiveAndEnabled||!inner.isActiveAndEnabled||
            !outer.skinIsAdded||!inner.skinIsAdded||outer.owner!=inner.owner){
            Note("Skipped unmatched outfit");return;
        }
        renderer=outer.skinnedMeshRenderer;
        original=renderer?renderer.sharedMesh:null;
        var lining=inner.skinnedMeshRenderer?inner.skinnedMeshRenderer.sharedMesh:null;
        if(!original||!lining||!original.isReadable||original.vertexCount!=17209||lining.vertexCount!=3281||
            original.blendShapeCount!=2||Mathf.Abs(lining.bounds.center.y-1.0124f)>.02f){
            Note("Skipped unknown mesh revision");return;
        }
        try{
            var points=original.vertices;
            var center=lining.bounds.center;
            for(int i=0;i<points.Length;i++){
                var p=points[i];
                if(p.y<=.94f)continue;
                var radial=new Vector3(p.x-center.x,0,p.z-center.z);
                points[i]+=radial.normalized*(.005f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.94f,1.05f,p.y)));
            }
            fitted=U.Instantiate(original);
            fitted.hideFlags=HideFlags.DontSave;
            fitted.vertices=points;
            fitted.RecalculateBounds();
            Swap(fitted);
            Note("Applied 5 mm seated hip clearance");
        }catch(System.Exception e){
            Release();Note("Skipped "+e.GetType().Name);
        }
    }
    void Swap(Mesh mesh){
        float first=renderer.GetBlendShapeWeight(0),second=renderer.GetBlendShapeWeight(1);
        renderer.sharedMesh=mesh;
        renderer.SetBlendShapeWeight(0,first);renderer.SetBlendShapeWeight(1,second);
    }
    void Release(){
        if(fitted){
            if(renderer&&original&&renderer.sharedMesh==fitted)Swap(original);
            U.Destroy(fitted);
        }
        renderer=null;original=fitted=null;outer=inner=null;
    }
    public void Clear(){
        Release();actor=null;next=0;status=null;
    }
}
