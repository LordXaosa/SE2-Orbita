using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Orbita;

// Server grid IDs start at zero. A map number and a terminal selection GUID
// are both transient and must never be used in this key.
internal readonly record struct AntennaAddress(int GridId,int X,int Y,int Z,Guid Definition){
    internal bool Valid=>GridId>=0&&Definition!=Guid.Empty;
}

internal sealed class AntennaStore {
    sealed record Entry(AntennaAddress Block,AntennaSettings Settings);
    sealed record Document(int Version,Guid World,Entry[] Antennas);
    static readonly JsonSerializerOptions Json=new(){WriteIndented=true,RespectRequiredConstructorParameters=true};
    static readonly object Gate=new();
    readonly Dictionary<AntennaAddress,AntennaSettings> rows=new();
    readonly byte[] bytes;
    readonly string file;
    internal readonly Guid World;
    internal AntennaSettings Get(AntennaAddress key)=>rows.GetValueOrDefault(key);

    AntennaStore(string file,Guid world,byte[] bytes){
        this.file=file;World=world;this.bytes=bytes;
        if(bytes==null)return;
        var doc=JsonSerializer.Deserialize<Document>(bytes,Json);
        if(doc?.Version!=1||doc.World!=world||doc.Antennas==null)
            throw new InvalidDataException("Unknown antenna file or world");
        foreach(var e in doc.Antennas)
            if(e==null||!e.Block.Valid||e.Settings?.Valid(50)!=true||!rows.TryAdd(e.Block,e.Settings))
                throw new InvalidDataException("Invalid or duplicate antenna entry");
    }
    internal static AntennaStore Open(string directory,Guid world){
        if(world==Guid.Empty)throw new ArgumentException("Missing world ID");
        string path=Path.Combine(directory,world.ToString("N")+".json");
        lock(Gate)return new(path,world,File.Exists(path)?File.ReadAllBytes(path):null);
    }
    // Start on a worker. Only publish the verified snapshot after replacement.
    // A failed migration leaves the terminal name as an independent retry source.
    internal AntennaStore Save(Dictionary<AntennaAddress,AntennaSettings> changes){
        var data=new Dictionary<AntennaAddress,AntennaSettings>(rows);
        foreach(var (key,value) in changes){
            if(!key.Valid||value?.Valid(50)!=true)throw new InvalidDataException("Invalid antenna setting");
            // Keep an explicit reset so loading an older save cannot revive a tag.
            data[key]=value;
        }
        var payload=JsonSerializer.SerializeToUtf8Bytes(
            new Document(1,World,data.Select(p=>new Entry(p.Key,p.Value)).ToArray()),Json);
        lock(Gate){
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            if(bytes==null?File.Exists(file):!File.ReadAllBytes(file).AsSpan().SequenceEqual(bytes))
                throw new IOException("Antenna file changed outside the current session");
            string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    stream.Write(payload);stream.Flush(true);
                }
                File.Move(temp,file,bytes!=null);
                var actual=File.ReadAllBytes(file);
                if(!actual.AsSpan().SequenceEqual(payload))throw new IOException("Antenna verification failed");
                return new(file,World,actual);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
    // If a save still has a legacy suffix, a prior committed edit wins. Only
    // return the clean name for an address actually present in the world file.
    internal AntennaSettings Resolve(AntennaAddress key,int max,string raw,
        Dictionary<AntennaAddress,AntennaSettings> imports,out string clean){
        clean=null;
        var old=AntennaSettings.Legacy(raw,max,out var original);
        if(Get(key) is {} saved){
            if(old!=null&&saved.Valid(max))clean=original;
            return saved;
        }
        if(old!=null&&key.Valid)imports[key]=old;
        return old??AntennaSettings.Normal;
    }
}
