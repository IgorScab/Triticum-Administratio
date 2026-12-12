using System.ComponentModel;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Artesanal.Desktop;

internal static class RecordView
{
    public static Window Dialog(Window owner,string title,double width=900,double height=650)=>new(){
        Owner=owner,Title=Locale.T(title),Width=Math.Min(width,SystemParameters.WorkArea.Width-32),
        Height=Math.Min(height,SystemParameters.WorkArea.Height-40),WindowStartupLocation=WindowStartupLocation.CenterOwner
    };
    public static TextBlock Label(string text,double size=14,bool bold=false)=>new(){
        Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,5)
    };
    public static Border Card(string label,string value){
        var panel=new StackPanel();
        panel.Children.Add(Label(Locale.T(label),12));panel.Children.Add(Label(value,22,true));
        var card=new Border{Padding=new Thickness(14,7,14,10),Margin=new Thickness(0,0,8,8),CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(1),Child=panel};
        card.SetResourceReference(Border.BackgroundProperty,"Surface");card.SetResourceReference(Border.BorderBrushProperty,"Line");return card;
    }
    public static void StyleColumn(DataGridAutoGeneratingColumnEventArgs e){
        e.Column.Header=Locale.T(e.PropertyName);e.Column.SortMemberPath=e.PropertyName;
        if(e.Column is not DataGridTextColumn c)return;
        var style=new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(9,0,9,0)));
        style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center));
        style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));
        style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new Binding("Text"){RelativeSource=RelativeSource.Self}));
        if(e.PropertyType==typeof(long)||e.PropertyType==typeof(int)||e.PropertyType==typeof(decimal)||e.PropertyType==typeof(double))
            style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty,TextAlignment.Right));
        c.ElementStyle=style;
        if(e.PropertyName is "Nome" or "Produto" or "Componente" or "Componente ou métrica"){c.Width=new DataGridLength(1,DataGridLengthUnitType.Star);c.MinWidth=145;}else c.MinWidth=60;c.MaxWidth=e.PropertyName is "Conservação" or "Observações" or "Referência"?245:420;
    }
    public static DataGrid GridFor(DataTable t){
        var grid=new DataGrid{IsReadOnly=true,SelectionMode=DataGridSelectionMode.Single,ItemsSource=t.DefaultView};
        grid.AutoGeneratingColumn+=(_,e)=>{
            StyleColumn(e);
            if(e.Column is DataGridTextColumn c){
                var format=t.Columns[e.PropertyName]!.ExtendedProperties["format"] as string;
                c.Binding=new Binding("["+e.PropertyName+"]"){StringFormat=format??(e.PropertyType==typeof(decimal)?"#,##0.######":null),
                    ConverterCulture=format?.StartsWith("C")==true?Money.Region:Rules.Br,TargetNullValue="—"};
            }
        };
        grid.Sorting+=(_,e)=>{
            e.Handled=true;var old=e.Column.SortDirection;foreach(var c in grid.Columns)c.SortDirection=null;
            e.Column.SortDirection=old==null?ListSortDirection.Ascending:old==ListSortDirection.Ascending?ListSortDirection.Descending:null;
            t.DefaultView.Sort=e.Column.SortDirection==null?"":"["+e.Column.SortMemberPath+"]"+(e.Column.SortDirection==ListSortDirection.Descending?" DESC":" ASC");
        };
        return grid;
    }
    public static void Detail(Window owner,DataRowView row){
        var table=row.Row.Table;var dialog=Dialog(owner,table.TableName,680,545);
        var root=new DockPanel{Margin=new Thickness(24,18,24,16)};
        var titleColumn=new[]{"Nome","Descrição","Produto","Cliente"}.FirstOrDefault(k=>table.Columns.Contains(k) && !string.IsNullOrWhiteSpace(row[k].ToString()));
        var title=Label(titleColumn==null?Locale.T(table.TableName):row[titleColumn].ToString()!,22,true);
        DockPanel.SetDock(title,Dock.Top);root.Children.Add(title);
        var close=new Button{Content=Locale.T("Fechar"),IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
        DockPanel.SetDock(close,Dock.Bottom);root.Children.Add(close);
        var body=new StackPanel();
        foreach(DataColumn c in table.Columns){
            if(c.ColumnName==titleColumn)continue;
            var value=row[c.ColumnName];string text=value switch{
                DBNull=>"—",DateTime d=>d.ToString("d",Rules.Br),
                long id when c.ColumnName=="Ativo"=>Locale.T(id==1?"Sim":"Não"),
                long id=>PublicCodes.Display(table.TableName,c.ColumnName,id),
                decimal n when Equals(c.ExtendedProperties["format"],"C2")=>Money.Format(n),
                decimal n=>n.ToString("#,##0.######",Rules.Br),_=>Convert.ToString(value,Rules.Br)??""};
            var grid=new Grid();grid.ColumnDefinitions.Add(new(){Width=new GridLength(150)});grid.ColumnDefinitions.Add(new());
            var label=Label(Locale.T(c.ColumnName),12,true);label.SetResourceReference(TextBlock.ForegroundProperty,"Muted");grid.Children.Add(label);
            var field=Label(string.IsNullOrWhiteSpace(text)?"—":text);Grid.SetColumn(field,1);grid.Children.Add(field);
            var band=new Border{Child=grid,Padding=new Thickness(9,5,9,5),BorderThickness=new Thickness(0,0,0,1)};
            band.SetResourceReference(Border.BorderBrushProperty,"Line");band.SetResourceReference(Border.BackgroundProperty,"Surface");body.Children.Add(band);
        }
        root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.Content=root;dialog.ShowDialog();
    }
}
