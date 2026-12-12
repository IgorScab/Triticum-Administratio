using System.Data;
using Microsoft.Data.Sqlite;
using Xunit;
using static Artesanal.Rules;
namespace Artesanal.Tests;
public partial class IntegrationTests
{
    [Fact]public void LegacyMigrationPreservesRowsAndBacksUp(){
        var legacy=Path.Combine(root,"historico.sqlite");using(var c=new SqliteConnection("Data Source="+legacy+";Pooling=false")){
            c.Open();using var cmd=c.CreateCommand();using var resource=typeof(Database).Assembly.GetManifestResourceStream("Data.Migrations.001.sql")!;using var reader=new StreamReader(resource);
            cmd.CommandText=reader.ReadToEnd()+" PRAGMA application_id=1195463217;INSERT INTO material(name,kind,unit,category,location,minimum) VALUES('Histórico','Ingrediente','g','','',0);";cmd.ExecuteNonQuery();}
        var upgraded=new Database(legacy);Assert.Equal(7,upgraded.Read(s=>s.Num("PRAGMA user_version")));Assert.Equal("Histórico",upgraded.Read(s=>s.One("SELECT name FROM material").S("name")));
        var file=Assert.Single(Directory.GetFiles(new Backups(upgraded).Folder,"antes-migracao-*.ga"));var restore=new Backups(upgraded);var m=restore.Inspect(file);Assert.Equal(1,m.Schema);restore.Restore(file,m.Sha256);Assert.Equal(7,upgraded.Read(s=>s.Num("PRAGMA user_version")));
    }
    [Fact]public void ClosingTransfersDepreciationAndCorrections(){
        Do("Lançamento",F("Tipo","Aporte","Data",Day,"Valor","300","Descrição","Capital","Vencimento financeiro",Day,"Liquidado agora","300","Conta","Caixa","Meio","Dinheiro"));
        Do("Transferência",F("Origem","Caixa","Destino","Banco","Valor","100","Data",Day));
        Do("Equipamento",F("Nome","Batedeira QA","Valor do ativo","120","Residual","0","Vida útil (meses)","12","Aquisição",Day,"Gerar investimento","Sim","Critério","Por hora","Origem do consumo","Estimado","Tarifa","1,20","Consumo","2"));
        Do("Depreciação",F("Equipamento","1","Data",Day));Assert.Equal(30000,N("SELECT sum(cash) FROM journal"));Assert.Equal(1000,N("SELECT sum(expense) FROM journal"));Assert.Throws<SqliteException>(()=>Do("Depreciação",F("Equipamento","1","Data",Day)));
        Do("Fechar mês",F("Mês",Day));Assert.Throws<InvalidOperationException>(()=>Do("Transferência",F("Origem","Caixa","Destino","Banco","Valor","5","Data",Day)));Do("Reabrir mês",F("Mês",Day,"Motivo","Teste de correção"));
        var expense=F("Tipo","Despesa fixa","Data",Day,"Valor","20","Descrição","Teste","Vencimento financeiro",Day,"Liquidado agora","7","Conta","Caixa","Meio","PIX");Do("Lançamento",expense);
        var journal=N("SELECT max(id) FROM journal WHERE kind='Liquidação'");Do("Estornar liquidação",F("Liquidação",journal.ToString(),"Data",Day,"Motivo","Duplicado"));
        var id=N("SELECT max(id) FROM journal WHERE kind='Despesa fixa'");Do("Estornar lançamento",F("Lançamento",id.ToString(),"Data",Day,"Motivo","Correção"));Assert.Equal(1000,N("SELECT sum(expense) FROM journal"));Assert.Equal(30000,N("SELECT sum(cash) FROM journal"));
    }
    [Fact]public void DirectSaleAndOverbooking(){
        BaseStock();Finish();Do("Pedido",OrderInput("7"));Do("Reservar",F("Item do pedido","1","Quantidade","7"));Do("Pedido",OrderInput("4"));Assert.Throws<InvalidOperationException>(()=>Do("Reservar",F("Item do pedido","2","Quantidade","4")));
        var count=N("SELECT count(*) FROM sale");Assert.Throws<InvalidOperationException>(()=>Do("Venda avulsa",OrderInput("4","5")));Assert.Equal(count,N("SELECT count(*) FROM sale"));Assert.Equal(0,N("SELECT sum(cash) FROM journal"));
        Do("Venda avulsa",OrderInput("3","90"));Assert.Equal(9000,N("SELECT sum(cash) FROM journal"));Assert.Equal(7*Scale,N("SELECT qty FROM finished"));
    }
    [Fact]public void RateWindowsBlockDoubleTime(){
        BaseStock();Do("Taxas horárias",F("Hora ativa","20","Hora passiva","2","Vigência",Day));
        var f=F("Ordem","1","Data",Day,"Rendimento real","10");f.Tables["Apontamentos de tempo"]=[F("Tipo","Ativo","Início","03/03/2024 08:00","Fim","03/03/2024 10:30"),F("Tipo","Passivo","Início","03/03/2024 10:30","Fim","03/03/2024 11:30")];Do("Concluir produção",f);Assert.Equal(5200,N("SELECT owner FROM batch"));Job();f["Ordem"]="2";Assert.Throws<InvalidOperationException>(()=>Do("Concluir produção",f));Assert.Equal(1,N("SELECT count(*) FROM batch"));
    }
    [Fact]public void OpeningScenarioWithoutRealRecords(){
        var f=F("Nome","Abertura","Horizonte (dias)","30","Capital de giro","200","Investimento inicial","100");f.Tables["Mix"]=[F("Produto hipotético","Hipótese","Preço base","30","Custo base por unidade","12","Volume","24","Capacidade por lote","6","Ativas por lote","1","Passivas por lote","2","Energia por lote","0")];
        Do("Cenário",f);Assert.Equal(0,N("SELECT count(*) FROM product"));Assert.Equal(0,N("SELECT count(*) FROM journal"));Assert.Equal(432m,b.Db.Read(s=>Views.Fetch(s,"Cenários",s.Today,s.Today)).Rows[0]["Contribuição"]);
    }
    [Fact]public void ExactReconciliationAndBatchPerformance(){
        BaseStock();Finish();Do("Venda avulsa",OrderInput());
        var a=DateOnly.Parse(Day);var t=b.Db.Read(s=>PerformanceReports.Inventory(s,a,a));Assert.All(t.AsEnumerable(),r=>Assert.Equal(0m,r["Diferença"]));
        Assert.Equal(60m,t.Rows[1]["Encerramento"]);var lots=b.Db.Read(s=>PerformanceReports.BatchMargins(s,a,a,null));Assert.Equal(80m,lots.Rows[0]["Contribuição"]);
    }
    [Fact]public void RecurrentChargesAttachmentAndCatalogHistory(){
        var file=Path.Combine(root,"comprovante.txt");File.WriteAllText(file,"QA");var f=F("Tipo","Despesa fixa","Descrição","Registro com anexo","Valor","12","Data",Day,"Vencimento financeiro",Day,"Comprovante",file);Do("Lançamento",f);Assert.Equal(2,N("SELECT length(content) FROM attachment"));
        Do("Despesa recorrente",F("Descrição","Aluguel","Valor","50","Dia de vencimento","31"));Do("Gerar competência",F("Recorrência","1","Data","2024-02-01"));Assert.Equal("2024-02-29",b.Db.Read(s=>s.One("SELECT due FROM bill WHERE source='Recorrência'").S("due")));Assert.Throws<SqliteException>(()=>Do("Gerar competência",F("Recorrência","1","Data","2024-02-10")));
        Raw();Do("Insumo",F("Editar","1","Nome","Farinha de trigo","Tipo","Ingrediente","Unidade","g","Ativo","Não"));Assert.Equal(1,N("SELECT count(*) FROM adjustment"));
    }
    [Fact]public void ConcurrentReservationsNeverOversell(){
        BaseStock();Finish();Do("Pedido",OrderInput("7"));Do("Pedido",OrderInput("7"));int accepted=0;
        Parallel.ForEach(new[]{"1","2"},id=>{try{Do("Reservar",F("Item do pedido",id,"Quantidade","7"));Interlocked.Increment(ref accepted);}catch(InvalidOperationException){}});
        Assert.Equal(1,accepted);Assert.Equal(7*Scale,N("SELECT sum(qty) FROM reservation WHERE status='Ativa'"));
    }
}
