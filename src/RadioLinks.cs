using System;
using System.Collections.Generic;
using System.Linq;

namespace Orbita;

// Directed radio paths: a silent post can receive but cannot forward.
internal sealed class RadioLinks {
    internal readonly HashSet<int> Connected=new();
    internal readonly Dictionary<string,int> Owner=new();
    internal readonly HashSet<string> Uplink=new();
    internal bool Enabled;
    internal bool CanSend(int grid)=>!Enabled||Connected.Contains(grid);
    internal void Build(bool enabled,Dictionary<int,AntennaView[]> rows,double x,double y,double z,int pilot){
        Enabled=enabled;Connected.Clear();Owner.Clear();Uplink.Clear();
        if(pilot>0)Connected.Add(pilot);
        if(rows==null)return;
        var receivers=new List<AntennaView>();
        var senders=new List<(int,AntennaView)>();
        foreach(var (id,radios) in rows)foreach(var a in radios){
            Owner[a.Key]=id;
            if(!a.Ready)continue;
            if(!enabled)Connected.Add(id);
            else if(a.BroadcastMeters>0&&!a.Settings.Quiet)senders.Add((id,a));
        }
        static bool Reach(AntennaView a,double x,double y,double z)=>
            (a.X-x)*(a.X-x)+(a.Y-y)*(a.Y-y)+(a.Z-z)*(a.Z-z)<=a.BroadcastMeters*a.BroadcastMeters;
        if(enabled){
            if(rows.TryGetValue(pilot,out var onBoard))receivers.AddRange(onBoard.Where(a=>a.Ready));
            int previous;
            do{
                previous=Connected.Count;
                foreach(var (id,a) in senders){
                    if(Connected.Contains(id)||!(Reach(a,x,y,z)||receivers.Any(r=>Reach(a,r.X,r.Y,r.Z))))continue;
                    Connected.Add(id);
                    receivers.AddRange(rows[id].Where(r=>r.Ready));
                }
            }while(previous!=Connected.Count);
        }
        foreach(var (key,id) in Owner)if(CanSend(id))Uplink.Add(key);
    }
    internal Sighting Deliver(Sighting hit){
        if(hit==null||!Enabled)return hit;
        var keys=hit.Sources.Where(k=>k=="personal"||Uplink.Contains(k)).ToArray();
        if(keys.Length==0)return null;
        if(keys.Length==hit.Sources.Length)return hit;
        return hit with {Sources=keys,Identifiers=hit.Identifiers?.FindAll(Uplink.Contains)};
    }
}

// Create a separate instance for each authenticated observer. Owner/faction
// grants must come from the simulation. No browser request can grant a sensor.
internal sealed class Receiver {
    internal readonly RadarNetwork Radar=new();
    internal readonly RadioLinks Links=new();
    long identity;
    internal void Reset(){identity=0;Radar.Reset();Links.Build(false,null,0,0,0,0);}
    internal Dictionary<int,AntennaView[]> Begin(long viewer,long utc,Dictionary<int,AntennaView[]> devices,
        Func<int,long> owner,Func<long,long,bool> shared,bool linked,double x,double y,double z,int pilot){
        if(viewer!=identity){Reset();identity=viewer;}
        var approved=new Dictionary<int,AntennaView[]>();
        if(viewer!=0&&devices!=null)foreach(var (grid,radios) in devices){
            long source=owner(grid);
            if(source!=0&&(source==viewer||shared?.Invoke(source,viewer)==true))approved[grid]=radios;
        }
        Radar.Begin(utc,approved);
        Links.Build(linked,approved,x,y,z,pilot);
        return approved;
    }
    internal Sighting Receive(Sighting hit)=>identity==0?null:Links.Deliver(hit);
}
internal static class Spectrum {
    internal static double Strength(AntennaView[] radios)=>radios?.Where(a=>a.Ready&&a.Settings.Mode=="jam")
        .Select(a=>Math.Clamp((double)a.Settings.Km/a.MaxKm,0,1)).DefaultIfEmpty().Max()??0;
    internal static double Signature(double size,double machinery,bool transmitting,bool active)=>
        size+machinery+(active?100:transmitting?65:0);
    // Range relative to the observing radar. Strongest jammer wins, never stacks.
    internal static double Range(double metres,bool active,double size,double noise){
        double fraction=Math.Sqrt(Math.Clamp(size/100,.01,1));
        double baseRange=metres*(active?1:fraction);
        double floor=Math.Min(baseRange,Math.Max(2000,metres*.35*fraction*fraction));
        return baseRange-(baseRange-floor)*Math.Clamp(noise,0,1);
    }
}
