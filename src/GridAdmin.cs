using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using Keen.Game2.Simulation.GameSystems.Factions;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Physicss;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Builders;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Data;

namespace Orbita;

internal static class GridAdmin{
    static void Log(Exception ex)=>MapPlugin.Log("Admin adapter "+ex);
    internal static async System.Threading.Tasks.Task Run(MapAccess access,AdminJob job,Session session,CubeGridComponent grid,
        IdentityId local,ConcurrentQueue<(int Id,bool OwnerChanged)> refresh,CubeGridComponent destination){
        var r=job.Request;
        try{
            await session.Scene.MoveToDCS();
            access.Commands.Execute(job,grid,()=>access.CanModify(r.Revision)&&!session.IsUnloading
                &&session.Scene.IsCurrentThreadDCS()&&session.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().Any()
                &&!grid.GridClosing&&Se2Source.Alive(grid.Entity)&&grid.Entity.Scene==session.Scene&&session.IsEntityInScene(grid.Entity)
                &&ReferenceEquals(grid.Entity.TryGet<CubeGridComponent>(),grid)&&grid.CubeBlockStorage!=null,
                ()=>r.Action=="transfer"?CargoTransfer.Inspect(session,grid,destination,r):Inspect(session,grid,local,r.Action),Log);
            if(r.Confirm){refresh.Enqueue((r.Id,r.Action=="owner"));if(r.Action=="transfer")refresh.Enqueue((r.ToId,false));}
        }catch(Exception ex){
            access.Commands.Execute(job,null,()=>false,null,Log);
            Log(ex);
        }
    }
    static AdminPlan Inspect(Session session,CubeGridComponent grid,IdentityId local,string action){
        var entity=grid.Entity.DEntity;
        int version=grid.CubeBlockStorage.Version;
        var plan=action switch{
            "stop"=>Stop(session,grid),
            "owner"=>Owner(session,grid,local),
            "cargo"=>CargoAdmin.Inspect(grid),
            _=>throw new AdminError("Неизвестная операция.")
        };
        return new(plan.Panel,r=>{
            if(!entity.Equals(grid.Entity.DEntity)||version!=grid.CubeBlockStorage.Version)
                throw new AdminError("Конструкция изменилась. Обновите данные.");
            return plan.Apply(r);
        });
    }

    internal static Dictionary<Entity,RigidBodyData> Assembly(Session session,CubeGridComponent grid){
        var find=session.SessionComponents.Components.OfType<IFindConnectedEntities>().FirstOrDefault()
            ??throw new AdminError("Система физических связей недоступна.");
        if(find.IsConnectedToStaticEntity(grid.Entity))throw new AdminError("Сначала отстыкуйтесь от станции.");
        using Buffer<Entity,Inline8<Entity>> buffer=Keen.VRage.Library.Memory.Buffer.Inline8<Entity>("Orbita");
        GridConnections.Collect(find,grid.Entity,buffer);
        var bodies=new Dictionary<Entity,RigidBodyData>(ReferenceEqualityComparer.Instance);
        foreach(var e in buffer){
            if(!Se2Source.Alive(e)||!session.IsEntityInScene(e))throw new AdminError("Связанный объект выгружается.");
            if(e.TryGet<CubeGridComponent>() is not {} related)continue;
            if(related.GridClosing||!e.Components.OfType<GridPhysicsComponent>().Any(p=>p.GridMotionType==BodyArgs.Motion.Dynamic)
                ||!e.Data.TryGet<RigidBodyData>(out var body))
                throw new AdminError("Среди связанных объектов есть станция или недоступный корабль.");
            bodies[e]=body;
        }
        if(!bodies.ContainsKey(grid.Entity)||grid.GetAllGridsInShip().Any(e=>!bodies.ContainsKey(e)))
            throw new AdminError("Не удалось проверить все стыковки.");
        return bodies;
    }
    static AdminPlan Stop(Session session,CubeGridComponent grid){
        var before=Assembly(session,grid);
        var members=before.Select(p=>new{
            name=p.Key.TryGetLocalizedDisplayName(null)??"Конструкция",speed=p.Value.LinearVelocity.Length(),
            spin=p.Value.AngularVelocity.Length(),id=p.Key.DEntity.ToString()
        }).ToArray();
        var keys=before.ToDictionary(p=>p.Key,p=>p.Key.DEntity);
        return new(new{members},r=>{
            var now=Assembly(session,grid);
            if(now.Count!=keys.Count||now.Keys.Any(e=>!keys.TryGetValue(e,out var id)||!id.Equals(e.DEntity)))
                throw new AdminError("Состав связки изменился. Проверьте стыковки.");
            try{
                foreach(var e in now.Keys)e.Data.TryWrite(new RigidBodyData(Vector3.Zero,Vector3.Zero));
                foreach(var e in now.Keys)
                    if(!e.Data.TryGet<RigidBodyData>(out var body)||body.LinearVelocity!=Vector3.Zero||body.AngularVelocity!=Vector3.Zero)
                        throw new AdminError("SE2 не подтвердила остановку.");
            }catch{
                foreach(var pair in now)pair.Key.Data.TryWrite(pair.Value);
                throw;
            }
            return $"Скорость и вращение сброшены у {now.Count} конструкций.";
        });
    }

