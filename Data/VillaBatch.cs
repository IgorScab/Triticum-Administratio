using System.Text;

namespace Artesanal;

public record VillaLine(int Number,string Command,List<KeyValuePair<string,string>> Options,bool Help);
public record VillaOperation(string Name,Input Fields,string Description);

public static class VillaBatch
{
    public static List<VillaLine> Parse(string text){
        var result=new List<VillaLine>();
        int lineNumber=0;
        foreach(var raw in text.ReplaceLineEndings("\n").Split('\n')){
            lineNumber++;
            if(string.IsNullOrWhiteSpace(raw) || raw.TrimStart().StartsWith('#'))continue;
            try{
                var flags=VillaSyntax.Flags(raw);
                string command=raw[..(flags.Count==0?raw.Length:flags[0].Start)].Trim();
                var options=new List<KeyValuePair<string,string>>();
                bool help=false;
                foreach(var flag in flags){
                    var value=VillaSyntax.Value(raw[flag.ValueStart..flag.End]);
                    if(flag.Key is "h" or "help"){
                        Rules.Require(value.Length==0,"A opção -h não recebe valor.");help=true;continue;
                    }
                    Rules.Require(flag.Key.Length>0,"Informe o nome da opção após o hífen.");
                    Rules.Require(value.Length>0,"Informe um valor para -"+flag.Key+".");
                    options.Add(new(flag.Key,value));
                }
                result.Add(new(lineNumber,command,options,help));
            }catch(Exception ex){throw new InvalidOperationException($"Linha {lineNumber}: {ex.Message}",ex);}
        }
        Rules.Require(result.Count>0,"Digite um comando ou use -h.");return result;
    }
    public static List<string> Run(Database db,IReadOnlyList<VillaLine> lines,Func<Session,VillaLine,VillaOperation> resolve,
        string token,IReadOnlyList<string>? approved=null){
        using var connection=db.Connect();using var tx=connection.BeginTransaction(deferred:false);
        var session=new Session(connection);var results=new List<string>();
        foreach(var line in lines){
            try{
                var op=resolve(session,line);
                var message=Database.Audited(session,op.Name,s=>Business.Apply(s,op.Name,op.Fields),token+":"+line.Number);
                if(op.Name=="Pedido"){
                    var sale=session.One("SELECT id,promised FROM sale WHERE id=(SELECT max(id) FROM sale)");
                    var net=session.Rows("SELECT price,qty,discount FROM saleitem WHERE sale=$0",sale.I("id")).Sum(r=>Rules.Cents(r.I("price")/100m*Rules.Qty(r.I("qty")))-r.I("discount"))-session.Num("SELECT discount FROM sale WHERE id=$0",sale.I("id"));
                    message=PublicCodes.Format("PD",sale.I("id"))+" · "+sale.S("promised")+" · "+Rules.Currency(net);
                }
                results.Add($"{line.Number}. {op.Description} → {message}");
            }catch(Exception ex){throw new InvalidOperationException($"Linha {line.Number}: {ex.Message}",ex);}
        }
        if(approved!=null){
            Rules.Require(results.SequenceEqual(approved),"Os dados mudaram desde a prévia. Revise o lote novamente.");
            tx.Commit();
        }else tx.Rollback();
        return results;
    }
}
