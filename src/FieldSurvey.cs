using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Collections;
using System.Reflection;
using System.Text.Json.Serialization;
using Keen.VRage.Voxels.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Voxels.Components;
using Keen.VRage.Voxels.Storage;

namespace Orbita;

internal sealed record SensorView(double X,double Y,double Z,double Range,bool Working,bool Connected){
    internal byte[] Materials {get;init;}
    public string InactiveReason {get;init;}
    public string SignalSource {get;init;}
    public string[] Signals {get;init;}
    internal (Vector3D At,string Name)[] Hits {get;init;}
    // SE2 may suspend its server-side deposit list when there are no subscribers.
    // Field sampling requires a functioning powered block, not a native HUD listener.
    internal static SensorView Create(Vector3D point,double range,bool connected,byte[] materials,
        bool functional,bool enabled,bool supplied,bool working){
        string reason=!functional?"Неисправен":!enabled?"Выключен":!supplied?"Нет питания":
            !working?"Блок не работает":materials.Length==0?"Нет руд для поиска":null;
        return new(point.X,point.Y,point.Z,range,reason==null,connected){Materials=materials,InactiveReason=reason};
    }
    static readonly FieldInfo deposits=typeof(OreDetectorComponent).GetField("_deposits",BindingFlags.NonPublic|BindingFlags.Instance);
    static readonly Type detection=typeof(OreDetectorComponent).GetNestedType("Detection",BindingFlags.Public|BindingFlags.NonPublic);
    static readonly PropertyInfo visible=detection?.GetProperty("InRange"),deposit=detection?.GetProperty("Deposit");
    // A detection is a signal, never the volume of the containing bounding box.
    internal SensorView SignalsFrom(OreDetectorComponent local,OreDetectorComponent server){
        if(!Working||!Connected||visible==null||deposit==null)return this;
        var detector=local?.Enabled==true?local:server;
        if(detector?.Enabled!=true||deposits?.GetValue(detector) is not IDictionary rows)return this;
        var hits=new List<(Vector3D At,string Name)>();
        var origin=Point;
        foreach(object item in rows.Values){
            if(visible.GetValue(item) is not true||deposit.GetValue(item) is not VoxelMaterialDeposit d||
               d.Material==null||!d.Bounds.Valid||!Materials.Contains(d.Material.Index)||
               d.Bounds.DistanceSquared(in origin)>Range*Range)continue;
            var at=d.Bounds.Center;
            if(!double.IsFinite(at.X+at.Y+at.Z))continue;
            hits.Add((at,Inspection.Label(d.Material,()=>d.Material.Name.EvaluateText((Func<string,string>)null))));
            if(hits.Count>=512)break;
        }
        return this with {Hits=hits.ToArray(),Signals=hits.Select(h=>h.Name).Distinct().ToArray(),
            SignalSource=ReferenceEquals(detector,local)?"client":"server"};
    }
    internal Vector3D Point=>new(X,Y,Z);
    internal bool Covers(Vector3D center,double margin)=>Working&&Connected&&Range>=margin&&
        Vector3D.DistanceSquared(Point,center)<=(Range-margin)*(Range-margin);
}
internal sealed record Region(int I,int J,int K,int Width,double X,double Y,double Z,double Side,long Time,Row[] Ores,byte[] Mask,bool Dirty=false){
    // An unchanged cell needs no second copy in the archive. Older saves use
    // the first available measurement, never an extrapolated whole asteroid.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Row[] InitialOres {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public Row[] Unchecked {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public CellChange[] Changes {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public RockPoint Surface {get;init;}
}

// A finished pass can also mean that only part of the rock is in range.
// Revisit it when the detector footprint changes, a dirty cell becomes due,
// or the archive replaces the immutable region array (e.g. after drilling).
internal sealed class FieldCoverage(Region[] regions,SensorView[] eyes,Vector3I[] centers,long retry,byte[] completeMask){
    internal long WaitSeconds(long utc)=>retry==long.MaxValue||utc>=retry?0:(retry-utc+999)/1000;
    internal bool Current(Region[] current,List<SensorView> nearby,VoxelStorageComponentBase voxel,long utc){
        if(current!=regions||utc>=retry)return false;
        if(completeMask!=null&&nearby.All(s=>Includes(completeMask,s.Materials)))return true;
        if(eyes.Length!=nearby.Count)return false;
        for(int i=0;i<eyes.Length;i++){
            var s=nearby[i];
            if(s.Range!=eyes[i].Range||!Includes(eyes[i].Materials,s.Materials)||
               centers[i]!=voxel.WorldToStoragePosition(s.Point))return false;
        }
        return true;
    }
    internal static bool Includes(byte[] known,byte[] wanted){
        if(known.AsSpan().SequenceEqual(wanted))return true;
        foreach(byte id in wanted)if(!known.AsSpan().Contains(id))return false;
        return true;
    }
}

