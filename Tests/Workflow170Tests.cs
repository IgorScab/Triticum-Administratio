using System.Data;
using Xunit;

namespace Artesanal.Tests;

public partial class IntegrationTests
{
    [Fact]
    public void FirstSaleFromTheGuideShowsRealCashAndExcludesTransfers()
    {
        Raw(); Raw("Ovo","un");
        Buy(total:"8",paid:"8",factor:"1");
        Buy(total:"10",paid:"10",mat:"2",factor:"10",unit:"un");
        Do("Produto",F("Nome","Massa fresca","Tipo","Estocável","Unidade","un","Preço manual","12","Categoria","Massas"));
        var recipe=F("Produto ou base","1","Rendimento","10","Capacidade da fornada","10","Estado","Ativa");
        recipe.Tables["Composição"]=[F("Insumo","1","Quantidade","1000"),F("Insumo","2","Quantidade","10")];
        Do("Ficha técnica",recipe);Job();Finish();
        var order=OrderInput("4");order.Tables["Itens"][0].Remove("Preço unitário");Do("Pedido",order);
        Do("Situação do pedido",F("Pedido","1","Situação","Pronto"));Deliver();
        Do("Liquidar conta",F("Título","3","Data",Day,"Valor","48","Conta","Caixa","Meio","PIX"));
        Do("Transferência",F("Data",Day,"Valor","5","Origem","Caixa","Destino","Banco"));
        var metrics=b.Db.Read(s=>Views.Metrics(s,DateOnly.Parse(Day),DateOnly.Parse(Day))).Rows.Cast<DataRow>().ToDictionary(r=>r["Indicador"].ToString()!);
        Assert.Equal(48m,metrics["Entradas de caixa"]["Valor"]);Assert.Equal(18m,metrics["Saídas de caixa"]["Valor"]);
        Assert.Equal(30m,metrics["Variação de caixa"]["Valor"]);Assert.Equal(30m,metrics["Saldo de caixa"]["Valor"]);
        Assert.Equal(6*Rules.Scale,N("SELECT qty FROM finished"));Assert.Equal(1,N("SELECT count(*) FROM preference WHERE value='Massas'"));
    }

    [Theory]
    [InlineData("pt-BR","1.234,56",true)]
    [InlineData("en-US","1,234.56",true)]
    [InlineData("hi-IN","1,23,456.78",true)]
    [InlineData("en-US","29,50",false)]
    public void MonetaryInputUsesTheExplicitRegion(string region,string text,bool valid)
    {
        try{Money.SetRegion(region);Assert.Equal(valid,Money.TryParse(text,out var amount));
            if(valid)Assert.Equal(region=="hi-IN"?123456.78m:1234.56m,amount);
        }finally{Money.SetRegion("pt-BR");}
    }
}
