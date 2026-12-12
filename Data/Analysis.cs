using System.Text.Json;
using static Artesanal.Rules;
namespace Artesanal;
public sealed record SnapshotItem(long Id,string Name,decimal? Price,decimal Yield,decimal Capacity,decimal Active,decimal Passive,decimal? Energy,List<Need> Needs,bool KnownTime=true);
public sealed record ScenarioSnapshot(DateOnly Day,long? ActiveRate,long? PassiveRate,List<SnapshotItem> Items,Dictionary<string,long>? Commitments=null);
public sealed record Projection(string Produto,decimal Unidades,decimal Receita,decimal Variáveis,decimal Margem,decimal Ativas,decimal Passivas,decimal? Econômico,decimal Lotes,decimal? Capacidade);
public sealed record ScenarioResult(List<Projection> Mix,decimal Receita,decimal Margem,decimal Resultado,decimal? Econômico,decimal Caixa,decimal Investimento,decimal CapitalDeGiro,decimal Horas,decimal? HorasDisponíveis,decimal? EquilíbrioEmReceita,decimal? ReceitaParaMeta,Dictionary<string,decimal> Consumo);
public sealed partial class Business
{
    static ScenarioSnapshot Snapshot(Session s)
    {
        var items=new List<SnapshotItem>();foreach(var v in s.Rows($"SELECT v.*,p.name,p.price FROM {CurrentRecipes} v JOIN product p ON p.id=v.product WHERE p.kind<>'Base' AND v.state='Ativa' AND p.active=1")){
            var yield=Qty(v.I("yield"));var needs=ScaleRecipe(s,v.I("id"),yield).Needs;var t=Estimate(s,v.I("id"),Qty(v.I("capacity")));
            items.Add(new(v.I("id"),v.S("name"),v.N("price")/100m,yield,Qty(v.I("capacity")),t.Active,t.Passive,t.Energy,needs.ToList(),t.KnownTime));
        }
        var rate=s.Rows("SELECT * FROM rate WHERE effective<=$0 ORDER BY effective DESC LIMIT 1",s.Today).FirstOrDefault();
        var commitments=s.Rows("SELECT due,sum(CASE kind WHEN 'Receber' THEN amount-settled ELSE settled-amount END) net FROM bill WHERE void=0 AND settled<amount GROUP BY due").ToDictionary(x=>x.S("due"),x=>x.I("net"));
        return new(s.Today,rate?.I("active"),rate?.I("passive"),items,commitments);
    }
    static string SaveScenario(Session s,Input f)
    {
        var origin=f.Ref("Cenário de referência");
        var snap=origin is long id?JsonSerializer.Deserialize<ScenarioSnapshot>(s.One("SELECT snapshot FROM scenario WHERE id=$0",id).S("snapshot"))!:Snapshot(s);
        var list=new List<Projection>();var needs=new Dictionary<string,decimal>();var mix=f.Lines("Mix");Require(mix.Count>0,"Adicione produtos ao mix.");
        var changes=f.Lines("Variação por insumo").ToDictionary(i=>i.Id("Insumo"),i=>i.D("Variação %"));
        foreach(var line in mix)
        {
            var keyVersion=line.Ref("Ficha");
            var item=keyVersion==null?new SnapshotItem(0,line.Text("Produto hipotético"),line.Opt("Preço base"),1,line.Pos("Capacidade por lote"),line.Non("Ativas por lote"),line.Non("Passivas por lote"),line.Opt("Energia por lote"),[]):snap.Items.SingleOrDefault(x=>x.Id==keyVersion)??throw new InvalidOperationException("A ficha precisa existir no snapshot selecionado.");
            if(keyVersion==null){line.Text("Custo base por unidade");line.Text("Ativas por lote");line.Text("Passivas por lote");}
            var q=line.Pos("Volume");var price=(line.Opt("Preço base")??item.Price??throw new InvalidOperationException("Informe preço base."))*(1+line.D("Preço Δ %")/100);
            var loss=WithLoss(1,line.Non("Perda adicional %"));var change=1+line.D("Custo Δ %")/100;Require(price>=0 && change>=0 && changes.Values.All(x=>x>=-100),"Variação abaixo de -100%.");
            decimal? basis=0;
            foreach(var n in item.Needs){
                var key=n.Name+" ("+n.Unit+")";needs[key]=needs.GetValueOrDefault(key)+n.Quantity*q/item.Yield*loss;
                basis+=n.Cost*(1+changes.GetValueOrDefault(n.Material)/100);
            }
            var reference=line.Opt("Custo base por unidade")??(basis/item.Yield)??throw new InvalidOperationException("Custo de insumo desconhecido. Informe custo base por unidade.");
            var capacity=line.Opt("Capacidade por lote")??item.Capacity;Require(capacity>0,"Capacidade deve ser positiva.");
            var batches=decimal.Ceiling(q*loss/capacity);
            if(!item.KnownTime){line.Text("Ativas por lote");line.Text("Passivas por lote");}
            var a=(line.Opt("Ativas por lote")??item.Active)*batches;var p=(line.Opt("Passivas por lote")??item.Passive)*batches;
            var energy=line.Opt("Energia por lote")??item.Energy??throw new InvalidOperationException("Declare a estimativa de energia por lote.");
            var variable=reference*change*loss+line.Non("Variável por unidade")+energy*batches/q;
            var income=Income(price,variable,q,0,price*q*line.Pct("Deduções %")/100);
            decimal? owner=(a==0?0:a*snap.ActiveRate/100)+(p==0?0:p*snap.PassiveRate/100);
            list.Add(new(item.Name,q,income.Net,variable*q,income.Contribution,a,p,income.Contribution-owner,batches,capacity));
        }
        var fixedCosts=f.Non("Fixos do período");var invest=f.Non("Investimento inicial");var working=f.Non("Capital de giro");var net=list.Sum(x=>x.Receita);var contribution=list.Sum(x=>x.Margem);
        var days=f.Pos("Horizonte (dias)");var receipt=Math.Clamp((days-f.Non("Prazo a receber (dias)"))/days,0,1);var payment=Math.Clamp((days-f.Non("Prazo a pagar (dias)"))/days,0,1);
        decimal committed=f.S("Somar compromissos do snapshot")=="Sim"?(snap.Commitments??[]).Where(k=>DateOnly.Parse(k.Key)<=snap.Day.AddDays(checked((int)decimal.Ceiling(days)))).Sum(k=>k.Value)/100m:0;
        var result=new ScenarioResult(list,net,contribution,contribution-fixedCosts,list.All(x=>x.Econômico!=null)?list.Sum(x=>x.Econômico)-fixedCosts:null,working-invest+committed+net*receipt-(list.Sum(x=>x.Variáveis)+fixedCosts)*payment,invest,working,list.Sum(x=>x.Ativas),f.Opt("Horas disponíveis"),Ratio(fixedCosts,Ratio(contribution,net)??0),Ratio(fixedCosts+f.Non("Meta de lucro"),Ratio(contribution,net)??0),needs);
        var name=f.Text("Nome");var rev=s.Num("SELECT coalesce(max(revision),0)+1 FROM scenario WHERE name=$0",name);
        var stored=s.Add("INSERT INTO scenario(name,revision,reference,origin,snapshot,inputs,results) VALUES($0,$1,$2,$3,$4,$5,$6)",name,rev,snap.Day,origin,JsonSerializer.Serialize(snap),JsonSerializer.Serialize(new{Campos=f.ToDictionary(),Tabelas=f.Tables}),JsonSerializer.Serialize(result));
        return "Simulação "+stored+" • resultado "+Money.Format(result.Resultado);
    }
}
