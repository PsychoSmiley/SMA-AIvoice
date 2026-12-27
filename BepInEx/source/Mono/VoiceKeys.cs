using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Linq;

namespace StudioVoice;

// The key is never stored in BepInEx configuration, Unity prefs or the game save.
// User-scope DPAPI protects the file at rest. Other processes running as this user
// (including other mods) are still inside the trust boundary.
internal static class VoiceKeys {
    static string PathFor(string provider)=>Path.Combine(Room.Home,provider=="openai"?"openai.dpapi":"gemini.dpapi");
    public static bool Stored(string provider)=>File.Exists(PathFor(provider));
    public static void Forget(string provider)=>File.Delete(PathFor(provider));
    public static bool Valid(string key,string provider)=>
        key!=null&&key.Length>=24&&key.Length<=512&&!key.Any(c=>c<'!'||c>'~')&&
        !key.StartsWith("sk-admin-",StringComparison.Ordinal)&&
        (provider=="openai"?key.StartsWith("sk-proj-",StringComparison.Ordinal)||key.StartsWith("sk-svcacct-",StringComparison.Ordinal):
         key.StartsWith("AI",StringComparison.Ordinal)||key.StartsWith("AQ.",StringComparison.Ordinal));
    public static string Load(string provider){
        var path=PathFor(provider);
        if(!File.Exists(path))return null;
        var plain=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        try{
            var key=Encoding.UTF8.GetString(plain);
            if(!Valid(key,provider))throw new InvalidDataException();
            return key;
        }finally{Array.Clear(plain,0,plain.Length);}
    }
    public static void Save(string provider,string key){
        if(!Valid(key,provider))throw new InvalidDataException();
        var plain=Encoding.UTF8.GetBytes(key);
        try{
            var encrypted=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
            File.WriteAllBytes(PathFor(provider),encrypted);
        }finally{Array.Clear(plain,0,plain.Length);}
    }
}
