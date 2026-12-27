using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using U=UnityEngine.Object;
namespace StudioVoice;

// Session-only grading. Never modify the game's shared profile or saved graphics settings.
internal sealed class RoomLight {
    Volume volume;
    public void Start(Camera source){
        if(volume||!source)return;
        var hd=source.GetComponent<HDAdditionalCameraData>();
        if(!hd)return;
        var layer=(hd.volumeLayerMask.value&(1<<29))!=0?29:1;
        var obj=new GameObject("StudioVoice / Room color"){layer=layer,hideFlags=HideFlags.DontSave};
        volume=obj.AddComponent<Volume>();volume.isGlobal=true;volume.priority=20000;volume.weight=1;
        var profile=volume.profile;
        var tone=profile.Add<Tonemapping>();tone.mode.Override(TonemappingMode.ACES);
        var fog=profile.Add<Fog>();fog.enabled.Override(false);
        var bloom=profile.Add<Bloom>();bloom.intensity.Override(0.03f);
        var balance=profile.Add<WhiteBalance>();balance.temperature.Override(-16);
        var color=profile.Add<ColorAdjustments>();color.contrast.Override(4f);color.postExposure.Override(-.14f);
    }
    public void Clear(){if(volume)U.Destroy(volume.gameObject);volume=null;}
}