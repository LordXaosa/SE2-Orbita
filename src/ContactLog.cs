using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.Json;

namespace Orbita;

// Contacts carry value copies only. No references to the hidden grid or its motion.
internal sealed record Echo(long AgeMs,string[] Sources,bool Pinned,bool Delayed,bool Forecast=false);
internal sealed record Report(Body Target,long At,long Stamp,string[] Sources,int? Outbox=null,bool Delayed=false,bool Pinned=false,bool Forecast=false);
internal sealed class ContactLog {
    readonly Dictionary<string,Report> saved=new(),pending=new();
    readonly Dictionary<string,int> numbers=new();
    readonly HashSet<string> live=new();
    // A grid can disappear while the previous session's reports are still loading.
    readonly HashSet<string> retiredDuringLoad=new();
    readonly Dictionary<int,int> grids=new();
    readonly Dictionary<string,string> sources=new();
    Task tail=Task.CompletedTask;
    Task<string> lastWrite;
    Task<Report[]> loading;
    Notebook persisted;
    Task<Notebook> reading;
    string path;
    bool dirty;
    long next,clock,utc;
    static bool Fragment(Body b)=>b.Blocks<=5&&(b.Kind is "ship" or "building" or "grid");
    internal static bool Moving(Body b)=>b.Blocks>5&&(b.Kind is "ship" or "grid")&&b.Speed is >=.1;
    internal static long Lifetime(Body b)=>b.Kind=="building"?long.MaxValue:
        b.Speed is <.1?86400000:1800000;
    internal void Begin(string world,long game,long time){
        clock=game;utc=time;live.Clear();grids.Clear();sources.Clear();
        if(path==null&&world!=null&&next!=long.MaxValue){
            path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SpaceEngineers2","Orbita","History","Contacts",world+".json");
            string file=path;
            var notes=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file),"..","..","Journal"));
            reading=tail.ContinueWith(_=>new Journal(notes).Read(world),TaskScheduler.Default);
            loading=tail.ContinueWith(_=>File.Exists(file)?JsonSerializer.Deserialize<Report[]>(File.ReadAllBytes(file)):Array.Empty<Report>(),TaskScheduler.Default);
        }
        if(reading is {IsCompleted:true}){
            if(reading.IsCompletedSuccessfully)persisted=reading.Result;
            else MapPlugin.Log("Contact tags: "+reading.Exception.GetBaseException().Message);
            reading=null;
        }
        if(loading is {IsCompleted:true}){
            try{
                foreach(var r in loading.GetAwaiter().GetResult()){
                    if(Fragment(r.Target)||retiredDuringLoad.Contains(r.Target.Track)){dirty=true;continue;}
                    if(r.Outbox is {} post)pending.TryAdd(post+"/"+r.Target.Track,r);
                    else saved.TryAdd(r.Target.Track,r);
                }
            }catch(Exception e){MapPlugin.Log("Contacts read: "+e.Message);path=null;next=long.MaxValue;}
            if(ReferenceEquals(tail,loading))tail=Task.CompletedTask;
            retiredDuringLoad.Clear();
            loading=null;
        }
    }
    internal void Grid(int id,int gid,string name,AntennaView[] radios){
        if(gid<0)return;
        grids[id]=gid;
        if(radios!=null)foreach(var radio in radios)sources[radio.Key]=name+" "+radio.Cell;
    }
    internal void Own(string key){
        if(key!=null){live.Add(key);dirty|=saved.Remove(key);numbers.Remove(key);}
    }
    internal void Retire(string key){
        if(key==null)return;
        if(loading!=null||path==null)retiredDuringLoad.Add(key);
        dirty|=saved.Remove(key);
        numbers.Remove(key);
        if(pending.Count>0)foreach(var p in pending)
            if(p.Value.Target.Track==key){pending.Remove(p.Key);dirty=true;}
    }
    string[] Labels(IEnumerable<string> keys)=>keys.Select(k=>k=="personal"?"Личный обзор":sources.GetValueOrDefault(k,"Радар")).ToArray();
    internal void Record(Body b,Sighting raw,Sighting received,RadioLinks links,bool powered=false){
        if(b.Track==null||raw==null)return;
        if(Fragment(b)){Retire(b.Track);return;}
        if(b.Kind=="asteroid"&&!links.Enabled)return;
        bool forecast=powered&&Moving(b);
        var copy=b with {Gps=null,Id=0,Antennas=null,Radar=null,Contact=null,Piloted=false,
            Armed=received?.Identified==true?b.Armed:null,Loot=received?.Identified==true?b.Loot:null};
        if(links.Enabled)foreach(var key in raw.Sources){
            if(key=="personal"||links.Uplink.Contains(key)||!links.Owner.TryGetValue(key,out var grid)||!grids.TryGetValue(grid,out var post))continue;
            int id=post;
            pending[id+"/"+b.Track]=new(copy with {Armed=null,Loot=null},clock,utc,Labels(new[]{key}),id,Forecast:forecast);
            dirty=true;
        }
        if(received==null)return;
        live.Add(b.Track);
        saved[b.Track]=new(copy,clock,utc,Labels(received.Sources),Forecast:forecast);
        dirty=true;
    }
    internal void Finish(List<Body> list,ref int serial,RadioLinks links,AsteroidArchive history,Notebook book){
        if(book==null||book.World!=history.WorldKey)book=persisted;
        var available=grids.Where(p=>links.CanSend(p.Key)).Select(p=>p.Value).ToHashSet();
        foreach(var (key,r) in pending){
            if(r.Target.Kind!="asteroid"&&clock-r.At>=Lifetime(r.Target)&&
                book?.Entries.GetValueOrDefault(r.Target.Track)?.Tags?.Length is not >0&&!r.Pinned){
                pending.Remove(key);dirty=true;continue;
            }
            if(!available.Contains(r.Outbox.Value))continue;
            var b=r.Target;
            if(b.Kind=="asteroid"){
                if(!history.Ready)continue;
                history.Import(new(b.X,b.Y,b.Z,b.Radius,r.Stamp));
            }else if(!live.Contains(b.Track)&&(!saved.TryGetValue(b.Track,out var prior)||prior.At<r.At))
                saved[b.Track]=r with {Outbox=null,Delayed=true};
            pending.Remove(key);dirty=true;
        }
        foreach(var (key,r) in saved){
            var b=r.Target;
            long age=Math.Max(0,clock-r.At);
            bool pinned=r.Pinned;
            if(book!=null&&book.World==history.WorldKey){
                pinned=book.Entries.GetValueOrDefault(key)?.Tags?.Length>0;
                if(pinned!=r.Pinned){saved[key]=r with {Pinned=pinned};dirty=true;}
            }
            if(live.Contains(key)||reading!=null)continue;
            if(!pinned&&age>=Lifetime(b)){numbers.Remove(key);saved.Remove(key);dirty=true;continue;}
            if(!numbers.TryGetValue(key,out int id))numbers[key]=id=++serial;
            list.Add(b with {Id=id,Key=key,LastSeen=r.Stamp,Source="contact",Echo=new(age,r.Sources,pinned,r.Delayed,r.Forecast)});
        }
        _=Flush(false);
    }
    internal Task<string> Forget(int id,long stamp){
        var key=numbers.FirstOrDefault(p=>p.Value==id).Key;
        if(key==null||live.Contains(key)||!saved.TryGetValue(key,out var r)||r.Stamp!=stamp)
            return Task.FromResult("Контакт изменился.");
        Retire(key);
        return Flush(true);
    }
    internal void SaveChanges()=>_=Flush(false);
    Task<string> Flush(bool force){
        if(lastWrite is {IsCompletedSuccessfully:true}){
            dirty|=lastWrite.Result!=null;
            lastWrite=null;
        }
        if(path==null||(!dirty&&!(force&&loading!=null&&retiredDuringLoad.Count>0))||
            !force&&(loading!=null||Environment.TickCount64<next||!tail.IsCompleted))return Task.FromResult<string>(null);
        var file=path;var batch=saved.Values.Concat(pending.Values).ToArray();var load=loading;
        var excluded=load==null?null:new HashSet<string>(retiredDuringLoad);
        dirty=false;next=Environment.TickCount64+15000;
        var task=tail.ContinueWith(_=>{
            try{
                if(load!=null)batch=batch.Concat(load.GetAwaiter().GetResult().Where(r=>
                    !Fragment(r.Target)&&!excluded.Contains(r.Target.Track))).DistinctBy(r=>(r.Outbox,r.Target.Track)).ToArray();
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(var stream=File.Create(file+".tmp"))JsonSerializer.Serialize(stream,batch);
                File.Move(file+".tmp",file,true);
                return (string)null;
            }catch(Exception e){MapPlugin.Log("Contacts write: "+e.Message);return "Не удалось сохранить контакты.";}
        },TaskScheduler.Default);
        tail=lastWrite=task;return task;
    }
    internal void Reset(bool wait=false){
        _=Flush(true);
        if(wait)tail.Wait(1500);
        saved.Clear();pending.Clear();numbers.Clear();live.Clear();retiredDuringLoad.Clear();path=null;loading=null;reading=null;persisted=null;next=0;dirty=false;lastWrite=null;
    }
}
