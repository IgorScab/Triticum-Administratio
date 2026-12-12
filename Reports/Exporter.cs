using ClosedXML.Excel;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using System.Data;
using System.Globalization;
using System.Text;
namespace Artesanal.Reports;

public static class Exporter
{
    static readonly CultureInfo Br=CultureInfo.GetCultureInfo("pt-BR");
    static string Format(DataColumn c,object value)=>value switch{long id when PublicCodes.Prefix(c.Table!.TableName,c.ColumnName) is string prefix=>PublicCodes.Format(prefix,id),DBNull=>"—",DateTime d=>d.ToString("dd/MM/yyyy",Br),decimal n when Equals(c.ExtendedProperties["format"],"C2")=>Money.Format(n),decimal n=>n.ToString((string?)c.ExtendedProperties["format"]??"0.00####",Br),_=>Convert.ToString(value,Br)??""};
    public static void Save(string path,DataTable data,string period,char separator=';')
    {
        var dest=Path.GetFullPath(path);var ext=Path.GetExtension(dest).ToLowerInvariant();
        var tmp=Path.Combine(Path.GetDirectoryName(dest)!,Guid.NewGuid()+ext);
        try{switch(ext){case ".csv":Csv(tmp,data,period,separator);break;case ".xlsx":Excel(tmp,data,period);break;case ".pdf":Pdf(tmp,data,period);break;default:throw new InvalidOperationException("Formato desconhecido.");}File.Move(tmp,dest,true);}
        finally{File.Delete(tmp);}
    }
    static void Csv(string path,DataTable data,string period,char sep)
    {
        using var writer=new StreamWriter(path,false,new UTF8Encoding(true));
        string Cell(string s)=>"\""+s.Replace("\"","\"\"")+"\"";
        void Line(IEnumerable<string> values)=>writer.WriteLine(string.Join(sep,values.Select(Cell)));
        Line([data.TableName,period]);var cols=data.Columns.Cast<DataColumn>().ToArray();Line(cols.Select(c=>Money.Label(c.ColumnName)));
        foreach(DataRow r in data.Rows)Line(cols.Select(c=>{var text=Format(c,r[c]);return r[c] is string && text.TrimStart().StartsWithAny("=+-@")?"'"+text:text;}));
    }
    static bool StartsWithAny(this string text,string chars)=>text.Length>0 && chars.Contains(text[0]);
    static void Excel(string path,DataTable data,string period)
    {
        using var wb=new XLWorkbook();var sheet=wb.AddWorksheet("Relatório");sheet.Cell(1,1).Value=data.TableName;sheet.Cell(2,1).Value=period;
        var cols=data.Columns.Cast<DataColumn>().ToArray();
        for(int i=0;i<cols.Length;i++)sheet.Cell(4,i+1).Value=Money.Label(cols[i].ColumnName);
        for(int r=0;r<data.Rows.Count;r++)for(int i=0;i<cols.Length;i++){
            var cell=sheet.Cell(r+5,i+1);var val=data.Rows[r][i];switch(val){
                case DBNull:break;case DateTime d:cell.Value=d;cell.Style.DateFormat.Format="dd/mm/yyyy";break;
                case decimal n:cell.Value=n;cell.Style.NumberFormat.Format=Equals(cols[i].ExtendedProperties["format"],"C2")?"\""+Money.Symbol+"\" #,##0.00;[Red]-\""+Money.Symbol+"\" #,##0.00":"#,##0.00####";break;
                case long l when PublicCodes.Prefix(data.TableName,cols[i].ColumnName) is string prefix:cell.Value=PublicCodes.Format(prefix,l);break;case long l:cell.Value=l;break;case int k:cell.Value=k;break;default:cell.Value=val.ToString();break;}
        }
        sheet.Row(1).Style.Font.Bold=true;sheet.Row(1).Style.Font.FontSize=16;
        var header=sheet.Range(4,1,4,Math.Max(1,cols.Length));header.Style.Fill.BackgroundColor=XLColor.FromHtml("#F2E6E9");header.Style.Font.FontColor=XLColor.FromHtml("#641E32");header.Style.Font.Bold=true;
        sheet.Columns().AdjustToContents(4,Math.Max(4,data.Rows.Count+4),10,64);for(int i=0;i<cols.Length;i++)if(cols[i].DataType==typeof(string))sheet.Column(i+1).Style.Alignment.WrapText=true;
        for(int r=0;r<data.Rows.Count;r++){
            var lines=cols.Select((c,i)=>c.DataType==typeof(string)?Math.Max(1,(int)Math.Ceiling((data.Rows[r][i].ToString()?.Length??0)/Math.Max(1,sheet.Column(i+1).Width-2))):1).Max();
            sheet.Row(r+5).Height=Math.Min(409,Math.Max(18,lines*16));
        }
        sheet.SheetView.FreezeRows(4);wb.SaveAs(path);
    }
    static void Pdf(string path,DataTable data,string period)
    {
        _ = WindowsFonts.Value;using var doc=new PdfDocument();doc.Info.Title=data.TableName;
        var small=new XFont("Arial",9);var bold=new XFont("Arial",9,XFontStyleEx.Bold);var title=new XFont("Arial",18,XFontStyleEx.Bold);
        var ink=new XSolidBrush(XColor.FromArgb(100,30,50));var cols=data.Columns.Cast<DataColumn>().ToArray();
        // Wide tables repeat their identifying column on each horizontal panel.
        var groups=cols.Length<=5?new[]{cols}:cols.Skip(1).Chunk(4).Select(g=>new[]{cols[0]}.Concat(g).ToArray()).ToArray();
        foreach(var group in groups){
            XGraphics? g=null;double y=0;var widths=group.Select(c=>Money.Label(c.ColumnName).Contains("origem",StringComparison.OrdinalIgnoreCase)?2.7:c.DataType==typeof(string)?1.55:1.0).ToArray();var sum=widths.Sum();
            for(int i=0;i<widths.Length;i++)widths[i]=widths[i]/sum*770;
            void NewPage(){
                g?.Dispose();var page=doc.AddPage();page.Size=PageSize.A4;page.Orientation=PageOrientation.Landscape;g=XGraphics.FromPdfPage(page);
                g.DrawString(data.TableName,title,ink,34,42);g.DrawString(period,small,XBrushes.Black,34,62);g.DrawString("Triticum   •   "+doc.PageCount,small,ink,34,571);
                y=81;double x=34;for(int i=0;i<group.Length;i++){g.DrawString(Money.Label(group[i].ColumnName),bold,ink,x,y);x+=widths[i];}y+=10;g.DrawLine(XPens.LightGray,34,y,804,y);y+=16;
            }
            NewPage();if(data.Rows.Count==0)g!.DrawString("Nenhum registro no período.",small,XBrushes.Black,34,y);
            foreach(DataRow row in data.Rows){
                var lines=new List<List<string>>();for(int i=0;i<group.Length;i++){
                    var text=Format(group[i],row[group[i]]);var cell=new List<string>();var line="";
                    foreach(var word in text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)){
                        string joined=line.Length==0?word:line+" "+word;
                        if(g!.MeasureString(joined,small).Width<=widths[i]-9){line=joined;continue;}
                        if(line.Length>0)cell.Add(line);line="";
                        foreach(var ch in word){if(line.Length>0 && g.MeasureString(line+ch,small).Width>widths[i]-9){cell.Add(line);line="";}line+=ch;}
                    }
                    cell.Add(line);lines.Add(cell);
                }
                for(int n=0;n<lines.Max(x=>x.Count);n++){if(y>535)NewPage();double x=34;for(int i=0;i<group.Length;i++){if(n<lines[i].Count)g!.DrawString(lines[i][n],small,XBrushes.Black,x,y);x+=widths[i];}y+=13;}y+=5;
            }g?.Dispose();
        }doc.Save(path);
    }
    static readonly Lazy<bool> WindowsFonts=new(()=>PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows=true);
}
