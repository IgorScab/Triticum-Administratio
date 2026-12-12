using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Artesanal.Desktop;

internal sealed record PriceSheet(string Product,string Unit,decimal Yield,decimal? BatchCost,
    decimal? UnitCost,decimal? Suggested,Need[] Needs,decimal? Energy,decimal? ActiveHours)
{
    static string Amount(decimal? n,bool precise=false)=>n is not decimal value?"—":
        precise && Math.Abs(value)<1 && value!=0?value.ToString("C6",Money.Region):Money.Format(value);

    public static void Open(Window owner,DataTable calculations){
        var price=(PriceSheet)calculations.ExtendedProperties["sheet"]!;
        var dialog=RecordView.Dialog(owner,"Precificar",960,710);
        var body=new StackPanel{Margin=new Thickness(22,16,22,20)};
        body.Children.Add(RecordView.Label(price.Product,26,true));
        body.Children.Add(RecordView.Label($"{Locale.T("Rendimento")} {price.Yield:0.######} {price.Unit}"));
        var cards=new UniformGrid{Columns=3,Margin=new Thickness(0,10,0,8)};
        cards.Children.Add(RecordView.Card("Custo variável do lote",Amount(price.BatchCost)));
        cards.Children.Add(RecordView.Card(Locale.T("Custo variável unitário")+" / "+price.Unit,Amount(price.UnitCost,true)));
        cards.Children.Add(RecordView.Card("Preço pela margem",Amount(price.Suggested,true)));body.Children.Add(cards);
        var missing=price.Needs.Where(n=>!n.Cost.HasValue).Select(n=>n.Name).ToList();
        if(missing.Count>0){
            var expander=new Expander{Header=Locale.T("Componentes sem custo")+" ("+missing.Count+")",Margin=new Thickness(0,2,0,8),
                Content=RecordView.Label(string.Join(" · ",missing))};
            body.Children.Add(expander);
        }
        if(!price.Energy.HasValue)body.Children.Add(RecordView.Label(Locale.T("Energia pendente. Informe a energia por fornada ou complete os dados das etapas e dos equipamentos.")));
        body.Children.Add(RecordView.Label(Locale.T("Composição"),18,true));
        var t=new DataTable();t.Columns.Add("Componente");t.Columns.Add("Quantidade",typeof(decimal));t.Columns.Add("Unidade");
        t.Columns.Add("Custo",typeof(decimal)).ExtendedProperties["format"]="C2";t.Columns.Add("Padeiro %",typeof(decimal));
        foreach(var n in price.Needs)t.Rows.Add(n.Name,n.Quantity,n.Unit,n.Cost,n.BakersPercent);
        var grid=RecordView.GridFor(t);grid.MaxHeight=350;body.Children.Add(grid);
        var detail=calculations.Clone();detail.Rows.Clear();
        foreach(DataRow row in calculations.Rows.Cast<DataRow>().Skip((int)calculations.ExtendedProperties["analysisStart"]!)){
            var values=row.ItemArray;
            if(Equals(values[0],"Horas ativas previstas") && price.ActiveHours.HasValue){values[1]=(price.ActiveHours.Value*60).ToString("0.##",Rules.Br);values[2]="min";}
            detail.Rows.Add(values);
        }
        body.Children.Add(new Expander{Header=Locale.T("Detalhes do cálculo"),Margin=new Thickness(0,14,0,0),Content=RecordView.GridFor(detail)});
        dialog.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};dialog.ShowDialog();
    }
}
