using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Diagnostics;
using Keen.VRage.Library.Collections;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Threading;
using Keen.VRage.Voxels.Components;
using Keen.VRage.Voxels.Definitions;
using Keen.Game2.Simulation.WorldObjects.Tools.Voxels;

namespace Orbita;

// The game pins resources, performs the query in a scene parallel section and
// returns world-space bounds. Never call GetMaterialClusters on unpinned data.
internal sealed class DepositProbe {
    readonly VoxelStorageComponentBase voxel;
    readonly ImmutableArray<VoxelMaterialDefinition> filter;
    readonly Dictionary<byte,string> names;
    readonly List<BoundingBoxD> sectors=new();
    readonly HashSet<Deposit> hits=new();
    readonly Dictionary<Deposit,Vector3I> centers=new();
    internal Vector3I Center(Deposit site)=>centers[site];
    readonly List<BoundingBoxI> areas=new();
    readonly HashSet<string> detected=new();
    int completed;
    internal int BatchCount {get;private set;}
    internal string[] Preview {get;private set;}
    internal Deposit[] Sites {get;private set;}
    internal bool Pending=>completed<sectors.Count;
    internal bool Supported {get;}
    internal int Progress=>sectors.Count==0?0:20*completed/sectors.Count;
    internal IEnumerable<BoundingBoxI> Areas=>areas;
    internal DepositProbe(VoxelStorageComponentBase voxel,Dictionary<byte,string> names){
        this.voxel=voxel;this.names=names;
        filter=DefinitionManager.Instance.GetDefinitionsOfType<OreDetectorComponentDefinition>()
            .Where(d=>!d.DetectableOreMaterials.IsDefaultOrEmpty)
            .SelectMany(d=>d.DetectableOreMaterials).Where(d=>d!=null&&names.ContainsKey(d.Index))
            .DistinctBy(d=>d.Index).ToImmutableArray();
        if(filter.IsEmpty||voxel.VoxelSize!=1f)return;
        // The game converts query bounds to voxels but returns unit-scale cluster bounds.
        // Use the sample-only path for custom voxel scales or very large modded objects.
        var size=voxel.Storage.Size;
        var box=BoundingBoxD.CreateInvalid();
        for(int i=0;i<8;i++)box.Include(voxel.StorageToWorldPosition(new Vector3I(
            (i&1)==0?0:size.X,(i&2)==0?0:size.Y,(i&4)==0?0:size.Z)));
        var extent=box.Max-box.Min;
        int Parts(double length)=>(int)Math.Ceiling(length/256);
        int nx=Parts(extent.X),ny=Parts(extent.Y),nz=Parts(extent.Z);
        if(nx is <1 or >4 || ny is <1 or >4 || nz is <1 or >4)return;
        Vector3D Point(int x,int y,int z)=>box.Min+new Vector3D(extent.X*x/nx,extent.Y*y/ny,extent.Z*z/nz);
        BuildSectors(sectors,box.Center,nx,ny,nz,Point);
        Supported=sectors.Count>0;
    }
    internal static void BuildSectors(List<BoundingBoxD> sectors,Vector3D center,int nx,int ny,int nz,Func<int,int,int,Vector3D> Point){
        for(int z=0;z<nz;z++)for(int y=0;y<ny;y++)for(int x=0;x<nx;x++)
            sectors.Add(new BoundingBoxD(Point(x,y,z),Point(x+1,y+1,z+1)));
        sectors.Sort((a,b)=>Vector3D.DistanceSquared(a.Center,center).CompareTo(Vector3D.DistanceSquared(b.Center,center)));
    }
    // Dispose the pooled buffer even if the session is unloaded between ticks.
    VoxelMaterialDeposit[] batch;
    internal async Task Query(){
        await Task.SetLifetime(voxel,default);
        using var output=new PooledList<VoxelMaterialDeposit>();
        var start=Stopwatch.GetTimestamp();
        BatchCount=0;
        // Serial awaits only. Publish the first hit immediately and never
        // submit another query in this batch after a slow sector.
        var found=new List<VoxelMaterialDeposit>();
        do{
            output.Clear();
            await voxel.GetMaterialDeposits(sectors[completed+BatchCount],filter,output);
            found.AddRange(output);
            BatchCount++;
            if(found.Count>0&&Preview is not {Length:>0})break;
        }while(completed+BatchCount<sectors.Count&&ContinueBatch(BatchCount,Stopwatch.GetElapsedTime(start).TotalMilliseconds));
        batch=found.ToArray();
    }
    internal static bool ContinueBatch(int queries,double elapsedMs)=>queries<3&&elapsedMs<3;
    internal void Accept(){
        completed+=BatchCount;
        if(batch.Length==0&&Preview!=null){batch=null;return;}
        foreach(var hit in batch){
            if(hit.Material==null||!names.TryGetValue(hit.Material.Index,out var name))continue;
            var box=hit.Bounds;
            var p=box.Center;var d=box.Max-box.Min;
            if(!box.Valid||!double.IsFinite(p.X+p.Y+p.Z+d.X+d.Y+d.Z))continue;
            detected.Add(name);
            var site=new Deposit(name,p.X,p.Y,p.Z,d.X,d.Y,d.Z);
            if(hits.Count>=512||hits.Contains(site))continue;
            centers.Add(site,voxel.WorldToStoragePosition(p));
            hits.Add(site);
            // A rotated world AABB must be transformed using all eight corners.
            var local=BoundingBoxI.CreateInvalid();
            for(int i=0;i<8;i++)local.Include(voxel.WorldToStoragePosition(new Vector3D(
                (i&1)==0?box.Min.X:box.Max.X,(i&2)==0?box.Min.Y:box.Max.Y,(i&4)==0?box.Min.Z:box.Max.Z)));
            areas.Add(local);
        }
        batch=null;
        Preview=detected.Order().ToArray();
        Sites=hits.OrderBy(h=>h.Name).ThenBy(h=>h.X).ThenBy(h=>h.Y).ThenBy(h=>h.Z).ToArray();
    }
    internal void Stop(){
        sectors.Clear();batch=null;
        // Keep positive findings from finished sectors, never infer a negative.
    }
}
