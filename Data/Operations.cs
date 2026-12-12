using System.Globalization;
using System.Text.Json;
using static Artesanal.Rules;
namespace Artesanal;

public sealed class Input : Dictionary<string,string>
{
    public Dictionary<string,List<Input>> Tables {get;} = new();
    public List<Input> Lines(string key) => Tables.GetValueOrDefault(key) ?? [];
    public string S(string key,string fallback="") => TryGetValue(key,out var v) && !string.IsNullOrWhiteSpace(v)?v.Trim():fallback;
    public string Text(string key){var v=S(key);Require(v.Length>0,"Informe o campo obrigatório: "+key);return v;}
    public decimal D(string key,decimal fallback=0)
    {
        var value=S(key);if(value=="")return fallback;
        Require(System.Text.RegularExpressions.Regex.IsMatch(value,@"^[+-]?(?:\d+|\d{1,3}(?:\.\d{3})+)(?:,\d+)?$") && decimal.TryParse(value,NumberStyles.Number,Br,out _),"Número inválido em "+key+". Use vírgula para decimais.");
        return decimal.Parse(value,NumberStyles.Number,Br);
    }
    public decimal Pos(string k){var n=D(k);Require(n>0,"Informe valor maior que zero em "+k);return n;}
    public decimal Non(string k){var n=D(k);Require(n>=0,"Valor negativo em "+k);return n;}
    public decimal Pct(string k){var n=Non(k);Require(n<=100,"Percentual acima de 100 em "+k);return n;}
    public decimal? Opt(string k)=>S(k)==""?null:Non(k);
    public int Int(string k){var n=Non(k);Require(n==decimal.Truncate(n),"Informe um número inteiro em "+k);return checked((int)n);}
    public long Id(string k)=>long.TryParse(Text(k),out var id)&&id>0?id:throw new InvalidOperationException("Selecione "+k);
    public long? Ref(string k)=>S(k)==""?null:Id(k);
    public DateOnly Date(string k)=>DateOnly.TryParseExact(Text(k),["yyyy-MM-dd","dd/MM/yyyy"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var d)?d:throw new InvalidOperationException("Data inválida em "+k);
    public DateOnly? OptionalDate(string k)=>S(k)==""?null:Date(k);
    public string Choice(string key,params string[] allowed){string s=Text(key);Require(allowed.Contains(s),"Opção inválida em "+key);return s;}
}

public sealed partial class Business(Database database)
{
    public Database Db {get;}=database;
    public string Execute(string op,Input f,string? token=null) => Db.Write(op,s=>Apply(s,op,f),token);
    internal static string Apply(Session s,string op,Input f){var result=op switch {
        "Pessoa"=>Person(s,f),"Cliente" or "Fornecedor"=>SaveContact(s,f,op),"Insumo"=>Material(s,f),"Produto"=>Product(s,f),"Compra"=>Purchase(s,f),"Movimento de insumo"=>RawAdjustment(s,f),
        "Ficha técnica"=>Recipe(s,f),"Ordem de produção"=>Job(s,f),"Programar etapa"=>Book(s,f),"Situação da OP"=>JobStatus(s,f),"Concluir produção"=>Complete(s,f),
        "Venda avulsa"=>DirectSale(s,f),"Pedido"=>Order(s,f),"Situação do pedido"=>OrderStatus(s,f),"Reservar"=>Reserve(s,f),"Entregar"=>Deliver(s,f),"Cancelar ou devolver"=>Cancel(s,f),
        "Movimento de produto"=>FinishedAdjustment(s,f),"Liquidar conta"=>Settle(s,f),"Renomear conta a pagar"=>RenamePayable(s,f),"Lançamento"=>Posting(s,f),"Transferência"=>Transfer(s,f),
        "Equipamento"=>Equipment(s,f),"Depreciação"=>Depreciate(s,f),"Taxas horárias"=>Rates(s,f),"Disponibilidade"=>Window(s,f),
        "Despesa recorrente"=>Recurring(s,f),"Gerar competência"=>GenerateRecurring(s,f),"Fechar mês"=>Close(s,f),"Preferências"=>Preferences(s,f),
        "Cenário"=>SaveScenario(s,f),"Arquivar ficha"=>ArchiveVersion(s,f),"Reabrir mês"=>Reopen(s,f),"Estornar liquidação"=>ReversePayment(s,f),"Estornar lançamento"=>ReversePosting(s,f),
        _=>throw new InvalidOperationException("Operação desconhecida.")};
        if(f.S("Categoria") is { Length: > 0 } category){
            var scope=op=="Despesa recorrente"?"Lançamento":op;
            s.Run("INSERT OR IGNORE INTO preference(key,value) VALUES($0,$1)","category:"+scope+":"+category.ToUpperInvariant(),category);
        }
        return result;}
    static string Result(long id)=>"Registro "+id;
    static long Save(Session s,string table,long? id,Dictionary<string,object?> fields)
    {
        var cols=fields.Keys.ToArray();var args=fields.Values.ToList();
        if(id==null)return s.Add($"INSERT INTO {table}({string.Join(",",cols)}) VALUES({string.Join(",",cols.Select((_,i)=>"$"+i))})",args.ToArray());
        var before=s.One($"SELECT * FROM {table} WHERE id=$0",id);
        if(fields.ContainsKey("category") && before.S("category") is {Length:>0} previous && table is "equipment" or "product" or "material"){
            string scope=table switch{"equipment"=>"Equipamento","product"=>"Produto",_=>"Insumo"};
            s.Run("INSERT OR IGNORE INTO preference(key,value) VALUES($0,$1)","category:"+scope+":"+previous.ToUpperInvariant(),previous);
        }
        s.Run("INSERT INTO adjustment(event,entity,record,before,after) VALUES($0,$1,$2,$3,$4)",s.Event,table,id,JsonSerializer.Serialize(before),JsonSerializer.Serialize(fields));
        args.Add(id);s.Run($"UPDATE {table} SET {string.Join(",",cols.Select((k,i)=>k+"=$"+i))} WHERE id=${cols.Length}",args.ToArray());
        return id.Value;
    }
    static string SaveContact(Session s,Input f,string kind)
    {
        if(f.Ref("Editar") is long id)
            Require(s.Num("SELECT count(*) FROM party WHERE id=$0 AND kind=$1",id,kind)==1,"O registro pertence a outro tipo de cadastro.");
        f["Tipo"]=kind;
        return Person(s,f);
    }
    static string Person(Session s,Input f)=>Result(Save(s,"party",f.Ref("Editar"),new(){["kind"]=f.Choice("Tipo","Cliente","Fornecedor"),["name"]=f.Text("Nome"),["contact"]=f.S("Contato"),["address"]=f.S("Endereço"),["note"]=f.S("Observações"),["active"]=f.S("Ativo","Sim")=="Sim"?1:0}));
    static string Material(Session s,Input f)
    {
        var id=f.Ref("Editar");var unit=f.Choice("Unidade","g","ml","un");
        if(id.HasValue)Require(s.One("SELECT unit FROM material WHERE id=$0",id).S("unit")==unit || s.Num("SELECT (SELECT count(*) FROM rawlot WHERE material=$0)+(SELECT count(*) FROM component WHERE material=$0)",id)==0,"Unidade já utilizada. Cadastre um novo insumo.");
        var material=Save(s,"material",id,new(){["name"]=f.Text("Nome"),["kind"]=f.Choice("Tipo","Ingrediente","Embalagem","Consumível"),["unit"]=unit,["category"]=f.S("Categoria"),["location"]=f.S("Local"),["minimum"]=Units(f.Non("Mínimo")),["active"]=f.S("Ativo","Sim")=="Sim"?1:0});
        if(id==null || f.Lines("Fornecedores possíveis").Count>0 || f.S("Limpar fornecedores")=="Sim")SupplierLinks(s,material,f);return Result(material);
    }
    static string Product(Session s,Input f)
    {
        var id=f.Ref("Editar");var kind=f.Choice("Tipo","Base","Estocável","Encomenda");var unit=f.Choice("Unidade","un","g","ml");
        if(id.HasValue && s.Num("SELECT (SELECT count(*) FROM version WHERE product=$0)+(SELECT count(*) FROM component WHERE preparedProduct=$0)",id)>0){var old=s.One("SELECT unit FROM product WHERE id=$0",id);Require(old.S("unit")==unit,"A unidade está vinculada às quantidades das fichas existentes.");}
        return Result(Save(s,"product",id,new(){["name"]=f.Text("Nome"),["kind"]=kind,["unit"]=unit,["category"]=f.S("Categoria"),["storage"]=f.S("Conservação"),["validity"]=f.S("Critério de validade"),["weight"]=f.Opt("Peso líquido (g)"),["pack"]=f.Opt("Unidades por embalagem"),["space"]=f.Opt("Ocupação por unidade"),["price"]=f.Opt("Preço manual") is decimal p?Cents(p):null,["active"]=f.S("Ativo","Sim")=="Sim"?1:0}));
    }
    static long Account(Session s,string type,string source,string label,long amount,DateOnly due,long? purchase=null,long? sale=null,long? batch=null) =>
        s.Add("INSERT INTO bill(kind,source,label,amount,due,purchase,sale,batch) VALUES($0,$1,$2,$3,$4,$5,$6,$7)",type,source,label,amount,due,purchase,sale,batch);
    static long Entry(Session s,DateOnly day,string kind,string label,long gross=0,long deduct=0,long variable=0,long absorbed=0,long expense=0,long allocated=0,long? owner=null,long time=0,long cash=0,string account="",string category="",long? product=null,long? batch=null,long? sale=null,long? bill=null,long? equipment=null)
    {
        s.OpenPeriod(day);return s.Add("INSERT INTO journal(day,kind,label,account,category,product,batch,sale,bill,equipment,gross,deduct,variable,absorbed,expense,allocation,owner,activeTime,cash,event) VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18,$19)",day,kind,label,account,category,product,batch,sale,bill,equipment,gross,deduct,variable,absorbed,expense,allocated,owner,time,cash,s.Event);
    }
    static (long Qty,long Value) RawBalance(Session s,long material)
    {
        var r=s.One("SELECT coalesce(sum(m.qty),0) q,coalesce(sum(m.value),0) v FROM rawmove m JOIN rawlot l ON l.id=m.lot WHERE l.material=$0",material);
        return (r.I("q"),r.I("v"));
    }
    static void RawMove(Session s,long lot,DateOnly day,long qty,long value,string reason,long? batch=null)
    {
        s.Run("UPDATE rawlot SET qty=qty+$0 WHERE id=$1",qty,lot);
        s.Run("INSERT INTO rawmove(lot,day,qty,value,reason,batch,event) VALUES($0,$1,$2,$3,$4,$5,$6)",lot,day,qty,value,reason,batch,s.Event);
    }
    static DateOnly MovementDay(Session s,Input f)
    {
        var d=f.Date("Data");Require(d<=s.Today,"Movimentação realizada exige data até hoje.");s.OpenPeriod(d);return d;
    }
    static void RawChronology(Session s,long material,DateOnly day) => Require(s.Num("SELECT count(*) FROM rawmove m JOIN rawlot l ON l.id=m.lot WHERE l.material=$0 AND m.day>$1",material,day)==0,"Há movimentação posterior desse insumo. Use a data atual para a correção.");
    static string Purchase(Session s,Input f)
    {
        long mat=f.Id("Insumo");var item=s.One("SELECT * FROM material WHERE id=$0 AND active=1",mat);
        var day=MovementDay(s,f);var bought=f.Date("Compra em");Require(bought<=day,"Recebimento anterior à compra.");RawChronology(s,mat,day);
        var packs=f.Pos("Quantidade comercial");var factor=f.Pos("Conteúdo por embalagem");
        var qty=Units(ConvertUnit(packs*factor,f.Text("Unidade do conteúdo"),item.S("unit"),f.Opt("Densidade g/ml")));
        var expiry=f.OptionalDate("Validade");Require(qty>0 && (item.S("unit")!="un"||Qty(qty)==decimal.Truncate(Qty(qty))),"Quantidade de entrada inválida.");
        var sub=Cents(f.Non("Preço total"));var discount=Cents(f.Non("Desconto"));var freight=Cents(f.Non("Frete"));var tax=Cents(f.Non("Taxas"));
        Require(discount<=sub,"Desconto maior que o preço.");var cost=checked(sub-discount+freight+tax);
        var supplier=f.Ref("Fornecedor");if(supplier.HasValue)s.One("SELECT id FROM party WHERE id=$0 AND kind='Fornecedor' AND active=1",supplier);
        long purchase=s.Add("INSERT INTO purchase(material,supplier,bought,received,commercial,packs,factor,subtotal,discount,freight,tax,quantity,total) VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)",mat,supplier,bought,day,f.Text("Embalagem comercial"),packs,factor,sub,discount,freight,tax,qty,cost);
        var lot=s.Add("INSERT INTO rawlot(material,purchase,label,expiry,qty) VALUES($0,$1,$2,$3,0)",mat,purchase,f.S("Lote","Compra "+purchase),expiry);
        RawMove(s,lot,day,qty,cost,"Compra");
        var bill=Account(s,"Pagar","Compra",f.S("Nome da conta a pagar") is {Length:>0} label?label:"Compra "+purchase,cost,f.Date("Vencimento financeiro"),purchase:purchase);
        var paid=Cents(f.Non("Pago agora"));if(paid>0)Pay(s,bill,paid,day,f.Text("Conta"),f.Text("Meio"));
        return Result(purchase);
    }
    static long Consume(Session s,long mat,long qty,DateOnly day,string reason,long? batch=null,long? selected=null,bool allowExpired=false)
    {
        RawChronology(s,mat,day);var bal=RawBalance(s,mat);Require(qty>0 && bal.Qty>=qty,"Saldo insuficiente de "+s.One("SELECT name FROM material WHERE id=$0",mat).S("name"));
        var total=Portion(bal.Value,qty,bal.Qty);long left=qty,cost=total;
        var lots=s.Rows("SELECT * FROM rawlot WHERE material=$0 AND qty>0 AND ($1 IS NULL OR id=$1) AND ($2=1 OR expiry IS NULL OR expiry>=$3) ORDER BY expiry IS NULL,expiry,id",mat,selected,allowExpired?1:0,day);
        foreach(var lot in lots){var take=Math.Min(left,lot.I("qty"));var val=Portion(cost,take,left);RawMove(s,lot.I("id"),day,-take,-val,reason,batch);left-=take;cost-=val;if(left==0)break;}
        Require(left==0,"Saldo insuficiente nos lotes elegíveis para a data e seleção.");return total;
    }
    static string RawAdjustment(Session s,Input f)
    {
        var lot=s.One("SELECT * FROM rawlot WHERE id=$0",f.Id("Lote de insumo"));var day=MovementDay(s,f);
        var type=f.Choice("Tipo","Perda","Descarte","Consumo interno","Ajuste de saída","Devolução ao fornecedor","Ajuste de entrada");
        var reason=type+" • "+f.Text("Motivo");var qty=Units(f.Pos("Quantidade"));var mat=lot.I("material");Require(s.One("SELECT unit FROM material WHERE id=$0",mat).S("unit")!="un" || qty%Scale==0,"Unidades indivisíveis exigem quantidade inteira.");RawChronology(s,mat,day);
        if(type=="Ajuste de entrada"){f.Text("Valor da entrada");var value=Cents(f.Non("Valor da entrada"));RawMove(s,lot.I("id"),day,qty,value,reason);Entry(s,day,type,reason,expense:-value);}
        else {var cost=Consume(s,mat,qty,day,reason,selected:lot.I("id"),allowExpired:true);if(type=="Devolução ao fornecedor")Account(s,"Receber",type,reason,cost,day);else Entry(s,day,type,reason,expense:cost);}
        return Result(lot.I("id"));
    }
}
