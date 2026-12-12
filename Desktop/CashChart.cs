using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Artesanal.Desktop;

internal sealed class CashChart : Window
{
    internal sealed record Bucket(string Date,decimal In,decimal Out);
    internal sealed record Series(decimal Opening,List<Bucket> Buckets,bool Monthly);
    internal static Series Read(Session s,DateOnly start,DateOnly end)
    {
        Rules.Require(end>=start,"Confira o período selecionado.");
        bool monthly=end.DayNumber-start.DayNumber>62;
        var opening=s.Num("SELECT sum(cash) FROM journal WHERE day<$0",start)/100m;
        var rows=s.Rows("SELECT substr(day,1,$2) period,sum(max(cash,0)) incoming,-sum(min(cash,0)) outgoing FROM journal WHERE day BETWEEN $0 AND $1 AND cash<>0 AND kind<>'Transferência' GROUP BY period ORDER BY period",start,end,monthly?7:10);
        return new(opening,rows.Select(r=>new Bucket(r.S("period"),r.I("incoming")/100m,r.I("outgoing")/100m)).ToList(),monthly);
    }
    readonly Canvas plot=new(){ClipToBounds=true,MinHeight=150};
    readonly ComboBox mode=new(){MinWidth=180};
    readonly Series data;
    readonly DateOnly start,end;
    public CashChart(Window owner,Series series,DateOnly start,DateOnly end)
    {
        Owner=owner;data=series;this.start=start;this.end=end;Title=Locale.T("Gráficos de caixa");
        Width=Math.Min(880,SystemParameters.WorkArea.Width-32);Height=450;MinWidth=430;MinHeight=300;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var layout=new DockPanel{Margin=new Thickness(20)};Content=layout;
        var top=new StackPanel{Orientation=Orientation.Vertical};DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
        top.Children.Add(new TextBlock{Text=Title,FontSize=23,FontWeight=FontWeights.SemiBold});
        top.Children.Add(new TextBlock{Text=$"{start:d} – {end:d}    ·    {new RegionInfo(Money.Region.Name).ISOCurrencySymbol}",Margin=new Thickness(0,2,0,9)});
        mode.ItemsSource=new[]{"Entradas de caixa","Saídas de caixa","Variação de caixa","Saldo de caixa"}.Select(Locale.T).ToArray();
        System.Windows.Automation.AutomationProperties.SetName(mode,Title);
        mode.SelectedIndex=0;mode.HorizontalAlignment=HorizontalAlignment.Left;top.Children.Add(mode);layout.Children.Add(plot);
        mode.SelectionChanged+=(_,_)=>Draw();plot.SizeChanged+=(_,_)=>Draw();
    }
    void Draw()
    {
        plot.Children.Clear();if(plot.ActualWidth<150 || plot.ActualHeight<80)return;
        Brush ink=(Brush)FindResource("Ink"), muted=(Brush)FindResource("Muted"), grid=(Brush)FindResource("Line"), accent=(Brush)FindResource("Accent");
        void Label(string value,double x,double y,bool right=false){
            var item=new TextBlock{Text=value,FontSize=11,Foreground=muted};item.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            Canvas.SetLeft(item,Math.Max(0,Math.Min(plot.ActualWidth-item.DesiredSize.Width,x-(right?item.DesiredSize.Width:0))));Canvas.SetTop(item,y);plot.Children.Add(item);
        }
        if(data.Buckets.Count==0 && mode.SelectedIndex!=3){Label(Locale.T("Nenhum registro para esta consulta."),10,35);return;}
        var region=CultureInfo.GetCultureInfo(Locale.Code);
        var points=new List<(DateOnly From,DateOnly To,decimal Value)>();decimal balance=data.Opening;
        var grouped=data.Buckets.ToDictionary(b=>b.Date);
        var first=data.Monthly?new DateOnly(start.Year,start.Month,1):start;
        // Group very long ranges into a bounded number of chart columns.
        int periods=data.Monthly?(end.Year-first.Year)*12+end.Month-first.Month+1:end.DayNumber-first.DayNumber+1;
        int stride=Math.Max(1,(int)Math.Ceiling(periods/62d));
        for(int i=0;i<periods;i+=stride){
            decimal incoming=0,outgoing=0;
            for(int j=i;j<Math.Min(periods,i+stride);j++){
                var day=data.Monthly?first.AddMonths(j):first.AddDays(j);
                if(grouped.TryGetValue(day.ToString(data.Monthly?"yyyy-MM":"yyyy-MM-dd",CultureInfo.InvariantCulture),out var bucket)){incoming+=bucket.In;outgoing+=bucket.Out;}
            }
            balance+=incoming-outgoing;
            var last=Math.Min(periods,i+stride)-1;
            var from=data.Monthly?first.AddMonths(i):first.AddDays(i);
            var through=data.Monthly?first.AddMonths(last):first.AddDays(last);
            points.Add((from,through,mode.SelectedIndex switch{0=>incoming,1=>outgoing,2=>incoming-outgoing,_=>balance}));
        }
        decimal low=Math.Min(0,points.Min(p=>p.Value)), high=Math.Max(0,points.Max(p=>p.Value));if(low==high)high=low+1;
        double left=Math.Min(plot.ActualWidth*.38,Math.Max(65,Math.Max(Money.Format(low).Length,Money.Format(high).Length)*7+10)),top=20,
            width=plot.ActualWidth-left-15,height=plot.ActualHeight-top-34,step=width/points.Count;
        double Y(decimal v)=>top+height*(double)((high-v)/(high-low));
        void Line(double x,double y,double xx,double yy,Brush color,double thickness=1)=>plot.Children.Add(new Line{X1=x,Y1=y,X2=xx,Y2=yy,Stroke=color,StrokeThickness=thickness});
        for(int i=0;i<=4;i++){var value=low+(high-low)*i/4;var y=Y(value);Line(left,y,left+width,y,grid);Label(Money.Format(value),left-6,y-7,true);}
        Line(left,Y(0),left+width,Y(0),muted);
        double previous=0,prevY=0;int labelEvery=Math.Max(1,(int)Math.Ceiling(points.Count/Math.Max(1,width/82)));
        for(int i=0;i<points.Count;i++){
            var p=points[i];double x=left+step*(i+.5),y=Y(p.Value);
            string format=data.Monthly?"MMM yyyy":"d";
            string date=p.From.ToString(format,region);
            string range=p.From==p.To?date:date+" – "+p.To.ToString(format,region);
            string tip=range+" · "+Money.Format(p.Value);
            if(mode.SelectedIndex==3){
                if(i>0)Line(previous,prevY,x,y,accent,2);
                var marker=new Ellipse{Width=7,Height=7,Fill=ink,ToolTip=tip};Canvas.SetLeft(marker,x-3.5);Canvas.SetTop(marker,y-3.5);plot.Children.Add(marker);
            }else{
                double w=Math.Min(35,step*.72);var bar=new Rectangle{Width=w,Height=Math.Max(1,Math.Abs(Y(0)-y)),Fill=accent,ToolTip=tip};Canvas.SetTop(bar,Math.Min(y,Y(0)));Canvas.SetLeft(bar,x-w/2);plot.Children.Add(bar);
            }
            if(i%labelEvery==0)Label(date,x-20,top+height+5);previous=x;prevY=y;
        }
    }
}
