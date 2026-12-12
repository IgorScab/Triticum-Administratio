using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
namespace Artesanal.Desktop;
public partial class App : Application
{
    public static string Release => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(App).Assembly)!.InformationalVersion;
    Mutex? gate;public static string DataDir {get;private set;}="";
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);CultureInfo.DefaultThreadCurrentCulture=Rules.Br;CultureInfo.DefaultThreadCurrentUICulture=Rules.Br;
        DataDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GestaoArtesanal");
        if(e.Args is ["--dados",var dir])DataDir=Path.GetFullPath(dir);
        try{
            var key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(DataDir.ToUpperInvariant())));
            gate=new Mutex(true,"Local\\GestaoArtesanal-"+key,out var first);if(!first){MessageBox.Show("O banco já está aberto em outra janela.");Shutdown();return;}
            DispatcherUnhandledException+=(_,args)=>{Log(args.Exception);MessageBox.Show(Friendly(args.Exception),"Triticum");args.Handled=true;};
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            Current.Resources[typeof(System.Windows.Controls.ComboBox)]=Current.Resources["LightComboBox"];
            Locale.Load();
            var access=new LocalAccess(DataDir);
            var databasePath=Path.Combine(DataDir,"negocio.sqlite");
            if(access.Enabled){
                var loginTheme=Database.LoginTheme(databasePath);
                ApplyTheme(loginTheme.Theme,loginTheme.Accent);
                if(!LocalDialogs.SignIn(access)){Shutdown();return;}
            }
            var opening=new SproutWindow();
            opening.Show();
            var animation=Task.Delay(SystemParameters.ClientAreaAnimation?1450:200);
            var db=await Task.Run(()=>new Database(databasePath));
            Locale.LoadMoney(db);
            var settings=db.Read(Database.SavedTheme);
            ApplyTheme(settings.Item1,settings.Item2);var window=new MainWindow(new Business(db));MainWindow=window;
            try{await Task.Run(()=>new Backups(db).Automatic());}catch(Exception ex){Log(ex);window.Model.Status="Backup periódico pendente. "+Friendly(ex);}
            await animation;
            if(!opening.IsVisible){Shutdown();return;}
            ShutdownMode=ShutdownMode.OnMainWindowClose;window.Show();opening.Close();
        }catch(Exception ex){Log(ex);MessageBox.Show(Friendly(ex),"Não foi possível abrir o Triticum");Shutdown(1);}
    }
    protected override void OnExit(ExitEventArgs e){gate?.Dispose();base.OnExit(e);}
    public static void Log(Exception ex){try{Directory.CreateDirectory(Path.Combine(DataDir,"logs"));File.AppendAllText(Path.Combine(DataDir,"logs","aplicacao.log"),$"{DateTimeOffset.UtcNow:O} {ex.GetType().Name} {ex.HResult} {ex.StackTrace}\n");}catch(IOException){}catch(UnauthorizedAccessException){}}
    public static string Friendly(Exception ex)=>Locale.T(ex switch{Microsoft.Data.Sqlite.SqliteException se when se.SqliteErrorCode==19=>"Já existe um registro com essa identificação ou a operação viola o vínculo com o histórico.",Microsoft.Data.Sqlite.SqliteException se when se.SqliteErrorCode is 5 or 6=>"O banco está ocupado. Tente novamente.",UnauthorizedAccessException=>"Acesso negado. Escolha uma pasta com permissão de gravação.",FormatException=>"Formato inválido. Confira os números, as datas e o horário HH:mm.",OverflowException=>"O valor excede a precisão suportada.",_=>ex.Message});
    public static void ApplyTheme(string theme,string hex)
    {
        var dark=theme=="Escuro";
        // Let WPF theme the native templates too, including calendar and dropdown popups.
#pragma warning disable WPF0001
        var mode=dark?System.Windows.ThemeMode.Dark:System.Windows.ThemeMode.None;
        if(Current.ThemeMode!=mode)Current.ThemeMode=mode;
#pragma warning restore WPF0001
        // The light ComboBox style otherwise masks the Fluent dropdown template.
        var combo=typeof(System.Windows.Controls.ComboBox);
        if(dark)Current.Resources.Remove(combo);
        else Current.Resources[combo]=Current.Resources["LightComboBox"];
        var accent=(Color)ColorConverter.ConvertFromString(hex);
        double L(byte b){var n=b/255d;return n<=0.04045?n/12.92:Math.Pow((n+.055)/1.055,2.4);}
        var lum=.2126*L(accent.R)+.7152*L(accent.G)+.0722*L(accent.B);
        foreach(var (key,value) in new Dictionary<string,string>{["Accent"]=hex,["OnAccent"]=lum>.179?"#000000":"#FFFFFF",["Paper"]=dark?"#21191C":"#F8F5F4",["Surface"]=dark?"#30262A":"#FFFFFF",["Ink"]=dark?"#FBF3F1":"#32252A",["Muted"]=dark?"#D2C0C5":"#69585E",["Line"]=dark?"#54424A":"#E8DFDF"})
            Current.Resources[key]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
    }
}
