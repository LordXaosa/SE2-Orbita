using System;
using System.Collections.Generic;

namespace Orbita;
internal static class JournalKeys {
    // Session entity numbers are deliberately excluded. A named ship can move,
    // dock and change cargo without changing the journal key.
    internal static string Grid(string name)=>string.IsNullOrWhiteSpace(name)?null:"grid:"+name.Trim();
    internal static string Gps(string id,double x,double y,double z)=>!string.IsNullOrWhiteSpace(id)
        ?"gps:"+id:FormattableString.Invariant($"point:{Math.Round(x*1000)},{Math.Round(y*1000)},{Math.Round(z*1000)}");
    internal static void ResolveDuplicates(List<Body> bodies){
        var names=new Dictionary<string,int>(StringComparer.Ordinal);
        for(int i=0;i<bodies.Count;i++){
            var item=bodies[i];
            if(item.Key==null)continue;
            if(!names.TryAdd(item.Key,i)){
                int first=names[item.Key];
                bodies[first]=bodies[first] with {Key=null};
                bodies[i]=item with {Key=null};
            }
        }
    }
}
