using static Artesanal.Rules;
using System.Globalization;
namespace Artesanal;

public sealed partial class Business
{
    static string Recipe(Session s,Input f)
    {
        var product=f.Id("Produto ou base");s.One("SELECT id FROM product WHERE id=$0 AND active=1",product);
        var rev=s.Num("SELECT coalesce(max(revision),0)+1 FROM version WHERE product=$0",product);
        var parts=f.Lines("Composição");var steps=f.Lines("Etapas");
        Require(parts.Count>0,"Adicione ao menos um componente à ficha.");
        var state=f.Choice("Estado","Ativa","Rascunho","Arquivada");
        var previous=s.Num($"SELECT id FROM {CurrentRecipes} WHERE product=$0",product);
        var original=previous==0?null:RecipeForProduct(s,product);
        if(original!=null && SameFormula(original,f)){
            s.Run("UPDATE version SET state=$0,note=$1,preparation=$2 WHERE id=$3",state,f.S("Observações"),f.S("Modo de preparo"),previous);
            return RecipeLabel(s,product);
        }
        bool ExistingLink(string field,long id)=>original?.Lines("Composição").Any(p=>p.Ref(field)==id)==true;
        // Keep the composition used by an order or another recipe. Otherwise edit in place.
        bool replace=previous!=0 && s.Num("SELECT EXISTS(SELECT 1 FROM job WHERE version=$0 UNION ALL SELECT 1 FROM component WHERE base=$0)",previous)==0;
        var values=new object?[]{product,rev,state,Units(f.Pos("Rendimento")),Units(f.Pos("Capacidade da fornada")),f.Opt("Massa bruta (g)"),f.S("Observações"),s.Today,f.S("Modo de preparo")};
        // An unused product may have been purged after its sheet was deleted.
        // Keep its public recipe code reserved just like its product code.
        if(previous==0){
            long floor=s.Num("SELECT CAST(value AS INTEGER) FROM preference WHERE key='removed-id:recipe_identity'");
            if(floor>0 && s.Num("SELECT count(*) FROM recipe_identity WHERE product=$0",product)==0){
                long code=checked(Math.Max(floor,s.Num("SELECT max(code) FROM recipe_identity"))+1);
                s.Run("INSERT INTO recipe_identity(code,product) VALUES($0,$1)",code,product);
            }
        }
        long version;
        if(replace){
            version=previous;
            s.Run("UPDATE version SET state=$2,yield=$3,capacity=$4,gross=$5,note=$6,preparation=$8 WHERE id=$9",[..values,version]);
            s.Run("DELETE FROM component WHERE version=$0",version);s.Run("DELETE FROM stage WHERE version=$0",version);
        }else version=s.Add("INSERT INTO version(product,revision,state,yield,capacity,gross,note,created,preparation) VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8)",values);
        foreach(var p in parts)
        {
            var mat=p.Ref("Insumo");var stocked=p.Ref("Intermediário do estoque");var inline=p.Ref("Base");
            var preparedProduct=p.Ref("Preparação intermediária");
            Require(new[]{mat,stocked,inline,preparedProduct}.Count(x=>x.HasValue)==1,"Selecione apenas um componente: insumo, base ou intermediário do estoque.");
            var other=stocked??inline;
            if(mat.HasValue && !ExistingLink("Insumo",mat.Value))s.One("SELECT id FROM material WHERE id=$0 AND active=1",mat);
            if(preparedProduct.HasValue && !ExistingLink("Preparação intermediária",preparedProduct.Value))
                s.One("SELECT id FROM product WHERE id=$0 AND active=1",preparedProduct);
            if(other.HasValue){
                if(!ExistingLink(stocked.HasValue?"Intermediário do estoque":"Base",other.Value))s.One("SELECT v.id FROM version v JOIN product p ON p.id=v.product WHERE v.id=$0 AND p.active=1 AND v.state<>'Arquivada'",other);
            }
            if(other.HasValue || preparedProduct.HasValue){
                // Follow pinned recipe links and product links, including products still awaiting their first recipe.
                var cyclic=s.Num($"""
                    WITH RECURSIVE deps(v,p) AS (
                        SELECT coalesce($0,(SELECT id FROM {CurrentRecipes} WHERE product=$1)),
                               coalesce($1,(SELECT product FROM version WHERE id=$0))
                        UNION
                        SELECT coalesce(c.base,head.id),coalesce(c.preparedProduct,pinned.product)
                        FROM deps d JOIN component c ON c.version=d.v
                        LEFT JOIN version pinned ON pinned.id=c.base
                        LEFT JOIN {CurrentRecipes} head ON head.product=c.preparedProduct
                        WHERE c.base IS NOT NULL OR c.preparedProduct IS NOT NULL
                    ) SELECT EXISTS(SELECT 1 FROM deps WHERE p=$2)
                    """,other,preparedProduct,product);
                Require(cyclic==0,"A referência criaria um ciclo entre preparações.");
            }
            var entered=p.Pos("Quantidade");
            var weight=p.Opt("Gramas por unidade");
            decimal q=entered;
            if(weight.HasValue){
                Require(weight>0 && (other.HasValue || preparedProduct.HasValue),"Informe o peso líquido da preparação em gramas por unidade.");
                Require(s.One("SELECT unit FROM product WHERE id=coalesce($0,(SELECT product FROM version WHERE id=$1))",preparedProduct,other).S("unit")=="un","A equivalência em gramas exige um produto cadastrado em unidades.");
                q=decimal.Round(entered/weight.Value,6,MidpointRounding.AwayFromZero);
                Require(q>0,"A quantidade em gramas é menor que a precisão disponível para uma unidade.");
            }
            var loss=p.Non("Perda %");WithLoss(q,loss);
            s.Run("INSERT INTO component(version,material,base,qty,loss,flour,stocked,preparedProduct,grams,gramsPerUnit) VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9)",version,mat,other,Units(q),loss,p.S("Farinha")=="Sim"?1:0,stocked.HasValue||preparedProduct.HasValue?1:0,preparedProduct,weight.HasValue?entered:null,weight);
        }
        int seq=0;foreach(var p in steps)
        {
            seq++;var after=p.Ref("Depende da etapa");Require(after==null || after<seq,"Dependência deve apontar para uma etapa anterior.");
            s.Run("INSERT INTO stage(version,seq,name,active,passive,equipment,temp,note,predecessor) VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8)",version,seq,p.Text("Etapa"),p.Int("Ativo (min)"),p.Int("Passivo (min)"),p.Ref("Equipamento"),p.S("Temperatura °C")==""?null:p.D("Temperatura °C"),p.S("Observações"),after);
        }
        return RecipeLabel(s,product);
    }
    static string RecipeLabel(Session s,long product)=>"Ficha "+PublicCodes.Format("FT",s.Num("SELECT code FROM recipe_identity WHERE product=$0",product));
    static bool SameFormula(Input a,Input b){
        static object Part(Input p)=>(p.Ref("Insumo"),p.Ref("Base"),p.Ref("Intermediário do estoque"),p.Ref("Preparação intermediária"),p.Pos("Quantidade"),p.Opt("Gramas por unidade"),p.Non("Perda %"),p.S("Farinha")=="Sim");
        static object Step(Input p)=>(p.S("Etapa"),p.Int("Ativo (min)"),p.Int("Passivo (min)"),p.Ref("Equipamento"),p.S("Temperatura °C")==""?(decimal?)null:p.D("Temperatura °C"),p.Ref("Depende da etapa"),p.S("Observações"));
        return a.Pos("Rendimento")==b.Pos("Rendimento") && a.Pos("Capacidade da fornada")==b.Pos("Capacidade da fornada") && a.Opt("Massa bruta (g)")==b.Opt("Massa bruta (g)")
            && a.Lines("Composição").Select(Part).SequenceEqual(b.Lines("Composição").Select(Part))
            && a.Lines("Etapas").Select(Step).SequenceEqual(b.Lines("Etapas").Select(Step));
    }

