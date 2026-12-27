using System;
using System.Collections.Generic;
using System.Linq;
using Assets._ReusableScripts.CuchiCuchi.Ropa;
using Kind=Assets._ReusableScripts.CuchiCuchi.Ropa.MapaDeRopa.TipoDePrenda;

namespace StudioVoice;

// Use the outfit loader's visibility switches. Never destroy a piece or edit the save.
internal sealed class Wardrobe {
    readonly IRopaManager wear;
    readonly List<string> worn=new();
    static readonly HashSet<string> outerSlots=new(){"Top","Jacket","Dress","Bottom","Swimsuit","Shoes","Socks","Gloves","Hat"};
    public Wardrobe(IRopaManager manager){wear=manager;}
    public bool Ready=>wear!=null&&!(wear is UnityEngine.Object obj&&!obj)&&
        !wear.isLoadingConjunto&&wear.piezasPuestasPorId?.Count>0;
    public string[] Visible=>worn.ToArray();
    public bool Has(string slot)=>Ready&&worn.Any(id=>wear.piezasPuestasPorId.TryGetValue(id,out var p)&&p&&Slot(p)==slot);
    public void Read(){
        worn.Clear();
        if(!Ready)return;
        wear.ObtenerPiezasIDs(worn,true);
        worn.Sort(StringComparer.Ordinal);
    }
    static string Slot(PiezaDeRopaBase piece){
        var d=piece.dataDeRopa;
        switch(d.tipoDePrenda){
            case Kind.superior:
                return (piece.cubreFlags&(RopaCubre.nalgas|RopaCubre.vaginaHole|RopaCubre.labiosVaginales))!=0?"Dress":"Top";
            case Kind.superiorExterior:return "Jacket";
            case Kind.inferior:return "Bottom";
            case Kind.underwearSuperior:return "Bra";
            case Kind.underwearInferior:return "Underwear";
            case Kind.underwearSuperiorAccessories:return "UpperLingerieAccessory";
            case Kind.underwearInferiorAccessories:return "LowerLingerieAccessory";
            case Kind.swimsuit:return "Swimsuit";
            case Kind.shoes:return "Shoes";
            case Kind.socks:return "Socks";
            case Kind.glases:return "Glasses";
            case Kind.hat:return "Hat";
            case Kind.gloves:return "Gloves";
            default:return "Accessory";
        }
    }
    static string Name(PiezaDeRopaBase p){
        var name=(p.dataDeRopa.skinName??"").Split('[')[0].Trim();
        return Slot(p)+(name.Length>0?" ("+name.Substring(0,Math.Min(45,name.Length))+")":"");
    }
    string Set(string[] ids,bool hide,bool all=false){
        if(!Ready||ids.Length==0||all&&ids.Length!=wear.piezasPuestasPorId.Count||
            ids.Any(k=>!wear.piezasPuestasPorId.TryGetValue(k,out var p)||!p))
            return "Wardrobe changed. Check again.";
        var before=ids.Where(k=>wear.Usando(k,true)==hide).ToArray();
        if(before.Length==0)return "Already in that state.";
        if(all)wear.ToggleTodo(hide);
        else foreach(var id in before)wear.OcultarPieza(id,hide,null);
        Read();
        if(!Ready||before.Any(k=>!wear.piezasPuestasPorId.TryGetValue(k,out var p)||!p))
            return "Wardrobe changed. Cannot verify the result.";
        var changed=before.Where(k=>wear.Usando(k,true)!=hide).ToArray();
        StudioLog.Note("wardrobe",(hide?"Removed ":"Restored ")+string.Join(", ",changed));
        if(changed.Length!=before.Length)return "Partial change. Inspect current clothing before continuing.";
        return (hide?"Removed ":"Restored ")+string.Join(", ",changed);
    }
    public void Choices(Action<string,string,Func<string>> add){
        if(!Ready)return;
        var items=wear.piezasPuestasPorId;
        if(items.Values.Any(p=>!p))return;
        var keys=items.Keys.OrderBy(k=>k,StringComparer.Ordinal).ToArray();
        if(worn.Count>0)add("removeAll","Undress completely, including accessories",()=>Set(keys,true,true));
        if(worn.Count<keys.Length)add("dressAll","Restore the full original outfit",()=>Set(keys,false,true));
        var outer=keys.Where(k=>outerSlots.Contains(Slot(items[k]))).ToArray();
        if(Has("Underwear")&&Has("Bra")&&outer.Any(worn.Contains))
            add("underwearOnly","Remove outer clothes, keep underwear and accessories",()=>Set(outer,true));
        foreach(var group in keys.GroupBy(k=>Slot(items[k]))){
            var ids=group.ToArray();
            foreach(var hide in new[]{true,false}){
                var matching=ids.Where(k=>worn.Contains(k)==hide).ToArray();
                if(matching.Length==0)continue;
                string prefix=hide?"remove":"putOn",label=hide?"Remove ":"Restore ";
                add(prefix+group.Key,label+string.Join(", ",matching.Select(k=>Name(items[k]))),()=>Set(matching,hide));
                if(ids.Length>1)foreach(var id in matching)
                    add(prefix+"Item"+items[id].GetInstanceID(),label+Name(items[id]),()=>Set(new[]{id},hide));
            }
        }
    }
}
