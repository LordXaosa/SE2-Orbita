using System;
using System.Linq;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;

namespace Orbita;

internal static class CargoTransfer {
    record Endpoint(InventoryComponent Inventory,DEntity Entity,int Slot,string Name);
    static Endpoint Resolve(Session session,CubeGridComponent grid,string key){
        if(grid!=null&&!grid.GridClosing&&Se2Source.Alive(grid.Entity)&&grid.Entity.Scene==session.Scene
            &&session.IsEntityInScene(grid.Entity)&&ReferenceEquals(grid.Entity.TryGet<CubeGridComponent>(),grid)&&grid.CubeBlockStorage!=null){
            foreach(var b in grid.CubeBlockStorage.GetAllCubeBlocks()){
                if(!Se2Source.Alive(b?.Entity))continue;
                foreach(var c in b.Entity.Components){
                    if(c is not InventoryComponent inv||WarehouseReader.Key(inv)!=key)continue;
                    var p=b.AABB.Min;
                    var label=WarehouseReader.Label(inv);
                    return new(inv,b.Entity.DEntity,inv.InventoryIndex,$"{label} · [{p.X}, {p.Y}, {p.Z}] / {inv.InventoryIndex+1}");
                }
            }
        }
        throw new AdminError("Состав конструкции изменился. Обновите склад.");
    }
    internal static AdminPlan Inspect(Session session,CubeGridComponent grid,CubeGridComponent destination,AdminRequest r){
        if(!r.TransferValid)throw new AdminError("Проверьте предмет и количество.");
        var a=Resolve(session,grid,r.From);
        var b=Resolve(session,destination,r.To);
        var from=a.Inventory;
        var to=b.Inventory;
        if(ReferenceEquals(from,to))throw new AdminError("Выберите другой контейнер.");
        var amount=r.Amount.Value;
        ItemDefinition Check(){
            var stacks=from.Items;
            if(r.Stack>=stacks.Length||stacks[r.Stack].Definition.Guid!=r.Item||(decimal)stacks[r.Stack].Amount!=r.Available)
                throw new AdminError("Исходная стопка изменилась. Обновите склад.");
            var d=stacks[r.Stack].Definition;
            AdminCommands.Delta(0,amount,d.IsDivisible);
            if((decimal)(FixedPoint)amount!=amount||!d.CanFitInventoryFilter(to))
                throw new AdminError("Фильтр или точность количества не позволяют перенос.");
            var (max,current)=to.Mass;
            if((decimal)max>0&&(decimal)current+amount*(decimal)d.MassPerUnit>(decimal)max)
                throw new AdminError("Не хватает места в контейнере назначения.");
            return d;
        }
        var def=Check();
        var name=WarehouseReader.Describe(def).Name;
        decimal before=(decimal)from.CountItem(def),target=(decimal)to.CountItem(def);
        var metadata=from.Items[r.Stack].MetaData;
        return new(new{from=a.Name,to=b.Name,name,amount,before,target},confirm=>{
            if(!r.SameTarget(confirm)||Resolve(session,grid,r.From)!=a||Resolve(session,destination,r.To)!=b||
                !ReferenceEquals(Check(),def)||!Equals(metadata,from.Items[r.Stack].MetaData)||
                before!=(decimal)from.CountItem(def)||target!=(decimal)to.CountItem(def))
                throw new AdminError("Остатки изменились. Проверьте перенос заново.");
            // Preserve the original stack metadata. Never simulate a move by
            // spawning and deleting items, or retry after an ambiguous result.
            from.TransferByIdx(to,r.Stack,null,(FixedPoint)amount,false);
            decimal taken=before-(decimal)from.CountItem(def),added=(decimal)to.CountItem(def)-target;
            if(taken==0&&added==0)throw new AdminError("SE2 отклонила перенос. Проверьте вместимость и фильтры.");
            if(taken!=amount||added!=amount)
                throw new AdminError($"Проверьте остатки. Списано {taken}, зачислено {added}. Повтор отключён.");
            return $"{name} · перенесено {added} · осталось {before-taken}";
        });
    }
}
