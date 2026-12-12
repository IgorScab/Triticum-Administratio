using System.Globalization;
using System.Text.Json;
namespace Artesanal;
public sealed partial class Business
{
    static (decimal Active,decimal Passive,List<(string Kind,DateTime Start,DateTime End)> Blocks) ActualTime(Session s,Input f,DateOnly day)
    {
        var blocks=new List<(string Kind,DateTime Start,DateTime End)>();
        foreach(var l in f.Lines("Apontamentos de tempo")){
            DateTime Parse(string k)=>DateTime.ParseExact(l.Text(k),["dd/MM/yyyy HH:mm","yyyy-MM-dd HH:mm"],CultureInfo.InvariantCulture,DateTimeStyles.None);
            var a=Parse("Início");var b=Parse("Fim");Rules.Require(b>a && DateOnly.FromDateTime(b)<=day,"O apontamento deve terminar até a conclusão, após o início.");
            Rules.Require(!blocks.Any(x=>x.Start<b && a<x.End) && s.Num("SELECT count(*) FROM laborblock WHERE start<$0 AND end>$1",b.ToString("yyyy-MM-dd HH:mm"),a.ToString("yyyy-MM-dd HH:mm"))==0,"Período já atribuído ao trabalho ou espera de outro apontamento. Divida os intervalos entre os lotes.");
            blocks.Add((l.Choice("Tipo","Ativo","Passivo"),a,b));
        }
        if(blocks.Count==0){f.Text("Horas ativas");f.Text("Horas passivas");return(f.Non("Horas ativas"),f.Non("Horas passivas"),blocks);}
        decimal Hours(string type)=>blocks.Where(x=>x.Kind==type).Sum(x=>(x.End-x.Start).Ticks/(decimal)TimeSpan.TicksPerHour);
        return (Hours("Ativo"),Hours("Passivo"),blocks);
    }
    static void SupplierLinks(Session s,long material,Input f)
    {
        s.Run("DELETE FROM material_supplier WHERE material=$0",material);
        foreach(var link in f.Lines("Fornecedores possíveis")){
            var id=link.Id("Fornecedor");s.One("SELECT id FROM party WHERE id=$0 AND kind='Fornecedor' AND active=1",id);
            s.Run("INSERT INTO material_supplier(material,supplier,commercial) VALUES($0,$1,$2)",material,id,link.S("Embalagem comercial"));
        }
    }
    static void Attach(Session s,long journal,Input f)
    {
        var path=f.S("Comprovante");if(path=="")return;
        var info=new FileInfo(path);Rules.Require(info.Exists && info.Length<=32*1024*1024,"Selecione um arquivo local de até 32 MB.");
        s.Run("INSERT INTO attachment(journal,name,content) VALUES($0,$1,$2)",journal,info.Name,File.ReadAllBytes(info.FullName));
    }
}
