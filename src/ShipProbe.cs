using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production.ItemConverters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Water;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Resources;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.Game2.Simulation.WorldObjects.Shared.Movement;
using Keen.Game2.Simulation.WorldObjects.Weapons;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using Keen.VRage.Library.Utils;
using Keen.VRage.Physics.Data;

namespace Orbita;

// Reuses Manifest's incremental traversal. Nothing in this class runs on the HTTP thread.
internal sealed class ShipProbe {
    static readonly Guid Ice=new("6ae64849-8c10-4341-88da-dbe385cbb3bb");
    static readonly StringId Power=StringId.Get("ResourceElectricity"),H2=StringId.Get("ResourceHydrogen"),
        O2=StringId.Get("ResourceOxygen");
    internal static bool Powered(CubeGridComponent grid){
        if(!grid.GridIsTurnedOn)return false;
        return grid.Entity.TryGet<ResourceDistributorComponent>()?.TryGetResourceStats(Power) is {} stats&&
            (stats.AvailableResources>0||stats.ConsumedResources>0);
    }
    sealed class Tanks {
        int count;
        double stored,max,flow;
        internal void Add(ResourceContainerComponent tank){
            double value=(double)tank.CurrentChargeValue,capacity=(double)tank.MaxChargeValue,rate=(double)tank.CurrentChargeFlowRate;
            if(capacity<=0)return;
            stored+=value;max+=capacity;flow+=rate;count++;
        }
        internal Reserve Read(double unit)=>count==0?null:new(stored/unit,max/unit,flow,count);
    }
    readonly Tanks energy=new(),hydrogen=new(),oxygen=new();
    readonly StructureMass structure=new();
    readonly Dictionary<CubeBlockDefinition,int> sources=new();
    readonly AmmoLedger<InventoryComponent> ammunition=new();
    readonly Dictionary<Guid,ItemDefinition> definitions=new();
    readonly Dictionary<Guid,List<InventoryComponent>> feeds=new();
    readonly Dictionary<Guid,List<AmmoPath>> paths=new();
    IEnumerator<int> checks;
    int blocks,damaged,unfinished,weapons,working,loaded;
    int untyped;
    double cargo,capacity,ice;
    double? generated,producedH2,producedO2;
    bool unknownOutput;
    bool unlimited,unknownLoad,unknownReserve,unbounded;
    internal bool Partial;
    BoundingBoxI bounds;
    internal void Block(CubeBlockComponent b){
        structure.Add(b.Definition.Mass);
        if(blocks++==0)bounds=b.AABB;
        else bounds.Include(b.AABB);
        if(b.BuildProgress<.99999f)unfinished++;
        if(b.HealthIntegrity<.99999f)damaged++;
    }
    internal void Component(Component c,CubeBlockComponent b){
        if(c is SolarGeneratorComponent or WindTurbineComponent or WaterTurbineComponent or ItemToResourceConverterComponent){
            try{Production((IResourceNode)c);}catch(Exception){unknownOutput=true;}
        }
        if(c is ResourceContainerComponent tank&&tank.ResourceType is {} resource){
            if(tank.ResourceEntity.Entity.IsEmpty||!tank.ResourceEntity.Has<ResourceContainerComponent.ResourceContainerData>()){
                Partial=true;return;
            }
            var type=(StringId)resource.Name;
            if(type.Equals(Power)){
                if(tank.MaxChargeValue>0){
                    energy.Add(tank);
                    sources[b.Definition]=sources.GetValueOrDefault(b.Definition)+1;
                }
            }
            else if(type.Equals(H2))hydrogen.Add(tank);
            else if(type.Equals(O2))oxygen.Add(tank);
        }
        if(c is InventoryComponent inv){
            ammunition.Inventory(inv);
            var (max,current)=inv.Mass;
            cargo+=(double)current;
            if((double)max<=0)unbounded=true;else capacity+=(double)max;
        }
        if(c is ProjectileWeaponBaseComponent gun){
            weapons++;
            if(b is FunctionalBlockComponent {Working:true})working++;
            Weapon(gun);
        }
    }
    internal void Item(InventoryComponent inventory,ItemDefinition item,decimal amount){
        ammunition.Stock(inventory,item.Guid,amount);
        if(item.Guid==Ice)ice+=(double)amount*(double)item.MassPerUnit;
    }
    // Read actual generator output separately from the distributor's available power.
    void Production(IResourceNode source){
        var values=new Buffer<ResourceNodeData>(4,Allocator.Pool,"Orbita.Output");
        try{
            source.GetResources(values.GetReference());
            foreach(var item in values.ReadOnlyData){
                if(item.IsConsumer||item.Resource==null)continue;
                var type=(StringId)item.Resource.Name;
                if(type.Equals(Power))generated=(generated??0)+(double)item.Current;
                if(type.Equals(H2))producedH2=(producedH2??0)+(double)item.Current;
                if(type.Equals(O2))producedO2=(producedO2??0)+(double)item.Current;
            }
        }finally{values.Dispose();}
    }
    // These two bindings are not public in SE2 4.1.1. Missing bindings disable only ammo estimates.
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly FieldInfo Inventory=typeof(ProjectileWeaponComponent).GetField("_inventory",Private);
    static readonly FieldInfo Definition=typeof(ProjectileWeaponComponent).GetField("_definition",Private);
    void Weapon(ProjectileWeaponBaseComponent gun){
        ProjectileWeaponDefinition def=null;
        try{
            if(gun is ProjectileWeaponComponent)def=Definition?.GetValue(gun) as ProjectileWeaponDefinition;
            if(def!=null&&!def.AmmoTypes.IsDefaultOrEmpty){
                foreach(var item in def.AmmoTypes){
                    definitions[item.Guid]=item;
                    ammunition.Register(item.Guid);
                }
            }else unknownReserve=true;
        }catch(Exception){unknownReserve=true;}
        try{
            if(gun.Entity.Data.TryGet<ProjectileWeaponBaseComponent.ProjectileWeaponData>(out var state)){
                loaded+=state.Ammo;unlimited|=state.HasUnlimitedAmmo;
                var item=gun.LoadedAmmoItem;
                if(item==null&&def!=null&&!def.AmmoTypes.IsDefaultOrEmpty&&def.AmmoTypes.Length==1)item=def.AmmoTypes[0];
                if(item==null)untyped+=state.Ammo;
                else{
                    definitions[item.Guid]=item;
                    ammunition.Register(item.Guid,state.Ammo,state.HasUnlimitedAmmo);
                }
            }else unknownLoad=true;
        }catch(Exception){unknownLoad=true;}
        if(unknownReserve)return;
        try{
            if(weapons>24||Inventory?.GetValue(gun) is not InventoryComponent origin){
                unknownReserve=true;return;
            }
            foreach(var item in def.AmmoTypes){
                if(!feeds.TryGetValue(item.Guid,out var guns))feeds[item.Guid]=guns=new();
                if(!guns.Contains(origin))guns.Add(origin);
            }
        }catch(Exception){unknownReserve=true;}
    }
    // Run the game's reload search after collecting all local stacks. A
    // forward path in the conveyor graph alone does not guarantee auto-feed.
    internal bool CheckRoutes(long started,bool priority){
        if(unknownReserve||feeds.Count==0)return true;
        checks??=Routes().GetEnumerator();
        try{
            int left=priority?4:2;
            while(left-->0){
                if(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds>=1.3)return false;
                if(!checks.MoveNext()){checks.Dispose();return true;}
            }
            return false;
        }catch(Exception){unknownReserve=true;checks.Dispose();return true;}
    }
    static bool? Path(InventoryComponent source,InventoryComponent gun,ItemDefinition item){
        try{
            var from=source.ConveyorSystem;var to=gun.ConveyorSystem;
            if(from==null||to==null)return false;
            if(!from.IsInventoryRegistered(source)||!to.IsInventoryRegistered(gun))return null;
            var task=ConveyorSystemComponent.AreConnectedAsync(ConveyorSystemComponent.GetNodeIdByInventory(source),from,
                ConveyorSystemComponent.GetNodeIdByInventory(gun),to,item);
            return task.IsCompleted?task.GetAwaiter().GetResult():null;
        }catch(Exception){return null;}
    }
    static string Location(InventoryComponent inv){
        var block=inv.Entity.TryGet<CubeBlockComponent>();
        if(block==null)return "Инвентарь "+(inv.InventoryIndex+1);
        var p=block.AABB.Min;
        var d=block.Definition;
        var name=Inspection.Label(d,()=>d.LocalizableBlockTypeDisplayName.EvaluateText((Func<string,string>)null));
        return $"{name} · [{p.X}, {p.Y}, {p.Z}] / {inv.InventoryIndex+1}";
    }
    IEnumerable<int> Routes(){
        int budget=64,reported=0;
        foreach(var (id,guns) in feeds){
            var item=definitions[id];
            foreach(var origin in guns){
                if(!Se2Source.Alive(origin.Entity)||!Count(origin,item)){unknownReserve=true;yield break;}
                if(origin.ConveyorSystem!=null){
                    foreach(var inv in ConveyorSystemComponent.IterateReachableInventories(origin,item,false,true)){
                        if(!Count(inv,item)){unknownReserve=true;yield break;}
                    }
                }
                yield return 0;
            }
            foreach(var (source,amount) in ammunition.Missing(id)){
                if(budget<=0||reported++>=32)yield break;
                if(!Se2Source.Alive(source.Entity)||(decimal)source.CountItem(item)!=amount){unknownReserve=true;yield break;}
                bool? connected=false;
                string reason;
                if(source.ConveyorSystem==null)reason="Контейнер вне сети";
                else if(guns.All(g=>g.ConveyorSystem==null))reason="Орудия вне сети";
                else{
                    bool restricted=false;
                    foreach(var gun in guns){
                        if(gun.ConveyorSystem==null)continue;
                        if(--budget<0){connected=null;break;}
                        var route=Path(source,gun,item);
                        yield return 0;
                        if(route==true){connected=true;break;}
                        if(route==null)connected=null;
                        else if(!restricted){
                            if(--budget<0){connected=null;break;}
                            var plain=Path(source,gun,null);
                            yield return 0;
                            if(plain==true)restricted=true;
                            if(plain==null)connected=null;
                        }
                    }
                    reason=connected==true?(!item.CanFitInventoryFilter(source)?"Фильтр контейнера исключает предмет":
                        "Маршрут есть, автоподача не подтверждена"):connected==null?"Маршрут не проверен":
                        restricted?"Фильтр маршрута блокирует предмет":"Нет пути от контейнера к орудиям";
                }
                if(!paths.TryGetValue(id,out var list))paths[id]=list=new();
                list.Add(new(Location(source),amount,reason,connected));
                yield return 0;
            }
        }
    }
    bool Count(InventoryComponent inv,ItemDefinition item)=>
        ammunition.HasRoute(inv,item.Guid)||ammunition.Route(inv,item.Guid,(decimal)inv.CountItem(item));
    string AmmoName(Guid id){
        var item=definitions[id];
        return Inspection.Label(item,()=>item.DisplayName.EvaluateText((Func<string,string>)null));
    }
    internal static double? Mass(Entity e){
        if(e.TryGet<GridMassComputerComponent>() is {ComputedMass:>0} computer&&float.IsFinite(computer.ComputedMass))return computer.ComputedMass;
        if(e.Data.TryGet<RigidBodyMassProperties>(out var p)&&p.InvMass>0&&float.IsFinite(p.InvMass))return 1d/p.InvMass;
        return null;
    }
    static double[] Forces(Thrust6Directions f){
        var values=new double[6];
        for(int i=0;i<6;i++){
            values[i]=Math.Abs(f.GetDirectionValue((Base6Directions.Direction)i));
            if(!double.IsFinite(values[i]))return null;
        }
        return values;
    }
    internal Telemetry Finish(CubeGridComponent grid,bool skipped,LinkedGrids links){
        links??=GridConnections.TerminalOnly(grid);
        double? mass=null,available=null,consumed=null;
        double[] thrust=null,brake=null;
        try{mass=Mass(grid.Entity);}catch(Exception){}
        try{
            if(grid.Entity.TryGet<ResourceDistributorComponent>()?.TryGetResourceStats(Power) is {} stats){
                available=(double)stats.AvailableResources;consumed=(double)stats.ConsumedResources;
            }
        }catch(Exception){}
        try{
            if(grid.Entity.Data.TryGet<MaxThrustData>(out var forces)){
                thrust=Forces(forces.Regular);brake=Forces(forces.Braking);
            }
        }catch(Exception){}
        var span=bounds.Max-bounds.Min;
        double cell=CubeGridComponent.CELL_SIZE;
        var size=new[]{(1+span.X)*cell,(1+span.Y)*cell,(1+span.Z)*cell};
        bool complete=!Partial&&!skipped;
        var breakdown=weapons==0?null:ammunition.Summarize(AmmoName,!unknownLoad&&untyped==0,complete,!unknownReserve);
        if(breakdown!=null&&complete&&!unknownReserve)
            for(int i=0;i<breakdown.Length;i++)if(paths.TryGetValue(breakdown[i].Item,out var info))
                breakdown[i]=breakdown[i] with {Paths=info.ToArray()};
        var ammo=breakdown==null||unknownReserve||!complete?null:breakdown.Where(r=>r.Available>0)
            .Select(r=>new Row(r.Name,r.Available.Value)).ToArray();
        var stores=sources.Select(p=>new Row(Inspection.Label(p.Key,
            ()=>p.Key.LocalizableBlockTypeDisplayName.EvaluateText((Func<string,string>)null)),p.Value)).ToArray();
        return new(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),blocks,damaged,unfinished,size,
            mass,structure.Read(grid.CubeBlockStorage.CubeBlockCount),links?.Count,links?.Mass,
            cargo,capacity>0&&!unbounded?capacity:null,ice,energy.Read(3600),hydrogen.Read(1),
            available,consumed,unknownOutput?null:generated,unknownOutput?null:producedH2,
            thrust,brake,weapons,working,unknownLoad||weapons==0?null:loaded,
            unlimited,ammo,!complete){
            Oxygen=oxygen.Read(1),ProducedO2=unknownOutput?null:producedO2,
            Ammo=breakdown,EnergySources=stores,UntypedLoaded=unknownLoad?null:untyped,Physical=links?.Physical
        };
    }
}
