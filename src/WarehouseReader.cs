using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.DCS.Components;

namespace Orbita;

internal sealed class WarehouseReader {
    sealed class Token { internal readonly string Key=Guid.NewGuid().ToString("N"); }
    static readonly ConditionalWeakTable<InventoryComponent,Token> tokens=new();
    internal static string Key(InventoryComponent c)=>tokens.GetValue(c,static _=>new()).Key;
    internal static string Label(InventoryComponent inv){
        try{
            var text=inv.Entity.TryGetLocalizedDisplayName(null);
            if(!string.IsNullOrWhiteSpace(text))return text;
            if(inv.Entity.TryGet<CubeBlockComponent>()?.Definition is {} d)
                return Inspection.Label(d,()=>d.LocalizableBlockTypeDisplayName.EvaluateText((Func<string,string>)null));
        }catch(Exception){ /* A missing mod translation must not hide cargo. */ }
        return "Инвентарь";
    }
    internal static Goods Describe(ItemDefinition d)=>new(d.Guid,
        Inspection.Label(d,()=>d.DisplayName.EvaluateText((Func<string,string>)null)),
        d.Type.ToString(),d.IsDivisible,(decimal)d.MassPerUnit);
    readonly Dictionary<Guid,Goods> catalog=new();
    readonly Ledger ledger=new();
    readonly HashSet<string> seen=new();
    readonly List<Store> rows=new();
    Task<Stocks> result;
    GridIndex.Ship[] fleet;
    int ship,bin,pending,skipped;
    long next,started;
    internal void Refresh(){next=0;fleet=null;}
    internal void Step(GridIndex index,MapAccess access,string session,long now,Action<string,Exception> warn){
        if(result!=null){
            if(!result.IsCompleted)return;
            var task=result;result=null;
            access.Stock=task.GetAwaiter().GetResult();
        }
        var start=Stopwatch.GetTimestamp();
        if(fleet==null){
            if(now<next)return;
            started=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            fleet=index.Warehouse(out pending);
            ship=bin=skipped=0;seen.Clear();rows.Clear();
        }
        while(ship<fleet.Length){
            var s=fleet[ship];
            if(bin==0&&s.Incomplete)skipped++;
            if(s.Grid!=index.Find(s.Id)||!Se2Source.Alive(s.Grid.Entity)){skipped++;ship++;bin=0;continue;}
            while(bin<s.Bins.Length){
                var b=s.Bins[bin++];
                try{
                    var inv=b.Inventory;
                    var key=Key(inv);
                    if(!Se2Source.Alive(inv.Entity)||!inv.Entity.Components.Contains(inv)){skipped++;continue;}
                    if(!seen.Add(key))continue;
                    var loads=new List<Load>();
                    int stack=0;
                    foreach(var item in inv.Items){
                        var d=item.Definition;
                        if(!catalog.TryGetValue(d.Guid,out var goods))catalog[d.Guid]=goods=Describe(d);
                        loads.Add(new(stack++,goods,(decimal)item.Amount));
                    }
                    var (max,current)=inv.Mass;
                    var label=Label(inv);
                    rows.Add(new(key,s.Id,s.Name,$"{label} · [{b.X}, {b.Y}, {b.Z}] / {inv.InventoryIndex+1}",
                        (decimal)current,(decimal)max,loads.ToArray()));
                }catch(Exception ex){skipped++;warn("Inventory",ex);}
                if(Stopwatch.GetElapsedTime(start).TotalMilliseconds>=0.85)return;
            }
            ship++;bin=0;
        }
        var copy=rows.ToArray();
        int count=fleet.Length,waiting=pending,missed=skipped;
        fleet=null;next=now+(waiting>0?1200:5000);
        var time=started;
        // Only immutable DTOs are passed to the worker.
        result=Task.Run(()=>{
            var (flows,observed)=ledger.Sample(now,copy,missed==0);
            return new Stocks(session,time,count,waiting,missed,copy,flows,observed);
        });
    }
}
