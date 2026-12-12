using Xunit;
namespace Artesanal.Tests;
public partial class IntegrationTests
{
    string Remove(string view,long id=1)=>b.Remove(view,id,Guid.NewGuid().ToString());
    [Fact]public void InactiveMaterialKeepsIdentityAndCanBeReactivated(){
        Raw("Ovos","un");Remove("Insumos");Assert.Equal(0,N("SELECT active FROM material"));
        Assert.Empty(b.Db.Read(s=>Views.Fetch(s,"Insumos",s.Today,s.Today)).Rows.Cast<System.Data.DataRow>());
        Assert.Equal(1,b.Db.Read(s=>Views.Fetch(s,"Insumos",s.Today,s.Today,includeInactive:true)).Rows.Count);
        Do("Insumo",F("Editar","1","Nome","Ovos","Tipo","Embalagem","Unidade","un","Ativo","Sim"));
        Assert.Equal(1,N("SELECT id FROM material WHERE active=1"));
        Assert.Equal(1,N("SELECT count(*) FROM audit WHERE action='Inativar • Insumos' AND detail LIKE '%Ovos%'"));
    }
    [Fact]public void FailedDeleteRollsBackSupplierLinksAndRecipeContents(){
        Do("Pessoa",F("Tipo","Fornecedor","Nome","Loja"));var f=F("Nome","Farinha","Tipo","Ingrediente","Unidade","g");
        f.Tables["Fornecedores possíveis"]=[F("Fornecedor","1")];Do("Insumo",f);Buy();Product("Pão");Recipe("1");Job();
        Remove("Insumos");Assert.Throws<InvalidOperationException>(()=>Buy());Assert.Equal(1,N("SELECT count(*) FROM purchase"));Assert.Equal(1,N("SELECT count(*) FROM material_supplier"));
        Assert.Throws<InvalidOperationException>(()=>Remove("Fichas"));Assert.Equal(1,N("SELECT count(*) FROM component"));
        Remove("Ordens");Remove("Fichas");Remove("Produtos");Assert.Equal(0,N("SELECT active FROM product"));
    }
    [Fact]public void PurgeChecksStateAndPreservesReferencedHistory(){
        Raw();Assert.Throws<InvalidOperationException>(()=>b.Remove("Insumos",1,"active",true));
        Buy();Remove("Insumos");Assert.Throws<InvalidOperationException>(()=>b.Remove("Insumos",1,"used",true));
        Assert.Equal(1,N("SELECT count(*) FROM purchase"));
        Assert.Equal(1,N("SELECT count(*) FROM material"));
        Do("Cliente",F("Nome","Cliente de teste"));Remove("Clientes");
        Assert.Throws<InvalidOperationException>(()=>b.Remove("Fornecedores",1,"wrong",true));
        b.Remove("Clientes",1,"unused",true);Assert.Equal(0,N("SELECT count(*) FROM party"));
        Do("Cliente",F("Nome","Outra pessoa"));Assert.Equal(2,N("SELECT id FROM party"));
    }
    [Fact]public void PurgingAnUnusedProductRetiresItsRecipeCode(){
        Raw();Product("Teste");Recipe("1");Remove("Fichas");Remove("Produtos");
        b.Remove("Produtos",1,"purge",true);
        Product("Segundo");Recipe("2");
        Assert.Equal(2,N("SELECT code FROM recipe_identity WHERE product=2"));
    }
    [Fact]public void UnusedRegistrationTypesSupportRemoval(){
        Do("Pessoa",F("Tipo","Cliente","Nome","Cliente"));Remove("Clientes");
        Do("Pessoa",F("Tipo","Fornecedor","Nome","Loja"));Remove("Fornecedores",2);
        Do("Equipamento",F("Nome","Forno","Origem do consumo","Não informado","Critério","Por lote"));Remove("Equipamentos");
        Do("Taxas horárias",F("Hora ativa","10","Hora passiva","0","Vigência",Day));Remove("Taxas do proprietário");
        Do("Disponibilidade",F("Dia da semana","0","Início","08:00","Fim","14:00"));Remove("Disponibilidade");
        Do("Despesa recorrente",F("Descrição","Aluguel","Valor","20","Dia de vencimento","10"));Remove("Recorrências");
        foreach(var table in new[]{"party","equipment"})Assert.Equal(0,N("SELECT sum(active) FROM "+table));
        foreach(var table in new[]{"rate","availability","recurring"})Assert.Equal(0,N("SELECT count(*) FROM "+table));
    }
    [Fact]public void IncorrectPurchaseReversalVoidsBillAndPriceObservation(){
        Raw();Buy();Buy("100");Remove("Compras",2);
        Assert.Equal(20000,N("SELECT sum(value) FROM rawmove"));Assert.Equal(1,N("SELECT void FROM bill WHERE id=2"));
        Assert.Equal(1,b.Db.Read(s=>Views.Fetch(s,"Histórico de preços",new(2024,3,1),s.Today).Rows.Count));
        var purchases=b.Db.Read(s=>Views.Fetch(s,"Compras",new(2024,3,1),s.Today));Views.Totalize(purchases);
        Assert.Equal(200m,purchases.Rows[purchases.Rows.Count-1]["Aquisição"]);
        Assert.Throws<InvalidOperationException>(()=>Remove("Compras",2));Assert.Equal(0,N("SELECT sum(cash) FROM journal"));
    }
    [Fact]public void PaidOrConsumedPurchaseCannotBeRemovedSilently(){
        BaseStock("200");Assert.Throws<InvalidOperationException>(()=>Remove("Compras"));
        Remove("Extrato",N("SELECT id FROM journal WHERE kind='Liquidação'"));Finish();
        Assert.Throws<InvalidOperationException>(()=>Remove("Compras"));Assert.Equal(0,N("SELECT void FROM bill WHERE id=1"));
    }
    [Fact]public void RemovingOrderUsesItsLifecycle(){
        BaseStock();Finish();var draft=OrderInput();draft["Situação inicial"]="Orçamento";Do("Pedido",draft);Remove("Pedidos");
        Assert.Equal(0,N("SELECT count(*) FROM saleitem"));Do("Pedido",OrderInput("4","10"));Deliver("2");Remove("Pedidos",2);
        Assert.Equal(10*Rules.Scale,N("SELECT qty FROM finished"));Assert.Equal(1000,N("SELECT amount FROM bill WHERE source='Reembolso'"));
    }
    [Fact]public void GraphHistoryKeepsUnitAndPurchaseIdentityBeyondOnePage(){
        Raw();for(int i=0;i<105;i++)Buy("1",qty:"1",factor:"10",unit:"g");
        var data=b.Db.Read(s=>Views.Fetch(s,"Histórico de preços",new(2024,3,1),s.Today,limit:0));
        Assert.Equal(105,data.Rows.Count);Assert.Equal(1L,data.Rows[0]["Compra"]);Assert.Equal(105L,data.Rows[104]["Compra"]);Assert.Equal("g",data.Rows[0]["Unidade"]);
    }
}
