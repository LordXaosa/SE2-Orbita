using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel.Views;

namespace Orbita;

// Only UI state lives here. The server resolves SE2's per-selection secure ID
// and checks ownership again when consuming an edit on the simulation thread.
internal sealed class AntennaTerminal : IDisposable {
    readonly MapAccess access;
    IDisposable hook;
    BlockControlsScreen screen;
    ScrollViewer viewer;
    Control original;
    StackPanel content;
    AntennaEditor editor;
    DispatcherTimer timer;
    TerminalPick pick;
    Task<string> pending;
    volatile bool disposed;
    bool warned;
    internal AntennaTerminal(MapAccess access){
        this.access=access;
        Dispatcher.UIThread.Post(()=>{
            try{
                if(!disposed)hook=Control.LoadedEvent.AddClassHandler<BlockControlsScreen>(Attach,
                    RoutingStrategies.Direct|RoutingStrategies.Bubble,true);
            }catch(Exception e){Warn(e);}
        });
    }
    void Warn(Exception e){if(!warned){warned=true;MapPlugin.Log("Terminal: "+e);}}
    void Attach(BlockControlsScreen panel,RoutedEventArgs args){
        try{
            if(disposed||screen==panel||panel.Content is not Grid root)return;
            Detach();
            // The settings viewport stays in row 4 even when other plugins
            // wrap the inspector before Loaded or defer it until the next tick.
            var scroll=root.Children.OfType<ScrollViewer>().FirstOrDefault(v=>Grid.GetRow(v)==4);
            if(scroll==null){Warn(new InvalidOperationException("Block settings viewport missing"));return;}
            screen=panel;viewer=scroll;
            screen.Unloaded+=Unload;
            timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(150)};
            timer.Tick+=Tick;timer.Start();
            Tick(null,null);
        }catch(Exception e){Warn(e);Detach();}
    }
    void Unload(object sender,RoutedEventArgs args){if(sender==screen)Detach();}
    void Detach(){
        if(timer!=null){timer.Stop();timer.Tick-=Tick;timer=null;}
        if(screen!=null)screen.Unloaded-=Unload;
        RemoveEditor();
        if(ReferenceEquals(access.Terminal,pick))access.Terminal=null;
        screen=null;viewer=null;pick=null;pending=null;
    }
    void RemoveEditor(){
        if(editor==null)return;
        editor.Apply.Click-=Apply;
        editor.Clear();
        content.Children.Remove(editor);
        // Only undo a wrapper we own and only while it is still unmodified.
        // Never detach the inspector from a panel another plugin now owns.
        if(original!=null&&viewer.Content==content&&content.Children.Count==1&&content.Children[0]==original){
            content.Children.Remove(original);
            viewer.Content=original;
        }
        original=null;content=null;editor=null;
    }
    Guid Selected(){
        if(!access.Mode.Allowed||screen?.IsEffectivelyVisible!=true||
            screen.DataContext is not ControlPanelViewModel vm||
            vm.BlockTerminalSelection is not {Count:1} items||
            items[0] is not ControlPanelEntityViewModel item||item.Model==null)return Guid.Empty;
        return item.Model.EntityId.EntityGuid;
    }
    TerminalReading Read(){
        var reading=access.TerminalView;
        return reading!=null&&pick!=null&&ReferenceEquals(reading.Pick,pick)&&
            Environment.TickCount64-reading.Updated<2200?reading:null;
    }
    void Tick(object sender,EventArgs args){
        try{
            if(disposed||screen==null)return;
            var guid=Selected();
            if(guid!=(pick?.EntityGuid??Guid.Empty)||!ReferenceEquals(access.Terminal,pick)){
                access.Terminal=pick=guid==Guid.Empty?null:new(guid);
                pending=null;
                RemoveEditor();
            }
            var reading=Read();
            if(reading==null){if(editor!=null)editor.IsVisible=false;return;}
            if(editor==null){
                // Keep SE2's fixed-height viewport and its seven layout rows.
                // Extra rows outside the viewport push Custom Message over Power.
                if(viewer.Content is not Control current)return;
                var next=new AntennaEditor();
                if(current is StackPanel {Orientation:Avalonia.Layout.Orientation.Vertical} stack){
                    content=stack;
                }else{
                    original=current;
                    content=new StackPanel();
                    viewer.Content=null;
                    try{
                        content.Children.Add(current);
                        viewer.Content=content;
                    }catch{
                        content.Children.Remove(current);
                        viewer.Content=current;
                        throw;
                    }
                }
                editor=next;
                editor.Apply.Click+=Apply;
                content.Children.Add(editor);
            }
            editor.IsVisible=true;
            editor.Refresh(reading);
            if(pending?.IsCompleted==true){
                editor.Report(pending.IsCompletedSuccessfully?pending.Result:"Ошибка применения");
                pending=null;
            }
            editor.IsEnabled=pending==null;
        }catch(Exception e){Warn(e);Detach();}
    }
    void Apply(object sender,RoutedEventArgs args){
        try{
            if(disposed||pending!=null||editor==null||!editor.Apply.IsEnabled||Read() is not {} r||
                r.View.Key!=editor.Key||Selected()!=pick.EntityGuid||!editor.Settings.Valid(r.View.MaxKm))return;
            pending=access.Radios.Submit(new(r.SessionKey,r.Id,r.View.Key,editor.Settings){Pick=pick},CancellationToken.None);
            editor.Report("Применение…");editor.IsEnabled=false;
        }catch(Exception e){Warn(e);}
    }
    public void Dispose(){
        disposed=true;
        Dispatcher.UIThread.Post(()=>{hook?.Dispose();Detach();});
    }
}
