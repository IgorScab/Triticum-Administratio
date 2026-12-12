using System.Globalization;
using Microsoft.Data.Sqlite;
namespace Artesanal;

public sealed class Row : Dictionary<string,object?>
{
    public Row() : base(StringComparer.OrdinalIgnoreCase) {}
    public long I(string key) => Convert.ToInt64(this[key] ?? 0, CultureInfo.InvariantCulture);
    public string S(string key) => Convert.ToString(this[key], CultureInfo.InvariantCulture) ?? "";
    public decimal D(string key) => decimal.Parse(S(key), CultureInfo.InvariantCulture);
    public long? N(string key) => this[key] == null ? null : I(key);
}
public sealed class Session(SqliteConnection connection)
{
    public long Event {get;set;}
    private SqliteCommand Command(string sql, object?[] args)
    {
        var cmd = connection.CreateCommand(); cmd.CommandText = sql;
        for (int i=0;i<args.Length;i++)
        {
            object? value=args[i];
            if(value is decimal n) value=n.ToString(CultureInfo.InvariantCulture);
            if(value is DateOnly d) value=Rules.Iso(d);
            cmd.Parameters.AddWithValue("$"+i,value??DBNull.Value);
        }
        return cmd;
    }
    public void Run(string sql,params object?[] args) { using var cmd=Command(sql,args); cmd.ExecuteNonQuery(); }
    public long Add(string sql,params object?[] args)
    {
        const string prefix="INSERT INTO ";
        int start=sql.IndexOf('(');
        if(sql.StartsWith(prefix,StringComparison.Ordinal) && start>prefix.Length){
            var table=sql[prefix.Length..start];
            if(Business.Removable.Values.Any(spec=>spec.Table==table)){
                var floor=Num("SELECT CAST(value AS INTEGER) FROM preference WHERE key=$0","removed-id:"+table);
                if(floor>0){
                    var next=checked(Math.Max(floor,Num($"SELECT max(id) FROM {table}"))+1);
                    sql=sql.Insert(start+1,"id,").Replace(" VALUES("," VALUES($"+args.Length+",",StringComparison.Ordinal);
                    args=[..args,next];
                }
            }
        }
        Run(sql,args);return Num("SELECT last_insert_rowid()");
    }
    public long Num(string sql,params object?[] args) { using var cmd=Command(sql,args); var n=cmd.ExecuteScalar(); return n is null or DBNull ? 0 : Convert.ToInt64(n,CultureInfo.InvariantCulture); }
    public List<Row> Rows(string sql,params object?[] args)
    {
        using var cmd=Command(sql,args); using var reader=cmd.ExecuteReader(); var rows=new List<Row>();
        while(reader.Read()){var row=new Row(); for(int i=0;i<reader.FieldCount;i++) row[reader.GetName(i)]=reader.IsDBNull(i)?null:reader.GetValue(i); rows.Add(row);}
        return rows;
    }
    public Row One(string sql,params object?[] args) => Rows(sql,args).SingleOrDefault() ?? throw new InvalidOperationException("Registro indisponível. Atualize a consulta.");
    public string Pref(string key,string fallback) => Rows("SELECT value FROM preference WHERE key=$0",key).FirstOrDefault()?.S("value") ?? fallback;
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,TimeZoneInfo.FindSystemTimeZoneById(Pref("zone","America/Sao_Paulo"))));
    public void OpenPeriod(DateOnly day) => Rules.Require(Num("SELECT count(*) FROM closing WHERE month=$0",Rules.Iso(day)[..7])==0,"O mês está fechado.");
}

