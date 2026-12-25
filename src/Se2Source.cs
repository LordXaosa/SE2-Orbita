using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Keen.Game2.Simulation.GameSystems.GridId;
using Keen.Game2.Simulation.GameSystems.GameTimes;
using System.Threading.Tasks;
using Keen.VRage.Core.Game.GameSystems.ProceduralGeneration;
using Keen.Game2.Client.GameSystems.GPS;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Cockpit;
using Keen.Game2.Client.WorldObjects.CubeBlocks.Detectors;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Multiplayer.Replications.InProcess;
using Keen.VRage.Multiplayer.SecureIds;
using Keen.Game2.Game.SessionComponents;
using Keen.Game2.Simulation.GameSystems.GPS;
using Keen.Game2.Simulation.RuntimeSystems.CoreScenes;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Builders;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Voxels.Components;
using Keen.VRage.Voxels.Client.Components;

namespace Orbita;

internal sealed class Se2Source(MapAccess access) : IWorldSource,IDisposable
{
    Session session;
    string saveId;
    string sessionKey=Guid.NewGuid().ToString("N");
    static AsteroidArchive Archive(string profile)=>new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SpaceEngineers2","Orbita","History",profile),MapPlugin.Log);
    readonly AsteroidArchive ordinary=Archive("Radar"),extended=Archive("Admin");
    readonly Receiver receiver=new();
    RadarNetwork network=>receiver.Radar;
    bool admin,linked;
    long game;
    readonly ContactLog contacts=new();
    RadioLinks links=>receiver.Links;
    AsteroidArchive history=>admin?extended:ordinary;
    readonly SurveyQueue surveys=new();
    AntennaController antennas;
    public void Dispose(){antennas?.Stop();StopWatching();contacts.Reset(true);surveys.Reset(history);ordinary.Finish();extended.Finish();}
    readonly GridIndex index=new();
    // The client holds the atmosphere, the server supplies the map body.
    // Different replicas share the generator name and planetary centre.
    readonly Dictionary<(string Name,Vector3D Center),PlanetLook> planetLooks=new();
    WarehouseReader warehouse=new();
    readonly System.Collections.Concurrent.ConcurrentQueue<(int Id,bool OwnerChanged)> refresh=new();
    readonly Dictionary<GPSMarker,int> points=new(ReferenceEqualityComparer.Instance);
    Task<string> gpsJob;
    IdentityId local;
    bool gpsReady;
    readonly Dictionary<Entity,int> ids=new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<Entity,GridLifetime> watches=new(ReferenceEqualityComparer.Instance);
    System.Collections.Concurrent.ConcurrentQueue<string> retired=new();
    void Unwatch(Entity e){
        if(!watches.Remove(e,out var watch))return;
        try{watch.Detach(e);}catch(Exception ex){Warn("Grid signal detach",ex);}
    }
    void StopWatching(){
        foreach(var e in watches.Keys)Unwatch(e);
        while(retired.TryDequeue(out var track))contacts.Retire(track);
        retired=new();
    }
    readonly HashSet<string> errors=new();
    int serial=1, focus;
    long gridVersion;
    long next;
    int[] targets=Array.Empty<int>();
    Body[] bodies=Array.Empty<Body>();
    int omitted;
    sealed class Markers {
        internal Deposit[] Raw,Ready;
        internal Region[] Regions;
        internal Lazy<OreGrid> Grid;
        internal long Version;
        internal Deposit[] Display;
        internal int Count;
    }
    readonly Dictionary<int,Markers> markers=new();
    string world;
    bool reportedArchive,reportedClient;
    internal void Warn(string topic,Exception ex) {
        if(errors.Add(topic))MapPlugin.Log(topic+": "+ex);
    }
    public void Reset(){
        antennas?.Stop();antennas=null;
        StopWatching();
        planetLooks.Clear();
        sessionKey=Guid.NewGuid().ToString("N");
        warehouse=new();
        gpsJob=null;
        if(session!=null)access.Session(false);
        surveys.Reset(history);ordinary.Close();extended.Close();receiver.Reset();contacts.Reset();admin=linked=false;game=0;index.Reset();points.Clear();local=default;gpsReady=false;ids.Clear();errors.Clear();session=null;reportedArchive=reportedClient=false;next=0;focus=0;targets=Array.Empty<int>();
        markers.Clear();bodies=Array.Empty<Body>();world="";omitted=0;
    }
    internal static bool Alive(Entity e)=> e!=null && !EntityAllocator.IsStub(e) &&
        e.Scene is {} scene && scene.IsEntityAlive(e.DEntity,Scene.EntityAliveStates.Materialized);
    static WorldSessionComponent World(Entity e)=>e?.TryGet<WorldSessionComponent>();
    static Entity Observer(Session client){
        var control=client?.TryGet<ClientPlayersSessionComponent>()?.LocalPlayerController;
        var cockpit=control?.GetTopControllable<CockpitControllableComponent>();
        if(cockpit!=null&&Alive(cockpit.Entity)&&cockpit.HasPilot){
            var grid=cockpit.Entity.TryGet<CubeBlockComponent>()?.Grid?.Entity;
            if(Alive(grid))return grid;
        }
        return control?.GetTopObservableEntity();
    }
    ScanLimits limits=new();
    public Snapshot Poll(ViewRequest requests,long now){
        int selectedId=requests.Targets.FirstOrDefault();
        bool changed=focus!=selectedId||!targets.SequenceEqual(requests.Targets);
        if(!changed && now<next && session==null)return null;
        var core=VRageCore.Instance.Engine?.Scene?.UserObject as GameCoreScene;
        var clientWorld=World(core?.GameClient);
        var client=clientWorld?.OwnedSession;
        var host=World(core?.GameServer);
        if(host?.OwnedSession==null && core!=null){
            foreach(var entity in core.Entities){
                if(entity==core.GameClient)continue;
                var candidate=World(entity);
                if(candidate?.OwnedSession is {} s && s!=client){host=candidate;break;}
            }
        }
        var active=host?.OwnedSession is {IsUnloading:false}?host:clientWorld;
        var current=active?.OwnedSession;
        if(current==null || current.IsUnloading || current.SessionComponents==null){
            Reset();next=now+1000;return new("","Ожидание загрузки мира",bodies);
        }
        var save=active.SaveContainerId?.ToString();
        if(session!=current||saveId!=save){
            Reset();session=current;saveId=save;changed=true;
            access.Session(current!=client&&current==host?.OwnedSession&&
                current.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().Any());
            if(access.Mode.Allowed)antennas=new(session,sessionKey,access);
            MapPlugin.Log("Session attached ("+(current==client?"client":"local server")+")");
        }
        var mode=access.Mode;
        while(retired.TryDequeue(out var track)){contacts.Retire(track);next=0;}
        bool full=mode is {Allowed:true,Admin:true};
        if(linked!=mode.Linked){linked=mode.Linked;next=0;}
        if(admin!=full){
            surveys.Reset(history);
            history.Flush(now,true);
            markers.Clear();bodies=Array.Empty<Body>();
            network.Reset();admin=full;next=0;
        }
        var effective=access.For(mode);
        if(limits!=effective){limits=effective;next=0;}
        Vector3D? Position(){
            if(client==null||client.IsUnloading)return null;
            var e=Observer(client);
            return Alive(e)?e.Data.GetWorldTransform().Position:null;
        }
        antennas?.Tick(index,local,now);
        access.Layouts.Step(sessionKey,index,session,now,Warn);
        if(local.IsValid())try{
            warehouse.Step(index,access,sessionKey,now,Warn);
            access.Plans.Step(Warn);
        }catch(Exception ex){Warn("Economy",ex);}
        if(selectedId<0){
            access.Commands.DiscardPreview();
            index.Step(session,local,now,Warn);
            if(focus==-1&&now<next){surveys.Tick(requests.Targets,now,history,Warn,Position);return null;}
            next=now+3000;
            focus=-1;targets=requests.Targets;markers.Clear();bodies=Array.Empty<Body>();
            points.Clear();
            Capture(client,now,active,true);
            surveys.Tick(requests.Targets,now,history,Warn,Position);
            return null;
        }
        focus=selectedId;targets=requests.Targets;
        if(access.Gps.Take(job=>{
            if(!job.Request.Matches(sessionKey,history.WorldKey)||client==null||client.IsUnloading)
                return Task.FromResult("Игровой сеанс изменился.");
            if(gpsJob is {IsCompleted:false})return Task.FromResult("Предыдущий запрос GPS ещё выполняется.");
            GPSMarkersData personal=null;
            if(job.Request.Action=="add"){
                if(!access.Mode.Allowed||!local.IsValid()||client.TryGet<ClientPlayersSessionComponent>()?.LocalPlayerIdentity!=local||
                    client.TryGet<IPerPlayerData>() is not IPerPlayerDataClient {IsReplicated:true} playerData)
                    return Task.FromResult("Добавление личных GPS доступно в загруженном одиночном мире.");
                try{personal=playerData.GetPerPlayerData<GPSMarkersData>(local);}
                catch(Exception ex){Warn("Personal GPS",ex);return Task.FromResult("Личные GPS пока недоступны.");}
            }
            return gpsJob=MapGps.Execute(job,client,personal);
        }))next=0;
        if(access.Rescans.Take(r=>Task.FromResult(r.SessionKey==sessionKey&&r.WorldKey==history.WorldKey&&admin&&r.Revision==mode.Revision&&access.CanModify(r.Revision)
            ?surveys.Request(r.Id,access.Limits,Position()):"Мир или режим изменился.")))next=0;
        while(refresh.TryDequeue(out var dirty)){index.Refresh(dirty.Id,dirty.OwnerChanged);warehouse.Refresh();next=0;}
        if(access.Commands.Take() is {} job){
            var r=job.Request;
            var grid=r.Matches(sessionKey,history.WorldKey)&&access.CanModify(r.Revision)?index.Find(r.Id):null;
            if(r.Extended&&r.Matches(sessionKey,history.WorldKey)&&access.CanModify(r.Revision)){
                Entity observer=null;
                try{
                    var e=Observer(client);
                    if(Alive(e))observer=client==current?e:client?.TryGet<IInProcessReplicationPairingProvider>()?.GetPairedObject(e);
                }catch(Exception ex){Warn("Local observer",ex);}
                _=FieldAdmin.Run(access,job,current,r.Selection().Select(index.Find).ToArray(),observer,bodies,refresh);
            }else _=GridAdmin.Run(access,job,current,grid,local,refresh,r.Action=="transfer"?index.Find(r.ToId):null);
        }

        bool CanRead(int id)=>full||index.Owns(id);
        var systems=targets.Union(requests.Watch).Where(CanRead).ToArray();
        var readers=systems.Union(requests.Group.Where(CanRead)).ToArray();
        index.StepGroup(readers,systems,targets,session,now,Warn);
        if(!changed&&now<next){
            index.Step(session,local,now,Warn);
            surveys.Tick(targets,now,history,Warn,Position);
            return null;
        }
        next=now+1000;
        world=active.DisplayName ?? clientWorld?.DisplayName ?? "Текущий мир";
        Capture(client,now,active,false);
        index.Step(session,local,now,Warn);
        surveys.Tick(targets,now,history,Warn,Position);
        var cards=(index.Group(readers)??Array.Empty<Details>()).ToDictionary(item=>item.Id);
        foreach(var id in markers.Keys)if(!targets.Contains(id))markers.Remove(id);
        int budget=24;
        foreach(var id in targets){
            var details=surveys.Detail(id,history);
            var observation=history.State(id);
            var regions=admin?null:observation?.Regions;
            var sites=surveys.Sites(id) is {Length:>0} live?live:observation?.Sites??Array.Empty<Deposit>();
            if(sites.Length>0||regions is {Length:>0}){
                if(!markers.TryGetValue(id,out var m)||sites!=m.Raw)
                    markers[id]=m=new Markers{Raw=sites,Ready=sites};
                if(m.Count<sites.Length&&budget>0){
                    var ready=(Deposit[])m.Ready.Clone();
                    int end=Math.Min(m.Count+budget,sites.Length);
                    budget-=end-m.Count;
                    for(int i=m.Count;i<end;i++){
                        var s=sites[i];
                        try{ready[i]=s with {Gps=Gps(s.Name+" "+id+"-"+(i+1),new Vector3D(s.X,s.Y,s.Z))};}
                        catch(Exception ex){Warn("Deposit GPS",ex);break;}
                    }
                    m.Ready=ready;m.Count=end;m.Display=null;
                }
                if(m.Regions!=regions){
                    m.Grid=regions==null?null:new Lazy<OreGrid>(()=>OreGrid.Build(observation));
                    m.Version=++gridVersion;
                }
                if(m.Regions!=regions||m.Display==null){
                    m.Regions=regions;
                    m.Display=FieldSurvey.MarkDirty(m.Ready,regions);
                }
                details=(details??new Details(id)) with {Sites=m.Display,DetectorSurvey=regions!=null,SurveyGrid=m.Grid,GridVersion=m.Version};
            }
            if(details!=null)cards[id]=details;
        }
        var deposits=history.Deposits();
        return new(world,current==client?"Клиент":"Локальный мир",bodies,null,omitted,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),gpsReady,surveys.Completed,surveys.Total,history.Persistent,surveys.Status,Mode:mode,LastSurvey:surveys.Last){
            GameMs=game,LocationsPending=admin?surveys.LocationsPending:0,LocatedOres=deposits.Values.SelectMany(rows=>rows).Select(d=>d.Name).Distinct().Order().ToArray(),
            Cards=cards,WorldKey=history.WorldKey,SessionKey=sessionKey,Deposits=deposits,Culture=AntennaEditor.GameLanguage()
        };
    }
    internal static string SkyColor(float r,float g,float b){
        float peak=Math.Max(r,Math.Max(g,b));
        if(!float.IsFinite(r+g+b)||Math.Min(r,Math.Min(g,b))<0||peak<=0)return null;
        int Channel(float v)=>(int)Math.Round(255*Math.Pow(v/peak,1/2.2));
        return $"#{Channel(r):X2}{Channel(g):X2}{Channel(b):X2}";
    }
    OreDetectorComponent ClientDetector(Session client,Entity block){
        if(client==null||client.IsUnloading)return null;
        // Use the exact replica, including on docked grids with identical names and cells.
        var replica=client==session?block:session.TryGet<IInProcessReplicationPairingProvider>()?.GetPairedObject(block);
        if(!Alive(replica)||replica.Scene!=client.Scene)return null;
        var detector=replica.TryGet<OreDetectorBlockClientComponent>()?.Detector??replica.TryGet<OreDetectorComponent>();
        return detector!=null&&Alive(detector.Entity)&&detector.Entity.Scene==client.Scene?detector:null;
    }
    Dictionary<int,SensorView[]> Sensors(Session signalClient=null){
        var result=new List<(int Id,SensorView Eye)>();
        foreach(var (id,sensor,block) in index.Detectors())try{
            if(!Alive(block.Entity)||!Alive(sensor.Entity)||!float.IsFinite(sensor.Range)||sensor.Range<=0)continue;
            var owner=block.Entity.TryGetOwner();
            if(owner is not {} o||!o.IsValid())owner=block.Grid.Entity.TryGetOwner();
            if(owner is not {} verified||!local.IsValid()||(long)verified!=(long)local)continue;
            var p=block.Entity.Data.GetWorldTransform().Position;
            if(!double.IsFinite(p.X+p.Y+p.Z))continue;
            var allowed=sensor.SearchedMaterials.Where(v=>v!=null).Select(v=>v.Index).Distinct().ToArray();
            var power=block as PowerableBlockComponent;
            var view=SensorView.Create(p,sensor.Range,links.CanSend(id),allowed,block.Functional,
                block.Grid.GridIsTurnedOn&&power?.Enabled!=false,power?.Supplied!=false,block.Working);
            if(signalClient!=null&&view.Working&&view.Connected){
                OreDetectorComponent replica=null;
                try{replica=ClientDetector(signalClient,block.Entity);}catch(Exception ex){Warn("Detector replica",ex);}
                try{view=view.SignalsFrom(replica,sensor);}catch(Exception ex){Warn("Detector signals",ex);}
            }
            result.Add((id,view));
        }catch(Exception ex){Warn("Detector state",ex);}
        return result.GroupBy(r=>r.Id).ToDictionary(g=>g.Key,g=>g.Select(r=>r.Eye).ToArray());
    }
    SensorView[] Working()=>Sensors().Values.SelectMany(v=>v).Where(v=>v.Working&&v.Connected).ToArray();
    void Capture(Session client,long now,WorldSessionComponent active,bool passive){
        var timestamp=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var container=active.SaveContainerId?.ToString();
        try{
            int? seed=session.TryGet<IWorldSeedProvider>()?.GetWorldSeed()
                ??session.TryGet<ProceduralGenerationDataSessionComponent>()?.Seed;
            if(!string.IsNullOrWhiteSpace(container)&&seed.HasValue){
                history.Open(container,seed.Value);
                if(!reportedArchive){reportedArchive=true;MapPlugin.Log("Archive "+AsteroidArchive.FileName(container,seed.Value));}
            }
        }catch(Exception ex){Warn("Archive identity",ex);}
        history.Begin();surveys.Begin(history,limits);
        try{game=(long)(session.TryGet<GameTimeSessionComponent>()?.FrameTime.TotalMilliseconds??game);}
        catch(Exception ex){Warn("Simulation time",ex);}
        contacts.Begin(history.WorldKey,game,timestamp);
        surveys.Sensors=admin?null:Working;
        Dictionary<int,SensorView[]> detectors=null;
        SensorView[] eyes=[];
        Vector3D? observer=null;
        Entity pilotedGrid=null;
        string origin="server";
        int clientOnly=0;
        var waiting=new List<Entity>();
        var list=new List<Body>();
        var stations=antennas?.Sample();

        double Distance(Vector3D point)=>observer is {} at?Vector3D.Distance(at,point):double.PositiveInfinity;
        var seen=new HashSet<Entity>(ReferenceEqualityComparer.Instance);
        omitted=0;
        void Add(Entity entity,string kind,string name,Vector3D point,double radius=0,int blocks=0,object component=null){
            if(!double.IsFinite(point.X+point.Y+point.Z+radius)){omitted++;return;}
            Sighting sight=null;
            int id=1;
            if(kind!="player"){
                if(!seen.Add(entity))return;
                if(kind=="asteroid"){
                    double distance=Distance(point);
                    var radar=network.Observe(0,point.X,point.Y,point.Z,radius*2,distance);
                    sight=receiver.Receive(radar);
                    if(!admin&&radar!=null&&sight==null){
                        var queued=new Body(0,"asteroid","",point.X,point.Y,point.Z,radius){
                            Track=FormattableString.Invariant($"rock:{Math.Round(point.X*10)},{Math.Round(point.Y*10)},{Math.Round(point.Z*10)}")};
                        contacts.Record(queued,radar,null,links);
                    }
                    if(!admin&&sight==null&&eyes.Any(a=>Vector3D.Distance(point,a.Point)<=a.Range+radius))
                        sight=new(timestamp,["detector"],false);
                    if(!admin&&sight==null)return;
                    var observation=new Observation(point.X,point.Y,point.Z,radius,timestamp);
                    if(admin&&!limits.Discover(distance)){
                        // Watch known, still-loaded rocks for changes without extending their last sighting.
                        if(component is VoxelStorageComponentBase distant && history.TryKnown(observation,ref serial,out int known))
                            surveys.Track(known,distant,distance);
                        return;
                    }
                    id=history.Record(observation,ref serial);
                    if(id==0)return;
                    if(origin is "client" or "render" or "client-generator" or "preview")clientOnly++;
                    if(component is VoxelStorageComponentBase rock){
                        try{surveys.Track(id,rock,distance);}
                        catch(Exception ex){Warn("Watch storage",ex);}
                    }
                    if(passive)return;
                }else if(!ids.TryGetValue(entity,out id))ids[entity]=id=++serial;
            }
            string gridName=kind=="ship"?name:null;
            if(string.IsNullOrWhiteSpace(name))name=(kind=="ship"?"Конструкция ":"Астероид ")+id;
            string gps=null;
            if(targets.Contains(id)){
                try{gps=Gps(name,point);}catch(Exception ex){Warn("GPS",ex);}
            }
            var body=new Body(id,kind,name,point.X,point.Y,point.Z,radius,blocks,gps);
            if(component is PlanetLook look)body=body with {Look=look};
            if(kind=="planet")try{
                var field=entity.Components.OfType<Keen.Game2.Simulation.GameSystems.RangedAffectGenerators.Gravity.GravityGeneratorComponent>().FirstOrDefault();
                if(field?.AffectDistance>0&&double.IsFinite(field.AffectDistance))body=body with {Gravity=field.AffectDistance};
            }catch(Exception ex){Warn("Planet gravity",ex);}
            if(kind=="player"&&entity.Data.TryGet<Keen.VRage.Physics.Data.RigidBodyData>(out var rigid)){
                var v=rigid.LinearVelocity;
                if(float.IsFinite(v.X+v.Y+v.Z))body=body with {Velocity=new MapVelocity(v.X,v.Y,v.Z)};
            }
            if(kind=="asteroid")body=history.State(id).Describe(body with {Source=origin,Contact=sight},surveys.Preview(id));
            if(component is CubeGridComponent g){
                int gid=GridHelper.GetGridId(g.Entity.Data);
                string track=gid>=0?"gridid:"+gid:null;
                if(access.Mode.Allowed&&track!=null){
                    if(watches.TryGetValue(entity,out var watch)&&watch.Track!=track){Unwatch(entity);watch=null;}
                    if(watch?.Destroyed==true||blocks==0){
                        if(!g.RemovedByManagedArea&&!g.GridClosing)contacts.Retire(track);
                        return;
                    }
                    if(watch==null){
                        watches[entity]=watch=new(session,g,track,retired);
                        try{watch.Attach(entity);}catch(Exception ex){Warn("Grid signals",ex);}
                    }
                }
                body=body with {Key=track??JournalKeys.Grid(gridName),Track=track};
                try{body=index.Describe(body,g);}catch(Exception ex){Warn("Grid motion",ex);body=body with {Kind="grid"};}
                if(ReferenceEquals(entity,pilotedGrid))body=body with {Piloted=true};
                if(admin&&body.Kind=="ship"&&body.Blocks is >0 and <=100&&!body.Piloted&&index.DebrisCandidate(id))
                    body=body with {Debris=true};
                var radios=stations?.GetValueOrDefault(id);
                double size=body.Size is {} s?Math.Max(s.X,Math.Max(s.Y,s.Z)):1;
                double noise=Spectrum.Strength(radios),signature=index.Signature(id,size,radios);
                if(body.Relation=="own"){
                    if(!admin)contacts.Own(track);

                    body=body with {
                        Antennas=radios?.Select(a=>a with {Uplink=links.CanSend(id)}).ToArray(),
                        Detectors=detectors.GetValueOrDefault(id),
                        SignalRadius=noise>0?Math.Max(Spectrum.Range(50000,true,signature,noise),
                            radios.Where(a=>a.Ready&&a.Settings.Mode=="jam").Max(a=>a.Settings.Km)*1000):null,
                        Exposure=noise>0?Spectrum.Range(50000,true,signature,noise):null};
                }else{
                    var raw=network.Observe(id,body.X,body.Y,body.Z,signature,Distance(point),noise);
                    sight=receiver.Receive(raw);
                    if(!admin&&raw!=null){
                        bool powered=false;
                        if(ContactLog.Moving(body))try{powered=ShipProbe.Powered(g);}
                        catch(Exception ex){Warn("Contact power",ex);}
                        contacts.Record(body,raw,sight,links,powered);
                    }
                    if(!admin&&sight==null&&!body.Piloted)return;
                    body=body with {Contact=sight};
                    if(!admin&&sight?.Identified!=true)body=body with {Armed=null,Loot=null};
                }
            }
            list.Add(body);
        }
        index.Begin();gpsReady=false;local=default;
        if(client is {IsUnloading:false}){
            try{
                var controller=client.TryGet<ClientPlayersSessionComponent>();
                local=controller?.LocalPlayerIdentity??default;
                var e=Observer(client);
                if(Alive(e)){observer=e.Data.GetWorldTransform().Position;if(!passive)Add(e,"player","Вы",observer.Value);}
            }catch(Exception ex){Warn("Player",ex);}
            try{
                // Tools can be above the cockpit on the local control stack.
                var control=client.TryGet<ClientPlayersSessionComponent>()?.LocalPlayerController;
                var cockpit=control?.GetTopControllable<CockpitControllableComponent>();
                if(cockpit!=null&&Alive(cockpit.Entity)&&cockpit.HasPilot){
                    var grid=cockpit.Entity.TryGet<CubeBlockComponent>()?.Grid?.Entity;
                    if(Alive(grid)){
                        // Match the actual in-process replica. Never infer control from proximity.
                        pilotedGrid=session==client?grid:
                            client.TryGet<IInProcessReplicationPairingProvider>()?.GetPairedObject(grid);
                    }
                }
            }catch(Exception ex){Warn("Local cockpit",ex);}
            try{
                if(!passive && local.IsValid() && client.TryGet<IPerPlayerData>() is IPerPlayerDataClient {IsReplicated:true} playerData &&
                    playerData.GetPerPlayerData<GPSMarkersData>(local) is {} personal){
                    var cfg=DefinitionManager.Instance.GetConfiguration<GPSMarkersConfiguration>();
                    var live=new HashSet<GPSMarker>(ReferenceEqualityComparer.Instance);
                    foreach(var point in personal.GPSMarkers){
                        if(point==null || point.GPSMarkerType!=cfg.PlayerMadeMarkerType || !live.Add(point))continue;
                        var pos=point.Position;
                        if(!double.IsFinite(pos.X+pos.Y+pos.Z))continue;
                        if(!points.TryGetValue(point,out int id))points[point]=id=++serial;
                        string name=string.IsNullOrWhiteSpace(point.Name)?"GPS "+id:point.Name;
                        string text=null;
                        if(targets.Contains(id)){
                            try{text=FormatGps(name,pos,cfg,point);}catch(Exception ex){Warn("Personal GPS",ex);}
                        }
                        list.Add(new Body(id,"gps",name,pos.X,pos.Y,pos.Z,0,Gps:text,Hidden:point.Hidden){
                            Key=JournalKeys.Gps(point.Identifier,pos.X,pos.Y,pos.Z)
                        });
                    }
                    foreach(var m in points.Keys.Where(m=>!live.Contains(m)).ToArray())points.Remove(m);
                    gpsReady=true;
                }
            }catch(Exception ex){Warn("Personal markers",ex);}
        }
        if(pilotedGrid!=null&&!ids.ContainsKey(pilotedGrid))ids[pilotedGrid]=++serial;
        int pilot=pilotedGrid==null?0:ids[pilotedGrid];
        var here=observer??new Vector3D(double.PositiveInfinity);
        long viewer=local.IsValid()?(long)local:0;
        stations=receiver.Begin(viewer,timestamp,stations,id=>index.Owns(id)?viewer:0,null,
            linked&&!admin,here.X,here.Y,here.Z,pilot);
        if(!admin)foreach(var (id,radios) in stations)try{
            if(index.Find(id) is {} source&&Alive(source.Entity))
                contacts.Grid(id,GridHelper.GetGridId(source.Entity.Data),source.Entity.TryGetLocalizedDisplayName(null)??"Пост",radios);
        }catch(Exception ex){Warn("Radio post",ex);}
        detectors=Sensors(admin?null:client);
        eyes=detectors.Values.SelectMany(v=>v).Where(v=>v.Connected&&v.Working).ToArray();
        foreach(var e in session.GetEntitiesOfType<CubeGridComponent>()){
            try{
                if(!Alive(e))continue;
                var grid=e.TryGet<CubeGridComponent>();
                if(grid?.CubeBlockStorage==null)continue;
                string name=null;
                try{name=e.TryGetLocalizedDisplayName(null);}catch(Exception ex){Warn("Grid name",ex);}
                Add(e,"ship",name,e.Data.GetWorldTransform().Position,0,grid.CubeBlockStorage.CubeBlockCount,grid);
            }catch(Exception ex){omitted++;Warn("Grid",ex);}
        }
        foreach(var e in watches.Keys)if(!seen.Contains(e))Unwatch(e);
        index.Finish();
        void Voxel(Entity e){
            if(seen.Contains(e))return;
            try{
                if(!Alive(e))return;
                var v=e.TryGet<VoxelStorageComponentBase>();
                if(v==null)foreach(var c in e.Components)if(c is VoxelStorageComponentBase storage){v=storage;break;}
                if(v is VoxelPlanetComponent planet){
                    if(passive)return;
                    var p=e.Data.GetWorldTransform().Position;
                    var key=(planet.Name,new Vector3D(Math.Round(p.X),Math.Round(p.Y),Math.Round(p.Z)));
                    if(!planetLooks.TryGetValue(key,out var look)){
                        look=new PlanetLook(planet.Generator.IsMoon,null);
                        try{
                            // May arrive a frame later than the server replica. Cache only
                            // initialized render definitions, including airless moons.
                            if(e.TryGet<Keen.Game2.Client.WorldObjects.PlanetEnvironmentRenderComponent>() is {} render){
                                if(render.AtmosphereDefinition is {} air){
                                    var color=air.BetaRayleighScatteringColor;
                                    look=look with {Sky=SkyColor(color.R,color.G,color.B)};
                                }
                                planetLooks[key]=look;
                            }
                        }catch(Exception ex){Warn("Planet palette",ex);}
                    }
                    if(origin=="server")Add(e,"planet",planet.Name,p,planet.Radius,component:look);
                }
                else if(v?.Storage is {Closed:false,MarkedForClose:false} data){
                    var size=data.Size;
                    var center=v.StorageToWorldPosition(new Vector3I(size.X/2,size.Y/2,size.Z/2));
                    double radius=Math.Max(size.X,Math.Max(size.Y,size.Z))*v.VoxelSize*.5;
                    Add(e,"asteroid","",center,radius,0,v);
                }else if(v?.Storage==null && e.TryGet<ProceduralVoxelEntityComponent>()!=null){
                    // Defer client transforms so the authoritative storage always wins.
                    if(origin is "client" or "client-generator" or "render")waiting.Add(e);
                }
            }catch(Exception ex){omitted++;Warn("Voxel",ex);}
        }
        if(!passive)foreach(var e in session.GetEntitiesOfType<VoxelPlanetComponent>())Voxel(e);
        void FromScene(Session scene,bool localClient){
            origin=localClient?"client":"server";
            foreach(var e in scene.GetEntitiesOfType<VoxelStorageComponentBase>())Voxel(e);
            origin=localClient?"client-generator":"server-generator";
            try{
                if(scene.TryGet<ProceduralGeneratorSessionComponent>() is {} generator)
                    foreach(var pair in generator.Entities)if(pair.Value!=null)Voxel(pair.Value);
            }catch(Exception ex){Warn(origin,ex);}
            try{foreach(var e in scene.GetEntitiesOfType<ProceduralVoxelEntityComponent>())Voxel(e);}
            catch(Exception ex){Warn("Procedural entity index",ex);}
            try{foreach(var e in scene.GetEntitiesOfType<ProceduralVoxelStorageComponent>())Voxel(e);}
            catch(Exception ex){Warn("Procedural storage index",ex);}
            if(localClient){
                origin="render";
                try{foreach(var e in scene.GetEntitiesOfType<VoxelRenderComponent>())Voxel(e);}
                catch(Exception ex){Warn("Render index",ex);}
            }
        }
        FromScene(session,session==client);
        if(client!=null&&client!=session&&!client.IsUnloading){
            try{FromScene(client,true);}catch(Exception ex){Warn("Client voxels",ex);}
        }
        origin="preview";
        foreach(var e in waiting){
            try{
                if(!seen.Contains(e)&&Alive(e))Add(e,"asteroid","",e.Data.GetWorldTransform().Position);
            }catch(Exception ex){Warn("Client preview",ex);}
        }
        if(!reportedClient&&clientOnly>0&&client!=session){
            reportedClient=true;
            MapPlugin.Log("First additional client asteroids: "+clientOnly+" (including transforms without storage)");
        }
        if(!admin)try{surveys.Signals(eyes);}catch(Exception ex){Warn("Signal location",ex);}
        surveys.End();
        antennas?.Publish(network.Counts());
        if(!admin&&local.IsValid())contacts.Finish(list,ref serial,links,history,access.Book);
        else contacts.SaveChanges();
        if(!passive)access.Removals.Take(r=>{
            if(!admin&&r.Matches(sessionKey,history.WorldKey)&&list.Any(b=>b.Id==r.Id&&b.Echo!=null&&b.LastSeen==r.LastSeen)){
                list.RemoveAll(b=>b.Id==r.Id);
                return contacts.Forget(r.Id,r.LastSeen);
            }
            if(!r.Matches(sessionKey,history.WorldKey)||!history.TryForget(r.Id,r.LastSeen))
                return Task.FromResult("Мир или запись изменились. Проверьте карточку астероида.");
            surveys.Forget(r.Id);
            markers.Remove(r.Id);
            return history.Flush(now,true);
        });
        history.Flush(now);
        if(passive){
            foreach(var gone in ids.Keys.Where(e=>!seen.Contains(e)).ToArray())ids.Remove(gone);
            return;
        }
        history.AddMissing(list,ref serial);
        foreach(int id in targets){
            if(history.State(id)==null&&!list.Any(b=>b.Id==id&&b.Echo!=null))continue;
            int i=list.FindIndex(b=>b.Id==id && b.LastSeen!=null);
            if(i>=0){
                var b=list[i];
                try{list[i]=b with {Gps=Gps(b.Echo is {} echo?$"[{echo.AgeMs/60000} мин назад] "+b.Name:b.Name,new Vector3D(b.X,b.Y,b.Z))};}catch(Exception ex){Warn("Archive GPS",ex);}
            }
        }
        foreach(var old in ids.Keys.Where(e=>!seen.Contains(e)).ToArray())ids.Remove(old);
        JournalKeys.ResolveDuplicates(list);
        bodies=list.ToArray();
    }
    internal static string Gps(string name,Vector3D p){
        return FormatGps(name,p,DefinitionManager.Instance.GetConfiguration<GPSMarkersConfiguration>());
    }
    static string FormatGps(string name,Vector3D p,GPSMarkersConfiguration cfg,GPSMarker original=null){
        name=name.Replace('\n',' ').Replace('\r',' ').Replace("<SEGMENT_BREAK>"," ");
        if(cfg.NameMaxLength>0 && name.Length>cfg.NameMaxLength)name=name[..cfg.NameMaxLength];
        var marker=new GPSMarker(cfg.PlayerMadeMarkerType,name,"",p,original?.Icon??cfg.PlayerCreatedMarkerIcon,original?.Color??cfg.DefaultColor,false,false,false,null,true);
        // SE2 reads the vector as invariant text, then PasteMarkerFromClipboard
        // sends it to current-culture inputs. Whole metres survive both parsers.
        var rounded=new Vector3D(Math.Round(p.X),Math.Round(p.Y),Math.Round(p.Z));
        var parts=GPSMarkerHelpers.ToParsable(marker).Split('|');
        parts[1]=rounded.ToString("F0",System.Globalization.CultureInfo.InvariantCulture);
        var text=string.Join("|",parts);
        if(!GPSMarkerHelpers.TryParseGPSMarker(text,cfg,out var parsed) ||
            !rounded.Equals(parsed.Position))throw new FormatException("GPS round trip failed");
        return text;
    }
}
