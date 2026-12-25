using System.Collections.Concurrent;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Damage;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;

namespace Orbita;

// These are the two game signals used by CloseGridIfNeeded and ExplodeGrid.
// Losing radar coverage or unloading a scene is not a destruction signal.
internal sealed class GridLifetime(Session session,CubeGridComponent grid,string track,ConcurrentQueue<string> retired){
    internal string Track=>track;
    internal volatile bool Destroyed;
    bool watchingBlocks,watchingExplosion;
    internal void Attach(Entity entity){
        CubeGridComponent.BlocksChangedSignal.Subscribe(entity,BlocksChanged);
        watchingBlocks=true;
        if(entity.TryGet<GridDamageReceiverComponent>()!=null){
            GridDamageReceiverComponent.ManualExplosionTriggeredSignal.Subscribe(entity,DestroyedGrid);
            watchingExplosion=true;
        }
    }
    internal void Detach(Entity entity){
        if(!Se2Source.Alive(entity))return;
        if(watchingBlocks)CubeGridComponent.BlocksChangedSignal.Unsubscribe(entity,BlocksChanged);
        if(watchingExplosion)GridDamageReceiverComponent.ManualExplosionTriggeredSignal.Unsubscribe(entity,DestroyedGrid);
    }
    void BlocksChanged(Entity entity,CubeGridComponent.BlocksChangedArgs change){
        if(change.AllBlocksRemoved&&!change.IsParallelInit&&!grid.GridClosing)DestroyedGrid(entity);
    }
    void DestroyedGrid(Entity entity){
        if(Destroyed||session.IsUnloading||grid.RemovedByManagedArea)return;
        Destroyed=true;
        retired.Enqueue(track);
    }
}
