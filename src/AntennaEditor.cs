using System;
using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Keen.Game2.Client.UI.Library.Controls.ContentControls;
using Keen.VRage.Library.Localization;

namespace Orbita;

// The same arrow buttons and bevel used by the game's SliderControl, with
// a directly editable value in the middle instead of a draggable track.
internal sealed class AntennaEditor : StackPanel {
    sealed class Step(AntennaEditor owner,int delta) : ICommand {
        public event EventHandler CanExecuteChanged;
        internal void Update()=>CanExecuteChanged?.Invoke(this,EventArgs.Empty);
        public bool CanExecute(object arg)=>owner.CanStep(delta);
        public void Execute(object arg){if(CanExecute(arg))owner.SetRange(owner.Km+delta);}
    }
    static readonly string[] Modes={"radio","passive","active","jam"};
    readonly ComboBox mode=new(){Height=40,HorizontalAlignment=HorizontalAlignment.Stretch,
        HorizontalContentAlignment=HorizontalAlignment.Center,Classes={"Bevelled","CenterContent"}};
    readonly PreciseControl range=new(){Height=40,HorizontalContentAlignment=HorizontalAlignment.Stretch,
        VerticalContentAlignment=VerticalAlignment.Stretch};
    readonly TextBox input=new(){TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
        Margin=new Thickness(0),Padding=new Thickness(0),BorderThickness=new Thickness(0),Background=Brushes.Transparent,
        MinHeight=0,MaxLength=5};
    readonly ToggleSwitch broadcast=new(){Height=45,Classes={"Large"},HorizontalAlignment=HorizontalAlignment.Stretch};
    readonly TextBlock distance=Label(),power=Label(),state=Label(),network=Label(),note=Label(),result=Label();
    internal readonly Button Apply=new(){Height=45,HorizontalAlignment=HorizontalAlignment.Stretch,
        HorizontalContentAlignment=HorizontalAlignment.Center};
    readonly Step minus,plus;
    readonly string language;
    readonly CultureInfo numbers;
    TerminalReading current;
    bool loading;
    internal string Key=>current?.View.Key;
    int Km=>int.TryParse(input.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int n)?n:0;
    internal AntennaSettings Settings=>new(Modes[Math.Max(0,mode.SelectedIndex)],mode.SelectedIndex<=0?0:Km,broadcast.IsChecked!=true);
    internal static string GameLanguage(){
        try{return LocalizationManager.Instance.CurrentCulture.String;}
        catch(Exception){return "en-US";}
    }
    string T(string en,string russian)=>TerminalLanguages.Text(language,russian,en);
    string Kw(double? value)=>(value?.ToString("0.##",numbers)??"—")+T(" kW"," кВт");
    static TextBlock Label(string text="")=>new(){Text=text,FontSize=24,VerticalAlignment=VerticalAlignment.Center,
        Padding=new Thickness(4,0),TextWrapping=TextWrapping.Wrap};
    internal AntennaEditor():this(GameLanguage()){}
    internal AntennaEditor(bool russian):this(russian?"ru-RU":"en-US"){}
    internal AntennaEditor(string culture){
        language=TerminalLanguages.Match(culture);
        numbers=CultureInfo.GetCultureInfo(language=="cz-CZ"?"cs-CZ":language);
        // Mirror the inspector's 10 px padding and the ItemsPanel's 4 px inset.
        Margin=new Thickness(0,0,14,0);
        var fields=new Grid{ColumnDefinitions=new ColumnDefinitions("35*,65*")};
        fields.ColumnDefinitions[1].MaxWidth=457;
        Children.Add(fields);
        void Add(TextBlock label,Control value){
            int i=fields.RowDefinitions.Count;
            fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(label,i);Grid.SetRow(value,i);Grid.SetColumn(value,1);
            value.VerticalAlignment=VerticalAlignment.Center;
            double gap=(61-value.Height)/2;
            value.Margin=new Thickness(0,gap,3,gap);
            fields.Children.Add(label);fields.Children.Add(value);
        }
        mode.ItemsSource=new ComboBoxItem[]{
            new(){Content=T("Antenna only","Только антенна")},new(){Content=T("Passive radar","Пассивный радар")},
            new(){Content=T("Active radar","Активный радар")},new(){Content=T("Electronic warfare","РЭБ")}};
        mode.SelectedIndex=0;
        broadcast.OnContent=T("On","Вкл.");broadcast.OffContent=T("Off","Выкл.");
        range.LeftCommand=minus=new(this,-1);range.RightCommand=plus=new(this,1);
        range.Content=input;
        Apply.Content=T("Apply","Применить");
        Add(Label(T("Radar Mode","Режим радара")),mode);
        Add(distance,range);
        Add(Label(T("Enable Broadcasting","Включить вещание")),broadcast);
        Add(power,Apply);
        foreach(var label in new[]{state,network,note,result}){
            label.Margin=new Thickness(0,3);
            Children.Add(label);
        }
        // Text-Size-Medium is 24 in the shipped theme. Inherit its font family.
        this.SetValue(TextBlock.FontSizeProperty,24d);
        foreach(var c in new Control[]{mode,range,input,broadcast,Apply})c.SetValue(TextBlock.FontSizeProperty,24d);
        foreach(ComboBoxItem item in mode.Items)item.FontSize=24;
        mode.SelectionChanged+=(_,_)=>Changed();
        input.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Changed();};
        broadcast.IsCheckedChanged+=(_,_)=>Changed();
        input.GotFocus+=(_,_)=>input.SelectAll();
        input.KeyDown+=(_,e)=>{
            if(e.Key==Avalonia.Input.Key.Up)plus.Execute(null);
            else if(e.Key==Avalonia.Input.Key.Down)minus.Execute(null);
            else if(e.Key==Avalonia.Input.Key.Enter&&Apply.IsEnabled)Apply.Focus();
            else return;
            e.Handled=true;
        };
    }
    bool CanStep(int delta)=>current!=null&&mode.SelectedIndex>0&&Km+delta>=1&&Km+delta<=current.View.MaxKm;
    void SetRange(int value)=>input.Text=value.ToString(CultureInfo.InvariantCulture);
    void Changed(){if(!loading){result.IsVisible=false;Preview();}}
    internal void Clear(){current=null;IsVisible=false;mode.IsDropDownOpen=false;}
    internal void Report(string message){
        result.Text=message==null?T("Applied","Применено"):Translate(message);
        result.IsVisible=true;
    }
    string Translate(string message)=>T(English(message),message.Contains("map.log")?"Не удалось сохранить настройки. Проверьте map.log.":message);
    static string English(string message)=>message switch{
        "Применение…"=>"Applying…","Работает"=>"Operational","Выключена"=>"Off","Неисправна"=>"Damaged",
        "Нет питания"=>"No power","Нет замера"=>"No reading","Ожидание запроса"=>"Pending power request",
        "Нехватка питания"=>"Insufficient power","Антенна изменилась или недоступна."=>"Antenna changed or unavailable.",
        "Ожидание идентификатора мира или корабля."=>"Waiting for the world or grid ID.",
        "Сохранённый радиус вне диапазона. Действует штатный режим."=>"Saved range out of bounds. Antenna only.",
        "Нет доступа к питанию или метке HUD. Действует штатный режим."=>"Power or HUD marker unavailable. Antenna only.",
        "Дождитесь ответа на предыдущий запрос."=>"A request is already pending.",
        "Запрос отменён. Проверьте текущий мир и режим."=>"Request cancelled. Check the world and game mode.",
        "Не удалось применить режим. Проверьте питание и доступность антенны."=>"Check antenna access and power.",
        _ when message.Contains("map.log")=>"Could not save settings. Check Orbita/antennas and map.log.",
        _=>"Could not apply antenna settings."
    };
    internal void Refresh(TerminalReading r){
        bool change=Key!=r.View.Key;
        current=r;
        var a=r.View;
        if(change){
            loading=true;result.IsVisible=false;
            SetRange(a.Settings.Km==0?Math.Min(5,a.MaxKm):a.Settings.Km);
            broadcast.IsChecked=!a.Settings.Quiet;
            mode.SelectedIndex=Array.IndexOf(Modes,a.Settings.Mode);
            distance.Text=T("Range","Дальность")+$" (1–{a.MaxKm}"+T(" km"," км")+")";
            loading=false;
        }
        state.Text=Translate(a.Status)+T("  ·  Requested / received  ","  ·  Запрос / получено  ")+Kw(a.RequestedKw)+" / "+Kw(a.FlowKw);
        network.Text=a.BroadcastMeters>0?T("Broadcast range  ","Радиус связи  ")+(a.BroadcastMeters/1000).ToString("0.##",numbers)+T(" km"," км"):
            T("Broadcast off","Вещание выключено");
        if(a.Scanning)network.Text+=a.Sweep is {} scan?
            T("  ·  Contacts  ","  ·  Целей  ")+scan.Total+$"  ·  {DateTimeOffset.FromUnixTimeMilliseconds(scan.Time).LocalDateTime:HH:mm:ss}":
            T("  ·  Waiting for scan","  ·  Ожидание обзора");
        Preview();
    }
    void Preview(){
        if(current==null||loading)return;
        var a=current.View;
        var s=Settings;
        range.IsEnabled=s.Mode!="radio";
        minus.Update();plus.Update();
        bool valid=s.Valid(a.MaxKm);
        Apply.IsEnabled=valid&&(s!=a.Settings||a.Error!=null);
        power.Text=valid?T("New demand  ","После применения  ")+Kw(a.BaseKw+s.Extra(a.MaxKm)):T("Invalid range","Неверная дальность");
        note.Text=!valid?T("Enter a whole number","Введите целое число")+$" (1–{a.MaxKm}).":
            a.Error!=null?Translate(a.Error):
            (s.Mode=="jam"?T("Jamming power ","Мощность РЭБ ")+(100*s.Km/a.MaxKm)+"%. ":"")+
            (s.Quiet?T("Broadcast and HUD marker disabled. ","Вещание и метка HUD отключаются. ")+
                (s.Mode=="active"?T("Active radar remains on. ","Активный радар продолжит поиск. "):"")+
                (current.OtherBroadcast?T("Other antennas are broadcasting.","Есть другие передатчики."):""):"");
        note.IsVisible=note.Text.Length>0;
    }
}
