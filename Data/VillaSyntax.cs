namespace Artesanal;

public sealed record VillaFlag(int Start,int KeyEnd,int ValueStart,int End,string Key);

public static class VillaSyntax
{
    // Offsets are shared by execution and Tab so spaces inside a value mean the same in both.
    public static List<VillaFlag> Flags(string line){
        var flags=new List<VillaFlag>();bool explicitFlags=false;
        for(int i=0;i<line.Length;){
            if(i>0 && !char.IsWhiteSpace(line[i-1]) || char.IsWhiteSpace(line[i])){i++;continue;}
            int start=i;bool dashed=line[i]=='-';
            if(dashed){
                i++;if(i<line.Length && line[i]=='-')i++;
                if(i<line.Length && !char.IsLetter(line[i]) && !char.IsWhiteSpace(line[i]))continue;
            }else if(explicitFlags || !char.IsLetter(line[i])){i++;continue;}
            int name=i;while(i<line.Length && (char.IsLetterOrDigit(line[i]) || line[i]=='-'))i++;
            int keyEnd=i;
            if(!dashed && (i==line.Length || line[i]!='='))continue;
            if(i<line.Length && !char.IsWhiteSpace(line[i]) && line[i]!='=')continue;
            explicitFlags|=dashed;
            if(flags.Count>0)flags[^1]=flags[^1] with {End=start};
            if(i<line.Length && line[i]=='=')i++;
            while(i<line.Length && char.IsWhiteSpace(line[i]))i++;
            flags.Add(new(start,keyEnd,i,line.Length,line[name..keyEnd].ToLowerInvariant()));
            if(i<line.Length && line[i] is '"' or '\''){
                char quote=line[i++];
                while(i<line.Length){
                    char c=line[i++];
                    if(c=='\\' && i<line.Length && line[i]==quote){i++;continue;}
                    if(c==quote)break;
                }
            }
        }
        return flags;
    }
    public static string Value(string raw){
        var value=raw.Trim();
        if(value.Length==0 || value[0] is not ('"' or '\''))return value;
        char quote=value[0];
        var decoded=new System.Text.StringBuilder();
        for(int i=1;i<value.Length;i++){
            char c=value[i];
            if(c=='\\' && i+1<value.Length && value[i+1]==quote){decoded.Append(quote);i++;}
            else if(c==quote){decoded.Append(value[(i+1)..]);return decoded.ToString().Trim();}
            else decoded.Append(c);
        }
        throw new InvalidOperationException("Feche as aspas nesta linha.");
    }
}
