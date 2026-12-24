using System;
using System.Globalization;

namespace Orbita;

internal sealed record AntennaSettings(string Mode,int Km,bool Quiet){
    internal static readonly AntennaSettings Normal=new("radio",0,false);
    internal bool Valid(int max)=>Mode switch{
        "radio"=>Km==0,
        "passive" or "active" or "jam"=>Km>=1&&Km<=max,
        _=>false
    };
    // 1.17.0 import only. Preserve whitespace and unrelated text verbatim.
    internal static AntennaSettings Legacy(string name,int max,out string original){
        original=name??"";
        int pos=original.LastIndexOf("[ORB:",StringComparison.OrdinalIgnoreCase);
        if(pos<0||pos>0&&original[pos-1]!=' '||!original.EndsWith(']')||original.Length-pos>12)return null;
        string text=original[(pos+5)..^1].ToUpperInvariant();
        bool quiet=text.EndsWith('Q');
        if(quiet)text=text[..^1];
        AntennaSettings result;
        if(text.Length==0&&quiet)result=new("radio",0,true);
        else if(text.Length is 2 or 3&&text[0] is 'A' or 'P' or 'J'&&
                int.TryParse(text.AsSpan(1),NumberStyles.None,CultureInfo.InvariantCulture,out int km))
            result=new(text[0]=='A'?"active":text[0]=='J'?"jam":"passive",km,quiet);
        else return null;
        if(!result.Valid(max))return null;
        original=original[..Math.Max(0,pos-1)];
        return result;
    }
    internal int Extra(int max){
        if(Mode=="radio")return 0;
        if(!Valid(max))throw new ArgumentOutOfRangeException(nameof(Km));
        // Additional kW. At full range the two vanilla models demand
        // 250 kW / 5 MW in active mode and 65 / 1150 kW in passive mode.
        (int low,int high)=(Mode,max) switch{
            ("jam",50)=>(150,6850),("jam",25)=>(60,2040),("jam",_)=>(15,335),
            ("active",50)=>(100,4850),("active",25)=>(40,1450),("active",_)=>(10,235),
            (_,50)=>(20,1000),(_,25)=>(10,300),_=>(2,50)
        };
        double t=(Km-1d)/(max-1);
        return low+(int)Math.Round((high-low)*t*t,MidpointRounding.AwayFromZero);
    }
}
internal sealed record AntennaView(string Key,string Name,string Cell,AntennaSettings Settings,int MaxKm,
    double BaseKw,double? RequestedKw,double? FlowKw,int ExtraKw,double BroadcastMeters,string Status,bool Ready,string Error,
    double X,double Y,double Z){
    public bool? Uplink {get;init;}
    public AntennaSweep Sweep {get;init;}
    public bool Emitting=>Ready&&(Settings.Mode is "active" or "jam"||BroadcastMeters>0);
    internal bool Scanning=>Ready&&Settings.Mode is "active" or "passive";
    internal bool Detects(double x,double y,double z,double size,double noise=0)=>
        Detects(x,y,z,size,noise,out _);
    internal bool Detects(double x,double y,double z,double size,double noise,out bool identifies){
        identifies=false;
        if(!Scanning)return false;
        bool active=Settings.Mode=="active";
        double metres=Settings.Km*1000d;
        double radius=Spectrum.Range(metres,active,size,noise);
        double d2=(X-x)*(X-x)+(Y-y)*(Y-y)+(Z-z)*(Z-z);
        bool detected=d2<=radius*radius;
        double limit=Math.Max(RadarNetwork.Personal,metres/2);
        identifies=detected&&active&&d2<=limit*limit;
        return detected;
    }
}
internal sealed record AntennaSweep(int Total,long Time);
internal sealed record TerminalPick(Guid EntityGuid);
internal sealed record TerminalReading(TerminalPick Pick,string SessionKey,int Id,AntennaView View,long Updated,bool OtherBroadcast);
internal sealed record AntennaRequest(string SessionKey,int Id,string Key,AntennaSettings Settings){
    public long? Revision {get;init;}
    // Only the in-process terminal can attach the live selection token.
    [System.Text.Json.Serialization.JsonIgnore]
    internal TerminalPick Pick {get;init;}
    internal bool Valid(string session)=>!string.IsNullOrEmpty(session)&&session==SessionKey&&Id>0&&
        Guid.TryParseExact(Key,"N",out _)&&Settings?.Valid(50)==true;
}
