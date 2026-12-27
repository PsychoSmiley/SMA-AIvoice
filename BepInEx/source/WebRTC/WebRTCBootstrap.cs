using System.Reflection;
namespace Unity.WebRTC;
public static class WebRTCBootstrap {
    public static void Initialize(){
        if(WebRTC.Context!=null)return;
        typeof(WebRTC).GetMethod("RuntimeInitializeOnLoadMethod",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        ContextManager.Init();
    }
    public static void ReadAudio(AudioStreamTrack track,float[] samples)=>track._streamRenderer.SetData(samples,1,24000);
}
