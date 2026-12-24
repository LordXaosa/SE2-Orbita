using System;
using System.Collections.Generic;
using System.Threading;
using System.Linq;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Threading;
using Keen.VRage.Voxels.Components;
using Keen.VRage.Voxels.Storage;
namespace Orbita;

// Select work on the update thread. One detector sector or sampling batch
// at a time. Both use the voxel lifetime. Never block for completion.
internal sealed class SurveyQueue {
    sealed class Entry {
        internal int Id;
        internal VoxelStorageComponentBase Voxel;
        internal IStorage Storage;
        internal double Distance;
        internal long Next,Modified,AtStart;
        internal long Observed;
        internal int Progress;
        internal FieldCoverage Coverage;
        internal bool More,Priority;
        internal bool InRange,Rescan,Measuring,Manual,Locating;
        internal Survey Job;
        internal long Started;
        internal long? Signal;
        internal int Sectors;
        internal bool Distant;
        internal Dictionary<Tile,TileSample> Cache;
        internal long CachedAt;
        readonly object gate=new();
        BoundingBoxI? dirty;
        internal void Changed(Vector3I min,Vector3I max,StorageDataTypeFlags flags,StorageChangeSignalSource source){
            if(source!=StorageChangeSignalSource.PermanentMutation)return;
            lock(gate){
                var region=dirty??new BoundingBoxI(min,max);
                region.Include(min);region.Include(max);dirty=region;
                Interlocked.Increment(ref Modified);
            }
        }
        internal Dictionary<Tile,TileSample> TakeCleanTiles(){
            lock(gate){
                var clean=Cache;Cache=null;
                if(clean!=null&&dirty is {} bounds)
                    foreach(var tile in clean.Keys.Where(t=>t.Touches(bounds,2<<t.Lod)).ToArray())clean.Remove(tile);
                dirty=null;
                return clean;
            }
        }
        internal BoundingBoxI? Drain(){lock(gate){var changed=dirty;dirty=null;return changed;}}
        internal void Detach(){
            try{Storage.RangeChanged-=Changed;}catch(Exception){}
        }
    }
    readonly Dictionary<int,Entry> entries=new();
    readonly HashSet<int> live=new();
    ParallelWorkHandle? pending;
    Task? detecting;
    Entry worker,active;
    internal SurveyStats Last {get;private set;}
    internal Func<SensorView[]> Sensors;
    FieldSurvey field;
    Dictionary<byte,string> labels;
    internal void Signals(SensorView[] eyes){
        foreach(var eye in eyes){
            if(eye.Hits==null)continue;
            foreach(var hit in eye.Hits){
                int match=0;
                foreach(var id in live){
                    var state=history.State(id);
                    if(state==null||Vector3D.Distance(hit.At,new Vector3D(state.X,state.Y,state.Z))>1.74*state.Radius)continue;
                    var v=entries[id].Voxel;
                    var p=v.WorldToStoragePosition(hit.At);
                    var n=v.Storage.Size;
                    if(p.X<0||p.X>=n.X||p.Y<0||p.Y>=n.Y||p.Z<0||p.Z>=n.Z)continue;
                    if(match!=0){match=0;break;}
                    match=id;
                }
                if(match!=0)history.Signal(match,hit.Name);
            }
        }
    }
    internal ScanStatus Status{
        get{
            if(active==null||!active.InRange||entries.GetValueOrDefault(active.Id)!=active)return null;
            // Publish actual work across the pacing delay. A no-op coverage check
            // must not flash an already surveyed asteroid in the scanner panel.
            if(Sensors!=null)return active.More
                ?new(active.Id,active.Progress,false,active.Priority?"Разведка · приоритет":"Разведка детектором"):null;
            return active.Job!=null?new(active.Id,active.Progress,active.Rescan,Phase(active)):null;
        }
    }
    static string Phase(Entry e)=>e.Locating?"Уточнение координат архива":e.Job?.Probe?.Pending==true?"Поиск залежей":e.Measuring?"Оценка глубины":
        e.Rescan?"Повторная оценка":"Оценка объёма";
    internal string[] Preview(int id)=>entries.TryGetValue(id,out var e)?e.Job?.Probe?.Preview:null;
    internal Deposit[] Sites(int id)=>entries.TryGetValue(id,out var e)?e.Job?.Probe?.Sites:null;
    long next;
    AsteroidArchive history;
    ScanLimits limits;
    internal int Total{
        get{int result=0;foreach(var e in entries.Values)if(e.InRange)result++;return result;}
    }
    internal int LocationsPending=>entries.Values.Count(e=>e.InRange&&history.State(e.Id)?.NeedsLocations==true);
    internal int Completed{
        get{int result=0;foreach(var e in entries.Values)if(e.InRange&&!e.Manual&&history.State(e.Id) is {Complete:true} a&&
            (Sensors==null||a.Explored>=100))result++;return result;}
    }
    void Observe(Entry e){
        long change=Interlocked.Read(ref e.Modified);
        if(change==e.Observed)return;
        if(Sensors!=null){
            if(e.Drain() is {} box)history.MarkRegion(e.Id,box);
        }else history.MarkChanged(e.Id);
        e.Observed=change;
    }
    void Release(Entry e){
        e.Detach();Observe(e);
        if(e==active)active=null;
    }
    internal void Reset(AsteroidArchive archive){
        history=archive;
        foreach(var e in entries.Values)Release(e);
        live.Clear();entries.Clear();worker=active=null;next=0;Last=null;field=null;Sensors=null;labels=null;
    }
    internal void Begin(AsteroidArchive archive,ScanLimits value){
        history=archive;limits=value;live.Clear();
    }
    internal void Track(int id,VoxelStorageComponentBase voxel,double distance){
        if(!live.Add(id))return;
        if(!entries.TryGetValue(id,out var entry)||entry.Storage!=voxel.Storage||entry.Voxel!=voxel){
            if(entry!=null)Release(entry);
            entry=new Entry{Id=id,Voxel=voxel,Storage=voxel.Storage};
            entries[id]=entry;
            entry.Storage.RangeChanged+=entry.Changed;
        }
        entry.Distance=distance;
        if(Sensors==null)entry.InRange=limits.Includes(distance);
    }
    internal void End(){
        foreach(var p in entries)if(!live.Contains(p.Key)){Release(p.Value);entries.Remove(p.Key);}
    }
    internal void Forget(int id){
        // A loaded rock outside the discovery radius can still have a watcher.
        live.Remove(id);
        if(entries.Remove(id,out var entry))Release(entry);
        if(Last?.Id==id)Last=null;
    }
    static string Blocked(Entry e,Observation state,ScanLimits limits,long utc){
        if(state?.Ore==null)return "Ожидание первого анализа";
        if(limits.ScanMeters==0)return "Сканирование отключено";
        if(!e.InRange||!limits.Includes(e.Distance))return "Вне радиуса сканирования";
        if(e.Job!=null)return "Анализ выполняется";
        if(e.Manual)return "В очереди на перескан";
        if(utc<state.Due)return $"Повтор через {(state.Due-utc+999)/1000} с";
        return "";
    }
    internal string Request(int id,ScanLimits limits,Vector3D? player){
        if(!entries.TryGetValue(id,out var e)||history.State(id) is not {} state||!history.Ready
            ||!Se2Source.Alive(e.Voxel.Entity)||e.Storage.Closed||e.Storage.MarkedForClose||e.Voxel.Storage!=e.Storage)
            return "Дождитесь загрузки породы.";
        string reason=Blocked(e,state,limits,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        if(reason.Length!=0)return reason;
        if(player==null||!limits.Includes(Vector3D.Distance(player.Value,new Vector3D(state.X,state.Y,state.Z))))
            return "Вне радиуса сканирования";
        e.Manual=true;
        return null;
    }
    internal Details Detail(int id,AsteroidArchive archive){
        if(!entries.TryGetValue(id,out var e))return null;
        var state=archive.State(id);
        if(Sensors!=null){
            long waitSeconds=e.Coverage?.WaitSeconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())??0;
            string info=!e.InRange?"Вне активной зоны детектора":
                active==e&&e.Priority?"Приоритетная разведка":
                waitSeconds>0?$"До повторной проверки участков · {waitSeconds} с":
                state?.Changed==true&&e.Coverage!=null?"Изменённые участки вне зоны детектора":
                state is {Explored:>=100,Changed:false}?"Разведка завершена":
                e.Coverage!=null?"Доступные участки проверены":"В зоне детектора";
            return new(id,info);
        }
        var ore=state?.Ore;
        string note=null;
        long utc=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long wait=(state?.Due??0)-utc;
        var blocked=Blocked(e,state,limits,utc);
        if(!e.InRange)note=limits.ScanMeters==0?"Сканирование отключено":"Вне радиуса сканирования";
        else if(e.Job!=null&&e==active)return new Details(id,Phase(e)+(e.Rescan?" · показан прошлый замер":""),Progress:e.Progress){RescanBlocked=blocked};
        else if(e.Manual)note="Повторный анализ в очереди";
        else if(state?.NeedsLocations==true)note="В очереди на уточнение координат";
        else if(state?.Complete==true)note=ore.Note;
        else if(e.Job==null&&wait>0)note="Повтор возможен через "+(wait+999)/1000+" с";
        else note="В очереди на анализ";
        if(state?.Changed==true&&ore!=null)note+=" · Порода изменилась, показан прошлый замер";
        return new Details(id,note,Materials:ore?.Materials,Step:ore?.Step??0){RescanBlocked=blocked};
    }
    // A selected card takes the next available batch. Keep its turn between
    // batches, but use the normal oldest-first order for background work.
    internal static int FieldRank(int id,int[] targets,int current){
        if(!targets.Contains(id))return 2;
        return id==current?0:1;
    }
    internal void Tick(int[] targets,long now,AsteroidArchive archive,Action<string,Exception> warn,Func<Vector3D?> position){
        Entry target=null;
        try{
            if(detecting is {} query){
                if(!query.IsCompleted)return;
                detecting=null;
                target=worker;worker=null;
                bool valid=target!=null&&entries.TryGetValue(target.Id,out var tracked)&&tracked==target;
                try{
                    query.GetAwaiter().GetResult();
                    if(!valid||!Se2Source.Alive(target.Voxel.Entity)||target.Voxel.Storage!=target.Storage)return;
                    target.Job.Probe.Accept();
                    target.Sectors+=target.Job.Probe.BatchCount;
                    if(!target.Job.Probe.Pending&&!target.Locating)
                        archive.RememberSites(target.Id,target.Job.Probe.Sites,target.Job.Probe.Preview);
                    if(target.Job.Probe.Preview.Length>0)target.Signal??=now-target.Started;
                }catch(Exception ex){
                    if(!valid)return;
                    if(target.Locating)throw;
                    target.Job.Probe.Stop();warn("Detector fallback",ex);
                }
                if(target.Locating&&!target.Job.Probe.Pending){
                    Observe(target);
                    if(target.Observed==target.AtStart)
                        archive.FinishLocations(target.Id,target.Job.Probe.Sites,target.Job.Probe.Preview);
                    target.Job=null;target.Locating=false;active=null;
                }else target.Progress=target.Locating?target.Job.Progress*5:target.Job.Progress;
                target=null;
            }
            if(pending is {} handle){
                if(!handle.IsCompleted)return;
                pending=null;
                target=worker;worker=null;
                handle.GetAwaiter().GetResult();
                if(target==null || !entries.TryGetValue(target.Id,out var found)||found!=target)return;
                if(field is {} batch){
                    field=null;active=null;
                    if(batch.Failure!=null)throw batch.Failure;
                    bool valid=target.AtStart==Interlocked.Read(ref target.Modified);
                    if(batch.Result!=null&&valid){
                        archive.SaveRegions(target.Id,batch.Result,batch.Percent,batch.Assay,batch.Sites,batch.Frame);
                    }
                    target.Coverage=valid?batch.Coverage:null;
                    target.More=valid&&batch.More;
                    target.Priority=targets.Contains(target.Id);
                    target.Progress=Math.Clamp((int)batch.Percent,0,batch.More?99:100);
                    if(target.More)active=target;
                    // A moving detector at the edge can change voxel coordinates
                    // without exposing a full cell. Leave room for other rocks.
                    target.Next=now+(target.More?0:1500);
                    next=now+(long)Math.Clamp(100+batch.Duration*35,target.More&&target.Priority?150:100,3000);
                    return;
                }
                var job=target.Job;
                if(job.Failure!=null)throw job.Failure;
                if(job.Duration>2)next=now+(long)Math.Clamp(job.Duration*40,150,4000);
                target.Progress=job.Progress;
                target.Measuring=job.Measuring;
                if(job.Progress==100){
                    // Never treat a sample taken during drilling as the final composition.
                    bool edited=Interlocked.Read(ref target.Modified)!=target.AtStart;
                    archive.FinishSurvey(target.Id,job.Finish() with {Distant=target.Distant},edited?job.Probe?.Sites:job.Sites,edited);
                    Last=new(target.Id,target.Signal,now-target.Started,target.Sectors,job.Probe?.Sites?.Length??0,
                        job.Reads,job.Reused,Math.Round(job.TotalWork,2),Math.Round(job.Peak,2));
                    // TakeCleanTiles discards all touched tiles before reuse.
                    target.Cache=job.Cache;target.CachedAt=now;
                    foreach(var old in entries.Values.Where(e=>e.Cache!=null).OrderByDescending(e=>e.CachedAt).Skip(8))
                        old.Cache=null;
                    if(edited)Observe(target);
                    target.Job=null;target.Manual=false;active=null;
                }
                target=null;
            }
            if(now<next||!archive.Ready)return;
            long utc=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if(Sensors!=null){
                next=now+200;
                var eyes=Sensors();
                SensorView[] chosen=null;
                var nearby=new List<SensorView>(eyes.Length);
                int bestRank=int.MaxValue;
                foreach(var entry in entries.Values){
                    Observe(entry);
                    var a=archive.State(entry.Id);
                    nearby.Clear();
                    if(a!=null){
                        var center=new Vector3D(a.X,a.Y,a.Z);
                        foreach(var eye in eyes){
                            double reach=eye.Range+1.74*a.Radius;
                            if(Vector3D.DistanceSquared(eye.Point,center)<=reach*reach)nearby.Add(eye);
                        }
                    }
                    entry.InRange=nearby.Count!=0;
                    if(!entry.InRange||entry.Next>now||!Se2Source.Alive(entry.Voxel.Entity)||entry.Storage.Closed||
                       entry.Storage.MarkedForClose||entry.Storage!=entry.Voxel.Storage)continue;
                    int rank=FieldRank(entry.Id,targets,active?.Id??0);
                    if(rank>bestRank||rank==bestRank&&entry.Next>=target.Next)continue;
                    if(entry.Coverage?.Current(a.Regions,nearby,entry.Voxel,utc)==true)continue;
                    target=entry;bestRank=rank;chosen=nearby.ToArray();
                }
                active=null;
                if(target!=null){
                    target.AtStart=target.Observed;
                    target.Priority=bestRank<2;
                    target.Coverage=null;
                    field=new(target.Voxel,archive.State(target.Id),chosen,utc,labels??=Survey.Names());
                    pending=Parallel.Schedule(field.Run,target.Voxel,TaskDeadline.OneSecond);
                    active=worker=target;
                }
                return;
            }
            double best=double.MaxValue;
            foreach(var e in entries.Values){
                Observe(e);
                if(!e.InRange||e.Next>now)continue;
                var state=archive.State(e.Id);
                if(e.Locating&&state?.NeedsLocations!=true){e.Job=null;e.Locating=false;}
                if(state==null||state.Complete&&!e.Manual&&!state.NeedsLocations||(e.Job==null&&utc<state.Due))continue;
                double rank=targets.Contains(e.Id)?(e.Job!=null?-7:-6):e.Manual?(e.Job!=null?-5:-4):e.Job!=null?-3:state.Changed?-2:e.Distance;
                if(state.NeedsLocations&&!e.Manual&&e.Job==null&&!targets.Contains(e.Id))rank+=10000001;
                if(rank<best){target=e;best=rank;}
            }
            if(target==null){active=null;return;}
            // The ship may have jumped since the last catalogue update.
            var rock=archive.State(target.Id);
            double distance=position() is {} at?Vector3D.Distance(at,new Vector3D(rock.X,rock.Y,rock.Z)):double.PositiveInfinity;
            if(!limits.Includes(distance)){
                target.InRange=false;active=null;return;
            }
            if(!Se2Source.Alive(target.Voxel.Entity)||target.Storage.Closed||target.Storage.MarkedForClose||target.Voxel.Storage!=target.Storage){
                target.Next=now+3000;return;
            }
            if(target.Job==null){
                target.Locating=rock.NeedsLocations&&!target.Manual;
                if(!(target.Locating?archive.StartLocations(target.Id,utc):archive.TryStart(target.Id,utc,target.Manual)))return;
                target.AtStart=target.Observed;
                target.Rescan=rock.Ore!=null;
                target.Progress=0;target.Measuring=false;
                target.Started=now;target.Signal=null;target.Sectors=0;target.Distant=false;
                var tiles=target.Locating?null:target.TakeCleanTiles();
                target.Job=new Survey(target.Voxel,target.Manual?null:tiles,warn);
                if(target.Locating&&target.Job.Probe?.Pending!=true){
                    if(target.Job.Probe!=null)archive.UnsupportedLocations(target.Id);
                    target.Job=null;target.Locating=false;active=null;next=now+200;return;
                }
            }
            var work=target.Job;
            target.Distant|=distance>1000;
            next=now+(targets.Contains(target.Id)||work.Probe?.Pending==true?100:200);
            if(work.Probe?.Pending==true){
                detecting=work.Probe.Query();
            }else pending=Parallel.Schedule(work.Slice,target.Voxel,TaskDeadline.OneSecond);
            worker=active=target;
        }catch(Exception ex){
            if(target!=null){target.Job=null;target.Manual=false;target.Progress=0;target.Next=now+30000;}
            field=null;worker=active=null;next=now+1000;warn("Survey queue",ex);
        }
    }
}
