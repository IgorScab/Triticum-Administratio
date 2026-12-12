using Xunit;
using static Artesanal.Rules;
namespace Artesanal.Tests;
public class DomainTests
{
    [Fact]public void ReferenceCases(){Assert.Equal(4m,20m*200/1000);var income=Income(30,12,24,200);Assert.Equal((720m,432m,232m),income);Assert.Equal(86.4m,Ratio(income.Contribution,5));Assert.Equal(12,BreakEven(200,18));Assert.Null(BreakEven(200,0));Assert.Null(TargetPrice(10,90,10));}
    [Theory][InlineData("1,005",101)][InlineData("-1,005",-101)][InlineData("0,0049",0)]
    public void MonetaryRounding(string input,long expected)=>Assert.Equal(expected,Cents(decimal.Parse(input,Br)));
    [Fact]public void UnitsAndExhaustion(){Assert.Equal(5000,ConvertUnit(5,"kg","g"));Assert.Equal(500,ConvertUnit(.5m,"L","ml"));Assert.Throws<InvalidOperationException>(()=>ConvertUnit(1,"ml","g"));Assert.Equal(2.5m,ConvertUnit(2,"ml","g",1.25m));Assert.Equal(4000,Portion(10000,4,10));Assert.Equal(6000,10000-Portion(10000,4,10));Assert.Throws<InvalidOperationException>(()=>WithLoss(1,100));Assert.Throws<InvalidOperationException>(()=>Units(.0000001m));}
}
