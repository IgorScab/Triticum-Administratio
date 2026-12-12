using System.Data;
using System.Globalization;
using static Artesanal.Rules;
namespace Artesanal;

public sealed record Query(string Sql,string Scope="Cadastro e saldos atuais");
public static class Views
{
    public static readonly Dictionary<string,Query> All=new()
    {
        ["Produtos"]=new("SELECT id Código,name Nome,kind Tipo,unit Unidade,category Categoria,storage Conservação,validity [Critério de validade],price [@Preço],active Ativo FROM product ORDER BY name"),
        ["Desvios da produção"]=new("SELECT j.id OP,p.name Produto,j.planned [~Planejado],b.produced [~Realizado],b.produced-j.planned [~Desvio de rendimento],coalesce((SELECT sum(t.active) FROM stage t WHERE t.version=v.id),0)*((j.planned+v.capacity-1)/v.capacity) [Ativo planejado min],b.active [Ativo real h],coalesce((SELECT sum(t.passive) FROM stage t WHERE t.version=v.id),0)*((j.planned+v.capacity-1)/v.capacity) [Passivo planejado min],b.passive [Passivo real h] FROM job j JOIN version v ON v.id=j.version JOIN product p ON p.id=v.product JOIN batch b ON b.job=j.id WHERE b.day BETWEEN $0 AND $1 AND ($2 IS NULL OR p.id=$2) ORDER BY b.day,j.id","Lotes concluídos no período"),
        ["Fichas"]=new($"SELECT rc.code Ficha,v.id __version,p.name Produto,v.state Estado,v.yield [~Rendimento],p.unit Unidade,v.capacity [~Capacidade],v.gross [Massa bruta g],v.note Observações FROM {Business.CurrentRecipes} v JOIN recipe_identity rc ON rc.product=v.product JOIN product p ON p.id=v.product WHERE ($2 IS NULL OR p.id=$2) ORDER BY p.name COLLATE PTBR,v.revision DESC","Fichas e receitas"),
        ["Composição"]=new($"SELECT rc.code Ficha,p.name Produto,coalesce(m.name,bp.name) Componente,c.qty [~Quantidade],coalesce(m.unit,bp.unit) Unidade,c.loss [Perda %],CASE c.flour WHEN 1 THEN 'Sim' ELSE '' END [Farinha 100%] FROM component c JOIN {Business.CurrentRecipes} v ON v.id=c.version JOIN recipe_identity rc ON rc.product=v.product JOIN product p ON p.id=v.product LEFT JOIN material m ON m.id=c.material LEFT JOIN version b ON b.id=c.base LEFT JOIN product bp ON bp.id=coalesce(c.preparedProduct,b.product) ORDER BY c.version,c.id"),
        ["Etapas"]=new($"SELECT rc.code Ficha,t.seq Sequência,t.name Etapa,t.active [Ativo min],t.passive [Passivo min],e.name Recurso,t.temp [°C],t.predecessor [Depende de],t.note Observações FROM stage t JOIN {Business.CurrentRecipes} v ON v.id=t.version JOIN recipe_identity rc ON rc.product=v.product LEFT JOIN equipment e ON e.id=t.equipment ORDER BY t.version,t.seq"),
        ["Insumos"]=new("SELECT id Código,name Nome,kind Tipo,category Categoria,unit Unidade,location Local,minimum [~Mínimo],active Ativo FROM material ORDER BY name"),
        ["Vínculos de fornecimento"]=new("SELECT v.rowid Vínculo,m.name Insumo,p.name Fornecedor,v.commercial [Embalagem comercial] FROM material_supplier v JOIN material m ON m.id=v.material JOIN party p ON p.id=v.supplier ORDER BY m.name,p.name"),
        ["Apontamentos"]=new("SELECT batch Lote,kind Tipo,start Início,end Fim FROM laborblock WHERE substr(start,1,10) BETWEEN $0 AND $1 ORDER BY start","Intervalos efetivamente atribuídos"),
        ["Comprovantes"]=new("SELECT a.journal Lançamento,j.day [#Data],j.label Descrição,a.name Arquivo FROM attachment a JOIN journal j ON j.id=a.journal WHERE j.day BETWEEN $0 AND $1 ORDER BY j.id DESC","Comprovantes do período"),
        ["Fornecedores"]=new("SELECT id Código,name Nome,contact Contato,address Endereço,note Observações,active Ativo FROM party WHERE kind='Fornecedor' ORDER BY name"),
        ["Clientes"]=new("SELECT id Código,name Nome,contact Contato,address Endereço,note Observações,active Ativo FROM party WHERE kind='Cliente' ORDER BY name"),
        ["Compras"]=new("SELECT c.id Compra,c.bought [#Compra em],c.received [#Recebida em],m.name Insumo,p.name Fornecedor,c.packs Volumes,c.commercial Embalagem,c.factor Conteúdo,c.quantity [~Quantidade],m.unit Unidade,c.subtotal [@Bruto],c.discount [@Desconto],c.freight [@Frete],c.tax [@Taxas],c.total [@Aquisição],CASE WHEN EXISTS(SELECT 1 FROM bill WHERE purchase=c.id AND void=1) THEN 'Estornada' ELSE 'Recebida' END Situação FROM purchase c JOIN material m ON c.material=m.id LEFT JOIN party p ON p.id=c.supplier WHERE c.received BETWEEN $0 AND $1 ORDER BY c.received DESC,c.id DESC","Recebimento no período"),
        ["Saldo de insumos"]=new("SELECT m.name Insumo,m.unit Unidade,coalesce(sum(x.qty),0) [~Físico],coalesce(sum(x.value),0) [@Valor em estoque],m.minimum [~Mínimo],CASE WHEN coalesce(sum(x.qty),0)<m.minimum THEN 'Abaixo do mínimo' ELSE '' END Aviso FROM material m LEFT JOIN rawlot l ON l.material=m.id LEFT JOIN rawmove x ON x.lot=l.id GROUP BY m.id ORDER BY m.name"),
        ["Lotes de insumos"]=new("SELECT l.id Lote,m.name Insumo,l.label Identificação,l.expiry [#Validade],l.qty [~Físico],m.unit Unidade,l.purchase Compra FROM rawlot l JOIN material m ON m.id=l.material ORDER BY l.expiry IS NULL,l.expiry,l.id"),
        ["Lotes acabados"]=new("SELECT f.id Lote,p.name Produto,b.job OP,b.day [#Produção],b.expiry [#Validade],f.qty [~Físico],coalesce(h.qty,0) [~Reservado],f.qty-coalesce(h.qty,0) [~Disponível],f.variable [@Variável em estoque],f.fixed [@Fixo em estoque] FROM finished f JOIN batch b ON b.id=f.batch JOIN product p ON p.id=f.product LEFT JOIN (SELECT lot,sum(qty) qty FROM reservation WHERE status='Ativa' GROUP BY lot) h ON h.lot=f.id WHERE ($2 IS NULL OR p.id=$2) ORDER BY b.expiry IS NULL,b.expiry,f.id"),
        ["Movimentos de insumos"]=new("SELECT x.id Código,x.day [#Data],m.name Insumo,x.lot Lote,x.reason Operação,x.qty [~Quantidade],x.value [@Valor],x.batch Produção,x.event Auditoria FROM rawmove x JOIN rawlot l ON l.id=x.lot JOIN material m ON m.id=l.material WHERE x.day BETWEEN $0 AND $1 ORDER BY x.day DESC,x.id DESC","Movimentos no período"),
        ["Movimentos de produtos"]=new("SELECT m.id Código,m.day [#Data],p.name Produto,m.lot Lote,m.reason Operação,m.qty [~Quantidade],m.variable+m.fixed [@Valor],m.item Item,(SELECT dest.id FROM finished dest WHERE dest.batch=m.consumedBy) [Lote de destino],m.event Auditoria FROM finishedmove m JOIN finished f ON f.id=m.lot JOIN product p ON p.id=f.product WHERE m.day BETWEEN $0 AND $1 AND ($2 IS NULL OR p.id=$2) ORDER BY m.id DESC","Movimentos no período"),
        ["Ordens"]=new("SELECT j.id OP,p.name Produto,j.sale Pedido,j.date [#Planejada],j.status Situação,j.demand [~Demanda],j.planned [~Planejado],b.produced [~Realizado],j.priority Prioridade,b.active [Ativas reais h],b.passive [Passivas reais h],b.variable [@Variável],b.fixed [@Fixo apropriado],b.owner [@Trabalho imputado] FROM job j JOIN version v ON v.id=j.version JOIN product p ON p.id=v.product LEFT JOIN batch b ON b.job=j.id WHERE j.date BETWEEN $0 AND $1 AND ($2 IS NULL OR p.id=$2) ORDER BY j.date,j.id","Data planejada no período"),
        ["Agenda"]=new("SELECT x.id Agendamento,x.job OP,p.name Produto,x.stage Etapa,e.name Equipamento,x.start Início,x.end Fim,x.load Carga,j.status Situação FROM slot x JOIN job j ON j.id=x.job JOIN version v ON v.id=j.version JOIN product p ON p.id=v.product LEFT JOIN equipment e ON e.id=x.equipment WHERE substr(x.start,1,10) BETWEEN $0 AND $1 AND j.status<>'Cancelada' ORDER BY x.start","Agenda do período"),
        ["Pedidos"]=new("SELECT o.id Pedido,c.name Cliente,o.created [#Emissão],o.promised [#Prometido],o.status Situação,o.delivered [#Entregue],o.method Modalidade,o.discount [@Desconto geral],o.delivery [@Custo de entrega],o.note Observações FROM sale o LEFT JOIN party c ON c.id=o.customer WHERE o.created BETWEEN $0 AND $1 ORDER BY o.id DESC","Emissão no período"),
        ["Itens dos pedidos"]=new("SELECT i.id Item,i.sale Pedido,p.name Produto,i.qty [~Quantidade],i.price [@Preço],i.discount [@Desconto],o.status Situação FROM saleitem i JOIN product p ON p.id=i.product JOIN sale o ON o.id=i.sale WHERE o.created BETWEEN $0 AND $1 AND ($2 IS NULL OR p.id=$2) ORDER BY i.sale DESC,i.id","Pedidos emitidos no período"),
        ["Reservas"]=new("SELECT r.id Código,i.sale Pedido,r.item Item,r.lot Lote,p.name Produto,r.qty [~Quantidade],r.status Situação FROM reservation r JOIN saleitem i ON i.id=r.item JOIN product p ON p.id=i.product ORDER BY r.id DESC"),
        ["Contas em aberto"]=new("SELECT id Título,kind Tipo,source Origem,label Descrição,due [#Vencimento],amount [@Valor],settled [@Liquidado],amount-settled [@Aberto],sale Pedido,purchase Compra FROM bill WHERE void=0 AND amount>settled ORDER BY due,id"),
        ["Caixa previsto"]=new("SELECT due [#Data],kind Tipo,label Compromisso,CASE kind WHEN 'Receber' THEN amount-settled ELSE settled-amount END [@Fluxo previsto] FROM bill WHERE void=0 AND amount>settled AND due BETWEEN $0 AND $1 ORDER BY due,id","Vencimentos no período"),
        ["Extrato"]=new("SELECT id Lançamento,day [#Data],kind Operação,account Conta,label Descrição,bill Título,cash [@Movimento],event Auditoria FROM journal WHERE cash<>0 AND day BETWEEN $0 AND $1 ORDER BY day DESC,id DESC","Caixa realizado no período"),
        ["Livro gerencial"]=new("SELECT j.id Lançamento,j.day [#Data],j.kind Operação,j.label Descrição,p.name Produto,j.sale Pedido,j.batch Lote,j.gross [@Bruto],j.deduct [@Deduções],j.variable [@Variáveis],j.absorbed [@CPV fixo],j.expense [@Despesas],j.allocation [@Fixo capitalizado],j.cash [@Caixa],j.event Auditoria FROM journal j LEFT JOIN product p ON p.id=j.product WHERE j.day BETWEEN $0 AND $1 AND ($2 IS NULL OR j.product=$2) ORDER BY j.day DESC,j.id DESC","Competência no período"),
        ["Equipamentos"]=new("SELECT id Código,name Nome,category Categoria,model Modelo,capacity Capacidade,(SELECT value FROM preference WHERE key='capacity-unit:'||equipment.id) [Unidade de capacidade],tariff Tarifa,consumption Consumo,quality Origem,costUnit Critério,asset [@Valor do ativo],active Ativo,residual [@Residual],life [Vida útil meses],note Observações FROM equipment ORDER BY name"),
        ["Taxas do proprietário"]=new("SELECT id Código,effective [#Vigência],active [@Hora ativa],passive [@Hora passiva] FROM rate ORDER BY effective DESC"),
        ["Disponibilidade"]=new("SELECT id Código,weekday [Dia (0 = domingo)],exception [#Exceção],start Início,end Fim FROM availability ORDER BY exception,weekday"),
        ["Recorrências"]=new("SELECT id Código,label Descrição,category Categoria,amount [@Valor],day [Dia de vencimento] FROM recurring ORDER BY id"),
        ["Fechamentos"]=new("SELECT month Mês,at [Fechamento UTC] FROM closing WHERE month BETWEEN substr($0,1,7) AND substr($1,1,7) ORDER BY month DESC","Meses no período"),
        ["Auditoria"]=new("SELECT id Evento,at [Instante UTC],actor Operador,action Operação,detail Referência FROM audit WHERE local_day(at,$6) BETWEEN $0 AND $1 AND ($5 IS NULL OR action=$5) ORDER BY id DESC","Eventos no período • data local"),
        ["Validades"]=new("SELECT * FROM (SELECT 'Insumo' Tipo,m.name Nome,l.id Lote,l.expiry [#Validade],l.qty [~Saldo] FROM rawlot l JOIN material m ON m.id=l.material UNION ALL SELECT 'Produto',p.name,f.id,b.expiry,f.qty FROM finished f JOIN batch b ON b.id=f.batch JOIN product p ON p.id=f.product) WHERE [~Saldo]>0 AND [#Validade]<=date($4,'+'||coalesce((SELECT value FROM preference WHERE key='near'),'7')||' days') ORDER BY [#Validade]","Lotes vencidos e dentro do limite de alerta"),
        ["Vendas recentes"]=new("SELECT j.sale Pedido,j.day [#Venda],p.name Produto,j.gross [@Bruto],j.deduct [@Deduções],j.gross-j.deduct [@Líquido] FROM journal j JOIN product p ON p.id=j.product WHERE j.kind='Venda' AND j.day BETWEEN $0 AND $1 ORDER BY j.day DESC,j.id DESC","Entregas no período"),
        ["Resultado por categoria"]=new("SELECT p.category Categoria,sum(j.gross-j.deduct) [@Receita líquida],sum(j.variable) [@Variáveis],sum(j.gross-j.deduct-j.variable) [@Contribuição],sum(j.gross-j.deduct-j.variable-j.absorbed-j.expense+j.allocation) [@Resultado atribuído] FROM journal j JOIN product p ON p.id=j.product WHERE j.day BETWEEN $0 AND $1 AND ($2 IS NULL OR p.id=$2) GROUP BY p.category ORDER BY p.category","Resultados atribuídos no período"),
        ["Resultado por produto"]=new("SELECT p.name Produto,p.category Categoria,sum(j.gross-j.deduct) [@Receita líquida],sum(j.variable) [@Variáveis],sum(j.gross-j.deduct-j.variable) [@Contribuição],sum(j.gross-j.deduct-j.variable-j.absorbed-j.expense+j.allocation) [@Resultado atribuído],sum(j.activeTime) [~Horas ativas] FROM journal j JOIN product p ON p.id=j.product WHERE j.day BETWEEN $0 AND $1 AND ($2 IS NULL OR p.id=$2) GROUP BY p.id ORDER BY sum(j.gross-j.deduct-j.variable) DESC","Resultados atribuídos no período"),
        ["Histórico de clientes"]=new("SELECT c.name Cliente,count(DISTINCT o.id) Entregas,sum(j.gross-j.deduct) [@Receita líquida],max(o.delivered) [#Última entrega] FROM sale o JOIN party c ON c.id=o.customer JOIN journal j ON j.sale=o.id AND j.kind='Venda' WHERE o.status='Entregue' AND o.delivered BETWEEN $0 AND $1 GROUP BY c.id ORDER BY sum(j.gross-j.deduct) DESC","Entregas válidas no período"),
        ["Produtos vendidos"]=new("SELECT p.name Produto,-sum(m.qty) [~Unidades líquidas] FROM finishedmove m JOIN finished f ON f.id=m.lot JOIN product p ON p.id=f.product WHERE m.reason IN ('Venda','Devolução') AND m.day BETWEEN $0 AND $1 GROUP BY p.id ORDER BY -sum(m.qty) DESC","Saídas líquidas no período")
    };
    internal static bool ContainsText(string? value,string search)=>value!=null && Br.CompareInfo.IndexOf(value,search,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0;
    public static DataTable Fetch(Session s,string name,DateOnly start,DateOnly end,long? product=null,string search="",int page=0,int limit=100,bool includeInactive=false,string? operation=null,string? sort=null,bool descending=false)
    {
        Require(start<=end,"O início do período deve preceder o fim.");
        search=search.Trim();
        DataTable? derived=name switch{
            "Conciliação de estoques"=>PerformanceReports.Inventory(s,start,end),"Margem por lote"=>PerformanceReports.BatchMargins(s,start,end,product),
            "Uso de recursos"=>PerformanceReports.Resources(s,start,end),"Contribuição por recurso"=>PerformanceReports.ResourceMargin(s,start,end,product),"DRE e indicadores"=>Metrics(s,start,end,product),
            "Cenários"=>Scenarios(s),"Histórico de preços"=>Prices(s,start,end),_=>null};
        if(derived!=null){
            var source=derived.DefaultView;
            if(sort!=null && derived.Columns.Contains(sort))source.Sort="["+sort+"]"+(descending?" DESC":" ASC");
            IEnumerable<DataRow> matched=source.Cast<DataRowView>().Select(v=>v.Row).Where(r=>search.Length==0 || r.ItemArray.Any(v=>ContainsText(Convert.ToString(v,Br),search)));
            if(limit>0)matched=matched.Skip(checked(page*limit)).Take(limit);
            var filtered=derived.Clone();foreach(var row in matched)filtered.ImportRow(row);return filtered;
        }
        var query=All[name];var args=new object?[]{start,end,product,search,s.Today,operation,name=="Auditoria"?s.Pref("zone","America/Sao_Paulo"):null};
        var sql="SELECT * FROM ("+query.Sql+")";
          if(!includeInactive && Business.Removable.TryGetValue(name,out var spec) && spec.Verb=="Inativar")sql="SELECT * FROM ("+sql+") WHERE Ativo=1";
          sql="SELECT * FROM ("+sql+")";var sample=s.Rows(sql+" LIMIT 1",args);
        if(sample.Count>0 && search.Length>0){
            var terms=sample[0].Keys.Where(k=>k!="__version").Select(k=>PublicCodes.Prefix(name,k) is string prefix
                ? $"(pt_contains(printf('{prefix}%03d',[{k}]),$3) AND [{k}] IS NOT NULL) OR pt_contains(CAST([{k}] AS TEXT),$3)"
                : $"pt_contains(CAST([{k}] AS TEXT),$3)");
            sql+=" WHERE "+string.Join(" OR ",terms);
        }
        var orderKey=sample.FirstOrDefault()?.Keys.FirstOrDefault(k=>k.TrimStart('@','~','#')==sort);
        if(orderKey!=null)sql+=" ORDER BY ["+orderKey+"] COLLATE PTBR "+(descending?"DESC":"ASC");
        if(limit>0)sql+=$" LIMIT {limit} OFFSET {checked(page*limit)}";
        var records=s.Rows(sql,args);var columns=(records.FirstOrDefault()??sample.FirstOrDefault())?.Keys.Where(k=>k!="__version").ToArray()??[];
        var table=new DataTable(name){Locale=Br};
        if(name=="Fichas")table.ExtendedProperties["versions"]=records.ToDictionary(r=>r.I("Ficha"),r=>r.I("__version"));
        foreach(var c in columns){
            var col=table.Columns.Add(c.TrimStart('@','~','#'),c[0] switch{'@' or '~'=>typeof(decimal),'#'=>typeof(DateTime),_=>records.Select(r=>r[c]).FirstOrDefault(x=>x!=null)?.GetType()??typeof(string)});
            if(PublicCodes.Prefix(name,c) is string prefix)col.ExtendedProperties["format"]="'"+prefix+"'000";
            if(c[0]=='@')col.ExtendedProperties["format"]="C2";
            if(c[0]=='~')col.ExtendedProperties["format"]="0.######";
        }
        foreach(var r in records)table.Rows.Add(columns.Select(c=>r[c]==null?DBNull.Value:c[0] switch{'@'=>(object)(r.I(c)/100m),'~'=>Qty(r.I(c)),'#'=>DateTime.ParseExact(r.S(c),"yyyy-MM-dd",CultureInfo.InvariantCulture),_=>r[c]!}).ToArray());
        return table;
    }
    public static DataTable Metrics(Session s,DateOnly a,DateOnly b,long? p=null)
    {
        var j=s.One("SELECT sum(gross) g,sum(deduct) d,sum(variable) v,sum(absorbed) ab,sum(expense) e,sum(allocation) al,sum(owner) o,sum(activeTime) t,sum(CASE WHEN kind IN ('CPV','Devolução') AND batch IS NOT NULL AND owner IS NULL THEN 1 ELSE 0 END) missing FROM journal WHERE day BETWEEN $0 AND $1 AND ($2 IS NULL OR product=$2)",a,b,p);
        long net=j.I("g")-j.I("d"),mc=net-j.I("v"),result=mc-j.I("ab")-j.I("e")+j.I("al");
        var t=new DataTable("DRE e indicadores");t.Columns.Add("Indicador");t.Columns.Add("Valor",typeof(decimal));t.Columns.Add("Unidade");t.Columns.Add("Cálculo e origem");
        void Add(string n,decimal? v,string unit,string formula)=>t.Rows.Add(n,v is null?DBNull.Value:v,Money.Label(unit),formula);
        Add("Receita bruta",j.I("g")/100m,"R$","Vendas entregues, outras receitas e devoluções • Livro gerencial");
        Add("Deduções",j.I("d")/100m,"R$","Descontos e tributos, líquidos de estornos");
        Add("Receita líquida",net/100m,"R$","Receita bruta − deduções");
        Add("CPV",s.Num("SELECT coalesce(sum(variable+absorbed),0) FROM journal WHERE batch IS NOT NULL AND kind IN ('CPV','Devolução') AND day BETWEEN $0 AND $1 AND ($2 IS NULL OR product=$2)",a,b,p)/100m,"R$","Custo histórico variável e fixo das unidades baixadas");
        Add("Margem de contribuição",mc/100m,"R$","Receita líquida − CPV variável − despesas variáveis");
        Add("Margem percentual",Ratio(mc*100m,net),"%","Contribuição ÷ receita líquida × 100");
        Add("Despesas do período",j.I("e")/100m,"R$","Fixos, depreciação, perdas e extraordinárias");
        Add("Fixo capitalizado",j.I("al")/100m,"R$","Despesa de origem transferida ao lote");
        Add("Resultado gerencial",result/100m,"R$","Contribuição − CPV fixo − despesas + fixo capitalizado");
        Add("Resultado econômico",j.I("missing")==0?(result-j.I("o"))/100m:null,"R$","Resultado − remuneração imputada às unidades vendidas");
        Add("Contribuição por hora ativa",Ratio(mc/100m,Qty(j.I("t"))),"R$/h","Contribuição ÷ horas históricas das unidades vendidas");
        if(p==null){
            Add("Saldo de caixa",s.Num("SELECT sum(cash) FROM journal WHERE day<=$0",b)/100m,"R$","Caixa acumulado até o fim do período");
            var cash = s.One("SELECT sum(max(cash,0)) incoming, -sum(min(cash,0)) outgoing FROM journal WHERE day BETWEEN $0 AND $1 AND kind <> 'Transferência'", a,b);
            Add("Entradas de caixa",cash.I("incoming")/100m,Money.Symbol,"Recebimentos no período, incluindo aportes e estornos de pagamentos.");
            Add("Saídas de caixa",cash.I("outgoing")/100m,Money.Symbol,"Pagamentos no período, incluindo retiradas e estornos de recebimentos.");
            Add("Variação de caixa",(cash.I("incoming")-cash.I("outgoing"))/100m,Money.Symbol,"Entradas menos saídas, sem transferências entre contas.");
            Add("Pedidos pendentes",s.Num("SELECT count(*) FROM sale WHERE status IN ('Confirmado','Em produção','Pronto')"),"pedidos","Posição atual dos pedidos confirmados sem entrega");
            var customers=s.One("SELECT count(*) n,sum(CASE WHEN q>=2 THEN 1 ELSE 0 END) rep FROM (SELECT customer,count(*) q FROM sale WHERE customer IS NOT NULL AND status='Entregue' AND delivered BETWEEN $0 AND $1 GROUP BY customer)",a,b);
            Add("Taxa de recompra",Ratio(100m*customers.I("rep"),customers.I("n")),"%","Clientes identificados com duas ou mais entregas ÷ clientes com entregas no período");
            var ticket=s.One("SELECT count(DISTINCT j.sale) n,sum(j.gross-j.deduct) net FROM journal j JOIN sale o ON o.id=j.sale WHERE j.kind='Venda' AND o.status='Entregue' AND j.day BETWEEN $0 AND $1",a,b);
            Add("Tíquete médio",Ratio(ticket.I("net")/100m,ticket.I("n")),"R$/pedido","Receita líquida das entregas vigentes ÷ pedidos entregues");
            Add("Estoque de insumos",s.Num("SELECT sum(value) FROM rawmove")/100m,"R$","Posição atual • soma das movimentações valorizadas");
            Add("Estoque acabado",s.Num("SELECT sum(variable+fixed) FROM finished")/100m,"R$","Posição atual • valor residual dos lotes");
            var freezer=s.Rows("SELECT f.qty,p.space FROM finished f JOIN product p ON p.id=f.product WHERE f.qty>0 AND lower(p.storage) LIKE '%congel%'");
            Add("Ocupação do freezer",freezer.All(x=>x["space"]!=null)?freezer.Sum(x=>Qty(x.I("qty"))*x.D("space")):null,"posições","Saldo congelado × ocupação cadastrada por unidade. Limite: "+s.Pref("freezer","não informado"));
        }
        return t;
    }
    public static void Totalize(DataTable table)
    {
        string[] columns=table.TableName switch{
            "Extrato"=>["Movimento"],"Caixa previsto"=>["Fluxo previsto"],"Compras"=>["Bruto","Desconto","Frete","Taxas","Aquisição"],
            "Livro gerencial"=>["Bruto","Deduções","Variáveis","CPV fixo","Despesas","Fixo capitalizado","Caixa"],
            "Movimentos de insumos" or "Movimentos de produtos"=>["Valor"],"Vendas recentes"=>["Bruto","Deduções","Líquido"],
            "Resultado por produto" or "Resultado por categoria"=>["Receita líquida","Variáveis","Contribuição","Resultado atribuído"],"Margem por lote"=>["Receita líquida atribuída","Variável vendido","Despesas de venda","Contribuição","Fixo vendido","Resultado atribuído"],
            "Histórico de clientes"=>["Receita líquida"],"Conciliação de estoques"=>["Abertura","Entradas","Saídas","Encerramento","Diferença"],_=>[]};
        if(columns.Length==0 || table.Rows.Count==0)return;
        var contributing=table.AsEnumerable().Where(r=>table.TableName!="Compras" || !Equals(r["Situação"],"Estornada"));
        var copy=table.NewRow();foreach(var name in columns)copy[name]=contributing.Sum(r=>r.Field<decimal?>(name)??0);
        var label=table.Columns.Cast<DataColumn>().FirstOrDefault(c=>c.DataType==typeof(string));
        if(label!=null)copy[label]="Total do filtro";table.Rows.Add(copy);
    }
    static DataTable Scenarios(Session s)
    {
        var t=new DataTable("Cenários");t.Columns.Add("Código",typeof(long));t.Columns.Add("Cenário");t.Columns.Add("Versão",typeof(long));t.Columns.Add("Referência",typeof(DateTime));
        foreach(var c in new[]{"Receita","Contribuição","Resultado","Econômico","Caixa projetado","Horas ativas","Equilíbrio em receita","Receita para meta"})t.Columns.Add(c,typeof(decimal));
        foreach(var row in s.Rows("SELECT * FROM scenario ORDER BY id DESC")){var r=System.Text.Json.JsonSerializer.Deserialize<ScenarioResult>(row.S("results"))!;t.Rows.Add(row.I("id"),row.S("name"),row.I("revision"),DateTime.Parse(row.S("reference")),r.Receita,r.Margem,r.Resultado,r.Econômico,r.Caixa,r.Horas,r.EquilíbrioEmReceita,r.ReceitaParaMeta);}return t;
    }
    static DataTable Prices(Session s,DateOnly a,DateOnly b)
    {
        var t=new DataTable("Histórico de preços");t.Columns.Add("Data",typeof(DateTime));t.Columns.Add("Insumo");t.Columns.Add("Fornecedor");t.Columns.Add("R$ por unidade-base",typeof(decimal));t.Columns.Add("Variação %",typeof(decimal));t.Columns.Add("Compra",typeof(long));t.Columns.Add("Unidade");
        var prev=new Dictionary<(long,long?),decimal>();foreach(var x in s.Rows("SELECT c.*,m.name ins,m.unit unidade,p.name fornecedor FROM purchase c JOIN material m ON m.id=c.material LEFT JOIN party p ON p.id=c.supplier WHERE received<=$0 AND NOT EXISTS(SELECT 1 FROM bill WHERE purchase=c.id AND void=1) ORDER BY received,c.id",b)){var k=(x.I("material"),x.N("supplier"));var cost=x.I("total")/100m/Qty(x.I("quantity"));var diff=Ratio(cost-prev.GetValueOrDefault(k),prev.GetValueOrDefault(k));prev[k]=cost;if(string.CompareOrdinal(x.S("received"),Iso(a))>=0)t.Rows.Add(DateTime.Parse(x.S("received")),x.S("ins"),x.S("fornecedor"),cost,diff*100,x.I("id"),x.S("unidade"));}return t;
    }
}
