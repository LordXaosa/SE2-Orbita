using System;
using System.Linq;
using System.Threading.Tasks;
using Keen.Game2.Client.GameSystems.GPS;
using Keen.Game2.Simulation.GameSystems.GPS;
using Keen.VRage.Core;
using Keen.VRage.Core.Platform;
using Keen.VRage.DCS.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Library.Definitions;

namespace Orbita;

// Resolve only a published card or one of its measured deposits. Never use
// arbitrary text, coordinates or player identities supplied by the browser.
internal sealed record GpsRequest(int Id,string SessionKey,string WorldKey,string Action,string Site=null){
    internal bool Matches(string session,string world)=>Id>0&&!string.IsNullOrEmpty(session)&&
        SessionKey==session&&WorldKey==world&&Action is "copy" or "add";
    internal GpsJob Resolve(Snapshot state,bool allowed){
        if(!Matches(state.SessionKey,state.WorldKey)||state.Time<=0||
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-state.Time>7000)return null;
        var body=state.Bodies.FirstOrDefault(b=>b.Id==Id);
        if(body==null||Action=="add"&&(!allowed||state.GpsReady!=true||body.Kind=="gps"))return null;
        string text=body.Gps;
        if(Site!=null){
            if(body.Kind!="asteroid"||state.Cards==null||!state.Cards.TryGetValue(Id,out var card))return null;
            if(Site.StartsWith("surface/",StringComparison.Ordinal)){
                if(Action!="add"||body.Stale||body.Ore==null||card.SurveyGrid?.Value.Surface is not {} points)return null;
                var parts=Site.Split('/');
                if(parts.Length!=3||!long.TryParse(parts[1],out long version)||version!=card.GridVersion||
                   !int.TryParse(parts[2],out int index)||(uint)index>=(uint)points.Length)return null;
                return new GpsJob(this,null){Entry=points[index]};
            }
            text=card.Sites?.FirstOrDefault(s=>s.Gps==Site)?.Gps;
        }
        return string.IsNullOrWhiteSpace(text)?null:new GpsJob(this,text);
    }
}
internal sealed record CreatedGps(string Name,double X,double Y,double Z);
internal sealed record GpsJob(GpsRequest Request,string Text){
    internal RockPoint Entry {get;init;}
    internal CreatedGps Created {get;set;}
}

internal static class MapGps{
    internal static async Task<string> Execute(GpsJob job,Session client,GPSMarkersData personal){
        try{
            string text=job.Entry is {} point?Se2Source.Gps("Drill "+job.Request.Id,new(point.X,point.Y,point.Z)):job.Text;
            var cfg=DefinitionManager.Instance.GetConfiguration<GPSMarkersConfiguration>();
            if(!GPSMarkerHelpers.TryParseGPSMarker(text,cfg,out var p))
                return "SE2 не распознала формат GPS. Обновите карточку.";
            if(job.Request.Action=="copy"){
                var clipboard=VRageCore.Instance.Engine.Single<IPlatformWindows>();
                await clipboard.SetClipboardTextAsync(job.Text);
                // Compare locally only. Never send clipboard contents to the web server.
                var actual=await clipboard.GetClipboardTextAsync();
                return actual==job.Text?null:"SE2 не подтвердила содержимое буфера обмена.";
            }
            if(client==null||client.IsUnloading||personal==null)
                return "Личные GPS пока недоступны.";
            foreach(var m in personal.GPSMarkers){
                if(m==null||m.GPSMarkerType!=cfg.PlayerMadeMarkerType||m.Name!=p.Name)continue;
                var v=m.Position;
                if(Math.Round(v.X)==p.Position.X&&Math.Round(v.Y)==p.Position.Y&&Math.Round(v.Z)==p.Position.Z)
                    return m.Hidden?"Такая метка уже есть в скрытых GPS.":"Такая метка уже есть в ваших GPS.";
            }
            // Same client-side NetworkStory as the game's AddFromClipboard.
            await GPSMarkersData.AddMarker(client,p);
            job.Created=new(p.Name,p.Position.X,p.Position.Y,p.Position.Z);
            return null;
        }catch(Exception ex){
            MapPlugin.Log("GPS "+job.Request.Action+": "+ex);
            return job.Request.Action=="copy"?"Ошибка буфера обмена SE2.":"Игра не подтвердила создание GPS. Проверьте список меток.";
        }
    }
}
