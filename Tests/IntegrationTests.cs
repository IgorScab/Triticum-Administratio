using System.Data;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using PdfSharp.Pdf.IO;
using Artesanal.Reports;
using Xunit;
using Xunit.Abstractions;
using static Artesanal.Rules;
[assembly: CollectionBehavior(DisableTestParallelization=true)]
namespace Artesanal.Tests;

public partial class IntegrationTests : IDisposable
{
    readonly string root=Path.Combine(Path.GetTempPath(),"ga-test-"+Guid.NewGuid());readonly Business b;readonly ITestOutputHelper log;
    const string Day="2024-03-03";
    public IntegrationTests(ITestOutputHelper output){log=output;b=new Business(new Database(Path.Combine(root,"qa.db")));}
    public void Dispose(){Directory.Delete(root,true);}
    static Input F(params string[] pairs){var f=new Input();for(int i=0;i<pairs.Length;i+=2)f[pairs[i]]=pairs[i+1];return f;}
    string Do(string name,Input f,string? token=null)=>b.Execute(name,f,token);
    long N(string sql)=>b.Db.Read(s=>s.Num(sql));
    void Raw(string name="Farinha",string unit="g")=>Do("Insumo",F("Nome",name,"Tipo",unit=="un"?"Embalagem":"Ingrediente","Unidade",unit));
    void Buy(string total="200",string paid="0",string mat="1",string qty="1",string factor="10",string unit="kg",string? expiry=null){
        var f=F("Insumo",mat,"Data",Day,"Compra em",Day,"Quantidade comercial",qty,"Conteúdo por embalagem",factor,"Unidade do conteúdo",unit,"Embalagem comercial","Pacote","Preço total",total,"Vencimento financeiro","2024-03-15","Pago agora",paid,"Conta","Caixa","Meio","PIX");if(expiry!=null)f["Validade"]=expiry;Do("Compra",f);}
    void Product(string name,string kind="Estocável",string unit="un")=>Do("Produto",F("Nome",name,"Tipo",kind,"Unidade",unit,"Preço manual","30","Conservação",kind=="Estocável"?"Congelado":"","Peso líquido (g)","500"));
    void Recipe(string product,string yield="10",string ingredient="5000",string mat="1",string? baseId=null){
        var f=F("Produto ou base",product,"Rendimento",yield,"Capacidade da fornada",yield,"Estado","Ativa");f.Tables["Composição"]=[baseId==null?F("Insumo",mat,"Quantidade",ingredient):F("Base",baseId,"Quantidade",ingredient)];Do("Ficha técnica",f);}
    void Job(string version="1",string qty="10",string? sale=null){
        var f=F("Ficha",version,"Demanda",qty,"Data planejada",Day);if(sale!=null)f["Pedido"]=sale;Do("Ordem de produção",f);}
    void Finish(string qty="10",string job="1",string? expiry=null,string fixedShare="0"){
        var f=F("Ordem",job,"Data",Day,"Rendimento real",qty,"Horas ativas","5","Horas passivas","0","Fixo a apropriar",fixedShare,"Despesa de origem","1");if(expiry!=null)f["Validade"]=expiry;Do("Concluir produção",f);}
    Input OrderInput(string qty="4",string deposit="0",string? customer=null){
        var f=F("Data",Day,"Data prometida",Day,"Situação inicial","Confirmado","Sinal",deposit,"Conta","Caixa","Meio","PIX");if(customer!=null)f["Cliente"]=customer;f.Tables["Itens"]=[F("Produto","1","Quantidade",qty,"Preço unitário","30")];return f;}
    void Deliver(string id="1",string day=Day)=>Do("Entregar",F("Pedido",id,"Data",day));
    void BaseStock(string paid="0"){Raw();Buy(paid:paid);Product("Pão de queijo");Recipe("1");Job();}
    [Fact]public void FrozenStockCreditPurchaseAndDelivery(){
        BaseStock();Finish();Do("Pedido",OrderInput());
        Do("Reservar",F("Item do pedido","1","Quantidade","3"));Assert.Equal(3*Scale,N("SELECT sum(qty) FROM reservation"));
        Deliver();Assert.Equal(6*Scale,N("SELECT qty FROM finished"));Assert.Equal(6000,N("SELECT variable FROM finished"));
        Assert.Equal(4000,N("SELECT sum(variable) FROM journal WHERE kind='CPV'"));Assert.Equal(0,N("SELECT sum(cash) FROM journal"));Assert.Equal(12000,N("SELECT sum(gross) FROM journal"));Assert.Equal(20000,N("SELECT amount FROM bill WHERE source='Compra'"));
        Assert.Throws<InvalidOperationException>(()=>Deliver());Assert.Throws<InvalidOperationException>(()=>Finish());
        Assert.Equal(10000,N("SELECT sum(value) FROM rawmove"));
    }
    [Fact]public void PaidPurchaseHasZeroCpv(){Raw();Buy(paid:"200");Assert.Equal(-20000,N("SELECT sum(cash) FROM journal"));Assert.Equal(20000,N("SELECT sum(value) FROM rawmove"));Assert.Equal(0,N("SELECT sum(variable) FROM journal"));}
    [Fact]public void MovingAverageAndHistoricalCost(){
        BaseStock();Finish();Buy("300");Do("Movimento de insumo",F("Lote de insumo","1","Data",Day,"Tipo","Perda","Quantidade","1500","Motivo","Perda pesada"));
        Assert.Equal(10000,N("SELECT variable FROM batch"));Assert.Equal(36000,N("SELECT sum(value) FROM rawmove"));Assert.Equal(4000,N("SELECT sum(expense) FROM journal"));
    }
    [Fact]public void NestedBriocheScalingAndVersionSafety(){
        Raw();Buy("20",factor:"1");Raw("Caixa","un");Buy("10",mat:"2",qty:"10",factor:"1",unit:"un");Product("Recheio","Base","g");Product("Brioche 500 g","Encomenda");Recipe("1","200","200");
        var f=F("Produto ou base","2","Rendimento","6","Capacidade da fornada","6","Estado","Ativa");f.Tables["Composição"]=[F("Base","1","Quantidade","200"),F("Insumo","2","Quantidade","6")];Do("Ficha técnica",f);
        var plan=b.Db.Read(s=>Business.ScaleRecipe(s,2,18));Assert.Equal(3,plan.Batches);Assert.Equal(18,plan.Planned);Assert.Equal(600,plan.Needs[0].Quantity);Assert.Equal(18,plan.Needs[1].Quantity);Assert.Equal(30,plan.MaterialsCost);
        Assert.Equal(4,b.Db.Read(s=>Business.ScaleRecipe(s,1,200)).MaterialsCost);Recipe("1","200","400");Assert.Equal(4,b.Db.Read(s=>Business.ScaleRecipe(s,1,200)).MaterialsCost);
        Assert.Throws<InvalidOperationException>(()=>Recipe("1","200","200",baseId:"1"));
    }
    [Fact]public void InsufficientExpiredFefoAndAtomicRollback(){
        Raw();Buy("20",factor:"1",expiry:"2024-03-01");Product("Focaccia","Encomenda");Recipe("1","6","200");Job("1","6");Assert.Throws<InvalidOperationException>(()=>Finish("6"));Assert.Equal(0,N("SELECT count(*) FROM batch"));
        Buy("20",factor:"1",expiry:"2024-03-04");Finish("6",expiry:"2024-03-04");Assert.Equal(800*Scale,N("SELECT qty FROM rawlot WHERE id=2"));
        Do("Pedido",OrderInput("7"));Assert.Throws<InvalidOperationException>(()=>Deliver());Assert.Equal(0,N("SELECT count(*) FROM reservation"));
        Do("Pedido",OrderInput("2"));Assert.Throws<InvalidOperationException>(()=>Deliver("2","2024-03-05"));Assert.Equal(6*Scale,N("SELECT qty FROM finished"));
    }
    [Fact]public void JitDepositPartialReceiptAndReturn(){
        Raw();Buy();Product("Focaccia","Encomenda");Do("Equipamento",F("Nome","Forno","Capacidade","6","Origem do consumo","Não informado","Critério","Por lote"));
        var f=F("Produto ou base","1","Rendimento","6","Capacidade da fornada","6","Estado","Ativa");f.Tables["Composição"]=[F("Insumo","1","Quantidade","600")];f.Tables["Etapas"]=[F("Etapa","Fornear","Ativo (min)","10","Passivo (min)","15","Equipamento","1")];Do("Ficha técnica",f);
        Do("Pessoa",F("Nome","Cliente de teste","Tipo","Cliente"));Do("Pedido",OrderInput("6","20","1"));Assert.Equal(0,N("SELECT sum(gross) FROM journal"));
        Job("1","6","1");Do("Programar etapa",F("Ordem","1","Número da etapa","1","Data",Day,"Hora inicial","10:00","Carga do recurso","6"));
        Finish("6");Assert.Equal(6*Scale,N("SELECT qty FROM reservation"));Deliver();
        Do("Liquidar conta",F("Título","2","Data",Day,"Valor","100","Conta","Caixa","Meio","PIX"),"parcial");
        Assert.Throws<InvalidOperationException>(()=>Do("Liquidar conta",F("Título","2","Data",Day,"Valor","100","Conta","Caixa","Meio","PIX"),"parcial"));
        Assert.Equal(6000,N("SELECT amount-settled FROM bill WHERE id=2"));Assert.Equal(12000,N("SELECT sum(cash) FROM journal"));
        Do("Cancelar ou devolver",F("Pedido","1","Data",Day,"Motivo","Devolução integral"));Assert.Equal(0,N("SELECT sum(gross-variable) FROM journal"));Assert.Equal(6*Scale,N("SELECT qty FROM finished"));Assert.Equal(12000,N("SELECT amount FROM bill WHERE source='Reembolso'"));
    }
    [Fact]public void DiscountsFeesAndFixedAllocation(){
        Raw();Buy();Product("Brioche");Recipe("1");Job();Do("Lançamento",F("Tipo","Despesa fixa","Descrição","Aluguel","Valor","200","Data",Day,"Vencimento financeiro",Day));Finish(fixedShare:"50");
        var f=OrderInput();f["Desconto geral"]="3";f["Taxa %"]="2";f.Tables["Itens"][0]["Desconto %"]="10";f.Tables["Itens"][0]["Desconto em R$"]="5";Do("Pedido",f);Deliver();
        Assert.Equal(10000,N("SELECT amount FROM bill WHERE source='Pedido'"));Assert.Equal(2000,N("SELECT sum(absorbed) FROM journal"));Assert.Equal(200,N("SELECT amount FROM bill WHERE source='Encargos da venda'"));Assert.Equal(3000,N("SELECT fixed FROM finished"));Assert.Equal(0,N("SELECT sum(cash) FROM journal"));
    }
    [Fact]public void ScenariosFrozenAndIsolated(){
        BaseStock();var f=F("Nome","Simulação QA","Horizonte (dias)","30","Fixos do período","200");f.Tables["Mix"]=[F("Ficha","1","Volume","24","Preço base","30","Custo base por unidade","12","Ativas por lote","0","Passivas por lote","0","Energia por lote","0")];Do("Cenário",f);
        long Cash()=>N("SELECT sum(cash) FROM journal");long Stock()=>N("SELECT sum(qty) FROM rawmove");var stock=Stock();var cash=Cash();var sales=N("SELECT count(*) FROM sale");
        f["Cenário de referência"]="1";f.Tables["Mix"][0]["Preço Δ %"]="10";f.Tables["Mix"][0]["Perda adicional %"]="10";f.Tables["Mix"][0]["Volume"]="30";Do("Cenário",f);
        Assert.Equal(1,N("SELECT count(DISTINCT snapshot) FROM scenario"));Assert.Equal(stock,Stock());Assert.Equal(cash,Cash());Assert.Equal(sales,N("SELECT count(*) FROM sale"));
        var t=b.Db.Read(s=>Views.Fetch(s,"Cenários",s.Today,s.Today));Assert.Equal(232m,t.Rows[1]["Resultado"]);Assert.NotEqual(t.Rows[1]["Resultado"],t.Rows[0]["Resultado"]);
    }
    [Fact]public void BackupRestoreAndThemePersist(){
        Raw();var settings=F("Tema","Escuro","Destaque HEX","#356C75","Fuso horário","America/Sao_Paulo","Backups mantidos","3","Nome do negócio","Ateliê","Dias de alerta","5","Intervalo de backup","1","Separador CSV",";");Do("Preferências",settings);
        var file=Path.Combine(root,"copia.ga");var backups=new Backups(b.Db);var m=backups.Create(file);Raw("Açúcar");Assert.Equal(2,N("SELECT count(*) FROM material"));backups.Restore(file,backups.Inspect(file).Sha256);
        var restored=new Database(b.Db.PathName);Assert.Equal(1,N("SELECT count(*) FROM material"));Assert.Equal("#356C75",restored.Read(s=>s.Pref("accent","")));Assert.Equal("Escuro",restored.Read(s=>s.Pref("theme","")));Assert.Single(Directory.GetFiles(backups.Folder,"antes-*.ga"));
        Assert.Throws<InvalidOperationException>(()=>backups.Restore(file,"incorreto"));Assert.Equal(m.Sha256,backups.Inspect(file).Sha256);
    }
    [Fact]public void EveryQueryAndExports(){
        BaseStock();Finish();Do("Pedido",OrderInput());Deliver();
        var start=DateOnly.Parse("2024-03-01");var end=start.AddMonths(1).AddDays(-1);
        foreach(var view in Views.All.Keys)b.Db.Read(s=>Views.Fetch(s,view,start,end,search:"teste"));
        var t=b.Db.Read(s=>Views.Metrics(s,start,end));var dir=Environment.GetEnvironmentVariable("GA_QA_EXPORTS")??root;Directory.CreateDirectory(dir);
        foreach(var ext in new[]{"csv","xlsx","pdf"})Exporter.Save(Path.Combine(dir,"DRE-exemplo."+ext),t,"QA • 01/03/2024 a 31/03/2024");
        var csv=File.ReadAllBytes(Path.Combine(dir,"DRE-exemplo.csv"));Assert.Equal(new byte[]{239,187,191},csv[..3]);Assert.Contains("Receita líquida",Encoding.UTF8.GetString(csv));Assert.Contains("120,00",Encoding.UTF8.GetString(csv));
        using var wb=new XLWorkbook(Path.Combine(dir,"DRE-exemplo.xlsx"));Assert.Equal(XLDataType.Number,wb.Worksheet(1).Cell(5,2).DataType);Assert.Equal(120m,wb.Worksheet(1).Cell(5,2).GetValue<decimal>());
        using var pdf=PdfReader.Open(Path.Combine(dir,"DRE-exemplo.pdf"),PdfDocumentOpenMode.Import);Assert.True(pdf.PageCount>=1);
    }
    [Fact]public void LoadBenchmark(){
        var clock=Stopwatch.StartNew();b.Db.Write("QA carga",s=>{
            s.Run("WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<500) INSERT INTO product(name,kind,unit,category,storage,validity) SELECT 'P'||x,'Estocável','un','','','' FROM n");
            s.Run("WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2000) INSERT INTO party(kind,name,contact,address,note) SELECT 'Cliente','C'||x,'','','' FROM n");
            s.Run("WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<5000) INSERT INTO sale(customer,created,promised,method,note,status,delivery,fee,tax,discount) SELECT 1+(x%2000),'2024-03-01','2024-03-02','','','Confirmado',0,'0','0',0 FROM n");
            s.Run("WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<30000) INSERT INTO journal(day,kind,label,account,category,cash,event) SELECT '2024-03-01','QA','Carga','Conta','QA',1,$0 FROM n",s.Event);return 1;});
        var insert=clock.ElapsedMilliseconds;clock.Restart();var rows=b.Db.Read(s=>Views.Fetch(s,"Extrato",new(2024,3,1),new(2024,3,31),page:299));var read=clock.ElapsedMilliseconds;Assert.Equal(100,rows.Rows.Count);
        string result=$"500 produtos, 2.000 clientes, 5.000 pedidos, 30.000 lançamentos. Carga: {insert} ms. Última página do extrato (100 linhas): {read} ms.";log.WriteLine(result);
        var dir=Environment.GetEnvironmentVariable("GA_QA_EXPORTS");if(dir!=null){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"carga.txt"),result);}
    }
}
