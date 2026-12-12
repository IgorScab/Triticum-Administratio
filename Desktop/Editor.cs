using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace Artesanal.Desktop;

public sealed record Field(string Name,string? Lookup,string[] Choices,bool Date,bool DefaultDate,bool Required)
{
    public static Field Parse(string encoded){
        bool required=encoded.EndsWith('!');var x=encoded.TrimEnd('!');var eq=x.IndexOf('=');var at=x.IndexOf('@');
        if(eq>=0)return new(x[..eq],null,x[(eq+1)..].Split('/').Select(v=>v=="SEMICOLON"?";":v).ToArray(),false,false,true);
        if(at>=0)return new(x[..at],x[(at+1)..],[],false,false,required);
        bool date=x.EndsWith('#')||x.EndsWith('?');return new(x.TrimEnd('#','?'),null,[],date,x.EndsWith('#'),required||x.EndsWith('#'));
    }
}
public sealed class Editor : Window
{
    readonly Dictionary<string,(Field Field,Control Control)> controls=new();
    readonly Dictionary<string,List<Input>> lines=new();
    readonly StackPanel body=new(){Margin=new Thickness(20,12,20,10)};
    readonly TextBlock error=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12,5,12,5)};
    readonly Button save=new(){IsDefault=true};
    readonly Catalog catalog;readonly Dictionary<string,List<Pick>> options;readonly DateOnly today;
    readonly Dictionary<string,TextBlock> labels=new();
    readonly string formTitle;
    ComboBox? portionUnit;
    TextBlock? portionHint;
    decimal? portionWeight;
    bool settingPortion;
    (string Unit,string Original,string Converted)? lastPortionSwitch;
    bool dirty,ready,accepted,busy;
    public Input? Value {get;private set;}
    public Func<Input,Task>? Submit {get;set;}
    readonly Dictionary<string,Action<List<Input>>> replaceLines=new();
    public Func<string,long,Pick>? SavedPick {get;set;}
    public Func<long,Input>? LoadRecipe {get;set;}
    public Action<Window,long>? OpenRecipe {get;set;}
    public Func<long,Task<Input>>? LoadEdit {get;set;}
    public Editor(Window owner,string title,Form form,Catalog c,Dictionary<string,List<Pick>> opts,DateOnly date,Input? initial=null,string button="Salvar")
    {
        formTitle=title;Owner=owner;Title=Locale.T(title);catalog=c;options=opts;today=date;WindowStartupLocation=WindowStartupLocation.CenterOwner;Language=System.Windows.Markup.XmlLanguage.GetLanguage("pt-BR");
        Width=Math.Min(730,SystemParameters.WorkArea.Width-36);Height=Math.Min(680,SystemParameters.WorkArea.Height-44);MinHeight=320;MinWidth=400;
        var dock=new DockPanel();Content=dock;var foot=new StackPanel();DockPanel.SetDock(foot,Dock.Bottom);dock.Children.Add(foot);foot.Children.Add(error);
        var actions=new WrapPanel{Margin=new Thickness(14,0,14,10),HorizontalAlignment=HorizontalAlignment.Right};foot.Children.Add(actions);
        var cancel=new Button{Content=Locale.T("Cancelar"),IsCancel=false};cancel.Click+=(_,_)=>Close();actions.Children.Add(cancel);
        save.Content=Locale.T(button);save.Style=(Style)FindResource("Primary");save.Click+=async(_,_)=>await Accept();actions.Children.Add(save);
        var scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};dock.Children.Add(scroll);
        body.Children.Add(new TextBlock{Text=Locale.T(title),FontSize=23,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,7)});
        if(form.note!="")body.Children.Add(new TextBlock{Text=Locale.T(form.note),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        var grid=new Grid();grid.ColumnDefinitions.Add(new());grid.ColumnDefinitions.Add(new());body.Children.Add(grid);
        for(int i=0;i<form.fields.Length;i++){
            var f=Field.Parse(form.fields[i]);var panel=new StackPanel{Margin=new Thickness(0,2,12,8)};if(i%2==0)grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
            Grid.SetColumn(panel,i%2);Grid.SetRow(panel,i/2);grid.Children.Add(panel);
            var label=new TextBlock{Text=EntryFields.Caption(f.Name)+(f.Required?" *":""),FontSize=12,Margin=new Thickness(0,0,0,3)};
            labels[f.Name]=label;panel.Children.Add(label);
            Control control;
            if(f.Lookup!=null||f.Choices.Length>0){
                var combo=new ComboBox{IsTextSearchEnabled=true,MaxDropDownHeight=290};control=combo;
                if(f.Lookup!=null){combo.ItemsSource=options[f.Lookup];combo.DisplayMemberPath="Label";combo.SelectedValuePath="Id";}else{combo.ItemsSource=f.Choices;combo.ItemTemplate=(DataTemplate)FindResource("TranslatedItem");}
                combo.SelectedIndex=0;combo.SelectionChanged+=async(_,_)=>{
                    Changed();if(ready){if(title=="Composição" && f.Lookup!=null)ConfigurePortion(null);if(title=="Comparar fichas" && f.Name is "Ficha" or "Outra ficha")((TextBox)controls["Equivalência"].Control).Clear();UpdateUnits();}
                    if(ready && title=="Ficha técnica" && f.Name=="Produto ou base" && LoadRecipe!=null){
                        var data=LoadRecipe(combo.SelectedValue as long? ?? 0);Populate(data);
                        foreach(var (key,reset) in replaceLines)reset(data.Lines(key));
                    }
                    if(ready && title=="Itens" && f.Name=="Produto" && controls["Preço unitário"].Control is TextBox price)
                        price.Text=(combo.SelectedItem as Pick)?.UnitPrice?.ToString("F2",Money.Region)??"";
                    if(ready && title=="Liquidar conta" && f.Name=="Título" && controls["Valor"].Control is TextBox amount)
                        amount.Text=(combo.SelectedItem as Pick)?.Balance?.ToString("F2",Money.Region)??"";
                    if(ready && f.Name=="Editar" && combo.SelectedValue is long id && LoadEdit!=null){
                        try{var input=await LoadEdit(id);if(Equals(combo.SelectedValue,id))Populate(input);}catch(Exception ex){error.Text=App.Friendly(ex);}
                    }
                };
            }else if(f.Name is "Meio" or "Conta" or "Categoria" || title=="Transferência" && f.Name is "Origem" or "Destino"){
                string[] suggestions=f.Name=="Categoria"?options["categories"].Select(p=>p.Label).ToArray():f.Name=="Meio"
                    ? ["PIX","Dinheiro","Cartão de débito","Cartão de crédito","Transferência bancária","Boleto","Cheque"]
                    : ["Caixa","Banco","Carteira digital"];
                var choice=new ComboBox{IsEditable=true,IsTextSearchEnabled=false,ItemsSource=f.Name=="Categoria"?options["categories"].Select(p=>p.Id.HasValue?Locale.T(p.Label):p.Label).ToArray():suggestions.Select(Locale.T).ToArray(),Tag=suggestions,ToolTip=Locale.T("Escolha uma opção ou digite outro valor.")};
                choice.AddHandler(TextBoxBase.TextChangedEvent,new TextChangedEventHandler((_,_)=>Changed()));
                control=choice;
            }else if(f.Date){var picker=new DatePicker{SelectedDate=f.DefaultDate?today.ToDateTime(TimeOnly.MinValue):null};picker.SelectedDateChanged+=(_,_)=>Changed();control=picker;}
            else{var box=new TextBox();if(f.Name=="Modo de preparo"){Grid.SetColumn(panel,0);Grid.SetColumnSpan(panel,2);if(i%2==1){grid.RowDefinitions.Add(new(){Height=GridLength.Auto});Grid.SetRow(panel,i/2+1);}box.AcceptsReturn=true;box.MinHeight=100;box.TextWrapping=TextWrapping.Wrap;box.VerticalContentAlignment=VerticalAlignment.Top;box.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;}box.TextChanged+=(_,_)=>{Changed();if(ready && f.Name=="Número da etapa")UpdateUnits();};control=box;}
            AutomationProperties.SetName(control,Locale.T(f.Name));controls[f.Name]=(f,control);
            if(title=="Composição" && f.Name=="Quantidade"){
                var row=new DockPanel();panel.Children.Add(row);
                portionUnit=new ComboBox{Width=68,Margin=new Thickness(6,0,0,0),Visibility=Visibility.Collapsed,ItemsSource=new[]{"g","un"}};
                AutomationProperties.SetName(portionUnit,Locale.T("Unidade"));
                DockPanel.SetDock(portionUnit,Dock.Right);row.Children.Add(portionUnit);row.Children.Add(control);
                portionHint=new TextBlock{FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)};
                portionHint.SetResourceReference(TextBlock.ForegroundProperty,"Muted");panel.Children.Add(portionHint);
                portionUnit.SelectionChanged+=(_,args)=>{
                    if(settingPortion || portionWeight is not decimal weight)return;
                    var box=(TextBox)control;
                    if(!string.IsNullOrWhiteSpace(box.Text)){
                        try{
                            decimal amount=new Input{["Quantidade"]=box.Text}.Pos("Quantidade");
                            string target=(string)portionUnit.SelectedItem;
                            string original=box.Text;
                            if(lastPortionSwitch is {} prior && prior.Unit==target && prior.Converted==original)
                                box.Text=prior.Original;
                            else{
                                decimal next=target=="g"?amount*weight:decimal.Round(amount/weight,6,MidpointRounding.AwayFromZero);
                                Rules.Require(next>0,"A quantidade é pequena demais para expressar em unidades.");
                                box.Text=next.ToString("0.############################",Rules.Br);
                            }
                            lastPortionSwitch=((string)args.RemovedItems[0]!,original,box.Text);
                        }catch(Exception ex){
                            settingPortion=true;portionUnit.SelectedItem=args.RemovedItems[0];settingPortion=false;error.Text=App.Friendly(ex);return;
                        }
                    }
                    Changed();UpdateUnits();
                };
            }else if(EntryFields.Monetary(f.Name) && control is TextBox money){
                var wrap=new Grid();panel.Children.Add(wrap);wrap.Children.Add(money);
                var symbol=new TextBlock{Text=Money.Symbol,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(7,0,0,0),IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Left};
                symbol.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
                symbol.Measure(new Size(double.PositiveInfinity,32));money.Padding=new Thickness(symbol.DesiredSize.Width+8,3,5,3);wrap.Children.Add(symbol);
            }else panel.Children.Add(control);
            if(f.Lookup is "stockRecipe" or "base" && control is ComboBox recipes){var open=new Button{Content=Locale.T("Abrir ficha"),HorizontalAlignment=HorizontalAlignment.Left,IsEnabled=false};long? RecipeId()=>recipes.SelectedItem is Pick pick?(f.Lookup=="stockRecipe"?pick.RecipeId:pick.Id):null;recipes.SelectionChanged+=(_,_)=>open.IsEnabled=RecipeId().HasValue;open.Click+=(_,_)=>{if(RecipeId() is long id)OpenRecipe?.Invoke(this,id);};panel.Children.Add(open);}
            if(title=="Equipamento" && f.Name=="Capacidade")panel.Children.Add(new TextBlock{Text=Locale.T("Carga máxima simultânea, por exemplo 4 bandejas no forno ou 5 L na cuba."),TextWrapping=TextWrapping.Wrap,FontSize=11,Margin=new Thickness(0,3,0,0)});
            if(title=="Ordem de produção" && f.Name=="Demanda")panel.Children.Add(new TextBlock{Text=Locale.T("Informe quanto deseja produzir do produto da ficha."),TextWrapping=TextWrapping.Wrap,FontSize=11});
            if(title=="Mix" && f.Name=="Volume")panel.Children.Add(new TextBlock{Text=Locale.T("Use a unidade da ficha. Para um produto hipotético, conte unidades de venda."),TextWrapping=TextWrapping.Wrap,FontSize=11});
            if(f.Name=="Comprovante" && control is TextBox filePath){
                var pick=new Button{Content=Locale.T("Escolher arquivo…")};pick.Click+=(_,_)=>{var dlg=new Microsoft.Win32.OpenFileDialog();if(dlg.ShowDialog(this)==true)filePath.Text=dlg.FileName;};panel.Children.Add(pick);
            }
        }
        foreach(var gridName in form.grids)AddLines(gridName,initial?.Lines(gridName)??[]);
        if(title=="Preferências"){
            var preview=new Button{Content=Locale.T("Pré-visualizar cor e tema")};preview.Click+=(_,_)=>{try{var f=Read();App.ApplyTheme(f.Text("Tema"),f.Text("Destaque HEX"));}catch(Exception ex){error.Text=App.Friendly(ex);}};body.Children.Add(preview);
            var reset=new Button{Content=Locale.T("Restaurar tema padrão")};reset.Click+=(_,_)=>Populate(new Input{["Tema"]="Claro",["Destaque HEX"]="#641E32"});body.Children.Add(reset);
        }
        if(initial!=null)Populate(initial);
        ConfigurePortion(initial);ready=true;UpdateUnits();
        Closing+=(_,e)=>{if(busy){e.Cancel=true;return;}if(!accepted && dirty && MessageBox.Show(this,Locale.T("Descartar as alterações deste formulário?"),Title,MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)e.Cancel=true;};
        PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape && !busy)Close();};
    }
    void ConfigurePortion(Input? existing)
    {
        if(portionUnit==null || portionHint==null)return;
        var selected=controls.Values.Where(e=>e.Field.Lookup!=null)
            .Select(e=>(e.Control as ComboBox)?.SelectedItem as Pick).Where(p=>p?.Id!=null).ToArray();
        var product=selected.Length==1?selected[0]:null;
        lastPortionSwitch=null;
        bool preparation=controls.Where(e=>e.Key is "Base" or "Preparação intermediária")
            .Any(e=>((ComboBox)e.Value.Control).SelectedValue is long);
        portionWeight=product?.Unit=="un"?existing?.Opt("Gramas por unidade")??product.GramsPerUnit:null;
        bool available=portionWeight>0;
        settingPortion=true;
        portionUnit.Visibility=available?Visibility.Visible:Visibility.Collapsed;
        portionUnit.SelectedItem=available && (existing==null || existing.Opt("Gramas por unidade")!=null)?"g":"un";
        portionHint.Text=available?$"1 un = {portionWeight!.Value.ToString("0.############################",Rules.Br)} g":
            product?.Unit=="un" && preparation?Locale.T("Para usar gramas, informe o peso líquido no cadastro do produto."):"";
        portionHint.Visibility=portionHint.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        settingPortion=false;
    }
    void UpdateUnits()
    {
        string Selected(string key)=>controls.TryGetValue(key,out var entry) && entry.Control is ComboBox combo
            ? combo.SelectedItem is Pick pick?pick.Unit:combo.SelectedItem as string??"":"";
        foreach(var (field,label) in labels){
            string unit=field switch{
                "Demanda" or "Volume" or "Capacidade por lote"=>Selected("Ficha"),
                "Rendimento" or "Capacidade da fornada"=>Selected("Produto ou base"),
                "Rendimento real"=>Selected("Ordem"),
                "Quantidade" when formTitle=="Composição"=>portionWeight>0 && portionUnit?.SelectedItem is string measured?measured:Selected("Insumo")+Selected("Base")+Selected("Preparação intermediária"),
                "Quantidade" when formTitle=="Itens"=>Selected("Produto"),
                "Quantidade" when formTitle=="Reservar"=>Selected("Item do pedido"),
                "Quantidade" when formTitle=="Movimento de produto"=>Selected("Lote acabado"),
                "Quantidade" when formTitle=="Movimento de insumo"=>Selected("Lote de insumo"),
                "Quantidade" when formTitle=="Consumo real"=>Selected("Insumo"),
                "Mínimo"=>Selected("Unidade"),"Conteúdo por embalagem"=>Selected("Unidade do conteúdo"),
                "Capacidade"=>Selected("Unidade de capacidade"),"Tarifa"=>Money.Symbol+"/kWh",
                "Consumo"=>Selected("Critério")=="Por lote"?"kWh/"+Locale.T("Lote"):"kWh/h",
                "Energia por fornada" or "Energia por lote"=>Money.Symbol+"/"+Locale.T("Lote"),
                "Hora ativa" or "Hora passiva"=>Money.Symbol+"/h",
                "Carga do recurso" when controls["Ordem"].Control is ComboBox job && job.SelectedItem is Pick order && controls["Número da etapa"].Control is TextBox stage
                    =>options["stageUnits"].FirstOrDefault(p=>p.Id==order.Id && p.Label==stage.Text.Trim())?.Unit??"",
                _=>""};
            if(unit=="" && formTitle=="Mix" && field is "Volume" or "Capacidade por lote")unit="un";
            string caption=EntryFields.Caption(field)+(unit.Length>0?" ("+Locale.T(unit)+")":"");
            label.Text=caption+(controls[field].Field.Required?" *":"");
            if(field=="Equivalência"){
                string first=Selected("Ficha"),second=Selected("Outra ficha");
                var relation=RecipeEquivalence.Between(first,second);
                SetFieldVisible(field,first!="" && second!="" && relation!=null);
                if(relation!=null)label.Text=Locale.T("Equivalência")+" · 1 "+Locale.T(relation.Single)+" = ? "+Locale.T(relation.Measured)+" *";
            }
            if(field=="Demanda" && unit=="")label.Text+=" · "+Locale.T("Selecione a ficha");
        }
    }
    void SetFieldVisible(string key,bool visible) =>
        ((FrameworkElement)labels[key].Parent).Visibility=visible?Visibility.Visible:Visibility.Collapsed;

    public void ShowDeliveryStock(Database db)
    {
        var order=(ComboBox)controls["Pedido"].Control;
        var date=(DatePicker)controls["Data"].Control;
        var summary=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)};
        body.Children.Add(summary);
        var customer=(TextBox)controls["Vencimento do cliente"].Control;
        customer.IsReadOnly=true;
        var charges=(DatePicker)controls["Vencimento dos encargos"].Control;
        SetFieldVisible("Vencimento dos encargos",false);
        long? previous=null;DateTime? previousDefault=null;
        int serial=0;
        async Task Update(){
            var ticket=++serial;
            bool changed=!Equals(previous,order.SelectedValue);
            previous=order.SelectedValue as long?;
            if(changed)charges.SelectedDate=null;
            customer.Clear();SetFieldVisible("Vencimento dos encargos",false);summary.Text="";save.IsEnabled=false;
            if(order.SelectedValue is not long id || date.SelectedDate is not DateTime selected)return;
            try{
                var (terms,stock)=await Task.Run(()=>db.Read(s=>(Business.DeliveryTerms(s,id),Business.DeliveryStock(s,id,DateOnly.FromDateTime(selected)))));
                if(ticket!=serial)return;
                customer.Text=DateOnly.TryParseExact(terms.CustomerDue,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var due)?due.ToString("d",CultureInfo.GetCultureInfo(Locale.Code)):Locale.T("Não informado");
                SetFieldVisible("Vencimento dos encargos",terms.Charges>0);
                if(terms.Charges>0){
                    if(charges.SelectedDate==null || charges.SelectedDate==previousDefault)charges.SelectedDate=selected;
                    previousDefault=selected;
                    labels["Vencimento dos encargos"].Text=Locale.T("Vencimento dos encargos")+" · "+Money.Format(terms.Charges/100m);
                }
                summary.Text=stock;save.IsEnabled=true;
            }catch(Exception ex){if(ticket==serial)summary.Text=App.Friendly(ex);}
        }
        order.SelectionChanged+=async (_,_)=>await Update();date.SelectedDateChanged+=async (_,_)=>await Update();_=Update();
    }
    void Changed(){if(!ready)return;dirty=true;if(!Title.EndsWith(" *"))Title+=" *";error.Text="";}
    void Populate(Input data)
    {
        foreach(var (name,v) in data){if(!controls.TryGetValue(name,out var field))continue;
            switch(field.Control){case TextBox t:t.Text=EntryFields.Monetary(name) && decimal.TryParse(v,NumberStyles.Number,Rules.Br,out var amount)?amount.ToString("0.00####",Money.Region):v;break;case ComboBox c when c.IsEditable:
                    int selected=c.Tag is string[] raw?Array.IndexOf(raw,v):-1;
                    if(selected>=0)c.SelectedIndex=selected;else c.Text=v;
                    break;case ComboBox c when field.Field.Lookup!=null:c.SelectedValue=long.TryParse(v,out var id)?id:null;break;case ComboBox c:c.SelectedItem=v;break;case DatePicker d:d.SelectedDate=DateTime.TryParse(v,out var date)?date:null;break;}
        }
    }
    void AddLines(string name,List<Input> initial)
    {
        var fields=catalog.tables[name].Split(';');var entries=lines[name]=new List<Input>(initial);
        var panel=new StackPanel{Margin=new Thickness(0,8,0,8)};body.Children.Add(panel);var bar=new DockPanel();panel.Children.Add(bar);
        bar.Children.Add(new TextBlock{Text=Locale.T(name),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,12,0)});
        var buttons=new WrapPanel();bar.Children.Add(buttons);var list=new ListBox{MinHeight=40,MaxHeight=120};panel.Children.Add(list);
        string DisplayValue(Input row,Field field){
            if(name=="Composição" && field.Name=="Quantidade"){
                if(row.Opt("Gramas por unidade")!=null)return row.S(field.Name)+" g";
                var source=fields.Select(Field.Parse).FirstOrDefault(f=>f.Lookup!=null && row.Ref(f.Name)!=null);
                if(source?.Lookup is string key && row.Ref(source.Name) is long id){
                    var pick=options[key].FirstOrDefault(o=>o.Id==id)??SavedPick?.Invoke(key,id);
                    return (row.S(field.Name)+" "+pick?.Unit).TrimEnd();
                }
            }
            return field.Choices.Length>0?Locale.T(row.S(field.Name)):row.S(field.Name);
        }
        void Refresh(){list.ItemsSource=null;list.ItemsSource=entries.Select(x=>string.Join("   ·   ",fields.Select(Field.Parse).Where(f=>x.S(f.Name)!="").Select(f=>f.Lookup==null?Locale.T(f.Name)+" "+DisplayValue(x,f):options[f.Lookup].FirstOrDefault(o=>o.Id?.ToString()==x.S(f.Name))?.Label??(x.Ref(f.Name) is long id?SavedPick?.Invoke(f.Lookup,id)?.Label:null)??x.S(f.Name)))).ToList();}
        replaceLines[name]=rows=>{entries.Clear();entries.AddRange(rows);Refresh();};
        void Edit(bool add){
            int index=list.SelectedIndex;if(!add && index<0)return;
            var choices=new Dictionary<string,List<Pick>>(options);
            if(!add && SavedPick!=null){
                foreach(var field in fields.Select(Field.Parse)){
                    if(field.Lookup is not string key || entries[index].Ref(field.Name) is not long id || choices[key].Any(p=>p.Id==id))continue;
                    var saved=SavedPick(key,id);
                    choices[key]=[..choices[key].Where(o=>o.Label!=saved.Label),saved];
                }
            }
            var e=new Editor(this,name,new Form(fields,"",[]),catalog,choices,today,add?null:entries[index],"Aplicar"){OpenRecipe=OpenRecipe};
            if(e.ShowDialog()==true){if(add)entries.Add(e.Value!);else entries[index]=e.Value!;Changed();Refresh();}
        }
        foreach(var caption in new[]{"Adicionar","Editar linha","Remover"}){var b=new Button{Content=Locale.T(caption)};AutomationProperties.SetName(b,Locale.T(caption)+" • "+Locale.T(name));b.Click+=(_,_)=>{if(caption=="Remover"){if(list.SelectedIndex>=0){entries.RemoveAt(list.SelectedIndex);Refresh();Changed();}}else Edit(caption=="Adicionar");};buttons.Children.Add(b);}
        list.MouseDoubleClick+=(_,_)=>Edit(false);Refresh();
    }
    Input Read()
    {
        var result=new Input();foreach(var (name,(f,c)) in controls){
            string value=c switch{TextBox t=>t.Text.Trim(),ComboBox b when b.IsEditable=>b.SelectedItem is string selected && b.Text==selected && b.Tag is string[] defaults?defaults[b.SelectedIndex]:b.Text.Trim(),ComboBox b when f.Lookup!=null=>(b.SelectedItem as Pick)?.Id?.ToString()??"",ComboBox b=>b.SelectedItem?.ToString()??"",DatePicker d=>d.SelectedDate?.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)??"",_=>""};
            if(EntryFields.Monetary(name) && value!=""){
                if(!Money.TryParse(value,out var amount))
                    throw new InvalidOperationException(Locale.T("Formato inválido.")+" "+EntryFields.Caption(name)+" · "+(12.5m).ToString("F2",Money.Region));
                value=amount.ToString(Rules.Br);
            }
            if(f.Required && value==""){c.Focus();throw new InvalidOperationException(Locale.T("Preencha")+" "+Locale.T(name)+".");}result[name]=value;
        }
        if(portionWeight is >0 && portionUnit?.SelectedItem as string=="g")
            result["Gramas por unidade"]=portionWeight.Value.ToString(Rules.Br);
        foreach(var (key,val) in lines)result.Tables[key]=val;return result;
    }
    async Task Accept()
    {
        if(busy)return;try{var data=Read();busy=true;save.IsEnabled=false;error.Text=Locale.T("Processando…");
            if(Submit!=null)await Submit(data);Value=data;accepted=true;busy=false;DialogResult=true;
        }catch(Exception ex){error.Text=App.Friendly(ex);App.Log(ex);}finally{busy=false;save.IsEnabled=true;}
    }
}
