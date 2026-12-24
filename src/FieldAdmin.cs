using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Physicss;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Resources;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Resources;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.Game2.Simulation.WorldObjects.Shared;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Builders;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Character;
using Keen.VRage.Physics.Data;
using Keen.VRage.Voxels.Components;

namespace Orbita;

internal static class FieldAdmin {
    static bool Live(Session s,Entity e)=>Se2Source.Alive(e)&&e.Scene==s.Scene&&s.IsEntityInScene(e);
    static bool Valid(Session s,CubeGridComponent g)=>g!=null&&Live(s,g.Entity)&&!g.GridClosing
        &&g.CubeBlockStorage!=null&&ReferenceEquals(g.Entity.TryGet<CubeGridComponent>(),g);
    static string Name(Entity e)=>e.TryGetLocalizedDisplayName(null)??"Конструкция";
    static void Log(Exception ex)=>MapPlugin.Log("Field admin "+ex);

    // Translate the whole group inside one physics phase. Resolve every scene separately.
    static int MotionSlot(Scene scene){
        Type Phase(string name)=>typeof(IPhysics).Assembly.GetType("Keen.VRage.Physics.Havok."+name,true);
        int End(string name)=>scene.GetSequenceIndicesOf(Phase(name)).End;
        int slot=End("PhysicsUpdate+OnProcessSharedMotionChanges")+1;
        if(slot<=0||End("PhysicsUpdate+OnProcessMotionTypeChanges")>=slot||
           End("Constraints.HavokConstraintManager+OnUpdateSharedMotionConstraints")>=slot)
            throw new AdminError("Нет безопасного окна перемещения.");
        foreach(var phase in new[]{"CollectMutatedBodies","UpdateStaticBodyClusters","UpdateBodyClusters","CollectDataForBodies",
            "CollectMassProperties","CollectChangesForDynamicBodies","CollectDataForDynamicBodies","ApplyDataForSharedMotionDynamicBodies",
            "ApplySharedMotionImpulses","Step"})
            if(scene.GetSequenceIndicesOf(Phase("PhysicsUpdate+On"+phase)).Begin<slot)
                throw new AdminError("Порядок физики изменился. Перемещение отменено.");
        return slot;
    }
    internal static async Task Run(MapAccess access,AdminJob job,Session session,CubeGridComponent[] grids,Entity observer,
        Body[] map,ConcurrentQueue<(int Id,bool OwnerChanged)> refresh){
        var r=job.Request;
        try{
            int slot=-1;
            if(r.Move&&r.Confirm){
                slot=MotionSlot(session.Scene);
                await new Scene.DCSToken(session.Scene,slot);
            }else await session.Scene.MoveToDCS();
            bool pilot=r.Action=="pilot";
            var root=pilot?observer:grids[0]?.Entity;
            access.Commands.Execute(job,root,()=>access.CanModify(r.Revision)&&!session.IsUnloading
                &&session.Scene.IsCurrentThreadDCS()&&session.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().Any()
                &&(slot<0||Equals(typeof(Scene).GetField("_currentJobGroupIndex",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(session.Scene),slot))
                &&(pilot?Live(session,observer)&&observer.TryGet<CharacterComponent>()!=null:grids.All(g=>Valid(session,g))),
                ()=>r.Move?Move(session,root,r,map):Edit(session,grids,observer,r),Log);
            if(r.Confirm)foreach(int id in r.Selection())refresh.Enqueue((id,false));
        }catch(Exception ex){
            access.Commands.Execute(job,null,()=>false,null,Log);Log(ex);
        }
    }

    static Entity[] Connected(Session s,Entity root){
        using var buffer=Keen.VRage.Library.Memory.Buffer.Inline8<Entity>("Orbita.Physical");
        s.Get<IFindConnectedEntities>().FindConnectedEntities(root,buffer,new IFindConnectedEntities.SearchArguments{
            IncludeRoot=true,IncludeSeatable=true,IncludeConstrained=true,IncludeIntersecting=false
        });
        var entities=new HashSet<Entity>(ReferenceEqualityComparer.Instance){root};
        foreach(var e in buffer)entities.Add(e);
        return entities.ToArray();
    }
    static void CheckRemoval(Session s,CubeGridComponent grid,Entity origin,AdminRequest r){
        var e=grid.Entity;
        if(!Live(s,origin)||origin==e||GridAdmin.Assembly(s,grid).Count!=1||Connected(s,e).Length!=1)
            throw new AdminError("Нужен отдельный корабль без экипажа и стыковок.");
        if(r.RemoveShip){
            if(grid.CubeBlockStorage.CubeBlockCount!=r.ExpectedBlocks)
                throw new AdminError("Конструкция изменилась. Обновите список.");
            return;
        }
        bool Owned(Entity x)=>x.TryGetOwner() is {} owner&&owner.IsValid();
        if(grid.CubeBlockStorage.CubeBlockCount>r.MaxBlocks||
            !(Vector3D.Distance(e.Data.GetWorldTransform().Position,origin.Data.GetWorldTransform().Position)<=r.Distance)||
            Owned(e))
            throw new AdminError("Проверьте размер, владельца, расстояние и стыковки объекта "+Name(e));
        foreach(var b in grid.CubeBlockStorage.GetAllCubeBlocks()){
            if(b==null)continue;
            if(b is FunctionalBlockComponent)throw new AdminError("Обнаружен функциональный блок. Удаление отменено.");
            if(b.Entity==null||EntityAllocator.IsStub(b.Entity))continue;
            if(!Live(s,b.Entity)||Owned(b.Entity)||b.Entity.Components.Any(c=>c is InventoryComponent or ResourceContainerComponent))
                throw new AdminError("Обнаружен владелец, инвентарь или недоступный блок.");
        }
    }

    static AdminPlan Edit(Session s,CubeGridComponent[] grids,Entity observer,AdminRequest r){
        var ids=r.Selection();
        var keys=grids.Select(g=>(g.Entity.DEntity,g.CubeBlockStorage.Version)).ToArray();
        var blocks=new List<CubeBlockComponent>();
        var tanks=new List<ResourceContainerComponent>();
        var members=new List<object>();
        bool cleanup=r.RemoveShip||r.Action=="cleanup",finish=r.Action=="finish",repair=finish||r.Action=="restore";
        var resource=StringId.Get(r.Action switch{"charge"=>"ResourceElectricity","oxygen"=>"ResourceOxygen",_=>"ResourceHydrogen"});
        bool Matches(ResourceContainerComponent c)=>c.ResourceType!=null&&c.MaxChargeValue>0&&((StringId)c.ResourceType.Name).Equals(resource);
        bool Needs(CubeBlockComponent b)=>!b.IsDestroyed&&(b.HealthIntegrity<.99999f||finish&&b.BuildProgress<.99999f);
        bool limited=false;
        void Prepare(){
            blocks.Clear();tanks.Clear();members.Clear();
            if(grids.Sum(g=>(long)g.CubeBlockStorage.CubeBlockCount)>100000)
                throw new AdminError("Выполняйте обработку партиями до 100 000 блоков.");
            for(int i=0;i<grids.Length;i++){
                var g=grids[i];
                if(!Valid(s,g)||!keys[i].DEntity.Equals(g.Entity.DEntity)||keys[i].Version!=g.CubeBlockStorage.Version)
                    throw new AdminError("Конструкция изменилась. Обновите список.");
                int start=blocks.Count+tanks.Count;
                if(cleanup)CheckRemoval(s,g,observer,r);
                else foreach(var b in g.CubeBlockStorage.GetAllCubeBlocks()){
                    if(b==null)continue;
                    if(blocks.Count+tanks.Count>=1000){limited=true;break;}
                    if(repair){if(Needs(b))blocks.Add(b);continue;}
                    if(!Se2Source.Alive(b.Entity))continue;
                    foreach(var c in b.Entity.Components){
                        if(tanks.Count>=1000){limited=true;break;}
                        if(c is ResourceContainerComponent tank&&Matches(tank)&&!tank.ResourceEntity.Entity.IsEmpty&&
                            tank.ResourceEntity.Has<ResourceContainerComponent.ResourceContainerData>()&&tank.CurrentChargeValue<tank.MaxChargeValue)tanks.Add(tank);
                    }
                }
                members.Add(new{id=ids[i],name=Name(g.Entity),count=cleanup?g.CubeBlockStorage.CubeBlockCount:blocks.Count+tanks.Count-start});
            }
        }
        Prepare();
        var original=blocks.Cast<object>().Concat(tanks).ToArray();
        if(!cleanup&&original.Length==0)throw new AdminError("Нет подходящих блоков для изменения.");
        return new(new{members,total=cleanup?grids.Length:original.Length,limited},confirm=>{
            Prepare();
            if(!original.SequenceEqual(blocks.Cast<object>().Concat(tanks),ReferenceEqualityComparer.Instance))
                throw new AdminError("Список блоков изменился. Проверьте операцию заново.");
            int done=0;
            try{
                if(cleanup)foreach(var g in grids){s.MarkEntityForClose(g.Entity,false);done++;}
                foreach(var b in blocks){
                    float target=finish?1:b.BuildProgress;
                    b.ChangeBuildProgress(Math.Max(0,target-b.EffectiveBuildProgress));
                    if(b.EffectiveBuildProgress>=target-.0001f)done++;
                }
                foreach(var t in tanks){
                    t.ResourceEntity.GetWritePtr<ResourceContainerComponent.ResourceContainerData>().CurrentChargeValue=t.MaxChargeValue;
                    if(t.CurrentChargeValue==t.MaxChargeValue)done++;
                }
            }catch(Exception ex){
                Log(ex);throw new AdminError($"Прервано после {done} изменений. Проверьте объекты перед повтором.");
            }
            int total=cleanup?grids.Length:original.Length;
            if(done!=total)throw new AdminError($"Игра подтвердила {done} из {total}. Проверьте состояние блоков.");
            return cleanup?$"К удалению отправлено конструкций · {done}":$"Обновлено блоков · {done}";
        });
    }

    static AdminPlan Move(Session s,Entity root,AdminRequest r,Body[] map){
        var target=new Vector3D(r.X.Value,r.Y.Value,r.Z.Value);
        bool self=r.Action=="pilot";
        Entity[] Set(){
            if(!Live(s,root))throw new AdminError("Объект недоступен.");
            if(self){
                if(root.TryGet<CharacterComponent>()==null||root.TryGet<SeatableComponent>()?.CurrentSeat!=null)
                    throw new AdminError("Для отдельного перемещения выйдите из кресла.");
                return [root];
            }
            var grids=GridAdmin.Assembly(s,root.TryGet<CubeGridComponent>());
            var all=Connected(s,root);
            if(all.Length>64||grids.Keys.Any(e=>!all.Contains(e))||all.Any(e=>!Live(s,e)||
                !e.Data.Has<WorldTransform>()||(!grids.ContainsKey(e)&&e.TryGet<CharacterComponent>()==null)))
                throw new AdminError("Не удалось подтвердить состав физической связки.");
            return all;
        }
        var group=Set();
        var keys=group.ToDictionary(e=>e,e=>e.DEntity);
        var members=group.Select(e=>new{name=Name(e),count=e.TryGet<CubeGridComponent>()?.CubeBlockStorage.CubeBlockCount??0}).ToArray();
        double Radius(Entity e){
            if(e.TryGet<CubeGridComponent>() is not {} grid)return 1;
            var scan=new RadarReader();
            foreach(var b in grid.CubeBlockStorage.GetAllCubeBlocks())if(b!=null)scan.Block(b);
            return scan.Finish(false).Hull;
        }
        void Clear(){
            var origin=root.Data.GetWorldTransform().Position;
            double radius=group.Max(e=>Vector3D.Distance(origin,e.Data.GetWorldTransform().Position)+Radius(e))+5;
            if(!double.IsFinite(radius)||Vector3D.Distance(origin,target)<1)throw new AdminError("Проверьте координаты перемещения.");
            foreach(var b in map){
                if(b.Kind is not ("planet" or "asteroid"))continue;
                if(Vector3D.Distance(target,new Vector3D(b.X,b.Y,b.Z))<=radius+b.Radius)
                    throw new AdminError("Точка пересекается с объектом "+b.Name);
            }
            foreach(var e in s.GetEntitiesOfType<CubeGridComponent>()){
                if(!Live(s,e)||keys.ContainsKey(e))continue;
                double d=Vector3D.Distance(target,e.Data.GetWorldTransform().Position);
                if(d<=radius+10000&&d<=radius+Radius(e))throw new AdminError("Место занято конструкцией "+Name(e));
            }
            foreach(var e in s.GetEntitiesOfType<CharacterComponent>()){
                if(!Live(s,e)||keys.ContainsKey(e))continue;
                if(Vector3D.Distance(target,e.Data.GetWorldTransform().Position)<radius+1)
                    throw new AdminError("В месте назначения находится персонаж.");
            }
            foreach(var e in s.GetEntitiesOfType<VoxelPlanetComponent>()){
                if(Live(s,e)&&Vector3D.Distance(target,e.Data.GetWorldTransform().Position)<=radius+e.TryGet<VoxelPlanetComponent>().RadiusWithMaxHills)
                    throw new AdminError("Точка внутри рельефа планеты.");
            }
            foreach(var e in s.GetEntitiesOfType<VoxelStorageComponentBase>()){
                if(!Live(s,e)||e.TryGet<VoxelStorageComponentBase>() is not {} v||v is VoxelPlanetComponent||v.Storage==null)continue;
                var center=v.StorageToWorldPosition(new Vector3I(v.Storage.Size/2));
                if(Vector3D.Distance(center,target)<=radius+v.Storage.Size.Length()*v.VoxelSize*.5)
                    throw new AdminError("Точка занята воксельным объектом.");
            }
        }
        Clear();
        return new(new{members,total=group.Length},confirm=>{
            var current=Set();
            if(current.Length!=keys.Count||current.Any(e=>!keys.TryGetValue(e,out var id)||!id.Equals(e.DEntity)))
                throw new AdminError("Стыковки или экипаж изменились.");
            Clear();
            var offset=target-root.Data.GetWorldTransform().Position;
            var poses=group.Select(e=>(e,pose:e.Data.GetWorldTransform(),soft:e.Data.TryGet<SoftTransform>(out var st)?st:(SoftTransform?)null)).ToArray();
            int i=0;
            try{
                for(;i<poses.Length;i++){
                    var (e,pose,soft)=poses[i];
                    pose.Position+=offset;
                    e.Data.Teleport(pose);
                    if(soft.HasValue)e.Data.Set(new SoftTransform{Value=pose});
                }
            }catch{
                for(int j=Math.Min(i,poses.Length-1);j>=0;j--){
                    var (e,old,soft)=poses[j];
                    try{e.Data.Teleport(old);if(soft.HasValue)e.Data.Set(soft.Value);}catch(Exception ex){Log(ex);}
                }
                throw new AdminError("Сбой перемещения. Выполнена попытка отката. Проверьте связку.");
            }
            return $"Перемещено объектов · {group.Length}";
        });
    }
}
