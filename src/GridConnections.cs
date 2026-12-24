using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Keen.Game2.Simulation.GameSystems.Physicss;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Memory;
using Keen.VRage.Physics.Data;

namespace Orbita;

internal sealed record LinkedGrids(int? Count,double? Mass,PhysicalGroup Physical);

internal static class GridConnections{
    // The same constraint search is used by the stop command. No loose cargo,
    // seated characters, incidental contact or geometric intersections.
    internal static void Collect(IFindConnectedEntities find,Entity root,BufferReference<Entity> output){
        find.FindConnectedEntities(root,output,new IFindConnectedEntities.SearchArguments{
            IncludeRoot=true,IncludeSeatable=false,IncludeConstrained=true,IncludeIntersecting=false
        });
    }

    static HashSet<Entity> Terminal(CubeGridComponent grid){
        var grids=new HashSet<Entity>(ReferenceEqualityComparer.Instance){grid.Entity};
        foreach(var e in grid.GetAllGridsInShip()){
            if(!Se2Source.Alive(e))return null;
            grids.Add(e);
            if(grids.Count>128)return null;
        }
        return grids;
    }
    internal static LinkedGrids TerminalOnly(CubeGridComponent grid){
        try{
            var group=Terminal(grid);
            return group==null?null:new(group.Count,Sum(group),null);
        }catch(Exception){return null;}
    }
    internal static async Task<LinkedGrids> Measure(Session session,CubeGridComponent grid,long until){
        try{
            var root=grid.Entity;
            var id=root.DEntity;
            await session.Scene.MoveToDCS();
            if(Environment.TickCount64>=until||session.IsUnloading||!session.Scene.IsCurrentThreadDCS()
                ||!Se2Source.Alive(root)||root.Scene!=session.Scene||!root.DEntity.Equals(id)
                ||!ReferenceEquals(root.TryGet<CubeGridComponent>(),grid)||grid.GridClosing)return null;
            HashSet<Entity> terminal=null;
            try{terminal=Terminal(grid);}catch(Exception){}
            PhysicalGroup group=null;
            try{group=Physical(session,root,terminal);}catch(Exception){}
            return new(terminal?.Count,terminal==null?null:Sum(terminal),group);
        }catch(Exception){return null;}
    }
    static double? Sum(HashSet<Entity> grids){
        double total=0;
        foreach(var grid in grids){
            try{
                if(ShipProbe.Mass(grid) is not double value)return null;
                total+=value;
            }catch(Exception){return null;}
        }
        return total;
    }
    static PhysicalGroup Physical(Session session,Entity root,HashSet<Entity> terminal){
        var find=session.SessionComponents.Components.OfType<IFindConnectedEntities>().FirstOrDefault();
        if(find==null)return null;
        using Buffer<Entity,Inline8<Entity>> buffer=Keen.VRage.Library.Memory.Buffer.Inline8<Entity>("Orbita links");
        Collect(find,root,buffer);
        bool anchored=false;
        HashSet<Entity> grids=new(ReferenceEqualityComparer.Instance);
        foreach(var e in buffer){
            if(!Se2Source.Alive(e)||e.Scene!=session.Scene||!session.IsEntityInScene(e))return null;
            if(e.TryGet<CubeGridComponent>() is not {} g||!grids.Add(e))continue;
            if(g.GridClosing||grids.Count>128)return null;
            var physics=e.Components.OfType<GridPhysicsComponent>().FirstOrDefault();
            if(physics==null)return null;
            if(physics.GridMotionType==BodyArgs.Motion.Static||e.Data.Has<ConnectedToStaticEntity>())anchored=true;
            else if(physics.GridMotionType!=BodyArgs.Motion.Dynamic||!e.Data.TryGet<RigidBodyData>(out _))return null;
        }
        if(!grids.Contains(root))return null;
        anchored=anchored||find.IsConnectedToStaticEntity(root);
        var extra=terminal==null?null:grids.Where(e=>!terminal.Contains(e)).Select(e=>{
            try{return e.TryGetLocalizedDisplayName(null)??"Конструкция";}catch(Exception){return "Конструкция";}
        }).ToArray();
        return new(grids.Count,Sum(grids),anchored,extra,terminal?.Count(e=>!grids.Contains(e)));
    }
}