    static Dictionary<Entity,IdentityId> Owners(CubeGridComponent grid){
        var owners=new Dictionary<Entity,IdentityId>(ReferenceEqualityComparer.Instance);
        void Add(Entity e){
            if(e==null||EntityAllocator.IsStub(e))return;
            if(!Se2Source.Alive(e))throw new AdminError("Часть блоков недоступна.");
            if(e.TryGet<OwnershipComponent>() is {} oc)owners[e]=oc.Owner;
        }
        Add(grid.Entity);
        foreach(var b in grid.CubeBlockStorage.GetAllCubeBlocks())Add(b?.Entity);
        if(owners.Count==0)throw new AdminError("У конструкции нет изменяемого владельца.");
        return owners;
    }
    static AdminPlan Owner(Session session,CubeGridComponent grid,IdentityId local){
        var service=session.TryGet<OwnershipSessionComponent>()??throw new AdminError("Смена владельца недоступна.");
        var identities=session.TryGet<IdentitiesSessionComponent>()??throw new AdminError("Не удалось получить игроков.");
        var factions=session.TryGet<FactionsSessionComponent>();
        Dictionary<string,IdentityId> Choices(){
            var ids=new Dictionary<string,IdentityId>();
            void Add(IdentityId i){if(i.IsValid())ids[((long)i).ToString()]=i;}
            if(local.IsValid()&&identities.IsPlayerIdentity(local))Add(local);
            foreach(var id in identities.GetPlayerIdentityIds())Add(id);
            if(factions!=null)foreach(var id in factions.GetFactionIdentities())Add(id);
            return ids;
        }
        string Name(IdentityId i){
            string role=!i.IsValid()?"Без владельца":(long)i==(long)local?"Я":
                identities.IsHostileNPC(i)?"Враждебный NPC":identities.IsNPC(i)?"NPC":
                factions?.IsFactionIdentity(i)==true?"Фракция":"Игрок";
            return role+" #"+(long)i;
        }
        var before=Owners(grid);
        var choices=Choices();
        var options=choices.ToDictionary(p=>p.Key,p=>Name(p.Value));
        options.Add("npc","Нейтральный NPC");
        options.Add("hostile","Враждебный NPC");
        var current=before.Values.GroupBy(i=>(long)i).Select(g=>new{name=Name(g.First()),count=g.Count()}).ToArray();
        return new(new{current,options},r=>{
            bool npc=r.Owner is "npc" or "hostile", hostile=r.Owner=="hostile";
            if(r.Owner==null||!options.ContainsKey(r.Owner)||!npc&&!Choices().ContainsKey(r.Owner))
                throw new AdminError("Получатель недоступен.");
            var to=choices.GetValueOrDefault(r.Owner);
            var now=Owners(grid);
            if(before.Count!=now.Count||now.Any(p=>!before.TryGetValue(p.Key,out var old)||(long)old!=(long)p.Value))
                throw new AdminError("Владельцы изменились. Обновите данные.");
            bool Match(IdentityId id)=>npc?identities.IsNPC(id)&&identities.IsHostileNPC(id)==hostile:(long)id==(long)to;
            var changes=now.Where(p=>!Match(p.Value)).ToArray();
            if(changes.Length==0)throw new AdminError("Этот владелец уже установлен.");
            try{
                foreach(var p in changes){
                    if(Match(p.Key.TryGet<OwnershipComponent>().Owner))continue;
                    if(!(npc?service.TryTransferToNPC(p.Key,hostile):service.TryTransferOwnership(p.Value,to,p.Key)))
                        throw new AdminError("Игра отклонила смену владельца.");
                }
                if(now.Keys.Any(e=>!Match(e.TryGet<OwnershipComponent>().Owner)))
                    throw new AdminError("Смена владельца не подтверждена.");
            }catch{
                foreach(var p in now)if((long)p.Key.TryGet<OwnershipComponent>().Owner!=(long)p.Value)
                    service.TryTransferOwnership(p.Key,p.Value);
                if(now.Any(p=>(long)p.Key.TryGet<OwnershipComponent>().Owner!=(long)p.Value))
                    throw new AdminError("Частичный откат. Проверьте владельцев блоков.");
                throw;
            }
            return $"Новый владелец — {options[r.Owner]}. Изменено объектов — {changes.Length}.";
        });
    }
}
