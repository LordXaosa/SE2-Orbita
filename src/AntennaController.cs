using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Keen.Game2.Simulation.GameSystems.Antennas;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.RuntimeSystems.Saves;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Builders;
using Keen.VRage.DCS.Components;
using Keen.VRage.Multiplayer.SecureIds;

namespace Orbita;

// One controller per loaded world. Only the simulation thread touches
// hardware. The web server receives detached snapshots and opaque keys.
internal sealed class AntennaController(Session session,string sessionKey,MapAccess access){
    static readonly Guid Small=new("c9ca52af-c175-448d-98cb-d57646ec7633"),
        Large=new("3e289c33-6d96-4800-a497-ab5458b9e257"),
        Electricity=new("bcded093-f5c0-4997-af3a-a6fbd853ad66");
    sealed class Device(PowerableBlockComponent block,AntennaComponent radio){
        internal readonly PowerableBlockComponent Block=block;
        internal readonly AntennaComponent Radio=radio;
        internal readonly AntennaHardware Hardware=new(block,radio);
        internal string Key=Guid.NewGuid().ToString("N"),Raw;
        internal int Id;
        internal AntennaAddress Address;
        internal AntennaSettings Settings;
        internal bool Imported;
        internal readonly int Limit=block.Definition.Guid==Small?10:block.Definition.Guid==Large?50:
            radio.Definition.MaxBroadcastRange>=50000?50:radio.Definition.MaxBroadcastRange>=25000?25:10;
        internal void Refresh(AntennaStore store,Dictionary<AntennaAddress,AntennaSettings> imports){
            var cell=Block.AABB.Min;
            var address=new AntennaAddress(GridHelper.GetGridId(Block.Grid.Entity.Data),
                cell.X,cell.Y,cell.Z,Block.Definition.Guid);
            if(address!=Address)Imported=false;
            var text=Block.DisplayName.RawText??"";
            AntennaSettings setting;
            if(store==null||!address.Valid)
                setting=AntennaSettings.Legacy(text,Limit,out _)??AntennaSettings.Normal;
            else if(Imported)setting=store.Get(address)??AntennaSettings.Normal;
            else{
                setting=store.Resolve(address,Limit,text,imports,out var clean);
                // The second pass runs after disk verification, on DCS, with
                // fresh ownership, address and name from this exact block.
                if(clean!=null){
                    Block.DisplayName=clean;
                    text=Block.DisplayName.RawText??"";
                    if(text!=clean)throw new InvalidOperationException("Antenna name cleanup failed");
                }
                Imported=!imports.ContainsKey(address);
            }
            if(address!=Address||setting!=Settings||text!=Raw)Key=Guid.NewGuid().ToString("N");
            Address=address;Settings=setting;Raw=text;
        }
    }
    AntennaStore store;
    long retryStorage;
    const string StorageError="Не удалось сохранить настройки антенн. Проверьте Orbita/antennas и map.log.";
    async Task Load(Guid world){
        try{
            store=await Task.Run(()=>AntennaStore.Open(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"SpaceEngineers2","Orbita","antennas"),world));
            retryStorage=0;
        }catch(Exception ex){retryStorage=Environment.TickCount64+15000;Warn(ex);}
    }
    async Task<string> Save(Dictionary<AntennaAddress,AntennaSettings> changes){
        try{
            store=await Task.Run(()=>store.Save(changes));
            retryStorage=0;
            return null;
        }catch(Exception ex){
            retryStorage=Environment.TickCount64+15000;Warn(ex);
            return StorageError;
        }
    }
    readonly Dictionary<AntennaComponent,Device> devices=new(ReferenceEqualityComparer.Instance);
    volatile Dictionary<int,AntennaView[]> snapshot=new();
    volatile Dictionary<string,AntennaSweep> sweeps=new();
    long sampled;
    internal Dictionary<int,AntennaView[]> Sample()=>
        Environment.TickCount64-System.Threading.Interlocked.Read(ref sampled)>2200?null:snapshot;
    internal void Publish(Dictionary<string,AntennaSweep> counts)=>sweeps=counts;
    volatile bool stopped;
    Task pending=Task.CompletedTask;
    long due;
    bool warned;
    TerminalPick previous;
    Entity selected;
    Entity Resolve(SinglePlayerSecureEntityIdsSessionComponent ids,TerminalPick pick){
        if(pick==null){previous=null;return selected=null;}
        if(ReferenceEquals(previous,pick)&&Se2Source.Alive(selected))return selected;
        previous=pick;selected=null;
        var id=new EntityId(pick.EntityGuid);
        return selected=ids.TryGetEntity(id,ids.TryGetContextForEntityId(id),null);
    }

    internal void Tick(GridIndex index,IdentityId local,long now){
        if(stopped||!pending.IsCompleted||now<due||!access.Mode.Allowed)return;
        due=now+500;
        var radios=local.IsValid()?index.OwnedRadios().ToArray():Array.Empty<(int,CubeGridComponent,AntennaComponent)>();
        if(radios.Length==0&&devices.Count==0)return;
        pending=Update(radios,local);
    }
    internal void Stop(){
        stopped=true;
        if(!session.IsUnloading)_=Cleanup();
    }
    async Task Cleanup(){
        try{
            await pending;
            if(session.IsUnloading||devices.Count==0)return;
            await session.Scene.MoveToDCS();
            if(!session.IsUnloading)foreach(var d in devices.Values)Restore(d);
        }catch(Exception ex){Warn(ex);}
    }
    void Warn(Exception ex){
        if(!warned){warned=true;MapPlugin.Log("Antenna: "+ex);}
    }
    void Restore(Device d){
        try{if(Se2Source.Alive(d.Block.Entity))d.Hardware.Restore();}
        catch(Exception ex){Warn(ex);}
    }
    static bool Owned(PowerableBlockComponent block,CubeGridComponent grid,IdentityId local){
        if(!local.IsValid()||grid==null||grid.GridClosing||!ReferenceEquals(block.Grid,grid)||
            !Se2Source.Alive(grid.Entity)||!Se2Source.Alive(block.Entity))return false;
        var owner=block.Entity.TryGetOwner();
        if(owner is not {} id||!id.IsValid())owner=grid.Entity.TryGetOwner();
        return owner is {} confirmed&&confirmed.IsValid()&&(long)confirmed==(long)local;
    }
    async Task Update((int Id,CubeGridComponent Grid,AntennaComponent Radio)[] indexed,IdentityId local){
        try{
            await session.Scene.MoveToDCS();
            if(stopped||session.IsUnloading||!session.Scene.IsCurrentThreadDCS()||!access.Mode.Allowed||
               session.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().FirstOrDefault() is not {} ids)return;
            var world=session.TryGet<GameSaveInfoSessionComponent>()?.PersistentID??Guid.Empty;
            if(store!=null&&store.World!=world){
                store=null;retryStorage=0;
                foreach(var d in devices.Values)d.Imported=false;
            }
            if((store==null||retryStorage!=0)&&world!=Guid.Empty&&Environment.TickCount64>=retryStorage){
                await Load(world);
                return;
            }
            var changes=new Dictionary<AntennaAddress,AntennaSettings>();
            var pick=access.Terminal;
            Entity target=null;
            try{target=Resolve(ids,pick);}catch(Exception ex){Warn(ex);}
            var live=new HashSet<AntennaComponent>(ReferenceEqualityComparer.Instance);
            foreach(var (id,grid,radio) in indexed)try{
                var e=radio.Entity;
                if(!Se2Source.Alive(e)||e.Scene!=session.Scene||radio.Definition==null||
                    e.Components.OfType<PowerableBlockComponent>().FirstOrDefault() is not {} block||
                    block.Definition?.ConsumedResource is not {} power||power.Type?.Guid!=Electricity||
                    !Owned(block,grid,local))continue;
                if(!devices.TryGetValue(radio,out var device))devices[radio]=device=new Device(block,radio);
                device.Id=id;device.Refresh(store,changes);live.Add(radio);
            }catch(Exception ex){Warn(ex);}
            foreach(var (radio,d) in devices.ToArray())if(!live.Contains(radio)){
                Restore(d);devices.Remove(radio);
            }
            var service=session.TryGet<AntennaMarkersSessionComponent>();
            var rows=new List<(int Id,AntennaView View)>();
            var latest=sweeps;
            TerminalReading reading=null;
            foreach(var d in devices.Values)try{
                var setting=d.Settings;
                var name=d.Raw;
                string error=retryStorage!=0?StorageError:
                    store==null||!d.Address.Valid?"Ожидание идентификатора мира или корабля.":null;
                if(!setting.Valid(d.Limit)){
                    setting=AntennaSettings.Normal;
                    error="Сохранённый радиус вне диапазона. Действует штатный режим.";
                }
                int extra=0;
                try{
                    Configure(d,setting,service);
                    extra=setting.Extra(d.Limit);
                }
                catch(Exception ex){
                    Restore(d);Warn(ex);
                    error="Нет доступа к питанию или метке HUD. Действует штатный режим.";
                }
                var block=d.Block;
                var p=block.Entity.Data.GetWorldTransform().Position;
                if(!double.IsFinite(p.X+p.Y+p.Z))continue;
                var cell=block.AABB.Min;
                var (requested,flow)=d.Hardware.Meter();
                var status=!block.Functional?"Неисправна":!block.Enabled||!block.Grid.GridIsTurnedOn?"Выключена":
                    !block.Working||!block.Supplied?"Нет питания":!requested.HasValue||!flow.HasValue?"Нет замера":
                    requested+.01<d.Hardware.BaseKw+extra?"Ожидание запроса":flow+.01<requested?"Нехватка питания":"Работает";
                rows.Add((d.Id,new(d.Key,string.IsNullOrWhiteSpace(name)?"Антенна":name,
                    $"[{cell.X}, {cell.Y}, {cell.Z}]",setting,d.Limit,d.Hardware.BaseKw,requested,flow,extra,
                    d.Hardware.Quiet?0:d.Hardware.Range,status,status=="Работает"&&error==null,error,p.X,p.Y,p.Z)
                    {Sweep=status=="Работает"&&error==null?latest.GetValueOrDefault(d.Key):null}));
                if(ReferenceEquals(block.Entity,target))
                    reading=new(pick,sessionKey,d.Id,rows[^1].View,Environment.TickCount64,false);
            }catch(Exception ex){Warn(ex);}
            snapshot=rows.GroupBy(x=>x.Id).ToDictionary(g=>g.Key,g=>g.Select(x=>x.View).ToArray());
            System.Threading.Interlocked.Exchange(ref sampled,Environment.TickCount64);
            if(!stopped&&pick!=null&&ReferenceEquals(access.Terminal,pick))
                access.TerminalView=reading==null?null:reading with {OtherBroadcast=snapshot[reading.Id].Any(
                    v=>v.Key!=reading.View.Key&&v.Ready&&v.BroadcastMeters>0)};
            // Commit any imports and one explicit edit together. The next
            // update runs only after this task completes. No game API on IO.
            Task<string> writing=null;
            access.TakeRadio(r=>{
                try{
                    var d=devices.Values.FirstOrDefault(item=>item.Key==r.Key&&item.Id==r.Id);
                    if(stopped||!access.Mode.Allowed||!r.Valid(sessionKey)||d==null||!Owned(d.Block,d.Block.Grid,local)||
                       !r.Settings.Valid(d.Limit)||r.Pick!=null&&(!ReferenceEquals(r.Pick,pick)||
                       !ReferenceEquals(r.Pick,access.Terminal)||!ReferenceEquals(target,d.Block.Entity)))
                        return Task.FromResult("Антенна изменилась или недоступна.");
                    if(store==null||!d.Address.Valid||retryStorage!=0)
                        return Task.FromResult(StorageError);
                    try{Configure(d,r.Settings,service);}
                    catch(Exception ex){
                        Restore(d);Warn(ex);
                        return Task.FromResult("Не удалось применить режим. Проверьте питание и доступность антенны.");
                    }
                    changes[d.Address]=r.Settings;
                    return writing=Save(changes);
                }catch(Exception ex){Warn(ex);return Task.FromResult("Ошибка настройки антенны.");}
            });
            if(writing==null&&changes.Count>0&&!stopped&&retryStorage==0)writing=Save(changes);
            if(writing!=null)await writing;
        }catch(Exception ex){snapshot=new();Warn(ex);}
    }
    static void Configure(Device d,AntennaSettings s,AntennaMarkersSessionComponent service){
        d.Hardware.Apply(s.Extra(d.Limit),s.Quiet,s.Quiet?AntennaHardware.Marker(service,d.Radio):null);
    }
}
