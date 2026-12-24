using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using Keen.Game2.Simulation.GameSystems.Factions;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.Game2.Simulation.WorldObjects.Tools.Voxels;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Voxels.Components;
using Keen.VRage.Voxels.Definitions;
using Keen.VRage.Voxels.Storage;

namespace Orbita;

internal abstract class Inspection(int id,Entity target) {
    internal readonly Entity Target=target;
    protected readonly int Id=id;
    internal abstract Details Advance();
    protected static Row[] Rows(Dictionary<string,decimal> values)=>values
        .OrderByDescending(p=>p.Value).ThenBy(p=>p.Key).Select(p=>new Row(p.Key,p.Value)).ToArray();
    internal static string Label(Definition d,Func<string> read){
        try {string s=read();if(!string.IsNullOrWhiteSpace(s))return s;} catch(Exception){}
        return d.DebugNameShort??d.DebugName??d.Guid.ToString();
    }
}
internal sealed class Manifest(int id,CubeGridComponent grid,Session session,bool telemetry):Inspection(id,grid.Entity) {
    internal bool Telemetry=>telemetry;
    internal bool Priority {get;init;}
    int cursor,version,containers,skipped;
    ShipProbe probe;
    System.Threading.Tasks.Task<LinkedGrids> links;
    long linkDeadline;
    readonly Dictionary<string,decimal> blocks=new(),cargo=new();
    readonly HashSet<IdentityId> owners=new();
    readonly Dictionary<Definition,string> names=new();
    void Owner(Entity e){
        if(e.TryGetOwner() is {} owner && owner.IsValid())owners.Add(owner);
    }
    string Describe(IdentityId owner){
        var factions=session.TryGet<FactionsSessionComponent>();
        var players=session.TryGet<IdentitiesSessionComponent>();
        var faction=factions?.TryGetFactionOf(owner);
        string tag=faction!=null?"Фракция #"+(long)faction.Identity:
            factions?.IsFactionIdentity(owner)==true?"Фракция #"+(long)owner:"Фракция неизвестна";
        string role=players?.IsNPC(owner)==true?(players.IsHostileNPC(owner)?"Враждебный NPC":"NPC"):
            players?.IsPlayerIdentity(owner)==true?"Игрок":"Владелец";
        return $"{tag} · {role} #{(long)owner}";
    }
    internal override Details Advance(){
        var storage=grid.CubeBlockStorage;
        if((cursor==0&&links==null)||version!=storage.Version){
            links=null;
            cursor=containers=skipped=0;blocks.Clear();cargo.Clear();owners.Clear();
            version=storage.Version;Owner(Target);
            probe=telemetry?new ShipProbe():null;
        }
        var all=storage.GetAllCubeBlocks();
        long start=Stopwatch.GetTimestamp();
        int stop=Math.Min(all.Length,cursor+(Priority?2048:1024));
        while(cursor<stop){
            var block=all[cursor++];
            if(block==null)continue;
            try{probe?.Block(block);}catch(Exception){probe.Partial=true;}
            try {
                var d=block.Definition;
                if(!names.TryGetValue(d,out string name))
                    names[d]=name=Label(d,()=>d.LocalizableBlockTypeDisplayName.EvaluateText((Func<string,string>)null));
                blocks[name]=blocks.GetValueOrDefault(name)+1;
                var entity=block.Entity;
                if(entity==null)continue;
                if(!Se2Source.Alive(entity)){skipped++;continue;}
                Owner(entity);
                foreach(var c in entity.Components){
                    try{probe?.Component(c,block);}catch(Exception){probe.Partial=true;}
                    if(c is not InventoryComponent inv)continue;
                    containers++;
                    foreach(var item in inv.Items){
                        var def=item.Definition;
                        if(def==null)continue;
                        if(!names.TryGetValue(def,out var label))
                            names[def]=label=Label(def,()=>def.DisplayName.EvaluateText((Func<string,string>)null));
                        var amount=(decimal)item.Amount;
                        cargo[label]=cargo.GetValueOrDefault(label)+amount;
                        probe?.Item(inv,def,amount);
                    }
                }
            }catch(Exception){skipped++;}
            if((cursor&15)==0&&Stopwatch.GetElapsedTime(start).TotalMilliseconds>=1.3)break;
        }
        if(cursor<all.Length)return new(Id,"Чтение блоков",Progress:(int)(95L*cursor/all.Length));
        if(telemetry){
            if(links==null&&!probe.CheckRoutes(start,Priority))return new(Id,"Проверка боезапаса",Progress:96);
            if(links==null){
                linkDeadline=Environment.TickCount64+1500;
                links=GridConnections.Measure(session,grid,linkDeadline);
            }
            if(!links.IsCompleted&&Environment.TickCount64<linkDeadline)return new(Id,"Проверка стыковок",Progress:99);
        }
        string[] labels=owners.Select(o=>{try{return Describe(o);}catch(Exception){return "Владелец #"+(long)o;}}).ToArray();
        return new Details(Id,skipped>0?$"Неполные данные у {skipped} блоков":null,Rows(blocks),Rows(cargo),labels,containers){
            Systems=probe?.Finish(grid,skipped!=0,links?.IsCompletedSuccessfully==true?links.Result:null)
        };
    }
}
internal sealed class Survey {
    readonly VoxelStorageComponentBase voxel;
    readonly long[] weights=new long[256];
    readonly Dictionary<byte,string> names;
    internal readonly DepositProbe Probe;
    internal readonly Dictionary<Tile,TileSample> Cache;
    SamplePlan plan;
    SurfaceGrid surface;
    Deposit[] measured;
    readonly bool[] useful=new bool[256];
    long[] siteWeights;
    Vector3I[] centers;
    double[] halfSizes;
    Dictionary<string,int[]> byMaterial;
    int done,depthCursor;
    internal Deposit[] Sites=>measured??Probe?.Sites;
    internal bool Measuring=>surface!=null&&done==plan.Tiles.Length&&depthCursor<measured.Length;
    internal int Progress=>plan==null?Probe?.Progress??0:Measuring?95+5*depthCursor/measured.Length:
        20+(surface==null||done==plan.Tiles.Length?80:75)*done/plan.Tiles.Length;
    internal Exception Failure;
    internal double Duration;
    internal double TotalWork,Peak;
    internal int Reads,Reused;
    internal Survey(VoxelStorageComponentBase voxel,Dictionary<Tile,TileSample> cache,Action<string,Exception> warn){
        this.voxel=voxel;Cache=cache??new();
        names=Names();
        foreach(var id in names.Keys)useful[id]=true;
        try{Probe=new DepositProbe(voxel,names);}
        catch(Exception ex){warn("Deposit setup",ex);}
    }
    internal void Slice(){
        var start=Stopwatch.GetTimestamp();
        try{
            if(voxel.Storage==null || voxel.Storage.Closed || voxel.Storage.MarkedForClose)throw new InvalidOperationException("Storage closed");
            if(plan==null){
                plan=new SamplePlan(voxel.Storage.Size,Probe?.Areas??Array.Empty<BoundingBoxI>());
                if(Probe?.Sites is {Length:>0} sites){
                    surface=new SurfaceGrid(voxel.Storage.Size,plan);
                    measured=(Deposit[])sites.Clone();
                    siteWeights=new long[sites.Length];
                    centers=sites.Select(Probe.Center).ToArray();
                    double size=voxel.VoxelSize;
                    halfSizes=sites.Select(s=>Math.Sqrt(s.Dx*s.Dx+s.Dy*s.Dy+s.Dz*s.Dz)*.5/size).ToArray();
                    byMaterial=Enumerable.Range(0,sites.Length).GroupBy(i=>sites[i].Name).ToDictionary(g=>g.Key,g=>g.ToArray());
                }
            }
            int reads=0;
            while(done<plan.Tiles.Length){
                var tile=plan.Tiles[done++];
                if(!Cache.TryGetValue(tile,out var sample)){
                    Cache[tile]=sample=ReadChunk(tile);reads++;Reads++;
                }else Reused++;
                // Accumulate in units of the smallest cell, including when a
                // coarse tile was reused from an earlier run with another plan.
                int factor=plan.Refined&&tile.Lod==plan.Lod?8:1;
                surface?.Add(tile,sample);
                if(measured!=null&&sample.OreBins!=null)Locate(tile,sample,factor);
                for(int i=0;i<weights.Length;i++)weights[i]+=sample.Weights[i]*factor;
                if(reads>=4||Stopwatch.GetElapsedTime(start).TotalMilliseconds>=1.5)return;
            }
            while(Measuring){
                var site=Probe.Sites[depthCursor];
                var depth=surface.Depth(Probe.Center(site));
                double pitch=voxel.VoxelSize*(1<<(plan.Refined?plan.Lod-1:plan.Lod));
                measured[depthCursor]=site with {Depth=depth,DepthStep=depth.HasValue?1<<plan.Lod:null,
                    Volume=siteWeights[depthCursor]/255d*pitch*pitch*pitch};
                depthCursor++;
                if(Stopwatch.GetElapsedTime(start).TotalMilliseconds>=1.5)return;
            }
        }catch(Exception ex){Failure=ex;}
        finally{
            Duration=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            TotalWork+=Duration;Peak=Math.Max(Peak,Duration);
        }
    }
    void Locate(Tile tile,TileSample sample,int factor){
        double step=1<<tile.Lod;
        foreach(var (key,weight) in sample.OreBins){
            if(!names.TryGetValue((byte)(key>>9),out var ore)||!byMaterial.TryGetValue(ore,out var choices))continue;
            double x=(tile.Min.X+(key&7)*4+2)*step,y=(tile.Min.Y+((key>>3)&7)*4+2)*step,z=(tile.Min.Z+((key>>6)&7)*4+2)*step;
            double best=double.PositiveInfinity;int index=-1;
            foreach(int i in choices){
                var c=centers[i];
                double dx=x-c.X,dy=y-c.Y,dz=z-c.Z,d=dx*dx+dy*dy+dz*dz;
                if(d>=best)continue;
                double half=halfSizes[i]+4*step;
                if(d<=half*half){best=d;index=i;}
            }
            if(index>=0)siteWeights[index]+=(long)weight*factor;
        }
    }
    TileSample ReadChunk(Tile tile){
        var sample=new TileSample(tile.Lod);
        var extent=tile.Max-tile.Min+1;
        const StorageDataTypeFlags flags=StorageDataTypeFlags.ContentAndMaterial;
        var data=new StorageData(extent,flags,true,"Orbita");
        try{
            voxel.ReadRange(ref data,flags,tile.Lod,tile.Min,tile.Max,true);
            for(int k=0;k<extent.Z;k++)
            for(int j=0;j<extent.Y;j++)
            for(int i=0;i<extent.X;i++){
                int n=data.Content(i,j,k);
                if(n!=0){
                    var material=data.Material(i,j,k);
                    sample.Weights[material]+=n;
                    if(useful[material])sample.Ore(i,j,k,material,n);
                }
                if(n>=128)sample.Solid(i,j,k);
            }
        }finally{data.Dispose();}
        return sample;
    }
    internal static Dictionary<byte,string> Names(){
        // Resolve by detector material IDs, irrespective of language or the amount of rock.
        var names=new Dictionary<byte,string>();
        var definitions=DefinitionManager.Instance;
        foreach(var detector in definitions.GetDefinitionsOfType<OreDetectorComponentDefinition>()){
            if(detector.DetectableOreMaterials.IsDefaultOrEmpty)continue;
            foreach(var d in detector.DetectableOreMaterials)
                if(d!=null)names[d.Index]=Inspection.Label(d,()=>d.Name.EvaluateText((Func<string,string>)null));
        }
        if(names.Count==0){
            // Some definition sets inherit their detector list only at runtime.
            foreach(var mapping in definitions.GetDefinitionsOfType<VoxelMaterialGameDefinition>()){
                if(mapping.YieldType==null || mapping.YieldAmountPerM<=0 || mapping.VoxelMaterialDefinition.IsDefaultOrEmpty)continue;
                foreach(var d in mapping.VoxelMaterialDefinition)
                    if(d!=null)names[d.Index]=Inspection.Label(mapping.YieldType,()=>mapping.YieldType.DisplayName.EvaluateText((Func<string,string>)null));
            }
        }
        if(names.Count==0)throw new InvalidOperationException("No ore definitions");
        return names;
    }
    internal Assay Finish(){
        double step=voxel.VoxelSize*(1<<plan.Lod);
        double unit=plan.Refined?step/2:step;
        long time=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var ores=OreShares.Calculate(weights,names);
        bool missing=weights.Sum()==0;
        return new(missing?null:ores,step,time,missing?"Нет доступных данных о составе":
            ores.Length==0?"В выборке полезных руд не найдено":null){
                Volume=missing?null:OreShares.SampleVolume(weights,names,unit),
                Detected=Probe?.Preview,FineStep=plan.Refined?unit:null,DetectorUnavailable=Probe?.Supported==false
            };
    }
}