    // The library exposes one working sheet. Existing jobs and components keep their original IDs.
    public const string CurrentRecipes = "(SELECT v.* FROM version v WHERE v.revision=(SELECT max(r.revision) FROM version r WHERE r.product=v.product))";
    public static long SavePreparation(Database db,long source,string preparation)=>db.Write("Modo de preparo",s=>{
        s.One($"SELECT id FROM {CurrentRecipes} WHERE id=$0",source);
        s.Run("UPDATE version SET preparation=$0 WHERE id=$1",preparation,source);
        return source;
    });

    public static Input RecipeForProduct(Session s,long product){
        var v=s.Rows($"SELECT * FROM {CurrentRecipes} WHERE product=$0",product).SingleOrDefault();
        var f=new Input{["Estado"]=v?.S("state")??"Ativa",["Rendimento"]="",["Capacidade da fornada"]="",["Massa bruta (g)"]="",["Observações"]="",["Modo de preparo"]=""};
        if(v==null)return f;
        f["Rendimento"]=Qty(v.I("yield")).ToString(Br);f["Capacidade da fornada"]=Qty(v.I("capacity")).ToString(Br);
        f["Massa bruta (g)"]=v["gross"]==null?"":v.D("gross").ToString(Br);f["Observações"]=v.S("note");f["Modo de preparo"]=v.S("preparation");
        f.Tables["Composição"]=s.Rows("SELECT c.*,coalesce(c.preparedProduct,b.product) prep FROM component c LEFT JOIN version b ON b.id=c.base WHERE c.version=$0 ORDER BY c.id",v.I("id")).Select(r=>new Input{
            ["Insumo"]=r.S("material"),["Base"]=r.I("stocked")==0?r.S("base"):"",["Preparação intermediária"]=r.I("stocked")==1?r.S("prep"):"",
            ["Quantidade"]=(r["grams"]==null?Qty(r.I("qty")):r.D("grams")).ToString(Br),["Gramas por unidade"]=r["gramsPerUnit"]==null?"":r.D("gramsPerUnit").ToString(Br),["Perda %"]=r.D("loss").ToString(Br),["Farinha"]=r.I("flour")==1?"Sim":"Não"}).ToList();
        f.Tables["Etapas"]=s.Rows("SELECT * FROM stage WHERE version=$0 ORDER BY seq",v.I("id")).Select(r=>new Input{
            ["Etapa"]=r.S("name"),["Ativo (min)"]=r.S("active"),["Passivo (min)"]=r.S("passive"),["Equipamento"]=r.S("equipment"),
            ["Temperatura °C"]=r["temp"]==null?"":r.D("temp").ToString(Br),["Depende da etapa"]=r.S("predecessor"),["Observações"]=r.S("note")}).ToList();
        return f;
    }

