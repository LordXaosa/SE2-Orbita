using System;
using System.Collections.Generic;
using System.Linq;
namespace Orbita;

// One world traversal for all tabs. Keep only the latest selection per tab.
internal sealed record ViewRequest(int[] Targets,int[] Group){
    public int[] Watch {get;init;}=Array.Empty<int>();
    internal static readonly ViewRequest Idle=new(new[]{-1},Array.Empty<int>());
}
internal sealed class Views {
    // All tabs share an immutable public projection. The new Bodies reference
    // lets delta encoding compare a mode switch even within the same game tick.
    sealed record Summary(Body[] Bodies,HashSet<int> Permitted);
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<Body[],Summary> ordinary=new();
    internal static bool IsGrid(Body b)=>b.Kind is "grid" or "ship" or "building";
    internal static bool CanInspect(Body b,MapMode mode)=>b.Relation=="own"||mode is {Allowed:true,Admin:true};
    internal Snapshot Visible(Snapshot state,MapMode mode){
        if(mode is {Allowed:true,Admin:true})return state;
        var summary=ordinary.GetValue(state.Bodies,static source=>{
            var permitted=new HashSet<int>();
            var bodies=(Body[])source.Clone();
            for(int i=0;i<bodies.Length;i++){
                var b=bodies[i];
                if(b.Kind=="asteroid"||IsGrid(b)&&b.Relation=="own")permitted.Add(b.Id);
                else if(b.Radar!=null||b.Antennas!=null)bodies[i]=b with {Radar=null,Antennas=null};
            }
            return new Summary(bodies,permitted);
        });
        return state with {Bodies=summary.Bodies,Detail=null,Members=null,Fleet=null,
            Cards=state.Cards?.Where(p=>summary.Permitted.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value)};
    }
    readonly Dictionary<string,(int Focus,int[] Members,int[] Watch,long Seen,long Since)> active=new();
    ViewRequest cached;
    internal long Select(string key,int focus,int[] members,int[] watch,long now){
        lock(active){
            long since=active.TryGetValue(key,out var prior)&&prior.Focus==focus&&now-prior.Seen<=6500
                ?prior.Since:DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-1500;
            if(focus==0&&members.Length==0&&watch.Length==0){
                if(active.Remove(key))cached=null;
            }else{
                if(!active.ContainsKey(key)&&active.Count>=32)active.Remove(active.MinBy(p=>p.Value.Seen).Key);
                if(prior.Members==null||prior.Focus!=focus||!members.AsSpan().SequenceEqual(prior.Members)
                    ||!watch.AsSpan().SequenceEqual(prior.Watch))cached=null;
                active[key]=(focus,members,watch,now,since);
            }
            return since;
        }
    }
    internal ViewRequest Read(long now){
        lock(active){
            foreach(var p in active)if(now-p.Value.Seen>6500){active.Remove(p.Key);cached=null;}
            return cached??=new ViewRequest(active.Values.Select(p=>p.Focus).Where(x=>x>0).Distinct().Order().ToArray(),
                       active.Values.SelectMany(p=>p.Members).Distinct().ToArray()){
                       Watch=active.Values.SelectMany(p=>p.Watch).Distinct().ToArray()};
        }
    }
    internal static Snapshot For(Snapshot snapshot,int id,int[] members,long since){
        var cards=snapshot.Cards;
        var detail=id>0&&cards!=null&&cards.TryGetValue(id,out var d)?d:null;
        if(detail is {Blocks:not null,Systems:null}||
            detail?.Systems is {} s&&snapshot.Time>0&&s.Time<Math.Max(since,snapshot.Time-10000))
            detail=new(id,"Обновление телеметрии");
        var group=members.Length==0||cards==null?null:members.Where(cards.ContainsKey).Select(key=>cards[key]).ToArray();
        return snapshot with {Detail=detail,Members=group};
    }
}
