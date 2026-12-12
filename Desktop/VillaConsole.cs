using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace Artesanal.Desktop;

internal sealed class VillaConsole : Window
{
    readonly TextBox editor=new(),output=new();
    readonly TextBlock matches=new(){TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed};
    readonly ScrollViewer screen=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    readonly SolidColorBrush inputInk=new(Color.FromRgb(243,236,222));
    readonly Database db;readonly VillaCatalog commands;readonly Catalog forms;
    VillaMatches? previous;
    string lastSource="",token="";int lastCaret,page;
    List<string>? approved;bool busy,completing;
    public string? Destination{get;private set;}
    public bool SectionRequested{get;private set;}
    public bool Changed{get;private set;}

    public VillaConsole(Window owner,Database database,Catalog catalog){
        db=database;commands=new(catalog);forms=catalog;Owner=owner;Title="Villa Consol";
        Width=Math.Min(860,SystemParameters.WorkArea.Width-32);Height=Math.Min(540,SystemParameters.WorkArea.Height-40);
        MinWidth=420;MinHeight=260;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=new SolidColorBrush(Color.FromRgb(23,21,23));FontFamily=new FontFamily("Consolas");FontSize=15;
        var body=new StackPanel{Margin=new Thickness(18,14,18,14)};screen.Content=body;Content=screen;
        // A bare text host avoids the themed form chrome and its vertically centered caret.
        foreach(var box in new[]{output,editor}){
            var host=new FrameworkElementFactory(typeof(ScrollViewer)){Name="PART_ContentHost"};
            box.Template=new ControlTemplate(typeof(TextBox)){VisualTree=host};
            box.Background=Brushes.Transparent;box.Padding=new Thickness(0);box.Margin=new Thickness(0);
            box.MinHeight=0;box.FontFamily=FontFamily;box.FontSize=15;
            box.AcceptsReturn=true;box.TextWrapping=TextWrapping.Wrap;box.VerticalContentAlignment=VerticalAlignment.Top;
            box.Foreground=inputInk;box.CaretBrush=Brushes.Wheat;box.SelectionBrush=new SolidColorBrush(Color.FromRgb(108,63,77));
            box.SpellCheck.IsEnabled=false;
        }
        output.Foreground=new SolidColorBrush(Color.FromRgb(203,198,192));output.IsReadOnly=true;output.IsTabStop=false;
        AutomationProperties.SetName(output,"Resultado");body.Children.Add(output);
        var prompt=new DockPanel{Margin=new Thickness(0,5,0,0)};body.Children.Add(prompt);
        var dollar=new TextBlock{Text="$",Foreground=Brushes.Wheat,FontFamily=FontFamily,FontSize=15,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,9,0)};
        prompt.Children.Add(dollar);prompt.Children.Add(editor);AutomationProperties.SetName(editor,"Comandos");
        matches.Foreground=output.Foreground;matches.Margin=new Thickness(0,4,0,0);body.Children.Add(matches);
        output.Text="Villa Consol   ·   -h";
        editor.TextChanged+=(_,_)=>{approved=null;HideMatches();};
        PreviewKeyDown+=async(_,e)=>{
            if(e.Key==Key.Escape && !busy){e.Handled=true;Close();return;}
            if(!editor.IsKeyboardFocusWithin)return;
            if(e.Key==Key.Tab && Keyboard.Modifiers==ModifierKeys.None){e.Handled=true;await Complete();}
            else if(e.Key==Key.Enter && Keyboard.Modifiers is ModifierKeys.Control or ModifierKeys.None){
                e.Handled=true;await Run(Keyboard.Modifiers==ModifierKeys.Control);
            }
        };
        Loaded+=(_,_)=>editor.Focus();Closing+=(_,e)=>{if(busy)e.Cancel=true;};
    }
    void Print(string text){
        output.AppendText("\n\n"+text);
        Dispatcher.BeginInvoke(new Action(screen.ScrollToEnd));
    }
    void HideMatches(){previous=null;matches.Visibility=Visibility.Collapsed;}
    void Blink(){
        inputInk.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(Color.FromRgb(135,113,90),TimeSpan.FromMilliseconds(90)){AutoReverse=true,FillBehavior=FillBehavior.Stop});
    }
    async Task Complete(){
        if(busy || completing)return;
        string source=editor.Text;int caret=editor.CaretIndex;
        completing=true;
        try{
            var found=previous;
            if(found==null || source!=lastSource || caret!=lastCaret){
                found=await Task.Run(()=>db.Read(s=>commands.Complete(s,source,caret)));
                if(busy || !IsVisible || editor.Text!=source || editor.CaretIndex!=caret)return;
                page=0;
            }else page=(page+1)%Math.Max(1,(found.Values.Length+7)/8);
            if(found.Values.Length!=1){
                previous=found;lastSource=source;lastCaret=caret;Blink();
                if(found.Values.Length>1){
                    int offset=page*8;
                    matches.Text=string.Join("   ",found.Values.Skip(offset).Take(8))+
                        (found.Values.Length>8?$"\n{offset+1}–{Math.Min(offset+8,found.Values.Length)} / {found.Values.Length}   [Tab]":"");
                    matches.Visibility=Visibility.Visible;matches.BringIntoView();
                }else matches.Visibility=Visibility.Collapsed;
                return;
            }
            string value=found.Values[0];int end=found.Start+found.Length;
            bool addSpace=end==source.Length || !char.IsWhiteSpace(source[end]) && source[end]!='=';
            editor.Select(found.Start,found.Length);editor.SelectedText=value+(addSpace?" ":"");
            editor.CaretIndex=found.Start+value.Length+(addSpace || end<source.Length && source[end]==' '?1:0);
            HideMatches();
        }catch(Exception ex){Print(App.Friendly(ex));}finally{completing=false;}
    }
    async Task Run(bool apply){
        if(busy || string.IsNullOrWhiteSpace(editor.Text))return;
        if(apply && approved==null){Print("Use Enter para revisar o lote.");return;}
        busy=true;editor.IsReadOnly=true;HideMatches();
        bool navigate=false;
        try{
            var lines=VillaBatch.Parse(editor.Text);
            if(!apply){
                approved=null;token=Guid.NewGuid().ToString("N");
                if(lines.Count==1){
                    var line=lines[0];var cmd=line.Command.ToLowerInvariant();
                    if(line.Help || cmd=="ajuda" || cmd.StartsWith("ajuda ")){Print("$ "+editor.Text.Trim()+"\n"+commands.Help(cmd.StartsWith("ajuda ")?cmd[6..]:line.Command));editor.Clear();return;}
                    if(cmd=="agenda" && line.Options.Count==0){Destination="Agenda do dia";SectionRequested=true;navigate=true;return;}
                    if(cmd=="abrir"){
                        if(line.Options.Count!=1 || line.Options[0].Key is not ("acao" or "secao"))throw new InvalidOperationException(commands.Help("abrir"));
                        var arg=line.Options[0];SectionRequested=arg.Key=="secao";
                        var names=SectionRequested?forms.pages.Keys.AsEnumerable():forms.pages.Values.SelectMany(p=>p[1]).Concat(forms.forms.Keys);
                        Destination=names.Append("Configurações").FirstOrDefault(n=>VillaCatalog.Slug(n)==VillaCatalog.Slug(arg.Value))??throw new InvalidOperationException("Destino desconhecido. Consulte o manual.");
                        navigate=true;return;
                    }
                    if(line.Options.Count==0 && commands.FormName(cmd) is string form){Destination=form;navigate=true;return;}
                }
                if(lines.Any(l=>l.Help || l.Options.Count==0))throw new InvalidOperationException("Use ajuda e navegação separadamente dos lançamentos.");
            }
            var results=await Task.Run(()=>VillaBatch.Run(db,lines,commands.ResolveLine,token,apply?approved:null));
            if(apply){Changed=true;approved=null;editor.Clear();Print("Gravado\n"+string.Join("\n",results));}
            else{approved=results;Print("Prévia\n"+string.Join("\n",results)+"\nCtrl+Enter para gravar.");}
        }catch(Exception ex){approved=null;Print("erro: "+App.Friendly(ex));}
        finally{busy=false;editor.IsReadOnly=false;if(navigate)Close();}
    }
}