    static string ArchiveVersion(Session s,Input f){var id=f.Id("Ficha");s.Run("UPDATE version SET state='Arquivada' WHERE id=$0",id);return Result(id);}
    public static Plan ScaleRecipe(Session s,long version,decimal demand)
    {
        Require(demand>0,"Demanda deve ser positiva.");
        var root=s.One("SELECT v.*,p.unit FROM version v JOIN product p ON p.id=v.product WHERE v.id=$0",version);
        decimal planned=root.S("unit")=="un"?decimal.Ceiling(demand):demand;
        var prepared=new Dictionary<(long? Version,long? Product),decimal>();var amounts=new Dictionary<long,decimal>();var flour=new Dictionary<long,decimal>();
        void Expand(long id,decimal output,int depth)
        {
            Require(depth<=64,"Profundidade máxima de 64 bases.");
            decimal factor=output/Qty(s.One("SELECT yield FROM version WHERE id=$0",id).I("yield"));
            foreach(var c in s.Rows("SELECT * FROM component WHERE version=$0 ORDER BY id",id))
            {
                var q=WithLoss(Qty(c.I("qty"))*factor,c.D("loss"));
                if(c.I("stocked")==1){var child=(c.N("base"),c.N("preparedProduct"));prepared[child]=prepared.GetValueOrDefault(child)+q;}
                else if(c.N("base") is long b) Expand(b,q,depth+1);
                else {var m=c.I("material");amounts[m]=amounts.GetValueOrDefault(m)+q;if(c.I("flour")!=0)flour[m]=flour.GetValueOrDefault(m)+q;}
            }
        }
        Expand(version,planned,0);decimal flourSum=flour.Sum(p=>s.One("SELECT unit FROM material WHERE id=$0",p.Key).S("unit")=="g"?p.Value:0);
        var needs=new List<Need>();
        foreach(var (id,amount) in amounts)
        {
            var m=s.One("SELECT * FROM material WHERE id=$0",id);var bal=RawBalance(s,id);
            decimal q=m.S("unit")=="un"?decimal.Ceiling(amount):decimal.Ceiling(amount*Rules.Scale)/Rules.Scale;
            var cost=bal.Qty>0?(decimal?)bal.Value/100*Units(q)/bal.Qty:null;
            needs.Add(new(id,m.S("name"),m.S("unit"),q,cost,m.S("unit")=="g"?Ratio(100*q,flourSum):null));
        }
        foreach(var (child,amount) in prepared){
            var spec=s.One("SELECT name,unit FROM product WHERE id=coalesce($0,(SELECT product FROM version WHERE id=$1))",child.Product,child.Version);
            var lots=PreparedLots(s,child.Version,child.Product,s.Today);
            var required=decimal.Ceiling(amount*Scale)/Scale;
            var totalQty=lots.Sum(l=>l.I("free"));
            decimal? cost=totalQty==0?null:lots.Sum(l=>l.I("variable")*(decimal)l.I("free")/l.I("qty"))/100m*Units(required)/totalQty;
            needs.Add(new(0,spec.S("name"),spec.S("unit"),required,cost,null,child.Version,child.Product));
        }
        return new(demand,planned,checked((int)decimal.Ceiling(planned/Qty(root.I("capacity")))),needs,needs.All(x=>x.Cost!=null)?needs.Sum(x=>x.Cost):null);
    }
    static List<Row> PreparedLots(Session s,long? version,long? product,DateOnly day)=>s.Rows("""
        SELECT f.*,f.qty-coalesce((SELECT sum(r.qty) FROM reservation r WHERE r.lot=f.id AND r.status='Ativa'),0) free
        FROM finished f JOIN batch b ON b.id=f.batch JOIN job j ON j.id=b.job
        WHERE (($0 IS NOT NULL AND j.version=$0) OR ($2 IS NOT NULL AND f.product=$2)) AND b.day<=$1 AND (b.expiry IS NULL OR b.expiry>=$1) AND f.qty>0
        ORDER BY b.expiry IS NULL,b.expiry,f.id
        """,version,day,product);

