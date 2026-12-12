using Xunit;
using static Artesanal.Rules;
namespace Artesanal.Tests;
public partial class IntegrationTests
{
    [Fact]public void StockedIngredientTransfersLotCostAndKeepsPreviousRecipeReadable(){
        Raw();Buy();Product("Essência","Estocável","g");Recipe("1","500","500");Job("1","500");Finish("500");
        Product("Panetone");
        var recipe=F("Produto ou base","2","Rendimento","1","Capacidade da fornada","1","Estado","Ativa","Modo de preparo","Misture.\nAsse.");
        recipe.Tables["Composição"]=[F("Intermediário do estoque","1","Quantidade","20")];Do("Ficha técnica",recipe);
        var plan=b.Db.Read(s=>Business.ScaleRecipe(s,2,1));var part=Assert.Single(plan.Needs);
        Assert.Equal(1L,part.StockVersion);Assert.Equal(.4m,part.Cost);
        Job("2","1");Finish("1","2");
        Assert.Equal(480*Scale,N("SELECT qty FROM finished WHERE id=1"));
        Assert.Equal(960,N("SELECT variable FROM finished WHERE id=1"));
        Assert.Equal(40,N("SELECT variable FROM finished WHERE id=2"));
        Assert.Equal(1,N("SELECT count(*) FROM rawmove WHERE reason='Produção'"));
        Assert.Equal(2,N("SELECT consumedBy FROM finishedmove WHERE reason='Consumo intermediário'"));
        var next=Business.SavePreparation(b.Db,2,"Misture devagar.\nAsse.");
        Assert.Equal(2,next);Assert.Equal(2,N("SELECT count(*) FROM version"));
        Assert.Equal("Misture devagar.\nAsse.",b.Db.Read(s=>s.One("SELECT preparation FROM version WHERE id=$0",next).S("preparation")));
        Assert.Equal(1,N("SELECT stocked FROM component WHERE version=2"));
    }
    [Fact]public void ReservedStockCannotBeConsumedAndFailureRollsBack(){
        BaseStock();Finish();Do("Pedido",OrderInput("9"));Do("Reservar",F("Item do pedido","1","Quantidade","9"));
        Product("Produto final");var f=F("Produto ou base","2","Rendimento","1","Capacidade da fornada","1","Estado","Ativa");
        f.Tables["Composição"]=[F("Intermediário do estoque","1","Quantidade","2")];Do("Ficha técnica",f);Job("2","1");
        Assert.Throws<InvalidOperationException>(()=>Finish("1","2"));
        Assert.Equal(10*Scale,N("SELECT qty FROM finished WHERE id=1"));Assert.Equal(1,N("SELECT count(*) FROM batch"));
    }
    [Fact]public void IntermediateConsumesSoonestExpiryAndRollsBackAnExpiredRemainder(){
        Raw();Buy();Product("Essência","Estocável","g");Recipe("1","500","500");Job("1","500");Finish("500","1","2024-03-20");
        Job("1","500");Finish("500","2","2024-03-05");Product("Panetone");
        var recipe=F("Produto ou base","2","Rendimento","1","Capacidade da fornada","1","Estado","Ativa");
        recipe.Tables["Composição"]=[F("Intermediário do estoque","1","Quantidade","300")];Do("Ficha técnica",recipe);
        Job("2","1");Finish("1","3");
        Assert.Equal(500*Scale,N("SELECT qty FROM finished WHERE id=1"));Assert.Equal(200*Scale,N("SELECT qty FROM finished WHERE id=2"));
        Job("2","2");var finish=F("Ordem","4","Data","2024-03-06","Rendimento real","2","Horas ativas","1","Horas passivas","0");
        Assert.Throws<InvalidOperationException>(()=>Do("Concluir produção",finish));
        Assert.Equal(500*Scale,N("SELECT qty FROM finished WHERE id=1"));Assert.Equal(200*Scale,N("SELECT qty FROM finished WHERE id=2"));
    }
    [Fact]public void AnExistingProductMeasuredInUnitsCanContributeAPortionOfOneJar(){
        BaseStock();Finish();Product("Panetone");
        var recipe=F("Produto ou base","2","Rendimento","1","Capacidade da fornada","1","Estado","Ativa");
        recipe.Tables["Composição"]=[F("Intermediário do estoque","1","Quantidade","0,04")];Do("Ficha técnica",recipe);
        Job("2","1");Finish("1","2");
        Assert.Equal(Units(9.96m),N("SELECT qty FROM finished WHERE id=1"));
        Assert.Equal(40,N("SELECT variable FROM finished WHERE id=2"));
    }
    [Theory]
    [InlineData("Base",500,40000)]
    [InlineData("Preparação intermediária",300,66667)]
    public void GramPortionsKeepTheirEnteredWeightAcrossEdits(string source,int gramsPerUnit,long expectedUnits){
        BaseStock();Finish();Product("Panetone");
        var recipe=F("Produto ou base","2","Rendimento","1","Capacidade da fornada","1","Estado","Ativa");
        recipe.Tables["Composição"]=[F(source,"1","Quantidade","20","Gramas por unidade",gramsPerUnit.ToString())];
        Do("Ficha técnica",recipe);
        Assert.Equal(expectedUnits,N("SELECT qty FROM component WHERE version=2"));
        var edit=b.Db.Read(s=>Business.RecipeForProduct(s,2));edit["Produto ou base"]="2";
        var portion=Assert.Single(edit.Lines("Composição"));
        Assert.Equal(20m,portion.Pos("Quantidade"));Assert.Equal((decimal)gramsPerUnit,portion.Pos("Gramas por unidade"));
        edit["Modo de preparo"]="Misture a essência.";Do("Ficha técnica",edit);
        Assert.Equal(2,N("SELECT count(*) FROM version"));
        Assert.Equal(expectedUnits,N("SELECT qty FROM component WHERE version=2"));
        Job("2","1");Finish("1","2");
        if(source=="Preparação intermediária")Assert.Equal(10*Scale-expectedUnits,N("SELECT qty FROM finished WHERE id=1"));
        else Assert.Equal(4980*Scale,N("SELECT sum(qty) FROM rawlot"));
    }
    [Fact]public void EditRecipeInPlaceThenChangeStockedProductToBaseWithOpenOrders(){
        BaseStock();
        var recipe=b.Db.Read(s=>Business.RecipeForProduct(s,1));recipe["Produto ou base"]="1";
        recipe["Modo de preparo"]="Misturar.";Do("Ficha técnica",recipe);
        Assert.Equal(1,N("SELECT count(*) FROM version"));
        Do("Pedido",OrderInput("1"));
        Do("Produto",F("Editar","1","Nome","Essência","Tipo","Base","Unidade","un"));
        Assert.Equal("Base",b.Db.Read(s=>s.One("SELECT kind FROM product WHERE id=1").S("kind")));
        recipe.Lines("Composição")[0]["Quantidade"]="2500";Do("Ficha técnica",recipe);
        Assert.Equal(1,N($"SELECT count(*) FROM {Business.CurrentRecipes}"));Assert.Equal(2,N("SELECT count(*) FROM version"));
        Finish();Deliver();Assert.Equal(5000*Scale,N("SELECT sum(qty) FROM rawlot")); // Original job still uses 5000 g.
        Product("Panetone");Recipe("2","1","1",baseId:"2");
        Assert.Equal(250m,b.Db.Read(s=>Business.ScaleRecipe(s,3,1)).Needs.Single().Quantity);
        Do("Produto",F("Editar","1","Nome","Essência","Tipo","Estocável","Unidade","un"));
        var parent=b.Db.Read(s=>Business.RecipeForProduct(s,2));parent["Produto ou base"]="2";
        parent.Lines("Composição")[0]["Quantidade"]="2";Do("Ficha técnica",parent);
        Assert.Equal(500m,b.Db.Read(s=>Business.ScaleRecipe(s,3,1)).Needs.Single().Quantity);
    }
    [Fact]public void ExistingDraftsCollapseToOneCurrentSheetAndRemainEditable(){
        Raw();Product("Essência");Recipe("1");
        b.Db.Write("Preparar histórico",s=>{s.Run("UPDATE version SET state='Arquivada'; INSERT INTO version(product,revision,state,yield,capacity,note,preparation,created) SELECT product,2,'Rascunho',yield,capacity,note,'texto antigo',created FROM version WHERE id=1; INSERT INTO version(product,revision,state,yield,capacity,note,preparation,created) SELECT product,3,'Rascunho',yield,capacity,note,'texto recente',created FROM version WHERE id=1; INSERT INTO component(version,material,qty,loss,flour) SELECT 3,material,qty,loss,flour FROM component WHERE version=1");return 0;});
        Assert.Equal(3,N($"SELECT id FROM {Business.CurrentRecipes}"));Assert.Equal("texto recente",b.Db.Read(s=>Business.RecipeForProduct(s,1)).S("Modo de preparo"));
        Business.SavePreparation(b.Db,3,"corrigido");Business.SavePreparation(b.Db,3,"corrigido novamente");
        Assert.Equal(3,N("SELECT count(*) FROM version"));
        var edit=b.Db.Read(s=>Business.RecipeForProduct(s,1));edit["Produto ou base"]="1";edit["Estado"]="Ativa";edit.Lines("Composição")[0]["Quantidade"]="600";Do("Ficha técnica",edit);
        Assert.Equal(3,N("SELECT count(*) FROM version"));Assert.Equal(600*Scale,N("SELECT qty FROM component WHERE version=3"));
    }
    [Fact]public void PlanWithUnproducedEssenceThenConsumeTheFirstAvailableBatch(){
        Product("Panetone");Product("Essência","Base","g");
        var f=F("Produto ou base","1","Rendimento","1","Capacidade da fornada","1","Estado","Ativa");
        f.Tables["Composição"]=[F("Preparação intermediária","2","Quantidade","20")];Do("Ficha técnica",f);Job("1","1");
        var need=Assert.Single(b.Db.Read(s=>Business.ScaleRecipe(s,1,1)).Needs);
        Assert.Equal(2L,need.StockProduct);Assert.Null(need.Cost);Assert.Equal(20m,need.Quantity);
        Assert.Throws<InvalidOperationException>(()=>Finish("1","1"));Assert.Equal(0,N("SELECT count(*) FROM batch"));
        var circular=F("Produto ou base","2","Rendimento","500","Capacidade da fornada","500","Estado","Rascunho");
        circular.Tables["Composição"]=[F("Preparação intermediária","1","Quantidade","1")];
        Assert.Throws<InvalidOperationException>(()=>Do("Ficha técnica",circular));
        Raw();Buy();Recipe("2","500","500");Job("2","500");Finish("500","2");Finish("1","1");
        Assert.Equal(480*Scale,N("SELECT qty FROM finished WHERE product=2"));Assert.Equal(40,N("SELECT variable FROM finished WHERE product=1"));
    }
    [Fact]public void InlineDraftCanBeIncludedBeforeBuyingTheIngredients(){
        Raw();Product("Essência","Estocável","g");Product("Panetone");Recipe("1","500","500");
        b.Db.Write("Rascunho",s=>{s.Run("UPDATE version SET state='Rascunho' WHERE id=1");return 0;});
        Recipe("2","1","20",baseId:"1");Job("2","1");Assert.Throws<InvalidOperationException>(()=>Finish("1","1"));
        Assert.Equal(0,N("SELECT count(*) FROM batch"));Buy();Finish("1","1");Assert.Equal(9980*Scale,N("SELECT sum(qty) FROM rawlot"));
    }
}
