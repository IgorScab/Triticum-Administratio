using Xunit;

namespace Artesanal.Tests;

public partial class IntegrationTests
{
    [Fact]
    public void ResetClearsLinkedRecordsAndRestoresOriginalBackup()
    {
        var access = new LocalAccess(root);
        access.Save("dona", "senha de teste", "", "");
        BaseStock("200"); Finish(); Do("Pedido", OrderInput()); Deliver();
        b.Db.Write("preferências", s => {
            s.Run("INSERT INTO preference VALUES ('name','Padaria'),('removed-id:material','12')");
            return 0;
        });
        var backups = new Backups(b.Db);
        var count = N("SELECT count(*) FROM audit");
        var path = backups.ClearTestData();
        var tables = b.Db.Read(s => s.Rows("SELECT name FROM sqlite_master WHERE type='table' AND name!='preference'"));
        foreach (var table in tables)
            Assert.Equal(0, N("SELECT count(*) FROM " + table.S("name")));
        Assert.Equal(1, N("SELECT count(*) FROM preference WHERE key='name' AND value='Padaria'"));
        Assert.Equal(0, N("SELECT count(*) FROM preference WHERE key LIKE 'removed-id:%'"));
        Raw(); Assert.Equal(1, N("SELECT id FROM material"));
        Assert.True(access.Accepts("Dona","senha de teste"));
        backups.Restore(path,backups.Inspect(path).Sha256);
        Assert.Equal(count,N("SELECT count(*) FROM audit"));
        Assert.Equal(1,N("SELECT count(*) FROM sale"));
        Assert.True(access.Accepts("dona","senha de teste"));
    }

    [Fact]
    public void BackupFailurePreservesTestRecords()
    {
        Raw(); Buy();
        var backups = new Backups(b.Db);
        File.WriteAllText(backups.Folder, "impede a criação da pasta");
        Assert.ThrowsAny<IOException>(() => backups.ClearTestData());
        Assert.Equal(1,N("SELECT count(*) FROM purchase"));
    }

    [Fact]
    public void ResetRollsBackIfADeleteFails()
    {
        Raw(); Buy();
        b.Db.Write("teste", s => {
            s.Run("CREATE TRIGGER block_reset BEFORE DELETE ON material BEGIN SELECT RAISE(ABORT,'teste'); END");
            return 0;
        });
        Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => new Backups(b.Db).ClearTestData());
        Assert.Equal(1,N("SELECT count(*) FROM purchase"));
        Assert.Equal(1,N("SELECT count(*) FROM rawmove"));
    }

    [Fact]
    public void OptionalSingleLocalLoginCanBeChangedAndDisabled()
    {
        var access = new LocalAccess(root);
        Assert.False(access.Enabled);
        access.Save(" Dona ", "teste 1", "", "");
        Assert.True(new LocalAccess(root).Accepts("dona","teste 1"));
        Assert.False(access.Accepts("dona","Teste 1"));
        Assert.Throws<InvalidOperationException>(() => access.Save("novo","senha 2","dona","erro"));
        Assert.Throws<InvalidOperationException>(() => access.Disable("dona","erro"));
        Assert.True(access.Accepts("dona", "teste 1"));
        access.Save("novo","senha 2","dona","teste 1");
        Assert.False(access.Accepts("dona","teste 1"));
        access.Disable("novo","senha 2");
        Assert.False(access.Enabled);
        File.WriteAllText(Path.Combine(root,"acesso-local.json"), "{}");
        Assert.Throws<InvalidDataException>(() => access.Enabled);
    }
}
