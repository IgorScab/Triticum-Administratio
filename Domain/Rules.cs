using System.Globalization;

namespace Artesanal;

public static class Rules
{
    public static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    public const long Scale = 1_000_000;
    public static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    public static long Cents(decimal value) => checked((long)decimal.Round(value * 100, 0, MidpointRounding.AwayFromZero));
    public static long Units(decimal value)
    {
        Require(value >= 0 && value == decimal.Round(value, 6), "Use uma quantidade positiva ou zero, com até seis casas decimais.");
        return checked((long)(value * Scale));
    }
    public static decimal Qty(long value) => value / (decimal)Scale;
    public static long Portion(long amount, long taken, long balance)
    {
        Require(taken >= 0 && taken <= balance && balance > 0, "Quantidade incompatível com o saldo.");
        return checked((long)decimal.Round((decimal)amount * taken / balance, 0, MidpointRounding.AwayFromZero));
    }
    public static decimal WithLoss(decimal net, decimal loss)
    {
        Require(net > 0 && loss >= 0 && loss < 100, "Informe quantidade positiva e perda entre 0% e menos de 100%.");
        return net / (1 - loss / 100);
    }
    public static decimal ConvertUnit(decimal amount, string from, string to, decimal? density = null)
    {
        Require(amount > 0, "Quantidade deve ser positiva.");
        if (from == "kg") { amount *= 1000; from = "g"; }
        if (from == "L") { amount *= 1000; from = "ml"; }
        if (from == to) return amount;
        Require(density > 0 && ((from == "ml" && to == "g") || (from == "g" && to == "ml")), "Conversão incompatível. Para massa e volume informe a densidade em g/ml.");
        return from == "ml" ? amount * density!.Value : amount / density!.Value;
    }
    public static (decimal Net, decimal Contribution, decimal Result) Income(decimal price, decimal cost, decimal quantity, decimal fixedExpenses, decimal deductions = 0)
    {
        var net = price * quantity - deductions;
        var contribution = net - cost * quantity;
        return (net, contribution, contribution - fixedExpenses);
    }
    public static decimal? Ratio(decimal n, decimal d) => d > 0 ? n / d : null;
    public static decimal? BreakEven(decimal fixedExpenses, decimal unitMargin) => unitMargin > 0 ? decimal.Ceiling(fixedExpenses / unitMargin) : null;
    public static decimal? TargetPrice(decimal cost, decimal margin, decimal deductionPercent) => Ratio(cost, 1 - (margin + deductionPercent)/100);
    public static string Currency(long cents) => Money.Format(cents/100m);
    public static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed record Component(long? Material, long? BaseVersion, decimal Amount, decimal Loss = 0, bool Flour = false);
public sealed record Stage(string Name, int Active, int Passive, long? Resource, decimal? Temperature, string Notes, int? After = null);
public sealed record OrderItem(long Product, decimal Quantity, decimal Price, decimal Discount = 0);
public sealed record Need(long Material, string Name, string Unit, decimal Quantity, decimal? Cost, decimal? BakersPercent,long? StockVersion=null,long? StockProduct=null);
public sealed record Plan(decimal Demand, decimal Planned, int Batches, IReadOnlyList<Need> Needs, decimal? MaterialsCost);
public sealed record ScenarioLine(long Version, decimal Volume, decimal Price, decimal CostChange, decimal Loss, decimal ActiveHours, decimal PassiveHours, decimal Variable, decimal? Capacity);
