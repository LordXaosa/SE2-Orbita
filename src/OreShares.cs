using System.Collections.Generic;
using System.Linq;

namespace Orbita;
internal static class OreShares {
    internal static double SampleVolume(long[] weights,IReadOnlyDictionary<byte,string> detectable,double step){
        long occupied=0;
        foreach(var index in detectable.Keys)occupied+=weights[index];
        return occupied/255d*step*step*step;
    }
    internal static Row[] Calculate(long[] weights,IReadOnlyDictionary<byte,string> detectable){
        var totals=new Dictionary<string,decimal>();
        long sum=0;
        foreach(var pair in detectable){
            var weight=weights[pair.Key];
            if(weight<=0)continue;
            sum+=weight;
            totals[pair.Value]=totals.GetValueOrDefault(pair.Value)+weight;
        }
        if(sum==0)return System.Array.Empty<Row>();
        return totals.OrderByDescending(p=>p.Value).Select(p=>new Row(p.Key,p.Value*100/sum)).ToArray();
    }
}
