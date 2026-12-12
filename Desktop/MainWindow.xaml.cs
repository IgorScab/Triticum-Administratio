using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Artesanal.Reports;
using Microsoft.Win32;
using static Artesanal.Rules;
namespace Artesanal.Desktop;

public partial class MainWindow : Window
{
    public Shell Model {get;}
    readonly LayoutPreferences layout=LayoutPreferences.Load();
    public MainWindow(Business b){InitializeComponent();Model=new Shell(this,b);DataContext=Model;ApplyNavigation();Loaded+=async(_,_)=>await Model.Initialize();}
    internal void CalendarMode(bool show){
        foreach(UIElement child in Workspace.Children){
            if(Grid.GetRow(child)==0)continue;
            child.Visibility=(child==CalendarHost)==show?Visibility.Visible:Visibility.Collapsed;
        }
    }
    internal void ShowStockChart(Database db){
        CalendarHost.Content=StockChart.Build(db,()=>CalendarMode(false));CalendarMode(true);
    }
    internal void LoadCalendar(Database db,DateOnly today){
        if(CalendarHost.Content is not AgendaPanel agenda){agenda=new AgendaPanel(db,today);CalendarHost.Content=agenda;}
        agenda.RefreshMonth();
    }
    internal void ShowDay(DateOnly day,List<DayTask> entries,Func<Task> refresh){
        var panel=new DockPanel();var top=new WrapPanel();DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
        top.Children.Add(RecordView.Label(day.ToString("dd/MM/yyyy")+" · Produção, entregas e vencimentos pendentes",16,true));
        var reload=new Button{Content=Locale.T("Atualizar"),Margin=new Thickness(12,0,0,0)};reload.Click+=async(_,_)=>await refresh();top.Children.Add(reload);
        var t=new DataTable("Agenda do dia");foreach(var key in new[]{"Data","Tipo","Código","Referência","Detalhes","Situação"})t.Columns.Add(key,key=="Data"?typeof(DateTime):typeof(string));
        t.Columns["Data"]!.ExtendedProperties["format"]="dd/MM/yyyy";
        foreach(var item in entries)t.Rows.Add(item.Date.ToDateTime(TimeOnly.MinValue),Locale.T(item.Kind),item.Code,item.Subject,item.Detail,Locale.T(item.State));
        var grid=RecordView.GridFor(t);
        grid.MouseDoubleClick+=(_,e)=>{if(ItemsControl.ContainerFromElement(grid,e.OriginalSource as DependencyObject) is DataGridRow row && row.Item is DataRowView detail)RecordView.Detail(this,detail);};
        if(entries.Count>0)panel.Children.Add(grid);else panel.Children.Add(RecordView.Label("Nenhuma produção, entrega ou conta pendente até esta data."));
        CalendarHost.Content=panel;
    }
    void OpenRow(object sender,MouseButtonEventArgs e){
        if(ItemsControl.ContainerFromElement(Table,e.OriginalSource as DependencyObject) is not DataGridRow row || row.Item is not DataRowView record)return;
        Model.OpenRecord(record);
    }
    async void SortGrid(object sender,DataGridSortingEventArgs e)
    {
        e.Handled=true;
        await Model.SortBy(e.Column.SortMemberPath);
        SortedHeaders(sender,EventArgs.Empty);
    }
    void SortedHeaders(object sender,EventArgs e)
    {
        foreach(var column in ((DataGrid)sender).Columns)
            column.SortDirection=column.SortMemberPath==Model.SortColumn?Model.Direction:null;
    }
    void Column(object sender,DataGridAutoGeneratingColumnEventArgs e)
    {
        RecordView.StyleColumn(e);
        if(layout.Hidden(Model.View).Contains(e.PropertyName))
            e.Column.Visibility=Visibility.Collapsed;
        if(e.Column is DataGridTextColumn c && Model.Rows?.Table?.Columns[e.PropertyName] is DataColumn col)
            c.Binding=new Binding("["+e.PropertyName+"]"){Mode=BindingMode.OneWay,Converter=e.PropertyName is "Situação" or "Estado" or "Operação" or "Tipo" ? (IValueConverter)FindResource("Translation") : null,ConverterCulture=Equals(col.ExtendedProperties["format"],"C2")?Money.Region:Br,StringFormat=col.DataType==typeof(DateTime)?"dd/MM/yyyy":col.ExtendedProperties["format"] as string??(col.DataType==typeof(decimal)?"#,##0.00####":null),TargetNullValue="—"};
    }
}
public sealed class ActionCommand(Func<object?,Task> run):ICommand
{
    bool running;public event EventHandler? CanExecuteChanged;public bool CanExecute(object? p)=>!running;
    public async void Execute(object? p){if(running)return;running=true;CanExecuteChanged?.Invoke(this,EventArgs.Empty);try{await run(p);}catch(Exception ex){App.Log(ex);MessageBox.Show(App.Friendly(ex),"Triticum");}finally{running=false;CanExecuteChanged?.Invoke(this,EventArgs.Empty);}}
}
public sealed class Shell : INotifyPropertyChanged
{
    readonly MainWindow window;readonly Business service;readonly Catalog catalog=Catalog.Load();
    int index,serial;string section="Visão geral",view="Vendas recentes",status="";
    bool initialized;DateOnly today;
    public event PropertyChangedEventHandler? PropertyChanged;
    void Notify([CallerMemberName]string? name=null)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
    bool dark;
    public bool ThemeReady{get;private set;}
    public bool DarkMode{
        get=>dark;
        set{
            if(!ThemeReady || value==dark)return;
            var theme=value?"Escuro":"Claro";
            try{
                var accent=service.Db.Write("Preferências",s=>{
                    s.Run("INSERT INTO preference(key,value) VALUES('theme',$0) ON CONFLICT(key) DO UPDATE SET value=excluded.value",theme);
                    return s.Pref("accent","#641E32");
                });
                dark=value;App.ApplyTheme(theme,accent);
            }catch(Exception ex){Status=App.Friendly(ex);}
            Notify();
        }
    }
    public string Brand{get;private set;}="Triticum";
    public string WindowTitle=>Brand=="Triticum"?"Triticum":"Triticum · "+Brand;
    public string Subtitle=>Brand=="Triticum"?Locale.T("Gestão financeira"):Brand;
    public string TodayLabel=>today.ToDateTime(TimeOnly.MinValue).ToString("D",System.Globalization.CultureInfo.GetCultureInfo(Locale.Code));
    public string Status{get=>status;set{status=Locale.T(value);Notify();}}
    public string Scope{get;private set;}="";
    public string PageLabel=>Locale.T("Página")+" "+(index+1);
    public string EmptyText=>Rows?.Count==0?Locale.T("Nenhum registro para esta consulta.") :"";
    public ListCollectionView Navigation{get;}
    DataRowView? selected;
    public DataRowView? Selected{get=>selected;set{if(selected==value)return;selected=value;Notify();Notify(nameof(RemovalCaption));}}
    bool InactiveSelected=>Selected is {} row && row.Row.Table.TableName==view && row.Row.Table.Columns.Contains("Ativo") && Equals(Convert.ToString(row["Ativo"],Br),"0");
    public ICommand ConsoleCommand{get;}
    public ICommand SettingsCommand{get;}public ICommand RemoveCommand{get;}
    public string? SortColumn{get;private set;}
    public ListSortDirection? Direction{get;private set;}
    public async Task SortBy(string column){
        Direction=SortColumn!=column ? ListSortDirection.Ascending :
            Direction==ListSortDirection.Ascending ? ListSortDirection.Descending : null;
        SortColumn=Direction==null?null:column;index=0;await Refresh();
    }
    public Visibility AuditFilter=>view=="Auditoria"?Visibility.Visible:Visibility.Collapsed;
    public Visibility ProductFilter=>section=="Registros"?Visibility.Collapsed:Visibility.Visible;
    public List<string> AuditOptions{get;private set;}=["Todas"];
    string operation="Todas";
    public string AuditOperation{
        get=>operation;
        set{if(value==null || value==operation)return;operation=value;Notify();index=0;if(initialized && view=="Auditoria")_=Refresh();}
    }
    void ResetView(){
        SortColumn=null;Direction=null;searchText="";operation="Todas";index=0;SelectionChanged();
        Notify(nameof(Search));Notify(nameof(AuditOperation));Notify(nameof(AuditFilter));Notify(nameof(ProductFilter));
    }
    bool includeInactive;
    public bool IncludeInactive{get=>includeInactive;set{if(value==includeInactive)return;includeInactive=value;index=0;SelectionChanged();Notify();if(initialized)_=Refresh();}}
    public Visibility InactiveFilterVisibility=>Business.Removable.TryGetValue(view,out var spec) && spec.Verb=="Inativar"?Visibility.Visible:Visibility.Collapsed;
    public string RemovalCaption=>Business.Removable.TryGetValue(view,out var spec)?(spec.Verb=="Inativar" && InactiveSelected?"Excluir definitivamente":spec.Verb):"Excluir";
    public Visibility RemovalVisibility=>Business.Removable.ContainsKey(view)?Visibility.Visible:Visibility.Collapsed;
    void SelectionChanged(){Selected=null;Notify(nameof(Selected));Notify(nameof(RemovalCaption));Notify(nameof(RemovalVisibility));Notify(nameof(InactiveFilterVisibility));}
    public string[] ViewsList=>catalog.pages[section][0];public string[] Actions=>catalog.pages[section][1];
    public string Section{get=>section;set{if(value==null || value==section)return;section=value;view=ViewsList.FirstOrDefault()??"";window.CalendarMode(section is "Calendário geral" or "Agenda do dia");ResetView();Notify();Notify(nameof(ViewsList));Notify(nameof(Actions));Notify(nameof(View));Notify(nameof(Search));if(initialized)_=Refresh();}}
    public string View{get=>view;set{if(value==null||value==view||!ViewsList.Contains(value))return;view=value;ResetView();Notify();if(initialized)_=Refresh();}}
    public DateTime Start{get;set;}public DateTime End{get;set;}
    string searchText="";
    public string Search{get=>searchText;set{if(value==searchText)return;searchText=value??"";index=0;Notify();if(initialized)_=Refresh();}}
    public List<Pick> Products{get;private set;}=[];public Pick? Product{get;set;}
    public List<KeyValuePair<string,string>> Cards{get;private set;}=[];
    public DataView? Rows{get;private set;}
    public ICommand Action{get;}public ICommand Reload{get;}public ICommand Next{get;}public ICommand Back{get;}
    public Shell(MainWindow owner,Business b){
        window=owner;service=b;ConsoleCommand=new ActionCommand(_=>Console());
        Navigation=new ListCollectionView(catalog.pages.Keys.ToList());
        Navigation.GroupDescriptions.Add(new NavigationGroup());
        SettingsCommand=new ActionCommand(_=>{if(SettingsWindow.Open(window,Operate,service.Db)){var next=new MainWindow(service);Application.Current.MainWindow=next;next.Show();window.Close();}return Task.CompletedTask;});RemoveCommand=new ActionCommand(_=>RemoveSelected());
        Action=new ActionCommand(p=>Operate((string)p!));Reload=new ActionCommand(async _=>{index=0;await Refresh();});
        Next=new ActionCommand(async _=>{if(Rows?.Count==100){index++;await Refresh();}});
        Back=new ActionCommand(async _=>{if(index>0){index--;await Refresh();}});
    }
    public async Task Initialize(){
        today=service.Db.Read(s=>s.Today);Start=new DateTime(today.Year,today.Month,1);End=Start.AddMonths(1).AddDays(-1);Notify(nameof(Start));Notify(nameof(End));Notify(nameof(TodayLabel));initialized=true;await Settings();await Refresh();
    }
    async Task Settings(){
        ThemeReady=false;Notify(nameof(ThemeReady));
        var config=await Task.Run(()=>service.Db.Read(s=>(BusinessName(s),s.Pref("theme","Claro"),s.Pref("accent","#641E32"),Lookups.Get(s,"final"),s.Rows("SELECT DISTINCT action FROM audit ORDER BY action COLLATE PTBR").Select(r=>r.S("action")).Prepend("Todas").ToList())));
        var previous=operation;AuditOptions=config.Item5;Notify(nameof(AuditOptions));
        operation=AuditOptions.Contains(previous)?previous:"Todas";Notify(nameof(AuditOperation));Brand=config.Item1;Notify(nameof(Brand));Notify(nameof(WindowTitle));Notify(nameof(Subtitle));App.ApplyTheme(config.Item2,config.Item3);dark=config.Item2=="Escuro";Notify(nameof(DarkMode));ThemeReady=true;Notify(nameof(ThemeReady));var id=Product?.Id;Products=config.Item4;Products[0]=new(null,Locale.T("Todos"));Notify(nameof(Products));Product=Products.FirstOrDefault(p=>p.Id==id)??Products[0];Notify(nameof(Product));
    }
    public async Task Refresh(){
        int ticket=++serial;
        if(section=="Agenda do dia"){
            var day=await Task.Run(()=>service.Db.Read(s=>(s.Today,DayAgenda.Read(s,s.Today))));
            if(ticket==serial)window.ShowDay(day.Today,day.Item2,Refresh);
            return;
        }
        if(section=="Calendário geral"){window.LoadCalendar(service.Db,service.Db.Read(s=>s.Today));return;}
        var current=view;var home=section=="Visão geral";var a=DateOnly.FromDateTime(Start);var b=DateOnly.FromDateTime(End);var p=Product?.Id;var search=Search;var page=index;var include=IncludeInactive;var sort=SortColumn;var desc=Direction==ListSortDirection.Descending;var op=view=="Auditoria" && operation!="Todas"?operation:null;Status="Consultando…";
        try{var result=await Task.Run(()=>service.Db.Read(s=>(Data:Views.Fetch(s,current,a,b,p,search,page,includeInactive:include,operation:op,sort:sort,descending:desc),Cards:home?Views.Metrics(s,a,b):null)));
            if(ticket!=serial)return;
            Rows=result.Data.DefaultView;
            
            Cards=[];if(result.Cards!=null)foreach(DataRow row in result.Cards.Rows)if(row[0].ToString() is "Receita líquida" or "Margem de contribuição" or "Resultado gerencial" or "Saldo de caixa" or "Entradas de caixa" or "Saídas de caixa" or "Variação de caixa")Cards.Add(new(row[0].ToString()!,Money.Format((decimal)row[1])));
            Scope=current=="Cenários"?"SIMULAÇÃO • Resultados hipotéticos por versão":Views.All.GetValueOrDefault(current)?.Scope??"Apuração no período selecionado";
            Status=Rows.Count+" "+Locale.T("registro(s) nesta página");Notify(nameof(Rows));Notify(nameof(Cards));Notify(nameof(EmptyText));Notify(nameof(Scope));Notify(nameof(PageLabel));
        }catch(Exception ex){if(ticket==serial){Status=App.Friendly(ex);App.Log(ex);}}
    }
    async Task RemoveSelected()
    {
        var row=Selected;
        if(row==null || row.Row.Table.TableName!=view || !Business.Removable.TryGetValue(view,out var spec)){
            Status="Selecione uma linha da consulta.";return;
        }
        var code=Convert.ToInt64(row[spec.Key]);var id=view=="Fichas"?VersionOf(row):code;var label=Convert.ToString(row[spec.Label],Br);
        bool permanent=spec.Verb=="Inativar" && InactiveSelected;
        var effect=permanent?"O cadastro será excluído permanentemente. Se houver operações vinculadas, a exclusão será bloqueada.":spec.Table switch{
            "material" or "party" or "product" or "equipment"=>"O cadastro sairá da lista de ativos. O histórico será preservado. Você poderá reativá-lo no formulário de edição.",
            "purchase"=>"O estorno devolve a entrada de estoque e cancela o título da compra.",
            "sale"=>row["Situação"].ToString()=="Orçamento"?"O orçamento e seus itens serão excluídos.":"A operação cancela o pedido ou devolve integralmente a venda. Recebimentos geram um título de reembolso.",
            "job"=>row["Situação"].ToString()=="Planejada"?"A ordem e seus agendamentos serão excluídos.":"O cancelamento será registrado no histórico.",
            "journal"=>"Será criado um lançamento de estorno com a data de hoje.",
            "reservation"=>"A quantidade reservada voltará ao saldo disponível.",
            "version"=>"A composição e as etapas desta versão também serão excluídas.",
            _=>"A exclusão é definitiva e ficará registrada na auditoria."};
        if(!LocalDialogs.ConfirmItem(window,permanent?"Excluir definitivamente":spec.Verb,$"{PublicCodes.Display(view,spec.Key,code)} · {label}",effect))return;
        var current=view;var token=Guid.NewGuid().ToString();
        var result=await Task.Run(()=>service.Remove(current,id,token,permanent));
        await Settings();await Refresh();Status=result;
    }
    static long VersionOf(DataRowView row)=>((Dictionary<long,long>)row.Row.Table.ExtendedProperties["versions"]!)[Convert.ToInt64(row["Ficha"])];
    public void OpenRecord(DataRowView row){
        if(view=="Fichas"){RecipeBook.Open(window,service.Db,VersionOf(row));_=Refresh();}
        else RecordView.Detail(window,row);
    }
    async Task Console(){
        var dialog=new VillaConsole(window,service.Db,catalog);dialog.ShowDialog();
        if(dialog.Changed){await Settings();await Refresh();}
        if(dialog.Destination=="Configurações"){SettingsCommand.Execute(null);return;}
        if(dialog.Destination is string next){
            if(dialog.SectionRequested){Section=next;return;}
            var page=catalog.pages.FirstOrDefault(p=>p.Value[1].Contains(next));
            if(page.Key!=null)Section=page.Key;
            await Operate(next);
        }
    }
    async Task Operate(string name,Window? parent=null)
    {
        var owner=parent??window;
        if(name=="Abrir ficha"){RecipeBook.Open(owner,service.Db,Selected?.Row.Table.TableName=="Fichas"?VersionOf(Selected):null);await Refresh();return;}
        if(name=="Gráfico de estoque"){window.ShowStockChart(service.Db);return;}
        if(name=="Bloqueio de acesso"){
            var access=new LocalAccess(App.DataDir);
            LocalDialogs.Configure(owner,access);
            Status=access.Enabled?"Bloqueio de acesso ativo.":"Bloqueio de acesso desativado.";return;
        }
        if(name=="Limpar dados de teste"){
            var copy=await Task.Run(()=>new Backups(service.Db).ClearTestData());
            SelectionChanged();Product=null;Search="";index=0;Notify(nameof(Search));
            await Settings();await Refresh();Status="Dados de teste apagados. Backup salvo em "+copy;return;
        }
        if(name=="Desinstalar aplicativo"){Uninstall.Open(owner);return;}
        var backups=new Backups(service.Db);
        if(name=="Gráficos de caixa"){
            var start=DateOnly.FromDateTime(Start);var end=DateOnly.FromDateTime(End);
            var series=await Task.Run(()=>service.Db.Read(s=>CashChart.Read(s,start,end)));
            new CashChart(owner,series,start,end).ShowDialog();return;
        }
        if(name=="Calendário"){PlanningViews.Calendar(window,service.Db,today).ShowDialog();return;}
        if(name=="Gráfico de preços"){var a=DateOnly.FromDateTime(Start);var b=DateOnly.FromDateTime(End);var data=await Task.Run(()=>service.Db.Read(s=>Views.Fetch(s,"Histórico de preços",a,b,limit:0)));PriceChart.Open(window,data).ShowDialog();return;}
        if(name=="Exportar"){
            var picker=new SaveFileDialog{FileName=view,Filter="Pasta de trabalho Excel|*.xlsx|Documento PDF|*.pdf|CSV delimitado|*.csv",AddExtension=true};if(picker.ShowDialog(owner)!=true)return;
            var a=DateOnly.FromDateTime(Start);var b=DateOnly.FromDateTime(End);var v=view;var p=Product?.Id;var query=Search;var include=IncludeInactive;var sort=SortColumn;var desc=Direction==ListSortDirection.Descending;var op=view=="Auditoria" && operation!="Todas"?operation:null;
            Status="Exportando…";await Task.Run(()=>{var result=service.Db.Read(s=>(Views.Fetch(s,v,a,b,p,query,limit:0,includeInactive:include,operation:op,sort:sort,descending:desc),s.Pref("separator",";")[0]));Views.Totalize(result.Item1);Exporter.Save(picker.FileName,result.Item1,$"{a:dd/MM/yyyy} a {b:dd/MM/yyyy} • "+Scope,result.Item2);});
            Status="Exportado em "+picker.FileName;return;
        }
        if(name=="Abrir pasta de backups"){
            Directory.CreateDirectory(backups.Folder);
            var explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
            using var process=Process.Start(new ProcessStartInfo(explorer){UseShellExecute=false,ArgumentList={backups.Folder}});
            return;
        }
        if(name=="Criar backup"){Directory.CreateDirectory(backups.Folder);var picker=new SaveFileDialog{InitialDirectory=backups.Folder,Filter="Backup Triticum|*.ga",FileName="Triticum-"+today.ToString("yyyyMMdd")};if(picker.ShowDialog(owner)==true){await Task.Run(()=>backups.Create(picker.FileName));Status="Backup verificado em "+picker.FileName;}return;}
        if(name=="Restaurar backup"){
            Directory.CreateDirectory(backups.Folder);var picker=new OpenFileDialog{InitialDirectory=backups.Folder,Filter="Backup Triticum|*.ga"};if(picker.ShowDialog(owner)!=true)return;
            var m=await Task.Run(()=>backups.Inspect(picker.FileName));if(MessageBox.Show(owner,$"Backup de {m.Created.LocalDateTime:g}, esquema {m.Schema}.\n{m.Purchases} compras, {m.Orders} pedidos, {m.Batches} lotes.\n\nRestaurar este banco? Uma cópia da situação atual será guardada.",name,MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            await Task.Run(()=>backups.Restore(picker.FileName,m.Sha256));Locale.LoadMoney(service.Db);await Settings();await Refresh();Status="Banco restaurado e verificado.";return;
        }
        if(name=="Manual do usuário"){new ManualWindow(owner).ShowDialog();return;}
        if(name=="Sobre"){BrandWindow.ShowAbout(owner);return;}
        if(name=="Diagnóstico"){var folder=Path.Combine(App.DataDir,"logs");Directory.CreateDirectory(folder);if(MessageBox.Show(owner,$"Triticum Administratio {App.Release} • .NET {Environment.Version}\nEsquema 7 • SQLite local\n{service.Db.PathName}\n\nAbrir a pasta de logs?",name,MessageBoxButton.YesNo)==MessageBoxResult.Yes)Process.Start(new ProcessStartInfo(folder){UseShellExecute=true});return;}
        var form=catalog.forms[name];var fields=form.fields.Concat(form.grids.SelectMany(g=>catalog.tables[g].Split(';'))).Select(Field.Parse).ToArray();
        var options=await Task.Run(()=>service.Db.Read(s=>fields.Where(x=>x.Lookup!=null).Select(x=>x.Lookup!).Distinct().ToDictionary(k=>k,k=>Lookups.Get(s,k))));
        if(fields.Any(f=>f.Name=="Categoria"))options["categories"]=service.Db.Read(s=>EntryFields.Categories(s,name));
        if(name=="Programar etapa")options["stageUnits"]=service.Db.Read(s=>s.Rows("SELECT j.id,t.seq,coalesce((SELECT value FROM preference WHERE key='capacity-unit:'||t.equipment),'') unit FROM job j JOIN stage t ON t.version=j.version WHERE j.status NOT IN ('Concluída','Cancelada')").Select(r=>new Pick(r.I("id"),r.S("seq"),Unit:r.S("unit"))).ToList());
        var initial=name=="Preferências"?service.Db.Read(Pref):null;
        bool read=name is "Escalonar e custear" or "Precificar" or "Comparar fichas" or "Detalhar cenário";
        var e=new Editor(owner,name,form,catalog,options,today,initial,read?"Calcular":"Salvar");
        if(name=="Ficha técnica"){
            e.LoadRecipe=id=>service.Db.Read(s=>Business.RecipeForProduct(s,id));
            e.SavedPick=(key,id)=>service.Db.Read(s=>{
                var sql=key switch{
                    "raw"=>"SELECT name||' ('||unit||')' label,unit FROM material WHERE id=$0",
                    "base"=>"SELECT p.name label,p.unit,p.weight FROM version v JOIN product p ON p.id=v.product WHERE v.id=$0",
                    "stockRecipe"=>"SELECT name||' ('||unit||')' label,unit,weight FROM product WHERE id=$0",
                    "equip"=>"SELECT name label,'' unit FROM equipment WHERE id=$0",
                    _=>throw new InvalidOperationException("Componente indisponível.")};
                var row=s.One(sql,id);return new Pick(id,row.S("label"),Unit:row.S("unit"),GramsPerUnit:row.TryGetValue("weight",out var weight) && weight!=null?row.D("weight"):null);
            });
        }
        e.OpenRecipe=(parent,id)=>RecipeBook.Open(parent,service.Db,id);
        if(name=="Entregar")e.ShowDeliveryStock(service.Db);
        if(name is "Produto" or "Pessoa" or "Cliente" or "Fornecedor" or "Insumo" or "Equipamento")e.LoadEdit=id=>Task.Run(()=>service.Db.Read(s=>Existing(s,name,id)));
        var token=Guid.NewGuid().ToString();string message="";
        e.Submit=async f=>{
            if(name=="Salvar comprovante"){
                var attachment=await Task.Run(()=>service.Db.Read(s=>s.One("SELECT name,content FROM attachment WHERE journal=$0",f.Id("Lançamento"))));
                var picker=new SaveFileDialog{FileName=Path.GetFileName(attachment.S("name"))};if(picker.ShowDialog(e)==true)await File.WriteAllBytesAsync(picker.FileName,(byte[])attachment["content"]!);
                message="Consulta ao comprovante concluída";return;
            }
            if(read){var table=await Task.Run(()=>service.Db.Read(s=>AnalysisTable(s,name,f)));if(name=="Precificar")PriceSheet.Open(e,table);else ShowTable(e,name,table);return;}
            if(f.Ref("Editar") is long editing && f.S("Ativo")=="Não" && name is "Insumo" or "Pessoa" or "Cliente" or "Fornecedor" or "Produto" or "Equipamento"){
                var previous=service.Db.Read(s=>Existing(s,name,editing));
                if(previous.S("Ativo")=="Sim" && !LocalDialogs.ConfirmItem(e,"Inativar",$"{name} #{editing} · {previous.S("Nome")}","O cadastro sairá da lista de ativos. O histórico será preservado."))
                    throw new InvalidOperationException("Inativação cancelada.");
            }
            if(name is "Entregar" or "Cancelar ou devolver" or "Concluir produção" or "Fechar mês" or "Estornar liquidação" or "Estornar lançamento" or "Venda avulsa" or "Movimento de produto" or "Movimento de insumo")
                if(MessageBox.Show(e,Locale.T("Confirmar a operação")+" “"+Locale.T(name)+"”?",Locale.T(name),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)throw new InvalidOperationException("Operação pendente de confirmação.");
            message=await Task.Run(()=>service.Execute(name,f,token));
        };
        bool saved=e.ShowDialog()==true;await Settings();if(saved && !read){await Refresh();Status=message;}
    }
    static string BusinessName(Session s){
        var name=s.Pref("name","Triticum");return name=="Gestão Artesanal"?"Triticum":name;
    }
    static Input Pref(Session s)=>new(){["Nome do negócio"]=BusinessName(s),["Tema"]=s.Pref("theme","Claro"),["Destaque HEX"]=s.Pref("accent","#641E32"),["Fuso horário"]=s.Pref("zone","America/Sao_Paulo"),["Dias de alerta"]=s.Pref("near","7"),["Capacidade do freezer"]=s.Pref("freezer",""),["Intervalo de backup"]=s.Pref("backupDays","7"),["Backups mantidos"]=s.Pref("retention","5"),["Separador CSV"]=s.Pref("separator",";")};
    internal static Input Existing(Session s,string name,long id)
    {
        var (tab,map)=name switch{
            "Insumo"=>("material","Nome:name;Tipo:kind;Unidade:unit;Categoria:category;Local:location;Mínimo:~minimum;Ativo:!active"),
            "Pessoa" or "Cliente" or "Fornecedor"=>("party","Nome:name;Tipo:kind;Contato:contact;Endereço:address;Observações:note;Ativo:!active"),
            "Produto"=>("product","Nome:name;Tipo:kind;Unidade:unit;Categoria:category;Conservação:storage;Critério de validade:validity;Peso líquido (g):%weight;Unidades por embalagem:%pack;Ocupação por unidade:%space;Preço manual:@price;Ativo:!active"),
            _=>("equipment","Ativo:!active;Nome:name;Categoria:category;Modelo:model;Capacidade:%capacity;Tarifa:%tariff;Consumo:%consumption;Origem do consumo:quality;Critério:costUnit;Aquisição:acquired;Valor do ativo:@asset;Residual:@residual;Vida útil (meses):life;Observações:note")};
        var r=s.One($"SELECT * FROM {tab} WHERE id=$0",id);var f=new Input();
        foreach(var field in map.Split(';')){var pair=field.Split(':');var key=pair[1].TrimStart('!','~','@','%');f[pair[0]]=r[key]==null?"":pair[1][0] switch{'!'=>r.I(key)==1?"Sim":"Não",'~'=>Qty(r.I(key)).ToString(Br),'@'=>(r.I(key)/100m).ToString(Br),'%'=>r.D(key).ToString(Br),_=>r.S(key)};}if(name=="Equipamento")f["Unidade de capacidade"]=s.Pref("capacity-unit:"+id,"");return f;
    }
    static DataTable AnalysisTable(Session s,string name,Input f)
    {
        var t=new DataTable(name);t.Columns.Add("Componente ou métrica");t.Columns.Add("Valor");t.Columns.Add("Origem ou unidade");void Add(string n,object? v,string u)=>t.Rows.Add(n,v==null?"Não informado":v is decimal d?d.ToString("#,##0.00####",Br):v.ToString(),Money.Label(u));
        if(name=="Detalhar cenário"){
            var r=s.One("SELECT * FROM scenario WHERE id=$0",f.Id("Cenário"));var res=JsonSerializer.Deserialize<ScenarioResult>(r.S("results"))!;
            Add("SIMULAÇÃO",r.S("name")+" v"+r.I("revision"),r.S("reference"));foreach(var l in res.Mix){Add(l.Produto,l.Unidades,"unidades • mix informado");Add("Contribuição",l.Margem,"R$");Add("Horas ativas",l.Ativas,"h");Add("Lotes",l.Lotes,"fornadas");}
            foreach(var n in res.Consumo)Add(n.Key,n.Value,"consumo projetado");Add("Investimento",res.Investimento,"R$");Add("Capital de giro",res.CapitalDeGiro,"R$");Add("Horas disponíveis",res.HorasDisponíveis,"h");Add("Premissas",r.S("inputs"),"Entradas desta versão");return t;
        }
        var versions=name=="Comparar fichas"?new[]{f.Id("Ficha"),f.Id("Outra ficha")}:new[]{f.Id("Ficha")};
        string firstUnit="";
        for(int i=0;i<versions.Length;i++){
            var v=versions[i];
            var ver=s.One("SELECT v.*,p.name,p.weight,p.unit,(SELECT code FROM recipe_identity WHERE product=v.product) publicCode FROM version v JOIN product p ON p.id=v.product WHERE v.id=$0",v);
            decimal demand=name=="Precificar"?Qty(ver.I("yield")):f.Pos("Demanda");
            decimal unitsPerReference=1m;
            if(i==0)firstUnit=ver.S("unit");
            if(i==1 && RecipeEquivalence.Between(firstUnit,ver.S("unit")) is {} conversion){
                decimal factor=f.Non("Equivalência");
                Add("Equivalência","1 "+conversion.Single+" = "+factor.ToString(Br)+" "+conversion.Measured,"");
                demand=conversion.ConvertDemand(demand,firstUnit,factor);
                unitsPerReference=conversion.ConvertDemand(1m,firstUnit,factor);
            }
            var plan=Business.ScaleRecipe(s,v,demand);var timing=Business.Estimate(s,v,plan.Planned);var rates=s.Rows("SELECT * FROM rate WHERE effective<=$0 ORDER BY effective DESC LIMIT 1",s.Today).FirstOrDefault();
            Add(ver.S("name"),PublicCodes.Format("FT",ver.I("publicCode")),ver.S("unit"));Add("Demanda",plan.Demand,ver.S("unit"));Add("Produção planejada",plan.Planned,ver.S("unit"));Add("Sobra prevista",plan.Planned-plan.Demand,ver.S("unit"));Add("Fornadas",plan.Batches,"capacidade "+Qty(ver.I("capacity")).ToString(Br));
            foreach(var n in plan.Needs){Add(n.Name,n.Quantity,n.Unit+" • "+((n.Cost is decimal costValue?Money.Format(costValue):null)??"Custo não informado")+(n.BakersPercent!=null?" • "+n.BakersPercent.Value.ToString("0.##",Br)+"% de padeiro":""));}
            t.ExtendedProperties["analysisStart"]=t.Rows.Count;
            var overrideEnergy=name=="Precificar"?f.Opt("Energia por fornada"):null;
            var energy=overrideEnergy*plan.Batches??timing.Energy;var total=plan.MaterialsCost+energy;var unit=total/plan.Planned;
            Add("Materiais",plan.MaterialsCost,"R$ • custo médio móvel");Add("Energia estimada",energy,overrideEnergy.HasValue?"R$ • energia por fornada informada":"R$ • consumo e tarifa dos recursos");
            if(!overrideEnergy.HasValue && energy==null){
                if(timing.Details.Any(row=>row.Cost.HasValue))Add("Energia estimada · subtotal",timing.Subtotal,"R$");
                foreach(var item in timing.Details.Where(row=>!row.Cost.HasValue))Add("Energia pendente",null,RecipeBook.EnergyDetail(item));
            }
            Add("Custo variável unitário",unit,"R$/"+ver.S("unit"));
            if(name=="Comparar fichas")Add("Custo na unidade da primeira ficha",unit*unitsPerReference,Money.Symbol+"/"+firstUnit);
            Add("Custo por grama",ver.S("unit")=="g"?unit:ver["weight"]!=null && unit!=null?Ratio(unit.Value,ver.D("weight")):null,"R$/g");
            Add("Horas ativas previstas",timing.KnownTime?timing.Active:null,"h");Add("Trabalho econômico estimado",rates==null || !timing.KnownTime?null:(timing.Active*rates.I("active")+timing.Passive*rates.I("passive"))/100,"R$ • taxas vigentes");
            if(name=="Precificar"){
                var cost=unit+f.Non("Variável por unidade");var deductions=f.Pct("Deduções %");var price=f.Opt("Preço manual");
                var margin=price*(1-deductions/100)-cost;
                var recommended=cost.HasValue?TargetPrice(cost.Value,f.Pct("Margem-alvo %"),deductions):(decimal?)null;
                t.ExtendedProperties["sheet"]=new PriceSheet(ver.S("name"),ver.S("unit"),plan.Planned,cost*plan.Planned,cost,recommended,plan.Needs.ToArray(),energy,timing.KnownTime?timing.Active:null);
                Add("Preço mínimo",cost==null?null:TargetPrice(cost.Value,0,deductions),"custo variável ÷ (1 − deduções)");
                Add("Preço pela margem",cost==null?null:TargetPrice(cost.Value,f.Pct("Margem-alvo %"),deductions),"custo ÷ (1 − margem-alvo − deduções)");
                Add("Preço por markup",cost==null?null:Ratio(cost.Value*(1+f.Non("Markup %")/100),1-deductions/100),"custo × (1 + markup) ÷ (1 − deduções)");
                Add("Margem unitária",margin,"R$/unidade");Add("Margem percentual",margin!=null && price>0?100*margin/price:null,"% sobre preço");Add("Ponto de equilíbrio",margin==null?null:BreakEven(f.Non("Fixo do período"),margin.Value),"unidades inteiras • contribuição positiva");Add("Quantidade para a meta",margin==null?null:BreakEven(f.Non("Fixo do período")+f.Non("Meta de lucro"),margin.Value),"unidades");
            }
        }return t;
    }
    static void ShowTable(Window parent,string title,DataTable t){
        var dialog=RecordView.Dialog(parent,title);var grid=RecordView.GridFor(t);grid.Margin=new Thickness(16);
        dialog.Content=grid;dialog.ShowDialog();
    }
}
