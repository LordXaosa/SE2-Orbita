namespace Orbita;

// Immutable snapshots travel between HTTP and the game thread. A revision is
// valid only for the active world and mode. Never persist elevated access.
internal sealed record MapMode(bool Allowed,bool Admin,long Revision){
    public bool Linked {get;init;}=true;
}
internal sealed record ScanProfiles(int ScanMeters=25000,int DiscoveryMeters=50000,ScanLimits Normal=null){
    // Legacy requireRadio=false was the default and could be set by anyone.
    // Only an explicit admin override can relax the new default.
    public bool RequireRadioForPlay {get;init;}=true;
    internal ScanLimits Extended=>new(ScanMeters,DiscoveryMeters);
    internal ScanLimits Ordinary=>Normal??new ScanLimits(ScanMeters==0?0:System.Math.Min(1000,ScanMeters),DiscoveryMeters);
    internal bool Valid=>Extended.Valid&&Ordinary.Valid&&Ordinary.ScanMeters<=1000;
}
internal sealed class MapAccess {
    internal volatile MapMode Mode=new(false,false,0);
    internal volatile ScanProfiles Profiles=new();
    internal ScanLimits Limits=>For(Mode);
    internal ScanLimits For(MapMode mode)=>mode.Admin?Profiles.Extended:Profiles.Ordinary;
    internal readonly AdminCommands Commands=new();
    internal volatile Notebook Book;
    internal volatile Stocks Stock;
    internal volatile BlueprintDesk Plans=new();
    internal volatile LayoutDesk Layouts=new();
    internal readonly MapInbox<RescanRequest> Rescans=new();
    internal readonly MapInbox<ArchiveRemoval> Removals=new();
    internal readonly MapInbox<GpsJob> Gps=new();
    internal readonly MapInbox<AntennaRequest> Radios=new();
    internal volatile TerminalPick Terminal;
    internal volatile TerminalReading TerminalView;
    object gate=>Commands.Gate;
    // Serialize the final permission check and synchronous hardware change
    // with mode changes. Skip this tick if another command holds the gate.
    internal void TakeRadio(System.Func<AntennaRequest,System.Threading.Tasks.Task<string>> apply){
        if(!System.Threading.Monitor.TryEnter(gate))return;
        try{
            Radios.Take(r=>r.Pick==null&&(r.Revision is not long revision||!CanModify(revision))
                ?System.Threading.Tasks.Task.FromResult("Запрос отменён. Проверьте текущий мир и режим.")
                :apply(r));
        }finally{System.Threading.Monitor.Exit(gate);}
    }
    internal void Session(bool singlePlayer){
        lock(gate){
            Commands.Reset();
            Book=null;Stock=null;
            Plans=new();
            Layouts=new();
            Rescans.Cancel();
            Removals.Cancel();
            Gps.Cancel();
            Radios.Cancel();
            Terminal=null;TerminalView=null;
            Mode=new(singlePlayer,false,Mode.Revision+1){Linked=!singlePlayer||Profiles.RequireRadioForPlay};
        }
    }
    internal bool Switch(bool enable,long revision){
        lock(gate){
            if(Mode.Revision!=revision||enable&&!Mode.Allowed)return false;
            Commands.Reset();
            Layouts=new();
            Rescans.Cancel();
            Removals.Cancel();
            Gps.Cancel();
            Mode=Mode with {Admin=enable,Revision=revision+1};
            return true;
        }
    }
    internal bool SetLinks(bool enabled,long revision,System.Action<ScanProfiles> save){
        lock(gate){
            if(!CanModify(revision))return false;
            save(Profiles with {RequireRadioForPlay=enabled});
            Mode=Mode with {Linked=enabled,Revision=revision+1};
            return true;
        }
    }
    internal bool CanModify(long revision)=>Mode is {Allowed:true,Admin:true} current&&current.Revision==revision;
}
