using System;
using System.Collections.Generic;
using System.Linq;

namespace Orbita;

// SE2 scales each block's physics mass to Definition.Mass before adding
// IDynamicMassProvider contributions. Stock can change between traversal slices.
internal sealed class StructureMass {
    double kg;
    int count;
    internal void Add(float value){
        kg+=float.IsFinite(value)&&value>=0?value:double.NaN;
        count++;
    }
    internal double? Read(int expected)=>expected>0&&count==expected&&double.IsFinite(kg)?kg:null;
}

internal sealed record AmmoPath(string Container,decimal Amount,string Reason,bool? Connected);
internal sealed record Ammunition(Guid Item,string Name,int? Loaded,bool Unlimited,
    decimal? OnBoard,decimal? Local,decimal? External,decimal? Unreachable){
    public decimal? Available=>Local+External;
    public AmmoPath[] Paths {get;init;}
}

// Join on inventory identity AND item definition, never the translated name.
// A container can feed several weapons or belong to a different docked grid.
internal sealed class AmmoLedger<T> where T:class {
    sealed class TypeStock {
        internal int Loaded;
        internal bool Unlimited;
        internal readonly Dictionary<T,decimal> Routes=new(ReferenceEqualityComparer.Instance);
    }
    readonly Dictionary<Guid,TypeStock> types=new();
    readonly HashSet<T> aboard=new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<Guid,List<(T Inventory,decimal Amount)>> cargo=new();
    int paths;
    internal void Inventory(T inventory)=>aboard.Add(inventory);
    internal void Stock(T inv,Guid item,decimal amount){
        if(amount<=0)return;
        if(!cargo.TryGetValue(item,out var list))cargo[item]=list=new();
        list.Add((inv,amount));
    }
    internal void Register(Guid item,int loaded=0,bool unlimited=false){
        if(!types.TryGetValue(item,out var stock))types[item]=stock=new();
        stock.Loaded+=loaded;
        stock.Unlimited|=unlimited;
    }
    internal bool Route(T inv,Guid item,decimal amount){
        var routes=types[item].Routes;
        if(routes.ContainsKey(inv))return true;
        if(paths>=256)return false;
        routes.Add(inv,amount);paths++;return true;
    }
    internal bool HasRoute(T inv,Guid item)=>types[item].Routes.ContainsKey(inv);
    internal IEnumerable<(T Source,decimal Amount)> Missing(Guid item){
        if(!cargo.TryGetValue(item,out var list))yield break;
        var amounts=new Dictionary<T,decimal>(ReferenceEqualityComparer.Instance);
        foreach(var (inv,n) in list)if(!HasRoute(inv,item))amounts[inv]=amounts.GetValueOrDefault(inv)+n;
        foreach(var (inv,n) in amounts)yield return (inv,n);
    }
    internal Ammunition[] Summarize(Func<Guid,string> label,bool loadKnown,bool complete,bool routesKnown){
        var rows=new List<Ammunition>();
        foreach(var (id,stock) in types){
            decimal total=0,local=0,external=0;
            if(cargo.TryGetValue(id,out var list))foreach(var (inv,amount) in list){
                total+=amount;
                if(stock.Routes.ContainsKey(inv))local+=amount;
            }
            foreach(var (inv,amount) in stock.Routes)if(!aboard.Contains(inv))external+=amount;
            bool known=complete&&routesKnown;
            rows.Add(new(id,label(id),loadKnown?stock.Loaded:null,stock.Unlimited,
                complete?total:null,known?local:null,known?external:null,known?total-local:null));
        }
        return rows.OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.Item).ToArray();
    }
}
