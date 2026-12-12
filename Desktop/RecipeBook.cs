using System.Data;
using System.Windows;
using System.Windows.Controls;
using static Artesanal.Rules;
namespace Artesanal.Desktop;

internal static class RecipeBook
{
    internal static string EnergyDetail(EquipmentEnergy row)=>string.Join(" · ",
        new[]{row.Recipe,row.Stage,row.Equipment,row.Cost.HasValue?"":Locale.T(row.Missing)+" ("+Locale.T("Não informado")+")"}.Where(label=>label!=""));
    public static void Open(Window owner,Database db,long? selected=null){
        var window=RecordView.Dialog(owner,"Fichas e receitas");
        var shell=new DockPanel{Margin=new Thickness(20)};
        var picker=new ComboBox{DisplayMemberPath="Label",SelectedValuePath="Id",Margin=new Thickness(0,0,0,12)};
        System.Windows.Automation.AutomationProperties.SetName(picker,Locale.T("Ficha"));
        DockPanel.SetDock(picker,Dock.Top);shell.Children.Add(picker);
        var heading=RecordView.Label("",22,true);DockPanel.SetDock(heading,Dock.Top);shell.Children.Add(heading);
        var summary=RecordView.Label("");DockPanel.SetDock(summary,Dock.Top);shell.Children.Add(summary);
        var tabs=new TabControl();shell.Children.Add(tabs);
        var sheet=new StackPanel{Margin=new Thickness(12)};
        tabs.Items.Add(new TabItem{Header=Locale.T("Ficha técnica"),Content=new ScrollViewer{Content=sheet,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
        var page=new DockPanel{Margin=new Thickness(12)};
        var save=new Button{Content=Locale.T("Salvar"),Style=(Style)window.FindResource("Primary"),HorizontalAlignment=HorizontalAlignment.Right};
        DockPanel.SetDock(save,Dock.Bottom);page.Children.Add(save);
        var text=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(12)};
        System.Windows.Automation.AutomationProperties.SetName(text,Locale.T("Modo de preparo"));page.Children.Add(text);tabs.Items.Add(new TabItem{Header=Locale.T("Modo de preparo"),Content=page});
        long? current=null;string stored="";bool loading=false;bool historical=false;
        bool Discard()=>!save.IsEnabled||MessageBox.Show(window,Locale.T("Descartar as alterações deste formulário?"),window.Title,MessageBoxButton.YesNo)==MessageBoxResult.Yes;
        void ReloadList(long? id){
            loading=true;
            var options=db.Read(s=>s.Rows($"SELECT v.id,p.name label FROM {Business.CurrentRecipes} v JOIN product p ON p.id=v.product ORDER BY p.name COLLATE PTBR").Select(r=>new Pick(r.I("id"),r.S("label"))).ToList());
            historical=id.HasValue && options.All(o=>o.Id!=id);
            if(historical){
                var name=db.Read(s=>s.One("SELECT p.name FROM version v JOIN product p ON p.id=v.product WHERE v.id=$0",id).S("name"));
                options=[new Pick(id,name)];text.IsReadOnly=true;save.Visibility=Visibility.Collapsed;
            }
            picker.ItemsSource=options;picker.SelectedValue=id??options.FirstOrDefault()?.Id;loading=false;Load();
        }
        void Load(){
            current=picker.SelectedValue as long?;sheet.Children.Clear();save.IsEnabled=false;
            tabs.IsEnabled=current!=null;
            if(current is not long id){heading.Text=Locale.T("Nenhuma ficha cadastrada.");return;}
            var (v,parts,steps,plan,estimate)=db.Read(s=>{
                var version=s.One("SELECT v.*,p.name,p.unit FROM version v JOIN product p ON p.id=v.product WHERE v.id=$0",id);
                var plan=Business.ScaleRecipe(s,id,Qty(version.I("yield")));
                return (version,
                s.Rows("""
                    SELECT coalesce(m.name,bp.name) name,coalesce(m.unit,bp.unit) unit,c.qty,c.grams,c.loss,c.flour,coalesce(c.base,(SELECT id FROM version WHERE product=c.preparedProduct ORDER BY revision DESC LIMIT 1)) base,c.stocked
                    FROM component c LEFT JOIN material m ON m.id=c.material LEFT JOIN version b ON b.id=c.base
                    LEFT JOIN product bp ON bp.id=coalesce(c.preparedProduct,b.product) WHERE c.version=$0 ORDER BY c.id
                    """,id),
                s.Rows("SELECT t.*,e.name resource FROM stage t LEFT JOIN equipment e ON e.id=t.equipment WHERE t.version=$0 ORDER BY t.seq",id),plan,Business.Estimate(s,id,plan.Planned));});
            heading.Text=v.S("name");summary.Text=$"{Locale.T("Rendimento")} {Qty(v.I("yield")):0.######} {v.S("unit")}   ·   {Locale.T("Capacidade da fornada")} {Qty(v.I("capacity")):0.######} {v.S("unit")}";
            summary.Text+="   ·   "+Locale.T("Materiais")+" "+(plan.MaterialsCost.HasValue?Money.Format(plan.MaterialsCost.Value):"—");
            summary.Text+="   ·   "+Locale.T("Energia estimada")+" "+(estimate.Energy is decimal energy?Money.Format(energy):Locale.T("Não informado"));
            var table=new DataTable();table.Columns.Add("Componente");table.Columns.Add("Quantidade",typeof(decimal));table.Columns.Add("Unidade");table.Columns.Add("Tipo");table.Columns.Add("Perda %",typeof(decimal));table.Columns.Add("Farinha");
            foreach(var part in parts)table.Rows.Add(part.S("name"),part["grams"]==null?Qty(part.I("qty")):part.D("grams"),part["grams"]==null?part.S("unit"):"g",Locale.T(part.I("stocked")==1?"Intermediário do estoque":part.N("base")!=null?"Base":"Insumo"),part.D("loss"),part.I("flour")==1?Locale.T("Sim"):"—");
            sheet.Children.Add(RecordView.Label(Locale.T("Composição"),17,true));sheet.Children.Add(RecordView.GridFor(table));
            foreach(var part in parts.Where(p=>p.N("base")!=null).DistinctBy(p=>p.I("base"))){
                var link=new Button{Content=Locale.T("Abrir ficha")+" · "+part.S("name"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,5,0,0)};
                link.Click+=(_,_)=>Open(window,db,part.I("base"));sheet.Children.Add(link);
            }
            if(v.S("gross")!="")sheet.Children.Add(RecordView.Label(Locale.T("Massa bruta (g)")+" · "+v.S("gross")));
            if(steps.Count>0)sheet.Children.Add(RecordView.Label(Locale.T("Etapas"),17,true));
            foreach(var step in steps){
                sheet.Children.Add(RecordView.Label(step.I("seq")+". "+step.S("name"),15,true));
                var details=new[]{step.I("active")+" min "+Locale.T("Ativo"),step.I("passive")+" min "+Locale.T("Passivo"),step.S("resource"),step.S("temp")==""?"":step.S("temp")+" °C",step.S("predecessor")==""?"":Locale.T("Depende da etapa")+" "+step.S("predecessor"),step.S("note")};
                sheet.Children.Add(RecordView.Label(string.Join(" · ",details.Where(x=>x!=""))));
            }
            if(estimate.Details.Count>0){
                sheet.Children.Add(RecordView.Label(Locale.T("Energia estimada"),17,true));
                foreach(var item in estimate.Details)sheet.Children.Add(RecordView.Label(EnergyDetail(item)+(item.Cost is decimal value?" · "+Money.Format(value):"")));
                if(estimate.Energy==null && estimate.Details.Any(row=>row.Cost.HasValue))
                    sheet.Children.Add(RecordView.Label(Locale.T("Subtotal")+" · "+Money.Format(estimate.Subtotal)));
            }
            if(v.S("note")!=""){sheet.Children.Add(RecordView.Label(Locale.T("Observações"),15,true));sheet.Children.Add(RecordView.Label(v.S("note")));}
            stored=v.S("preparation");text.Text=stored;save.IsEnabled=false;
        }
        picker.SelectionChanged+=(_,_)=>{if(loading)return;if(!Discard()){loading=true;picker.SelectedValue=current;loading=false;return;}Load();};
        text.TextChanged+=(_,_)=>save.IsEnabled=!historical && current.HasValue && text.Text!=stored;
        save.Click+=(_,_)=>{if(current is long id){try{var next=Business.SavePreparation(db,id,text.Text);ReloadList(next);}catch(Exception ex){MessageBox.Show(window,App.Friendly(ex),window.Title);}}};
        window.Closing+=(_,e)=>{if(!Discard())e.Cancel=true;};
        window.Content=shell;ReloadList(selected);window.ShowDialog();
    }
}
