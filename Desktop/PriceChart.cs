using System.Data;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Artesanal.Desktop;
internal static class PriceChart
{
    sealed record Series(string Material,string Supplier,string Unit)
    {
        public override string ToString()=>Material+"  •  "+(Supplier.Length==0?Locale.T("Fornecedor não informado"):Supplier);
    }
    public static Window Open(Window owner,DataTable table)
    {
        var dialog=new Window{Owner=owner,Title=Locale.T("Evolução do preço de aquisição"),Width=850,Height=515,MinWidth=480,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var root=new DockPanel{Margin=new Thickness(20)};dialog.Content=root;
        var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        header.Children.Add(new TextBlock{Text=dialog.Title,FontSize=22,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)});
        var groups=table.AsEnumerable().GroupBy(r=>new Series((string)r["Insumo"],(string)r["Fornecedor"],(string)r["Unidade"]))
            .ToDictionary(g=>g.Key,g=>g.OrderBy(r=>r.Field<DateTime>("Data")).ThenBy(r=>r.Field<long>("Compra")).ToArray());
        var series=new ComboBox{ItemsSource=groups.Keys,MaxWidth=490,HorizontalAlignment=HorizontalAlignment.Left,MinWidth=240};
        AutomationProperties.SetName(series,"Insumo e fornecedor");header.Children.Add(series);
        var yTitle=new TextBlock{FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,14,0,2)};header.Children.Add(yTitle);
        var detail=new TextBlock{Margin=new Thickness(0,7,0,0),TextWrapping=TextWrapping.Wrap};DockPanel.SetDock(detail,Dock.Bottom);root.Children.Add(detail);
        var area=new Canvas{ClipToBounds=true,Focusable=true,Background=Brushes.Transparent};root.Children.Add(area);
        AutomationProperties.SetName(area,"Histórico de preços por compra");
        int selected=0;double left=0,right=0;DataRow[] rows=[];
        Brush Color(string key)=>(Brush)dialog.FindResource(key);
        void Label(string text,double x,double y,int align=0,bool muted=true){
            var label=new TextBlock{Text=text,FontSize=12,Foreground=Color(muted?"Muted":"Ink"),IsHitTestVisible=false};
            label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            var width=label.DesiredSize.Width;double offset=align==1?width/2:align==2?width:0;
            Canvas.SetLeft(label,Math.Clamp(x-offset,0,Math.Max(0,area.ActualWidth-width)));Canvas.SetTop(label,y);area.Children.Add(label);
        }
        void Line(double x,double y,double x2,double y2,Brush brush,double weight=1)=>area.Children.Add(new Line{X1=x,Y1=y,X2=x2,Y2=y2,Stroke=brush,StrokeThickness=weight,IsHitTestVisible=false});
        static string Number(decimal n)=>n.ToString("0.########################",Rules.Br);
        void Draw(){
            area.Children.Clear();if(series.SelectedItem is not Series key){detail.Text=Locale.T("Nenhuma compra no período selecionado.");return;}
            rows=groups[key];selected=Math.Clamp(selected,0,rows.Length-1);
            decimal Price(int i)=>rows[i].Field<decimal>("R$ por unidade-base");
            string Day(int i)=>rows[i].Field<DateTime>("Data").ToString("dd/MM/yyyy");
            string Purchase(int i)=>"#"+rows[i].Field<long>("Compra");
            yTitle.Text=Locale.T("Custo de aquisição")+" ("+Money.Symbol+"/"+key.Unit+")";detail.Text=$"{Locale.T("Compra")} {Purchase(selected)}   ·   {Day(selected)}   ·   {Money.Symbol} {Number(Price(selected))}/{key.Unit}";
            var width=area.ActualWidth;var height=area.ActualHeight;if(width<240||height<130)return;
            var min=rows.Min(r=>r.Field<decimal>("R$ por unidade-base"));var max=rows.Max(r=>r.Field<decimal>("R$ por unidade-base"));
            var pad=min==max?(max==0?0.01m:max/8):(max-min)/8;
            var low=Math.Max(0,min-pad);var high=max+pad;
            var target=(high-low)/4;decimal power=1;
            while(power>target && power>0.000000000000000000000000001m)power/=10;
            while(power*10<=target)power*=10;
            var step=new[]{1m,2m,5m,10m}.Select(n=>n*power).First(n=>n>=target);
            low=decimal.Floor(low/step)*step;high=decimal.Ceiling(high/step)*step;
            var labels=new List<decimal>();for(var tick=low;tick<=high;tick+=step)labels.Add(tick);
            left=Math.Max(64,labels.Max(t=>Number(t).Length)*8+16);right=width-42;double top=20,bottom=height-60;
            double X(int i)=>rows.Length==1?left:left+(right-left)*i/(rows.Length-1);
            double Y(decimal v)=>bottom-(bottom-top)*(double)((v-low)/(high-low));
            foreach(var tick in labels){var y=Y(tick);Line(left,y,right,y,Color("Line"));Label(Number(tick),left-9,y-8,2);}
            Line(left,top,left,bottom,Color("Muted"));Line(left,bottom,right,bottom,Color("Muted"));
            int slots=Math.Max(2,(int)((right-left)/100));int count=Math.Min(rows.Length,slots);
            for(int j=0;j<count;j++){
                int i=count==1?0:(int)Math.Round((double)j*(rows.Length-1)/(count-1));var x=X(i);
                Line(x,bottom,x,bottom+5,Color("Muted"));Label(Day(i),x,bottom+6,1);Label(Purchase(i),x,bottom+21,1);
            }
            Label(Locale.T("Compras em ordem de recebimento"),(left+right)/2,bottom+40,1);
            // A theme-independent pair provides contrast even for very light custom accents.
            var dark=((SolidColorBrush)Color("Paper")).Color.R<128;
            var ink=new SolidColorBrush(dark?Colors.LightPink:System.Windows.Media.Color.FromRgb(100,30,50));
            var curve=new Polyline{Stroke=ink,StrokeThickness=2.2,StrokeLineJoin=System.Windows.Media.PenLineJoin.Round,IsHitTestVisible=false};
            for(int i=0;i<rows.Length;i++)curve.Points.Add(new Point(X(i),Y(Price(i))));area.Children.Add(curve);
            void Dot(int i,double size,bool active){
                var mark=new Ellipse{Width=size,Height=size,Fill=active?ink:Color("Surface"),Stroke=ink,StrokeThickness=2,IsHitTestVisible=false};
                Canvas.SetLeft(mark,X(i)-size/2);Canvas.SetTop(mark,Y(Price(i))-size/2);area.Children.Add(mark);
            }
            if(rows.Length<=120)for(int i=0;i<rows.Length;i++)Dot(i,7,false);
            else{Dot(0,7,false);Dot(rows.Length-1,7,false);}
            Dot(selected,10,true);
        }
        void SelectAt(double x){
            if(rows.Length==0||right<=left)return;
            int next=(int)Math.Round(Math.Clamp((x-left)/(right-left),0,1)*(rows.Length-1));
            if(next!=selected){selected=next;Draw();}
        }
        area.MouseMove+=(_,e)=>SelectAt(e.GetPosition(area).X);
        area.MouseLeftButtonDown+=(_,e)=>{area.Focus();SelectAt(e.GetPosition(area).X);};
        area.KeyDown+=(_,e)=>{if(rows.Length==0)return;if(e.Key is Key.Left or Key.Right){selected=Math.Clamp(selected+(e.Key==Key.Right?1:-1),0,rows.Length-1);Draw();e.Handled=true;}};
        series.SelectionChanged+=(_,_)=>{selected=0;Draw();};area.SizeChanged+=(_,_)=>Draw();
        series.SelectedIndex=groups.Count>0?0:-1;return dialog;
    }
}
