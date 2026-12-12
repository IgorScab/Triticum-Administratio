using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Artesanal.Desktop;

internal sealed class AgendaPanel : Grid
{
    readonly Database db;
    readonly DateOnly today;
    DateOnly selected;
    readonly CultureInfo culture=CultureInfo.GetCultureInfo(Locale.Code);
    readonly UniformGrid days=new(){Columns=7};
    readonly TextBlock monthTitle=new(){FontWeight=FontWeights.SemiBold,FontSize=20,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,16,0)};
    readonly TextBlock dayTitle=new(){FontWeight=FontWeights.SemiBold,FontSize=16,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};
    readonly StackPanel events=new();
    readonly ComboBox filter=new(){MinWidth=110};
    readonly DatePicker jump=new(){Width=132,Margin=new Thickness(4)};
    readonly Button previous=new(),next=new();
    List<CalendarEntry> entries=[];
    bool syncing;
    int request;
    readonly string[] groups=["Todos","Encomendas","Produção","Insumos","Estoque","Financeiro","Equipamentos","Registros","Simulações"];
    public AgendaPanel(Database db,DateOnly today)
    {
        this.db=db;this.today=today;selected=today;
        RowDefinitions.Add(new(){Height=GridLength.Auto});RowDefinitions.Add(new());
        var bar=new WrapPanel{Margin=new Thickness(0,4,0,12)};Children.Add(bar);bar.Children.Add(monthTitle);
        void Nav(Button btn,string caption,string accessible,Action action){
            btn.Content=caption;btn.ToolTip=Locale.T(accessible);AutomationProperties.SetName(btn,Locale.T(accessible));
            btn.Click+=(_,_)=>action();bar.Children.Add(btn);
        }
        Nav(previous,"‹","Anterior",()=>Select(selected.AddMonths(-1)));Nav(new Button(),Locale.T("Hoje"),"Hoje",()=>Select(today));
        Nav(next,"›","Próxima",()=>Select(selected.AddMonths(1)));
        bar.Children.Add(jump);AutomationProperties.SetName(jump,Locale.T("Data"));
        jump.SelectedDateChanged+=(_,_)=>{if(!syncing && jump.SelectedDate is DateTime date)Select(DateOnly.FromDateTime(date));};
        filter.ItemsSource=groups.Select(Locale.T).ToArray();filter.SelectedIndex=0;bar.Children.Add(filter);
        AutomationProperties.SetName(filter,Locale.T("Categoria"));filter.SelectionChanged+=(_,_)=>Draw();
        var content=new Grid();content.ColumnDefinitions.Add(new(){Width=new GridLength(2.7,GridUnitType.Star)});content.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star),MinWidth=145});
        SetRow(content,1);Children.Add(content);
        var calendar=new DockPanel();content.Children.Add(calendar);var weekdays=new UniformGrid{Columns=7};
        DockPanel.SetDock(weekdays,Dock.Top);calendar.Children.Add(weekdays);
        foreach(var weekday in new[]{"Seg","Ter","Qua","Qui","Sex","Sáb","Dom"})
            weekdays.Children.Add(new TextBlock{Text=Locale.T(weekday),HorizontalAlignment=HorizontalAlignment.Center,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,4,2,7)});
        calendar.Children.Add(days);
        var details=new DockPanel{Margin=new Thickness(14,3,0,0)};SetColumn(details,1);content.Children.Add(details);
        DockPanel.SetDock(dayTitle,Dock.Top);details.Children.Add(dayTitle);
        details.Children.Add(new ScrollViewer{Content=events,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
    }
    void Select(DateOnly date){
        bool newMonth=(selected.Year,selected.Month)!=(date.Year,date.Month);selected=date;
        if(newMonth)RefreshMonth();else Draw();
    }
    public async void RefreshMonth(){
        var serial=++request;entries=[];Draw();
        try{
            var month=selected;
            var result=await Task.Run(()=>db.Read(s=>BusinessCalendar.Month(s,month)));
            if(serial==request){entries=result;Draw();}
        }catch(Exception ex){if(serial==request){events.Children.Clear();events.Children.Add(new TextBlock{Text=App.Friendly(ex),TextWrapping=TextWrapping.Wrap});App.Log(ex);}}
    }
    string Describe(CalendarEntry e)=>string.Join(" · ",new[]{e.Time,Locale.T(e.Kind),e.Subject,e.State==e.Kind?"":Locale.T(e.State),e.Amount.HasValue?Money.Format(e.Amount.Value/100m):""}.Where(s=>s!=""));
    void Draw(){
        var first=new DateOnly(selected.Year,selected.Month,1);
        monthTitle.Text=first.ToDateTime(TimeOnly.MinValue).ToString("Y",culture);dayTitle.Text=selected.ToDateTime(TimeOnly.MinValue).ToString("D",culture);
        syncing=true;jump.SelectedDate=selected.ToDateTime(TimeOnly.MinValue);syncing=false;
        previous.IsEnabled=first.Year!=1 || first.Month!=1;next.IsEnabled=first.Year!=9999 || first.Month!=12;
        var visible=entries.Where(e=>filter.SelectedIndex<=0 || e.Group==groups[filter.SelectedIndex]).ToLookup(e=>e.Day);
        days.Children.Clear();int offset=((int)first.DayOfWeek+6)%7;
        for(int i=0;i<offset;i++)days.Children.Add(new Border());
        int count=DateTime.DaysInMonth(first.Year,first.Month);days.Rows=(offset+count+6)/7;
        for(int n=1;n<=count;n++){
            var date=new DateOnly(first.Year,first.Month,n);var items=visible[date].ToList();
            var stack=new StackPanel{ClipToBounds=true};
            stack.Children.Add(new TextBlock{Text=n.ToString(),FontSize=15,FontWeight=date==today?FontWeights.Bold:FontWeights.Normal});
            if(items.Count>0){
                var summary=new TextBlock{Text=Locale.T(items[0].Kind)+(items.Count>1?"  +"+(items.Count-1):""),TextTrimming=TextTrimming.CharacterEllipsis,FontSize=11};
                stack.Children.Add(summary);
            }
            var button=new Button{Content=stack,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Top,Margin=new Thickness(1),Padding=new Thickness(5,3,4,2)};
            if(date==selected){button.SetResourceReference(Control.BorderBrushProperty,"Accent");button.BorderThickness=new Thickness(2);}
            AutomationProperties.SetName(button,date.ToString("dd/MM/yyyy")+" · "+items.Count);
            button.Click+=(_,_)=>Select(date);days.Children.Add(button);
        }
        events.Children.Clear();
        if(!visible[selected].Any())events.Children.Add(new TextBlock{Text=Locale.T("Nenhum evento neste dia."),TextWrapping=TextWrapping.Wrap});
        foreach(var group in visible[selected].GroupBy(e=>e.Group)){
            var heading=new TextBlock{Text=Locale.T(group.Key),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,3)};
            events.Children.Add(heading);
            foreach(var item in group)events.Children.Add(new TextBlock{Text=Describe(item),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,6)});
        }
    }
}
