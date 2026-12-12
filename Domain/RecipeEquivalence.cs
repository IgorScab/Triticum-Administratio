namespace Artesanal;

public sealed record RecipeEquivalence(string Single,string Measured)
{
    public static RecipeEquivalence? Between(string first,string second)
    {
        if(first==second)return null;
        string single=first=="un" || second=="un"?"un":"ml";
        return new(single,first==single?second:first);
    }

    public decimal ConvertDemand(decimal demand,string from,decimal factor)
    {
        Rules.Require(factor>0,"Informe uma equivalência maior que zero.");
        return from==Single?checked(demand*factor):demand/factor;
    }
}
