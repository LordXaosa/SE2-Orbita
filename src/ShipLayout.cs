using System;
using System.Collections.Generic;
using System.Diagnostics;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Armors;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Game.Armor.Data;
using Keen.VRage.Game.Armor.Systems;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Library.Mathematics;

namespace Orbita;

// One leased read at a time. Only value snapshots leave the update thread.
internal sealed record LayoutNode(int Id,int Block,bool Enabled,int[] Edges);
internal sealed record LayoutShape(string Name,int[] Size,int[] Parts){
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float[][] Solids {get;init;}
}

// The cell mask is conservative. A 50 cm slope can occupy all eight cells.
// Preserve individual convex parts so concave and modded armor stays concave.
internal static class ArmorGeometry {
    internal static float[][] FromModel(ArmorBlockModel model,IntegerOrientation rotation,Vector3I size){
        if(model?.ShapeCatalog==null||!model.ShapeCatalog.TryGetValue(model.Shape,out var shape)||
           shape.CustomConvexShapes is not {} parts||parts.VertexCounts.IsDefaultOrEmpty||
           parts.Vertices.IsDefaultOrEmpty||parts.Vertices.Length>512||parts.VertexCounts.Length>64)return null;
        var basis=rotation.GetMatrix();
        var box=shape.BoundingBox;
        var localCenter=(Vector3)(box.Max+box.Min)*.5f;
        var center=(Vector3)size*.5f;
        var solids=new float[parts.VertexCounts.Length][];
        int offset=0;
        for(int j=0;j<solids.Length;j++){
            int count=parts.VertexCounts[j];
            if(count<4||count>128||offset+count>parts.Vertices.Length)return null;
            var vertices=solids[j]=new float[count*3];
            for(int i=0;i<count;i++){
                var local=parts.Vertices[offset++]/(float)CubeGridComponent.CELL_SIZE-localCenter;
                var p=Vector3.TransformNormal(local,basis)+center;
                if(!float.IsFinite(p.X+p.Y+p.Z)||p.X<-.01f||p.Y<-.01f||p.Z<-.01f||
                   p.X>size.X+.01f||p.Y>size.Y+.01f||p.Z>size.Z+.01f)return null;
                // Exact binary fractions keep nominally coplanar corners coplanar.
                static float Snap(float x,int max)=>MathF.Round(Math.Clamp(x,0,max)*1024)/1024;
                vertices[i*3]=Snap(p.X,size.X);
                vertices[i*3+1]=Snap(p.Y,size.Y);
                vertices[i*3+2]=Snap(p.Z,size.Z);
            }
        }
        return offset==parts.Vertices.Length?solids:null;
    }
}
internal sealed record LayoutStock(int Block,string Name,decimal Amount,string Key);
internal sealed class ShipLayout {
    public List<LayoutShape> Shapes {get;}=new();
    // Packed cells: min XYZ, oriented shape index, health and build progress (per mille).
    public List<int> Cells {get;}=new();
    // Paint is per instance, even when geometry is shared. Index zero means
    // no paint override, which must remain distinct from painted black.
    public List<string> Palette {get;}=new(){null};
    public List<int> Paint {get;}=new();
    readonly Dictionary<int,int> paintIds=new();
    internal void AddPaint(ColorHSV? paint){
        if(paint is not {} hsv){Paint.Add(0);return;}
        var c=hsv.ToSRGB();
        int rgb=(c.R<<16)|(c.G<<8)|c.B;
        if(!paintIds.TryGetValue(rgb,out int id)){
            paintIds[rgb]=id=Palette.Count;
            Palette.Add($"#{rgb:X6}");
        }
        Paint.Add(id);
    }
    public List<LayoutStock> Stock {get;}=new();
    public List<LayoutNode> Nodes {get;}=new();
    public bool Network {get;set;}
    public int Missing {get;set;}
    public int Simplified {get;set;}
    public long Time {get;set;}
}
internal sealed record LayoutReply(int Progress,ShipLayout Model=null,string Error=null);
internal sealed class LayoutRequest(string session,int id,string ticket) {
    internal readonly string Session=session,Ticket=ticket;
    internal readonly int Id=id;
    internal long Until;
    internal volatile LayoutReply Reply=new(0);
}
internal sealed class LayoutDesk {
    volatile LayoutRequest requested;
    LayoutRequest current;
    LayoutReader reader;
    internal LayoutReply Request(string session,int id,string ticket,long now){
        lock(this){
            var q=requested;
            if(q==null||q.Session!=session||q.Id!=id||q.Ticket!=ticket){
                if(q!=null&&q.Session==session&&q.Until>now&&q.Reply.Progress<100)
                    return new(100,Error:"Собирается другая схема. Подождите несколько секунд.");
                q=new(session,id,ticket);
            }
            System.Threading.Interlocked.Exchange(ref q.Until,now+5000);
            requested=q;
            return q.Reply;
        }
    }
    internal void Step(string session,GridIndex index,Session world,long now,Action<string,Exception> warn){
        var q=requested;
        if(q==null||q.Session!=session||now>System.Threading.Interlocked.Read(ref q.Until)){
            reader=null;current=null;
            if(q!=null)lock(this){if(q==requested&&now>q.Until)requested=null;}
            return;
        }
        if(q.Reply.Progress>=100)return;
        try{
            var grid=index.Find(q.Id);
            if(grid==null||!Se2Source.Alive(grid.Entity)){
                q.Reply=new(100,Error:"Конструкция выгружена.");reader=null;return;
            }
            if(q!=current){
                reader=new(grid,world.ExternalServices?.TryGet<IArmorBlockProvider>());
                current=q;
            }
            q.Reply=reader.Read(grid);
            if(q.Reply.Progress==100)reader=null;
        }catch(Exception ex){
            q.Reply=new(100,Error:"Не удалось прочитать схему. Обновите снимок.");
            reader=null;warn("Ship layout",ex);
        }
    }
}
internal sealed class LayoutReader {
    readonly CubeGridComponent target;
    readonly ShipLayout snapshot=new();
    readonly int version;
    readonly Dictionary<(CubeBlockDefinition,IntegerOrientation,ArmorBlockDefinition),int> shapes=new();
    readonly IArmorBlockProvider armorProvider;
    readonly ConveyorGraph graph;
    int cursor;
    internal LayoutReader(CubeGridComponent grid,IArmorBlockProvider provider){
        armorProvider=provider;
        target=grid;version=grid.CubeBlockStorage.Version;
        graph=grid.Entity.TryGet<ConveyorSystemComponent>()?.ConveyorGraph;
        snapshot.Network=graph!=null;
    }
    internal LayoutReply Read(CubeGridComponent grid){
        var storage=grid.CubeBlockStorage;
        if(grid!=target||storage.Version!=version)return new(100,Error:"Конструкция изменилась. Обновите снимок.");
        var all=storage.GetAllCubeBlocks();
        if(all.Length>200000)return new(100,Error:"Ограничение просмотра · 200 000 блоков.");
        long start=Stopwatch.GetTimestamp();
        int stop=Math.Min(cursor+1024,all.Length);
        while(cursor<stop){
            var block=all[cursor++];
            if(block!=null)try{Add(block);}catch(Exception){snapshot.Missing++;}
            if(Stopwatch.GetElapsedTime(start).TotalMilliseconds>=0.75)break;
        }
        if(cursor<all.Length)return new(99*cursor/all.Length);
        snapshot.Time=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return snapshot.Cells.Count==0?new(100,Error:"Нет доступных блоков."):new(100,snapshot);
    }
    int Shape(CubeBlockComponent b,bool live){
        var d=b.Definition;
        var armor=live?b.Entity.TryGet<ArmorBlockComponent>()?.Definition:null;
        var key=(d,b.BlockOrientation,armor);
        if(shapes.TryGetValue(key,out int result))return result;
        var origin=b.AABB.Min;
        var size=b.AABB.Max-origin+Vector3I.One;
        int[] parts=null;
        float[][] solids=null;
        if(armor!=null&&armorProvider==null)snapshot.Simplified++;
        if(armor!=null&&armorProvider!=null){
            try{
                // SE2 preloads the registered armor models when publishing definitions.
                var model=armorProvider.GetArmorBlockModel(armor.Model);
                solids=ArmorGeometry.FromModel(model,b.BlockOrientation,size);
                if(solids==null&&model?.ShapeCatalog!=null&&model.ShapeCatalog.TryGetValue(model.Shape,out var shape)&&
                   shape.Topology==BlockTopology.Custom)snapshot.Simplified++;
            }catch(Exception){snapshot.Simplified++;}
        }
        // The game applies the block transform, including rotations of modded blocks.
        // Transport the occupied volumes once per oriented definition, never mesh assets.
        if(solids==null&&!d.OccupiedGridCellsGroups.IsDefaultOrEmpty&&d.OccupiedGridCellsGroups.Length>1){
            try{
                var boxes=new List<int>();
                foreach(var box in b.GetTransformedOccupiedCellGroups()){
                    if(boxes.Count>=6*256){boxes.Clear();snapshot.Simplified++;break;}
                    var lo=box.Min-origin;var hi=box.Max-origin+Vector3I.One;
                    if(lo.X<0||lo.Y<0||lo.Z<0||hi.X>size.X||hi.Y>size.Y||hi.Z>size.Z)continue;
                    boxes.Add(lo.X);boxes.Add(lo.Y);boxes.Add(lo.Z);
                    boxes.Add(hi.X);boxes.Add(hi.Y);boxes.Add(hi.Z);
                }
                if(boxes.Count>6)parts=boxes.ToArray();
            }catch(Exception){snapshot.Simplified++;}
        }
        var label=Inspection.Label(d,()=>d.LocalizableBlockTypeDisplayName.EvaluateText((Func<string,string>)null));
        result=snapshot.Shapes.Count;
        snapshot.Shapes.Add(new(label,new[]{size.X,size.Y,size.Z},parts){Solids=solids});
        return shapes[key]=result;
    }
    static int Ratio(float v)=>float.IsFinite(v)?Math.Clamp((int)Math.Round(v*1000),0,1000):-1;
    void Add(CubeBlockComponent b){
        int number=snapshot.Cells.Count/6;
        var p=b.AABB.Min;
        var entity=b.Entity;
        bool live=Se2Source.Alive(entity);
        int shape=Shape(b,live),health=Ratio(b.HealthIntegrity),build=Ratio(b.BuildProgress);
        var cells=snapshot.Cells;
        cells.Add(p.X);cells.Add(p.Y);cells.Add(p.Z);cells.Add(shape);cells.Add(health);cells.Add(build);
        snapshot.AddPaint(b.Color);
        if(!live)return;
        try{ReadNodes(entity,number);}catch(Exception){snapshot.Missing++;}
        foreach(var component in entity.Components){
            if(component is not InventoryComponent inventory)continue;
            foreach(var stack in inventory.Items){
                var item=stack.Definition;
                if(item==null||(decimal)stack.Amount<=0)continue;
                snapshot.Stock.Add(new(number,Inspection.Label(item,()=>item.DisplayName.EvaluateText((Func<string,string>)null)),
                    (decimal)stack.Amount,item.Guid.ToString("N")));
            }
        }
    }
    void ReadNodes(Keen.VRage.DCS.Components.Entity entity,int number){
        if(graph!=null&&graph.TryGetNodeIndices(entity.DEntity,out var ids)){
            foreach(int id in ids){
                var node=graph.GetNode(id);
                var edges=new List<int>();
                foreach(var pair in node.Edges){
                    edges.Add(pair.Key);edges.Add(pair.Value.IsEnabledMultiplicity>0?1:0);
                }
                snapshot.Nodes.Add(new(id,number,node.IsEnabled,edges.ToArray()));
            }
        }
    }
}
