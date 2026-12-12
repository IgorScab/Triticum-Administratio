using System.Data;
using static Artesanal.Rules;
namespace Artesanal;

public static class PerformanceReports
{
    public static DataTable Inventory(Session s,DateOnly a,DateOnly b)
    {
        var t=new DataTable("Conciliação de estoques");
        t.Columns.Add("Estoque");foreach(var c in new[]{"Abertura","Entradas","Saídas","Encerramento","Diferença"})t.Columns.Add(c,typeof(decimal)).ExtendedProperties["format"]="C2";
        t.Columns.Add("Giro a custo",typeof(decimal));
        foreach(var (name,source,value) in new[]{("Insumos","rawmove","value"),("Produtos acabados","finishedmove","(variable+fixed)")}){
            var r=s.One($"SELECT sum(CASE WHEN day<$0 THEN {value} ELSE 0 END) opening,sum(CASE WHEN day BETWEEN $0 AND $1 AND {value}>0 THEN {value} ELSE 0 END) incoming,sum(CASE WHEN day BETWEEN $0 AND $1 AND {value}<0 THEN -{value} ELSE 0 END) outgoing,sum({value}) closing FROM {source} WHERE day<=$1",a,b);
            decimal open=r.I("opening")/100m,inc=r.I("incoming")/100m,spent=r.I("outgoing")/100m,close=r.I("closing")/100m;
            long usage=name=="Insumos"?-s.Num("SELECT sum(value) FROM rawmove WHERE reason='Produção' AND day BETWEEN $0 AND $1",a,b):-s.Num("SELECT sum(variable+fixed) FROM finishedmove WHERE reason IN ('Venda','Devolução') AND day BETWEEN $0 AND $1",a,b);
            t.Rows.Add(name,open,inc,spent,close,open+inc-spent-close,Ratio(usage/100m,(open+close)/2));
        }return t;
    }
    public static DataTable BatchMargins(Session s,DateOnly a,DateOnly b,long? product)
    {
        var t=new DataTable("Margem por lote");t.Columns.Add("Lote",typeof(long));t.Columns.Add("Produto");
        foreach(var c in new[]{"Receita líquida atribuída","Variável vendido","Despesas de venda","Contribuição","Ativas vendidas h","Contribuição por hora","Fixo vendido","Resultado atribuído","Custo absorvido por unidade produzida"})t.Columns.Add(c,typeof(decimal));
        var sales=s.Rows("SELECT j.sale,j.product,sum(j.gross-j.deduct) net,sum(j.variable) fees FROM journal j WHERE j.day BETWEEN $0 AND $1 AND j.batch IS NULL AND j.product IS NOT NULL AND j.sale IS NOT NULL AND j.kind IN ('Venda','Devolução') AND ($2 IS NULL OR j.product=$2) GROUP BY j.sale,j.product",a,b,product);
        var result=new Dictionary<long,(string Name,long Net,long Fee,long Variable,long Fixed,long Active,decimal Cost)>();
        foreach(var sale in sales){
            var moves=s.Rows("SELECT f.batch,p.name,-sum(m.qty) q,-sum(m.variable) v,-sum(m.fixed) f,-sum(m.activeTime) h,b.variable+b.fixed cost,b.produced FROM finishedmove m JOIN saleitem i ON i.id=m.item JOIN finished f ON f.id=m.lot JOIN product p ON p.id=f.product JOIN batch b ON b.id=f.batch WHERE i.sale=$0 AND f.product=$1 AND m.day BETWEEN $2 AND $3 AND m.reason IN ('Venda','Devolução') GROUP BY f.batch ORDER BY f.batch",sale.I("sale"),sale.I("product"),a,b);
            long qty=moves.Sum(m=>Math.Abs(m.I("q"))),net=sale.I("net"),fee=sale.I("fees");
            foreach(var m in moves){var q=Math.Abs(m.I("q"));if(q==0)continue;var n=Portion(net,q,qty);var f=Portion(fee,q,qty);net-=n;fee-=f;qty-=q;
                var id=m.I("batch");var old=result.GetValueOrDefault(id);result[id]=(m.S("name"),old.Net+n,old.Fee+f,old.Variable+m.I("v"),old.Fixed+m.I("f"),old.Active+m.I("h"),m.I("cost")/100m/Qty(m.I("produced")));}
        }
        foreach(var (id,r) in result){var mc=(r.Net-r.Fee-r.Variable)/100m;t.Rows.Add(id,r.Name,r.Net/100m,r.Variable/100m,r.Fee/100m,mc,Qty(r.Active),Ratio(mc,Qty(r.Active)),r.Fixed/100m,mc-r.Fixed/100m,r.Cost);}return t;
    }
    public static DataTable ResourceMargin(Session s,DateOnly a,DateOnly b,long? product)
    {
        var report=new DataTable("Contribuição por recurso");report.Columns.Add("Lote",typeof(long));report.Columns.Add("Produto");report.Columns.Add("Recurso");
        report.Columns.Add("Contribuição do lote",typeof(decimal));report.Columns.Add("Horas planejadas atribuídas",typeof(decimal));report.Columns.Add("Contribuição por hora de recurso",typeof(decimal));
        foreach(DataRow lot in BatchMargins(s,a,b,product).Rows){
            var id=(long)lot["Lote"];var qty=s.One("SELECT b.produced,-sum(m.qty) sold FROM batch b JOIN finished f ON f.batch=b.id JOIN finishedmove m ON m.lot=f.id WHERE b.id=$0 AND m.day BETWEEN $1 AND $2 AND m.reason IN ('Venda','Devolução') GROUP BY b.id",id,a,b);
            var slots=s.Rows("SELECT e.name,x.start,x.end FROM slot x JOIN equipment e ON x.equipment=e.id JOIN batch b ON b.job=x.job WHERE b.id=$0 ORDER BY x.start",id);
            foreach(var resource in slots.GroupBy(x=>x.S("name"))){
                var hours=resource.Sum(x=>(DateTime.Parse(x.S("end"))-DateTime.Parse(x.S("start"))).Ticks/(decimal)TimeSpan.TicksPerHour)*qty.I("sold")/qty.I("produced");
                var margin=(decimal)lot["Contribuição"];report.Rows.Add(id,lot["Produto"],resource.Key,margin,hours,Ratio(margin,hours));
            }
        }return report;
    }
    public static DataTable Resources(Session s,DateOnly a,DateOnly b)
    {
        var t=new DataTable("Uso de recursos");t.Columns.Add("Equipamento");t.Columns.Add("Etapas agendadas",typeof(int));t.Columns.Add("Horas ocupadas",typeof(decimal));t.Columns.Add("Carga × horas",typeof(decimal));t.Columns.Add("Capacidade",typeof(decimal));t.Columns.Add("Utilização nas janelas %",typeof(decimal));
        var rules=s.Rows("SELECT * FROM availability");decimal available=0;for(var day=a;day<=b;day=day.AddDays(1)){
            var windows=rules.Where(w=>w.S("exception")==Iso(day)).ToList();if(windows.Count==0)windows=rules.Where(w=>w["exception"]==null && w.I("weekday")==(int)day.DayOfWeek).ToList();
            // Weekends without explicit hours may host jobs, but do not define measured capacity.
            if(windows.Count==0 && day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday){available=-1;break;}
            available+=windows.Sum(w=>(TimeOnly.Parse(w.S("end")).Ticks-TimeOnly.Parse(w.S("start")).Ticks)/(decimal)TimeSpan.TicksPerHour);
        }
        foreach(var e in s.Rows("SELECT * FROM equipment ORDER BY name")){
            var slots=s.Rows("SELECT x.* FROM slot x JOIN job j ON x.job=j.id WHERE x.equipment=$0 AND substr(x.start,1,10) BETWEEN $1 AND $2 AND j.status<>'Cancelada'",e.I("id"),a,b);
            decimal occupied=0,load=0;DateTime? last=null;
            foreach(var x in slots.OrderBy(x=>x.S("start"))){var start=DateTime.Parse(x.S("start"));var end=DateTime.Parse(x.S("end"));load+=x.D("load")*(end-start).Ticks/TimeSpan.TicksPerHour;
                var effective=last>start?last.Value:start;if(end>effective)occupied+=(end-effective).Ticks/(decimal)TimeSpan.TicksPerHour;if(last==null||end>last)last=end;}
            var capacity=e["capacity"]==null?(decimal?)null:e.D("capacity");t.Rows.Add(e.S("name"),slots.Count,occupied,load,capacity,capacity==null||available<=0?null:Ratio(load*100,capacity.Value*available));
        }return t;
    }
}
