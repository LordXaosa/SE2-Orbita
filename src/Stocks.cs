using System;
using System.Collections.Generic;
using System.Linq;

namespace Orbita;

internal record Goods(Guid Id,string Name,string Type,bool Divisible,decimal Mass);
internal record Load(int Stack,Goods Item,decimal Amount);
internal record Store(string Key,int Grid,string Ship,string Name,decimal Current,decimal Max,Load[] Cargo);
internal record Traffic(Goods Item,decimal Received,decimal Spent);
internal record Stocks(string SessionKey,long Time,int Ships,int Pending,int Skipped,Store[] Stores,Traffic[] Flows,long ObservedMs);

// Match by identity, never by name. Compare the common fleet as one warehouse
// so a conveyor moving ore from a drill to a refinery has zero net effect.
internal sealed class Ledger {
    record Interval(long At,long Duration,Traffic[] Changes);
    readonly Queue<Interval> window=new();
    Dictionary<string,Store> previous;
    long last;
    internal (Traffic[],long) Sample(long now,Store[] stores,bool complete){
        var next=stores.ToDictionary(s=>s.Key);
        if(complete&&previous!=null&&now>last&&now-last<=30000){
            var delta=new Dictionary<Guid,(Goods Item,decimal Amount)>();
            void Add(Store store,int sign){
                foreach(var l in store.Cargo){
                    var id=l.Item.Id;
                    delta[id]=(l.Item,delta.GetValueOrDefault(id).Amount+l.Amount*sign);
                }
            }
            int common=0;
            foreach(var (key,s) in next)if(previous.TryGetValue(key,out var old)){
                common++;Add(s,1);Add(old,-1);
            }
            if(common>0)window.Enqueue(new(now,now-last,delta.Values.Where(v=>v.Amount!=0)
                .Select(v=>new Traffic(v.Item,Math.Max(0,v.Amount),Math.Max(0,-v.Amount))).ToArray()));
        }
        previous=complete?next:null;
        last=now;
        while(window.TryPeek(out var h)&&h.At<=now-3600000)window.Dequeue();
        var rows=window.SelectMany(t=>t.Changes).GroupBy(t=>t.Item.Id)
            .Select(g=>new Traffic(g.First().Item,g.Sum(t=>t.Received),g.Sum(t=>t.Spent))).ToArray();
        return (rows,window.Sum(i=>Math.Min(i.Duration,i.At-now+3600000)));
    }
}
