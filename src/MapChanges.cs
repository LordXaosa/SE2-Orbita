using System;
using System.Collections.Generic;
using System.Linq;

namespace Orbita;

internal sealed record MapChanges(string Cursor,string Since,int[] Removed);

// The HTTP worker keeps a short, shared history, never one copy per browser.
// A missing cursor or world change always returns a self-contained map.
internal sealed class MapHistory {
    sealed class Frame(Snapshot snapshot){
        internal readonly Body[] Bodies=snapshot.Bodies;
        internal readonly string Cursor=Guid.NewGuid().ToString("N");
        internal readonly Dictionary<int,Body> ById=snapshot.Bodies.ToDictionary(b=>b.Id);
    }
    readonly List<Frame> frames=new();
    string session,world;
    long? revision;
    static bool Same(Body b,Body old){
        if(b==old)return true;
        if(b.Kind is not ("grid" or "building" or "ship"))return false;
        return b.Forward.AsSpan().SequenceEqual(old.Forward)&&b.Up.AsSpan().SequenceEqual(old.Up)
            && (b with {Forward=old.Forward,Up=old.Up})==old;
    }
    internal Snapshot Encode(Snapshot state,string cursor){
        if(cursor==null||string.IsNullOrEmpty(state.SessionKey))return state;
        Frame before,after;
        lock(frames){
            if(session!=state.SessionKey||world!=state.WorldKey||revision!=state.Mode?.Revision){
                revision=state.Mode?.Revision;
                frames.Clear();session=state.SessionKey;world=state.WorldKey;
            }
            before=frames.Find(f=>f.Cursor==cursor);
            after=frames.Find(f=>ReferenceEquals(f.Bodies,state.Bodies));
            if(after==null){
                after=new Frame(state);
                frames.Add(after);
                if(frames.Count>6)frames.RemoveAt(0);
            }
        }
        if(before==null)return state with {Changes=new(after.Cursor,null,Array.Empty<int>())};
        if(before==after)return state with {Bodies=Array.Empty<Body>(),Changes=new(after.Cursor,cursor,Array.Empty<int>())};
        var changed=new List<Body>();
        foreach(var b in after.Bodies){
            if(!before.ById.TryGetValue(b.Id,out var old)||!Same(b,old))changed.Add(b);
        }
        var removed=before.ById.Keys.Where(id=>!after.ById.ContainsKey(id)).ToArray();
        return state with {Bodies=changed.ToArray(),Changes=new(after.Cursor,cursor,removed)};
    }
}
