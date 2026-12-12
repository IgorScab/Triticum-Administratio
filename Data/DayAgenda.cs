using static Artesanal.Rules;
namespace Artesanal;

public sealed record DayTask(DateOnly Date,string Kind,string Code,string Subject,string Detail,string State);
public static class DayAgenda
{
    public static List<DayTask> Read(Session s,DateOnly date){
        var rows=s.Rows("""
            SELECT j.date day,'Produção' kind,j.id,'OP' prefix,p.name subject,j.planned qty,p.unit,NULL cents,j.status state FROM job j
            JOIN version v ON v.id=j.version JOIN product p ON p.id=v.product WHERE j.date<=$0 AND j.status NOT IN ('Concluída','Cancelada')
            UNION ALL SELECT o.promised,'Entrega',o.id,'PD',coalesce(c.name,'Cliente avulso'),NULL,
            (SELECT group_concat(item,' · ') FROM (SELECT p.name||' × '||rtrim(rtrim(printf('%.6f',i.qty/1000000.0),'0'),'.')||' '||p.unit item FROM saleitem i JOIN product p ON p.id=i.product WHERE i.sale=o.id ORDER BY i.id)),
            NULL,o.status FROM sale o LEFT JOIN party c ON c.id=o.customer WHERE o.promised<=$0 AND o.status IN ('Confirmado','Em produção','Pronto')
            UNION ALL SELECT due,kind,id,'TI',label,NULL,'',amount-settled,'Aberto' FROM bill WHERE due<=$0 AND settled<amount AND void=0
            ORDER BY day,kind,id
            """,date);
        return rows.Select(r=>{
            string code=PublicCodes.Format(r.S("prefix"),r.I("id"));var kind=r.S("kind");
            string detail=r.N("cents") is long cents?Currency(cents):r.N("qty") is long q?Qty(q).ToString("0.######",Br)+" "+r.S("unit"):r.S("unit");
            return new DayTask(DateOnly.ParseExact(r.S("day"),"yyyy-MM-dd"),kind,code,r.S("subject"),detail,r.S("state"));
        }).ToList();
    }
}
