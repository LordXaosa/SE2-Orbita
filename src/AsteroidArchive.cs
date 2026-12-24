using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Orbita;

// This file only sees value copies. No VRage objects enter the file worker.
internal sealed record Observation(double X,double Y,double Z,double Radius,long Seen,Assay Ore=null){
    public bool Changed {get;init;}
    public Deposit[] Sites {get;init;}
    public Region[] Regions {get;init;}
    public SurveyFrame Frame {get;init;}
    public double? Explored {get;init;}
    public long Started {get;init;}
    public long? Discovered {get;init;}
    public long? Edited {get;init;}
    public long? Located {get;init;}
    public string[] Signals {get;init;}
    public PastSurvey[] Previous {get;init;}
    internal Body Describe(Body b,string[] preview=null)=>b with {
        FieldSites=Regions==null?null:Sites,
        Explored=Explored,Ore=Ore,Preview=preview is {Length:>0}?preview:Signals,Discovered=Discovered,Edited=Edited,Stale=Changed,Previous=Previous,
        Located=Located??(Sites?.Length>0?Ore?.Time:null)
    };
    internal bool Complete=>Ore!=null&&!Changed;
    // null means no detector result. An empty array is a completed negative search.
    internal bool NeedsLocations=>Complete&&!Ore.DetectorUnavailable&&Ore.Detected==null&&Ore.Materials is {Length:>0}&&Sites is not {Length:>0};
    internal long Due=>Math.Max(Started,Ore?.Time??0)+300000;
}
internal sealed class AsteroidArchive {
    readonly string directory;
    readonly Action<string> log;
    readonly Dictionary<(long,long,long),Observation> known=new();
    readonly Dictionary<(long,long,long),int> numbers=new();
    readonly Dictionary<int,(long,long,long)> positions=new();
    readonly HashSet<(long,long,long)> live=new();
    Task tail=Task.CompletedTask;
    Task<Observation[]> load;
    string file,failed;
    long nextWrite,nextSeenWrite;
    bool dirty,seenChanged;
    Task<string> lastWrite;
    internal AsteroidArchive(string directory,Action<string> log){this.directory=directory;this.log=log;}
    internal static string FileName(string slot,int seed){
        var hash=SHA256.HashData(Encoding.UTF8.GetBytes(slot.ToUpperInvariant()));
        return seed.ToString(System.Globalization.CultureInfo.InvariantCulture)+"-"+Convert.ToHexString(hash)[..24]+".json";
    }
    static (long,long,long) Key(Observation a)=>((long)Math.Round(a.X*10),(long)Math.Round(a.Y*10),(long)Math.Round(a.Z*10));
    static Observation[] Read(string path){
        if(!File.Exists(path))return Array.Empty<Observation>();
        using var input=File.OpenRead(path);
        var list=JsonSerializer.Deserialize<Observation[]>(input)??throw new InvalidDataException("Empty archive");
        if(list.Any(a=>a==null || !double.IsFinite(a.X+a.Y+a.Z+a.Radius)||a.Radius<0||a.Seen<=0))
            throw new InvalidDataException("Invalid archive row");
        for(int i=0;i<list.Length;i++){
            var a=list[i];
            if(a.Ore is {InitialVolume:null} ore)
                list[i]=a with {Ore=ore with {InitialVolume=Baseline(a)??ore.Volume}};
        }
        return list;
    }
    internal void Open(string slot,int seed){
        string target=string.IsNullOrWhiteSpace(slot)?null:Path.Combine(directory,FileName(slot,seed));
        if(target==file||target==failed)return;
        Close();
        file=target;
        if(target!=null){
            load=tail.ContinueWith(_=>Read(target),TaskScheduler.Default);
            tail=load;
        }
    }
    internal bool Ready=>load==null;
    static Observation Merge(Observation current,Observation prior)=>current with {
        Regions=current.Regions??prior.Regions,Frame=current.Frame??prior.Frame,Explored=current.Explored??prior.Explored,
        Ore=current.Ore??prior.Ore,Sites=current.Ore==null?prior.Sites:current.Sites,Radius=current.Radius>0?current.Radius:prior.Radius,
        Changed=current.Changed||prior.Changed,Started=Math.Max(current.Started,prior.Started),
        Discovered=prior.Discovered,Edited=current.Edited??prior.Edited,
        Located=current.Located??prior.Located,Signals=current.Signals??prior.Signals,Previous=current.Previous??prior.Previous
    };
    internal void Begin(){
        live.Clear();
        if(load==null||!load.IsCompleted)return;
        try{
            foreach(var a in load.GetAwaiter().GetResult()){
                var k=Key(a);
                if(!known.TryGetValue(k,out var previous))known[k]=a;
                else known[k]=Merge(previous,a);
            }
        }catch(Exception ex){log("Archive read: "+ex.Message);failed=file;file=null;}
        if(ReferenceEquals(tail,load))tail=Task.CompletedTask;
        load=null;
    }
    int Number((long,long,long) k,ref int serial){
        if(!numbers.TryGetValue(k,out int id)){numbers[k]=id=++serial;positions[id]=k;}
        return id;
    }
    internal bool TryKnown(Observation a,ref int serial,out int id){
        var k=Key(a);
        id=known.ContainsKey(k)?Number(k,ref serial):0;
        return id!=0;
    }
    internal void Import(Observation a){
        var key=Key(a);
        if(!known.TryGetValue(key,out var old))known[key]=a with {Discovered=a.Seen};
        else if(a.Seen>old.Seen)known[key]=Merge(a,old);
        else return;
        dirty=true;
    }
    internal void SaveRegions(int id,Region[] areas,double explored,Assay ore,Deposit[] sites,SurveyFrame frame){
        if(State(id) is not {} old)return;
        known[positions[id]]=old with {Regions=areas,Frame=frame,Explored=explored,Ore=ore,Sites=sites,Located=ore.Time,
            Signals=old.Signals,Changed=areas.Any(r=>r.Dirty),Started=ore.Time};
        dirty=true;
    }
    internal int Record(Observation a,ref int serial){
        var k=Key(a);
        if(!live.Add(k))return 0;
        if(known.TryGetValue(k,out var prior)){
            a=Merge(a,prior);
            // Keep exact timestamps in memory. Ordinary sightings alone should
            // not cause a full geological archive write every 15 seconds.
            if(a.X!=prior.X||a.Y!=prior.Y||a.Z!=prior.Z||a.Radius!=prior.Radius)dirty=true;
            else seenChanged|=a.Seen!=prior.Seen;
        }else{a=a with {Discovered=a.Seen};dirty=true;}
        known[k]=a;
        return Number(k,ref serial);
    }
    internal bool Persistent=>file!=null;
    internal string WorldKey=>file==null?null:Path.GetFileNameWithoutExtension(file);
    internal Observation State(int id)=>positions.TryGetValue(id,out var k)&&known.TryGetValue(k,out var a)?a:null;
    internal Assay Result(int id)=>State(id)?.Ore;
    internal bool Start(int id,long utc)=>TryStart(id,utc,false);
    internal bool StartLocations(int id,long utc)=>State(id)?.NeedsLocations==true&&TryStart(id,utc,true);
    internal void UnsupportedLocations(int id){
        if(State(id) is not {NeedsLocations:true} a)return;
        known[positions[id]]=a with {Ore=a.Ore with {DetectorUnavailable=true}};
        dirty=true;
    }
    internal void FinishLocations(int id,Deposit[] sites,string[] signals){
        if(State(id) is not {NeedsLocations:true} a||signals==null)return;
        // Preserve the assay, baselines and mining history. Only add detector data.
        known[positions[id]]=a with {Ore=a.Ore with {Detected=signals},Sites=sites,
            Located=sites is {Length:>0}?DateTimeOffset.UtcNow.ToUnixTimeMilliseconds():null};
        dirty=true;
    }
    internal bool TryStart(int id,long utc,bool manual){
        var a=State(id);
        if(!Ready||a==null||a.Complete&&!manual||utc<a.Due)return false;
        known[positions[id]]=a with {Started=utc};dirty=true;
        return true;
    }
    internal void Signal(int id,string name){
        if(State(id) is not {} a||a.Signals?.Contains(name)==true)return;
        known[positions[id]]=a with {Signals=(a.Signals??Array.Empty<string>()).Append(name).ToArray()};
        dirty=true;
    }
    internal void MarkRegion(int id,Keen.VRage.Library.Mathematics.BoundingBoxI box){
        if(State(id) is not {Regions:{} rows} a||!rows.Any(r=>FieldSurvey.Intersects(r,box)))return;
        known[positions[id]]=a with {Regions=rows.Select(r=>FieldSurvey.Intersects(r,box)?r with {Dirty=true}:r).ToArray(),
            Signals=null,Changed=true,Edited=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()};
        dirty=true;
    }
    internal void MarkChanged(int id){
        if(State(id) is {} a){
            known[positions[id]]=a with {Changed=true,Edited=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()};dirty=true;
        }
    }
    // Coordinates are independently useful even when drilling invalidates volume.
    internal void RememberSites(int id,Deposit[] sites,string[] signals){
        if(sites is not {Length:>0}||State(id) is not {} a)return;
        known[positions[id]]=a with {Sites=sites,Signals=signals,Located=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()};
        dirty=true;
    }
    internal void FinishSurvey(int id,Assay ore,Deposit[] sites,bool edited){
        if(!edited){SaveSurvey(id,ore,sites);return;}
        RememberSites(id,sites,ore.Detected);
        if(State(id) is {} a){
            known[positions[id]]=a with {Ore=a.Ore??ore,Changed=true};dirty=true;
        }
    }
    static double? Baseline(Observation a)=>a.Ore?.InitialVolume??
        a.Previous?.LastOrDefault(p=>p.Volume!=null)?.Volume??(!a.Changed||a.Previous!=null?a.Ore?.Volume:null);
    static Row[] Original(Assay old,Assay current){
        var first=new Dictionary<string,decimal>();
        if(old?.OriginalOres!=null)foreach(var m in old.OriginalOres)first[m.Name]=m.Value;
        foreach(var assay in new[]{old,current}){
            if(assay?.Volume is not >0||assay.Materials==null)continue;
            foreach(var m in assay.Materials)
                if(m.Value>0)first.TryAdd(m.Name,(decimal)assay.Volume.Value*m.Value/100);
        }
        return first.Select(p=>new Row(p.Key,p.Value)).ToArray();
    }
    internal Dictionary<int,Deposit[]> Deposits(){
        var sites=new Dictionary<int,Deposit[]>();
        foreach(var (k,a) in known)
            if(a.Complete&&a.Sites is {Length:>0}&&numbers.TryGetValue(k,out int id))sites[id]=a.Sites;
        return sites;
    }
    internal void SetResult(int id,Assay ore)=>SaveSurvey(id,ore,null);
    internal void SaveSurvey(int id,Assay ore,Deposit[] sites){
        if(positions.TryGetValue(id,out var k)&&known.TryGetValue(k,out var a)){
            var previous=a.Previous;
            if(ore!=null)ore=ore with {InitialVolume=Baseline(a)??ore.Volume,OriginalOres=Original(a.Ore,ore)};
            if(ore!=null&&a.Ore!=null&&a.Ore.Time<ore.Time){
                previous=(previous??Array.Empty<PastSurvey>()).Prepend(new PastSurvey(a.Ore.Time,a.Ore.Volume)).Take(8).ToArray();
            }
            known[k]=a with {Ore=ore,Sites=sites,Changed=false,Signals=null,Previous=previous,Located=sites?.Length>0?ore?.Time:null};dirty=true;
        }
    }
    internal void AddMissing(List<Body> bodies,ref int serial){
        foreach(var pair in known){
            if(live.Contains(pair.Key))continue;
            var a=pair.Value;
            int id=Number(pair.Key,ref serial);
            bodies.Add(a.Describe(new(id,"asteroid","Астероид "+id,a.X,a.Y,a.Z,a.Radius,LastSeen:a.Seen,Source:"archive")));
        }
    }
    // Called after recording all current sightings and before AddMissing.
    // Retire the number too: a later sighting must not reuse this card.
    internal bool TryForget(int id,long lastSeen){
        if(!Ready||!Persistent||!positions.TryGetValue(id,out var key)||live.Contains(key)||
           !known.TryGetValue(key,out var row)||row.Seen!=lastSeen)return false;
        known.Remove(key);numbers.Remove(key);positions.Remove(id);
        dirty=true;
        return true;
    }
    internal Task<string> Flush(long now,bool force=false){
        if(lastWrite is {IsCompletedSuccessfully:true}){
            dirty|=lastWrite.Result!=null;
            lastWrite=null;
        }
        if(file==null||(!dirty&&!(seenChanged&&(force||now>=nextSeenWrite)))||
            (!force&&(now<nextWrite||!tail.IsCompleted)))return Task.FromResult<string>(null);
        var path=file;
        var batch=known.Values.ToArray();
        var pendingLoad=load;
        dirty=seenChanged=false;nextWrite=now+15000;nextSeenWrite=now+120000;
        var write=tail.ContinueWith(_=>{
            try{
                // On a very short session the reader can still be outstanding at Close.
                var rows=pendingLoad==null?batch:pendingLoad.GetAwaiter().GetResult().Concat(batch)
                    .GroupBy(Key).Select(g=>g.Aggregate((prior,current)=>Merge(current,prior))).ToArray();
                Directory.CreateDirectory(directory);
                string tmp=path+".tmp";
                using(var stream=File.Create(tmp))JsonSerializer.Serialize(stream,rows);
                File.Move(tmp,path,true);
                return (string)null;
            }catch(Exception ex){
                log("Archive write: "+ex.Message);
                return "Изменение применено в памяти, но сохранить архив на диск не удалось.";
            }
        },TaskScheduler.Default);
        tail=lastWrite=write;
        return write;
    }
    internal void Close(){
        Flush(0,true);file=failed=null;load=null;
        known.Clear();positions.Clear();numbers.Clear();live.Clear();nextWrite=nextSeenWrite=0;
        dirty=seenChanged=false;lastWrite=null;
    }
    internal void Finish(){
        Close();
        try{tail.Wait(1500);}catch(AggregateException ex){log("Archive: "+ex.GetBaseException().Message);}
    }
}