    static string Job(Session s,Input f)
    {
        var v=f.Id("Ficha");var row=s.One("SELECT v.*,p.kind,p.active FROM version v JOIN product p ON p.id=v.product WHERE v.id=$0 AND v.state='Ativa' AND p.active=1",v);
        var order=f.Ref("Pedido");if(order!=null)s.One("SELECT i.id FROM saleitem i JOIN sale o ON o.id=i.sale WHERE i.sale=$0 AND i.product=$1 AND o.status IN ('Confirmado','Em produção','Pronto') LIMIT 1",order,row.I("product"));
        var plan=ScaleRecipe(s,v,f.Pos("Demanda"));
        return Result(s.Add("INSERT INTO job(version,sale,demand,planned,date,priority,status) VALUES($0,$1,$2,$3,$4,$5,'Planejada')",v,order,Units(plan.Demand),Units(plan.Planned),f.Date("Data planejada"),f.S("Prioridade","Normal")));
    }
    static string JobStatus(Session s,Input f)
    {
        var id=f.Id("Ordem");var old=s.One("SELECT status FROM job WHERE id=$0",id).S("status");var next=f.Choice("Situação","Liberada","Em execução","Cancelada");
        Require((next=="Liberada" && old=="Planejada") || (next=="Em execução" && old=="Liberada") || (next=="Cancelada" && old is "Planejada" or "Liberada" or "Em execução"),"Transição de ordem inválida.");
        s.Run("UPDATE job SET status=$0 WHERE id=$1",next,id);return Result(id);
    }
    static string Window(Session s,Input f)
    {
        var a=TimeOnly.ParseExact(f.Text("Início"),"HH:mm");var b=TimeOnly.ParseExact(f.Text("Fim"),"HH:mm");Require(a<=b,"Fim deve ser igual ou posterior ao início. Horários iguais indicam indisponibilidade.");
        var ex=f.OptionalDate("Exceção");var day=f.Int("Dia da semana");Require(day<=6,"Use 0 para domingo até 6 para sábado.");
        s.Run("DELETE FROM availability WHERE (exception=$0 OR (exception IS NULL AND $0 IS NULL AND weekday=$1))",ex,day);
        return Result(s.Add("INSERT INTO availability(weekday,exception,start,end) VALUES($0,$1,$2,$3)",day,ex,f.Text("Início"),f.Text("Fim")));
    }
    static string Book(Session s,Input f)
    {
        var job=s.One("SELECT * FROM job WHERE id=$0 AND status NOT IN ('Cancelada','Concluída')",f.Id("Ordem"));
        var stage=s.One("SELECT * FROM stage WHERE version=$0 AND seq=$1",job.I("version"),f.Int("Número da etapa"));
        var day=f.Date("Data");var start=day.ToDateTime(TimeOnly.ParseExact(f.Text("Hora inicial"),"HH:mm"));
        var end=start.AddMinutes(stage.I("active")+stage.I("passive"));Require(end>start,"A etapa precisa ter duração.");
        string Stamp(DateTime t)=>t.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);
        var windows=s.Rows("SELECT * FROM availability WHERE exception=$0",day);
        if(windows.Count==0)windows=s.Rows("SELECT * FROM availability WHERE exception IS NULL AND weekday=$0",(int)day.DayOfWeek);
        var within=windows.Count==0?day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday:windows.Any(w=>TimeOnly.FromDateTime(start)>=TimeOnly.Parse(w.S("start")) && TimeOnly.FromDateTime(end)<=TimeOnly.Parse(w.S("end")) && end.Date==start.Date);
        var resource=stage.N("equipment");var load=f.Pos("Carga do recurso");bool overload=false;
        if(resource!=null){
            var cap=s.One("SELECT capacity FROM equipment WHERE id=$0",resource);
            var others=s.Rows("SELECT x.* FROM slot x JOIN job j ON j.id=x.job WHERE x.equipment=$0 AND x.start<$1 AND x.end>$2 AND j.status<>'Cancelada'",resource,Stamp(end),Stamp(start));
            if(cap["capacity"]!=null)overload=others.Select(o=>o.S("start")).Append(Stamp(start)).Where(t=>string.CompareOrdinal(t,Stamp(start))>=0).Any(t=>load+others.Where(o=>string.CompareOrdinal(o.S("start"),t)<=0 && string.CompareOrdinal(t,o.S("end"))<0).Sum(o=>o.D("load"))>cap.D("capacity"));
            else overload=others.Count>0;
        }
        if(stage.N("predecessor") is long pred) Require(s.Num("SELECT count(*) FROM slot WHERE job=$0 AND stage=(SELECT name FROM stage WHERE version=$1 AND seq=$2) AND end<=$3",job.I("id"),job.I("version"),pred,Stamp(start))>0,"Programe e finalize a janela da etapa anterior antes deste horário.");
        Require((within && !overload)||f.S("Aceitar conflito")=="Sim","Horário fora da disponibilidade ou capacidade excedida. Revise o horário ou confirme Aceitar conflito.");
        return Result(s.Add("INSERT INTO slot(job,equipment,stage,start,end,load,active) VALUES($0,$1,$2,$3,$4,$5,$6)",job.I("id"),resource,stage.S("name"),Stamp(start),Stamp(end),load,stage.I("active")));
    }
    static string Rates(Session s,Input f)
    {
        f.Text("Hora ativa");f.Text("Hora passiva");
        return Result(s.Add("INSERT INTO rate(effective,active,passive) VALUES($0,$1,$2)",f.Date("Vigência"),Cents(f.Non("Hora ativa")),Cents(f.Non("Hora passiva"))));
    }
    static string Complete(Session s,Input f)
    {
        var job=s.One("SELECT j.*,v.product,p.unit FROM job j JOIN version v ON v.id=j.version JOIN product p ON p.id=v.product WHERE j.id=$0 AND j.status IN ('Planejada','Liberada','Em execução')",f.Id("Ordem"));
        var day=MovementDay(s,f);var actual=Units(f.Pos("Rendimento real"));Require(job.S("unit")!="un" || actual%Rules.Scale==0,"Peças devem ser inteiras.");
        var expiry=f.OptionalDate("Validade");Require(expiry==null || expiry>=day,"Validade anterior à produção.");
        var actualTime=ActualTime(s,f,day);var hours=actualTime.Active;var wait=actualTime.Passive;
        var r=s.Rows("SELECT * FROM rate WHERE effective<=$0 ORDER BY effective DESC LIMIT 1",day).FirstOrDefault();
        long? owner=r==null?null:Cents((r.I("active")*hours+r.I("passive")*wait)/100);
        var batch=s.Add("INSERT INTO batch(job,day,produced,expiry,active,passive,owner,variable,fixed,note) VALUES($0,$1,$2,$3,$4,$5,$6,0,0,$7)",job.I("id"),day,actual,expiry,hours,wait,owner,f.S("Observações"));
        foreach(var block in actualTime.Blocks)s.Run("INSERT INTO laborblock(batch,kind,start,end) VALUES($0,$1,$2,$3)",batch,block.Kind,block.Start.ToString("yyyy-MM-dd HH:mm"),block.End.ToString("yyyy-MM-dd HH:mm"));
        var plan=ScaleRecipe(s,job.I("version"),Qty(job.I("planned")));var overrides=f.Lines("Consumo real");
        Require(overrides.All(o=>plan.Needs.Any(n=>n.Material==o.Id("Insumo"))),"Consumo precisa pertencer à ficha.");
        long variable=0,inheritedFixed=0,inheritedTime=0;
        foreach(var need in plan.Needs)
        {
            if(need.StockVersion.HasValue || need.StockProduct.HasValue){
                long pending=Units(need.Quantity);
                foreach(var source in PreparedLots(s,need.StockVersion,need.StockProduct,day)){
                    long take=Math.Min(pending,source.I("free"));if(take<=0)continue;
                    var share=TakeFinished(s,source,take,day,"Consumo intermediário",consumedBy:batch);
                    variable=checked(variable+share.Variable);inheritedFixed=checked(inheritedFixed+share.Fixed);
                    owner+=share.Owner;inheritedTime=checked(inheritedTime+share.Time);pending-=take;
                    if(pending==0)break;
                }
                Require(pending==0,$"{need.Name} · faltam {Qty(pending):0.######} {need.Unit} em lotes válidos e livres para a produção.");
                continue;
            }
            var entries=overrides.Where(l=>l.Id("Insumo")==need.Material).ToList();
            if(entries.Count==0) variable=checked(variable+Consume(s,need.Material,Units(need.Quantity),day,"Produção",batch));
            else foreach(var e in entries)variable=checked(variable+Consume(s,need.Material,Units(e.Pos("Quantidade")),day,"Produção",batch,e.Ref("Lote de insumo")));
        }
        long extra=Cents(f.Non("Custo direto adicional"));if(extra>0)Account(s,"Pagar","Produção","Diretos do lote "+batch,extra,f.OptionalDate("Vencimento financeiro")??day,batch:batch);
        variable=checked(variable+extra);long fixedCost=Cents(f.Non("Fixo a apropriar"));
        if(fixedCost>0){
            var source=f.Id("Despesa de origem");var expense=s.One("SELECT * FROM journal WHERE id=$0 AND kind='Despesa fixa' AND day<=$1",source,day);
            Require(expense.I("expense")-s.Num("SELECT coalesce(sum(amount),0) FROM allocation WHERE source=$0",source)>=fixedCost,"Saldo de rateio insuficiente.");
            s.Run("INSERT INTO allocation(batch,source,amount) VALUES($0,$1,$2)",batch,source,fixedCost);Entry(s,day,"Rateio","Capitalização de fixo",allocated:fixedCost,batch:batch);
        }
        fixedCost=checked(fixedCost+inheritedFixed);
        s.Run("UPDATE batch SET variable=$0,fixed=$1,owner=$3 WHERE id=$2",variable,fixedCost,batch,owner);
        var lot=s.Add("INSERT INTO finished(batch,product,qty,variable,fixed,owner,activeTime) VALUES($0,$1,$2,$3,$4,$5,$6)",batch,job.I("product"),actual,variable,fixedCost,owner,checked(Units(hours)+inheritedTime));
        s.Run("INSERT INTO finishedmove(lot,day,reason,qty,variable,fixed,owner,activeTime,event) VALUES($0,$1,'Produção',$2,$3,$4,$5,$6,$7)",lot,day,actual,variable,fixedCost,owner,checked(Units(hours)+inheritedTime),s.Event);
        s.Run("UPDATE job SET status='Concluída' WHERE id=$0",job.I("id"));
        if(job.N("sale") is long sale && s.Num("SELECT count(*) FROM sale WHERE id=$0 AND status IN ('Confirmado','Em produção','Pronto')",sale)>0){
            long left=actual;
            foreach(var item in s.Rows("SELECT * FROM saleitem WHERE sale=$0 AND product=$1",sale,job.I("product"))){var q=Math.Min(left,item.I("qty")-Held(s,item.I("id")));if(q>0){Hold(s,item.I("id"),lot,q);left-=q;}}
        }
        return "Lote "+lot;
    }
}
