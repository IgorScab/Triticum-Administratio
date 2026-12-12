using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
namespace Artesanal.Desktop;

public sealed class LocExtension(string key):MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider)=>Locale.T(key);
}
public sealed class Translation : IValueConverter
{
    public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value is string s?Locale.T(s):value;
    public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>Binding.DoNothing;
}
internal static class Locale
{
    internal sealed record Choice(string Code,string Name){public override string ToString()=>Name;}
    internal static readonly Choice[] Choices=[new("pt-BR","Português (Brasil)"),new("zu-ZA","isiZulu"),new("he-IL","עברית"),new("eu-ES","Euskara"),new("cy-GB","Cymraeg"),new("en-US","English (US)"),new("fr-FR","Français"),new("de-DE","Deutsch"),new("it-IT","Italiano"),new("zh-CN","简体中文"),new("ru-RU","Русский"),new("hi-IN","हिन्दी"),new("ja-JP","日本語"),new("ko-KR","한국어")];
    static readonly Lazy<Dictionary<string,string[]>> words=new(()=>{
        using var stream=typeof(App).Assembly.GetManifestResourceStream("Triticum.labels")!;
        using var reader=new StreamReader(stream);
        var dict=new Dictionary<string,string[]>(StringComparer.Ordinal);
        while(reader.ReadLine() is string row){
            if(row.Length==0)continue;
            var values=row.Split('\t');
            if(values.Length!=5)throw new InvalidDataException("Recurso de idioma inválido: "+values[0]);
            dict.Add(values[0],values);
        }
        return dict;
    });
    static readonly Lazy<Dictionary<string,string[]>> extra=new(()=>{
        using var reader=new StreamReader(typeof(App).Assembly.GetManifestResourceStream("Triticum.additional")!);
        var rows=new Dictionary<string,string[]>(StringComparer.Ordinal);
        while(reader.ReadLine() is string row){
            if(row.Length==0)continue;
            var cells=row.Split('|');
            if(cells.Length!=10 || cells.Any(string.IsNullOrWhiteSpace))throw new InvalidDataException(row);
            rows.Add(cells[0],cells);
        }
        return rows;
    });
    static int index;
    public static string Code=>Choices[index].Code;
    public static string T(string key){
        string translated=key;
        if(index is >0 and <5 && words.Value.TryGetValue(key,out var original))translated=original[index];
        if(index>=5 && extra.Value.TryGetValue(key,out var expanded))translated=expanded[index-4];
        return Money.Label(translated);
    }
    static string PathName=>Path.Combine(App.DataDir,"idioma.txt");
    public static void Load(){
        try{if(File.Exists(PathName))Select(File.ReadAllText(PathName).Trim());}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){App.Log(ex);}
        EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,e)=>{
            if(ReferenceEquals(sender,e.OriginalSource) && sender is Window w)w.FlowDirection=Code=="he-IL"?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        }));
    }
    static void Select(string code){
        index=Math.Max(0,Array.FindIndex(Choices,c=>c.Code==code));
        CultureInfo.DefaultThreadCurrentUICulture=CultureInfo.GetCultureInfo(Code);
        CultureInfo.CurrentUICulture=CultureInfo.DefaultThreadCurrentUICulture;
    }
    public static void LoadMoney(Database db){
        var code=db.Read(s=>s.Pref("currencyRegion","pt-BR"));
        Money.SetRegion(Choices.Any(c=>c.Code==code)?code:"pt-BR");
    }
    public static bool Pick(Window owner,Database db){
        var dialog=new LocalDialog(owner,"Idioma","Idioma","Escolha o idioma da interface.");
        var options=dialog.Field("Idioma",new ComboBox{ItemsSource=Choices,SelectedIndex=index,MinWidth=200});
        var regions=Choices.Select(c=>new Choice(c.Code,new RegionInfo(c.Code).ISOCurrencySymbol+" · "+new CultureInfo(c.Code).NativeName)).ToArray();
        var currency=dialog.Field("Moeda",new ComboBox{ItemsSource=regions,SelectedItem=regions.First(c=>c.Code==Money.Region.Name)});
        var existing=db.Read(Backups.HasBusinessData);
        options.SelectionChanged+=(_,_)=>{if(!existing && options.SelectedItem is Choice choice)currency.SelectedItem=regions.First(r=>r.Code==choice.Code);};
        var old=Code;var oldRegion=Money.Region.Name;
        dialog.Action("Aplicar",()=>{
            var choice=(Choice)options.SelectedItem;
            var region=(Choice)currency.SelectedItem;
            if(region.Code!=Money.Region.Name){
                bool reset=new RegionInfo(region.Code).ISOCurrencySymbol!=new RegionInfo(Money.Region.Name).ISOCurrencySymbol && db.Read(Backups.HasBusinessData);
                if(reset && !LocalDialogs.ConfirmCurrency(dialog,Money.Region.Name,region.Code))
                    throw new InvalidOperationException(T("Cancelado"));
                new Backups(db).ChangeCurrency(region.Code,reset);
                Money.SetRegion(region.Code);
            }
            if(choice.Code==Code)return;
            var temp=PathName+".tmp";
            File.WriteAllText(temp,choice.Code);File.Move(temp,PathName,true);Select(choice.Code);
        });
        return dialog.ShowDialog()==true && (old!=Code || oldRegion!=Money.Region.Name);
    }
}
