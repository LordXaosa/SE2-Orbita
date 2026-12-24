using System;
using System.Reflection;
using Keen.Game2.Simulation.GameSystems.Antennas;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Movement;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production.ItemConverters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Water;
using Keen.Game2.Simulation.GameSystems.ProjectileSystems;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Detectors;
using Keen.Game2.Simulation.WorldObjects.Weapons;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Voxels.Components;

namespace Orbita;

internal sealed class RadarReader {
    static readonly FieldInfo weapon=typeof(ProjectileWeaponBaseComponent).GetField("_definition",BindingFlags.NonPublic|BindingFlags.Instance);
    int guns,working,loaded;
    double range,detector,radius2;
    BoundingBoxI bounds;
    bool bounded;
    internal GridSize Size(){
        if(!bounded)return null;
        var cells=bounds.Max-bounds.Min+Vector3I.One;
        return new(cells.X*.25,cells.Y*.25,cells.Z*.25);
    }
    bool missing,transmitter,engine,power;
    // Equivalent extra metres of passive signature. Sampled during the existing
    // incremental block traversal, without exporting a hidden target's equipment.
    internal bool Transmitting=>transmitter;
    internal double Signature=>(engine?12:0)+(power?8:0);
    internal void Reset(){
        guns=working=loaded=0;
        range=detector=radius2=0;
        transmitter=engine=power=false;
        missing=false;
        bounded=false;
    }
    internal void Block(CubeBlockComponent b){
        var a=b.AABB;
        if(!bounded){bounds=a;bounded=true;}
        else{bounds.Include(a.Min);bounds.Include(a.Max);}
        static double M(int l,int h)=>Math.Max(Math.Abs((double)l),Math.Abs((double)h+1));
        double x=M(a.Min.X,a.Max.X),y=M(a.Min.Y,a.Max.Y),z=M(a.Min.Z,a.Max.Z);
        radius2=Math.Max(radius2,x*x+y*y+z*z);
    }
    internal void Component(Component component,CubeBlockComponent b){
        try{
            if(component is OreDetectorComponent ore&&float.IsFinite(ore.Range))detector=Math.Max(detector,ore.Range);
            if(component is OreDetectorBlockServerComponent block&&block.Detector is {} sensor&&float.IsFinite(sensor.Range))
                detector=Math.Max(detector,sensor.Range);
            if(b is FunctionalBlockComponent {Working:true}){
                if(component is AntennaComponent radio&&radio.Definition.MaxBroadcastRange>0)transmitter=true;
                if(component is ThrusterComponent)engine=true;
                if(component is SolarGeneratorComponent or WindTurbineComponent or WaterTurbineComponent or ItemToResourceConverterComponent)power=true;
            }
            if(component is not ProjectileWeaponBaseComponent gun)return;
            guns++;
            if(b is FunctionalBlockComponent {Working:true})working++;
            if(gun.Entity.Data.TryGet<ProjectileWeaponBaseComponent.ProjectileWeaponData>(out var state)
                &&(state.HasUnlimitedAmmo||state.Ammo>0))loaded++;
            double r=gun.LoadedProjectile?.Range??0;
            if(!(r>0)&&weapon?.GetValue(gun) is ProjectileWeaponBaseDefinition def){
                var ammo=DefinitionManager.Instance.GetConfiguration<AmmoDefinitionsConfiguration>().AmmoTypes;
                foreach(var item in def.AmmoTypes)
                    if(ammo.TryGetValue(item,out var kind))r=Math.Max(r,def.GetProjectile(kind)?.Range??0);
            }
            if(r>0&&double.IsFinite(r))range=Math.Max(range,r);
            else missing=true;
        }catch(Exception){missing=true;}
    }
    internal Radar Finish(bool partial)=>new(Math.Sqrt(radius2)*.25,guns,working,loaded,range,detector,partial||missing);
}
