using static Artesanal.Rules;
namespace Artesanal;

public sealed partial class Business
{
    static string DirectSale(Session s,Input f){
        f["Situação inicial"]="Confirmado";f["Data prometida"]=f.Text("Data");var msg=Order(s,f);var id=s.Num("SELECT max(id) FROM sale");
        Deliver(s,new Input{["Pedido"]=id.ToString(),["Data"]=f.Text("Data")});return msg+" • entregue";
    }
    static string Order(Session s,Input f)
    {
        var day=MovementDay(s,f);var items=f.Lines("Itens");Require(items.Count>0,"Adicione um item ao pedido.");
        var customer=f.Ref("Cliente");if(customer!=null)s.One("SELECT id FROM party WHERE id=$0 AND kind='Cliente' AND active=1",customer);
        var discount=Cents(f.Non("Desconto geral"));var status=f.Choice("Situação inicial","Confirmado","Orçamento");
        var id=s.Add("INSERT INTO sale(customer,created,promised,method,note,status,delivery,fee,tax,discount) VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9)",customer,day,f.Date("Data prometida"),f.S("Modalidade"),f.S("Observações"),status,Cents(f.Non("Custo de entrega")),f.Pct("Taxa %"),f.Pct("Tributo %"),discount);
        long total=0;
        foreach(var line in items){
            var p=s.One("SELECT * FROM product WHERE id=$0 AND active=1 AND kind<>'Base'",line.Id("Produto"));var q=line.Pos("Quantidade");
            Require(p.S("unit")!="un"||q==decimal.Truncate(q),"Quantidade de peças deve ser inteira.");
            var price=line.Opt("Preço unitário") is decimal manual?Cents(manual):p.N("price")??throw new InvalidOperationException("Informe o preço de venda.");
            var gross=Cents(price/100m*q);var off=checked(Cents(gross/100m*line.Pct("Desconto %")/100)+Cents(line.Non("Desconto em R$")));
            Require(off<=gross,"Desconto do item excede o valor bruto.");
            s.Run("INSERT INTO saleitem(sale,product,qty,price,discount) VALUES($0,$1,$2,$3,$4)",id,p.I("id"),Units(q),price,off);total=checked(total+gross-off);
        }
        Require(discount<=total,"Desconto geral excede o valor dos itens.");
        if(status=="Confirmado"){
            long bill=Account(s,"Receber","Pedido","Pedido "+id,total-discount,f.OptionalDate("Vencimento financeiro")??f.Date("Data prometida"),sale:id);
            long deposit=Cents(f.Non("Sinal"));if(deposit>0)Pay(s,bill,deposit,day,f.Text("Conta"),f.Text("Meio"));
        }else Require(f.Non("Sinal")==0,"Confirme o orçamento antes de receber o sinal.");
        return "Pedido "+id;
    }
    static string OrderStatus(Session s,Input f)
    {
        var id=f.Id("Pedido");var order=s.One("SELECT * FROM sale WHERE id=$0",id);var next=f.Choice("Situação","Confirmado","Em produção","Pronto");var old=order.S("status");
        Require((old,next) is ("Orçamento","Confirmado") or ("Confirmado","Em produção") or ("Confirmado","Pronto") or ("Em produção","Pronto"),"Transição de pedido inválida.");
        if(old=="Orçamento"){
            var value=s.Rows("SELECT * FROM saleitem WHERE sale=$0",id).Sum(l=>Cents(l.I("price")/100m*Qty(l.I("qty")))-l.I("discount"))-order.I("discount");
            Account(s,"Receber","Pedido","Pedido "+id,value,DateOnly.Parse(order.S("promised")),sale:id);
        }
        if(next=="Pronto"){
            foreach(var item in s.Rows("SELECT * FROM saleitem WHERE sale=$0 ORDER BY id",id))
                PrepareItem(s,item,s.Today);
        }
        s.Run("UPDATE sale SET status=$0 WHERE id=$1",next,id);return Result(id);
    }
    static long Held(Session s,long item)=>s.Num("SELECT coalesce(sum(qty),0) FROM reservation WHERE item=$0 AND status='Ativa'",item);
    static long Free(Session s,long lot)=>s.Num("SELECT f.qty-coalesce((SELECT sum(qty) FROM reservation WHERE lot=f.id AND status='Ativa'),0) FROM finished f WHERE f.id=$0",lot);
    static void Hold(Session s,long item,long lot,long qty)
    {
        Require(qty>0 && Free(s,lot)>=qty,"Quantidade disponível insuficiente.");
        s.Run("INSERT INTO reservation(item,lot,qty,status) VALUES($0,$1,$2,'Ativa')",item,lot,qty);
    }
    static void Allocate(Session s,Row item,long qty,DateOnly day,long? chosen=null)
    {
        Require(s.One("SELECT unit FROM product WHERE id=$0",item.I("product")).S("unit")!="un" || qty%Scale==0,"Reserva de peças exige quantidade inteira.");
        Require(qty>0 && qty<=item.I("qty")-Held(s,item.I("id")),"Quantidade excede o saldo do item.");
        foreach(var lot in s.Rows("SELECT f.id FROM finished f JOIN batch b ON b.id=f.batch WHERE f.product=$0 AND f.qty>0 AND b.day<=$1 AND (b.expiry IS NULL OR b.expiry>=$1) AND ($2 IS NULL OR f.id=$2) ORDER BY b.expiry IS NULL,b.expiry,f.id",item.I("product"),day,chosen)){
            var take=Math.Min(qty,Free(s,lot.I("id")));if(take>0){Hold(s,item.I("id"),lot.I("id"),take);qty-=take;}if(qty==0)break;
        }
        if(qty>0){
            var product=s.One("SELECT name,unit FROM product WHERE id=$0",item.I("product"));
            var shortfall=Qty(qty).ToString("0.######",Br);
            throw new InvalidOperationException($"{product.S("name")} • faltam {shortfall} {product.S("unit")} em lotes disponíveis em {day:dd/MM/yyyy}. Confira Estoque → Lotes acabados e as reservas. Se já produziu, registre a conclusão em Produção → Concluir produção.");
        }
    }
    public static string DeliveryStock(Session s,long order,DateOnly day)
    {
        var rows=s.Rows("""
            WITH demand AS (
                SELECT product,sum(qty) needed FROM saleitem WHERE sale=$0 GROUP BY product
            ), held AS (
                SELECT r.lot,sum(r.qty) total,sum(CASE WHEN i.sale=$0 THEN r.qty ELSE 0 END) own
                FROM reservation r JOIN saleitem i ON i.id=r.item WHERE r.status='Ativa' GROUP BY r.lot
            ), stock AS (
                SELECT f.product,sum(f.qty-coalesce(h.total,0)) free,sum(coalesce(h.own,0)) own
                FROM finished f JOIN batch b ON b.id=f.batch LEFT JOIN held h ON h.lot=f.id
                WHERE b.day<=$1 AND (b.expiry IS NULL OR b.expiry>=$1) GROUP BY f.product
            )
            SELECT p.name,p.unit,d.needed,coalesce(v.free,0) free,coalesce(v.own,0) own
            FROM demand d JOIN product p ON p.id=d.product LEFT JOIN stock v ON v.product=d.product ORDER BY p.name
            """,order,day);
        return string.Join(Environment.NewLine,rows.Select(r=>{
            string Format(long quantity)=>Qty(quantity).ToString("0.######",Br)+" "+r.S("unit");
            var missing=Math.Max(0,r.I("needed")-r.I("own")-r.I("free"));
            return $"{r.S("name")} • pedido {Format(r.I("needed"))} • reservado para este pedido {Format(r.I("own"))} • livre {Format(r.I("free"))} • falta {Format(missing)}";
        }));
    }
    static void PrepareItem(Session s,Row item,DateOnly day)
    {
        // Reuse this item's own reservations, replacing any lot ineligible on the chosen day.
        s.Run("""
            UPDATE reservation SET status='Liberada' WHERE item=$0 AND status='Ativa' AND lot IN
            (SELECT f.id FROM finished f JOIN batch b ON b.id=f.batch WHERE b.day>$1 OR b.expiry<$1)
            """,item.I("id"),day);
        var pending=item.I("qty")-Held(s,item.I("id"));
        if(pending>0)Allocate(s,item,pending,day);
    }
    static string Reserve(Session s,Input f)
    {
        var item=s.One("SELECT i.* FROM saleitem i JOIN sale o ON o.id=i.sale WHERE i.id=$0 AND o.status IN ('Confirmado','Em produção','Pronto')",f.Id("Item do pedido"));
        if(f.S("Ação")=="Liberar reservas"){s.Run("UPDATE reservation SET status='Liberada' WHERE item=$0 AND status='Ativa'",item.I("id"));return Result(item.I("id"));}
        Allocate(s,item,Units(f.Pos("Quantidade")),s.Today,f.Ref("Lote acabado"));return Result(item.I("id"));
    }
    static (long Variable,long Fixed,long? Owner,long Time) TakeFinished(Session s,Row lot,long qty,DateOnly day,string reason,long? item=null,long? consumedBy=null)
    {
        Require(s.Num("SELECT count(*) FROM finishedmove WHERE lot=$0 AND day>$1",lot.I("id"),day)==0,"Há movimentação posterior no lote.");
        var physical=lot.I("qty");long v=Portion(lot.I("variable"),qty,physical), fixedCost=Portion(lot.I("fixed"),qty,physical),t=Portion(lot.I("activeTime"),qty,physical);
        long? owner=lot.N("owner") is long o?Portion(o,qty,physical):null;
        s.Run("UPDATE finished SET qty=qty-$0,variable=variable-$1,fixed=fixed-$2,owner=owner-$3,activeTime=activeTime-$4 WHERE id=$5",qty,v,fixedCost,owner,t,lot.I("id"));
        s.Run("INSERT INTO finishedmove(lot,item,day,reason,qty,variable,fixed,owner,activeTime,event,consumedBy) VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10)",lot.I("id"),item,day,reason,-qty,-v,-fixedCost,-owner,-t,s.Event,consumedBy);
        return(v,fixedCost,owner,t);
    }
    static long NetBeforeGeneralDiscount(IEnumerable<Row> items) =>
        items.Sum(line=>Cents(line.I("price")/100m*Qty(line.I("qty")))-line.I("discount"));

