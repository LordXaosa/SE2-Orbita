using System;
using System.IO;
using System.Threading;
using Keen.VRage.Core;
using Keen.VRage.Core.Plugins;

namespace Orbita;

public sealed class MapPlugin : IPlugin, IDisposable
{
    readonly Server server;
    readonly IWorldSource source;
    readonly Timer timer;
    volatile bool disposed;
    int queued;
    long retry;
    volatile bool idle=true;
    long nextPassive;
    readonly object gate=new();
    AntennaTerminal terminal;
    internal static void Log(string message) {
        try {
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"SpaceEngineers2","Orbita");
            Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,"map.log");
            if(File.Exists(file)&&new FileInfo(file).Length>512000)File.Move(file,file+".old",true);
            File.AppendAllText(file,$"{DateTime.Now:s} {message}\n");
        } catch(Exception){}
    }
    public MapPlugin(PluginHost host) {
        try {
            server=new Server(18742,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"SpaceEngineers2","Orbita","scan-settings.json"));
            source=new Se2Source(server.Access);
            timer=new Timer(Pump,null,500,100);
            Log($"Orbita {typeof(MapPlugin).Assembly.GetName().Version.ToString(3)} started at http://127.0.0.1:18742/");
        } catch(Exception ex){Log("Startup: "+ex);}
    }
    void Pump(object _) {
        if(disposed || (idle&&!server.Active&&Environment.TickCount64<Interlocked.Read(ref nextPassive)) || Environment.TickCount64<Interlocked.Read(ref retry))return;
        if(Interlocked.Exchange(ref queued,1)!=0)return;
        try {
            if(VRageCore.HasValue && VRageCore.Instance.UpdateQueue is {} q){q.Enqueue(Update);return;}
        } catch(Exception ex){Fail(ex);}
        Volatile.Write(ref queued,0);
    }
    void Fail(Exception ex){
        Interlocked.Exchange(ref retry,Environment.TickCount64+5000);
        server.Current=new("","Ошибка адаптера · см. map.log",Array.Empty<Body>());
        Log(ex.ToString());
    }
    void Update() {lock(gate)UpdateLocked();}
    void UpdateLocked() {
        try {
            if(disposed)return;
            if(server.Access.Mode.Allowed&&terminal==null)terminal=new(server.Access);
            bool wasIdle=idle;
            idle=!server.Active;
            if(idle){
                var now=Environment.TickCount64;
                Interlocked.Exchange(ref nextPassive,now+200);
                if(!wasIdle)server.Idle();
                source.Poll(ViewRequest.Idle,now);return;
            }
            var tick=Environment.TickCount64;
            if(source.Poll(server.Views.Read(tick),tick) is {} state)server.Current=state;
        } catch(Exception ex){source.Reset();Fail(ex);}
        finally{Volatile.Write(ref queued,0);}
    }
    public void Dispose(){disposed=true;timer?.Dispose();server?.Dispose();lock(gate){terminal?.Dispose();(source as IDisposable)?.Dispose();}}
}
