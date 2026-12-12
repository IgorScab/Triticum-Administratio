using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Artesanal.Desktop;

internal sealed class NavigationGroup : GroupDescription
{
    public override object GroupNameFromItem(object item,int level,CultureInfo culture)=>item switch
    {
        "Visão geral" or "Calendário geral" or "Agenda do dia"=>"Painel",
        "Produtos" or "Fichas e receitas" or "Insumos" or "Estoque" or "Produção" or "Equipamentos"=>"Operação",
        "Clientes e fornecedores" or "Encomendas"=>"Comercial",
        "Financeiro" or "Indicadores" or "Simulações"=>"Finanças e análise",
        _=>"Consultas"
    };
}

internal sealed class LayoutPreferences
{
    static string FileName=>Path.Combine(App.DataDir,"visualizacao.json");
    public bool MenuHidden{get;set;}
    public Dictionary<string,HashSet<string>> HiddenColumns{get;set;}=new();
    public HashSet<string> Hidden(string view)
    {
        if(!HiddenColumns.TryGetValue(view,out var value) || value==null)HiddenColumns[view]=value=new();
        return value;
    }
    public static LayoutPreferences Load()
    {
        try{
            if(File.Exists(FileName) && JsonSerializer.Deserialize<LayoutPreferences>(File.ReadAllText(FileName)) is {HiddenColumns:not null} layout)return layout;
        }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){App.Log(ex);}
        return new();
    }
    public void Save()
    {
        var temp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,JsonSerializer.Serialize(this));File.Move(temp,FileName,true);}
        finally{File.Delete(temp);}
    }
}

public partial class MainWindow
{
    void SaveLayout()
    {
        try{layout.Save();}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Model.Status="A visualização foi aplicada nesta sessão. "+App.Friendly(ex);}
    }
    void ApplyNavigation()
    {
        Sidebar.Visibility=layout.MenuHidden?Visibility.Collapsed:Visibility.Visible;
        NavigationWidth.Width=new GridLength(layout.MenuHidden?0:202);
        var label=layout.MenuHidden?"Mostrar menu":"Recolher menu";
        label=Locale.T(label);MenuToggle.ToolTip=label;AutomationProperties.SetName(MenuToggle,label);
    }
    void ToggleNavigation(object sender,RoutedEventArgs e)
    {
        layout.MenuHidden=!layout.MenuHidden;ApplyNavigation();SaveLayout();
    }
    void ChooseColumns(object sender,RoutedEventArgs e)
    {
        var view=Model.View;var columns=Table.Columns.OrderBy(c=>c.DisplayIndex).ToList();
        if(columns.Count==0){Model.Status="Esta consulta ainda não tem colunas disponíveis.";return;}
        var hidden=layout.Hidden(view);
        var menu=new ContextMenu{PlacementTarget=(Button)sender,Placement=PlacementMode.Bottom};
        foreach(var column in columns){
            var label=column.SortMemberPath;
            var item=new MenuItem{Header=Locale.T(label),IsCheckable=true,IsChecked=column.Visibility==Visibility.Visible,StaysOpenOnClick=true};
            item.Click+=(_,_)=>{
                if(!item.IsChecked && columns.Count(c=>c.Visibility==Visibility.Visible)==1){
                    item.IsChecked=true;Model.Status="Mantenha pelo menos uma coluna visível.";return;
                }
                column.Visibility=item.IsChecked?Visibility.Visible:Visibility.Collapsed;
                if(item.IsChecked)hidden.Remove(label);else hidden.Add(label);
                SaveLayout();
            };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var restore=new MenuItem{Header=Locale.T("Mostrar todas")};
        restore.Click+=(_,_)=>{hidden.Clear();foreach(var column in columns)column.Visibility=Visibility.Visible;SaveLayout();};
        menu.Items.Add(restore);menu.IsOpen=true;
    }
}