// Immutable, disjoint subvolumes. Only read complete cells inside a powered
// detector's sphere, never extrapolate across the rest of the asteroid.
internal sealed class FieldSurvey {
    // Site centres come from Region. Keep the complete sample grid in the archive only.
    internal static Deposit[] MarkDirty(Deposit[] sites,Region[] regions){
        if(regions==null||!regions.Any(r=>r.Dirty&&r.Ores.Length>0))return sites;
        var dirty=regions.Where(r=>r.Dirty&&r.Ores.Length>0).Select(r=>(r.X,r.Y,r.Z)).ToHashSet();
        return sites.Select(s=>dirty.Contains((s.X,s.Y,s.Z))?s with {Dirty=true}:s).ToArray();
    }
    readonly VoxelStorageComponentBase voxel;
    readonly Vector3I extent;
    readonly int side,lod;
    readonly double step;
    readonly long utc;
    readonly SensorView[] sensors;
    readonly Region[] before;
    readonly Dictionary<byte,string> names;
    internal Exception Failure;
    internal double Duration;
    internal bool More;
    internal FieldCoverage Coverage;
    internal Region[] Result;
    internal SurveyFrame Frame;
    internal Assay Assay;
    internal Deposit[] Sites;
    internal double Percent;
    internal FieldSurvey(VoxelStorageComponentBase v,Observation old,SensorView[] active,long now,Dictionary<byte,string> labels){
        voxel=v;extent=v.Storage.Size;utc=now;
        sensors=active;before=old.Regions;
        int size=Math.Max(extent.X,Math.Max(extent.Y,extent.Z));
        side=8;while(size/side>16&&side<1024)side*=2;
        lod=Math.Max(0,(int)Math.Log2(side)-3);
        step=(1<<lod)*v.VoxelSize;
        names=labels;
    }
    internal static bool Inside(Vector3I d,double side,double unit,double radius){
        double a=Math.Abs((double)d.X)+side*.5+1,b=Math.Abs((double)d.Y)+side*.5+1,c=Math.Abs((double)d.Z)+side*.5+1;
        return (a*a+b*b+c*c)*unit*unit<=radius*radius;
    }
    internal static bool Intersects(Region r,BoundingBoxI b)=>r.I<=b.Max.X&&r.J<=b.Max.Y&&r.K<=b.Max.Z&&
        r.I+r.Width>b.Min.X&&r.J+r.Width>b.Min.Y&&r.K+r.Width>b.Min.Z;
    internal void Run(){
        long start=Stopwatch.GetTimestamp();
        try{
            var cells=(before??[]).Where(r=>r.Width==side).ToDictionary(r=>(r.I,r.J,r.K));
            var centers=sensors.Select(a=>voxel.WorldToStoragePosition(a.Point)).ToArray();
            // A previously measured cell with all requested materials needs
            // no per-detector geometry or set allocation, even on docked grids.
            var wanted=sensors.Length==1?sensors[0].Materials:sensors.SelectMany(s=>s.Materials).Distinct().ToArray();
            var mask=new HashSet<byte>();
            int reads=0;
            long retry=long.MaxValue;
            double unit=voxel.VoxelSize;
            for(int z=0;z+side<=extent.Z;z+=side)
            for(int y=0;y+side<=extent.Y;y+=side)
            for(int x=0;x+side<=extent.X;x+=side){
                cells.TryGetValue((x,y,z),out var old);
                if(old!=null&&!old.Dirty&&FieldCoverage.Includes(old.Mask,wanted))continue;
                var mid=new Vector3I(x+side/2,y+side/2,z+side/2);
                mask.Clear();
                for(int j=0;j<sensors.Length;j++){
                    var d=centers[j]-mid;
                    if(!Inside(d,side,unit,sensors[j].Range))continue;
                    mask.UnionWith(sensors[j].Materials);
                }
                if(mask.Count==0||old!=null&&!old.Dirty&&mask.IsSubsetOf(old.Mask))continue;
                if(old!=null&&utc-old.Time<300000){retry=Math.Min(retry,old.Time+300000);continue;}
                if(reads>=32||reads>0&&Stopwatch.GetElapsedTime(start).TotalMilliseconds>=2){More=true;goto done;}
                var point=voxel.StorageToWorldPosition(mid);
                var ores=Read(x,y,z,mask,out var surface);
                bool Measured(string name)=>mask.Any(k=>names.GetValueOrDefault(k)==name);
                var changes=OreGrid.Track(old,ores,Measured,utc,out var pending);
                // A narrower filter cannot erase information from an earlier instrument.
                if(old!=null&&!old.Dirty){
                    var keep=old.Ores.Where(o=>!mask.Any(k=>names.GetValueOrDefault(k)==o.Name));
                    ores=ores.Concat(keep).ToArray();mask.UnionWith(old.Mask);
                }
                cells[(x,y,z)]=new(x,y,z,side,point.X,point.Y,point.Z,side*unit,utc,ores,mask.ToArray()){
                    InitialOres=Baseline(old,ores),Changes=changes,Unchecked=pending,Surface=surface
                };
                reads++;
            }
            done:
            Percent=100d*cells.Count*side*side*side/extent.X/extent.Y/extent.Z;
            if(reads!=0){
                Frame=SurveyFrame.Capture(voxel,extent,side);
                Result=cells.Values.ToArray();
            }
            if(!More){
                byte[] all=null;
                if(Percent>=100&&cells.Count>0){
                    var first=cells.Values.First().Mask;
                    if(cells.Values.All(r=>!r.Dirty&&FieldCoverage.Includes(r.Mask,first)))all=first;
                }
                Coverage=new(Result??before,sensors,centers,retry,all);
            }
            if(reads==0)return;
            (Assay,Sites)=Summarize(Result,step,utc);
        }catch(Exception error){Failure=error;}
        finally{Duration=Stopwatch.GetElapsedTime(start).TotalMilliseconds;}
    }
    internal static Row[] Baseline(Region old,Row[] ores){
        var first=old?.InitialOres??old?.Ores;
        if(first==null||first.AsSpan().SequenceEqual(ores))return null;
        // A more capable detector may discover additional materials later.
        var added=ores.Where(o=>!first.Any(p=>p.Name==o.Name)).ToArray();
        if(added.Length==0)return first;
        var combined=first.Concat(added).ToArray();
        return combined.AsSpan().SequenceEqual(ores)?null:combined;
    }
    internal static (Assay,Deposit[]) Summarize(Region[] regions,double step,long utc){
        var amounts=new Dictionary<string,decimal>();
        var initial=new Dictionary<string,decimal>();
        var sites=new List<Deposit>();
        foreach(var r in regions){
            foreach(var o in r.InitialOres??r.Ores)initial[o.Name]=initial.GetValueOrDefault(o.Name)+o.Value;
            foreach(var o in r.Ores){
                amounts[o.Name]=amounts.GetValueOrDefault(o.Name)+o.Value;
                sites.Add(new(o.Name,r.X,r.Y,r.Z,r.Side,r.Side,r.Side){Volume=(double)o.Value});
            }
        }
        var totals=amounts.Select(p=>new Row(p.Key,p.Value)).OrderByDescending(o=>o.Value).ToArray();
        decimal volume=totals.Sum(r=>r.Value);
        var assay=new Assay(totals.Select(r=>r with {Value=100*r.Value/volume}).ToArray(),step,utc){
            Volume=(double)volume,Detected=totals.Select(r=>r.Name).ToArray(),
            InitialVolume=(double)initial.Values.Sum(),OriginalOres=initial.Select(p=>new Row(p.Key,p.Value)).ToArray(),
            MissingMaterials=regions.Any(r=>r.Unchecked is {Length:>0})
        };
        return (assay,sites.ToArray());
    }
    Row[] Read(int x,int y,int z,HashSet<byte> mask,out RockPoint surface){
        var min=new Vector3I(x>>lod,y>>lod,z>>lod);
        const StorageDataTypeFlags flags=StorageDataTypeFlags.ContentAndMaterial;
        var data=new StorageData(new Vector3I(8),flags,true,"Orbita.Detector");
        var weights=new Dictionary<string,int>();
        surface=null;
        Span<byte> content=stackalloc byte[512];
        int boundary=-1;
        try{
            voxel.ReadRange(ref data,flags,lod,min,min+new Vector3I(7),true);
            for(int k=0;k<8;k++)for(int j=0;j<8;j++)for(int i=0;i<8;i++){
                int n=data.Content(i,j,k);
                int p=i+8*j+64*k;
                content[p]=(byte)n;
                // One directly sampled rock/air boundary per cell, with
                // no extra voxel queries and no assumptions about its ore.
                if(boundary<0){
                    int q=i>0&&(content[p-1]>=128)!=(n>=128)?p-1:
                          j>0&&(content[p-8]>=128)!=(n>=128)?p-8:
                          k>0&&(content[p-64]>=128)!=(n>=128)?p-64:-1;
                    if(q>=0)boundary=n>=128?p:q;
                }
                if(n==0)continue;
                byte id=data.Material(i,j,k);
                if(mask.Contains(id)&&names.TryGetValue(id,out var name))weights[name]=weights.GetValueOrDefault(name)+n;
            }
        }finally{data.Dispose();}
        if(boundary>=0){
            int stride=1<<lod;
            var at=voxel.StorageToWorldPosition(new Vector3I(x+(boundary%8)*stride,y+(boundary/8%8)*stride,z+(boundary/64)*stride));
            surface=new(at.X,at.Y,at.Z);
        }
        return weights.Select(p=>new Row(p.Key,(decimal)(p.Value/255d*step*step*step))).ToArray();
    }
}
