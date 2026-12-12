using System.Globalization;
namespace Artesanal.Desktop;

internal sealed record VillaMatches(int Start,int Length,string[] Values);
internal sealed partial class VillaCatalog
{
    public VillaMatches Complete(Session session,string text,int caret){
        int start=caret;while(start>0 && text[start-1] is not ('\n' or '\r'))start--;
        int end=caret;while(end<text.Length && text[end] is not ('\n' or '\r'))end++;
        string line=text[start..end];int pos=caret-start;
        var flags=VillaSyntax.Flags(line);
        int commandEnd=flags.Count>0?flags[0].Start:line.Length;
        string command=line[..commandEnd].Trim();
        var current=flags.LastOrDefault(f=>f.Start<=pos);
        int replace=start,length=0;
        string fragment="",key="";
        VillaMatches Matches(IEnumerable<string> candidates,string prefix,bool values=false){
            var literal=prefix.Trim().TrimStart('"','\'');
            var matches=candidates.Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(value=>Rules.Br.CompareInfo.IsPrefix(value,literal,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace))
                .Order(StringComparer.OrdinalIgnoreCase).Select(value=>values && (VillaSyntax.Flags(value).Count>0 || value.StartsWith('"') || value.StartsWith('\''))?
                    "\""+value.Replace("\"","\\\"")+"\"":value).ToArray();
            return new(replace,length,matches);
        }
        if(line.TrimStart().StartsWith('#'))return new(start+pos,0,[]);
        if(current==null){
            var before=line[..pos];var typed=before.Trim();
            if(before.Length==0 || !char.IsWhiteSpace(before[^1]) || FormName(typed)==null && typed is not ("abrir" or "agenda")){
                int indent=before.Length-before.TrimStart().Length;replace=start+indent;length=Math.Max(0,line[..commandEnd].TrimEnd().Length-indent);
                return Matches(Commands,typed);
            }
            command=typed;replace=start+pos;
        }else if(pos<=current.KeyEnd){
            replace=start+current.Start;length=current.KeyEnd-current.Start;
            fragment="-"+line[current.Start..pos].TrimStart('-');
        }else{
            int valueStart=Math.Min(current.ValueStart,pos);
            replace=start+valueStart;length=Math.Max(0,line[valueStart..current.End].TrimEnd().Length);
            fragment=line[valueStart..pos].TrimStart();key=current.Key;
        }
        command=command.ToLowerInvariant();
        if(command=="abrir"){
            if(key=="secao")return Matches(catalog.pages.Keys.Append("Configurações"),fragment,true);
            if(key=="acao")return Matches(catalog.forms.Keys.Concat(catalog.pages.Values.SelectMany(p=>p[1])).Append("Configurações"),fragment,true);
            return Matches(["-acao","-secao","-h"],fragment);
        }
        var op=FormName(command);
        if(op==null)return Matches(["-h"],fragment);
        var form=catalog.forms[op];var fields=form.fields.Select(Field.Parse).ToList();
        if(key=="linha")return Matches(form.grids,fragment,true);
        string? group=null;
        foreach(var flag in flags.Where(f=>f.Start<(current?.Start??pos))){
            if(flag.Key=="linha")group=VillaSyntax.Value(line[flag.ValueStart..flag.End]);
            if(op is "Pedido" or "Venda avulsa" && Flag(flag.Key,op)=="produto")group="Itens";
        }
        var grid=form.grids.FirstOrDefault(g=>Slug(g)==Slug(group??""));
        if(grid!=null)fields.InsertRange(0,catalog.tables[grid].Split(';').Select(Field.Parse));
        else if(op is "Pedido" or "Venda avulsa")fields.AddRange(catalog.tables["Itens"].Split(';').Select(Field.Parse));
        if(key.Length==0){
            var options=fields.Select(f=>"-"+Slug(f.Name)).Append("-h");
            if(form.grids.Length>0)options=options.Append("-linha");
            if(grid=="Composição")options=options.Append("-gramas");
            if(op=="Pedido")options=options.Concat(["-entrega","-preco"]);
            foreach(var alias in new[]{"c","p","q","f","d"}){
                if(fields.Any(f=>Slug(f.Name)==Flag(alias,op)))options=options.Append("-"+alias);
            }
            return Matches(options,fragment);
        }
        var field=fields.FirstOrDefault(f=>Slug(f.Name)==Flag(key,op));
        if(field==null)return new(replace,length,[]);
        if(field.Date)return Matches(["hoje","amanhã"],fragment,true);
        if(field.Lookup is not string lookup)return Matches(field.Choices,fragment,true);
        var picks=Lookups.Get(session,lookup).Where(p=>p.Id.HasValue).ToList();
        var prefix=ReferenceTypes.GetValueOrDefault(lookup);
        if(prefix!=null && fragment.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)){
            var ids=picks.Select(p=>p.Id!.Value);
            if(prefix=="FT"){
                var valid=ids.ToHashSet();ids=session.Rows($"SELECT r.code,v.id FROM recipe_identity r JOIN {Business.CurrentRecipes} v ON v.product=r.product")
                    .Where(r=>valid.Contains(r.I("id"))).Select(r=>r.I("code"));
            }
            var codes=Matches(ids.Select(id=>PublicCodes.Format(prefix,id)),fragment);
            if(codes.Values.Length>0)return codes;
        }
        return Matches(picks.Select(p=>p.Label),fragment,true);
    }
}
