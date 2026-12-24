using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Orbita;

internal sealed record Tag(string Id,string Name,string Color);
internal sealed record Memo(string Name,string Note,string[] Tags,long Updated);
internal sealed record Notebook(string World,long Version,Tag[] Tags,Dictionary<string,Memo> Entries);

// Runs on HTTP workers, never on the update thread. The filename always comes
// from the active game save, not from the submitted document.
internal sealed class Journal(string directory){
    internal const int MaxBytes=4*1024*1024;
    readonly object gate=new();
    Notebook current;
    static readonly JsonSerializerOptions json=new(JsonSerializerDefaults.Web);
    string PathFor(string key){
        if(string.IsNullOrWhiteSpace(key)||key.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-'))throw new InvalidDataException();
        return Path.Combine(directory,key+".json");
    }
    static bool Valid(Notebook book){
        if(book?.Tags==null||book.Entries==null||book.Tags.Length>500)return false;
        var ids=new HashSet<string>();
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var t in book.Tags){
            if(t?.Id is not {Length:>0 and <=64}||!t.Id.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-')||!ids.Add(t.Id)
                ||string.IsNullOrWhiteSpace(t.Name)||t.Name.Length>60||!names.Add(t.Name.Trim())
                ||t.Color is not {Length:7}||t.Color[0]!='#'||!t.Color.Skip(1).All(Uri.IsHexDigit))return false;
        }
        foreach(var (key,m) in book.Entries){
            if(key.Length is 0 or >512||m?.Name is not {Length:>0 and <=256}||m.Note is not {Length:<=4000}
                ||m.Tags==null||m.Tags.Any(id=>!ids.Contains(id))||m.Tags.Distinct().Count()!=m.Tags.Length)return false;
        }
        return true;
    }
    internal Notebook Read(string key){
        if(key==null||directory==null)return null;
        lock(gate){
            if(current?.World==key)return current;
            string path=PathFor(key);
            if(!File.Exists(path))return current=new(key,0,Array.Empty<Tag>(),new());
            var book=JsonSerializer.Deserialize<Notebook>(File.ReadAllBytes(path),json);
            if(!Valid(book)||book.World!=key)throw new InvalidDataException("Invalid journal");
            return current=book;
        }
    }
    internal string Save(string key,byte[] bytes){
        if(key==null||directory==null)return "409 Conflict";
        if(bytes.Length>MaxBytes)return "413 Payload Too Large";
        Notebook book;
        try{book=JsonSerializer.Deserialize<Notebook>(bytes,json);}
        catch(JsonException){return "400 Bad Request";}
        if(!Valid(book))return "400 Bad Request";
        lock(gate){
            if(book.World!=key||book.Version!=Read(key).Version)return "409 Conflict";
            var updated=book with {Version=book.Version+1};
            var data=JsonSerializer.SerializeToUtf8Bytes(updated,json);
            if(data.Length>MaxBytes)return "413 Payload Too Large";
            Directory.CreateDirectory(directory);
            string path=PathFor(key);
            File.WriteAllBytes(path+".tmp",data);
            File.Move(path+".tmp",path,true);
            current=updated;
            return "204 No Content";
        }
    }
}