public sealed class Database
{
    public string PathName {get;}
    public Database(string path)
    {
        PathName=Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        using var c=Connect(); var s=new Session(c);
        var v=s.Num("PRAGMA user_version");
        if(v==0)
        {
            Rules.Require(s.Num("SELECT count(*) FROM sqlite_master WHERE type='table'")==0,"Banco desconhecido. Selecione um backup do Triticum.");
            using var tx=c.BeginTransaction();Migrate(s,"001");Migrate(s,"002");Migrate(s,"003");Migrate(s,"004");Migrate(s,"005");Migrate(s,"006");Migrate(s,"007");s.Run("PRAGMA application_id=1195463217");tx.Commit();
        }
        if(v is >=1 and <=6){
            Verify(s,true);
            var folder=Path.Combine(Path.GetDirectoryName(PathName)!,"backups");Directory.CreateDirectory(folder);
            new Backups(this).Create(Path.Combine(folder,"antes-migracao-"+Guid.NewGuid()+".ga"));
            using var tx=c.BeginTransaction();if(v==1)Migrate(s,"002");if(v<=2)Migrate(s,"003");if(v<=3)Migrate(s,"004");if(v<=4)Migrate(s,"005");if(v<=5)Migrate(s,"006");Migrate(s,"007");Verify(s);tx.Commit();
        }
        Verify(s);
    }
    static void Migrate(Session s,string version){using var stream=typeof(Database).Assembly.GetManifestResourceStream("Data.Migrations."+version+".sql")!;using var reader=new StreamReader(stream);s.Run(reader.ReadToEnd());}
    internal static void Verify(Session s,bool allowOld=false)
    {
        Rules.Require(s.Num("PRAGMA application_id")==1195463217 && (s.Num("PRAGMA user_version")==7 || (allowOld && s.Num("PRAGMA user_version") is >=1 and <=6)),"Formato ou versão incompatível do banco.");
        Rules.Require(s.One("PRAGMA quick_check").Values.Single()?.ToString()=="ok" && s.Rows("PRAGMA foreign_key_check").Count==0,"Falha na verificação de integridade do banco.");
    }
    public static (string Theme,string Accent) SavedTheme(Session s)=>(s.Pref("theme","Claro"),s.Pref("accent","#641E32"));

    public static (string Theme,string Accent) LoginTheme(string path){
        if(!File.Exists(path))return ("Claro","#641E32");
        using var c=Open(path,readOnly:true);
        return SavedTheme(new Session(c));
    }
    internal SqliteConnection Connect() => Open(PathName);
    internal static SqliteConnection Open(string path,bool readOnly=false)
    {
        var c=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=path,Pooling=false,ForeignKeys=true,Mode=readOnly?SqliteOpenMode.ReadOnly:SqliteOpenMode.ReadWriteCreate,DefaultTimeout=8}.ToString());
        c.Open();
        c.CreateFunction<string?,string,bool>("pt_contains",Views.ContainsText,isDeterministic:true);
        c.CreateCollation("PTBR",(a,b)=>Rules.Br.CompareInfo.Compare(a,b,CompareOptions.IgnoreCase));
        c.CreateFunction<string,string,string>("local_day",(instant,zone)=>
            TimeZoneInfo.ConvertTime(DateTimeOffset.Parse(instant,CultureInfo.InvariantCulture),TimeZoneInfo.FindSystemTimeZoneById(zone)).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
        return c;
    }
    public T Read<T>(Func<Session,T> action)
    {
        using var c=Connect(); using var tx=c.BeginTransaction(deferred:true);
        var result=action(new Session(c)); tx.Commit(); return result;
    }
    public T Write<T>(string action,Func<Session,T> operation,string? token=null)
    {
        using var c=Connect(); using var tx=c.BeginTransaction();
        var value=Audited(new Session(c),action,operation,token);
        tx.Commit();return value;
    }
    internal static T Audited<T>(Session s,string action,Func<Session,T> operation,string? token)
    {
        if(token!=null) Rules.Require(s.Num("SELECT count(*) FROM audit WHERE token=$0",token)==0,"Esta operação já foi registrada.");
        s.Event=s.Add("INSERT INTO audit(token,at,actor,action) VALUES($0,$1,$2,$3)",token??Guid.NewGuid().ToString(),DateTimeOffset.UtcNow.ToString("O"),Environment.UserName,action);
        var value=operation(s); s.Run("UPDATE audit SET detail=$0 WHERE id=$1",Convert.ToString(value,CultureInfo.InvariantCulture),s.Event);
        return value;
    }
}
