using System.Globalization;

namespace Artesanal;

public static class Money
{
    public static CultureInfo Region { get; private set; } = Rules.Br;
    public static string Symbol => Region.NumberFormat.CurrencySymbol;
    public static void SetRegion(string region) => Region = CultureInfo.GetCultureInfo(region);
    public static bool TryParse(string input,out decimal value)
    {
        value=0;var format=Region.NumberFormat;
        var groups=format.NumberGroupSizes;
        int first=groups.Length==0?3:groups[0], next=groups.Length>1?groups[1]:first;
        string group=System.Text.RegularExpressions.Regex.Escape(format.NumberGroupSeparator), point=System.Text.RegularExpressions.Regex.Escape(format.NumberDecimalSeparator);
        string grouped=$@"\d{{1,{next}}}(?:{group}\d{{{next}}})*{group}\d{{{first}}}";
        string pattern=$@"^[+-]?(?:\d+|{grouped})(?:{point}\d+)?$";
        return System.Text.RegularExpressions.Regex.IsMatch(input,pattern) && decimal.TryParse(input,NumberStyles.Number,Region,out value);
    }
    public static string Format(decimal value) => value.ToString(value == decimal.Truncate(value) ? "C" : "C2", Region);
    public static string Label(string label) => label.Replace("R$", Symbol, StringComparison.Ordinal);
}
