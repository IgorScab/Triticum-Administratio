using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
namespace Artesanal;

public sealed record Manifest(int Schema,DateTimeOffset Created,string Sha256,long Purchases,long Orders,long Batches);
public sealed class Backups(Database db)
{
    public string Folder => Path.Combine(Path.GetDirectoryName(db.PathName)!,"backups");
    public string ClearTestData()
    {
        using var connection=db.Connect();
        using var transaction=connection.BeginTransaction(deferred:false);
        var session=new Session(connection);
        Database.Verify(session);
        var path=Path.Combine(Folder,$"antes-limpeza-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.ga");
        Create(path);
        Inspect(path);
        ClearRecords(session);
        Database.Verify(session);
        transaction.Commit();
        return path;
    }

    public static bool HasBusinessData(Session s) => s.Num("""
        SELECT EXISTS(SELECT 1 FROM party UNION ALL SELECT 1 FROM product UNION ALL SELECT 1 FROM material
          UNION ALL SELECT 1 FROM equipment UNION ALL SELECT 1 FROM sale UNION ALL SELECT 1 FROM journal
          UNION ALL SELECT 1 FROM bill UNION ALL SELECT 1 FROM recurring UNION ALL SELECT 1 FROM rate
          UNION ALL SELECT 1 FROM availability UNION ALL SELECT 1 FROM scenario UNION ALL SELECT 1 FROM closing
          UNION ALL SELECT 1 FROM audit WHERE action NOT IN ('Preferências','Moeda'))
        """)!=0;

    public void ChangeCurrency(string region,bool confirmed)
    {
        var target=new System.Globalization.RegionInfo(region).ISOCurrencySymbol;
        using var connection=db.Connect();
        using var transaction=connection.BeginTransaction(deferred:false);
        var session=new Session(connection);
        var previous=new System.Globalization.RegionInfo(session.Pref("currencyRegion","pt-BR")).ISOCurrencySymbol;
        if(previous!=target && HasBusinessData(session)){
            Rules.Require(confirmed,"Confirme a troca de moeda por escrito.");
            var path=Path.Combine(Folder,"antes-moeda-"+Guid.NewGuid()+".ga");
            Create(path);
            Inspect(path);
            ClearRecords(session);
            session.Run("DELETE FROM preference WHERE key IN ('name','freezer')");
        }
        session.Run("INSERT OR REPLACE INTO preference(key,value) VALUES('currencyRegion',$0)",region);
        Database.Verify(session);
        transaction.Commit();
    }

    static void ClearRecords(Session session)
    {
        session.Run("""
            DELETE FROM attachment; DELETE FROM allocation; DELETE FROM recurrence;
            DELETE FROM adjustment; DELETE FROM journal; DELETE FROM bill;
            DELETE FROM reservation; DELETE FROM finishedmove; DELETE FROM finished;
            DELETE FROM laborblock; DELETE FROM rawmove; DELETE FROM batch;
            DELETE FROM slot; DELETE FROM job; DELETE FROM saleitem; DELETE FROM sale;
            DELETE FROM stage; DELETE FROM equipment; DELETE FROM component;
            DELETE FROM version; DELETE FROM product; DELETE FROM rawlot;
            DELETE FROM purchase; DELETE FROM material_supplier; DELETE FROM material;
            DELETE FROM party; DELETE FROM rate; DELETE FROM availability;
            DELETE FROM closing; DELETE FROM recurring; DELETE FROM scenario; DELETE FROM audit;
            DELETE FROM preference WHERE key LIKE 'removed-id:%' OR key LIKE 'capacity-unit:%' OR key LIKE 'category:%';
            """);
    }
    static string Hash(string path){using var file=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(file));}
    public Manifest Create(string path)
    {
        var dir=Path.GetDirectoryName(Path.GetFullPath(path))!;Directory.CreateDirectory(dir);
        var tmp=Path.Combine(dir,Guid.NewGuid()+".sqlite");var zip=tmp+".zip";
        try{
            using(var source=db.Connect())using(var destination=Database.Open(tmp))source.BackupDatabase(destination);
            Manifest manifest;
            using(var c=Database.Open(tmp,true)){var s=new Session(c);Database.Verify(s,true);manifest=new((int)s.Num("PRAGMA user_version"),DateTimeOffset.UtcNow,Hash(tmp),s.Num("SELECT count(*) FROM purchase"),s.Num("SELECT count(*) FROM sale"),s.Num("SELECT count(*) FROM batch"));}
            using(var archive=ZipFile.Open(zip,ZipArchiveMode.Create)){archive.CreateEntryFromFile(tmp,"negocio.sqlite");using var json=archive.CreateEntry("manifesto.json").Open();JsonSerializer.Serialize(json,manifest);}
            File.Move(zip,path,true);return manifest;
        }finally{File.Delete(tmp);File.Delete(zip);}
    }
    static Manifest Extract(string path,string file)
    {
        using var archive=ZipFile.OpenRead(path);
        using var json=(archive.GetEntry("manifesto.json")??throw new InvalidDataException("Manifesto ausente.")).Open();
        var m=JsonSerializer.Deserialize<Manifest>(json)??throw new InvalidDataException("Manifesto inválido.");
        (archive.GetEntry("negocio.sqlite")??throw new InvalidDataException("Banco ausente.")).ExtractToFile(file);
        Rules.Require(m.Schema is >=1 and <=7 && Hash(file)==m.Sha256,"Versão ou checksum incompatível.");
        using var c=Database.Open(file,true);Database.Verify(new Session(c),true);return m;
    }
    public Manifest Inspect(string path)
    {
        var tmp=Path.Combine(Path.GetDirectoryName(db.PathName)!,Guid.NewGuid()+".tmp");
        try{return Extract(path,tmp);}finally{File.Delete(tmp);}
    }
    public void Restore(string path,string expectedHash)
    {
        var tmp=db.PathName+"."+Guid.NewGuid()+".restore";var rollback=tmp+".previous";
        try{
            var m=Extract(path,tmp);Rules.Require(m.Sha256==expectedHash,"O backup selecionado mudou. Confira novamente.");
            if(m.Schema<7)_=new Database(tmp);
            Directory.CreateDirectory(Folder);Create(Path.Combine(Folder,"antes-restauracao-"+Guid.NewGuid()+".ga"));
            File.Replace(tmp,db.PathName,rollback);
            try{using var c=db.Connect();Database.Verify(new Session(c));}
            catch{File.Replace(rollback,db.PathName,null);throw;}
            File.Delete(rollback);
        }finally{File.Delete(tmp);}
    }
    public void Automatic()
    {
        var settings=db.Read(s=>(Days:int.Parse(s.Pref("backupDays","7")),Keep:int.Parse(s.Pref("retention","5"))));
        if(settings.Days<=0)return;
        Directory.CreateDirectory(Folder);var files=new DirectoryInfo(Folder).GetFiles("auto-*.ga").OrderByDescending(x=>x.LastWriteTimeUtc).ToArray();
        if(files.Length>0 && DateTime.UtcNow-files[0].LastWriteTimeUtc<TimeSpan.FromDays(settings.Days))return;
        Create(Path.Combine(Folder,"auto-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+".ga"));
        foreach(var f in files.Skip(settings.Keep-1))f.Delete();
    }
}
