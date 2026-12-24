using System;
using System.Collections.Generic;
using System.Linq;
using Keen.VRage.Library.Mathematics;

namespace Orbita;

internal readonly record struct Tile(Vector3I Min,Vector3I Max,int Lod){
    internal bool Touches(BoundingBoxI b,int margin){
        int scale=1<<Lod;
        bool Axis(int lo,int hi,int a,int z)=>lo*scale<=z+margin && (hi+1)*scale>a-margin;
        return Axis(Min.X,Max.X,b.Min.X,b.Max.X)&&Axis(Min.Y,Max.Y,b.Min.Y,b.Max.Y)&&Axis(Min.Z,Max.Z,b.Min.Z,b.Max.Z);
    }
}
internal sealed class SamplePlan {
    internal readonly int Lod;
    internal readonly Tile[] Tiles;
    internal readonly bool Refined;
    internal SamplePlan(Vector3I size,IEnumerable<BoundingBoxI> areas){
        if(size.X<=0||size.Y<=0||size.Z<=0)throw new ArgumentException("Empty storage");
        var original=size;
        while(Math.Max(size.X,Math.Max(size.Y,size.Z))>128){
            size=new Vector3I((size.X+1)/2,(size.Y+1)/2,(size.Z+1)/2);Lod++;
        }
        var coverage=areas.ToArray();
        var priority=new List<Tile>();
        var check=new List<Tile>();
        // For a small target replace the coarse tile by its children. Never add
        // overlapping samples, even when two materials share the same box.
        int budget=4;
        for(int z=0;z<size.Z;z+=32)for(int y=0;y<size.Y;y+=32)for(int x=0;x<size.X;x+=32){
            var min=new Vector3I(x,y,z);
            var max=new Vector3I(Math.Min(x+32,size.X)-1,Math.Min(y+32,size.Y)-1,Math.Min(z+32,size.Z)-1);
            var tile=new Tile(min,max,Lod);
            if(!coverage.Any(b=>tile.Touches(b,2))){check.Add(tile);continue;}
            if(Lod==0||budget==0||max-min!=new Vector3I(31)||
                ((max.X+1)<<Lod)>original.X||((max.Y+1)<<Lod)>original.Y||((max.Z+1)<<Lod)>original.Z){
                priority.Add(tile);continue;
            }
            --budget;Refined=true;
            for(int i=0;i<8;i++){
                var start=min*2+new Vector3I((i&1)*32,(i&2)*16,(i&4)*8);
                priority.Add(new Tile(start,start+31,Lod-1));
            }
        }
        Tiles=priority.Concat(check).ToArray();
    }
}
