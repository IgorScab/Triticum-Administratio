using System.IO;
using System.Text.Json;
namespace Artesanal.Desktop;
public sealed record Form(string[] fields,string note,string[] grids);
public sealed record Catalog(Dictionary<string,Form> forms,Dictionary<string,string> tables,Dictionary<string,string[][]> pages)
{
    public static Catalog Load(){using var stream=typeof(Catalog).Assembly.GetManifestResourceStream("Desktop.forms.json")??typeof(Catalog).Assembly.GetManifestResourceStream(typeof(Catalog).Assembly.GetManifestResourceNames().Single(n=>n.EndsWith("forms.json")))!;return JsonSerializer.Deserialize<Catalog>(stream)!;}
}
public sealed record Pick(long? Id,string Label,decimal? Balance=null,decimal? UnitPrice=null,string Unit="",long? RecipeId=null,decimal? GramsPerUnit=null){public override string ToString()=>Label;}
public static class Lookups
{
    static readonly Dictionary<string,string> Sql=new(){
        ["allCustomers"]="SELECT id,name label FROM party WHERE kind='Cliente'",
        ["allSuppliers"]="SELECT id,name label FROM party WHERE kind='Fornecedor'",
        ["party"]="SELECT id,name||' • '||kind label FROM party",["supplier"]="SELECT id,name label FROM party WHERE kind='Fornecedor' AND active=1",["customer"]="SELECT id,name label FROM party WHERE kind='Cliente' AND active=1",
        ["material"]="SELECT id,name label FROM material",["raw"]="SELECT id,name||' ('||unit||')' label,unit FROM material WHERE active=1",["product"]="SELECT id,name label FROM product",["catalog"]="SELECT id,name label,unit FROM product WHERE active=1",["final"]="SELECT id,name label,price,unit FROM product WHERE active=1 AND kind<>'Base'",
        ["rawlot"]="SELECT l.id,m.name||' • '||l.label||' • #'||l.id label,m.unit FROM rawlot l JOIN material m ON m.id=l.material",
        ["finished"]="SELECT f.id,p.name||' • lote '||f.id label,p.unit FROM finished f JOIN product p ON p.id=f.product WHERE f.qty>0",
        ["version"] =$"SELECT v.id,p.name label,p.unit FROM {Business.CurrentRecipes} v JOIN product p ON p.id=v.product",
        ["base"] =$"SELECT v.id,p.name label,p.unit,p.weight FROM {Business.CurrentRecipes} v JOIN product p ON p.id=v.product WHERE v.state<>'Arquivada' AND p.active=1",
        ["stockRecipe"]=$"SELECT p.id,p.name||' ('||p.unit||')' label,p.unit,p.weight,v.id recipe FROM product p LEFT JOIN {Business.CurrentRecipes} v ON v.product=p.id WHERE p.active=1",
        ["activeRecipe"]=$"SELECT v.id,p.name label,p.unit FROM {Business.CurrentRecipes} v JOIN product p ON p.id=v.product WHERE v.state='Ativa' AND p.active=1",
        ["equip"]="SELECT id,name label FROM equipment WHERE active=1",["allEquipment"]="SELECT id,name label FROM equipment",["fixed"]="SELECT id,label||' • #'||id label FROM journal WHERE kind='Despesa fixa'",["recurrence"]="SELECT id,label FROM recurring",
        ["openOrder"]="SELECT id,'Pedido '||id||' • '||status label FROM sale WHERE status IN ('Confirmado','Em produção','Pronto')",["pendingOrder"]="SELECT id,'Pedido '||id||' • '||status label FROM sale WHERE status IN ('Orçamento','Confirmado','Em produção','Pronto')",["pendingReturn"]="SELECT id,'Pedido '||id||' • '||status label FROM sale WHERE status NOT IN ('Cancelado','Devolvido')",
        ["openJob"]="SELECT j.id,'OP '||j.id||' • '||p.name label,p.unit FROM job j JOIN version v ON v.id=j.version JOIN product p ON p.id=v.product WHERE j.status NOT IN ('Concluída','Cancelada')",
        ["orderItem"]="SELECT i.id,'Pedido '||i.sale||' • '||p.name||' • item '||i.id label,p.unit FROM saleitem i JOIN product p ON p.id=i.product JOIN sale o ON o.id=i.sale WHERE o.status IN ('Confirmado','Em produção','Pronto')",
        ["payable"]="SELECT id,label||' • #'||id label FROM bill WHERE kind='Pagar'",
        ["bill"]="SELECT id,kind||' • '||label||' • #'||id label,amount-settled remaining FROM bill WHERE void=0 AND settled<amount",["paid"]="SELECT j.id,j.label||' • #'||j.id label FROM journal j JOIN bill b ON b.id=j.bill WHERE j.kind='Liquidação' AND b.void=0 AND NOT EXISTS(SELECT 1 FROM journal k WHERE k.kind='Estorno de liquidação' AND k.category=cast(j.id as text))",
        ["posting"]="SELECT j.id,j.label||' • #'||j.id label FROM journal j JOIN bill b ON b.id=j.bill WHERE b.void=0 AND b.settled=0 AND j.kind IN ('Despesa fixa','Despesa variável','Extraordinária','Mão de obra paga','Aporte','Retirada','Investimento','Outras receitas') AND j.equipment IS NULL",["attachment"]="SELECT a.journal id,j.label||' • '||a.name label FROM attachment a JOIN journal j ON j.id=a.journal",["scenario"]="SELECT id,name||' • v'||revision label FROM scenario"};
    public static List<Pick> Get(Session s,string key)=>s.Rows("SELECT * FROM ("+Sql[key]+") ORDER BY label").Select(r=>r.ContainsKey("remaining")?new Pick(r.I("id"),r.S("label")+" • "+Money.Format(r.I("remaining")/100m),r.I("remaining")/100m):new Pick(r.I("id"),r.S("label"),Unit:r.TryGetValue("unit",out var u)?u?.ToString()??"":"",GramsPerUnit:r.TryGetValue("weight",out var weight) && weight!=null?r.D("weight"):null,RecipeId:r.ContainsKey("recipe")?r.N("recipe"):null,UnitPrice:r.TryGetValue("price",out var price) && price!=null?Convert.ToInt64(price)/100m:null)).Prepend(new Pick(null,Locale.T("— Selecionar —"))).ToList();
}
