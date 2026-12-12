using static Artesanal.Rules;
namespace Artesanal;
public sealed record EquipmentEnergy(string Recipe,string Stage,string Equipment,decimal? Cost,string Missing);
public sealed record RecipeEstimate(decimal Active,decimal Passive,bool KnownTime,List<EquipmentEnergy> Details)
{
    public decimal Subtotal=>Details.Sum(row=>row.Cost??0m);
    public decimal? Energy=>Details.All(row=>row.Cost.HasValue)?Subtotal:null;
}
public sealed partial class Business
{
    public static RecipeEstimate Estimate(Session s,long version,decimal quantity)
    {
        // Visit dependents before ingredients so shared base demand is combined before rounding batches.
        var parts=new Dictionary<long,List<Row>>();
        var order=new List<long>();var visiting=new HashSet<long>();
        void Visit(long id){
            Require(!visiting.Contains(id),"A ficha contém uma referência circular.");
            if(parts.ContainsKey(id))return;
            visiting.Add(id);
            parts[id]=s.Rows("SELECT base,qty,loss FROM component WHERE version=$0 AND base IS NOT NULL AND stocked=0",id);
            foreach(var part in parts[id])Visit(part.I("base"));
            visiting.Remove(id);order.Add(id);
        }
        Visit(version);order.Reverse();
        var demands=new Dictionary<long,decimal>{[version]=quantity};
        decimal active=0,passive=0;bool known=true;
        var details=new List<EquipmentEnergy>();
        foreach(var id in order){
            decimal q=demands[id];
            var spec=s.One("SELECT v.yield,v.capacity,p.name FROM version v JOIN product p ON p.id=v.product WHERE v.id=$0",id);
            var batches=decimal.Ceiling(q/Qty(spec.I("capacity")));
            foreach(var part in parts[id]){
                long child=part.I("base");demands[child]=demands.GetValueOrDefault(child)+WithLoss(q/Qty(spec.I("yield"))*Qty(part.I("qty")),part.D("loss"));
            }
            var steps=s.Rows("SELECT t.*,e.name resource,e.tariff,e.consumption,e.costUnit FROM stage t LEFT JOIN equipment e ON e.id=t.equipment WHERE version=$0 ORDER BY seq",id);
            if(steps.Count==0){known=false;details.Add(new(spec.S("name"),"","",null,"Etapas"));}
            var endOf=new Dictionary<long,long>();var resourceFree=new Dictionary<long,long>();long ownerFree=0,activeMinutes=0,sequenceEnd=0;
            foreach(var t in steps){
                long previous=t.N("predecessor") is long pred?endOf[pred]:sequenceEnd;
                long start=t.I("active")>0?Math.Max(previous,ownerFree):previous;
                if(t.N("equipment") is long equipment)start=Math.Max(start,resourceFree.GetValueOrDefault(equipment));
                long minutes=t.I("active")+t.I("passive");long end=checked(start+minutes);sequenceEnd=end;endOf[t.I("seq")]=end;
                if(t.I("active")>0)ownerFree=start+t.I("active");activeMinutes+=t.I("active");
                if(t.N("equipment") is long r){
                    resourceFree[r]=end;
                    bool hourly=t.S("costUnit")=="Por hora";
                    string missing=t["tariff"]==null?"Tarifa":t["consumption"]==null?"Consumo":
                        hourly && minutes==0 && t.D("tariff")*t.D("consumption")!=0?"Duração":"";
                    decimal? cost=missing==""?batches*t.D("tariff")*t.D("consumption")*(hourly?minutes/60m:1):null;
                    details.Add(new(spec.S("name"),t.S("name"),t.S("resource"),cost,missing));
                }
            }
            active+=batches*activeMinutes/60m;
            passive+=batches*(endOf.Values.DefaultIfEmpty(0).Max()-activeMinutes)/60m;
        }
        return new(active,passive,known,details);
    }
}
