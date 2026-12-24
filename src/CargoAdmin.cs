using System;
using System.Collections.Generic;
using System.Linq;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;

namespace Orbita;

internal static class CargoAdmin{
    record Slot(InventoryComponent Inventory,string Name,Dictionary<Guid,decimal> Amounts,HashSet<Guid> Protected,
        Dictionary<Guid,string> Names,DEntity EntityId,int InventoryIndex);
    static bool Editable(ItemDefinition d)=>d.IsStackable&&d.DefaultMetaData==null&&
        d.Type is ItemTypes.Ore or ItemTypes.Material or ItemTypes.Component or ItemTypes.Item or ItemTypes.Consumable;
    static string Label(ItemDefinition d)=>Inspection.Label(d,()=>d.DisplayName.EvaluateText((Func<string,string>)null));
    static Slot Read(InventoryComponent inventory,string name){
        var amounts=new Dictionary<Guid,decimal>();
        var locked=new HashSet<Guid>();
        var names=new Dictionary<Guid,string>();
        foreach(var stack in inventory.Items){
            var id=stack.Definition.Guid;
            amounts[id]=amounts.GetValueOrDefault(id)+(decimal)stack.Amount;
            if(!Editable(stack.Definition)||stack.MetaData!=null){
                locked.Add(id);
                names[id]=Label(stack.Definition);
            }
        }
        return new(inventory,name,amounts,locked,names,inventory.Entity.DEntity,inventory.InventoryIndex);
    }
    internal static AdminPlan Inspect(CubeGridComponent grid){
        var slots=new List<Slot>();
        foreach(var b in grid.CubeBlockStorage.GetAllCubeBlocks()){
            if(!Se2Source.Alive(b?.Entity))continue;
            foreach(var c in b.Entity.Components){
                if(c is not InventoryComponent inventory)continue;
                var d=b.Definition;
                var name=b.Entity.TryGetLocalizedDisplayName(null)??Inspection.Label(d,()=>d.LocalizableBlockTypeDisplayName.EvaluateText((Func<string,string>)null));
                var p=b.AABB.Min;
                slots.Add(Read(inventory,$"{name} · [{p.X}, {p.Y}, {p.Z}] / {inventory.InventoryIndex+1}"));
            }
        }
        if(slots.Count==0)throw new AdminError("На этой конструкции нет доступных инвентарей.");
        var catalog=new Dictionary<Guid,ItemDefinition>();
        foreach(var d in Singleton<DefinitionManager>.Instance.GetDefinitionsOfTypeAndDescendants<ItemDefinition>())
            if(Editable(d))catalog[d.Guid]=d;
        var items=catalog.Values.Select(d=>new{id=d.Guid,name=Label(d),divisible=d.IsDivisible,mass=(decimal)d.MassPerUnit}).OrderBy(d=>d.name).ToArray();
        var containers=slots.Select((s,index)=>{
            var (max,current)=s.Inventory.Mass;
            return new{index,s.Name,max=(decimal)max,current=(decimal)current,s.Amounts,s.Protected,s.Names};
        }).ToArray();
        return new(new{items,containers},r=>{
            if(r.Container is not int index||index<0||index>=slots.Count||r.Item is not Guid id||!catalog.TryGetValue(id,out var d))
                throw new AdminError("Выберите контейнер и предмет из списка.");
            var slot=slots[index];
            var inv=slot.Inventory;
            bool present=false;
            foreach(var b in grid.CubeBlockStorage.GetAllCubeBlocks()){
                if(ReferenceEquals(b?.Entity,inv.Entity)){present=true;break;}
            }
            if(!present||!Se2Source.Alive(inv.Entity)||!inv.Entity.Components.Contains(inv)
                ||!slot.EntityId.Equals(inv.Entity.DEntity)||slot.InventoryIndex!=inv.InventoryIndex)
                throw new AdminError("Контейнер больше не доступен.");
            var actual=Read(inv,slot.Name);
            var old=slot.Amounts.GetValueOrDefault(id);
            if(actual.Protected.Contains(id)||slot.Protected.Contains(id)||actual.Amounts.GetValueOrDefault(id)!=old||(decimal)inv.CountItem(d)!=old)
                throw new AdminError("Предмет защищён или количество изменилось. Обновите данные.");
            var delta=AdminCommands.Delta(old,r.Amount,d.IsDivisible);
            if(delta>0){
                if(!d.CanFitInventoryFilter(inv))throw new AdminError("Фильтр этого инвентаря не принимает предмет.");
                var (max,current)=inv.Mass;
                if((decimal)max>0&&(decimal)current+delta*(decimal)d.MassPerUnit>(decimal)max)
                    throw new AdminError("Не хватает свободной грузоподъёмности.");
                inv.AddItemByDef(d,null,(FixedPoint)delta,false);
            }else inv.RemoveItemByDef(d,(FixedPoint)(-delta));
            decimal after=(decimal)inv.CountItem(d);
            if(after!=r.Amount){
                if(after==old)throw new AdminError("Игра отклонила изменение. Проверьте вместимость и фильтры.");
                if(after>old)inv.RemoveItemByDef(d,(FixedPoint)(after-old));
                else inv.AddItemByDef(d,null,(FixedPoint)(old-after),false);
                throw new AdminError((decimal)inv.CountItem(d)==old?"Неполное изменение отменено.":"Не удалось вернуть остаток. Проверьте контейнер.");
            }
            return $"{slot.Name} · {Label(d)} · {old} → {after}";
        });
    }
}
