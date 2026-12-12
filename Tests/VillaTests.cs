using Xunit;
namespace Artesanal.Tests;
public partial class IntegrationTests
{
    [Fact] public void PastedOrdersAreAtomicAndRetriesCannotDuplicateTheBatch(){
        Product("Pão");
        var lines=VillaBatch.Parse("# pedidos\r\npedido criar -p \"Pão integral\" -q 1\r\npedido criar -p PR001 --quantidade=2\n");
        Assert.Equal(2,lines.Count);Assert.Equal(2,lines[0].Number);Assert.Equal("Pão integral",lines[0].Options[0].Value);
        VillaOperation Resolve(Session s,VillaLine line)=>new("Pedido",OrderInput(line.Options[1].Value),"Pão");
        var preview=VillaBatch.Run(b.Db,lines,Resolve,"villa-test");
        Assert.Equal(0,N("SELECT count(*) FROM sale"));
        var bad=VillaBatch.Parse("pedido criar -p PR001 -q 1\npedido criar -p PR001 -q -2");
        Assert.Contains("Linha 2",Assert.Throws<InvalidOperationException>(()=>VillaBatch.Run(b.Db,bad,Resolve,"villa-bad",preview)).Message);
        Assert.Equal(0,N("SELECT count(*) FROM bill"));
        VillaBatch.Run(b.Db,lines,Resolve,"villa-test",preview);
        Assert.Equal(2,N("SELECT count(*) FROM sale"));Assert.Equal(2,N("SELECT count(*) FROM bill"));
        Assert.Throws<InvalidOperationException>(()=>VillaBatch.Run(b.Db,lines,Resolve,"villa-test",preview));
        Assert.Equal(2,N("SELECT count(*) FROM audit WHERE action='Pedido'"));
        Assert.Throws<InvalidOperationException>(()=>VillaBatch.Parse("pedido criar -p \"incompleto"));
    }
    [Theory]
    [InlineData("cliente -nome   Paulo Pereira Pinto   -contato (27) 09123-4567","Paulo Pereira Pinto","(27) 09123-4567")]
    [InlineData("cliente --nome=\"Paulo Pereira Pinto\" --contato=\"(27) 09123-4567\"","Paulo Pereira Pinto","(27) 09123-4567")]
    [InlineData("cliente -nome Ana-Maria D'Ávila -contato   27  09123-4567  ","Ana-Maria D'Ávila","27  09123-4567")]
    [InlineData("cliente -nome \"Casa - Azul\" -contato -2","Casa - Azul","-2")]
    public void OptionBoundariesPreserveWholeValues(string input,string name,string contact){
        var line=Assert.Single(VillaBatch.Parse(input));
        Assert.Equal(name,line.Options[0].Value);Assert.Equal(contact,line.Options[1].Value);
        Assert.Throws<InvalidOperationException>(()=>VillaBatch.Parse("cliente -nome -contato 123"));
    }
    [Fact] public void PublicRecipeCodeSurvivesRevisionsAndNumericCodesGrow(){
        Raw();Product("Bolo");Recipe("1");Job();var edit=b.Db.Read(s=>Business.RecipeForProduct(s,1));
        edit["Produto ou base"]="1";edit.Lines("Composição")[0]["Quantidade"]="4000";Do("Ficha técnica",edit);
        var view=b.Db.Read(s=>Views.Fetch(s,"Fichas",s.Today,s.Today,search:"FT001"));
        Assert.Equal(1L,Assert.Single(view.Rows.Cast<System.Data.DataRow>())["Ficha"]);
        Assert.Equal(2L,((Dictionary<long,long>)view.ExtendedProperties["versions"]!)[1]);
        Assert.Equal("PR123456",PublicCodes.Display("Produtos","Código",123456));Assert.Equal("IN001",PublicCodes.Display("Insumos","Código",1));
        Assert.Single(b.Db.Read(s=>Views.Fetch(s,"Insumos",s.Today,s.Today,search:"IN001")).Rows.Cast<System.Data.DataRow>());
    }
    [Fact] public void DayAgendaShowsDueWorkAndDropsDeliveredAndPaidItems(){
        BaseStock();Do("Pedido",OrderInput());
        var day=DateOnly.Parse(Day);
        var due=b.Db.Read(s=>DayAgenda.Read(s,day));
        Assert.Contains(due,t=>t.Code=="OP001");Assert.Contains(due,t=>t.Code=="PD001");
        Assert.Contains(due,t=>t.Kind=="Receber" && t.Code.StartsWith("TI"));
        Finish();Deliver();
        var after=b.Db.Read(s=>DayAgenda.Read(s,day));
        Assert.DoesNotContain(after,t=>t.Kind is "Produção" or "Entrega");
        var bill=N("SELECT id FROM bill WHERE sale=1 AND kind='Receber'");
        Do("Liquidar conta",F("Título",bill.ToString(),"Data",Day,"Valor","120","Conta","Caixa","Meio","PIX"));
        Assert.DoesNotContain(b.Db.Read(s=>DayAgenda.Read(s,day)),t=>t.Code==PublicCodes.Format("TI",bill));
    }
}
