using System;
using System.Collections;
using System.Reflection;
using Keen.Game2.Simulation.GameSystems.Antennas;
using Keen.Game2.Simulation.GameSystems.GPS;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.ResourceDistribution.Resources;
using Keen.VRage.Library.Memory;

namespace Orbita;

// An antenna and its electricity consumer share their definitions with other
// blocks. Replace only the component's reference, never edit a shared asset.
internal sealed class AntennaHardware(PowerableBlockComponent block,AntennaComponent radio) {
    const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
    static readonly MethodInfo copy=typeof(object).GetMethod("MemberwiseClone",Fields);
    static readonly FieldInfo powerField=typeof(PowerableBlockComponent).GetField("Definition",Fields);
    static readonly FieldInfo radioField=typeof(AntennaComponent).GetField("Definition",Fields);
    static readonly FieldInfo markers=typeof(AntennaMarkersSessionComponent).GetField("_markers",Fields);
    static readonly PropertyInfo demand=typeof(PowerableBlockDefinition).GetProperty("ConsumedResource",Fields);
    static readonly PropertyInfo range=typeof(AntennaDefinition).GetProperty("MaxBroadcastRange",Fields);
    readonly PowerableBlockDefinition standard=block.Definition;
    readonly AntennaDefinition broadcast=radio.Definition;
    PowerableBlockDefinition applied;
    AntennaDefinition silent;
    GPSMarker hidden;
    int extra;
    internal double BaseKw=>(double)standard.ConsumedResource.Value.Amount;
    internal double Range=>broadcast.MaxBroadcastRange;
    internal bool Quiet=>silent!=null;
    internal static GPSMarker Marker(AntennaMarkersSessionComponent service,AntennaComponent antenna){
        if(service==null||markers?.GetValue(service) is not {} data)return null;
        var map=data.GetType().GetProperty("AntennaToMarker")?.GetValue(data) as IDictionary;
        return map?[antenna] as GPSMarker;
    }
    internal (double? Requested,double? Received) Meter(){
        var values=new Buffer<ResourceNodeData>(1,Allocator.Pool,"Orbita.Antenna");
        try{
            ((IResourceNode)block).GetResources(values.GetReference());
            foreach(var item in values.ReadOnlyData)if(item.IsConsumer&&item.Resource==standard.ConsumedResource.Value.Type)
                return ((double)item.CurrentMax,(double)item.Current);
            return (null,null);
        }finally{values.Dispose();}
    }
    // Split out the reference swap so the real SE2 calculation can also
    // be exercised on an isolated pair of components without a live scene.
    internal bool SetDemand(int kw){
        if(!ReferenceEquals(block.Definition,applied??standard))throw new InvalidOperationException("Power definition changed");
        if(extra==kw)return false;
        PowerableBlockDefinition next=null;
        if(kw>0){
            var unit=standard.ConsumedResource.Value;
            unit.Amount+=kw;
            next=(PowerableBlockDefinition)copy.Invoke(standard,null);
            demand.SetValue(next,unit);
        }
        powerField.SetValue(block,next??standard);
        applied=next;extra=kw;
        return true;
    }
    internal void SetBroadcast(bool quiet,GPSMarker marker){
        if(quiet==false&&silent==null)return;
        if(!ReferenceEquals(radio.Definition,silent??broadcast))throw new InvalidOperationException("Radio definition changed");
        if(quiet){
            if(marker==null)throw new InvalidOperationException("Antenna HUD marker unavailable");
            if(silent==null){
                var next=(AntennaDefinition)copy.Invoke(broadcast,null);
                range.SetValue(next,0f);
                radioField.SetValue(radio,next);
                silent=next;
            }
            hidden=marker;
            if(!marker.Hidden)marker.Hidden=true;
        }else{
            radioField.SetValue(radio,broadcast);
            silent=null;
            if(hidden!=null)hidden.Hidden=!block.Working;
            hidden=null;
        }
    }
    internal void Apply(int kw,bool quiet,GPSMarker marker){
        if(quiet&&marker==null)throw new InvalidOperationException("Antenna HUD marker unavailable");
        if(SetDemand(kw))block.UpdateConsumedResource();
        SetBroadcast(quiet,marker);
    }
    internal void Restore(){
        try{
            if(silent!=null&&ReferenceEquals(radio.Definition,silent))SetBroadcast(false,null);
        }finally{
            if(applied!=null&&ReferenceEquals(block.Definition,applied)&&SetDemand(0))block.UpdateConsumedResource();
        }
    }
}
