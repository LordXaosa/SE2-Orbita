using System;
using System.Collections.Generic;
using System.Diagnostics;
using Keen.VRage.Voxels.Components;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Detectors;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Resources;
using System.Linq;
using Keen.Game2.Simulation.GameSystems.Factions;
using Keen.Game2.Simulation.GameSystems.Antennas;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Relations;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Tools;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Weapons;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.Game2.Simulation.WorldObjects.Weapons;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Physics.Data;
namespace Orbita;

// Grid motion type distinguishes stations from stopped ships.
// Only immutable values from this index go into HTTP snapshots.
internal sealed class GridIndex {
    sealed class Entry {
        internal CubeGridComponent Grid;
        internal int Version,Cursor;
        internal bool HasWeapon,HasCargo,Partial,Protected,Debris;
        internal bool? Armed,Loot;
        internal long Due;
        internal string Relation;
        internal string Name;
        internal List<Bin> Collect=new();
        internal Bin[] Bins;
        internal readonly List<AntennaComponent> Radios=new();
        internal AntennaComponent[] Indexed=Array.Empty<AntennaComponent>();
        internal bool Incomplete;
        internal readonly RadarReader Scan=new();
        internal Radar Radar;
        internal double Signature;
        internal bool Transmitting;
        internal readonly Dictionary<OreDetectorComponent,FunctionalBlockComponent> Scanning=new();
        internal (OreDetectorComponent Sensor,FunctionalBlockComponent Block)[] Sensors=[];
        internal GridSize Size;
        internal readonly HashSet<IdentityId> Owners=new();
        internal void AddOwner(Entity entity){
            if(entity.TryGetOwner() is {} owner && owner.IsValid())Owners.Add(owner);
        }
    }
    readonly Dictionary<int,Entry> entries=new();
    readonly Queue<int> queue=new();
    readonly HashSet<int> seen=new();
    // A group only pays for detailed inventory reads while its card is open.
    // Reuse the single-grid reader, with at most one bounded slice per tick.
    readonly Dictionary<int,(Details Data,long Due)> summaries=new();
    sealed class Lane {
        internal int Id;
        internal Manifest Job;
        internal void Clear(){Id=0;Job=null;}
    }
    const int BackgroundDelay=6000,FocusDelay=1200;
    readonly Lane foreground=new(),background=new();
    int slices;
    internal CubeGridComponent Find(int id)=>entries.TryGetValue(id,out var e)?e.Grid:null;
    internal bool DebrisCandidate(int id)=>entries.TryGetValue(id,out var e)&&e.Debris&&e.Grid.CubeBlockStorage.Version==e.Version;
    internal IEnumerable<(int Id,OreDetectorComponent Sensor,FunctionalBlockComponent Block)> Detectors(){
        foreach(var (id,e) in entries)if(e.Relation=="own")foreach(var pair in e.Sensors)yield return(id,pair.Sensor,pair.Block);
    }
    internal double Signature(int id,double size,AntennaView[] radios){
        if(!entries.TryGetValue(id,out var e))return size;
        return Spectrum.Signature(size,e.Signature,radios?.Any(a=>a.Ready&&a.BroadcastMeters>0)??e.Transmitting,
            radios?.Any(a=>a.Ready&&a.Settings.Mode=="active")==true);
    }
    internal bool Owns(int id)=>entries.TryGetValue(id,out var e)&&e.Relation=="own";
    internal IEnumerable<(int Id,CubeGridComponent Grid,AntennaComponent Radio)> OwnedRadios(){
        foreach(var (id,e) in entries)if(e.Relation=="own")
            foreach(var radio in e.Indexed)yield return (id,e.Grid,radio);
    }
    internal record Bin(InventoryComponent Inventory,int X,int Y,int Z);
    internal record Ship(int Id,string Name,CubeGridComponent Grid,Bin[] Bins,bool Incomplete);
    internal Ship[] Warehouse(out int pending){
        pending=entries.Values.Count(e=>e.Bins==null);
        return entries.Where(p=>p.Value.Relation=="own"&&p.Value.Bins!=null)
            .Select(p=>new Ship(p.Key,p.Value.Name,p.Value.Grid,p.Value.Bins,p.Value.Incomplete)).ToArray();
    }
    internal void Refresh(int id,bool ownerChanged){
        if(entries.TryGetValue(id,out var e)){
            e.Due=0;e.Cursor=0;
            if(ownerChanged){e.Relation=null;e.Bins=null;}
        }
        summaries.Remove(id);
        if(foreground.Id==id)foreground.Clear();
        if(background.Id==id)background.Clear();
    }
    internal void Reset(){
        entries.Clear();queue.Clear();seen.Clear();summaries.Clear();foreground.Clear();background.Clear();slices=0;
    }
    // Pause, rather than restart, long background reads while inspecting a ship.
    // There is still only one bounded block traversal per update.
    internal void StepGroup(int[] members,int[] systems,int[] focus,Session session,long now,Action<string,Exception> warn){
        if(members.Length==0){summaries.Clear();foreground.Clear();background.Clear();return;}
        foreach(int id in summaries.Keys)if(Array.IndexOf(members,id)<0)summaries.Remove(id);
        bool Focused(int id)=>Array.IndexOf(focus,id)>=0;
        bool Monitored(int id)=>Array.IndexOf(systems,id)>=0;
        bool Prepare(Lane lane,bool priority){
            if(lane.Job!=null&&(!entries.ContainsKey(lane.Id)||Array.IndexOf(members,lane.Id)<0||
                Focused(lane.Id)!=priority||Monitored(lane.Id)!=lane.Job.Telemetry))lane.Clear();
            if(lane.Job!=null)return true;
            long oldest=long.MaxValue;
            int target=0;
            foreach(int id in members){
                if(!entries.ContainsKey(id)||Focused(id)!=priority)continue;
                if(!summaries.TryGetValue(id,out var cached)||Monitored(id)&&cached.Data.Systems==null&&cached.Data.Blocks!=null){
                    target=id;break;
                }
                long due=cached.Due;
                if(priority&&cached.Data.Systems!=null)due-=BackgroundDelay-FocusDelay;
                if(due<=now&&due<oldest){oldest=due;target=id;}
            }
            lane.Id=target;
            return target>0;
        }
        bool front=Prepare(foreground,true),back=Prepare(background,false);
        if(!front&&!back)return;
        var current=front&&(!back||++slices%4!=0)?foreground:background;
        int key=current.Id;
        try{
            var grid=entries[key].Grid;
            if(!Se2Source.Alive(grid.Entity)){current.Clear();return;}
            current.Job??=new Manifest(key,grid,session,Monitored(key)){Priority=current==foreground};
            var part=current.Job.Advance();
            if(part.Progress<100)return;
            summaries[key]=(part,now+BackgroundDelay);
        }catch(Exception ex){
            summaries[key]=(new(key,"Неполные данные"),now+10000);
            warn("Group manifest",ex);
        }
        current.Clear();
    }
    internal Details[] Group(int[] members){
        if(members==null||members.Length==0)return null;
        var result=new List<Details>();
        foreach(int id in members)if(entries.ContainsKey(id)&&summaries.TryGetValue(id,out var item))result.Add(item.Data);
        return result.ToArray();
    }
    internal void Begin(){seen.Clear();}
    internal void Finish(){
        foreach(int k in entries.Keys)if(!seen.Contains(k)){entries.Remove(k);summaries.Remove(k);}
    }
    internal Body Describe(Body body,CubeGridComponent grid){
        int id=body.Id;
        seen.Add(id);
        if(!entries.TryGetValue(id,out var e)){
            entries[id]=e=new Entry{Grid=grid};
            queue.Enqueue(id);
        }
        string kind="grid";
        e.Name=body.Name;
        body=body with {Radar=e.Radar,Size=e.Size};
        double? speed=null;
        foreach(var comp in grid.Entity.Components)if(comp is GridPhysicsComponent physics){
            kind=physics.GridMotionType==BodyArgs.Motion.Static?"building":"ship";break;
        }
        if(grid.Entity.Data.TryGet<RigidBodyData>(out var rigid)){
            var v=rigid.LinearVelocity;
            var m=Math.Sqrt((double)v.X*v.X+(double)v.Y*v.Y+(double)v.Z*v.Z);
            if(double.IsFinite(m)){
                speed=m;
                body=body with {Velocity=new MapVelocity(v.X,v.Y,v.Z)};
            }
        }
        if(kind=="building" && speed==null)speed=0;
        if(e.Version!=grid.CubeBlockStorage.Version)e.Due=0;
        var rotation=grid.Entity.Data.GetWorldTransform().Orientation;
        var f=rotation.GetForward();var u=rotation.GetUp();
        if(!double.IsFinite(f.X+f.Y+f.Z+u.X+u.Y+u.Z))return body with {Kind=kind,Speed=speed,Armed=e.Armed,Loot=e.Loot,Relation=e.Relation};
        return body with { Kind=kind,Speed=speed,Armed=e.Armed,Loot=e.Loot,Relation=e.Relation,
            Forward=new double[]{f.X,f.Y,f.Z},Up=new double[]{u.X,u.Y,u.Z} };
    }
    static string Classify(Entry entry,Session session,IdentityId local){
        var ids=session.TryGet<IdentitiesSessionComponent>();
        var factions=session.TryGet<FactionsSessionComponent>();
        var relations=session.TryGet<IRelations>();
        bool own=false,ally=false,known=false;
        foreach(var owner in entry.Owners){
            if(ids?.IsHostileNPC(owner)==true ||
                (local.IsValid() && relations?.GetRelationFromOwners(local,owner)==RelationState.Hostile))return "hostile";
            if(local.IsValid()){
                if((long)local==(long)owner)own=true;
                else if(factions?.InSameFaction(local,owner)==true ||
                    factions?.TryGetFactionOf(local) is {} f && (long)f.Identity==(long)owner)ally=true;
            }
            known|=ids!=null;
        }
        return own?"own":ally?"ally":known?"neutral":null;
    }
    internal void Step(Session session,IdentityId local,long now,Action<string,Exception> warn){
        long start=Stopwatch.GetTimestamp();
        int budget=2400;
        for(int i=queue.Count;i>0 && budget>0 && Stopwatch.GetElapsedTime(start).TotalMilliseconds<1.15;i--){
            var id=queue.Dequeue();
            if(!entries.TryGetValue(id,out var e))continue;
            queue.Enqueue(id);
            if(e.Due>now)continue;
            try{
                if(!Se2Source.Alive(e.Grid.Entity))continue;
                var storage=e.Grid.CubeBlockStorage;
                if(e.Cursor==0 || e.Version!=storage.Version){
                    e.Version=storage.Version;e.Cursor=0;e.Owners.Clear();e.AddOwner(e.Grid.Entity);
                    e.HasWeapon=e.HasCargo=e.Partial=e.Protected=e.Debris=false;
                    e.Collect.Clear();e.Radios.Clear();e.Scanning.Clear();
                    e.Scan.Reset();
                }
                var all=storage.GetAllCubeBlocks();
                while(e.Cursor<all.Length && budget>0){
                    if((e.Cursor&31)==0 && Stopwatch.GetElapsedTime(start).TotalMilliseconds>=1.15)break;
                    var block=all[e.Cursor++];budget--;
                    if(block==null)continue;
                    try{
                        if(block is FunctionalBlockComponent)e.Protected=true;
                        e.Scan.Block(block);
                        var entity=block.Entity;
                        if(entity==null||!Se2Source.Alive(entity))continue;
                        e.AddOwner(entity);
                        foreach(var component in entity.Components){
                            e.Scan.Component(component,block);
                            if(block is FunctionalBlockComponent f){
                                var detector=component is OreDetectorBlockServerComponent server?server.Detector:component as OreDetectorComponent;
                                if(detector!=null)e.Scanning[detector]=f;
                            }
                            if(component is InventoryComponent or ResourceContainerComponent)e.Protected=true;
                            if(component is AntennaComponent antenna)e.Radios.Add(antenna);
                            if(component is ProjectileWeaponBaseComponent or WeaponBlockToolComponent or AutoTargetingComponent)e.HasWeapon=true;
                            if(component is InventoryComponent inv){
                                var p=block.AABB.Min;
                                e.Collect.Add(new(inv,p.X,p.Y,p.Z));
                                if(!e.HasCargo)foreach(var stack in inv.Items)if(stack is {Definition:not null}&&(decimal)stack.Amount>0){e.HasCargo=true;break;}
                            }
                        }
                    }catch(Exception ex){e.Partial=true;warn("Grid block",ex);}
                }
                if(e.Cursor>=all.Length){
                    e.Armed=e.HasWeapon?true:e.Partial?null:false;
                    e.Loot=e.HasCargo?true:e.Partial?null:false;
                    e.Relation=Classify(e,session,local);e.Cursor=0;e.Due=now+6000;
                    e.Debris=!e.Partial&&!e.Protected&&!e.HasWeapon&&!e.HasCargo&&e.Owners.Count==0;
                    e.Indexed=e.Radios.ToArray();
                    e.Sensors=e.Scanning.Select(p=>(p.Key,p.Value)).ToArray();
                    e.Bins=e.Relation=="own"?e.Collect.ToArray():Array.Empty<Bin>();
                    e.Incomplete=e.Partial;e.Collect.Clear();
                    e.Radar=e.Scan.Finish(e.Partial);
                    e.Size=e.Scan.Size();
                    e.Signature=e.Scan.Signature;e.Transmitting=e.Scan.Transmitting;
                }
            }catch(Exception ex){e.Cursor=0;e.Due=now+6000;warn("Grid index",ex);}
        }
    }
}
