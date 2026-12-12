using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Xml.Linq;

namespace Artesanal.Desktop;

internal sealed class ManualWindow : Window
{
    sealed record Topic(string Title,List<XElement> Content)
    {
        public override string ToString()=>Title;
        public bool Matches(string term)=>new[]{Title}.Concat(Content.Select(e=>e.Value)).Any(t=>
            Rules.Br.CompareInfo.IndexOf(t,term,CompareOptions.IgnoreNonSpace|CompareOptions.IgnoreCase)>=0);
    }
    public ManualWindow(Window owner)
    {
        Title=Locale.T("Manual do usuário");Owner=owner;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Width=Math.Min(900,SystemParameters.WorkArea.Width-32);Height=Math.Min(630,SystemParameters.WorkArea.Height-32);
        MinWidth=540;MinHeight=350;
        using var resource=typeof(App).Assembly.GetManifestResourceStream("Triticum.Manual.html")!;
        using var reader=new StreamReader(resource);
        var html=reader.ReadToEnd();var start=html.IndexOf("<main>",StringComparison.Ordinal);
        var end=html.IndexOf("</main>",start,StringComparison.Ordinal);
        var document=XElement.Parse(html[start..(end+7)]);
        var topics=document.Descendants("h2").Select(h=>new Topic(h.Value,h.ElementsAfterSelf().TakeWhile(b=>b.Name!="h2").ToList())).ToList();
        if(Locale.Code!="pt-BR"){
            var forms=Catalog.Load().forms;
            var groups=new (string Topic,string[] Forms)[]{
                ("Clientes e fornecedores",["Cliente","Fornecedor"]),("Produtos",["Produto"]),("Fichas e receitas",["Ficha técnica","Escalonar e custear"]),
                ("Insumos",["Compra"]),("Produção",["Programar etapa","Concluir produção"]),("Encomendas",["Pedido","Situação do pedido","Entregar","Venda avulsa"]),
                ("Financeiro",["Liquidar conta","Renomear conta a pagar","Estornar lançamento"]),("Simulações",["Cenário"]),("Configurações",["Preferências","Taxas horárias","Disponibilidade"])};
            topics=groups.Select(g=>new Topic(Locale.T(g.Topic),g.Forms.Select(key=>new XElement("p",new XElement("strong",Locale.T(key)+". "),Locale.T(forms[key].note))).ToList()))
                .Concat(topics.Select(t=>new Topic(t.Title+" (PT-BR)",t.Content))).ToList();
        }
        var root=new DockPanel{Margin=new Thickness(20)};Content=root;
        var search=new TextBox{Margin=new Thickness(0,4,0,14)};
        AutomationProperties.SetName(search,Locale.T("Pesquisar no manual"));
        var label=new Label{Content=Locale.T("Pesquisar no manual"),Target=search};
        DockPanel.SetDock(label,Dock.Top);root.Children.Add(label);DockPanel.SetDock(search,Dock.Top);root.Children.Add(search);
        var list=new ListBox{Width=228,Margin=new Thickness(0,0,14,0)};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        list.ItemTemplate=new DataTemplate{VisualTree=new FrameworkElementFactory(typeof(TextBlock))};
        list.ItemTemplate.VisualTree.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Title"));
        list.ItemTemplate.VisualTree.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
        AutomationProperties.SetName(list,Locale.T("Tópicos do manual"));DockPanel.SetDock(list,Dock.Left);root.Children.Add(list);
        var content=new FlowDocumentScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        root.Children.Add(content);
        void ReadTopic(){
            var flow=new FlowDocument{PagePadding=new Thickness(10),FontFamily=FontFamily,FontSize=15,ColumnWidth=1000};
            flow.SetResourceReference(FlowDocument.ForegroundProperty,"Ink");
            if(list.SelectedItem is Topic topic){
                flow.Blocks.Add(new Paragraph(new Run(topic.Title)){FontSize=24,FontWeight=FontWeights.SemiBold});
                foreach(var block in topic.Content){
                    if(block.Name=="ol"){
                        var steps=new System.Windows.Documents.List{MarkerStyle=TextMarkerStyle.Decimal};
                        foreach(var line in block.Elements("li"))steps.ListItems.Add(new ListItem(ParagraphOf(line)));
                        flow.Blocks.Add(steps);
                    }else if(block.Name=="table"){
                        foreach(var row in block.Descendants("tr")){
                            var cells=row.Elements("td").ToArray();
                            if(cells.Length==2)flow.Blocks.Add(new Paragraph(new Bold(new Run(cells[0].Value+"  "))){Inlines={new Run(cells[1].Value)}});
                        }
                    }else flow.Blocks.Add(ParagraphOf(block));
                }
            }else flow.Blocks.Add(new Paragraph(new Run(Locale.T("Nenhum tópico encontrado."))));
            content.Document=flow;
        }
        void Filter(){
            var current=list.SelectedItem as Topic;var matches=topics.Where(t=>t.Matches(search.Text.Trim())).ToList();
            list.ItemsSource=matches;list.SelectedItem=current!=null && matches.Contains(current)?current:matches.FirstOrDefault();ReadTopic();
        }
        list.SelectionChanged+=(_,_)=>ReadTopic();search.TextChanged+=(_,_)=>Filter();Filter();
    }
    static Paragraph ParagraphOf(XElement element){
        var p=new Paragraph();
        foreach(var node in element.Nodes()){
            if(node is XText text)p.Inlines.Add(new Run(text.Value));
            else if(node is XElement el)p.Inlines.Add(el.Name=="strong"?new Bold(new Run(el.Value)):new Run(el.Value));
        }
        return p;
    }
}
