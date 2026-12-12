using System.Data;
using System.Windows.Controls.Primitives;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace Artesanal.Desktop;

public static class PlanningViews
{
    public static Window Calendar(Window owner,Database db,DateOnly today)
    {
        var window=new Window{Owner=owner,Title=Locale.T("Calendário de produção"),Width=880,Height=610,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new DockPanel{Margin=new Thickness(16)};window.Content=panel;
        var filters=new WrapPanel();DockPanel.SetDock(filters,Dock.Top);panel.Children.Add(filters);
        var basis=new DatePicker{SelectedDate=today.ToDateTime(TimeOnly.MinValue),Margin=new Thickness(6)};var format=new ComboBox{ItemsSource=new[]{Locale.T("Mês"),Locale.T("Semana")},SelectedIndex=0,Width=100,Margin=new Thickness(6)};
        filters.Children.Add(new TextBlock{Text=Locale.T("Período de")});filters.Children.Add(basis);filters.Children.Add(format);var content=new Grid();panel.Children.Add(content);int ticket=0;
        async Task Draw(){
            if(basis.SelectedDate is not DateTime dt)return;int serial=++ticket;
            var chosen=DateOnly.FromDateTime(dt);var a=format.SelectedIndex==0?new DateOnly(chosen.Year,chosen.Month,1):chosen.AddDays(-((int)chosen.DayOfWeek+6)%7);var b=format.SelectedIndex==0?a.AddMonths(1).AddDays(-1):a.AddDays(6);
            try{
                var entries=await Task.Run(()=>db.Read(s=>s.Rows("SELECT j.date d,'OP '||j.id||' • '||p.name v FROM job j JOIN version v ON v.id=j.version JOIN product p ON p.id=v.product WHERE j.date BETWEEN $0 AND $1 AND j.status<>'Cancelada' UNION ALL SELECT substr(x.start,1,10),substr(x.start,12,5)||' '||x.stage||' • '||coalesce(e.name,'manual') FROM slot x JOIN job j ON j.id=x.job LEFT JOIN equipment e ON e.id=x.equipment WHERE substr(x.start,1,10) BETWEEN $0 AND $1 AND j.status<>'Cancelada' ORDER BY 1,2",a,b)));if(serial!=ticket)return;
                content.Children.Clear();var days=new UniformGrid{Columns=7};content.Children.Add(days);
                foreach(var label in new[]{"Seg","Ter","Qua","Qui","Sex","Sáb","Dom"})days.Children.Add(new TextBlock{Text=Locale.T(label),FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(4)});
                for(int i=0;i<((int)a.DayOfWeek+6)%7;i++)days.Children.Add(new Border());
                for(var date=a;date<=b;date=date.AddDays(1)){
                    var stack=new StackPanel();stack.Children.Add(new TextBlock{Text=date.Day.ToString(),FontWeight=FontWeights.SemiBold});var daily=entries.Where(x=>x.S("d")==Rules.Iso(date)).ToList();
                    foreach(var item in daily.Take(2))stack.Children.Add(new TextBlock{Text=item.S("v"),TextTrimming=TextTrimming.CharacterEllipsis,FontSize=11});
                    if(daily.Count>2)stack.Children.Add(new TextBlock{Text="+"+(daily.Count-2)+" atividades",FontSize=11});
                    var button=new Button{Content=stack,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Top,Margin=new Thickness(2),Padding=new Thickness(5)};
                    string heading=date.ToString("dd/MM/yyyy");button.Click+=(_,_)=>MessageBox.Show(window,daily.Count==0?"Sem atividade planejada.":string.Join("\n",daily.Select(r=>r.S("v"))),heading);days.Children.Add(button);
                }
            }catch(Exception ex){MessageBox.Show(window,App.Friendly(ex));}
        }
        window.Loaded+=async(_,_)=>await Draw();basis.SelectedDateChanged+=async(_,_)=>await Draw();format.SelectionChanged+=async(_,_)=>await Draw();return window;
    }
}
