using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Orbita;

internal sealed class Server : IDisposable
{
    readonly TcpListener listener;
    readonly CancellationTokenSource stop=new();
    readonly SemaphoreSlim slots=new(8);
    readonly Dictionary<string,(string type,byte[] bytes)> files=new();
    internal volatile Snapshot Current=new("","Ожидание мира",Array.Empty<Body>());
    // The mode can change on an HTTP thread while the game is still capturing.
    // Never reinterpret an old frame with the privileges of another revision.
    Snapshot Frame(MapMode mode){
        var state=Current;
        return state.Mode==null||state.Mode==mode?state:
            new("","Обновление обзора",Array.Empty<Body>(),Mode:mode);
    }
    internal readonly Views Views=new();
    volatile MapHistory history=new();
    // Drop the six retained delta frames when all maps close, without waiting
    // for HTTP serializers on the game thread. A late cursor gets a full map.
    internal void Idle(){
        Current=new("","Ожидание мира",Array.Empty<Body>());
        history=new();
    }
    static bool Selection(string path,out int focus,out int[] members,out string view,out int[] watch){
        const string prefix="/api/world?focus=";
        focus=0;members=watch=Array.Empty<int>();view="";
        if(!path.StartsWith(prefix,StringComparison.Ordinal))return false;
        int pos=path.IndexOf("&view=",StringComparison.Ordinal);
        if(pos>=0){
            view=path[(pos+6)..];
            if(view.Length is <1 or >64||view.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-'))return false;
            path=path[..pos];
        }
        pos=path.IndexOf("&watch=",StringComparison.Ordinal);
        if(pos>=0){
            var targets=new HashSet<int>();
            foreach(string part in path[(pos+7)..].Split(',')){
                if(!int.TryParse(part,out int id)||id<=0||!targets.Add(id)||targets.Count>9)return false;
            }
            watch=targets.ToArray();
            path=path[..pos];
        }
        var query=path[prefix.Length..].Split("&members=",StringSplitOptions.None);
        if(query.Length>2||!int.TryParse(query[0],out focus)||focus<0)return false;
        if(query.Length==1)return true;
        if(focus!=0)return false;
        var set=new HashSet<int>();
        foreach(string part in query[1].Split(',')){
            if(!int.TryParse(part,out int id)||id<=0)return false;
            set.Add(id);
        }
        members=set.ToArray();
        return true;
    }
    long last;
    internal bool Active => Environment.TickCount64-Interlocked.Read(ref last)<6000;
    readonly int port;
    internal readonly MapAccess Access=new();
    readonly string settings;
    readonly Journal journal;
    readonly object settingsLock=new();
    internal Server(int port):this(port,null){}
    internal Server(int port,string settings) {
        this.settings=settings;
        journal=new Journal(settings==null?null:Path.Combine(Path.GetDirectoryName(settings),"Journal"));
        if(settings!=null && File.Exists(settings)){
            try{
                var saved=JsonSerializer.Deserialize<ScanProfiles>(File.ReadAllBytes(settings),Json);
                if(saved?.Valid==true)Access.Profiles=saved;
            }catch(Exception ex){MapPlugin.Log("Reading survey settings: "+ex.Message);}
        }
        this.port=port;
        Interlocked.Exchange(ref last,Environment.TickCount64-10000);
        foreach(var (name,type) in new[]{("index.html","text/html"),("words.js","text/javascript"),("locale.js","text/javascript"),("desk.js","text/javascript"),("veins.js","text/javascript"),("aerial.js","text/javascript"),("layout.js","text/javascript"),("frontier.js","text/javascript"),("operations.js","text/javascript"),("economy.js","text/javascript"),("map.js","text/javascript"),("journal.js","text/javascript"),("fleet.js","text/javascript"),("expedition.js","text/javascript"),("admin.js","text/javascript"),("style.css","text/css")}) {
            using var stream=typeof(Server).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
            using var buffer=new MemoryStream();
            stream.CopyTo(buffer);
            files["/"+name]=(type,buffer.ToArray());
        }
        listener=new TcpListener(IPAddress.Loopback,port);
        listener.Server.ExclusiveAddressUse=true;
        listener.Start(8);
        _=Task.Run(Accept);
    }
    async Task Accept() {
        while(!stop.IsCancellationRequested) {
            try {
                var client=await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false);
                if(!slots.Wait(0)){client.Dispose();continue;}
                _=Serve(client);
            } catch(Exception) when(stop.IsCancellationRequested){return;}
            catch(Exception){await Task.Delay(500).ConfigureAwait(false);}
        }
    }
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    bool SaveLimits(string query,long revision){
        var fields=query.Split("&discovery=",StringSplitOptions.None);
        if(fields.Length!=2||!int.TryParse(fields[0],out int scan)||!int.TryParse(fields[1],out int discovery))return false;
        var value=new ScanLimits(scan,discovery);
        if(!value.Valid)return false;
        lock(settingsLock){
            var mode=Access.Mode;
            if(mode.Revision!=revision||!mode.Admin&&scan>1000)return false;
            var prior=Access.Profiles;
            SaveProfiles(mode.Admin?prior with {ScanMeters=scan,DiscoveryMeters=discovery,Normal=prior.Ordinary}:prior with {Normal=value});
        }
        return true;
    }
    void SaveProfiles(ScanProfiles profiles){
        if(settings!=null){
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            File.WriteAllBytes(settings+".tmp",JsonSerializer.SerializeToUtf8Bytes(profiles,Json));
            File.Move(settings+".tmp",settings,true);
        }
        Access.Profiles=profiles;
    }
    bool SaveLink(bool on,long revision){
        lock(settingsLock)return Access.SetLinks(on,revision,SaveProfiles);
    }
    async Task Serve(TcpClient client) {
        using(client)
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)) {
            deadline.CancelAfter(4000);
            var token=deadline.Token;
            try {
                var stream=client.GetStream();
                byte[] input=new byte[8192];
                int n=0,end;
                while(true){
                    int read=await stream.ReadAsync(input.AsMemory(n),token).ConfigureAwait(false);
                    if(read==0)return;
                    n+=read;
                    end=input.AsSpan(0,n).IndexOf("\r\n\r\n"u8);
                    if(end>=0)break;
                    if(n==input.Length)return;
                }
                string[] lines=Encoding.ASCII.GetString(input,0,end).Split("\r\n");
                string[] req=lines[0].Split(' ');
                string host="127.0.0.1:"+port;
                const string prefix="/api/limits?scan=";
                const string toggle="/api/mode?admin=";
                const string link="/api/link?enabled=";
                bool edit=req.Length==3&&req[0]=="POST"&&req[1]=="/api/journal";
                bool command=req.Length==3&&req[0]=="POST"&&req[1]=="/api/admin";
                bool rescan=req.Length==3&&req[0]=="POST"&&req[1]=="/api/rescan";
                bool forget=req.Length==3&&req[0]=="POST"&&req[1]=="/api/archive/remove";
                bool gps=req.Length==3&&req[0]=="POST"&&req[1]=="/api/gps";
                bool radio=req.Length==3&&req[0]=="POST"&&req[1]=="/api/antenna";
                string since=null;
                bool json=false,origin=false,save=req.Length==3 && req[0]=="POST" &&
                    (radio||gps||forget||rescan||command||edit||req[1].StartsWith(prefix,StringComparison.Ordinal)||req[1].StartsWith(toggle,StringComparison.Ordinal)||req[1].StartsWith(link,StringComparison.Ordinal));
                int length=-1;
                bool ok=req.Length==3 && (req[0]=="GET"||save) && req[2]=="HTTP/1.1";
                int hosts=0;
                foreach(string line in lines.Skip(1)){
                    if(line.Length==0)break;
                    int i=line.IndexOf(':');
                    if(i<=0){ok=false;break;}
                    string val=line[(i+1)..].Trim();
                    switch(line[..i].Trim().ToLowerInvariant()){
                        case "transfer-encoding":ok=false;break;
                        case "x-orbita-since":since=val;break;
                        case "content-type":json=val.Split(';')[0].Trim().Equals("application/json",StringComparison.OrdinalIgnoreCase);break;
                        case "content-length":ok&=length<0&&int.TryParse(val,out length)&&length>=0;break;
                        case "host": hosts++;ok&=val==host;break;
                        case "origin":origin=true;ok&=val=="http://"+host;break;
                        case "sec-fetch-site":ok&=val is "same-origin" or "none";break;
                    }
                }
                string status="200 OK",type="text/plain";
                byte[] data=Array.Empty<byte>();
                if(!ok || hosts!=1 || (save&&!origin))status="403 Forbidden";
                else if(edit||command||rescan||forget||gps||radio){
                    if(length<1||length>(edit?Journal.MaxBytes:4096)||!edit&&!json)status="400 Bad Request";
                    else try{
                        var buffer=new byte[length];
                        int copied=Math.Min(length,n-end-4);
                        Array.Copy(input,end+4,buffer,0,copied);
                        await stream.ReadExactlyAsync(buffer.AsMemory(copied),token).ConfigureAwait(false);
                        if(edit){
                            var worldKey=Frame(Access.Mode).WorldKey;
                            status=journal.Save(worldKey,buffer);
                            if(status=="204 No Content")Access.Book=journal.Read(worldKey);
                        }
                        else if(radio){
                            var r=JsonSerializer.Deserialize<AntennaRequest>(buffer,Json);
                            var state=Frame(Access.Mode);
                            if(r?.Revision is not long radioRevision||!Access.CanModify(radioRevision)||!r.Valid(state.SessionKey)||
                               !state.Bodies.Any(b=>b.Id==r.Id&&b.Relation=="own"&&
                                   b.Antennas?.Any(a=>a.Key==r.Key&&r.Settings.Valid(a.MaxKm))==true))
                                status="403 Forbidden";
                            else{
                                Interlocked.Exchange(ref last,Environment.TickCount64);
                                var reason=await Access.Radios.Submit(r,token).ConfigureAwait(false);
                                type="application/json";
                                data=JsonSerializer.SerializeToUtf8Bytes(new{ok=reason==null,message=reason},Json);
                            }
                        }
                        else if(gps){
                            var request=JsonSerializer.Deserialize<GpsRequest>(buffer,Json);
                            var target=request?.Resolve(Frame(Access.Mode),Access.Mode.Allowed);
                            if(target==null)status="409 Conflict";
                            else{
                                Interlocked.Exchange(ref last,Environment.TickCount64);
                                var reason=await Access.Gps.Submit(target,token).ConfigureAwait(false);
                                type="application/json";
                                data=JsonSerializer.SerializeToUtf8Bytes(new{ok=reason==null,message=reason,
                                    marker=target.Created},Json);
                            }
                        }
                        else if(forget){
                            var r=JsonSerializer.Deserialize<ArchiveRemoval>(buffer,Json);
                            var state=Frame(Access.Mode);
                            if(r==null||!r.Matches(state.SessionKey,state.WorldKey)||
                                !state.Bodies.Any(b=>b.Id==r.Id&&(b.Kind=="asteroid"&&b.Source=="archive"||b.Echo!=null)&&b.LastSeen==r.LastSeen))
                                status="409 Conflict";
                            else{
                                Interlocked.Exchange(ref last,Environment.TickCount64);
                                var reason=await Access.Removals.Submit(r,token).ConfigureAwait(false);
                                type="application/json";
                                data=JsonSerializer.SerializeToUtf8Bytes(new{ok=reason==null,message=reason??"Астероид удалён из архива."},Json);
                            }
                        }
                        else if(rescan){
                            var r=JsonSerializer.Deserialize<RescanRequest>(buffer,Json);
                            var state=Frame(Access.Mode);
                            if(r==null||!Access.CanModify(r.Revision)||r.Revision!=Access.Mode.Revision||string.IsNullOrEmpty(r.SessionKey)
                                ||r.SessionKey!=state.SessionKey||r.WorldKey!=state.WorldKey
                                ||!state.Bodies.Any(b=>b.Id==r.Id&&b.Kind=="asteroid"&&b.LastSeen==null))
                                status="403 Forbidden";
                            else{
                                Interlocked.Exchange(ref last,Environment.TickCount64);
                                var reason=await Access.Rescans.Submit(r,token).ConfigureAwait(false);
                                type="application/json";
                                data=JsonSerializer.SerializeToUtf8Bytes(new{ok=reason==null,message=reason??"Добавлен в очередь повторного анализа."},Json);
                            }
                        }
                        else{
                            var r=JsonSerializer.Deserialize<AdminRequest>(buffer,Json);
                            var state=Frame(Access.Mode);
                            if(r==null||!Access.CanModify(r.Revision)||!r.Matches(state.SessionKey,state.WorldKey)
                                ||!state.Bodies.Any(b=>r.Accepts(b.Id,b.Kind,b.Blocks,b.Piloted,b.Echo!=null||b.LastSeen!=null)))
                                status="403 Forbidden";
                            else{
                                Interlocked.Exchange(ref last,Environment.TickCount64);
                                var result=await Access.Commands.Submit(r,token).ConfigureAwait(false);
                                if(r.Confirm)MapPlugin.Log("Admin "+JsonSerializer.Serialize(new{r.WorldKey,r.SessionKey,r.Id,r.Action,r.Owner,r.Container,r.Item,r.Amount,r.ToId,r.From,r.To,r.Ids,r.X,r.Y,r.Z,result.Ok,result.Message},Json));
                                type="application/json";
                                data=JsonSerializer.SerializeToUtf8Bytes(result,Json);
                            }
                        }
                    }catch(JsonException){status="400 Bad Request";}
                    catch(Exception){status="500 Save Failed";}
                }
                else if(save){
                    try{
                        var args=req[1].Split("&revision=",StringSplitOptions.None);
                        if(args.Length!=2||!long.TryParse(args[1],out long revision))status="400 Bad Request";
                        else if(args[0].StartsWith(link,StringComparison.Ordinal)){
                            string value=args[0][link.Length..];
                            status=value is "0" or "1"&&SaveLink(value=="1",revision)?"204 No Content":"403 Forbidden";
                        }
                        else if(args[0].StartsWith(toggle,StringComparison.Ordinal)){
                            string admin=args[0][toggle.Length..];
                            status=admin is "1" or "0" && Access.Switch(admin=="1",revision)?"204 No Content":"403 Forbidden";
                        }else status=SaveLimits(args[0][prefix.Length..],revision)?"204 No Content":"400 Bad Request";
                    }
                    catch(IOException){status="500 Save Failed";}
                    catch(UnauthorizedAccessException){status="500 Save Failed";}
                }
                else if(req[1].StartsWith("/api/geology?",StringComparison.Ordinal)){
                    var args=req[1]["/api/geology?".Length..].Split('&');
                    var mode=Access.Mode;
                    var state=Frame(mode);
                    if(args.Length!=4||!int.TryParse(args[0],out int id)||id<=0||mode.Admin||
                       string.IsNullOrEmpty(state.SessionKey)||args[1]!=state.SessionKey||
                       !long.TryParse(args[2],out long revision)||revision!=mode.Revision||
                       !long.TryParse(args[3],out long version)||state.Cards==null||
                       !state.Cards.TryGetValue(id,out var card)||card.GridVersion!=version||
                       card.SurveyGrid==null||!state.Bodies.Any(b=>b.Id==id&&b.Kind=="asteroid"))status="409 Conflict";
                    else{
                        type="application/json";
                        data=JsonSerializer.SerializeToUtf8Bytes(card.SurveyGrid.Value,Json);
                    }
                }
                else if(req[1].StartsWith("/api/layout?",StringComparison.Ordinal)){
                    var args=req[1]["/api/layout?".Length..].Split('&');
                    var state=Frame(Access.Mode);
                    if(args.Length!=3||!int.TryParse(args[0],out var id)||id<=0||
                       string.IsNullOrEmpty(state.SessionKey)||args[1]!=state.SessionKey||
                       !Guid.TryParseExact(args[2],"N",out _)||
                       state.Bodies.FirstOrDefault(b=>b.Id==id&&Views.IsGrid(b)) is not {} target)status="409 Conflict";
                    else if(!Views.CanInspect(target,Access.Mode))status="403 Forbidden";
                    else{
                        type="application/json";
                        var now=Environment.TickCount64;
                        Interlocked.Exchange(ref last,now);
                        var layout=Access.Layouts.Request(args[1],id,args[2],now);
                        data=JsonSerializer.SerializeToUtf8Bytes(layout,Json);
                    }
                }
                else if(req[1]=="/api/deposits"){
                    type="application/json";
                    var state=Frame(Access.Mode);
                    data=JsonSerializer.SerializeToUtf8Bytes(new{state.SessionKey,state.Time,revision=state.Mode?.Revision,sites=state.Deposits},Json);
                }
                else if(req[1]=="/api/economy"){
                    type="application/json";
                    var stock=Access.Stock;
                    var state=Frame(Access.Mode);
                    if(stock!=null&&stock.SessionKey==state.SessionKey){
                        var own=state.Bodies.Where(b=>Views.IsGrid(b)&&b.Relation=="own").Select(b=>b.Id).ToHashSet();
                        if(stock.Stores.Any(s=>!own.Contains(s.Grid)))
                            stock=stock with {Stores=stock.Stores.Where(s=>own.Contains(s.Grid)).ToArray()};
                    }else stock=null;
                    data=JsonSerializer.SerializeToUtf8Bytes(stock,Json);
                }
                else if(req[1]=="/api/blueprints"||req[1].StartsWith("/api/blueprint?key=",StringComparison.Ordinal)){
                    type="application/json";
                    var desk=Access.Plans;
                    var path=req[1];
                    bool reload=path.EndsWith("&reload=1",StringComparison.Ordinal);
                    try{
                        var reply=path=="/api/blueprints"?desk.List():
                            desk.Query(path["/api/blueprint?key=".Length..(reload?^9:^0)],reload);
                        data=JsonSerializer.SerializeToUtf8Bytes(reply,Json);
                    }catch(Exception){status="500 Blueprint Error";}
                }
                else if(Selection(req[1],out var focus,out var members,out var view,out var watch)) {
                    long now=Environment.TickCount64;
                    var sinceTime=Views.Select(view,focus,members,watch,now);Interlocked.Exchange(ref last,now);
                    type="application/json";
                    var mode=Access.Mode;
                    var snapshot=Views.For(Views.Visible(Frame(mode),mode),focus,members,sinceTime);
                    if(watch.Length>0&&snapshot.Cards is {} cards)
                        snapshot=snapshot with {Fleet=watch.Where(id=>cards.GetValueOrDefault(id)?.Systems is {} s&&
                            (snapshot.Time==0||s.Time>=snapshot.Time-25000)&&(id!=focus||snapshot.Detail?.Systems!=null))
                            .ToDictionary(id=>id,id=>cards[id].Systems)};
                    Notebook book=null;
                    try{book=journal.Read(snapshot.WorldKey);}catch(Exception){/* Keep the map available and disable editing. */}
                    if(book!=null)Access.Book=book;
                    var packet=history.Encode(snapshot,since);
                    data=JsonSerializer.SerializeToUtf8Bytes(packet with {Limits=Access.For(mode),Mode=mode,Journal=book},Json);
                } else if(files.TryGetValue(req[1]=="/"?"/index.html":req[1],out var file)) (type,data)=file;
                else status="404 Not Found";
                var headers=Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nConnection: close\r\nContent-Type: {type}; charset=utf-8\r\nContent-Length: {data.Length}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nCross-Origin-Resource-Policy: same-origin\r\nContent-Security-Policy: default-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'\r\n\r\n");
                await stream.WriteAsync(headers,token).ConfigureAwait(false);
                await stream.WriteAsync(data,token).ConfigureAwait(false);
            } catch(Exception){} finally{slots.Release();}
        }
    }
    public void Dispose(){Access.Session(false);stop.Cancel();listener.Stop();}
}
