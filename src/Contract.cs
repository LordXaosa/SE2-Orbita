using System.Linq;
namespace Orbita;

// Only values cross this boundary. Published arrays are never mutated.
internal readonly record struct MapVelocity(double X,double Y,double Z);
internal record Body(int Id,string Kind,string Name,double X,double Y,double Z,double Radius,int Blocks=0,string Gps=null,
    bool? Hidden=null,double? Speed=null,bool? Armed=null,bool? Loot=null,string Relation=null,long? LastSeen=null,
    double[] Forward=null,double[] Up=null,Assay Ore=null,string Source=null,bool Piloted=false){
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MapVelocity? Velocity {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Debris {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Radar Radar {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Sighting Contact {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string Track {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Echo Echo {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SensorView[] Detectors {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? Exposure {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? SignalRadius {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? Explored {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public GridSize Size {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public AntennaView[] Antennas {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PlanetLook Look {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? Gravity {get;init;}
    // Use measured volumes only, never the size of a bounding box. Compute this
    // on the HTTP thread once per immutable survey, without exporting coordinates.
    internal Deposit[] FieldSites {get;init;}
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Deposit[],System.Collections.Generic.Dictionary<string,double[]>> volumes=new();
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public System.Collections.Generic.Dictionary<string,double[]> SiteVolumes=>FieldSites is {Length:>0}
        ?volumes.GetValue(FieldSites,static sites=>sites.Where(s=>s.Volume.HasValue)
            .GroupBy(s=>s.Name).ToDictionary(g=>g.Key,g=>g.Select(s=>s.Volume.Value).ToArray())):null;
    // The full set of boxes is sent solely for the selected rock.
    public string[] Preview {get;init;}
    public long? Discovered {get;init;}
    public long? Edited {get;init;}
    public long? Located {get;init;}
    public bool Stale {get;init;}
    public string Key {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PastSurvey[] Previous {get;init;}
}
internal sealed record PastSurvey(long Time,double? Volume);
internal sealed record Radar(double Hull,int Guns,int Operational,int Loaded,double Range,double Detector,bool Partial);
internal sealed record GridSize(double X,double Y,double Z);
internal sealed record PlanetLook(bool Moon,string Sky);
internal sealed record Deposit(string Name,double X,double Y,double Z,double Dx,double Dy,double Dz,string Gps=null){
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Dirty {get;init;}
    public double? Depth {get;init;}
    public int? DepthStep {get;init;}
    public double? Volume {get;init;}
}
internal record Assay(Row[] Materials,double Step,long Time,string Note=null){
    // Sum of sampled ore occupancy in cubic metres. Older archives lack this value.
    public double? Volume {get;init;}
    public double? InitialVolume {get;init;}
    public Row[] OriginalOres {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool MissingMaterials {get;init;}
    public string[] Detected {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool DetectorUnavailable {get;init;}
    public double? FineStep {get;init;}
    public bool Distant {get;init;}
}
internal sealed record ScanLimits(int ScanMeters=25000,int DiscoveryMeters=50000){
    internal bool Valid=>ScanMeters is >=0 and <=10000000 && DiscoveryMeters is >=0 and <=10000000
        && (DiscoveryMeters==0||DiscoveryMeters>=ScanMeters);
    internal bool Includes(double distance)=>ScanMeters>0 && distance>=0 && distance<=ScanMeters;
    internal bool Discover(double distance)=>DiscoveryMeters==0 || (distance>=0 && distance<=DiscoveryMeters);
}
internal record ScanStatus(int Id,int Progress,bool Rescan,string Phase);
internal record Row(string Name,decimal Value);
internal record Details(int Id,string Note=null,Row[] Blocks=null,Row[] Cargo=null,string[] Owners=null,int Containers=0,Row[] Materials=null,double Step=0,int Progress=100){
    public string RescanBlocked {get;init;}
    public Deposit[] Sites {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool DetectorSurvey {get;init;}
    internal System.Lazy<OreGrid> SurveyGrid {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public long GridVersion {get;init;}
    public Telemetry Systems {get;init;}
}
internal record SurveyStats(int Id,long? FirstSignalMs,long TotalMs,int Sectors,int Sites,int TilesRead,int TilesReused,double SampleWorkMs,double MaxSliceMs);
internal record Snapshot(string World,string Status,Body[] Bodies,Details Detail=null,int Omitted=0,long Time=0,bool? GpsReady=null,int Scanned=0,int ScanTotal=0,bool Archived=false,ScanStatus Scan=null,Details[] Members=null,ScanLimits Limits=null,MapMode Mode=null,SurveyStats LastSurvey=null){
    public string Culture {get;init;}
    public string WorldKey {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MapChanges Changes {get;init;}
    public string SessionKey {get;init;}
    public long GameMs {get;init;}
    public int LocationsPending {get;init;}
    public string[] LocatedOres {get;init;}
    public Notebook Journal {get;init;}
    public System.Collections.Generic.Dictionary<int,Telemetry> Fleet {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    internal System.Collections.Generic.Dictionary<int,Details> Cards {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    internal System.Collections.Generic.Dictionary<int,Deposit[]> Deposits {get;init;}
}

internal interface IWorldSource
{
    // Called on the host's update thread. Return null to retain the previous snapshot.
    // A negative ID requests a lightweight pass over asteroid positions only.
    Snapshot Poll(ViewRequest requests,long now);
    void Reset();
}
