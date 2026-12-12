using Xunit;

namespace Artesanal.Tests;

public partial class IntegrationTests
{
    [Fact]
    public void HeaderSortSpansPagesAndRestoresQueryOrder()
    {
        b.Db.Write("amostra", s=>{
            for(int i=1;i<=105;i++)
                s.Run("INSERT INTO material(name,kind,unit,category,location,minimum) VALUES($0,'Ingrediente','g','','',0)",$"Item {106-i:000}");
            return 0;
        });
        long First(string? sort,bool descending=false,int page=0)=>b.Db.Read(s=>
            Convert.ToInt64(Views.Fetch(s,"Insumos",s.Today,s.Today,page:page,sort:sort,descending:descending).Rows[0]["Código"]));
        Assert.Equal(105,First(null));Assert.Equal(1,First("Código"));Assert.Equal(101,First("Código",page:1));
        Assert.Equal(105,First("Código",true));Assert.Equal(105,First(null));
    }

    [Fact]
    public void AuditCombinesLocalDatesExactActionAndAccentInsensitiveText()
    {
        b.Db.Write("amostra",s=>{
            s.Run("INSERT INTO audit(token,at,actor,action,detail) VALUES ('t1','2024-03-04T01:00:00.0000000+00:00','José','Pedido','Pão'),('t2','2024-03-04T02:00:00.0000000+00:00','José','Cancelar ou devolver • Pedidos','Pão'),('t3','2024-03-04T04:00:00.0000000+00:00','José','Pedido','Pão')");
            return 0;
        });
        var day=new DateOnly(2024,3,3);
        var result=b.Db.Read(s=>Views.Fetch(s,"Auditoria",day,day,search:" PAO ",operation:"Pedido"));
        Assert.Single(result.Rows.Cast<System.Data.DataRow>());Assert.Equal("José",result.Rows[0]["Operador"]);
        Assert.Equal(2,b.Db.Read(s=>Views.Fetch(s,"Auditoria",day,day,search:"jose").Rows.Count));
    }

    [Fact]
    public void RenamingAnExistingPayableKeepsItsPartialSettlementAndLinks()
    {
        Raw();Buy(paid:"40");
        Do("Renomear conta a pagar",F("Título","1","Novo nome","Farinha • novembro"));
        var bill=b.Db.Read(s=>s.One("SELECT * FROM bill WHERE id=1"));
        Assert.Equal("Farinha • novembro",bill.S("label"));Assert.Equal(1,bill.I("purchase"));
        Assert.Equal(16000,bill.I("amount")-bill.I("settled"));
    }

    [Fact]
    public void ReadyReservesOnlyMissingUnitsAndDeliveryUsesOwnReservation()
    {
        BaseStock();Finish();Do("Pedido",OrderInput("6"));Do("Pedido",OrderInput("5"));
        Do("Reservar",F("Item do pedido","1","Quantidade","2"));
        Do("Situação do pedido",F("Pedido","1","Situação","Pronto"));
        Assert.Equal(6*Rules.Scale,N("SELECT sum(qty) FROM reservation WHERE item=1 AND status='Ativa'"));
        Assert.Contains("faltam 1 un",Assert.Throws<InvalidOperationException>(()=>Do("Situação do pedido",F("Pedido","2","Situação","Pronto"))).Message);
        Assert.Equal(0,N("SELECT count(*) FROM reservation WHERE item=2"));
        Assert.Contains("falta 0 un",b.Db.Read(s=>Business.DeliveryStock(s,1,s.Today)));
        Deliver();Assert.Equal(4*Rules.Scale,N("SELECT qty FROM finished"));
    }

    [Fact]
    public void LegacyReadyOrderReplacesExpiredReservationFromValidStock()
    {
        BaseStock();Finish(expiry:"2024-03-04");Do("Pedido",OrderInput("4"));
        b.Db.Write("situação antiga",s=>{
            s.Run("UPDATE sale SET status='Pronto' WHERE id=1");
            s.Run("INSERT INTO reservation(item,lot,qty,status) VALUES(1,1,$0,'Ativa')",4*Rules.Scale);
            return 0;
        });
        Assert.Contains("faltam 4 un",Assert.Throws<InvalidOperationException>(()=>Deliver(day:"2024-03-05")).Message);
        Assert.Equal(1,N("SELECT count(*) FROM reservation WHERE status='Ativa'"));
        Job();Finish(job:"2",expiry:"2024-03-20");
        Deliver(day:"2024-03-05");Assert.Equal(1,N("SELECT count(*) FROM reservation WHERE lot=2 AND status='Entregue'"));
        Assert.Equal(10*Rules.Scale,N("SELECT qty FROM finished WHERE id=1"));
    }
}
