using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Microsoft.Win32;
namespace Artesanal.Desktop;

internal static class Uninstall
{
    const string UpgradeCode="{0D9B9AC0-BCEF-4996-ACA3-84E52F90A08D}";
    static string? CachedBundle()
    {
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            using var hive=RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,view);
            using var apps=hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            if(apps==null)continue;
            foreach(var name in apps.GetSubKeyNames()){
                using var key=apps.OpenSubKey(name);if(key==null)continue;
                var codes=key.GetValue("BundleUpgradeCode") switch{string[] many=>many,string one=>new[]{one},_=>[]};
                if(codes.Contains(UpgradeCode,StringComparer.OrdinalIgnoreCase) &&
                   key.GetValue("DisplayVersion") is string ver && Version.TryParse(ver,out var v) && v==typeof(App).Assembly.GetName().Version &&
                   key.GetValue("BundleCachePath") is string file && Path.IsPathFullyQualified(file) && File.Exists(file))return file;
            }
        }
        return null;
    }
    public static void Open(Window owner)
    {
        var exe=Path.GetFullPath(Environment.ProcessPath??throw new IOException("Caminho do aplicativo indisponível."));
        var defaultDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","GestaoArtesanal");
        string dir=defaultDir;string? productId=null;
        try{
            using var install=Registry.CurrentUser.OpenSubKey(@"Software\GestaoArtesanal\Instalacao");
            dir=install?.GetValue("Pasta") as string??defaultDir;productId=install?.GetValue("Produto") as string;
        }catch(Exception ex) when(ex is System.Security.SecurityException or UnauthorizedAccessException){ /* Default per-user path is fixed by the installer. */ }
        bool installed=Path.GetFullPath(Path.Combine(dir,"Triticum.exe")).Equals(exe,StringComparison.OrdinalIgnoreCase);
        string message=installed?"Abrir a desinstalação do Triticum Administratio e fechar o aplicativo?":$"Fechar esta cópia portátil e mover este executável para a Lixeira?\n\n{exe}";
        if(MessageBox.Show(owner,message+"\n\nO banco e os backups ficam em "+App.DataDir+".","Desinstalar aplicativo",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        ProcessStartInfo command;
        if(installed){
            string? registered=null;
            try{registered=CachedBundle();}catch(Exception ex) when(ex is System.Security.SecurityException or UnauthorizedAccessException){ }
            if(registered is string bundle){command=new(bundle){UseShellExecute=false};command.ArgumentList.Add("/uninstall");}
            else if(Guid.TryParse(productId,out var product)){
                command=new(Path.Combine(Environment.SystemDirectory,"msiexec.exe")){UseShellExecute=false};
                command.ArgumentList.Add("/x");command.ArgumentList.Add(product.ToString("B"));
            }else{Process.Start(new ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true});return;}
        }else{
            if(Path.GetFileName(exe).Equals("dotnet.exe",StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(AppContext.BaseDirectory,"Triticum.dll")))
                throw new InvalidOperationException("Esta execução de desenvolvimento pertence à pasta de compilação. Use esta opção na publicação portátil ou instalada.");
            // The helper receives data through environment variables, never through executable script text.
            const string script="""
                $ErrorActionPreference='Stop'
                try {
                    $parent=Get-Process -Id ([int]$env:GA_PARENT) -ErrorAction SilentlyContinue
                    if($parent){$parent.WaitForExit()}
                    $file=[IO.Path]::GetFullPath($env:GA_PORTABLE)
                    if(!(Test-Path -LiteralPath $file -PathType Leaf)){return}
                    $hash=[Security.Cryptography.SHA256]::Create()
                    $stream=[IO.File]::OpenRead($file)
                    try{$digest=[BitConverter]::ToString($hash.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose();$hash.Dispose()}
                    if($digest -ne $env:GA_DIGEST){throw 'O executável mudou desde a confirmação.'}
                    Add-Type -AssemblyName Microsoft.VisualBasic
                    [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($file,'OnlyErrorDialogs','SendToRecycleBin')
                } catch {
                    Add-Type -AssemblyName PresentationFramework
                    [void][System.Windows.MessageBox]::Show($_.Exception.Message,'Remoção da cópia portátil')
                }
                """;
            command=new(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")){UseShellExecute=false,CreateNoWindow=true};
            command.ArgumentList.Add("-NoProfile");command.ArgumentList.Add("-EncodedCommand");
            command.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
            command.Environment["GA_PARENT"]=Environment.ProcessId.ToString();command.Environment["GA_PORTABLE"]=exe;
            using var stream=File.OpenRead(exe);command.Environment["GA_DIGEST"]=Convert.ToHexString(SHA256.HashData(stream));
        }
        using var started=Process.Start(command)??throw new IOException("O Windows não conseguiu iniciar a desinstalação.");
        Application.Current.Shutdown();
    }
}
