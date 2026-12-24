namespace Orbita;

// Immutable measurements. Missing sources stay null, including unknown ammunition paths.
internal sealed record Reserve(double Value,double Capacity,double Flow,int Count);
internal sealed record PhysicalGroup(int Count,double? Mass,bool Anchored,string[] OutsideTerminal,int? TerminalOnly);
internal sealed record Telemetry(long Time,int Blocks,int Damaged,int Unfinished,double[] Size,
    double? Mass,double? EmptyMass,int? Linked,double? LinkedMass,
    double Cargo,double? Capacity,double Ice,Reserve Energy,Reserve Hydrogen,
    double? AvailableKw,double? ConsumedKw,double? GeneratedKw,double? ProducedH2,double[] Thrust,double[] Brake,
    int Weapons,int Working,int? Loaded,bool Unlimited,Row[] Reachable,bool Partial){
    public Ammunition[] Ammo {get;init;}
    public Row[] EnergySources {get;init;}
    public Reserve Oxygen {get;init;}
    public double? ProducedO2 {get;init;}
    public int? UntypedLoaded {get;init;}
    public PhysicalGroup Physical {get;init;}
}
