using System.Windows;
using System.Windows.Controls;
namespace Artesanal.Desktop;

internal static class SettingsWindow
{
    public static bool Open(Window owner,Func<string,Window?,Task> operate, Database db)
    {
        var dialog=new Window{Owner=owner,Title=Locale.T("Configurações"),Width=490,SizeToContent=SizeToContent.Height,
            MaxHeight=SystemParameters.WorkArea.Height-40,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.CanResizeWithGrip};
        var content=new StackPanel{Margin=new Thickness(24,18,24,20)};
        dialog.Content=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        content.Children.Add(new TextBlock{Text=Locale.T("Configurações"),FontSize=25,FontWeight=FontWeights.SemiBold});
        var groups=new (string Heading,string[] Actions)[]{
            ("Negócio",["Preferências","Taxas horárias","Disponibilidade"]),
            ("Dados",["Criar backup","Restaurar backup","Abrir pasta de backups"]),
            ("Aplicativo",["Idioma","Manual do usuário","Bloqueio de acesso","Diagnóstico","Sobre","Desinstalar aplicativo"])};
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0)};
        bool working=false,changedLanguage=false;
        dialog.Closing+=(_,e)=>{if(!content.IsEnabled)e.Cancel=true;};
        foreach(var (heading,actions) in groups){
            content.Children.Add(new TextBlock{Text=Locale.T(heading),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,16,0,6)});
            var buttons=new WrapPanel();content.Children.Add(buttons);
            TextBox? backupPath=null;
            if(heading=="Dados"){
                backupPath=new TextBox{Text=new Backups(db).Folder,IsReadOnly=true,Visibility=Visibility.Collapsed,
                    Margin=new Thickness(0,4,0,0),TextWrapping=TextWrapping.Wrap};
                System.Windows.Automation.AutomationProperties.SetName(backupPath,Locale.T("Abrir pasta de backups"));
                content.Children.Add(backupPath);
            }
            foreach(var action in actions){
                var button=new Button{Content=Locale.T(action)};buttons.Children.Add(button);
                button.Click+=async (_,_)=>{
                    if(working)return;working=true;status.Text="";
                    if(action=="Abrir pasta de backups" && backupPath!=null){
                        backupPath.Visibility=Visibility.Visible;backupPath.Focus();backupPath.SelectAll();
                    }
                    try{if(action=="Idioma"){if(Locale.Pick(dialog,db)){changedLanguage=true;dialog.Close();}return;}await operate(action,dialog);if(owner is MainWindow main && action is "Criar backup" or "Restaurar backup" or "Bloqueio de acesso")status.Text=main.Model.Status;}
                    catch(Exception ex){App.Log(ex);status.Text=App.Friendly(ex);}
                    finally{working=false;}
                };
            }
        }
        var testMode=new CheckBox{Content=Locale.T("Ativar modo de testes nesta janela"),Margin=new Thickness(0,18,0,8)};
        testMode.SetResourceReference(Control.ForegroundProperty,"Ink");
        var reset=new Button{Content=Locale.T("Limpar dados de teste"),Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Left};
        content.Children.Add(testMode);content.Children.Add(reset);
        testMode.Checked+=(_,_)=>reset.Visibility=Visibility.Visible;
        testMode.Unchecked+=(_,_)=>reset.Visibility=Visibility.Collapsed;
        reset.Click+=async (_,_)=>{
            if(working || testMode.IsChecked!=true)return;
            working=true;
            try{
                if(!LocalDialogs.ConfirmReset(dialog))return;
                testMode.IsChecked=false;
                content.IsEnabled=false;status.Text="Preparando backup e limpando os dados…";
                await operate("Limpar dados de teste",dialog);
                if(owner is MainWindow main)status.Text=main.Model.Status;
            }catch(Exception ex){App.Log(ex);status.Text=App.Friendly(ex);}
            finally{content.IsEnabled=true;working=false;}
        };
        content.Children.Add(status);
        var close=new Button{Content=Locale.T("Fechar"),IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right};content.Children.Add(close);
        dialog.ShowDialog();return changedLanguage;
    }
}