    static (long Taxes,long Fees) Charges(Row order,long face) =>
        (Cents(face/100m*order.D("tax")/100),checked(order.I("delivery")+Cents(face/100m*order.D("fee")/100)));

    public static (string CustomerDue,long Charges) DeliveryTerms(Session s,long id)
    {
        var order=s.One("SELECT * FROM sale WHERE id=$0",id);
        var bill=s.Rows("SELECT due FROM bill WHERE sale=$0 AND source='Pedido' AND kind='Receber' AND void=0",id).FirstOrDefault();
        var net=NetBeforeGeneralDiscount(s.Rows("SELECT price,qty,discount FROM saleitem WHERE sale=$0",id));
        var (taxes,fees)=Charges(order,net-order.I("discount"));
        return (bill?.S("due")??"",checked(taxes+fees));
    }
    static string Deliver(Session s,Input f)
    {
        var id=f.Id("Pedido");var day=MovementDay(s,f);var order=s.One("SELECT * FROM sale WHERE id=$0 AND status IN ('Confirmado','Em produção','Pronto')",id);Require(string.CompareOrdinal(order.S("created"),Iso(day))<=0,"Entrega anterior ao pedido.");
        var items=s.Rows("SELECT * FROM saleitem WHERE sale=$0 ORDER BY id",id);
        var net=NetBeforeGeneralDiscount(items);
        long general=order.I("discount"),face=net-general;
        var (taxes,fees)=Charges(order,face);
        if(taxes+fees>0)Account(s,"Pagar","Encargos da venda","Encargos e entrega do pedido "+id,checked(taxes+fees),f.OptionalDate("Vencimento dos encargos")??f.OptionalDate("Vencimento financeiro")??day,sale:id);
        long remainingQty=items.Sum(l=>l.I("qty"));
        foreach(var item in items){
            var qty=item.I("qty");PrepareItem(s,item,day);
            var gross=Cents(item.I("price")/100m*Qty(qty));var baseNet=gross-item.I("discount");long off=net>0?Portion(general,baseNet,net):0;
            long lineTax=net>0?Portion(taxes,baseNet,net):0;long lineFee=net>0?Portion(fees,baseNet,net):Portion(fees,qty,remainingQty);
            general-=off;taxes-=lineTax;fees-=lineFee;net-=baseNet;remainingQty-=qty;
            Entry(s,day,"Venda","Pedido "+id,gross:gross,deduct:item.I("discount")+off+lineTax,variable:lineFee,product:item.I("product"),sale:id,category:"Venda");
            foreach(var h in s.Rows("SELECT * FROM reservation WHERE item=$0 AND status='Ativa'",item.I("id"))){
                var lot=s.One("SELECT f.*,b.expiry,b.day FROM finished f JOIN batch b ON b.id=f.batch WHERE f.id=$0",h.I("lot"));
                Require(string.CompareOrdinal(lot.S("day"),Iso(day))<=0 && (lot["expiry"]==null || string.CompareOrdinal(lot.S("expiry"),Iso(day))>=0),"Lote reservado vencido ou posterior à entrega. Libere a reserva e escolha outro lote.");
                var c=TakeFinished(s,lot,h.I("qty"),day,"Venda",item.I("id"));
                Entry(s,day,"CPV","Baixa do lote "+lot.I("id"),variable:c.Variable,absorbed:c.Fixed,owner:c.Owner,time:c.Time,product:item.I("product"),batch:lot.I("batch"),sale:id);
                s.Run("UPDATE reservation SET status='Entregue' WHERE id=$0",h.I("id"));
            }
        }
        s.Run("UPDATE sale SET status='Entregue',delivered=$0 WHERE id=$1",day,id);return Result(id);
    }
    static string Cancel(Session s,Input f)
    {
        var id=f.Id("Pedido");var day=MovementDay(s,f);var reason=f.Text("Motivo");var o=s.One("SELECT * FROM sale WHERE id=$0 AND status NOT IN ('Cancelado','Devolvido')",id);
        Require(string.CompareOrdinal(o.S("created"),Iso(day))<=0 && (o["delivered"]==null || string.CompareOrdinal(o.S("delivered"),Iso(day))<=0),"Data anterior à operação original.");
        Require(s.Num("SELECT count(*) FROM journal WHERE sale=$0 AND day>$1",id,day)==0,"Há lançamentos posteriores à data do cancelamento.");
        if(o.S("status")=="Entregue"){
            foreach(var m in s.Rows("SELECT m.* FROM finishedmove m JOIN saleitem i ON i.id=m.item WHERE i.sale=$0 AND m.reason='Venda'",id)){
                s.Run("UPDATE finished SET qty=qty-$0,variable=variable-$1,fixed=fixed-$2,owner=owner-$3,activeTime=activeTime-$4 WHERE id=$5",m.I("qty"),m.I("variable"),m.I("fixed"),m.N("owner"),m.I("activeTime"),m.I("lot"));
                s.Run("INSERT INTO finishedmove(lot,item,day,reason,qty,variable,fixed,owner,activeTime,event) VALUES($0,$1,$2,'Devolução',$3,$4,$5,$6,$7,$8)",m.I("lot"),m.I("item"),day,-m.I("qty"),-m.I("variable"),-m.I("fixed"),-m.N("owner"),-m.I("activeTime"),s.Event);
            }
            foreach(var j in s.Rows("SELECT * FROM journal WHERE sale=$0 AND kind IN ('Venda','CPV')",id))
                Entry(s,day,"Devolução",reason,-j.I("gross"),-j.I("deduct"),-j.I("variable"),-j.I("absorbed"),owner:-j.N("owner"),time:-j.I("activeTime"),product:j.N("product"),batch:j.N("batch"),sale:id);
            // Fees and delivery already paid remain a real cost unless recovered separately.
            var paidFees=s.Num("SELECT coalesce(sum(settled),0) FROM bill WHERE sale=$0 AND source='Encargos da venda'",id);
            if(paidFees>0)Entry(s,day,"Encargos retidos",reason,expense:paidFees,sale:id);
        }
        var deposit=s.Num("SELECT coalesce(sum(settled),0) FROM bill WHERE sale=$0 AND source='Pedido'",id);
        s.Run("UPDATE bill SET void=1 WHERE sale=$0",id);
        if(deposit>0)Account(s,"Pagar","Reembolso","Reembolsar pedido "+id,deposit,day,sale:id);
        s.Run("UPDATE reservation SET status='Cancelada' WHERE item IN (SELECT id FROM saleitem WHERE sale=$0) AND status='Ativa'",id);
        s.Run("UPDATE sale SET status=$0,note=note||' • '||$1 WHERE id=$2",o.S("status")=="Entregue"?"Devolvido":"Cancelado",reason,id);return Result(id);
    }
    static string FinishedAdjustment(Session s,Input f)
    {
        var lot=s.One("SELECT * FROM finished WHERE id=$0",f.Id("Lote acabado"));var qty=Units(f.Pos("Quantidade"));Require(s.One("SELECT unit FROM product WHERE id=$0",lot.I("product")).S("unit")!="un" || qty%Scale==0,"Peças exigem quantidade inteira.");
        if(f.S("Tipo")=="Ajuste de entrada"){
            var entered=MovementDay(s,f);var note=f.Text("Motivo");f.Text("Custo do ajuste");var value=Cents(f.Non("Custo do ajuste"));
            Require(s.Num("SELECT count(*) FROM finishedmove WHERE lot=$0 AND day>$1",lot.I("id"),entered)==0,"Há movimento posterior no lote.");
            s.Run("UPDATE finished SET qty=qty+$0,variable=variable+$1 WHERE id=$2",qty,value,lot.I("id"));
            s.Run("INSERT INTO finishedmove(lot,day,reason,qty,variable,fixed,activeTime,event) VALUES($0,$1,$2,$3,$4,0,0,$5)",lot.I("id"),entered,"Ajuste de entrada • "+note,qty,value,s.Event);
            Entry(s,entered,"Ajuste de entrada",note,expense:-value,product:lot.I("product"),batch:lot.I("batch"));return Result(lot.I("id"));
        }
        Require(qty<=Free(s,lot.I("id")),"Quantidade reservada ou saldo insuficiente.");
        var day=MovementDay(s,f);var reason=f.Choice("Tipo","Descarte","Perda","Consumo interno","Ajuste de saída")+" • "+f.Text("Motivo");
        var cost=TakeFinished(s,lot,qty,day,reason);Entry(s,day,"Baixa de produto",reason,expense:checked(cost.Variable+cost.Fixed),product:lot.I("product"),batch:lot.I("batch"));return Result(lot.I("id"));
    }
}
