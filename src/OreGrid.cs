using System;
using System.Linq;
using System.Collections.Generic;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Voxels.Components;

namespace Orbita;

internal sealed record CellChange(string Name,long Time,decimal Delta);
internal sealed record RockPoint(double X,double Y,double Z);
internal sealed record OreCell(int I,int J,int K,string Name,decimal Initial,decimal? Left,
    double X,double Y,double Z,CellChange[] History,bool Dirty);
internal sealed record SurveyFrame(int Nx,int Ny,int Nz,RockPoint Origin,RockPoint U,RockPoint V,RockPoint W){
    // Axes are not in general parallel to the world axes. The origin is the
    // centre of cell (0,0,0), not the minimum of the world's bounding box.
    internal static SurveyFrame Capture(VoxelStorageComponentBase voxel,Vector3I size,int side){
        var mid=new Vector3I(side/2);
        var p=voxel.StorageToWorldPosition(mid);
        RockPoint Axis(int x,int y,int z){
            var v=voxel.StorageToWorldPosition(mid+new Vector3I(x,y,z))-p;
            return new(v.X,v.Y,v.Z);
        }
        return new(size.X/side,size.Y/side,size.Z/side,new(p.X,p.Y,p.Z),Axis(side,0,0),Axis(0,side,0),Axis(0,0,side));
    }
    // Legacy SE2 cube archives store the measured percentage and world centres.
    // Only reconstruct a frame when three measured neighbours support it.
    internal static SurveyFrame Restore(Region[] cells,double? percent){
        if(percent is not >0||cells.Length<4||cells[0].Width<=0)return null;
        int n=(int)Math.Round(Math.Cbrt(100d*cells.Length/percent.Value)),s=cells[0].Width;
        if(n<2||n>32||Math.Abs(100d*cells.Length/(n*n*n)-percent.Value)>1e-6)return null;
        var map=new Dictionary<(int,int,int),Region>();
        foreach(var r in cells)map[(r.I,r.J,r.K)]=r;
        RockPoint Axis(int x,int y,int z){
            foreach(var a in cells)if(map.TryGetValue((a.I+x,a.J+y,a.K+z),out var b))
                return new(b.X-a.X,b.Y-a.Y,b.Z-a.Z);
            return null;
        }
        var u=Axis(s,0,0);var v=Axis(0,s,0);var w=Axis(0,0,s);
        if(u==null||v==null||w==null)return null;
        var a=cells[0];
        double O(double p,double du,double dv,double dw)=>p-(a.I*du+a.J*dv+a.K*dw)/s;
        return new(n,n,n,new(O(a.X,u.X,v.X,w.X),O(a.Y,u.Y,v.Y,w.Y),O(a.Z,u.Z,v.Z,w.Z)),u,v,w);
    }
}
internal sealed record OreGrid(SurveyFrame Frame,byte[] Covered,OreCell[] Cells,RockPoint[] Surface){
    // Evaluated once on the HTTP worker for a selected rock. No game objects,
    // no material data from unobserved cells, no per-empty-cell JSON objects.
    internal static OreGrid Build(Observation obs){
        var rows=obs.Regions;
        var f=obs.Frame??SurveyFrame.Restore(rows,obs.Explored);
        if(f!=null&&(f.Nx is <1 or >64||f.Ny is <1 or >64||f.Nz is <1 or >64))f=null;
        byte[] bits=f==null?null:new byte[(f.Nx*f.Ny*f.Nz+7)/8];
        var cells=new List<OreCell>();
        var surface=new List<RockPoint>();
        foreach(var r in rows){
            if(r.Width<=0)continue;
            int i=r.I/r.Width,j=r.J/r.Width,k=r.K/r.Width;
            if(f!=null&&i>=0&&j>=0&&k>=0&&i<f.Nx&&j<f.Ny&&k<f.Nz){
                int index=i+f.Nx*(j+f.Ny*k);
                bits[index>>3]|=(byte)(1<<(index&7));
            }
            if(!r.Dirty&&r.Surface!=null)surface.Add(r.Surface);
            foreach(var o in r.InitialOres??r.Ores){
                var history=r.Changes?.Where(d=>d.Name==o.Name).ToArray();
                decimal? left=r.Unchecked?.Any(p=>p.Name==o.Name)==true?null:r.Ores.FirstOrDefault(p=>p.Name==o.Name)?.Value??0;
                cells.Add(new(i,j,k,o.Name,o.Value,left,r.X,r.Y,r.Z,history,r.Dirty));
            }
        }
        return new(f,bits,cells.ToArray(),surface.ToArray());
    }
    // Track changes to previously measured materials only. A new detector
    // filter is not mining, even when the old sample was marked dirty.
    internal static CellChange[] Track(Region old,Row[] ores,Func<string,bool> measured,long time,out Row[] pending){
        pending=null;
        if(old==null)return null;
        var history=old.Changes;
        List<Row> unknown=null;
        List<CellChange> added=null;
        foreach(var first in old.InitialOres??old.Ores){
            var prior=old.Unchecked?.FirstOrDefault(p=>p.Name==first.Name)??old.Ores.FirstOrDefault(o=>o.Name==first.Name);
            if(!measured(first.Name)){
                if(old.Dirty||old.Unchecked?.Any(p=>p.Name==first.Name)==true)
                    (unknown??=new()).Add(new(first.Name,prior?.Value??0));
                continue;
            }
            var delta=(ores.FirstOrDefault(p=>p.Name==first.Name)?.Value??0)-(prior?.Value??0);
            if(delta!=0)(added??=new()).Add(new(first.Name,time,delta));
        }
        pending=unknown?.ToArray();
        return added==null?history:(history??[]).Concat(added).TakeLast(32).ToArray();
    }
}
