using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
namespace Artesanal.Desktop;

internal sealed partial class VillaCatalog(Catalog catalog)
{
    static readonly Dictionary<string,string> Aliases=new(){
        ["pedido criar"]="Pedido",["ordem criar"]="Ordem de produção",["producao concluir"]="Concluir produção",
        ["pedido entregar"]="Entregar",["conta liquidar"]="Liquidar conta"};
    static readonly HashSet<string> Interactive=["Preferências","Salvar comprovante","Precificar","Detalhar cenário","Comparar fichas","Escalonar e custear"];
    static readonly Dictionary<string,string> ReferenceTypes=new(){
        ["customer"]="CL",["allCustomers"]="CL",["supplier"]="FO",["allSuppliers"]="FO",
        ["raw"]="IN",["material"]="IN",["product"]="PR",["final"]="PR",["catalog"]="PR",["stockRecipe"]="PR",
        ["version"]="FT",["activeRecipe"]="FT",["base"]="FT",["rawlot"]="LI",["finished"]="LP",
        ["openOrder"]="PD",["pendingOrder"]="PD",["pendingReturn"]="PD",["openJob"]="OP",["orderItem"]="IT",
        ["bill"]="TI",["payable"]="TI",["paid"]="LC",["fixed"]="LC",["posting"]="LC",["attachment"]="LC",
        ["equip"]="EQ",["allEquipment"]="EQ",["scenario"]="SC",["recurrence"]="RC"};
    public static string Slug(string value){
        var plain=string.Concat(value.Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark));
        return Regex.Replace(plain.ToLowerInvariant().Replace("r$","reais").Replace("%"," percentual ").Replace("δ"," delta "),"[^a-z0-9]+","-").Trim('-');
    }
    public string? FormName(string command)=>Aliases.GetValueOrDefault(command.ToLowerInvariant())??
        catalog.forms.Keys.FirstOrDefault(f=>Slug(f)==Slug(command));
    public IEnumerable<string> Commands=>Aliases.Keys.Concat(catalog.forms.Keys.Select(Slug)).Append("agenda").Append("abrir").Distinct().Order();
    static string Flag(string value,string op)=>value.ToLowerInvariant() switch{
        "p"=>"produto","c"=>"cliente","f"=>"ficha","q" or "quantidade" when op=="Ordem de produção"=>"demanda",
        "q" when op=="Concluir produção"=>"rendimento-real","q"=>"quantidade","preco"=>"preco-unitario",
        "entrega" when op=="Pedido"=>"data-prometida","d" when op=="Ordem de produção"=>"data-planejada","d"=>"data",_=>Slug(value)};
    static string Usage(string encoded,string op){
        var f=Field.Parse(encoded);
        if(f.Name=="Comprovante" || f.Name=="Vencimento do cliente")return f.Name+" (disponível no formulário)";
        if(op=="Liquidar conta" && f.Name=="Valor")return "-valor  saldo em aberto por padrão";
        string detail=f.Choices.Length>0?string.Join(" / ",f.Choices)+" (padrão "+f.Choices[0]+")":
            f.DefaultDate?"data (padrão hoje)":f.Date?"data":f.Lookup!=null?"nome ou código":"valor";
        return "-"+Slug(f.Name)+"  "+detail+(f.Required && f.Choices.Length==0 && !f.DefaultDate?" *":"");
    }
    public string Help(string command){
        if(string.IsNullOrWhiteSpace(command) || command=="ajuda")return
            """
            USO
              comando -opção valor -outra-opção valor
              comando -h                 parâmetros, padrões e campos obrigatórios
              comando                    abrir o formulário
              abrir -secao Agenda do dia  navegar até uma seção

            ENTRADA
              Cada linha é uma operação. O valor vai até a próxima opção com hífen.
              Nomes e telefones aceitam espaços. Use aspas para um valor que contenha
              uma palavra iniciada por hífen. Datas: hoje, amanhã, dd/MM/aaaa ou ISO.
              Códigos: CL cliente, PR produto, IN insumo, FT ficha, PD pedido, TI título.
              Tab completa uma correspondência. Com várias, lista as opções por página.
              Shift+Enter insere uma linha. Enter revisa o lote. Ctrl+Enter grava.

            EXEMPLOS
              cliente -nome Paulo Pereira Pinto -contato (27) 09123-4567
              pedido criar -c Paulo Pereira Pinto -p PR001 -q 2 -entrega amanhã
              ordem criar -f FT001 -q 6 -d amanhã
              conta liquidar -titulo TI001 -conta Caixa -meio PIX

            COMANDOS
            """+"\n  "+string.Join("\n  ",Commands.Chunk(4).Select(group=>string.Join("   ",group)));
        if(command=="agenda")return "agenda   Abre a agenda do dia no Painel.";
        if(command=="abrir")return "abrir -acao \"Nome da ação\"   ou   abrir -secao \"Nome da seção\". Execute em uma linha separada. Para ações de manutenção, abra Configurações.";
        var op=FormName(command)??throw new InvalidOperationException("Comando desconhecido: "+command+". Use -h.");
        if(Interactive.Contains(op))return op+"   Abre a janela desta operação. Os parâmetros são informados na janela.";
        var form=catalog.forms[op];
        var sections=new List<string>{"USO  "+Slug(op)+" [opções]",form.note,"PARÂMETROS  (* obrigatório)",string.Join("\n",form.fields.Select(f=>Usage(f,op)))};
        foreach(var grid in form.grids)sections.Add("-linha \""+grid+"\"\n"+string.Join("\n",catalog.tables[grid].Split(';').Select(f=>Usage(f,op))));
        if(op is "Cliente" or "Fornecedor")sections.Add("EXEMPLO\n  "+Slug(op)+" -nome Paulo Pereira Pinto -contato (27) 09123-4567");
        if(op=="Concluir produção")sections.Add("-q rendimento real; -d data. Confira as horas efetivas ou informe os intervalos da operação.");
        if(op=="Ficha técnica")sections.Add("Em uma linha de Composição, use -gramas para a quantidade da preparação em gramas. O peso líquido por unidade vem do cadastro.");
        if(op=="Pedido" || op=="Venda avulsa")sections.Add("Atalhos: -c cliente, -p produto, -q quantidade, -preco e -entrega. Repita -p para acrescentar outro item. O preço padrão vem do cadastro.");
        if(op=="Ordem de produção")sections.Add("Atalhos: -f ficha, -q quantidade a produzir, -d data planejada.");
        return string.Join("\n\n",sections.Where(s=>s.Length>0));
    }
    static Pick Resolve(Session s,string lookup,string value,Dictionary<string,List<Pick>> cache){
        if(!cache.TryGetValue(lookup,out var all))cache[lookup]=all=Lookups.Get(s,lookup);
        var choices=all.Where(p=>p.Id!=null);
        var match=Regex.Match(value,@"^([a-zA-Z]+)(\d+)$");
        if(match.Success && ReferenceTypes.Values.Contains(match.Groups[1].Value.ToUpperInvariant())){
            var prefix=match.Groups[1].Value.ToUpperInvariant();
            if(!ReferenceTypes.TryGetValue(lookup,out var expected) || prefix!=expected || !long.TryParse(match.Groups[2].Value,out var id))
                throw new InvalidOperationException("Código incompatível: "+value);
            if(prefix=="FT")id=s.Num($"SELECT v.id FROM {Business.CurrentRecipes} v JOIN recipe_identity r ON r.product=v.product WHERE r.code=$0",id);
            choices=choices.Where(p=>p.Id==id);
        }else if(long.TryParse(value,out var id)){
            if(ReferenceTypes.GetValueOrDefault(lookup)=="FT")id=s.Num($"SELECT v.id FROM {Business.CurrentRecipes} v JOIN recipe_identity r ON r.product=v.product WHERE r.code=$0",id);
            choices=choices.Where(p=>p.Id==id);
        }else choices=choices.Where(p=>Rules.Br.CompareInfo.Compare(p.Label,value,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)==0 ||
            Rules.Br.CompareInfo.Compare(p.Label.Split(" • ")[0].Split(" (")[0],value,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)==0);
        var found=choices.Take(2).ToArray();
        return found.Length==1?found[0]:throw new InvalidOperationException(found.Length==0?"Registro indisponível: "+value:"Nome ambíguo. Informe o código de "+value);
    }
    public VillaOperation ResolveLine(Session s,VillaLine line){
        var op=FormName(line.Command)??throw new InvalidOperationException("Comando desconhecido: "+line.Command);
        if(Interactive.Contains(op))throw new InvalidOperationException("Abra "+op+" sem parâmetros para usar a janela.");
        var form=catalog.forms[op];var fields=form.fields.Select(Field.Parse).ToArray();
        var root=new Input();var target=root;var current=fields;string? gridName=null;
        var summary=new List<string>{op};var picks=new Dictionary<string,List<Pick>>();
        void Finish(Input data,Field[] group){
            foreach(var f in group){
                if(data.S(f.Name)!="")continue;
                if(f.DefaultDate)data[f.Name]=Rules.Iso(s.Today);
                else if(f.Choices.Length>0)data[f.Name]=f.Choices[0];
                else if(f.Required)throw new InvalidOperationException("Informe -"+Slug(f.Name)+".");
            }
        }
        void StartRow(string name){
            if(target!=root)Finish(target,current);
            gridName=form.grids.FirstOrDefault(g=>Slug(g)==Slug(name))??throw new InvalidOperationException("Grupo de linhas desconhecido: "+name);
            if(!root.Tables.ContainsKey(gridName))root.Tables[gridName]=[];
            current=catalog.tables[gridName].Split(';').Select(Field.Parse).ToArray();
            target=new Input();root.Tables[gridName].Add(target);
        }
        foreach(var (key,value) in line.Options){
            var flag=Flag(key,op);
            if(flag=="linha"){StartRow(value);continue;}
            if(flag=="produto" && (op=="Pedido" || op=="Venda avulsa") && (target==root || target.ContainsKey("Produto")))StartRow("Itens");
            if(flag=="gramas" && gridName=="Composição"){
                var inline=target.Ref("Base");var prep=target.Ref("Preparação intermediária");
                if(inline==null && prep==null)throw new InvalidOperationException("Selecione a base ou preparação antes de -gramas.");
                var product=s.One("SELECT unit,weight FROM product WHERE id=coalesce($0,(SELECT product FROM version WHERE id=$1))",prep,inline);
                if(target.ContainsKey("Quantidade"))throw new InvalidOperationException("Informe apenas uma quantidade por componente.");
                if(product.S("unit")=="un" && product["weight"]!=null && product.D("weight")>0)target["Gramas por unidade"]=product.D("weight").ToString(Rules.Br);
                else if(product.S("unit")!="g")throw new InvalidOperationException("Informe o peso líquido por unidade no produto.");
                target["Quantidade"]=value;summary.Add(value+" g");continue;
            }
            var field=current.FirstOrDefault(f=>Slug(f.Name)==flag);
            var dest=target;
            if(field==null){field=fields.FirstOrDefault(f=>Slug(f.Name)==flag);dest=root;}
            if(field==null)throw new InvalidOperationException("Opção desconhecida: -"+key+". Consulte "+line.Command+" -h.");
            if(dest.ContainsKey(field.Name))throw new InvalidOperationException("Opção repetida: -"+key);
            if(string.IsNullOrWhiteSpace(value))throw new InvalidOperationException("Valor vazio: -"+key);
            string resolved=value.Trim();string display=resolved;
            if(field.Lookup is string lookup){var pick=Resolve(s,lookup,resolved,picks);resolved=pick.Id!.Value.ToString();display=pick.Label;}
            else if(field.Date){
                var date=Slug(resolved) switch{"hoje"=>s.Today,"amanha"=>s.Today.AddDays(1),_=>new Input{["Data"]=resolved}.Date("Data")};
                resolved=Rules.Iso(date);display=resolved;
            }else if(field.Choices.Length>0){
                resolved=field.Choices.FirstOrDefault(v=>string.Equals(v,resolved,StringComparison.OrdinalIgnoreCase) || (Slug(v)!="" && Slug(v)==Slug(resolved)))??throw new InvalidOperationException("Valor inválido para "+field.Name);
                display=resolved;
            }
            if(field.Name=="Vencimento do cliente")throw new InvalidOperationException("O vencimento do cliente vem do pedido.");
            if(field.Name=="Comprovante")
                throw new InvalidOperationException("Use o formulário para selecionar um arquivo.");
            dest[field.Name]=resolved;summary.Add(field.Name+"="+display);
        }
        if(target!=root)Finish(target,current);
        if(root.Ref("Editar") is long editing){
            var saved=Shell.Existing(s,op,editing);
            if(saved.S("Ativo")=="Sim" && root.S("Ativo")=="Não")throw new InvalidOperationException("Use o formulário para confirmar a inativação.");
            foreach(var (key,value) in saved)root.TryAdd(key,value);
        }
        if(op=="Liquidar conta" && root.Ref("Título") is long bill && root.S("Valor")==""){
            var amount=s.Num("SELECT amount-settled FROM bill WHERE id=$0 AND void=0",bill)/100m;
            root["Valor"]=amount.ToString(Rules.Br);summary.Add("Valor="+Money.Format(amount));
        }
        Finish(root,fields);
        return new(op,root,string.Join(" · ",summary));
    }
}
