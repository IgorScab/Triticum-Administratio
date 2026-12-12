using System.Security.Cryptography;
using Xunit;

namespace Artesanal.Tests;

public partial class IntegrationTests
{
    [Fact]
    public void DeliveryShowsCustomerDueAndPostsFeesToSeparateDate(){
        BaseStock();Finish();
        var input=OrderInput("4");input["Vencimento financeiro"]="2024-03-14";input["Taxa %"]="2";input["Custo de entrega"]="5";
        Do("Pedido",input);var terms=b.Db.Read(s=>Business.DeliveryTerms(s,1));
        Assert.Equal("2024-03-14",terms.CustomerDue);Assert.Equal(740,terms.Charges);
        Do("Entregar",F("Pedido","1","Data",Day,"Vencimento dos encargos","2024-04-01"));
        var entries=b.Db.Read(s=>BusinessCalendar.Month(s,new DateOnly(2024,3,1)));
        Assert.Contains(entries,e=>e.Kind=="Receber" && e.Day.Day==14 && e.Amount==12000);
        Assert.Contains(entries,e=>e.Kind=="Entregue" && e.Day.Day==3);
        Assert.Contains(entries,e=>e.Kind=="Ordem de produção" && e.Day.Day==3);
        var april=b.Db.Read(s=>BusinessCalendar.Month(s,new DateOnly(2024,4,1)));
        Assert.Contains(april,e=>e.Kind=="Pagar" && e.Day.Day==1 && e.Amount==740);
    }
    [Fact]
    public void StockOnlyDatabaseRequiresCurrencyConfirmationAndBackupRestoresOriginal(){
        var backups=new Backups(b.Db);backups.ChangeCurrency("fr-FR",false);
        Raw();backups.ChangeCurrency("de-DE",false);
        var prior=Path.Combine(root,"historico.ga");backups.Create(prior);var hash=SHA256.HashData(File.ReadAllBytes(prior));
        Assert.Throws<InvalidOperationException>(()=>backups.ChangeCurrency("en-US",false));
        Assert.Equal(1,N("SELECT count(*) FROM material"));
        Assert.Equal("de-DE",b.Db.Read(s=>s.Pref("currencyRegion","")));
        backups.ChangeCurrency("en-US",true);
        Assert.False(b.Db.Read(Backups.HasBusinessData));Assert.Equal("en-US",b.Db.Read(s=>s.Pref("currencyRegion","")));
        Assert.Equal(hash,SHA256.HashData(File.ReadAllBytes(prior)));
        string snapshot=Directory.GetFiles(backups.Folder,"antes-moeda-*.ga").Single();
        backups.Restore(snapshot,backups.Inspect(snapshot).Sha256);
        Assert.Equal(1,N("SELECT count(*) FROM material"));Assert.Equal("de-DE",b.Db.Read(s=>s.Pref("currencyRegion","")));
    }
    [Fact]
    public void MismatchedRecipesUseExplicitEquivalenceInEitherDirection(){
        Assert.Null(RecipeEquivalence.Between("un","un"));
        var relation=RecipeEquivalence.Between("g","un")!;
        Assert.Equal("un",relation.Single);Assert.Equal(2,relation.ConvertDemand(100,"g",50));
        Assert.Equal(100,relation.ConvertDemand(2,"un",50));
        Assert.Equal(120,RecipeEquivalence.Between("ml","g")!.ConvertDemand(100,"ml",1.2m));
        Assert.Throws<InvalidOperationException>(()=>relation.ConvertDemand(1,"g",0));
    }
    [Fact]
    public void CalendarForecastEndsWhenMonthlyBillIsGenerated(){
        var today=b.Db.Read(s=>s.Today);
        var next=new DateOnly(today.Year,today.Month,1).AddMonths(1);
        Do("Despesa recorrente",F("Descrição","Aluguel QA","Categoria","Loja","Valor","15","Dia de vencimento","31"));
        var forecast=b.Db.Read(s=>BusinessCalendar.Month(s,next));
        Assert.Contains(forecast,e=>e.Subject=="Aluguel QA" && e.State=="Previsto" && e.Day.Day==DateTime.DaysInMonth(next.Year,next.Month));
        b.Db.Write("amostra",s=>{long bill=s.Add("INSERT INTO bill(kind,source,label,amount,due) VALUES('Pagar','Recorrência','Aluguel QA',1500,$0)",next);
            s.Run("INSERT INTO recurrence(instance,month,bill) VALUES(1,$0,$1)",Rules.Iso(next)[..7],bill);return bill;});
        var after=b.Db.Read(s=>BusinessCalendar.Month(s,next)).Where(e=>e.Subject=="Aluguel QA").ToList();
        Assert.Single(after);Assert.Equal("Pagar",after[0].Kind);
    }
}
