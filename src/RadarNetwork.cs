using System;
using System.Collections.Generic;

namespace Orbita;

internal sealed record Sighting(long Time,string[] Sources,bool Close){
    // Keep the contributing antennas until radio delivery filters disconnected posts.
    internal List<string> Identifiers {get;init;}
    public bool Identified=>Close||Identifiers?.Count>0;
}

// Single simulation reader. Only live targets enter the index, never the archive.
internal sealed class RadarNetwork {
    internal const int Personal=1000;
    const double Cell=25000;
    readonly record struct Target(int Grid,double X,double Y,double Z);
    sealed class Sensor {
        internal AntennaView Radio;
        internal long Time,Next;
        internal bool Due;
        internal readonly HashSet<Target> Hits=new();
    }
    readonly Dictionary<string,Sensor> stations=new();
    readonly Dictionary<(long,long,long),List<Sensor>> cells=new();
    long time;
    static long Bin(double x)=>(long)Math.Floor(x/Cell);
    internal void Reset(){stations.Clear();cells.Clear();}
    internal void Begin(long utc,Dictionary<int,AntennaView[]> rows){
        time=utc;
        cells.Clear();
        var live=new HashSet<string>();
        if(rows!=null)foreach(var radios in rows.Values)foreach(var a in radios){
            if(!a.Scanning||a.MaxKm is <1 or >50||!a.Settings.Valid(a.MaxKm)||
               !double.IsFinite(a.X+a.Y+a.Z)||!live.Add(a.Key))continue;
            if(!stations.TryGetValue(a.Key,out var s))stations[a.Key]=s=new();
            int period=a.MaxKm==50?2000:a.MaxKm==25?3000:5000;
            s.Due=s.Radio?.Settings!=a.Settings||utc>=s.Next||utc<s.Time;
            if(s.Due){
                // Align subsequent sweeps to different slots even after a shared power cycle.
                int phase=(int)((uint)a.Key.GetHashCode()%(period/1000))*1000;
                s.Next=utc-(utc-phase)%period+period;
                s.Time=utc;
                s.Hits.Clear();
            }
            s.Radio=a;
            double r=a.Settings.Km*1000;
            for(long x=Bin(a.X-r);x<=Bin(a.X+r);x++)
            for(long y=Bin(a.Y-r);y<=Bin(a.Y+r);y++)
            for(long z=Bin(a.Z-r);z<=Bin(a.Z+r);z++){
                if(!cells.TryGetValue((x,y,z),out var group))cells[(x,y,z)]=group=new();
                group.Add(s);
            }
        }
        foreach(var key in stations.Keys)if(!live.Contains(key))stations.Remove(key);
    }
    internal Sighting Observe(int id,double x,double y,double z,double size,double distance,double noise=0){
        bool close=distance>=0&&distance<=Personal;
        List<string> keys=close?new(){"personal"}:null;
        List<string> identifiers=null;
        long latest=close?time:0;
        if(cells.TryGetValue((Bin(x),Bin(y),Bin(z)),out var group)){
            var target=id!=0?new Target(id,0,0,0):new Target(0,Math.Round(x*10),Math.Round(y*10),Math.Round(z*10));
            foreach(var s in group){
                // New detections wait for a sweep. Losing range or power cuts tracking immediately.
                if(!s.Due&&!s.Hits.Contains(target))continue;
                if(!s.Radio.Detects(x,y,z,size,noise,out bool identifies)){if(!s.Due)s.Hits.Remove(target);continue;}
                if(s.Due)s.Hits.Add(target);
                (keys??=new()).Add(s.Radio.Key);
                if(id!=0&&!close&&identifies)(identifiers??=new()).Add(s.Radio.Key);
                latest=Math.Max(latest,s.Time);
            }
        }
        return keys==null?null:new(latest,keys.ToArray(),close){Identifiers=identifiers};
    }
    internal Dictionary<string,AntennaSweep> Counts(){
        var result=new Dictionary<string,AntennaSweep>();
        foreach(var (key,s) in stations)result[key]=new(s.Hits.Count,s.Time);
        return result;
    }
}
