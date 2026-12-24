using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.DCS.Definitions;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;

namespace Orbita;

internal sealed class BlueprintDesk {
    sealed class Request(BlueprintFile file){
        internal readonly BlueprintFile File=file;
        internal readonly Task<Dictionary<Guid,int>> Read=Task.Run(()=>BlueprintFiles.Read(file));
        internal volatile Bill Bill;
        internal Queue<Guid> Remaining;
        internal volatile bool Failed;
    }
    readonly Dictionary<Guid,Requirement[]> recipes=new();
    readonly object gate=new();
    readonly Dictionary<string,BlueprintFile> files=new();
    volatile Request current;
    internal object List(){
        var local=BlueprintFiles.ListLocal();
        lock(gate){
            files.Clear();
            foreach(var f in local)files[Uri.EscapeDataString(f.Name)]=f;
            return files.Select(p=>new{key=p.Key,p.Value.Name,p.Value.Count}).ToArray();
        }
    }
    internal object Query(string key,bool reload){
        lock(gate){
            if(!files.TryGetValue(key,out var file))return new{error="Обновите список чертежей."};
            var job=current;
            if(job==null||job.File!=file||reload){
                if(job!=null&&!job.Read.IsCompleted)return new{pending=true};
                current=job=new(file);
            }
            if(job.Failed||job.Read.IsFaulted)return new{error="Не удалось сверить блоки с F10. Проверьте формат и сохранение чертежа."};
            if(job.Bill!=null)return new{bill=job.Bill};
            return new{pending=true};
        }
    }
    internal void Step(Action<string,Exception> warn){
        var job=current;
        if(job==null||job.Bill!=null||job.Failed||!job.Read.IsCompleted)return;
        if(job.Read.IsFaulted){job.Failed=true;warn("Blueprint",job.Read.Exception);return;}
        var start=Stopwatch.GetTimestamp();
        var counts=job.Read.Result;
        job.Remaining??=new(counts.Keys);
        while(job.Remaining.TryDequeue(out var key)){
            if(!recipes.ContainsKey(key)){
                try{
                    if(Singleton<DefinitionManager>.Instance.TryGetDefinition<EntityCompositeDefinition>(key,out var entity)
                        &&entity.Definitions.OfType<CubeBlockDefinition>().FirstOrDefault() is {} d&&!d.Items.IsDefaultOrEmpty)
                        recipes[key]=d.Items.Select(x=>new Requirement(WarehouseReader.Describe(x.Item),(decimal)x.Amount)).ToArray();
                }catch(Exception ex){warn("Block recipe",ex);}
            }
            if(Stopwatch.GetElapsedTime(start).TotalMilliseconds>=0.65)return;
        }
        job.Bill=BlueprintFiles.Total(counts,recipes);
    }
}
