using static Artesanal.Rules;
using System.Text.RegularExpressions;
namespace Artesanal;

public sealed partial class Business
{
    static void Pay(Session s,long id,long amount,DateOnly day,string account,string method)
    {
        var bill=s.One("SELECT * FROM bill WHERE id=$0 AND void=0",id);
        Require(amount>0 && amount<=bill.I("amount")-bill.I("settled"),"Pagamento precisa ser positivo e caber no saldo em aberto.");
        var origin=s.Rows("SELECT received d FROM purchase WHERE id=$0 UNION ALL SELECT created FROM sale WHERE id=$1 UNION ALL SELECT day FROM batch WHERE id=$2",bill.N("purchase"),bill.N("sale"),bill.N("batch"));
        Require(origin.All(x=>string.CompareOrdinal(x.S("d"),Iso(day))<=0),"Liquidação anterior à origem.");
        s.Run("UPDATE bill SET settled=settled+$0 WHERE id=$1",amount,id);
        Entry(s,day,"Liquidação",method+" • "+bill.S("label"),cash:bill.S("kind")=="Pagar"?-amount:amount,account:account,bill:id,sale:bill.N("sale"));
    }
    static string RenamePayable(Session s,Input f){
        var id=f.Id("Título");var name=f.Text("Novo nome");
        var before=s.One("SELECT label FROM bill WHERE id=$0 AND kind='Pagar'",id).S("label");
        s.Run("UPDATE bill SET label=$0 WHERE id=$1",name,id);
        return $"Título #{id} • {before} → {name}";
    }
    static string Settle(Session s,Input f){var id=f.Id("Título");Pay(s,id,Cents(f.Pos("Valor")),MovementDay(s,f),f.Text("Conta"),f.Text("Meio"));return Result(id);}
    static string ReversePayment(Session s,Input f)
    {
        var id=f.Id("Liquidação");var j=s.One("SELECT j.* FROM journal j JOIN bill b ON b.id=j.bill WHERE j.id=$0 AND j.kind='Liquidação' AND b.void=0",id);
        var day=MovementDay(s,f);Require(string.CompareOrdinal(j.S("day"),Iso(day))<=0,"Estorno anterior à liquidação.");
        Require(s.Num("SELECT count(*) FROM journal WHERE kind='Estorno de liquidação' AND category=$0",id.ToString())==0,"Liquidação já estornada.");
        s.Run("UPDATE bill SET settled=settled-$0 WHERE id=$1",Math.Abs(j.I("cash")),j.I("bill"));
        Entry(s,day,"Estorno de liquidação",f.Text("Motivo"),cash:-j.I("cash"),bill:j.I("bill"),account:j.S("account"),category:id.ToString(),sale:j.N("sale"));return Result(id);
    }
    static string Posting(Session s,Input f)
    {
        var day=MovementDay(s,f);var kind=f.Choice("Tipo","Despesa fixa","Despesa variável","Extraordinária","Mão de obra paga","Aporte","Retirada","Investimento","Outras receitas");
        var label=f.Text("Descrição");var amount=Cents(f.Pos("Valor"));var expense=kind is "Despesa fixa" or "Extraordinária" or "Mão de obra paga"?amount:0;
        bool income=kind is "Aporte" or "Outras receitas";var bill=Account(s,income?"Receber":"Pagar",kind,label,amount,f.Date("Vencimento financeiro"));
        var id=Entry(s,day,kind,label,gross:kind=="Outras receitas"?amount:0,variable:kind=="Despesa variável"?amount:0,expense:expense,category:f.S("Categoria"),bill:bill);
        Attach(s,id,f);var paid=Cents(f.Non("Liquidado agora"));if(paid>0)Pay(s,bill,paid,day,f.Text("Conta"),f.Text("Meio"));return Result(id);
    }
    static string ReversePosting(Session s,Input f)
    {
        var id=f.Id("Lançamento");var j=s.One("SELECT j.* FROM journal j JOIN bill b ON b.id=j.bill WHERE j.id=$0 AND b.void=0 AND b.settled=0 AND j.kind IN ('Despesa fixa','Despesa variável','Extraordinária','Mão de obra paga','Aporte','Retirada','Investimento','Outras receitas') AND j.equipment IS NULL",id);
        Require(s.Num("SELECT count(*) FROM allocation WHERE source=$0",id)==0,"O lançamento já foi apropriado em produção.");
        var day=MovementDay(s,f);Require(string.CompareOrdinal(j.S("day"),Iso(day))<=0,"Estorno anterior ao lançamento.");
        s.Run("UPDATE bill SET void=1 WHERE id=$0",j.I("bill"));Entry(s,day,"Estorno de lançamento",f.Text("Motivo"),gross:-j.I("gross"),variable:-j.I("variable"),expense:-j.I("expense"),bill:j.I("bill"),category:"Origem "+id);return Result(id);
    }
    static string Transfer(Session s,Input f)
    {
        var a=f.Text("Origem");var b=f.Text("Destino");Require(!a.Equals(b,StringComparison.OrdinalIgnoreCase),"Escolha contas diferentes.");
        var d=MovementDay(s,f);var n=Cents(f.Pos("Valor"));Entry(s,d,"Transferência","Para "+b,cash:-n,account:a);Entry(s,d,"Transferência","De "+a,cash:n,account:b);return Result(s.Event);
    }
    static string Equipment(Session s,Input f)
    {
        var asset=f.Opt("Valor do ativo");var residual=f.Non("Residual");var life=f.Int("Vida útil (meses)");var date=f.OptionalDate("Aquisição");
        if(asset!=null)Require(residual<=asset && date!=null,"Informe data de aquisição e residual até o valor do ativo.");
        var id=f.Ref("Editar");
        if(id!=null && s.Num("SELECT count(*) FROM journal WHERE equipment=$0",id)>0){
            var old=s.One("SELECT * FROM equipment WHERE id=$0",id);
            Require(asset!=null && old.N("asset")==Cents(asset.Value) && old.I("residual")==Cents(residual) && old.I("life")==life && old.S("acquired")==date?.ToString("yyyy-MM-dd"),"O ativo possui histórico financeiro. Preserve as bases de depreciação.");
        }
        var key=Save(s,"equipment",id,new(){["active"]=f.S("Ativo","Sim")=="Sim"?1:0,["name"]=f.Text("Nome"),["category"]=f.S("Categoria"),["model"]=f.S("Modelo"),["capacity"]=f.Opt("Capacidade"),["tariff"]=f.Opt("Tarifa"),["consumption"]=f.Opt("Consumo"),["quality"]=f.Choice("Origem do consumo","Não informado","Estimado","Medido"),["costUnit"]=f.Choice("Critério","Por hora","Por lote"),["acquired"]=date,["asset"]=asset is decimal v?Cents(v):null,["residual"]=Cents(residual),["life"]=life,["note"]=f.S("Observações")});
        if(f.S("Unidade de capacidade") is {Length:>0} unit){
            var prior=s.Pref("capacity-unit:"+key,"");
            Require(prior=="" || prior==unit || s.Num("SELECT count(*) FROM slot WHERE equipment=$0",key)==0,"A unidade de capacidade já está em uso nos agendamentos.");
            s.Run("INSERT OR REPLACE INTO preference(key,value) VALUES($0,$1)","capacity-unit:"+key,unit);
        }
        if(f.S("Gerar investimento")=="Sim"){Require(id==null && asset>0 && date<=s.Today,"Registre investimento apenas ao cadastrar um novo ativo adquirido.");long bill=Account(s,"Pagar","Investimento",f.Text("Nome"),Cents(asset!.Value),date!.Value);Entry(s,date.Value,"Investimento",f.Text("Nome"),bill:bill,equipment:key);}
        return Result(key);
    }
    static string Depreciate(Session s,Input f)
    {
        var day=MovementDay(s,f);var e=s.One("SELECT * FROM equipment WHERE id=$0 AND active=1 AND asset IS NOT NULL AND life>0 AND acquired<=$1",f.Id("Equipamento"),day);
        var baseAmount=e.I("asset")-e.I("residual");var used=s.Num("SELECT coalesce(sum(expense),0) FROM journal WHERE equipment=$0 AND kind='Depreciação'",e.I("id"));
        var count=s.Num("SELECT count(*) FROM journal WHERE equipment=$0 AND kind='Depreciação'",e.I("id"));
        Require(count<e.I("life") && used<baseAmount,"Base depreciável esgotada.");
        var amount=Portion(baseAmount-used,1,e.I("life")-count);return Result(Entry(s,day,"Depreciação",e.S("name"),expense:amount,equipment:e.I("id")));
    }
    static string Recurring(Session s,Input f){int d=f.Int("Dia de vencimento");Require(d is >=1 and <=31,"Dia inválido.");return Result(s.Add("INSERT INTO recurring(label,category,amount,day) VALUES($0,$1,$2,$3)",f.Text("Descrição"),f.S("Categoria"),Cents(f.Pos("Valor")),d));}
    static string GenerateRecurring(Session s,Input f)
    {
        var d=MovementDay(s,f);var r=s.One("SELECT * FROM recurring WHERE id=$0",f.Id("Recorrência"));var due=new DateOnly(d.Year,d.Month,Math.Min((int)r.I("day"),DateTime.DaysInMonth(d.Year,d.Month)));
        var bill=Account(s,"Pagar","Recorrência",r.S("label"),r.I("amount"),due);
        s.Run("INSERT INTO recurrence(instance,month,bill) VALUES($0,$1,$2)",r.I("id"),Iso(d)[..7],bill);
        Entry(s,d,"Despesa fixa",r.S("label"),expense:r.I("amount"),category:r.S("category"),bill:bill);return Result(bill);
    }
    static string Close(Session s,Input f){var month=Iso(f.Date("Mês"))[..7];Require(string.CompareOrdinal(month,Iso(s.Today)[..7])<0,"Feche somente meses encerrados.");s.Run("INSERT INTO closing(month,at) VALUES($0,$1)",month,DateTimeOffset.UtcNow.ToString("O"));return month;}
    static string Reopen(Session s,Input f){var month=Iso(f.Date("Mês"))[..7];var reason=f.Text("Motivo");s.One("SELECT * FROM closing WHERE month=$0",month);s.Run("DELETE FROM closing WHERE month=$0",month);return month+" • "+reason;}
    static string Preferences(Session s,Input f)
    {
        string hex=f.Text("Destaque HEX");Require(Regex.IsMatch(hex,"^#[0-9a-fA-F]{6}$"),"Use a cor no formato #RRGGBB.");
        TimeZoneInfo.FindSystemTimeZoneById(f.Text("Fuso horário"));
        var retention=f.Int("Backups mantidos");Require(retention>0,"Mantenha ao menos uma cópia.");
        var prefs=new Dictionary<string,string>{["name"]=f.Text("Nome do negócio"),["theme"]=f.Choice("Tema","Claro","Escuro"),["accent"]=hex,["zone"]=f.Text("Fuso horário"),["near"]=f.Int("Dias de alerta").ToString(),["freezer"]=f.S("Capacidade do freezer"),["backupDays"]=f.Int("Intervalo de backup").ToString(),["retention"]=retention.ToString(),["separator"]=f.Choice("Separador CSV",";",",","|")};
        f.Opt("Capacidade do freezer");foreach(var (key,value) in prefs)s.Run("INSERT INTO preference(key,value) VALUES($0,$1) ON CONFLICT(key) DO UPDATE SET value=excluded.value",key,value);return "Preferências salvas";
    }
}
