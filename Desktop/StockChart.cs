using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static Artesanal.Rules;
namespace Artesanal.Desktop;

internal static class StockChart
{
    public static FrameworkElement Build(Database db,Action table){
        var records=db.Read(s=>s.Rows("""
            SELECT 'Insumos' kind,m.name,m.unit,coalesce(sum(l.qty),0) qty,m.minimum minimum
            FROM material m LEFT JOIN rawlot l ON l.material=m.id WHERE m.active=1 OR l.qty>0 GROUP BY m.id
            UNION ALL SELECT 'Produtos',p.name,p.unit,coalesce(sum(f.qty),0),NULL
            FROM product p LEFT JOIN finished f ON f.product=p.id WHERE (p.kind<>'Base' AND p.active=1) OR f.qty>0 GROUP BY p.id
            ORDER BY kind,unit,name
            """));
        var root=new DockPanel{Margin=new Thickness(8)};
        var back=new Button{Content=Locale.T("Voltar à tabela"),HorizontalAlignment=HorizontalAlignment.Left};back.Click+=(_,_)=>table();DockPanel.SetDock(back,Dock.Top);root.Children.Add(back);
        var head=RecordView.Label(Locale.T("Saldo físico"),24,true);DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
        var groups=records.GroupBy(r=>(Kind:r.S("kind"),Unit:r.S("unit"))).ToList();
        var select=new ComboBox{ItemsSource=groups.Select(g=>Locale.T(g.Key.Kind)+" · "+g.Key.Unit).ToList(),Width=210,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,10)};
        DockPanel.SetDock(select,Dock.Top);root.Children.Add(select);
        var caption=RecordView.Label("");DockPanel.SetDock(caption,Dock.Top);root.Children.Add(caption);
        var columns=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Top};
        root.Children.Add(new ScrollViewer{Content=columns,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        void Draw(){
            columns.Children.Clear();if(select.SelectedIndex<0){caption.Text=Locale.T("Nenhum registro para esta consulta.");return;}
            var group=groups[select.SelectedIndex];decimal max=Math.Max(1,group.Max(r=>Math.Max(Qty(r.I("qty")),Qty(r.I("minimum")))));
            caption.Text=group.Key.Kind=="Insumos"?Locale.T("Traço dourado · estoque mínimo"):"";
            foreach(var r in group){
                decimal qty=Qty(r.I("qty")),min=Qty(r.I("minimum"));string unit=group.Key.Unit;
                var stack=new StackPanel{Width=116,Margin=new Thickness(2)};
                var plot=new Canvas{Height=208,Width=110};
                var bar=new Border{Width=45,Height=184*(double)(qty/max),CornerRadius=new CornerRadius(4,4,0,0)};
                bar.SetResourceReference(Border.BackgroundProperty,"Accent");Canvas.SetLeft(bar,32);Canvas.SetBottom(bar,1);plot.Children.Add(bar);
                if(min>0){
                    var mark=new Line{X1=20,X2=90,Y1=0,Y2=0,Stroke=Brushes.DarkGoldenrod,StrokeThickness=2.5,ToolTip=Locale.T("Mínimo")+" · "+min.ToString("0.######")+" "+unit};
                    Canvas.SetBottom(mark,1+184*(double)(min/max));plot.Children.Add(mark);
                }
                var value=RecordView.Label(qty.ToString("0.######"),13,true);value.Width=110;value.TextAlignment=TextAlignment.Center;Canvas.SetBottom(value,184*(double)(qty/max));plot.Children.Add(value);
                stack.Children.Add(plot);var label=RecordView.Label(r.S("name"),13);label.TextAlignment=TextAlignment.Center;stack.Children.Add(label);
                stack.ToolTip=r.S("name")+" · "+qty.ToString("0.######")+" "+unit+(min>0?" · "+Locale.T("Mínimo")+" "+min.ToString("0.######"):"");columns.Children.Add(stack);
            }
        }
        select.SelectionChanged+=(_,_)=>Draw();select.SelectedIndex=groups.Count>0?0:-1;Draw();return root;
    }
}
