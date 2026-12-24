using System;
using Keen.VRage.Library.Mathematics;

namespace Orbita;

// Occupancy and weights share the tile lifetime, including mining invalidation.
// One bit per cell. Empty tiles need no occupancy allocation.
internal sealed class TileSample(int lod){
    internal readonly long[] Weights=new long[256];
    internal readonly int Lod=lod;
    // Bounded 4x4x4-cell bins retain ore positions on a cached rescan.
    internal System.Collections.Generic.Dictionary<int,int> OreBins;
    internal void Ore(int x,int y,int z,byte material,int weight){
        int key=(material<<9)|((z>>2)<<6)|((y>>2)<<3)|(x>>2);
        OreBins??=new();
        OreBins.TryGetValue(key,out int old);
        OreBins[key]=old+weight;
    }
    uint[] rows;
    internal void Solid(int x,int y,int z){
        rows??=new uint[32*32];
        rows[z*32+y]|=1u<<x;
    }
    internal bool Occupied(int x,int y,int z)=>rows!=null&&(rows[z*32+y]&(1u<<x))!=0;
}

// The plan has at most 128 coarse cells per axis. A refined tile halves
// the pitch. Use a small directory instead of expanding the coarse samples.
internal sealed class SurfaceGrid(Vector3I size,SamplePlan plan){
    readonly int lod=plan.Lod-(plan.Refined?1:0);
    readonly TileSample[] tiles=new TileSample[8*8*8];
    internal int Pitch=>1<<lod;
    internal void Add(Tile tile,TileSample sample){
        int scale=1<<(tile.Lod-lod);
        var at=tile.Min*scale/32;
        for(int z=0;z<scale;z++)for(int y=0;y<scale;y++)for(int x=0;x<scale;x++)
            tiles[(at.Z+z)*64+(at.Y+y)*8+at.X+x]=sample;
    }
    bool? Solid(int x,int y,int z){
        var tile=tiles[(z>>5)*64+(y>>5)*8+(x>>5)];
        if(tile==null)return null;
        int shift=tile.Lod-lod;
        return tile.Occupied((x>>shift)&31,(y>>shift)&31,(z>>shift)&31);
    }
    internal double? Depth(Vector3I center){
        int x=center.X>>lod,y=center.Y>>lod,z=center.Z>>lod;
        int nx=size.X>>lod,ny=size.Y>>lod,nz=size.Z>>lod;
        bool Inside(int a,int b,int c)=>(uint)a<nx&&(uint)b<ny&&(uint)c<nz;
        if(!Inside(x,y,z)||Solid(x,y,z)!=true)return null;
        double best=double.PositiveInfinity;
        for(int dz=-1;dz<=1;dz++)for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
            int norm=dx*dx+dy*dy+dz*dz;
            if(norm==0)continue;
            int exit=0;
            for(int i=1;Inside(x+i*dx,y+i*dy,z+i*dz);i++){
                bool? rock=Solid(x+i*dx,y+i*dy,z+i*dz);
                // Never interpret a missing tile or an enclosed cave as open space.
                if(rock==null||rock.Value&&exit!=0){exit=0;break;}
                if(!rock.Value&&exit==0)exit=i;
            }
            if(exit!=0)best=Math.Min(best,(exit-.5)*Math.Sqrt(norm)*Pitch);
        }
        return double.IsFinite(best)?Math.Round(best,1):null;
    }
}
