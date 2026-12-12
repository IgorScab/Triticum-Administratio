using Xunit;

namespace Artesanal.Tests;
public partial class IntegrationTests
{
    [Fact] public void SavedRecipeUsesRegisteredRatesEvenWhenOriginIsUnspecified()
    {
        Raw();Product("Pão");
        Do("Equipamento",F("Nome","Forno","Origem do consumo","Não informado","Critério","Por hora","Consumo","3","Tarifa","0,80"));
        Do("Equipamento",F("Nome","Misturador","Origem do consumo","Não informado","Critério","Por lote","Consumo","0,5"));
        var recipe=F("Produto ou base","1","Rendimento","12","Capacidade da fornada","6","Estado","Ativa");
        recipe.Tables["Composição"]=[F("Insumo","1","Quantidade","100")];
        recipe.Tables["Etapas"]=[F("Etapa","Misturar","Equipamento","2"),F("Etapa","Assar","Equipamento","1","Ativo (min)","5","Passivo (min)","25")];
        Do("Ficha técnica",recipe);
        RecipeEstimate Read()=>b.Db.Read(s=>Business.Estimate(s,1,12));
        var partial=Read();
        Assert.Null(partial.Energy);Assert.Equal(2.40m,partial.Subtotal);
        Assert.Contains(partial.Details,x=>x.Equipment=="Misturador" && x.Missing=="Tarifa");
        Do("Equipamento",F("Editar","2","Nome","Misturador","Origem do consumo","Não informado","Critério","Por lote","Consumo","0,5","Tarifa","1,20"));
        Assert.Equal(3.60m,Read().Energy);
        Assert.Null(b.Db.Read(s=>Business.ScaleRecipe(s,1,12)).MaterialsCost);
        Product("Pão com base");Recipe("2","12","12",baseId:"1");
        var nested=b.Db.Read(s=>Business.Estimate(s,2,12));
        Assert.Equal(3.60m,nested.Subtotal);Assert.Null(nested.Energy);
        Assert.Contains(nested.Details,x=>x.Recipe=="Pão com base" && x.Missing=="Etapas");
    }
}
