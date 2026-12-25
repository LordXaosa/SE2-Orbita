using System;
using Keen.Game2.Client.UI.MapScreen;
using Keen.Game2.Simulation.GameSystems.GPS;
using Keen.Game2.Client.GameSystems.GPS;
using Keen.VRage.Library.Mathematics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Linq;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AppBuilder=Avalonia.AppBuilder;
using Application=Avalonia.Application;
using Avalonia.Headless;
using Avalonia.VisualTree;
using CP=Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
class Runner{
 static void CheckEconomy(){
    var item=new Orbita.Goods(Guid.NewGuid(),"Ice","Ore",true,1);
    Orbita.Store Bin(string key,decimal amount)=>new(key,1,"ship","store",amount,100,[new(0,item,amount)]);
    var log=new Orbita.Ledger();
    log.Sample(0,[Bin("a",10),Bin("b",0)],true);
    if(log.Sample(5000,[Bin("a",6),Bin("b",4),Bin("c",99)],true).Item1.Length!=0)throw new Exception("internal move");
    log.Sample(10000,[Bin("a",8),Bin("b",4)],true);
    var (flows,ms)=log.Sample(15000,[Bin("a",5),Bin("b",4)],true);
    if(flows.Single().Received!=2||flows.Single().Spent!=3||ms!=15000)throw new Exception("flow");
    if(log.Sample(3620000,[Bin("a",15)],true).Item1.Length!=0)throw new Exception("rolling hour");
    var request=new Orbita.AdminRequest("transfer",1,7,"s","w",From:new string('a',32),To:new string('b',32),Stack:0,Item:item.Id,Amount:3,Available:4,ToId:2);
    if(!request.Matches("s","w")||request.SameTarget(request with {Amount=4})||request.SameTarget(request with {ToId=3})
        ||(request with {To=request.From}).Matches("s","w")||(request with {Amount=5}).Matches("s","w")
        ||!request.SameTarget(request with {Confirm=true,Ticket=new string('a',32)}))throw new Exception("transfer");
    var id=Guid.NewGuid();
    var bill=Orbita.BlueprintFiles.Total(new(){{id,3},{Guid.NewGuid(),2}},new(){{id,[new(item,1.5m),new(item,2m)]}});
    if(bill.Blocks!=5||bill.Unknown!=2||bill.Items.Single().Amount!=10.5m)throw new Exception("blueprint");
    if(Environment.GetEnvironmentVariable("ORBITA_TEST_LOCAL")=="1")
        foreach(var f in Orbita.BlueprintFiles.ListLocal()){
            var blocks=Orbita.BlueprintFiles.Read(f);
            Console.WriteLine("Economy F10 "+f.Name+" "+blocks.Values.Sum()+" blocks, "+blocks.Count+" definitions");
        }
    Console.WriteLine("Economy ledger, transfer validation, partial recipes OK");
 }
 static void CheckAdmin(){
    var commands=new Orbita.AdminCommands();
    var read=new Orbita.AdminRequest("cargo",44,12,"session","world");
    int writes=0;
    object target=new();
    Orbita.AdminResult Run(Orbita.AdminRequest r,bool allowed=true){
        var task=commands.Submit(r,CancellationToken.None);
        var job=commands.Take();
        commands.Execute(job,target,()=>allowed,()=>new Orbita.AdminPlan(new{},input=>{writes++;return "done";}),Console.WriteLine);
        return task.Result;
    }
    var commit=read with {Confirm=true,Ticket=Run(read).Ticket};
    foreach(var invalid in new[]{commit with{Revision=13},commit with{Id=45},commit with{SessionKey="new"},
        commit with{WorldKey="other"},commit with{Action="owner"},commit with{Ticket="bad"}})
        if(Run(invalid).Ok)throw new Exception("admin scope");
    if(Run(commit,false).Ok||writes!=0||!Run(commit).Ok||Run(commit).Ok||writes!=1)throw new Exception("replay");
    commit=commit with{Ticket=Run(read).Ticket};
    target=new object();
    if(Run(commit).Ok)throw new Exception("changed grid");
    var expired=commands.Submit(read,CancellationToken.None);
    var old=commands.Take();
    commands.Reset();
    commands.Execute(old,target,()=>true,null,Console.WriteLine);
    if(expired.Result.Ok||writes!=1)throw new Exception("session");
    if(Orbita.AdminCommands.Delta(8,0,false)!=-8||Orbita.AdminCommands.Delta(0,1.000001m,true)!=1.000001m)throw new Exception("delta");
    foreach(var n in new decimal?[]{null,-1,1.1m,0,1000000001m}){
        try{Orbita.AdminCommands.Delta(0,n,false);throw new Exception("invalid amount");}
        catch(Orbita.AdminError){}
    }
    Console.WriteLine("Admin scope, replay, reset, target and quantities OK");
    foreach(string op in new[]{"restore","finish","charge","refuel","oxygen","cleanup"}){
        var plan=read with {Action=op,Ids="44,45",MaxBlocks=5,Distance=5000};
        if(!plan.Matches("session","world")||(plan with{Ids="44,44"}).Matches("session","world")
            ||(plan with {Ids="44,1"}).Matches("session","world"))throw new Exception("batch target");
        var accepted=plan with{Confirm=true,Ticket=Run(plan).Ticket};
        if(Run(accepted with{Ids="44,46"}).Ok||Run(accepted with{MaxBlocks=10}).Ok||!Run(accepted).Ok||Run(accepted).Ok)
            throw new Exception("batch confirmation");
    }
    var remove=read with{Action="removeShip",Id=3,ExpectedBlocks=2};
    bool Accepts(int id=3,string kind="ship",int blocks=2,bool piloted=false,bool archived=false)=>remove.Accepts(id,kind,blocks,piloted,archived);
    if(!remove.Matches("session","world")||!Accepts()||
        Accepts(piloted:true)||Accepts(kind:"building")||Accepts(archived:true)||Accepts(blocks:3)||
        Accepts(id:65)||(remove with{Ids="3,65"}).Matches("session","world")||
        (remove with{ExpectedBlocks=0}).Matches("session","world")||
        !(read with{Action="cleanup",MaxBlocks=10,Distance=1e7}).Matches("session","world"))throw new Exception("isolated ship selection");
    var ticket=remove with{Confirm=true,Ticket=Run(remove).Ticket};
    if(Run(ticket with{Id=65}).Ok||Run(ticket with{ExpectedBlocks=2501}).Ok||Run(ticket with{Action="cleanup"}).Ok||
        Run(ticket,false).Ok||!Run(ticket).Ok||Run(ticket).Ok)throw new Exception("removeShip confirmation");
    Console.WriteLine("Ship removal: own remote fragment, size, identity, pilot, station, stale frame, permission, replay OK");
    var move=read with{Action="pilot",Id=1,X=2,Y=-3,Z=4};
    if(!move.Matches("session","world")||(move with{Z=double.NaN}).Matches("session","world")||
       (move with{Id=45}).Matches("session","world")||!(move with{Action="jump",Id=44}).Matches("session","world")||
       move.SameTarget(move with{Z=42}))throw new Exception("move targeting");
    var cell=new Orbita.TileSample(2);
    cell.Ore(3,2,1,255,80);cell.Ore(2,3,2,255,72);cell.Ore(4,2,1,255,66);cell.Ore(3,2,1,4,33);
    if(cell.OreBins.Count!=3||cell.OreBins[255<<9]!=152)throw new Exception("ore sample bins");
    Console.WriteLine("Frontier: batches, scope, replay, move coordinates and ore bins OK");
 }
 const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
 static void CheckPaint(Assembly asm){
  var type=asm.GetType("Orbita.ShipLayout");
  object model=Activator.CreateInstance(type,true);
  var add=type.GetMethod("AddPaint",flags);
  var red=new ColorHSV(0,1,1,1);
  foreach(var paint in new ColorHSV?[]{null,red,new ColorHSV(0,0,0,1),red,new ColorHSV(0,0,1,1)})
   add.Invoke(model,new object[]{paint});
  var data=JsonSerializer.SerializeToElement(model,new JsonSerializerOptions(JsonSerializerDefaults.Web));
  if(data.GetProperty("paint").GetRawText()!="[0,1,2,1,3]"||
     !data.GetProperty("palette").EnumerateArray().Select(p=>p.GetString()).SequenceEqual(new[]{null,"#FF0000","#000000","#FFFFFF"}))
    throw new Exception("Per-block color conversion failed");
  Console.WriteLine("Paint: engine HSV to sRGB, repeated color, unpainted vs black OK");
 }
 static string[] cultures;
 static void CheckLanguages(Assembly asm,string path){
  var dir=Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)),"GameData","Vanilla","Content","MainMenuData","Texts","CultureIdentifiers");
  cultures=Directory.GetFiles(dir,"ID_*.def").Select(f=>{
    using var doc=JsonDocument.Parse(File.ReadAllText(f));
    return doc.RootElement.GetProperty("$Value").GetProperty("CultureId").GetString();
  }).Order().ToArray();
  using var reader=new StreamReader(asm.GetManifestResourceStream("words.js"));
  string js=reader.ReadToEnd().Trim();
  using var words=JsonDocument.Parse(js[(js.IndexOf('=')+1)..].TrimEnd(';'));
  var names=words.RootElement.GetProperty("names");
  var guideIndex=File.ReadAllText("README.md");
  foreach(var culture in cultures){
    string guide="docs/"+culture+".md";
    if(!guideIndex.Contains("("+guide+")")||!File.Exists(guide))throw new Exception("Missing player guide "+culture);
    var contents=File.ReadAllText(guide);
    if(!new[]{"Orbita.dll","plugin.json","127.0.0.1:18742","map.log","../Orbita.csproj","./Test.ps1"}.All(contents.Contains)
        ||contents.Split("\n## ").Length<7)throw new Exception("Incomplete guide "+culture);
  }
  Console.WriteLine($"Guides: {cultures.Length} player guides match installed SE2 cultures");
  if(!cultures.SequenceEqual(names.EnumerateObject().Select(p=>p.Name).Order()))throw new Exception("Map languages differ from SE2: "+string.Join(", ",cultures));
  var tables=words.RootElement.GetProperty("translations");
  var reference=tables.GetProperty("en-US").EnumerateObject().Select(p=>p.Name).ToArray();
  foreach(var code in cultures.Where(c=>c!="ru-RU")){
    var table=tables.GetProperty(code);
    foreach(string key in reference)
       if(string.IsNullOrWhiteSpace(table.GetProperty(key).GetString()))throw new Exception(code+" missing "+key);
  }
  Console.WriteLine("Languages: "+cultures.Length+" SE2 cultures, "+reference.Length+" keys OK");
 }
 static void Main(string[] args){
 string path=args[0];
 AppDomain.CurrentDomain.AssemblyResolve+=(_,a)=>{
 var file=Path.Combine(path,new AssemblyName(a.Name).Name+".dll");return File.Exists(file)?Assembly.LoadFrom(file):null;};
 var asm=Assembly.LoadFrom(Path.GetFullPath(@"se2-orbita\Orbita.dll"));
 var pt=asm.GetType("Orbita.MapPlugin");
 Console.WriteLine(pt.GetInterfaces().First()+" "+pt.GetConstructors().Single());
 var methods=asm.GetTypes().SelectMany(t=>t.GetMethods(flags|BindingFlags.DeclaredOnly).Cast<MethodBase>().Concat(t.GetConstructors(flags))).Where(m=>!m.IsAbstract&&!m.ContainsGenericParameters);
 foreach(var m in methods)RuntimeHelpers.PrepareMethod(m.MethodHandle);
 Console.WriteLine("JIT ok: "+methods.Count());
 CheckLanguages(asm,path);
 CheckPaint(asm);
 CheckRadioPair(asm);
 CheckContacts(asm);
 CheckAntennaStore();
 VerifyGps(asm);
 CheckSurvey();
 CheckDepth();
 CheckDetector(asm);
 CheckOreOverlay(asm);
 CheckFieldPriority(asm);
 CheckIdentities(asm);
 var sky=asm.GetType("Orbita.Se2Source").GetMethod("SkyColor",flags);
 string Sky(float r,float g,float b)=>(string)sky.Invoke(null,new object[]{r,g,b});
 if(Sky(0,1,0)!="#00FF00"||Sky(1,1,1)!="#FFFFFF"||Sky(1,.5f,0)!=Sky(2,1,0)||
    Sky(0,0,0)!=null||Sky(float.NaN,1,0)!=null||Sky(1,-1,0)!=null)throw new Exception("Planet atmosphere color");
 Console.WriteLine("Sky: normalized linear colors and invalid atmosphere fallback OK");
 CheckFleet();
 CheckAdmin();
 CheckEconomy();
 CheckHistory(asm);
 var shares=asm.GetType("Orbita.OreShares").GetMethod("Calculate",flags);
 var resources=new System.Collections.Generic.Dictionary<byte,string>{{1,"Fe"},{2,"Ni"},{3,"Fe"}};
 Array Calculate(long[] weights)=>(Array)shares.Invoke(null,new object[]{weights,resources});
 var rows=Calculate(new long[]{9900,60,30,10});
 decimal Value(int i)=>(decimal)rows.GetValue(i).GetType().GetProperty("Value").GetValue(rows.GetValue(i));
 if(rows.Length!=2||Value(0)!=70||Value(1)!=30||Calculate(new long[]{100,0,0,0}).Length!=0)throw new Exception("Ore selection");
 var volume=(double)shares.DeclaringType.GetMethod("SampleVolume",flags).Invoke(null,new object[]{new long[]{99990,255,127,128},resources,2d});
 if(volume!=16)throw new Exception("weighted ore volume");
 Console.WriteLine("Ore-only weighting and sampled volume OK");
 var type=asm.GetType("Orbita.Server");
 var testDir=Path.Combine(Path.GetTempPath(),"orbita-"+Guid.NewGuid().ToString("N"));
 Directory.CreateDirectory(testDir);
 var settings=Path.Combine(testDir,"limits.json");
 using var server=(IDisposable)Activator.CreateInstance(type,flags,null,new object[]{18743,settings},null);
 using var http=new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri("http://127.0.0.1:18743/")};
 void Check(string url,int code,string host=null,string origin=null,string method="GET"){
 using var req=new HttpRequestMessage(new HttpMethod(method),url);
 if(host!=null)req.Headers.Host=host;if(origin!=null)req.Headers.Add("Origin",origin);
 using var res=http.Send(req);
 Console.WriteLine(url+" "+res.StatusCode);
 if((int)res.StatusCode!=code)throw new Exception(res.StatusCode.ToString());
 }
 Check("/",200);Check("/style.css",200);Check("/map.js",200);Check("/api/world?focus=4",200);
 Check("/words.js",200);Check("/locale.js",200);Check("/desk.js",200);
 Check("/veins.js",200);Check("/api/geology?4&unknown&0&1",409);
 var views=type.GetField("Views",flags).GetValue(server);
 int[] ReadViews(string name,long delta=0){
    var requests=views.GetType().GetMethod("Read",flags).Invoke(views,new object[]{Environment.TickCount64+delta});
    return (int[])requests.GetType().GetProperty(name).GetValue(requests);
 }
 if(!ReadViews("Targets").SequenceEqual(new[]{4}))throw new Exception("focus");
 Check("/api/world?focus=0&members=12,11,12",200);
 if(!ReadViews("Group").SequenceEqual(new[]{12,11}))throw new Exception("group ids");
 Check("/journal.js",200);
 Check("/fleet.js",200);
 Check("/expedition.js",200);Check("/admin.js",200);Check("/economy.js",200);Check("/frontier.js",200);Check("/operations.js",200);Check("/api/deposits",200);Check("/api/economy",200);Check("/api/blueprints",200);Check("/api/admin",404);Check("/api/admin",403,null,null,"POST");
 Check("/api/rescan",404);Check("/api/rescan",403,null,null,"POST");
 if(Environment.GetEnvironmentVariable("ORBITA_TEST_LOCAL")=="1"){
    using var names=JsonDocument.Parse(http.GetStringAsync("/api/blueprints").Result);
    foreach(var file in names.RootElement.EnumerateArray()){
        var key=file.GetProperty("key").GetString();
        using var response=JsonDocument.Parse(http.GetStringAsync("/api/blueprint?key="+key+"&reload=1").Result);
        if(!response.RootElement.TryGetProperty("pending",out _))throw new Exception("F10 HTTP");
    }
    if(!http.GetStringAsync("/api/blueprint?key=invalid").Result.Contains("error"))throw new Exception("unknown path");
    Console.WriteLine("Economy F10 HTTP handles OK");
 }
 Check("/api/archive/remove",404);Check("/api/archive/remove",403,null,null,"POST");
 Check("/layout.js",200);Check("/api/layout?1&stale&bad",409);
 Check("/api/gps",404);Check("/api/gps",403,null,null,"POST");
 Check("/api/world?focus=4&watch=0",404);
 Check("/api/world?focus=4&watch=1,2,3,4,5,6,7,8,9,10",404);
 Check("/api/world?focus=4&view=tab-1",200);
 Check("/api/world?focus=6&view=tab-2",200);
 Check("/api/world?focus=0&view=tab-3",200);
 Check("/api/world?focus=6&view=bad!",404);
 if(!ReadViews("Targets").SequenceEqual(new[]{4,6})||ReadViews("Group").Length!=2)throw new Exception("Tab collision");
 if(ReadViews("Targets",7000).Length!=0)throw new Exception("Expired tabs");
 Check("/api/world?focus=4&members=12",404);
 Check("/api/world?focus=0&members=-2",404);
 Check("/api/world?focus=4",403,"other.site");Check("/api/world?focus=4",403,null,"https://other.site");
 Check("/api/world?focus=4",403,null,null,"POST");Check("/config.json",404);
 Check("/api/world?focus=-56",404);
 var field=type.GetField("Current",flags);
 var model=JsonSerializer.Deserialize(File.ReadAllText("tests/demo.json"),field.FieldType,new JsonSerializerOptions(JsonSerializerDefaults.Web));
 var worldKey=field.FieldType.GetProperty("WorldKey");
 worldKey.SetValue(model,"test-one");
 var cards=field.FieldType.GetProperty("Cards",flags);
 var systems=JsonDocument.Parse(File.ReadAllText("tests/demo.json")).RootElement.GetProperty("details").GetProperty("4").GetProperty("systems").GetRawText();
 cards.SetValue(model,JsonSerializer.Deserialize("{\"4\":{\"id\":4,\"note\":\"ship\",\"systems\":"+systems+"},\"6\":{\"id\":6,\"sites\":[{\"name\":\"Cu\"}]}}",cards.PropertyType,new JsonSerializerOptions(JsonSerializerDefaults.Web)));
 field.SetValue(server,model);
 var sessionId=field.FieldType.GetProperty("SessionKey");
 var beforeSession=sessionId.GetValue(model);
 sessionId.SetValue(model,"preview");
 CheckOreGrid(asm,model,http);
 string ticket=Guid.NewGuid().ToString("N");
 Check("/api/layout?4&preview&"+ticket,200);
 Check("/api/layout?5&preview&"+ticket,403);
 Check("/api/layout?6&preview&"+ticket,409);
 Check("/api/layout?4&other&"+ticket,409);
 sessionId.SetValue(model,beforeSession);
 CheckUpdates(server,field,http,model);
 if(args.Length>1)CheckReplay(server,field,http,model,args.Skip(1).ToArray());
 foreach(int id in new[]{6,4,6,4}){
  var response=JsonDocument.Parse(http.GetStringAsync("/api/world?focus="+id+"&view=v"+id).Result).RootElement;
  if(response.GetProperty("detail").GetProperty("id").GetInt32()!=id||response.TryGetProperty("cards",out _))throw new Exception("Wrong tab details");
 }
 var groupResponse=JsonDocument.Parse(http.GetStringAsync("/api/world?focus=0&members=4&view=group").Result).RootElement;
 if(groupResponse.GetProperty("members").GetArrayLength()!=1||groupResponse.GetProperty("detail").ValueKind!=JsonValueKind.Null)throw new Exception("Wrong group");
 Check("/api/world?focus=6&watch=12,4&view=fleet",200);
 if(!ReadViews("Watch").Contains(12)||!ReadViews("Targets").Contains(6))throw new Exception("Watch selection");
 var watch=JsonDocument.Parse(http.GetStringAsync("/api/world?focus=6&watch=4&view=fleet").Result).RootElement;
 if(watch.GetProperty("detail").GetProperty("id").GetInt32()!=6||watch.GetProperty("members").ValueKind!=JsonValueKind.Null||
    watch.GetProperty("fleet").GetProperty("4").GetProperty("damaged").GetInt32()!=3)throw new Exception("Watch leaked into group");
 Check("/api/world?focus=0&watch=4&view=fleet",200);
 if(!ReadViews("Watch").SequenceEqual(new[]{4}))throw new Exception("Passive watch lost");
 Console.WriteLine("Independent tabs, grouped selection and expiry OK");
 if(!http.GetStringAsync("/api/world?focus=4").Result.Contains("ship"))throw new Exception("Payload");
 const string local="http://127.0.0.1:18743",endpoint="/api/limits?scan=1250&discovery=40000";
 var access=type.GetField("Access",flags).GetValue(server);
 CheckPrivacy(server,field,http,model,access);
 CheckArchiveApi(server,field,http,model,access);
 CheckGpsApi(server,field,http,model,access);
 CheckAntennaApi(server,field,http,model,access);
 void Session(bool single)=>access.GetType().GetMethod("Session",flags).Invoke(access,new object[]{single});
 JsonElement State(HttpClient c)=>JsonDocument.Parse(c.GetStringAsync("/api/world?focus=0").Result).RootElement;
 var text=new string('а',3700);
 var doc=JsonSerializer.Serialize(new {world="test-one",version=0,tags=new[]{new {id="A",name="Руда",color="#177bcf"}},
  entries=new {rock=new {name="Астероид",note=text,tags=new[]{"A"},updated=1}}});
 void WriteBook(string payload,int code){
  using var req=new HttpRequestMessage(HttpMethod.Post,"/api/journal");
  req.Headers.Add("Origin",local);req.Content=new StringContent(payload,System.Text.Encoding.UTF8,"application/json");
  using var res=http.Send(req);
  if((int)res.StatusCode!=code)throw new Exception("Journal "+res.StatusCode+" expected "+code);
 }
 Check("/api/journal",403,null,"https://other.site","POST");
 WriteBook(doc.Replace("#177bcf","bogus"),400);
 WriteBook(doc.Replace("test-one","test-two"),409);
 WriteBook(doc,204);WriteBook(doc,409);
 if(State(http).GetProperty("journal").GetProperty("entries").GetProperty("rock").GetProperty("note").GetString()!=text)throw new Exception("Memo truncated");
 worldKey.SetValue(model,"test-two");
 if(State(http).GetProperty("journal").GetProperty("tags").GetArrayLength()!=0)throw new Exception("Cross-world journal");
 worldKey.SetValue(model,"test-one");
 void Expect(int meters,bool admin){
  var state=State(http);
  if(state.GetProperty("limits").GetProperty("scanMeters").GetInt32()!=meters||
     state.GetProperty("mode").GetProperty("admin").GetBoolean()!=admin)throw new Exception("Mode/limit mismatch");
 }
 void Post(string path,int revision,int code)=>Check(path+"&revision="+revision,code,null,local,"POST");
 const string on="/api/mode?admin=1",off="/api/mode?admin=0";
 Expect(1000,false);
 Post(on,0,403);Session(false);Post(on,1,403);Session(true);
 Check(endpoint,403,null,null,"POST");
 Check(on+"&revision=2",403,null,"https://other.site","POST");
 Check(endpoint,404);Check(on,404);
 Post(endpoint,2,400);
 Post("/api/limits?scan=0&discovery=0",2,204);
 Expect(0,false);
 field.FieldType.GetProperty("SessionKey").SetValue(model,"flight");
 void Rejected(int revision,int id=4,string sessionKey="flight",string worldKey="test-one"){
    using var req=new HttpRequestMessage(HttpMethod.Post,"/api/admin");
    req.Headers.Add("Origin",local);
    req.Content=new StringContent(JsonSerializer.Serialize(new{action="stop",id,revision,sessionKey,worldKey}),System.Text.Encoding.UTF8,"application/json");
    using var res=http.Send(req);
    if((int)res.StatusCode!=403)throw new Exception("admin guard");
 }
 Rejected(2);
 Post(on,2,204);Expect(25000,true);
 Rejected(2);Rejected(3,6);Rejected(3,4,"other");Rejected(3,4,"flight","other");
 Post("/api/limits?scan=5000&discovery=100",3,400);
 Post("/api/limits?scan=-1&discovery=0",3,400);
 Post(endpoint,3,204);Expect(1250,true);
 var pending=new HttpRequestMessage(HttpMethod.Post,"/api/admin");
 pending.Headers.Add("Origin",local);
 pending.Content=new StringContent(JsonSerializer.Serialize(new{action="stop",id=4,revision=3,sessionKey="flight",worldKey="test-one"}),System.Text.Encoding.UTF8,"application/json");
 var responseTask=http.SendAsync(pending);
 var queue=access.GetType().GetField("Commands",flags).GetValue(access);
 if(!SpinWait.SpinUntil(()=>queue.GetType().GetMethod("Take",flags).Invoke(queue,null)!=null,1500))throw new Exception("missing job");
 var frameMode=field.FieldType.GetProperty("Mode");
 frameMode.SetValue(model,access.GetType().GetField("Mode",flags).GetValue(access));
 Post(off,3,204);Expect(0,false);
 if(State(http).GetProperty("bodies").GetArrayLength()!=0||
    JsonDocument.Parse(http.GetStringAsync("/api/deposits").Result).RootElement.TryGetProperty("sites",out var hidden)&&
      hidden.ValueKind!=JsonValueKind.Null)throw new Exception("Previous admin frame leaked");
 frameMode.SetValue(model,null);
 Console.WriteLine("Radar API: no stale frame or sites on downgrade");
 if(JsonDocument.Parse(responseTask.Result.Content.ReadAsStringAsync().Result).RootElement.GetProperty("ok").GetBoolean())throw new Exception("pending job executed");
 pending.Dispose();responseTask.Result.Dispose();
 Post(on,2,403);Post(on,4,204);Expect(1250,true);
 Session(true);Expect(0,false);Post(on,5,403);
 bool Linked()=>State(http).GetProperty("mode").GetProperty("linked").GetBoolean();
 if(!Linked())throw new Exception("Radio must default to required");
 Post("/api/link?enabled=0",6,403);
 Post("/api/link?enabled=1",6,403);
 Post(on,6,204);Post("/api/link?enabled=0",7,204);Post("/api/link?enabled=1",7,403);
 Post(off,8,204);
 if(Linked())throw new Exception("Admin radio override lost");
 Post("/api/link?enabled=1",9,403);Session(true);
 if(Linked())throw new Exception("Radio override lost on reload");
 Post(on,10,204);Post("/api/link?enabled=1",11,204);Post(off,12,204);
 if(!Linked())throw new Exception("Radio requirement not restored");
 Console.WriteLine("Radio policy: default on, admin only, revision, persistence, restore OK");
 using(var second=(IDisposable)Activator.CreateInstance(type,flags,null,new object[]{18744,settings},null)){
    field.SetValue(second,model);
    using var client=new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri("http://127.0.0.1:18744/")};
    if(State(client).GetProperty("journal").GetProperty("version").GetInt32()!=1)throw new Exception("Journal restart");
    if(State(client).GetProperty("limits").GetProperty("scanMeters").GetInt32()!=0)throw new Exception("Settings reload");
 }
 File.WriteAllText(settings,"{\"scanMeters\":32000,\"discoveryMeters\":60000}");
 using(var migrated=(IDisposable)Activator.CreateInstance(type,flags,null,new object[]{18744,settings},null)){
    var gate=type.GetField("Access",flags).GetValue(migrated);
    var profiles=gate.GetType().GetField("Profiles",flags).GetValue(gate);
    var extended=profiles.GetType().GetProperty("Extended",flags).GetValue(profiles);
    bool Allows(double d)=>(bool)extended.GetType().GetMethod("Includes",flags).Invoke(extended,new object[]{d});
    if(!Allows(32000)||Allows(32000.1)||Allows(double.PositiveInfinity))throw new Exception("Legacy profile");
 }
 File.Delete(settings);
 File.Delete(Path.Combine(testDir,"Journal","test-one.json"));
 Directory.Delete(Path.Combine(testDir,"Journal"),false);Directory.Delete(testDir,false);
 Console.WriteLine("Journal: UTF-8, world isolation, optimistic edits and disk reload OK");
 Console.WriteLine("Server, persistent limits and range checks OK");
 CheckArmor(asm,path);
 CheckGameResources(asm);
 }
 [MethodImpl(MethodImplOptions.NoInlining)]
 static void CheckGameResources(Assembly asm){
 // Both ore labels and terminal resources use VRage's reflection index.
 var metadata=Keen.VRage.Library.Reflection.MetadataManager.Instance;
 metadata.PushContext(Assembly.Load("VRage.Library"));
 try{CheckDetectorReplicas(asm);CheckTerminal(asm);}
 catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
 finally{metadata.PopContext();}

 }
 static void CheckTerminal(Assembly asm){
  AppBuilder.Configure<Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
  Application.Current.Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
  var resources=typeof(CP.ControlPanelViewModel).Assembly.GetType("CompiledAvaloniaXaml.!AvaloniaResources",true);
  var provider=Assembly.Load("Avalonia.Markup.Xaml").GetType("Avalonia.Markup.Xaml.XamlIl.Runtime.XamlIlRuntimeHelpers",true)
      .GetMethod("CreateRootServiceProviderV3",flags).Invoke(null,new object[]{null});
  foreach(var name in new[]{"Resources/Colors/Colors","Styles/SharedResources","Controls/ContentControls/ContentControlResources"}){
    var method=resources.GetMethod("Build:/UI/Library/"+name+".axaml",flags);
    var dictionary=(Avalonia.Controls.ResourceDictionary)method.Invoke(null,new object[]{provider});
    Application.Current.Resources.MergedDictionaries.Add(dictionary);
  }
  foreach(var file in new[]{"Controls/ContentControls/PreciseControl","Styles/Avalonia/ToggleSwitch","Controls/Combobox","Styles/Avalonia/TextBox","Styles/Avalonia/Button"}){
    var method=resources.GetMethod("Build:/UI/Library/"+file+".axaml",flags);
    Application.Current.Styles.Add((Avalonia.Styling.Styles)method.Invoke(null,new object[]{provider}));
  }
  var type=asm.GetType("Orbita.AntennaEditor");
  foreach(string code in cultures){
    var editor=(Avalonia.Controls.StackPanel)Activator.CreateInstance(type,flags,null,new object[]{code},null);
    var controls=((Avalonia.Controls.Grid)editor.Children[0]).Children;
    var localized=controls.OfType<Avalonia.Controls.ComboBox>().Single();
    var title=(string)((Avalonia.Controls.ComboBoxItem)localized.Items[0]).Content;
    if(localized.ItemCount!=4||string.IsNullOrWhiteSpace(title)||code!="en-US"&&title=="Antenna only")
      throw new Exception("Antenna translation "+code);
  }
  Avalonia.Controls.StackPanel Localized(bool ru)=>(Avalonia.Controls.StackPanel)Activator.CreateInstance(type,flags,null,new object[]{ru},null);
  var ui=Localized(false);
  var window=new Avalonia.Controls.Window{Width=856,Height=420,Content=ui};
  window.Show();
  var children=((Avalonia.Controls.Grid)ui.Children[0]).Children;
  var combo=children.OfType<Avalonia.Controls.ComboBox>().Single();
  var range=children.OfType<Keen.Game2.Client.UI.Library.Controls.ContentControls.PreciseControl>().Single();
  var input=(Avalonia.Controls.TextBox)range.Content;
  var apply=children.OfType<Avalonia.Controls.Button>().Single(x=>x.GetType()==typeof(Avalonia.Controls.Button));
  var broadcast=children.OfType<Avalonia.Controls.ToggleSwitch>().Single();
  var pick=Activator.CreateInstance(asm.GetType("Orbita.TerminalPick"),Guid.NewGuid());
  void Update(string key,int max){
    var view=JsonSerializer.Deserialize(JsonSerializer.Serialize(new Orbita.AntennaView(key,"Антенна","",Orbita.AntennaSettings.Normal,
      max,15,15,15,0,10000,"Работает",true,null,0,0,0)),asm.GetType("Orbita.AntennaView"));
    var reading=Activator.CreateInstance(asm.GetType("Orbita.TerminalReading"),pick,"test",1,view,Environment.TickCount64,false);
    type.GetMethod("Refresh",flags).Invoke(ui,new[]{reading});
  }
  Update("a",10);
  if(range.IsEnabled||apply.IsEnabled||combo.ItemCount!=4||combo.SelectedIndex!=0||
     (string)apply.Content!="Apply"||(string)((Avalonia.Controls.ComboBoxItem)combo.Items[1]).Content!="Passive radar")
     throw new Exception("Default radio");
  if(broadcast.IsChecked!=true||!children.OfType<Avalonia.Controls.TextBlock>().Any(c=>c.Text=="Enable Broadcasting"))
    throw new Exception("Default broadcast");
  combo.SelectedIndex=2;input.Text="50";broadcast.IsChecked=false;
  if(apply.IsEnabled)throw new Exception("Invalid range");
  input.Text="";if(apply.IsEnabled)throw new Exception("Empty range");
  input.Text="9";
  var right=range.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(c=>c.Name=="PART_PreciseControlRightButton");
  if(!ReferenceEquals(right.Command,range.RightCommand))throw new Exception("SE2 right arrow binding");
  right.Command.Execute(null);
  if(range.RightCommand.CanExecute(null))throw new Exception("Right arrow limit");
  Update("a",10);
  Orbita.AntennaSettings Draft(){
    var value=type.GetProperty("Settings",flags).GetValue(ui);
    return JsonSerializer.Deserialize<Orbita.AntennaSettings>(JsonSerializer.Serialize(value));
  }
  if(!range.IsEnabled||input.Text!="10"||!apply.IsEnabled||Draft()!=new Orbita.AntennaSettings("active",10,true))throw new Exception("Range or draft");
  Update("b",50);
  if(broadcast.IsChecked!=true||range.IsEnabled||apply.IsEnabled)throw new Exception("Switch radio");
  combo.SelectedIndex=1;input.Text="26";range.LeftCommand.Execute(null);
  if(Draft()!=new Orbita.AntennaSettings("passive",25,false))throw new Exception("Passive radar");
  combo.SelectedIndex=3;
  if(Draft()!=new Orbita.AntennaSettings("jam",25,false))throw new Exception("EW");
  ui=Localized(true);
  ui.Width=640;window.Content=ui;
  Update("ru",50);
  var ruFields=((Avalonia.Controls.Grid)ui.Children[0]).Children;
  var ruCombo=ruFields.OfType<Avalonia.Controls.ComboBox>().Single();
  ruCombo.SelectedIndex=2;
  ruFields.OfType<Avalonia.Controls.ToggleSwitch>().Single().IsChecked=false;
  if(!ruFields.OfType<Avalonia.Controls.TextBlock>().Any(c=>c.Text=="Включить вещание")||!Draft().Quiet)
    throw new Exception("Russian broadcast control");
  Avalonia.Threading.Dispatcher.UIThread.RunJobs();window.UpdateLayout();
  Console.WriteLine($"Terminal RU: {ui.Bounds.Width}px, dropdown {ruCombo.Bounds}");
  if(ruFields.OfType<Avalonia.Controls.TextBlock>().First().Text!="Режим радара"||
     (string)((Avalonia.Controls.ComboBoxItem)ruCombo.Items[2]).Content!="Активный радар"||
     ruCombo.Bounds.Left<200||ruCombo.Bounds.Right>640)throw new Exception("Russian terminal layout");
  window.Close();
  CheckPanel(false);
  CheckPanel(true);
  CheckPanel(false,true);
  void CheckPanel(bool wrapped,bool late=false){
  var panel=new Keen.Game2.Client.UI.TerminalScreen.ControlPanel.Views.BlockControlsScreen();
  if(panel.Content is not Avalonia.Controls.Grid root||root.RowDefinitions.Count!=7)throw new Exception("SE2 terminal layout");
  var access=Activator.CreateInstance(asm.GetType("Orbita.MapAccess"),true);
  access.GetType().GetMethod("Session",flags).Invoke(access,new object[]{true});
  var hostType=asm.GetType("Orbita.AntennaTerminal");
  using var host=(IDisposable)Activator.CreateInstance(hostType,flags,null,new[]{access},null);
  var dispatcher=Avalonia.Threading.Dispatcher.UIThread;
  dispatcher.RunJobs();
  var viewer=root.Children.OfType<Avalonia.Controls.ScrollViewer>().Single();
  var inspector=(Avalonia.Controls.ItemsControl)viewer.Content;
  inspector.MinHeight=183;
  // Subspace Drive and Laser Power Transmission prepend hidden sections at
  // construction. Build and Repair appends another one after initialization.
  Avalonia.Controls.StackPanel Wrap(bool prepend){
    var previous=(Avalonia.Controls.Control)viewer.Content;
    viewer.Content=null;
    var wrapper=new Avalonia.Controls.StackPanel();
    var other=new Avalonia.Controls.Border{IsVisible=false};
    wrapper.Children.Add(previous);
    wrapper.Children.Insert(prepend?0:1,other);
    viewer.Content=wrapper;
    return wrapper;
  }
  if(wrapped){Wrap(true);Wrap(true);}
  var testWindow=new Avalonia.Controls.Window{Width=887,Height=790,Content=panel};
  testWindow.Show();dispatcher.RunJobs();
  testWindow.UpdateLayout();
  var before=viewer.Bounds;
  if(hostType.GetField("screen",flags).GetValue(host)!=panel)throw new Exception($"SE2 terminal hook (wrapped={wrapped})");
  if(wrapped)Wrap(false);
  var original=viewer.Content;
  var originalChildren=(original as Avalonia.Controls.StackPanel)?.Children.ToArray();
  // Exercise the shipped SE2 control with a synthetic one-block selection.
  root.DataContext=null;
  var vm=(CP.ControlPanelViewModel)RuntimeHelpers.GetUninitializedObject(typeof(CP.ControlPanelViewModel));
  var item=(CP.ControlPanelEntityViewModel)RuntimeHelpers.GetUninitializedObject(typeof(CP.ControlPanelEntityViewModel));
  var guid=Guid.NewGuid();
  var model=new Keen.Game2.Simulation.StreamedUI.Terminal.ControlPanel.ControlPanelEntityModel{EntityId=new(guid)};
  item.GetType().GetField("<Model>k__BackingField",flags).SetValue(item,model);
  var selected=new Avalonia.Collections.AvaloniaList<CP.IControlPanelItem>{item};
  vm.GetType().GetField("<BlockTerminalSelection>k__BackingField",flags).SetValue(vm,selected);
  panel.DataContext=vm;
  void Tick()=>hostType.GetMethod("Tick",flags).Invoke(host,new object[]{null,null});
  Tick();
  pick=access.GetType().GetField("Terminal",flags).GetValue(access);
  if(pick==null||(Guid)pick.GetType().GetProperty("EntityGuid").GetValue(pick)!=guid)throw new Exception("SE2 selection");
  var view=JsonSerializer.Deserialize(JsonSerializer.Serialize(new Orbita.AntennaView("a","Антенна","",Orbita.AntennaSettings.Normal,
      10,15,15,15,0,10000,"Работает",true,null,0,0,0)),asm.GetType("Orbita.AntennaView"));
  var reading=Activator.CreateInstance(asm.GetType("Orbita.TerminalReading"),pick,"test",1,view,Environment.TickCount64,false);
  access.GetType().GetField("TerminalView",flags).SetValue(access,reading);
  Tick();dispatcher.RunJobs();
  var editor=(Avalonia.Controls.StackPanel)hostType.GetField("editor",flags).GetValue(host);
  if(root.RowDefinitions.Count!=7||editor?.IsVisible!=true||viewer.Content is not Avalonia.Controls.StackPanel list||
     !list.Children.Contains(editor)||viewer.Height!=545)throw new Exception("SE2 editor placement");
  if(wrapped&&(original!=list||!list.Children.Take(2).SequenceEqual(originalChildren)))
     throw new Exception("Other terminal sections changed");
  var controls=((Avalonia.Controls.Grid)editor.Children[0]).Children;
  testWindow.UpdateLayout();
  Console.WriteLine($"Terminal geometry ({(wrapped?"nested":late?"late":"vanilla")}): {before} -> {viewer.Bounds}, inspector {inspector.Bounds}, editor {editor.Bounds}");
  if(viewer.Bounds!=before||editor.Bounds.Y!=inspector.Bounds.Bottom||editor.Bounds.Bottom>viewer.Height||
     controls.Any(c=>c.GetValue(Avalonia.Controls.TextBlock.FontSizeProperty)!=24)||
     controls.Where(c=>Avalonia.Controls.Grid.GetColumn(c)==1).Any(c=>Math.Abs(c.Bounds.Width-454)>1||
        Math.Abs(c.Bounds.Left+viewer.Bounds.Left-391)>3))throw new Exception("SE2 geometry or typography");
  controls.OfType<Avalonia.Controls.ComboBox>().Single().SelectedIndex=1;
  ((Avalonia.Controls.TextBox)controls.OfType<Keen.Game2.Client.UI.Library.Controls.ContentControls.PreciseControl>().Single().Content).Text="7";
  var button=controls.OfType<Avalonia.Controls.Button>().Single(x=>x.GetType()==typeof(Avalonia.Controls.Button));
  button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
  var inbox=access.GetType().GetField("Radios",flags).GetValue(access);
  var req=inbox.GetType().GetField("pending",flags).GetValue(inbox);
  if(req==null||req.GetType().GetProperty("Pick",flags).GetValue(req)!=pick||
     !req.GetType().GetProperty("Settings",flags).GetValue(req).ToString().Contains("Km = 7"))throw new Exception("SE2 Apply");
  bool accepted=false;
  Func<object,Task<string>> acceptRadio=r=>{accepted=ReferenceEquals(req,r);return Task.FromResult<string>(null);};
  access.GetType().GetMethod("TakeRadio",flags).Invoke(access,new object[]{acceptRadio});
  if(!accepted)throw new Exception("In-game terminal rejected by map permissions");
  if(late){
    original=Wrap(false);
    dispatcher.RunJobs();
    Tick();
    if(viewer.Content!=original||!list.Children.Contains(editor))throw new Exception("Late wrapper lost antenna editor");
  }
  selected.Add(item);Tick();
  if(editor.IsVisible||viewer.Content!=original||wrapped&&!list.Children.SequenceEqual(originalChildren))
     throw new Exception("SE2 multi-selection or lost plugin controls");
  if(late&&(!list.Children.SequenceEqual(new[]{inspector})||
     ((Avalonia.Controls.StackPanel)original).Children[0]!=list))throw new Exception("Late wrapper lost inspector");
  panel.DataContext=null;
  testWindow.Close();dispatcher.RunJobs();
  if(root.RowDefinitions.Count!=7||root.Children.Contains(editor))throw new Exception("SE2 terminal cleanup");
  if(hostType.GetField("screen",flags).GetValue(host)!=null)throw new Exception("SE2 terminal detach");
  }
  Console.WriteLine("Terminal: SE2 styles, shared scroll, EN/RU, 4 modes, number field, arrows, broadcast, Apply and detach OK");
 }
 static void CheckAntennaStore(){
  var folder=Directory.CreateTempSubdirectory("orbita-radio-").FullName;
  var world=Guid.NewGuid();
  var path=Path.Combine(folder,world.ToString("N")+".json");
  var address=new Orbita.AntennaAddress(0,-54,13,2,Guid.NewGuid());
  var neighbor=address with {X=-53};
  var pending=new System.Collections.Generic.Dictionary<Orbita.AntennaAddress,Orbita.AntennaSettings>();
  const string raw="Связь [S]  1  [ORB:A25Q]";
  var desired=new Orbita.AntennaSettings("active",25,true);
  try{
   var first=Orbita.AntennaStore.Open(folder,world);
   foreach(var name in new[]{"Связь [ORB:A51]","Связь [ORB:P0]","Связь [ORB:X]","Связь [ORB:A10] 123","[ORB:Q]X","A[ORB:A5]","[S]"}){
    if(first.Resolve(address,50,name,pending,out var keep)!=Orbita.AntennaSettings.Normal||keep!=null||pending.Count!=0)
      throw new Exception("Invalid suffix modified");
   }
   if(first.Resolve(address,50,raw,pending,out var clean)!=desired||clean!=null||
      first.Resolve(neighbor,10,"[ORB:Q]",pending,out clean)!=new Orbita.AntennaSettings("radio",0,true)||
      clean!=null||pending.Count!=2||File.Exists(path))throw new Exception("Cleaned before commit");
   var persisted=first.Save(pending);
   pending.Clear();
   var reopened=Orbita.AntennaStore.Open(folder,world);
   if(reopened.Resolve(address,50,raw,pending,out clean)!=desired||clean!="Связь [S]  1 "||
      reopened.Resolve(neighbor,10,"[ORB:Q]",pending,out clean)?.Quiet!=true||clean!=""||
      reopened.Resolve(address,50,"Новое имя",pending,out clean)!=desired||clean!=null||
      pending.Count!=0||File.ReadAllText(path).Contains("[ORB:"))throw new Exception("Radio reload or cleanup");
   if(reopened.Get(address with {GridId=1})!=null||reopened.Get(address with {Definition=Guid.NewGuid()})!=null||
      Orbita.AntennaStore.Open(folder,Guid.NewGuid()).Get(address)!=null||
      Orbita.AntennaSettings.Legacy("[ORB:J10]",10,out _)!=new Orbita.AntennaSettings("jam",10,false))
       throw new Exception("Antenna key scope");
   var reset=reopened.Save(new(){{address,Orbita.AntennaSettings.Normal}});
   if(reset.Resolve(address,50,raw,pending,out clean)!=Orbita.AntennaSettings.Normal||clean!="Связь [S]  1 "||
      reset.Get(neighbor)?.Quiet!=true||pending.Count!=0)throw new Exception("Stale suffix overrode reset");
   try{persisted.Save(new(){{address,desired}});throw new Exception("Stale writer");}catch(IOException){}
   File.WriteAllText(path,"{broken");
   try{Orbita.AntennaStore.Open(folder,world);throw new Exception("Corrupt file");}catch(JsonException){}
   try{first.Save(new(){{address,desired}});throw new Exception("Overwrote corrupt file");}catch(IOException){}
   if(File.ReadAllText(path)!="{broken"||first.Resolve(address,50,raw,pending,out clean)!=desired||clean!=null)
      throw new Exception("Failed write lost legacy tag");
   Console.WriteLine("Antenna storage: migration, isolated worlds, rename, reload, stale save, reset and failed IO OK");
  }finally{File.Delete(path);Directory.Delete(folder);}
 }
 static void CheckContacts(Assembly asm){
  Type T(string s)=>asm.GetType("Orbita."+s,true);
  object Make(string name,params object[] args)=>Activator.CreateInstance(T(name),flags,null,args,null);
  object Read(string name,object value)=>JsonSerializer.Deserialize(JsonSerializer.Serialize(value),T(name));
  object Call(object x,string method,params object[] args)=>x.GetType().GetMethod(method,flags).Invoke(x,args);
  var log=Make("ContactLog");
  var links=Make("RadioLinks");
  var archive=Make("AsteroidArchive","",(Action<string>)(_=>{}));
  var result=(System.Collections.IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(T("Body")));
  void Begin(long game,long utc){result.Clear();Call(log,"Begin",null,game,utc);}
  void End(object book=null)=>Call(log,"Finish",result,100,links,archive,book);
  object Ship(string track,string kind,int blocks,double speed)=>Read("Body",new{Kind=kind,Name="Same",Track=track,Blocks=blocks,Speed=speed,X=123.25,Y=234,Z=35,Armed=true,Loot=true});
  var hit=Read("Sighting",new{Time=10000,Sources=new[]{"A"},Close=false});
  void See(object b)=>Call(log,"Record",b,hit,hit,links,true);
  var ship=Ship("gridid:1","ship",200,20);
  var baseGrid=Ship("gridid:2","building",200,0);
  Begin(0,10000);See(ship);See(baseGrid);See(Ship("gridid:3","ship",1,0));See(Ship("gridid:4","ship",50,0));End();
  if(result.Count!=0)throw new Exception("Live duplicate");
  Begin(0,999999);End();
  if(result.Count!=3)throw new Exception("Small debris archived or contacts aged on pause");
  foreach(var item in result){
   if(T("Body").GetProperty("Armed").GetValue(item)!=null||T("Body").GetProperty("Loot").GetValue(item)!=null)
    throw new Exception("Unknown equipment retained");
  }
  Begin(600000,1000000);End();if(result.Count!=3)throw new Exception("Debris expiry");
  Begin(1800000,1000001);End();if(result.Count!=2)throw new Exception("Moving expiry");
  Begin(86400000,1000002);End();if(result.Count!=1)throw new Exception("Stationary expiry");
  Begin(86400001,1000003);See(baseGrid);End();if(result.Count!=0)throw new Exception("Reacquisition");
  var station=Read("Body",new{Track="gridid:7",Kind="ship",Blocks=6,Speed=0,Name="Post"});
  Begin(86400002,1000004);See(baseGrid);See(station);End();
  var pinned=JsonSerializer.Deserialize("{\"Entries\":{\"gridid:7\":{\"Tags\":[\"a\"]}}}",T("Notebook"));
  Begin(87400002,1000005);See(baseGrid);End(pinned);if(result.Count!=1)throw new Exception("Pin expiry");
  Begin(87400003,1000006);See(baseGrid);
  Call(links,"Build",true,null,0d,0d,0d,0);
  var owners=(System.Collections.IDictionary)T("RadioLinks").GetField("Owner",flags).GetValue(links);
  owners["A"]=9;Call(log,"Grid",9,90,"Post",null);
  Call(log,"Record",ship,hit,null,links,true);End(pinned);
  if(result.Count!=1)throw new Exception("Radio leak");
  Begin(87410003,1000007);See(baseGrid);Call(log,"Grid",9,90,"Post",null);Call(links,"Build",true,null,0d,0d,0d,9);End(pinned);
  var delayed=result.Cast<object>().Single(b=>(string)T("Body").GetProperty("Track").GetValue(b)=="gridid:1");
  var echo=T("Body").GetProperty("Echo").GetValue(delayed);
  if(!(bool)T("Echo").GetProperty("Delayed").GetValue(echo)||(long)T("Echo").GetProperty("AgeMs").GetValue(echo)!=10000)
    throw new Exception("Delayed timestamp");
  Begin(87410004,1000008);
  See(Ship("gridid:1","ship",5,0));See(Ship("gridid:2","building",0,0));
  Call(log,"Retire","gridid:7");End(pinned);
  Begin(87410005,1000009);End(pinned);
  if(result.Count!=0)throw new Exception("Shrinking, empty or destroyed pinned grid retained");
  Begin(87410006,1000010);Call(links,"Build",true,null,0d,0d,0d,0);
  owners["A"]=9;Call(log,"Grid",9,90,"Post",null);
  Call(log,"Record",ship,hit,null,links,true);Call(log,"Record",Ship("gridid:8","ship",5,1),hit,null,links,true);
  Call(log,"Retire","gridid:1");See(station);End();
  Begin(87410007,1000011);Call(log,"Grid",9,90,"Post",null);Call(links,"Build",true,null,0d,0d,0d,9);End();
  if(result.Count!=1||(string)T("Body").GetProperty("Track").GetValue(result[0])!="gridid:7")
    throw new Exception("Delayed report resurrected destroyed grid or removed unrelated contact");
  Console.WriteLine("Contacts: 0-5 blocks excluded, 6 retained, pinned and delayed destruction OK");
  Begin(87410008,1000012);
  See(ship);Call(log,"Record",Ship("gridid:11","ship",20,30),hit,hit,links,false);End();
  Begin(87410009,1000013);End();
  bool Forecast(string key){
    var item=result.Cast<object>().Single(x=>(string)T("Body").GetProperty("Track").GetValue(x)==key);
    return (bool)T("Echo").GetProperty("Forecast").GetValue(T("Body").GetProperty("Echo").GetValue(item));
  }
  if(!Forecast("gridid:1")||Forecast("gridid:11")||Forecast("gridid:7"))throw new Exception("Unpowered drift or stationary forecast");
  Begin(87410010,1000014);Call(log,"Record",ship,hit,hit,links,false);End();
  Begin(87410011,1000015);End();
  if(Forecast("gridid:1"))throw new Exception("Outdated power sample");
  Console.WriteLine("Contacts: powered motion, unpowered drift, power loss and stopped ship OK");
  // Finish reading the archive after a destruction callback, before the next sweep.
  var rows=JsonSerializer.Deserialize(JsonSerializer.Serialize(new[]{
    new{Target=ship,At=1,Stamp=1,Outbox=(int?)null},
    new{Target=ship,At=1,Stamp=1,Outbox=(int?)90},
    new{Target=Ship("gridid:9","building",5,0),At=1,Stamp=1,Outbox=(int?)null},
    new{Target=Ship("gridid:10","ship",1,0),At=1,Stamp=1,Outbox=(int?)90},
    new{Target=baseGrid,At=1,Stamp=1,Outbox=(int?)null}
  }),T("Report").MakeArrayType());
  log=Make("ContactLog");
  T("ContactLog").GetField("loading",flags).SetValue(log,
    typeof(Task).GetMethod("FromResult").MakeGenericMethod(rows.GetType()).Invoke(null,new[]{rows}));
  Call(log,"Retire","gridid:1");Begin(100,100);End();
  if(result.Count!=1||(string)T("Body").GetProperty("Track").GetValue(result[0])!="gridid:2"||
     ((System.Collections.IDictionary)T("ContactLog").GetField("pending",flags).GetValue(log)).Count!=0)
    throw new Exception("Archive load restored a destroyed grid or old fragments");
  Console.WriteLine("Contacts: asynchronous reload, legacy fragments and queued reports OK");
  var sim=Assembly.Load("Game2.Simulation");
  var gridType=sim.GetType("Keen.Game2.Simulation.WorldObjects.CubeGrids.CubeGridComponent",true);
  var grid=RuntimeHelpers.GetUninitializedObject(gridType);
  var sessionType=Assembly.Load("VRage.Core.Game").GetType("Keen.VRage.Core.Game.Systems.Session",true);
  var session=RuntimeHelpers.GetUninitializedObject(sessionType);
  var queue=new System.Collections.Concurrent.ConcurrentQueue<string>();
  var lifetime=Make("GridLifetime",session,grid,"gridid:89",queue);
  var eventType=gridType.GetNestedType("BlocksChangedArgs",flags);
  void Changed(bool all){
    var change=Activator.CreateInstance(eventType);
    eventType.GetField("AllBlocksRemoved",flags).SetValue(change,all);
    Call(lifetime,"BlocksChanged",null,change);
  }
  Changed(true); // session unloading
  var token=sessionType.GetField("_lifetime",flags);
  token.SetValue(session,RuntimeHelpers.GetUninitializedObject(token.FieldType));
  Changed(false);
  gridType.GetField("GridClosing",flags).SetValue(grid,true);Changed(true);
  gridType.GetField("GridClosing",flags).SetValue(grid,false);
  if(!queue.IsEmpty)throw new Exception("Partial change or session unload reported as destruction");
  Changed(true);Changed(true);
  if(!queue.TryDequeue(out string retired)||retired!="gridid:89"||!queue.IsEmpty)throw new Exception("Last block removal");
  Call(Make("GridLifetime",session,grid,"gridid:90",queue),"DestroyedGrid",new object[]{null});
  if(!queue.TryDequeue(out retired)||retired!="gridid:90")throw new Exception("Explosion");
  Call(grid,"SetRemovedByManagedArea");
  Call(Make("GridLifetime",session,grid,"gridid:91",queue),"DestroyedGrid",new object[]{null});
  if(!queue.IsEmpty)throw new Exception("Managed area unload");
  Console.WriteLine("Grid lifetime callbacks: last block, explosion, unloading, partial changes and duplicate signals OK");
  var inside=T("FieldSurvey").GetMethod("Inside",flags);
  bool Inside(int x,double radius)=>(bool)inside.Invoke(null,new object[]{new Vector3I(x,0,0),16d,1d,radius});
  if(!Inside(0,16)||Inside(8,16)||Inside(0,14))throw new Exception("Cell clipping");
  Console.WriteLine("Contacts: game clock, identity, TTL, tags, delayed reports, hidden gear, cell clipping OK");
 }
 static void CheckIdentification(Orbita.AntennaView sample,Orbita.AntennaView passiveSample){
  var receiver=new Orbita.Receiver();
  Orbita.Sighting Contact(Orbita.AntennaView antenna,double offset,double playerDistance,double noise=0){
    receiver.Begin(1,10000,new(){{1,[antenna]}},_=>1,null,true,antenna.X+offset-playerDistance,0,0,1);
    return receiver.Receive(receiver.Radar.Observe(311,antenna.X+offset,0,0,100,playerDistance,noise));
  }
  var active=sample with {Key="active",X=15000};
  var passive=active with {Settings=passiveSample.Settings};
  if(Contact(active,1547,1568.5) is not {Close:false,Identified:true}||
     Contact(active,5000,20000) is not {Close:false,Identified:true}||
     Contact(active,5000.01,20000) is not {Identified:false}||
     Contact(active,5488.4,1568.5) is not {Identified:false}||
     Contact(active,6000,1000) is not {Close:true,Identified:true}||
     Contact(passive,1,1001) is not {Identified:false}||
     Contact(passive,8000,1000) is not {Identified:true}||
     Contact(active with {Settings=new("active",1,false)},1000,20000) is not {Identified:true}||
     Contact(active with {Settings=new("active",5,false)},2500,20000) is not {Identified:true}||
     Contact(active with {Settings=new("active",5,false)},2501,20000) is not {Identified:false}||
     Contact(active,4000,20000,1)!=null||Contact(active with {Ready=false},1,20000)!=null)
     throw new Exception("Personal and active radar identification ranges");
  // A disconnected active post must not upgrade a passive or distant report.
  Orbita.Sighting Mixed(bool linked){
    receiver.Begin(1,20000,new(){{1,[passive with {Key="near"}]},{2,[active with {BroadcastMeters=linked?20000:0}]},
      {3,[active with {Key="far",X=9000}]}},_=>1,null,true,0,0,0,1);
    return receiver.Receive(receiver.Radar.Observe(311,15500,0,0,100,15500));
  }
  if(Mixed(false) is not {Identified:false,Sources.Length:2}||Mixed(true) is not {Identified:true,Sources.Length:3}||
     Mixed(false) is not {Identified:false})throw new Exception("Identification relay isolation");
  Console.WriteLine("Identification: Prospector Base, half range, minimum, personal, passive, power, jamming and mixed uplinks OK");
 }
 static void CheckRadioPair(Assembly asm){
  var sample=new Orbita.AntennaView("","A","",new("active",10,false),10,15,250,250,235,10000,"",true,null,0,0,0);
  var passiveSample=sample with {Settings=new("passive",10,false)};
  var relay=new Orbita.RadioLinks();
  var post=sample with {X=18000,Key="post"};
  var bridge=sample with {X=9000,Key="bridge"};
  var peer=new Orbita.Receiver();
  bool Sees(long observer,Func<long,long,bool> share){
    peer.Begin(observer,1000,new(){{1,[post]}},id=>100,share,false,0,0,0,0);
    return peer.Receive(peer.Radar.Observe(5,18000,0,0,1,18000))!=null;
  }
  if(!Sees(100,null)||Sees(200,null)||!Sees(200,(a,b)=>a==100&&b==200)||
     Sees(200,null)||Sees(0,(a,b)=>true))throw new Exception("Receiver grant isolation");
  Console.WriteLine("Receiver: owner, explicit faction grant, revocation, anonymous denial OK");
  relay.Build(true,new(){{1,[post]},{2,[bridge]}},0,0,0,0);
  if(!relay.CanSend(1))throw new Exception("Relay");
  relay.Build(true,new(){{1,[post]},{2,[bridge with {Settings=new("active",10,true)}]}},0,0,0,0);
  if(relay.CanSend(1)||relay.CanSend(2))throw new Exception("Quiet relay");
  var jam=sample with {Settings=new("jam",10,true)};
  if(jam.Settings.Extra(10)!=335||!jam.Emitting||Orbita.Spectrum.Strength([jam,jam])!=1||
    Orbita.Spectrum.Strength([jam with {Ready=false}])!=0||!sample.Detects(2000,0,0,1,1)||
    sample.Detects(2001,0,0,1,1)||!sample.Detects(3000,0,0,100,1))throw new Exception("EW");
  Console.WriteLine("Radio links: relay, radio silence, jammer power, no stacking, 2 km floor OK");
  var radar=new Orbita.RadarNetwork();
  radar.Begin(0,null);
  if(radar.Observe(3,1,2,3,100,1001)!=null||radar.Observe(0,0,0,0,0,1000)?.Close!=true)
      throw new Exception("Personal range");
  CheckIdentification(sample,passiveSample);
  var east=sample with {Key="east",X=30000};
  var west=passiveSample with {Key="west",X=20000};
  radar.Begin(10000,new(){{1,[east]},{2,[west]}});
  var both=radar.Observe(0,25000,0,0,100,25000);
  radar.Observe(0,25000,0,0,100,25000);
  if(both?.Sources.Length!=2||both.Close||radar.Counts().Values.Any(s=>s.Total!=1)||
     radar.Observe(3,25000,0,0,1,25000)?.Sources.Single()!="east"||
     radar.Observe(3,40001,0,0,100,40001)!=null)throw new Exception("Overlap or passive signature");
  radar.Begin(10001,new(){{1,[east with {Ready=false}]},{2,[west]}});
  if(radar.Observe(0,25000,0,0,100,25000)?.Sources.Single()!="west"||
     radar.Observe(3,25000,0,0,1,25000)!=null)throw new Exception("Power loss");
  radar.Begin(10002,null);
  if(radar.Observe(0,25000,0,0,100,25000)!=null)throw new Exception("Stale sample");
  var array=Enumerable.Range(0,12).Select(i=>east with {Key="station"+i,X=(i-6)*50000}).ToArray();
  var watch=System.Diagnostics.Stopwatch.StartNew();
  int total=0;
  for(int pass=0;pass<32;pass++){
    radar.Begin(20000+pass*1000,new(){{1,array}});
    for(int i=-5000;i<5000;i++)if(radar.Observe(0,i*100,0,0,0,Math.Abs(i*100))!=null)total++;
  }
  if(total!=32*12*201)throw new Exception("Coverage gaps at cell boundaries: "+total);
  Console.WriteLine($"Radar network: 10000 targets / 12 sensors, {watch.Elapsed.TotalMilliseconds/32:F2} ms/frame, overlap, loss, debris and cells OK");
  if(!sample.Detects(10000,0,0,1)||sample.Detects(10001,0,0,100)||passiveSample.Detects(2000,0,0,1)||
     !passiveSample.Detects(2000,0,0,100)||(sample with {Ready=false}).Detects(1,1,1,100)||
     (sample with {Settings=new("jam",10,false)}).Detects(1,1,1,100))throw new Exception("Radio coverage");
  foreach(var max in new[]{10,25,50}){
   int prior=0;
   for(int km=1;km<=max;km++){
    var active=new Orbita.AntennaSettings("active",km,false);
    var passive=new Orbita.AntennaSettings("passive",km,true);
    if(active.Extra(max)<prior||passive.Extra(max)>=active.Extra(max))throw new Exception("Radio power curve");
    prior=active.Extra(max);
    if(Orbita.AntennaSettings.Legacy($"Связь [S] 1 [ORB:A{km}]",max,out var original)!=active||original!="Связь [S] 1"||
       Orbita.AntennaSettings.Legacy($"[ORB:P{km}Q]",max,out original)!=passive||original!="")throw new Exception("Legacy radio import");
   }
   if(prior!=(max==50?4850:max==25?1450:235))throw new Exception("Radio peak");
  }
  var game=Assembly.Load("Game2.Simulation");
  Type Component(string name)=>game.GetType("Keen.Game2.Simulation."+name,true);
  object Blank(Type t)=>RuntimeHelpers.GetUninitializedObject(t);
  var rt=Component("GameSystems.Antennas.AntennaComponent");
  var pt=Component("WorldObjects.CubeBlocks.PowerableBlockComponent");
  var radio=rt.GetField("Definition",flags|BindingFlags.DeclaredOnly);
  var power=pt.GetField("Definition",flags|BindingFlags.DeclaredOnly);
  var range=radio.FieldType.GetProperty("MaxBroadcastRange",flags);
  var consumption=power.FieldType.GetProperty("ConsumedResource",flags);
  var type=asm.GetType("Orbita.AntennaHardware");
  foreach(var initial in new[]{15,150}){
   var unit=Blank(Nullable.GetUnderlyingType(consumption.PropertyType));
   unit.GetType().GetField("Amount").SetValue(unit,(FixedPoint)initial);
   var watts=Blank(power.FieldType);consumption.SetValue(watts,unit);
   var link=Blank(radio.FieldType);range.SetValue(link,10000f);
   var a=Blank(pt);var b=Blank(pt);power.SetValue(a,watts);power.SetValue(b,watts);
   var x=Blank(rt);var y=Blank(rt);radio.SetValue(x,link);radio.SetValue(y,link);
   var device=Activator.CreateInstance(type,flags,null,new[]{a,x},null);
   double Read(object part)=>(double)(FixedPoint)pt.GetMethod("RecomputeConsumedResource",flags).Invoke(part,null);
   int limit=initial==15?10:50;
   var modes=new (string Mode,int Km,int Expected)[]{
    ("radio",0,initial),("passive",limit,initial==15?65:1150),
    ("active",limit/2,initial==15?69:1390),("active",limit,initial==15?250:5000),
    ("jam",limit,initial==15?350:7000),("radio",0,initial)
   };
   foreach(var (mode,km,expected) in modes){
    int kw=new Orbita.AntennaSettings(mode,km,false).Extra(limit);
    type.GetMethod("SetDemand",flags).Invoke(device,new object[]{kw});
    if(Read(a)!=expected||Read(b)!=initial)throw new Exception($"Antenna {mode} {km} km: {Read(a)} / {expected}");
   }
   foreach(int kw in new[]{0,40,1400,1400,0}){
    type.GetMethod("SetDemand",flags).Invoke(device,new object[]{kw});
    if(Read(a)!=initial+kw||Read(b)!=initial)throw new Exception("Shared power changed");
   }
   if(!ReferenceEquals(power.GetValue(a),watts))throw new Exception("Power was not restored");
   var marker=Blank(typeof(GPSMarker));
   foreach(bool quiet in new[]{true,false}){
    type.GetMethod("SetBroadcast",flags).Invoke(device,new object[]{quiet,marker});
    if((float)range.GetValue(radio.GetValue(x))!=(quiet?0f:10000f)||(float)range.GetValue(radio.GetValue(y))!=10000f)
     throw new Exception("Shared broadcast range changed");
   }
  }
  Console.WriteLine("Radio: two isolated SE2 components, 15/150 kW, demand, range and restore OK");
 }
 static void CheckArmor(Assembly asm,string game){
  var root=Path.Combine(game,"..","GameData","Vanilla","Content","Armors");
  if(!Directory.Exists(root)){Console.WriteLine("Skipped armor assets (no local GameData)");return;}
  var read=asm.GetType("Orbita.ArmorGeometry").GetMethod("FromModel",flags);
  var manager=Keen.VRage.Library.Reflection.MetadataManager.Instance;
  var alloc=Keen.VRage.Library.Memory.BumpAllocator.Instance;
  if(!alloc.Initialized)alloc.Initialize();
  manager.PushContext(typeof(Vector3).Assembly,typeof(Keen.VRage.Game.Armor.Data.ArmorBlockModel).Assembly);
  int checks=0;
  try{
   foreach(var (name,vertices) in new[]{("Slope",6),("Corner",4),("InvertedCorner",7),("Cube",0)})
   foreach(int cm in new[]{50,250}){
    var file=Path.Combine(root,name,cm.ToString(),name+"_"+cm+".armblock");
    using var stream=File.OpenRead(file);
    var model=Keen.VRage.Game.Armor.Data.ArmorBlockModel.Load(stream,file);
    int side=cm/25;
    var size=new Vector3I(side);
    var center=new Vector3(side*.5f);
    float[][] Extract(IntegerOrientation rot)=>(float[][])read.Invoke(null,new object[]{model,rot,size});
    var reference=Extract(IntegerOrientation.Identity);
    foreach(var f in Enum.GetValues<Base6Directions.Direction>())
    foreach(var u in Enum.GetValues<Base6Directions.Direction>()){
     if((int)f>=6||(int)u>=6||Vector3.Dot(Base6Directions.GetVector(f),Base6Directions.GetVector(u))!=0)continue;
     var rotation=new IntegerOrientation(f,u);
     var parts=Extract(rotation);
     checks++;
     if(vertices==0){if(parts!=null)throw new Exception("Plain cube changed");continue;}
     if(parts?.Length!=1||parts[0].Length!=vertices*3)throw new Exception("Wrong armor shape "+file);
     var v=parts[0];var inv=rotation.GetInverse().GetMatrix();
     for(int i=0;i<v.Length;i+=3){
      var p=new Vector3(v[i],v[i+1],v[i+2]);
      var local=Vector3.TransformNormal(p-center,inv)+center;
      if(local!=new Vector3(reference[0][i],reference[0][i+1],reference[0][i+2]))throw new Exception("Wrong armor orientation "+file);
     }
    }
   }
   if(checks!=192)throw new Exception("Missing rotations "+checks);
   Console.WriteLine("Armor: 192 checks, 50/250 cm, slope, corner, inverted corner, cube, 24 orientations OK");
  }finally{manager.PopContext();}
 }
 static void CheckReplay(object server,FieldInfo field,HttpClient client,object original,string[] files){
  var options=new JsonSerializerOptions(JsonSerializerDefaults.Web);
  var merged=new System.Collections.Generic.Dictionary<int,string>();
  string cursor="0";
  foreach(string file in files){
   var raw=File.ReadAllBytes(file);
   var replay=JsonSerializer.Deserialize(raw,field.FieldType,options);
   using var input=JsonDocument.Parse(raw);
   if(input.RootElement.TryGetProperty("detail",out var prior)&&prior.ValueKind==JsonValueKind.Object&&
      prior.TryGetProperty("regions",out var grid)&&grid.ValueKind==JsonValueKind.Array&&
      prior.TryGetProperty("sites",out var originalSites)&&originalSites.ValueKind==JsonValueKind.Array){
     var card=field.FieldType.GetProperty("Detail").GetValue(replay);
     card.GetType().GetProperty("DetectorSurvey").SetValue(card,true);
     var packed=JsonSerializer.SerializeToUtf8Bytes(replay,field.FieldType,options);
     using var compact=JsonDocument.Parse(packed);
     var detail=compact.RootElement.GetProperty("detail");
     if(detail.TryGetProperty("regions",out _)||detail.GetProperty("sites").GetArrayLength()!=originalSites.GetArrayLength())
        throw new Exception("Survey data loss");
     Console.WriteLine($"Survey snapshot: {grid.GetArrayLength()} cells, {originalSites.GetArrayLength()} sites, {raw.Length} -> {packed.Length} bytes");
   }
   // Replay recorded bodies in the test server's current session and revision.
   var gate=server.GetType().GetField("Access",flags).GetValue(server);
   field.FieldType.GetProperty("Mode").SetValue(replay,gate.GetType().GetField("Mode",flags).GetValue(gate));
   field.SetValue(server,replay);
   const string url="/api/world?focus=0&view=replay";
   var full=client.GetByteArrayAsync(url).Result;
   using var req=new HttpRequestMessage(HttpMethod.Get,url);
   req.Headers.Add("X-Orbita-Since",cursor);
   using var response=client.Send(req);
   var bytes=response.Content.ReadAsByteArrayAsync().Result;
   using var patch=JsonDocument.Parse(bytes);
   var frame=patch.RootElement.GetProperty("changes");
   if(frame.GetProperty("since").ValueKind==JsonValueKind.Null)merged.Clear();
   else if(frame.GetProperty("since").GetString()!=cursor)throw new Exception("Wrong base");
   cursor=frame.GetProperty("cursor").GetString();
   foreach(var id in frame.GetProperty("removed").EnumerateArray())merged.Remove(id.GetInt32());
   var changes=patch.RootElement.GetProperty("bodies");
   foreach(var b in changes.EnumerateArray())merged[b.GetProperty("id").GetInt32()]=b.GetRawText();
   using var baseline=JsonDocument.Parse(full);
   var bodies=baseline.RootElement.GetProperty("bodies");
   if(merged.Count!=bodies.GetArrayLength()||bodies.EnumerateArray().Any(b=>merged[b.GetProperty("id").GetInt32()]!=b.GetRawText()))
     throw new Exception("Replay differs from full capture");
   Console.WriteLine($"Replay {Path.GetFileName(file)}: {changes.GetArrayLength()}/{merged.Count} objects, {bytes.Length}/{full.Length} bytes OK");
  }
  field.SetValue(server,original);
 }
 static void CheckAntennaApi(object server,FieldInfo field,HttpClient client,object original,object access){
  var key=Guid.NewGuid().ToString("N");
  var list=new[]{new{key,maxKm=10}};
  var snapshot=new{worldKey="one",sessionKey="s",bodies=new[]{
   new{id=1,kind="ship",relation="own",antennas=list},new{id=2,kind="ship",relation="ally",antennas=list}}};
  field.SetValue(server,JsonSerializer.Deserialize(JsonSerializer.Serialize(snapshot),field.FieldType,new JsonSerializerOptions(JsonSerializerDefaults.Web)));
  var mode=access.GetType().GetField("Mode",flags);
  var originalMode=mode.GetValue(access);
  async Task<HttpResponseMessage> Send(int id=1,int km=10,string session="s",string action="passive",string token=null,long? revision=4){
   using var req=new HttpRequestMessage(HttpMethod.Post,"/api/antenna");
   req.Headers.Add("Origin","http://127.0.0.1:18743");
   req.Content=new StringContent(JsonSerializer.Serialize(new{id,sessionKey=session,key=token??key,revision,pick=new{entityGuid=Guid.NewGuid()},
       settings=new{mode=action,km,quiet=true}}),System.Text.Encoding.UTF8,"application/json");
   return await client.SendAsync(req);
  }
  try{
   if((int)Send().Result.StatusCode!=403)throw new Exception("Antenna outside single player");
   mode.SetValue(access,Activator.CreateInstance(mode.FieldType,new object[]{true,false,4L}));
   foreach(var kind in new[]{"radio","active","passive","jam"}){
    using var denied=Send(action:kind,km:kind=="radio"?0:7).Result;
    if((int)denied.StatusCode!=403)throw new Exception("Ordinary web edit "+kind);
   }
   mode.SetValue(access,Activator.CreateInstance(mode.FieldType,new object[]{true,true,4L}));
   foreach(var req in new[]{Send(id:2),Send(km:0),Send(km:11),Send(session:"x"),Send(action:"bad"),Send(token:"bad"),Send(revision:3),Send(revision:null)}){
    using var response=req.Result;
    if((int)response.StatusCode!=403)throw new Exception("Antenna authorization or range");
   }
   var inbox=access.GetType().GetField("Radios",flags).GetValue(access);
   var take=access.GetType().GetMethod("TakeRadio",flags);
   int applied=0;
   Func<object,Task<string>> accept=r=>{applied++;return Task.FromResult<string>(null);};
   foreach(bool revoke in new[]{false,true}){
    var pending=Send();
    if(!SpinWait.SpinUntil(()=>inbox.GetType().GetField("pending",flags).GetValue(inbox)!=null,2000))
        throw new Exception("Missing admin radio job");
    if(revoke){
      var change=access.GetType().GetMethod("Switch",flags);
      if(!(bool)change.Invoke(access,new object[]{false,4L})||!(bool)change.Invoke(access,new object[]{true,5L}))
        throw new Exception("Radio mode transition");
    }
    take.Invoke(access,new object[]{accept});
    using var response=pending.Result;
    using var reply=JsonDocument.Parse(response.Content.ReadAsStringAsync().Result);
    if(!response.IsSuccessStatusCode||reply.RootElement.GetProperty("ok").GetBoolean()==revoke||applied!=1)
       throw new Exception("Admin radio queue revision check");
   }
   Console.WriteLine("Antenna API: normal denied, admin allowed, stale queue, forged pick, ownership, session and range OK");
  }finally{mode.SetValue(access,originalMode);field.SetValue(server,original);}
 }
 static void CheckGpsApi(object server,FieldInfo field,HttpClient client,object original,object access){
  var opts=new JsonSerializerOptions(JsonSerializerDefaults.Web);
  var snapshot=new {worldKey="one",sessionKey="session",gpsReady=true,time=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
    bodies=new object[]{new {id=25,kind="asteroid",gps="published"},new {id=26,kind="gps",gps="existing"}}};
  var current=JsonSerializer.Deserialize(JsonSerializer.Serialize(snapshot),field.FieldType,opts);
  var cards=field.FieldType.GetProperty("Cards",flags);
  cards.SetValue(current,JsonSerializer.Deserialize("{\"25\":{\"id\":25,\"sites\":[{\"gps\":\"ore\"}]}}",cards.PropertyType,opts));
  field.SetValue(server,current);
  var inbox=access.GetType().GetField("Gps",flags).GetValue(access);
  var take=inbox.GetType().GetMethod("Take",flags);
  async Task<HttpResponseMessage> Send(string action,string site=null,int id=25,string session="session"){
   using var req=new HttpRequestMessage(HttpMethod.Post,"/api/gps");
   req.Headers.Add("Origin","http://127.0.0.1:18743");
   req.Content=new StringContent(JsonSerializer.Serialize(new{id,worldKey="one",sessionKey=session,action,site}),System.Text.Encoding.UTF8,"application/json");
   return await client.SendAsync(req);
  }
  foreach(var rejected in new[]{Send("copy","fake"),Send("copy",session:"old"),Send("copy",id:12),Send("add"),Send("bad")}){
   using var response=rejected.Result;
   if((int)response.StatusCode!=409)throw new Exception("GPS source restriction");
  }
  var mode=access.GetType().GetField("Mode",flags);
  var originalMode=mode.GetValue(access);
  mode.SetValue(access,Activator.CreateInstance(mode.FieldType,new object[]{true,false,0L}));
  using var existing=Send("add",id:26).Result;
  if((int)existing.StatusCode!=409)throw new Exception("Existing GPS");
  foreach(var verb in new[]{"copy","add"})foreach(var site in new string[]{null,"ore"}){
   string received=null;
   Func<object,Task<string>> accept=job=>{
    received=(string)job.GetType().GetProperty("Text",flags).GetValue(job);
    return Task.FromResult<string>(null);
   };
   var pending=Send(verb,site);
   if(!SpinWait.SpinUntil(()=>(bool)take.Invoke(inbox,new object[]{accept}),2000))throw new Exception("GPS not queued");
   using var response=pending.Result;
   if(!response.IsSuccessStatusCode||received!=(site??"published"))throw new Exception("GPS wrong target");
  }
  mode.SetValue(access,originalMode);
  field.SetValue(server,original);
  Console.WriteLine("GPS API: snapshot targets, session, normal mode and published deposits OK");
 }
 static void CheckArchiveApi(object server,FieldInfo field,HttpClient client,object original,object access){
  var snapshot=new {worldKey="one",sessionKey="session",bodies=new object[]{
    new {id=25,kind="asteroid",source="archive",lastSeen=500L},
    new {id=26,kind="asteroid",source="server"},new {id=27,kind="ship",source="archive",lastSeen=500L}
  }};
  field.SetValue(server,JsonSerializer.Deserialize(JsonSerializer.Serialize(snapshot),field.FieldType,new JsonSerializerOptions(JsonSerializerDefaults.Web)));
  var inbox=access.GetType().GetField("Removals",flags).GetValue(access);
  var take=inbox.GetType().GetMethod("Take",flags);
  async Task<HttpResponseMessage> Send(int id=25,string world="one",string session="session",long seen=500){
   using var req=new HttpRequestMessage(HttpMethod.Post,"/api/archive/remove");
   req.Headers.Add("Origin","http://127.0.0.1:18743");
   req.Content=new StringContent(JsonSerializer.Serialize(new{id,worldKey=world,sessionKey=session,lastSeen=seen}),System.Text.Encoding.UTF8,"application/json");
   return await client.SendAsync(req);
  }
  foreach(var bad in new[]{Send(26),Send(27),Send(world:"other"),Send(session:"old"),Send(seen:499),Send(404)}){
   using var response=bad.Result;
   if((int)response.StatusCode!=409)throw new Exception("Archive stale request");
  }
  var saved=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
  Func<object,Task<string>> accept=r=>saved.Task;
  var pending=Send();
  if(!SpinWait.SpinUntil(()=>(bool)take.Invoke(inbox,new object[]{accept}),2000)||pending.IsCompleted)
    throw new Exception("Archive inbox did not wait for save");
  saved.SetResult(null);
  using var ok=pending.Result;
  if(!ok.IsSuccessStatusCode||!JsonDocument.Parse(ok.Content.ReadAsStringAsync().Result).RootElement.GetProperty("ok").GetBoolean())
   throw new Exception("Archive save acknowledgement");
  field.SetValue(server,original);
  Console.WriteLine("Archive API: world, session, timestamp, archived asteroid and disk acknowledgement OK");
 }
 static void CheckPrivacy(object server,FieldInfo field,HttpClient client,object original,object access){
  var options=new JsonSerializerOptions(JsonSerializerDefaults.Web);
  var state=JsonSerializer.Deserialize("""
   {"worldKey":"one","sessionKey":"privacy","bodies":[
    {"id":4,"kind":"ship","relation":"own","radar":{"guns":2}},
    {"id":5,"kind":"building","relation":"ally","radar":{"guns":12},"size":{"x":3,"y":4,"z":5},"armed":true},
    {"id":7,"kind":"grid","piloted":true,"radar":{"guns":6}}]}
   """,field.FieldType,options);
  var cards=field.FieldType.GetProperty("Cards",flags);
  cards.SetValue(state,JsonSerializer.Deserialize("""
   {"4":{"id":4,"systems":{"mass":500}},"5":{"id":5,"note":"private","systems":{"mass":1000}},"7":{"id":7,"note":"private"}}
   """,cards.PropertyType,options));
  var mode=access.GetType().GetField("Mode",flags);
  var prior=mode.GetValue(access);
  string cursor="0";
  try{
   field.SetValue(server,state);
   foreach(bool full in new[]{false,true,false}){
    mode.SetValue(access,Activator.CreateInstance(mode.FieldType,new object[]{true,full,11L}));
    using var req=new HttpRequestMessage(HttpMethod.Get,"/api/world?focus=5&watch=4,5&view=privacy");
    req.Headers.Add("X-Orbita-Since",cursor);
    using var response=client.Send(req);
    var packet=JsonDocument.Parse(response.Content.ReadAsStringAsync().Result).RootElement;
    cursor=packet.GetProperty("changes").GetProperty("cursor").GetString();
    var bodies=packet.GetProperty("bodies").EnumerateArray().ToDictionary(b=>b.GetProperty("id").GetInt32());
    if(bodies[5].TryGetProperty("radar",out _)!=full||bodies[7].TryGetProperty("radar",out _)!=full||
       !bodies[5].GetProperty("armed").GetBoolean()||bodies[5].GetProperty("size").GetProperty("z").GetInt32()!=5||
       packet.GetProperty("fleet").TryGetProperty("5",out _)!=full||!packet.GetProperty("fleet").TryGetProperty("4",out _)||
       packet.ToString().Contains("private")!=full)throw new Exception("Grid privacy across mode change");
    var group=JsonDocument.Parse(client.GetStringAsync("/api/world?focus=0&members=4,5,7&view=mixed").Result).RootElement;
    if(group.GetProperty("members").GetArrayLength()!=(full?3:1)||group.ToString().Contains("private")!=full)
     throw new Exception("Mixed membership");
    using var layout=client.GetAsync("/api/layout?5&privacy&"+Guid.NewGuid().ToString("N")).Result;
    if((int)layout.StatusCode!=(full?200:403))throw new Exception("Layout privacy");
   }
   Console.WriteLine("Privacy: own, ally, unknown pilot, mixed group, fleet, radar deltas and layout OK");
  }finally{field.SetValue(server,original);mode.SetValue(access,prior);}
 }
 static void CheckUpdates(object server,FieldInfo field,HttpClient client,object original){
  var options=new JsonSerializerOptions(JsonSerializerDefaults.Web);
  string cursor="0";
  JsonElement Poll(string body,string session="a",long age=0){
   long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
   var state=JsonSerializer.Deserialize("{\"worldKey\":\"one\",\"sessionKey\":\""+session+"\",\"time\":"+now+",\"bodies\":"+body+"}",field.FieldType,options);
   var cards=field.FieldType.GetProperty("Cards",flags);
   cards.SetValue(state,JsonSerializer.Deserialize("{\"4\":{\"id\":4,\"systems\":{\"time\":"+(now-age)+"}}}",cards.PropertyType,options));
   field.SetValue(server,state);
   using var req=new HttpRequestMessage(HttpMethod.Get,"/api/world?focus=4&watch=4&view=delta");
   req.Headers.Add("X-Orbita-Since",cursor);
   using var response=client.Send(req);
   response.EnsureSuccessStatusCode();
   var d=JsonDocument.Parse(response.Content.ReadAsStringAsync().Result).RootElement;
   cursor=d.GetProperty("changes").GetProperty("cursor").GetString();
   return d;
  }
  const string ship="{\"id\":4,\"kind\":\"ship\",\"relation\":\"own\",\"name\":\"Hull\",\"forward\":[0,1,0],\"up\":[0,0,1]}";
  string start="["+ship+",{\"id\":7,\"kind\":\"asteroid\"}]";
  var first=Poll(start,age:66000);
  if(first.GetProperty("bodies").GetArrayLength()!=2||first.GetProperty("detail").GetProperty("systems").ValueKind!=JsonValueKind.Null||
     first.GetProperty("fleet").TryGetProperty("4",out _))throw new Exception("Stale card exposed");
  var same=Poll(start);
  if(same.GetProperty("bodies").GetArrayLength()!=0||same.GetProperty("detail").GetProperty("systems").ValueKind!=JsonValueKind.Object)
    throw new Exception("Static bodies or fresh detail");
  server.GetType().GetMethod("Idle",flags).Invoke(server,null);
  if(Poll(start).GetProperty("bodies").GetArrayLength()!=2)throw new Exception("Retained delta across idle");
  Console.WriteLine("Idle: released snapshot history and served full map OK");
  string moving=start.Replace("\"forward\"","\"velocity\":{\"x\":-10,\"y\":0,\"z\":4},\"forward\"");
  if(Poll(moving).GetProperty("bodies")[0].GetProperty("velocity").GetProperty("x").GetDouble()!=-10||
     Poll(moving).GetProperty("bodies").GetArrayLength()!=0)throw new Exception("Grid velocity delta");
  var delta=Poll("["+ship.Replace("Hull","Other")+",{\"id\":9,\"kind\":\"gps\"}]");
  if(delta.GetProperty("bodies").GetArrayLength()!=2||delta.GetProperty("changes").GetProperty("removed")[0].GetInt32()!=7)throw new Exception("Changed or removed");
  if(Poll(start,"b").GetProperty("changes").GetProperty("since").ValueKind!=JsonValueKind.Null)throw new Exception("cross session delta");
  cursor="missing";
  if(Poll(start,"b").GetProperty("bodies").GetArrayLength()!=2)throw new Exception("missing cursor");
  client.GetStringAsync("/api/world?focus=0&view=delta").Wait();
  field.SetValue(server,original);
  Console.WriteLine("Updates: full, delta, removal, cursor reset, session isolation and stale focus OK");
 }
 static void CheckFleet(){
  var mass=new Orbita.StructureMass();
  mass.Add(750000);mass.Add(2397.25f);
  if(mass.Read(2)!=752397.25||mass.Read(3)!=null)throw new Exception("Structure mass mismatch");
  mass.Add(140);
  if(mass.Read(3)!=752537.25)throw new Exception("Added block not accounted for");
  mass.Add(float.NaN);
  if(mass.Read(4)!=null)throw new Exception("Invalid mass reported");
  var ledger=new Orbita.AmmoLedger<object>();
  var rocket=Guid.NewGuid();var box=Guid.NewGuid();var other=Guid.NewGuid();
  var container=new object();var gun=new object();var station=new object();
  ledger.Inventory(container);
  ledger.Stock(container,rocket,214);
  ledger.Stock(container,box,90);
  ledger.Stock(container,box,7);
  ledger.Stock(container,other,120);
  ledger.Register(box,300);ledger.Register(box,500);ledger.Register(rocket,4);
  ledger.Route(container,box,97);ledger.Route(container,box,97);
  ledger.Route(gun,box,2);ledger.Inventory(gun);ledger.Stock(gun,box,2);
  ledger.Route(station,rocket,40);ledger.Route(station,rocket,40);
 if(ledger.Missing(rocket).Single()!=(container,214m)||ledger.Missing(box).Any())throw new Exception("Reload path diagnostics");
  var rows=ledger.Summarize(_=>"Same label",true,true,true);
  var r=rows.Single(x=>x.Item==rocket);var g=rows.Single(x=>x.Item==box);
  if(rows.Length!=2||r.OnBoard!=214||r.Unreachable!=214||r.Local!=0||r.External!=40||r.Available!=40||r.Loaded!=4)
    throw new Exception("Off-grid ammo hid inaccessible local stock");
  if(g.Loaded!=800||g.OnBoard!=99||g.Available!=99||g.Unreachable!=0||g.External!=0)
    throw new Exception("Shared ammo counted twice");
  if(ledger.Summarize(_=>"Ammo",true,true,false).Any(a=>a.Available!=null||a.Unreachable!=null||a.Loaded==null))
    throw new Exception("Unknown paths reported as inaccessible");
  if(ledger.Summarize(_=>"Ammo",false,false,true).Any(a=>a.OnBoard!=null||a.Loaded!=null||a.Available!=null))
    throw new Exception("Partial readings");
  ledger.Route(container,rocket,214);
 if(ledger.Missing(rocket).Any())throw new Exception("Confirmed route still missing");
  r=ledger.Summarize(_=>"Ammo",true,true,true).Single(x=>x.Item==rocket);
  if(r.Available!=254||r.Unreachable!=0)throw new Exception("Local and connected inventories");
  Console.WriteLine("Fleet: dry mass, distinct ammo types, local and shared containers, incomplete paths OK");
 }
 static void CheckIdentities(Assembly asm){
  var t=asm.GetType("Orbita.JournalKeys");
  string Grid(string name)=>(string)t.GetMethod("Grid",flags).Invoke(null,new object[]{name});
  string Point(string name,double x)=>(string)t.GetMethod("Gps",flags).Invoke(null,new object[]{name,x,1d,2d});
  if(Grid("  Miner ")!=Grid("Miner")||Grid(" ")!=null||Point("id",7)!=Point("id",8)||Point(null,7)==Point(null,8))
   throw new Exception("Journal keys");
  var list=typeof(System.Collections.Generic.List<>).MakeGenericType(asm.GetType("Orbita.Body"));
  var bodies=(System.Collections.IList)JsonSerializer.Deserialize("[{\"Key\":\"grid:a\"},{\"Key\":\"grid:b\"},{\"Key\":\"grid:a\"}]",list);
  t.GetMethod("ResolveDuplicates",flags).Invoke(null,new object[]{bodies});
  string Key(int i)=>(string)bodies[i].GetType().GetProperty("Key").GetValue(bodies[i]);
  if(Key(0)!=null||Key(1)!="grid:b"||Key(2)!=null)throw new Exception("Ambiguous grid names");
  Console.WriteLine("Journal: stable name and GPS fallback, duplicate suppression OK");
 }
 static void CheckDetectorReplicas(Assembly asm){
  var view=asm.GetType("Orbita.SensorView",true);
  var origin=new Vector3D(10145.209,-37481.100,-316909.349);
  var rock=new Vector3D(10306.318,-37552.127,-316972.755);
  object Create(bool functional=true,bool enabled=true,bool supplied=true,bool working=true,bool connected=true,bool empty=false)=>
   view.GetMethod("Create",flags).Invoke(null,new object[]{origin,1000d,connected,empty?Array.Empty<byte>():new byte[]{17},functional,enabled,supplied,working});
  bool Covers(object eye)=>(bool)view.GetMethod("Covers",flags).Invoke(eye,new object[]{rock,128d});
  object Read(object eye,string name)=>view.GetProperty(name,flags).GetValue(eye);
  var eye=Create();
  if(!Covers(eye))throw new Exception("Aquila should cover asteroid 227 without a server subscriber");
  foreach(var blocked in new[]{Create(functional:false),Create(enabled:false),Create(supplied:false),Create(working:false),Create(empty:true)})
   if(Covers(blocked)||Read(blocked,"InactiveReason")==null)throw new Exception("Invalid detector allowed");
  // Use detached SE2 components with the actual engine dictionary and nested Detection type.
  var method=view.GetMethod("SignalsFrom",flags);
  var type=method.GetParameters()[0].ParameterType;
  var field=type.GetField("_deposits",flags);
  var pair=field.FieldType.GetGenericArguments();
  var depositType=pair[1].GetProperty("Deposit").PropertyType;
  var materialField=depositType.GetField("Material");
  object Device(bool enabled){
   var device=RuntimeHelpers.GetUninitializedObject(type);
   type.GetField("_enabled",flags).SetValue(device,enabled);
   var records=(System.Collections.IDictionary)Activator.CreateInstance(field.FieldType);
   field.SetValue(device,records);
   void Add(byte index,bool inRange,Vector3D at){
    var material=RuntimeHelpers.GetUninitializedObject(materialField.FieldType);
    materialField.FieldType.GetProperty("Index",flags).SetValue(material,index);
    var sample=Activator.CreateInstance(depositType);
    materialField.SetValue(sample,material);
    depositType.GetField("Bounds").SetValue(sample,new BoundingBoxD(at-new Vector3D(1),at+new Vector3D(1)));
    var id=Activator.CreateInstance(pair[0]);
    pair[0].GetField("Position").SetValue(id,new Vector3I(records.Count,0,0));
    records.Add(id,Activator.CreateInstance(pair[1],sample,inRange));
   }
   Add(17,true,rock);Add(18,true,rock);Add(17,false,rock);Add(17,true,origin+new Vector3D(2000,0,0));
   return device;
  }
  object Signals(object sensor,object client,object server)=>method.Invoke(sensor,new[]{client,server});
  var off=Device(false);var on=Device(true);
  var local=Signals(eye,on,off);
  if((string)Read(local,"SignalSource")!="client"||((Array)Read(local,"Hits")).Length!=1||
     (string)Read(Signals(eye,off,on),"SignalSource")!="server"||
     (string)Read(Signals(eye,null,on),"SignalSource")!="server"||
     Read(Signals(eye,off,off),"Hits")!=null||!Covers(Signals(eye,null,off))||
     Read(Signals(Create(connected:false),on,on),"Hits")!=null||Read(Signals(Create(supplied:false),on,on),"Hits")!=null)
   throw new Exception("Detector source, material filter, bounds, power or link");
  Console.WriteLine("Detector replicas: Aquila / 227, no subscribers, native client, server fallback, filters, range, power and link OK");
 }
 static void CheckFieldPriority(Assembly asm){
  Type T(string name)=>asm.GetType("Orbita."+name,true);
  var queue=T("SurveyQueue");
  var rank=queue.GetMethod("FieldRank",flags);
  int Pick(int[] selected,int active,params int[] oldestFirst)=>oldestFirst
    .OrderBy(id=>(int)rank.Invoke(null,new object[]{id,selected,active})).First();
  if(Pick(new[]{336},331,331,333,336)!=336||Pick(new[]{336},336,331,333,336)!=336||
     Pick(new[]{333},336,331,336,333)!=333||Pick(new[]{336},336,331,333)!=331||
     Pick(Array.Empty<int>(),336,333,336)!=333||Pick(new[]{333,336},336,331,333,336)!=336)
    throw new Exception("Selection should hold, change, and yield to background work");
  var sensor=T("SensorView");
  var eyes=Array.CreateInstance(sensor,1);
  var eye=sensor.GetMethod("Create",flags).Invoke(null,new object[]{new Vector3D(645.6,0,0),1000d,true,new byte[]{4,7},true,true,true,true});
  eyes.SetValue(eye,0);
  var nearby=(System.Collections.IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(sensor));
  nearby.Add(eye);
  var regions=Array.CreateInstance(T("Region"),1);
  var coverage=T("FieldCoverage");
  object rest=Activator.CreateInstance(coverage,flags,null,new object[]{regions,eyes,new[]{new Vector3I(646,0,0)},300000L,new byte[]{4,7,9}},null);
  bool Skip(object cells,long t)=>(bool)coverage.GetMethod("Current",flags).Invoke(rest,new object[]{cells,nearby,null,t});
  long Wait(long t)=>(long)coverage.GetMethod("WaitSeconds",flags).Invoke(rest,new object[]{t});
  if(Wait(0)!=300||Wait(299000)!=1||Wait(299999)!=1||Wait(300000)!=0||Wait(300001)!=0)
    throw new Exception("Field rescan countdown");
  if(!Skip(regions,299999)||Skip(regions,300000)||Skip(regions.Clone(),1))
    throw new Exception("Repeat scan timing or mutation invalidation");
  nearby[0]=sensor.GetMethod("Create",flags).Invoke(null,new object[]{new Vector3D(645.6,0,0),1000d,true,new byte[]{4,7,11},true,true,true,true});
  if(Skip(regions,1))throw new Exception("Additional material was suppressed");
  var q=Activator.CreateInstance(queue,true);
  var entry=queue.GetNestedType("Entry",flags);
  var rock=Activator.CreateInstance(entry,true);
  foreach(var (key,value) in new (string,object)[]{("Id",336),("InRange",true),("Priority",true),("Progress",71)})
   entry.GetField(key,flags).SetValue(rock,value);
  ((System.Collections.IDictionary)queue.GetField("entries",flags).GetValue(q))[336]=rock;
  queue.GetField("active",flags).SetValue(q,rock);
  var sensors=queue.GetField("Sensors",flags);
  var f=System.Linq.Expressions.Expression.Lambda(sensors.FieldType,System.Linq.Expressions.Expression.Constant(eyes)).Compile();
  sensors.SetValue(q,f);
  object Status()=>queue.GetProperty("Status",flags).GetValue(q);
  if(Status()!=null)throw new Exception("No-op check displayed");
  entry.GetField("More",flags).SetValue(rock,true);
  if((int)T("ScanStatus").GetProperty("Id").GetValue(Status())!=336||
     (int)T("ScanStatus").GetProperty("Progress").GetValue(Status())!=71)throw new Exception("Missing status between batches");
  entry.GetField("InRange",flags).SetValue(rock,false);
  if(Status()!=null)throw new Exception("Lost coverage still displayed");
  Console.WriteLine("Field priority: 336, reselection, tabs, background, cooldown, mutation, material filters and stable panel OK");
 }
 static void CheckOreGrid(Assembly asm,object model,HttpClient http){
  Type T(string name)=>asm.GetType("Orbita."+name);
  var opts=new JsonSerializerOptions(JsonSerializerDefaults.Web);
  var observation=T("Observation");var cell=T("Region");var grid=T("OreGrid");
  var obs=JsonSerializer.Deserialize("""
    {"explored":50,"regions":[
      {"i":0,"j":0,"k":0,"width":8,"x":10,"y":10,"z":10,"ores":[{"name":"Fe","value":400}],"dirty":true},
      {"i":8,"j":0,"k":0,"width":8,"x":10,"y":18,"z":10,"ores":[],"surface":{"x":10,"y":17,"z":9}},
      {"i":0,"j":8,"k":0,"width":8,"x":2,"y":10,"z":10,"ores":[]},
      {"i":0,"j":0,"k":8,"width":8,"x":10,"y":10,"z":18,"ores":[]}]}
    """,observation,opts);
  var row=((Array)observation.GetProperty("Regions").GetValue(obs)).GetValue(0);
  var ores=cell.GetProperty("Ores");
  object[] Sample(bool include,string json){
    object[] args={row,JsonSerializer.Deserialize(json,ores.PropertyType,opts),new Func<string,bool>(_=>include),111L,null};
    var changes=grid.GetMethod("Track",flags).Invoke(null,args);
    cell.GetProperty("Changes").SetValue(row,changes);
    cell.GetProperty("Unchecked").SetValue(row,args[4]);
    return args;
  }
  var pending=Sample(false,"[]");
  if(pending[4]==null||cell.GetProperty("Changes").GetValue(row)!=null)throw new Exception("Narrower filter counted as mining");
  cell.GetProperty("InitialOres").SetValue(row,ores.GetValue(row));ores.SetValue(row,pending[1]);
  Sample(true,"[]");cell.GetProperty("Dirty").SetValue(row,false);
  object Build(object o)=>grid.GetMethod("Build",flags).Invoke(null,new[]{o});
  var result=Build(JsonSerializer.Deserialize(JsonSerializer.Serialize(obs),observation));
  var data=JsonSerializer.SerializeToElement(result,opts);
  var c=data.GetProperty("cells")[0];
  if(c.GetProperty("left").GetInt32()!=0||c.GetProperty("initial").GetInt32()!=400||
     c.GetProperty("history")[0].GetProperty("delta").GetInt32()!=-400||
     data.GetProperty("frame").GetProperty("u").GetProperty("y").GetInt32()!=8||
     data.GetProperty("covered").GetBytesFromBase64()[0]!=23)throw new Exception("Cell history or rotated grid");
  var cards=(System.Collections.IDictionary)model.GetType().GetProperty("Cards",flags).GetValue(model);
  var detail=cards[6];var lazy=typeof(Lazy<>).MakeGenericType(grid);
  var property=detail.GetType().GetProperty("SurveyGrid",flags);
  property.SetValue(detail,Activator.CreateInstance(lazy,result));
  var version=detail.GetType().GetProperty("GridVersion");version.SetValue(detail,32L);
  if(http.GetStringAsync("/api/world?focus=6").Result.Contains("\"covered\":"))throw new Exception("Survey leaked to main frame");
  using(var response=http.GetAsync("/api/geology?6&preview&0&31").Result)
    if((int)response.StatusCode!=409)throw new Exception("Stale grid exposed");
  using(var packet=JsonDocument.Parse(http.GetStringAsync("/api/geology?6&preview&0&32").Result))
    if(packet.RootElement.GetProperty("surface").GetArrayLength()!=1)throw new Exception("Grid HTTP");
  var fake=JsonSerializer.Deserialize("""
   {"sessionKey":"preview","worldKey":"test-one","gpsReady":true,"bodies":[{"id":6,"kind":"asteroid","ore":{"time":111}}]}
   """,model.GetType(),opts);
  fake.GetType().GetProperty("Time").SetValue(fake,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
  fake.GetType().GetProperty("Cards",flags).SetValue(fake,cards);
  object Resolve(string site,bool allowed=true){
    var req=Activator.CreateInstance(T("GpsRequest"),6,"preview","test-one","add",site);
    return req.GetType().GetMethod("Resolve",flags).Invoke(req,new object[]{fake,allowed});
  }
  if(Resolve("surface/32/0")==null||Resolve("surface/31/0")!=null||Resolve("surface/32/1")!=null||
    Resolve("surface/32/0",false)!=null||Resolve("surface/32/-1")!=null)throw new Exception("Drill marker validation");
  property.SetValue(detail,null);version.SetValue(detail,0L);
  Console.WriteLine("Ore grid: rotated cells, masks, depletion to zero, history after reload, on-demand and revision OK");
  if(Environment.GetEnvironmentVariable("ORBITA_TEST_ROCK") is string input){
    var rock=JsonSerializer.Deserialize(File.ReadAllText(input),observation);
    var packet=JsonSerializer.SerializeToElement(Build(rock),opts);
    Console.WriteLine("Ore grid replay: "+packet.GetProperty("cells").GetArrayLength()+" ore cells, "+packet.GetProperty("covered").GetBytesFromBase64().Length+" bytes mask");
  }
 }
 static void CheckOreOverlay(Assembly asm){
  var opts=new JsonSerializerOptions(JsonSerializerDefaults.Web);
  var regions=JsonSerializer.Deserialize("""
    [{"x":1,"ores":[],"dirty":true},{"x":2,"ores":[{"name":"Fe","value":2},{"name":"Ni","value":1}],"dirty":true},{"x":3,"ores":[{"name":"Ice","value":1}]}]
    """,asm.GetType("Orbita.Region").MakeArrayType(),opts);
  var details=asm.GetType("Orbita.Details");
  var card=JsonSerializer.Deserialize("""
    {"id":4,"detectorSurvey":true,"sites":[{"name":"Fe","x":2,"gps":"keep","volume":300},{"name":"Ni","x":2},{"name":"Ice","x":3,"volume":301}]}
    """,details,opts);
  var prop=details.GetProperty("Sites");
  var sites=prop.GetValue(card);
  var field=asm.GetType("Orbita.FieldSurvey");
  var cells=(Array)JsonSerializer.Deserialize(JsonSerializer.Serialize(regions,opts),regions.GetType(),opts);
  var cellType=cells.GetType().GetElementType();
  var ores=cellType.GetProperty("Ores");
  var initial=cellType.GetProperty("InitialOres");
  void Sample(int index,string sample){
   var cell=cells.GetValue(index);
   var next=JsonSerializer.Deserialize(sample,ores.PropertyType,opts);
   initial.SetValue(cell,field.GetMethod("Baseline",flags).Invoke(null,new[]{cell,next}));
   ores.SetValue(cell,next);
   cells.SetValue(JsonSerializer.Deserialize(JsonSerializer.Serialize(cell,opts),cellType,opts),index);
  }
  void Expect(double start,double left,int sitesCount){
   var tuple=field.GetMethod("Summarize",flags).Invoke(null,new object[]{cells,2d,1000L});
   var assay=JsonSerializer.SerializeToElement(tuple.GetType().GetField("Item1").GetValue(tuple),opts);
   var locations=(Array)tuple.GetType().GetField("Item2").GetValue(tuple);
   if(assay.GetProperty("initialVolume").GetDouble()!=start||assay.GetProperty("volume").GetDouble()!=left||
      locations.Length!=sitesCount)throw new Exception("Detector baseline after refresh");
  }
  Expect(4,4,3);
  Sample(1,"""[{"name":"Fe","value":1},{"name":"U","value":5}]""");
  Expect(9,7,3);
  Sample(1,"[]");Sample(2,"[]");Expect(9,0,0);
  Sample(0,"""[{"name":"Ice","value":6}]""");Expect(15,6,1);
  Console.WriteLine("Field baseline: mixed ore, new material, depletion, reload and further coverage OK");
  var bodyType=asm.GetType("Orbita.Body");
  var body=JsonSerializer.Deserialize("""{"id":4,"kind":"asteroid"}""",bodyType,opts);
  bodyType.GetProperty("FieldSites",flags).SetValue(body,sites);
  var summary=JsonSerializer.SerializeToElement(body,bodyType,opts);
  var volumes=summary.GetProperty("siteVolumes");
  if(volumes.GetProperty("Fe")[0].GetDouble()!=300||volumes.GetProperty("Ice")[0].GetDouble()!=301||
     volumes.TryGetProperty("Ni",out _)||summary.TryGetProperty("fieldSites",out _)||summary.GetRawText().Contains("keep"))
     throw new Exception("Expected only known site volumes in asteroid summary");
  var overlay=asm.GetType("Orbita.FieldSurvey").GetMethod("MarkDirty",flags).Invoke(null,new[]{sites,regions});
  prop.SetValue(card,overlay);
  var json=JsonSerializer.SerializeToElement(card,details,opts);
  var rows=json.GetProperty("sites");
  if(details.GetProperty("Regions")!=null||json.TryGetProperty("regions",out _)||!json.GetProperty("detectorSurvey").GetBoolean()||
     rows.GetArrayLength()!=3||rows[0].GetProperty("gps").GetString()!="keep"||!rows[0].GetProperty("dirty").GetBoolean()||
     !rows[1].GetProperty("dirty").GetBoolean()||rows[2].TryGetProperty("dirty",out _)||
     JsonSerializer.Serialize(sites,opts).Contains("dirty"))throw new Exception("Survey overlay or archive mutation");
  Console.WriteLine("Ore overlay: no sample grid in cards, dirty ores, GPS and archive isolation OK");
 }
 static void CheckDetector(Assembly asm){
  var probe=asm.GetType("Orbita.DepositProbe");
  var sectors=new System.Collections.Generic.List<BoundingBoxD>();
  Func<int,int,int,Vector3D> pt=(x,y,z)=>new Vector3D(x*256,y*256,z*256);
  Vector3D center=new Vector3D(512,512,384);
  probe.GetMethod("BuildSectors",flags).Invoke(null,new object[]{sectors,center,4,4,3,pt});
  var dist=sectors.Select(s=>Vector3D.DistanceSquared(s.Center,center));
  if(sectors.Count!=48||sectors.Distinct().Count()!=48||!dist.SequenceEqual(dist.Order()))throw new Exception("Sector ordering");
  bool More(int n,double t)=>(bool)probe.GetMethod("ContinueBatch",flags).Invoke(null,new object[]{n,t});
  if(!More(1,1)||More(3,1)||More(1,3.1))throw new Exception("Native query budget");
  Console.WriteLine("Detector: centre-first, 48 sectors, serial batch and slow query cutoff OK");
 }
 static void CheckDepth(){
   // Solid box with an enclosed hole, a surface on a tile seam, and a
   // missing outer tile. Occupancy stays in storage space on rotated rocks.
   var extent=new Vector3I(96);
   var plan=new Orbita.SamplePlan(extent,Array.Empty<BoundingBoxI>());
   var field=new Orbita.SurfaceGrid(extent,plan);
   foreach(var t in plan.Tiles){
      var sample=new Orbita.TileSample(t.Lod);
      for(int z=0;z<32;z++)for(int y=0;y<32;y++)for(int x=0;x<32;x++){
         var a=t.Min+new Vector3I(x,y,z);
         if(a.X>=32&&a.X<64&&a.Y>=32&&a.Y<64&&a.Z>=32&&a.Z<64&&a!=new Vector3I(44))sample.Solid(x,y,z);
      }
      field.Add(t,sample);
   }
   if(field.Depth(new Vector3I(44))!=null||field.Depth(new Vector3I(-1))!=null||
      field.Depth(new Vector3I(45))!=13.5||field.Depth(new Vector3I(63))!=.5)throw new Exception("Rock boundary");
   var full=new Orbita.TileSample(0);
   for(int z=0;z<32;z++)for(int y=0;y<32;y++)for(int x=0;x<32;x++)full.Solid(x,y,z);
   var incomplete=new Orbita.SurfaceGrid(extent,plan);
   incomplete.Add(plan.Tiles.Single(t=>t.Min==new Vector3I(32)),full);
   if(incomplete.Depth(new Vector3I(40))!=null)throw new Exception("Inferred surface from unknown data");
   foreach(bool refine in new[]{false,true}){
      var size=new Vector3I(256);
      var p=new Orbita.SamplePlan(size,refine?new[]{new BoundingBoxI(new Vector3I(100),new Vector3I(101))}:Array.Empty<BoundingBoxI>());
      var map=new Orbita.SurfaceGrid(size,p);
      foreach(var t in p.Tiles){
         var sample=new Orbita.TileSample(t.Lod);
         for(int z=0;z<32;z++)for(int y=0;y<32;y++)for(int x=0;x<32;x++)
            if(((t.Min.X+x)<<t.Lod)<160)sample.Solid(x,y,z);
         map.Add(t,sample);
      }
      if(map.Depth(new Vector3I(100))!=(refine?59.5:59))throw new Exception("LOD seam");
   }
   Console.WriteLine("Depth: air, closed cavity, missing tiles, seams and mixed LOD OK");
 }
 static void CheckSurvey(){
  var point=new Vector3I(222,133,139);
  var hit=new BoundingBoxI(point,point+2);
  var baseline=new Orbita.SamplePlan(new Vector3I(256),Array.Empty<BoundingBoxI>());
  var mixed=new Orbita.SamplePlan(new Vector3I(256),new[]{hit,hit});
  if(!mixed.Refined||baseline.Tiles.Length!=64||mixed.Tiles.Length!=71||mixed.Tiles[0].Lod!=0)
   throw new Exception("Expected a single refined priority tile");
  // 222..224 crosses a 32-cell boundary inside a single coarse tile.
  if(mixed.Tiles.Count(t=>t.Touches(hit,0))!=2||baseline.Tiles.Count(t=>t.Touches(hit,4))!=1)
   throw new Exception("Mutation invalidated unrelated tiles");
  foreach(int side in new[]{32,64,128,256,512}){
   var all=new BoundingBoxI(new Vector3I(0),new Vector3I(side-1));
   foreach(var plan in new[]{new Orbita.SamplePlan(new Vector3I(side),new[]{all,all}),
                            new Orbita.SamplePlan(new Vector3I(side),Array.Empty<BoundingBoxI>())}){
    long volume=0;
    var occupied=new System.Collections.Generic.HashSet<(int,int,int)>();
    if(plan.Tiles.Length>92)throw new Exception("Budget");
    foreach(var tile in plan.Tiles){
     var size=tile.Max-tile.Min+1;
     volume+=((long)size.X*size.Y*size.Z)<<(3*tile.Lod);
     int stride=1<<tile.Lod;
     for(int x=0;x<stride;x++)for(int y=0;y<stride;y++)for(int z=0;z<stride;z++)
      if(!occupied.Add((tile.Min.X*stride/32+x,tile.Min.Y*stride/32+y,tile.Min.Z*stride/32+z)))
       throw new Exception("Double-counted tile");
    }
    if(volume!=(long)side*side*side)throw new Exception("Coverage gap");
   }
  }
  Console.WriteLine("Hybrid: priority, overlap, control coverage, mutation bounds, LOD weights and budget OK");
 }
 static void CheckHistory(Assembly asm){
 var dir=Path.Combine(Path.GetTempPath(),"OrbitaTest-"+Guid.NewGuid().ToString("N"));
 var type=asm.GetType("Orbita.AsteroidArchive");
 var item=asm.GetType("Orbita.Observation");
 var errors=new System.Collections.Generic.List<string>();
 object Fresh()=>Activator.CreateInstance(type,flags,null,new object[]{dir,new Action<string>(errors.Add)},null);
 object h=Fresh();
 object Call(string method,params object[] values)=>type.GetMethod(method,flags).Invoke(h,values);
 void Open(string slot,int seed){
  Call("Open",slot,seed);
  ((System.Threading.Tasks.Task)type.GetField("tail",flags).GetValue(h)).GetAwaiter().GetResult();
  Call("Begin");
 }
 object Spot(long date)=>Activator.CreateInstance(item,new object[]{42.125,43.5,-5d,128d,date,null});
 int Record(long date)=>(int)Call("Record",Spot(date),50);
 int Missing(){
   var list=(System.Collections.IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(asm.GetType("Orbita.Body")));
   Call("AddMissing",list,100);
   return list.Count;
 }
 Open("Backfill",42);
 var oldAssay=JsonSerializer.Deserialize("""{"Materials":[{"Name":"Ice","Value":100}],"Volume":35,"Time":1000}""",asm.GetType("Orbita.Assay"));
 var located=JsonSerializer.Deserialize("""[{"Name":"Ice","X":13,"Y":17,"Z":23,"Dx":1,"Dy":2,"Dz":3}]""",asm.GetType("Orbita.Deposit").MakeArrayType());
 int legacyId=Record(1000);
 Call("SetResult",legacyId,oldAssay);
 if((bool)Call("StartLocations",legacyId,300999L)||!(bool)Call("StartLocations",legacyId,301000L))
    throw new Exception("Backfill cooldown");
 Call("FinishLocations",legacyId,located,new[]{"Ice"});
 Call("Finish");h=Fresh();Open("Backfill",42);Missing();
 var record=JsonSerializer.SerializeToElement(Call("State",101));
 if(record.GetProperty("Ore").GetProperty("Volume").GetDouble()!=35||record.GetProperty("Ore").GetProperty("Time").GetInt64()!=1000||
    record.GetProperty("Sites").GetArrayLength()!=1||(bool)Call("StartLocations",101,999999L))
    throw new Exception("Archive backfill changed assay or repeated");
 Call("SetResult",101,oldAssay);
 if(!(bool)Call("StartLocations",101,999999L))throw new Exception("Backfill start");
 Call("FinishLocations",101,null,Array.Empty<string>());
 Call("Finish");h=Fresh();Open("Backfill",42);Missing();
 if((bool)Call("StartLocations",101,1999999L))throw new Exception("Repeated negative search");
 Console.WriteLine("Backfill: cooldown, coordinates, preserved volume and persisted negative OK");
 Call("Finish");h=Fresh();
 Open("A",42);
 int id=Record(100000);
 if(id<=0||Record(100000)!=0||Missing()!=0)throw new Exception("duplicate");
 var assay=Activator.CreateInstance(asm.GetType("Orbita.Assay"),new object[]{Array.CreateInstance(asm.GetType("Orbita.Row"),0),1d,99000L,"scan"});
 Call("SetResult",id,assay);
 Call("Finish");
 var savedPath=Path.Combine(dir,(string)type.GetMethod("FileName",flags).Invoke(null,new object[]{"A",42}));
 var legacy=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(savedPath));
 legacy[0].AsObject().Remove("Changed");
 legacy[0].AsObject().Remove("Started");
 File.WriteAllText(savedPath,legacy.ToJsonString());
 h=Fresh();Open("A",42);
 if(Missing()!=1||Call("Result",101)==null)throw new Exception("reload");
 if(Record(101000)!=101||Missing()!=0)throw new Exception("live return");
 bool Start(long time)=>(bool)Call("Start",101,time);
 if(Start(99999999))throw new Exception("Rescan without mutation");
 Call("MarkChanged",101);
 if(Call("Result",101)==null||Start(398999))throw new Exception("Lost assay or scanned before five minutes");
 Call("Finish");h=Fresh();Open("A",42);Missing();
 if(Start(398999)||!Start(399000)||Start(399001))throw new Exception("Persisted cooldown boundary");
 Call("MarkChanged",101);
 Call("Finish");h=Fresh();Open("A",42);Missing();
 if(Start(698999)||!Start(699000))throw new Exception("Restarted incomplete scan too soon");
 Call("SetResult",101,assay);
 if(Start(99999999))throw new Exception("Unnecessary scan after completed sample");
 var sites=JsonSerializer.Deserialize("[{\"Name\":\"Fe\",\"X\":15,\"Y\":-20,\"Z\":0,\"Dx\":1,\"Dy\":4,\"Dz\":2}]",asm.GetType("Orbita.Deposit").MakeArrayType());
 Call("MarkChanged",101);
 Call("FinishSurvey",101,assay,sites,true);Call("Finish");h=Fresh();Open("A",42);Missing();
 Record(999999);
 if(!(bool)item.GetProperty("Changed").GetValue(Call("State",101))||item.GetProperty("Located").GetValue(Call("State",101))==null)throw new Exception("Drilling during survey");
 Console.WriteLine("Drilling: latest coordinates survive save and reload with stale assay OK");
 var restored=item.GetProperty("Sites").GetValue(Call("State",101));
 if(JsonSerializer.Serialize(restored)!=JsonSerializer.Serialize(sites))throw new Exception("Lost deposit bounds");
 var deposit=((Array)restored).GetValue(0);
 var depth=deposit.GetType().GetProperty("Depth");
 if(depth.GetValue(deposit)!=null)throw new Exception("Fabricated legacy depth");
 depth.SetValue(deposit,12.5);
 Call("SaveSurvey",101,assay,restored);Call("Finish");h=Fresh();Open("A",42);Missing();
 var reopened=(Array)item.GetProperty("Sites").GetValue(Call("State",101));
 if((double?)depth.GetValue(reopened.GetValue(0))!=12.5)throw new Exception("Lost depth");
 if(!(bool)Call("TryStart",101,1500000L,true)||(bool)Call("TryStart",101,1500001L,true)||Call("Result",101)==null)
    throw new Exception("Manual scan eligibility, cooldown or previous data");
 if((bool)Call("TryStart",101,1800000L,false)||!(bool)Call("TryStart",101,1800000L,true))
    throw new Exception("Manual vs automatic after 5 minutes");
 Console.WriteLine("Manual scan: completed target, preserved data and cooldown OK");
 var assayType=assay.GetType();
 for(int i=0;i<13;i++){
    var next=Activator.CreateInstance(assayType,new object[]{Array.CreateInstance(asm.GetType("Orbita.Row"),0),1d,2000000L+i,"test"});
    assayType.GetProperty("Volume").SetValue(next,50d-i);
    Call("SaveSurvey",101,next,restored);
 }
 Call("Finish");h=Fresh();Open("A",42);Missing();
 if((double?)assayType.GetProperty("InitialVolume").GetValue(Call("Result",101))!=50d||
   ((System.Collections.IDictionary)Call("Deposits")).Count!=1)throw new Exception("retained baseline");
 Call("MarkChanged",101);
 if(((System.Collections.IDictionary)Call("Deposits")).Count!=0)throw new Exception("stale deposit");
 Console.WriteLine("Frontier: first scan retained past history limit, archive reload, stale exclusion OK");
 Call("SetResult",101,null);
 Open("B",42);if(Missing()!=0)throw new Exception("cross save");
 Open("A",43);if(Missing()!=0)throw new Exception("cross seed");
 Open("A",42);if(Missing()!=1||Call("Result",101)!=null||errors.Count!=0)throw new Exception("invalidation");
 bool Forget(long seen)=>(bool)Call("TryForget",101,seen);
 Record(2000000);
 if(Forget(2000000))throw new Exception("Live asteroid removed");
 Call("Begin");
 var other=Activator.CreateInstance(item,new object[]{50000000000d,0d,0d,15d,2000001L,null});
 Call("Record",other,101);
 Call("Flush",0L,true);
 if(Forget(999999)||!Forget(2000000)||Forget(2000000)||Call("State",101)!=null)
    throw new Exception("Archive removal guard");
 if(((Task<string>)Call("Flush",1L,true)).Result!=null)throw new Exception("Archive removal write");
 Call("SetResult",101,assay);
 if(Call("State",101)!=null)throw new Exception("Old survey resurrected");
 Call("Finish");h=Fresh();Open("A",42);
 if(Missing()!=1||(double)item.GetProperty("X").GetValue(Call("State",101))!=50000000000d)
    throw new Exception("Archive removal did not survive restart or touched another rock");
 Call("Begin");
 if(!Forget(2000001)||((Task<string>)Call("Flush",2L,true)).Result!=null)throw new Exception("Removing far asteroid");
 Call("Finish");h=Fresh();Open("A",42);
 if(Missing()!=0||Record(3000000)<=0||errors.Count!=0)throw new Exception("Empty archive or rediscovery");
 Console.WriteLine("Archive removal: live guard, stale observation, queued writes, restart, last row and rediscovery OK");
 Call("Finish");
 var name=(string)type.GetMethod("FileName",flags).Invoke(null,new object[]{"A",42});
 var archivePath=Path.Combine(dir,name);
 long DiskSeen(){
   using var doc=JsonDocument.Parse(File.ReadAllBytes(archivePath));
   return doc.RootElement[0].GetProperty("Seen").GetInt64();
 }
 string FlushAt(long now)=>((Task<string>)Call("Flush",now,false)).Result;
 Open("A",42);
 Record(3000001);Call("MarkChanged",51);
 if(FlushAt(1000)!=null||DiskSeen()!=3000001)throw new Exception("Mutation persistence");
 for(int i=1;i<=120;i++){
   Call("Begin");Record(3000001+i);
   if(FlushAt(1000+i*1000L)!=null||DiskSeen()!=(i<120?3000001:3000121))throw new Exception("Timestamp write cadence");
 }
 Call("Begin");Record(3000122);Call("Finish");
 if(DiskSeen()!=3000122)throw new Exception("Final sighting lost");
 Open("A",42);Record(3000123);Call("MarkChanged",51);
 Directory.CreateDirectory(archivePath+".tmp");
 if(FlushAt(200000)==null||DiskSeen()!=3000122)throw new Exception("Failed write damaged archive");
 Directory.Delete(archivePath+".tmp");
 if(FlushAt(215000)!=null||DiskSeen()!=3000123)throw new Exception("Failed write was not retried");
 Call("Finish");
 Console.WriteLine("Persistence: 120 sightings, timestamp batching, close, blocked write and retry OK");
 File.Delete(Path.Combine(dir,(string)type.GetMethod("FileName",flags).Invoke(null,new object[]{"Backfill",42})));
 File.Delete(Path.Combine(dir,name));Directory.Delete(dir);
 Console.WriteLine("History: restart, isolation, deduplication, unchanged return, 5-minute cooldown and invalidation OK");
 }
 [MethodImpl(MethodImplOptions.NoInlining)]
 static void VerifyGps(Assembly asm){
 var cfg=new Keen.Game2.Simulation.GameSystems.GPS.GPSMarkersConfiguration();
 var icon=new Keen.VRage.Library.Utils.ResourceHandle<Keen.VRage.Core.Render.TextureAsset>(Guid.Parse("3028b8a5-ea46-402a-9317-ee0cadc8a87d"));
 void Set(string n,object v)=>cfg.GetType().GetProperty(n).SetValue(cfg,v);
 Set("PlayerCreatedMarkerIcon",icon);
 Set("Icons",System.Collections.Immutable.ImmutableArray.Create(icon));
 Set("DefaultColor",new Keen.VRage.Library.Mathematics.ColorSRGB{PackedValue=4279077600});
 Set("NameMaxLength",50);
 var gps=asm.GetType("Orbita.Se2Source").GetMethod("FormatGps",flags);
 foreach(var culture in new[]{"ru-RU","en-US"}){
 System.Globalization.CultureInfo.CurrentCulture=new System.Globalization.CultureInfo(culture);
 var v=new Keen.VRage.Library.Mathematics.Vector3D(-13655643.17,1025.8133,423.125);
 Vector3D Paste(string payload){
   if(!GPSMarkerHelpers.TryParseGPSMarker(payload,cfg,out var point))throw new Exception("Clipboard parse failed");
   var marker=new GPSMarker(null,"target","",default,icon,cfg.DefaultColor,false,false,false,null,true);
   var model=new GPSMarkerViewModel(marker,"target",null,false);
   // PasteMarkerFromClipboard sends invariant strings to the real SE2 input fields.
   model.X=point.Position.X.ToString(CultureInfo.InvariantCulture);
   model.Y=point.Position.Y.ToString(CultureInfo.InvariantCulture);
   model.Z=point.Position.Z.ToString(CultureInfo.InvariantCulture);
   model.Name=point.Name;
   return marker.Position;
 }
 const string distant="Астероид 123|{X:1000123 Y:50000027123 Z:-8123}|E08A0DFF|3028b8a5-ea46-402a-9317-ee0cadc8a87d";
 if(!Paste(distant).Equals(new Vector3D(1000123,50000027123d,-8123)))throw new Exception("Distant GPS clipboard sample");
 Console.WriteLine("Distant GPS: "+culture+" parser and input fields OK");
 foreach(var sample in new[]{v,new Vector3D(27515.6932665339,-119262.671064666,-294840.818949777),new Vector3D(-.5,0,1.5)}){
   var safe=(string)gps.Invoke(null,new object[]{"Корабль | Тест",sample,cfg,null});
   var got=Paste(safe);
   if(!got.Equals(new Vector3D(Math.Round(sample.X),Math.Round(sample.Y),Math.Round(sample.Z)))||Vector3D.Distance(got,sample)>.867)throw new Exception("GPS input fields did not update");
   if(!GPSMarkerHelpers.TryParseGPSMarker(safe,cfg,out var parsed)||parsed.Name!="Корабль | Тест"||safe.Split('|')[1].IndexOfAny(new[]{'.',','})>=0)throw new Exception("GPS format");
   Console.WriteLine(culture+" compatible paste: "+got);
 }
 }
 }
}
