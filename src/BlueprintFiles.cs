using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace Orbita;

internal record BlueprintFile(string Name,string Directory,int Count);
internal record Requirement(Goods Item,decimal Amount);
internal record Bill(int Blocks,int Unknown,Requirement[] Items);
internal static class BlueprintFiles {
    static bool Regular(FileSystemInfo f)=>f.Exists&&!f.Attributes.HasFlag(FileAttributes.ReparsePoint);
    internal static BlueprintFile[] ListLocal(){
        var root=new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceEngineers2","AppData","Blueprints"));
        if(!Regular(root))return [];
        var entries=new List<BlueprintFile>();
        foreach(var dir in root.EnumerateDirectories()){
            try{
                if(!Regular(dir)||!Regular(new FileInfo(Path.Combine(dir.FullName,"grid.json.vrb"))))continue;
                var meta=new FileInfo(Path.Combine(dir.FullName,".container-info"));
                int count=0;
                if(Regular(meta)&&meta.Length<=1048576){
                    using var document=JsonDocument.Parse(File.ReadAllText(meta.FullName));
                    if(document.RootElement.TryGetProperty("$Value",out var value)&&value.TryGetProperty("Meta",out var m)
                        &&m.TryGetProperty("BlockCount",out var n))n.TryGetInt32(out count);
                }
                entries.Add(new(dir.Name,dir.FullName,count));
            }catch(JsonException){}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return entries.OrderBy(e=>e.Name).ToArray();
    }

    // SE2 4.1 VRB, payload 132. Recognise a composite by its entity tag,
    // component count and leading transform component. Reconcile with F10.
    internal static Dictionary<Guid,int> Read(BlueprintFile file){
        var info=new FileInfo(Path.Combine(file.Directory,"grid.json.vrb"));
        if(!Regular(info.Directory)||!Regular(info)||file.Count<=0)throw new InvalidDataException();
        using var input=info.OpenRead();
        Span<byte> header=stackalloc byte[192];
        input.ReadExactly(header);
        long offset=BitConverter.ToInt64(header[132..]),size=BitConverter.ToInt64(header[148..]),
            raw=BitConverter.ToInt64(header[156..]);
        if(offset<192||size<=0||size>67108864||offset>input.Length-size||raw<=0||raw>134217728)
            throw new InvalidDataException();
        input.Position=offset;
        var bytes=new byte[(int)raw];
        using(var br=new BrotliStream(input,CompressionMode.Decompress,true)){
            br.ReadExactly(bytes);
            if(br.ReadByte()!=-1)throw new InvalidDataException();
        }
        var counts=new Dictionary<Guid,int>();
        var transform=new Guid("b7bf405c-71aa-46a1-a5ec-4c690f2ab7e3").ToByteArray();
        var span=bytes.AsSpan();
        for(int i=0;i<=bytes.Length-37;i++){
            if(span[i]!=0x81||span[i+17]!=0||span[i+18]==0||span[i+20]!=0||
                !span.Slice(i+21,16).SequenceEqual(transform))continue;
            var id=new Guid(span.Slice(i+1,16));
            counts[id]=counts.GetValueOrDefault(id)+1;
            i+=36;
        }
        if(counts.Values.Sum()!=file.Count)throw new InvalidDataException();
        return counts;
    }
    internal static Bill Total(Dictionary<Guid,int> counts,Dictionary<Guid,Requirement[]> recipes){
        int unknown=0;
        var items=new Dictionary<Guid,Requirement>();
        foreach(var (id,n) in counts){
            if(!recipes.TryGetValue(id,out var recipe)||recipe.Length==0){unknown+=n;continue;}
            foreach(var r in recipe){
                var key=r.Item.Id;
                items[key]=new(r.Item,(items.GetValueOrDefault(key)?.Amount??0)+n*r.Amount);
            }
        }
        return new(counts.Values.Sum(),unknown,items.Values.OrderBy(r=>r.Item.Name).ToArray());
    }
}
