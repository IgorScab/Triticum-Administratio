namespace Artesanal;

public sealed record CalendarEntry(DateOnly Day,string Group,string Kind,string Subject,string State="",long? Amount=null,string Time="");

public static class BusinessCalendar
{
    // Source labels and group keys stay stable across interface languages.
    public static List<CalendarEntry> Month(Session s,DateOnly month)
    {
        var a=new DateOnly(month.Year,month.Month,1);
        var b=new DateOnly(month.Year,month.Month,DateTime.DaysInMonth(month.Year,month.Month));
        var entries=new List<CalendarEntry>();
        var rows=s.Rows($"""
            SELECT d,grp,kind,subject,state,amount FROM (
              SELECT o.created d,'Encomendas' grp,'Pedido' kind,'#'||o.id||coalesce(' · '||p.name,'') subject,o.status state,NULL amount FROM sale o LEFT JOIN party p ON p.id=o.customer
              UNION ALL SELECT o.promised,'Encomendas','Data prometida','#'||o.id||coalesce(' · '||p.name,''),o.status,NULL FROM sale o LEFT JOIN party p ON p.id=o.customer WHERE o.status NOT IN ('Cancelado','Devolvido','Orçamento')
              UNION ALL SELECT o.delivered,'Encomendas','Entregue','#'||o.id||coalesce(' · '||p.name,''),o.status,NULL FROM sale o LEFT JOIN party p ON p.id=o.customer
              UNION ALL SELECT j.date,'Produção','Ordem de produção','#'||j.id||' · '||p.name,j.status,NULL FROM job j JOIN version v ON v.id=j.version JOIN product p ON p.id=v.product WHERE j.status<>'Cancelada'
              UNION ALL SELECT k.day,'Produção','Concluir produção','#'||k.job||' · '||p.name,'Concluída',NULL FROM batch k JOIN job j ON j.id=k.job JOIN version v ON v.id=j.version JOIN product p ON p.id=v.product
              UNION ALL SELECT bill.due,'Financeiro',bill.kind,bill.label,CASE WHEN settled>=amount THEN 'Liquidado' ELSE 'Aberto' END,CASE WHEN settled>=amount THEN amount ELSE amount-settled END FROM bill WHERE void=0
              UNION ALL SELECT j.day,'Financeiro',j.kind,j.label||CASE WHEN j.account<>'' THEN ' · '||j.account ELSE '' END,'',CASE WHEN j.cash<>0 THEN j.cash ELSE NULL END FROM journal j WHERE j.cash<>0 OR (j.kind NOT IN ('CPV','Venda','Devolução') AND (j.gross<>0 OR j.expense<>0 OR j.variable<>0 OR j.kind IN ('Investimento','Aporte','Retirada')))
              UNION ALL SELECT c.bought,'Insumos','Compra','#'||c.id||' · '||m.name,'',c.total FROM purchase c JOIN material m ON m.id=c.material
              UNION ALL SELECT c.received,'Insumos','Recebida em','#'||c.id||' · '||m.name,'',NULL FROM purchase c JOIN material m ON m.id=c.material
              UNION ALL SELECT l.expiry,'Estoque','Validade',m.name||' · #'||l.id||' '||l.label,'',NULL FROM rawlot l JOIN material m ON m.id=l.material WHERE l.qty>0
              UNION ALL SELECT k.expiry,'Estoque','Validade',p.name||' · #'||f.id,'',NULL FROM finished f JOIN batch k ON k.id=f.batch JOIN product p ON p.id=f.product WHERE f.qty>0
              UNION ALL SELECT x.day,'Estoque',x.reason,m.name||' · #'||x.lot,'',NULL FROM rawmove x JOIN rawlot l ON l.id=x.lot JOIN material m ON m.id=l.material WHERE x.batch IS NULL AND x.reason<>'Compra'
              UNION ALL SELECT x.day,'Estoque',x.reason,p.name||' · #'||x.lot,'',NULL FROM finishedmove x JOIN finished f ON f.id=x.lot JOIN product p ON p.id=f.product WHERE x.reason NOT IN ('Produção','Venda','Devolução')
              UNION ALL SELECT acquired,'Equipamentos','Aquisição',name,'',asset FROM equipment
              UNION ALL SELECT effective,'Registros','Taxas horárias','','',NULL FROM rate
              UNION ALL SELECT local_day(at,$2),'Registros','Fechamentos',month,'',NULL FROM closing
              UNION ALL SELECT created,'Produção','Ficha técnica',p.name,v.state,NULL FROM {Business.CurrentRecipes} v JOIN product p ON p.id=v.product
              UNION ALL SELECT reference,'Simulações','Cenário',name||' · v'||revision,'',NULL FROM scenario
            ) WHERE d BETWEEN $0 AND $1
            """,a,b,s.Pref("zone","America/Sao_Paulo"));
        foreach(var r in rows)entries.Add(new(DateOnly.ParseExact(r.S("d"),"yyyy-MM-dd"),r.S("grp"),r.S("kind"),r.S("subject"),r.S("state"),r.N("amount")));

        void Intervals(string query,string kind){
            foreach(var r in s.Rows(query,a,b)){
                var start=r.S("start");var end=r.S("end");var begin=DateOnly.ParseExact(start[..10],"yyyy-MM-dd");
                var finish=DateOnly.ParseExact(end[..10],"yyyy-MM-dd");
                if(end.Substring(11,5)=="00:00" && finish>begin)finish=finish.AddDays(-1);
                for(var d=begin<a?a:begin;d<=b && d<=finish;){
                    entries.Add(new(d,"Produção",kind,r.S("subject"),Time:(d==begin?start.Substring(11,5):"00:00")+"–"+(d.ToString("yyyy-MM-dd")==end[..10]?end.Substring(11,5):"24:00")));
                    if(d==b || d==finish)break;d=d.AddDays(1);
                }
            }
        }
        Intervals("SELECT x.start,x.end,x.stage||' · OP #'||x.job||coalesce(' · '||e.name,'') subject FROM slot x JOIN job j ON j.id=x.job LEFT JOIN equipment e ON e.id=x.equipment WHERE substr(x.start,1,10)<=$1 AND substr(x.end,1,10)>=$0 AND j.status<>'Cancelada'","Etapa");
        Intervals("SELECT l.start,l.end,'OP #'||b.job subject FROM laborblock l JOIN batch b ON b.id=l.batch WHERE substr(l.start,1,10)<=$1 AND substr(l.end,1,10)>=$0","Apontamentos");
        var windows=s.Rows("SELECT * FROM availability WHERE exception IS NULL OR exception BETWEEN $0 AND $1",a,b);
        for(int n=1;n<=b.Day;n++){
            var d=new DateOnly(a.Year,a.Month,n);var explicitDay=windows.Where(w=>w.S("exception")==Rules.Iso(d)).ToList();
            foreach(var w in explicitDay.Count>0?explicitDay:windows.Where(w=>w["exception"]==null && w.I("weekday")==(int)d.DayOfWeek))
                entries.Add(new(d,"Produção","Disponibilidade","",w.S("start")==w.S("end")?"Indisponível":"Disponível",Time:w.S("start")+"–"+w.S("end")));
        }
        var today=s.Today;
        foreach(var r in s.Rows("SELECT r.* FROM recurring r WHERE NOT EXISTS(SELECT 1 FROM recurrence i WHERE i.instance=r.id AND i.month=$0)",Rules.Iso(a)[..7])){
            var due=new DateOnly(a.Year,a.Month,Math.Min((int)r.I("day"),b.Day));
            if(due>=today)entries.Add(new(due,"Financeiro","Despesa recorrente",r.S("label"),"Previsto",r.I("amount")));
        }
        return entries.OrderBy(e=>e.Day).ThenBy(e=>e.Time).ThenBy(e=>e.Group).ThenBy(e=>e.Subject).ToList();
    }
}
