using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Artesanal.Desktop;

internal sealed class LocalDialog : Window
{
    readonly StackPanel fields = new();
    readonly WrapPanel buttons = new() { HorizontalAlignment = HorizontalAlignment.Right };
    readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };

    public LocalDialog(Window? owner, string title, string? heading, string explanation)
    {
        Title = Locale.T(title);
        if (owner != null) Owner = owner;
        WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height - 32;
        var body = new StackPanel { Margin = new Thickness(24) };
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (heading == null) body.Children.Add(new BrandHeader { Margin = new Thickness(-24,-24,-24,10) });
        else body.Children.Add(new TextBlock { Text = Locale.T(heading), FontSize = 22, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = Locale.T(explanation), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,8) });
        body.Children.Add(fields);
        body.Children.Add(status);
        buttons.Margin = new Thickness(0,16,0,0);
        body.Children.Add(buttons);
        buttons.Children.Add(new Button { Content = Locale.T("Cancelar"), IsCancel = true });
    }

    public T Field<T>(string caption, T control) where T : Control
    {
        fields.Children.Add(new TextBlock { Text = Locale.T(caption), Margin = new Thickness(0,8,0,2) });
        AutomationProperties.SetName(control, Locale.T(caption));
        control.MinHeight = 32;
        fields.Children.Add(control);
        return control;
    }

    readonly List<(PasswordBox Masked,TextBox Visible)> passwords=new();
    public PasswordBox PasswordField(string caption)
    {
        var masked=Field(caption,new PasswordBox());
        var visible=new TextBox{Visibility=Visibility.Collapsed};
        AutomationProperties.SetName(visible,Locale.T(caption));fields.Children.Add(visible);
        passwords.Add((masked,visible));
        visible.TextChanged+=(_,_)=>{if(visible.Visibility==Visibility.Visible && masked.Password!=visible.Text)masked.Password=visible.Text;};
        masked.PasswordChanged+=(_,_)=>{if(visible.Visibility==Visibility.Visible && visible.Text!=masked.Password)visible.Text=masked.Password;};
        return masked;
    }
    public void AddPasswordOptions()
    {
        var show=new CheckBox{Content=Locale.T("Mostrar senha"),Margin=new Thickness(0,10,0,2)};
        show.SetResourceReference(Control.ForegroundProperty,"Ink");
        var caps=new TextBlock{Text=Locale.T("Caps Lock está ativo."),FontWeight=FontWeights.SemiBold,Visibility=Visibility.Collapsed};
        fields.Children.Add(show);fields.Children.Add(caps);
        void RefreshCaps()=>caps.Visibility=System.Windows.Input.Keyboard.IsKeyToggled(System.Windows.Input.Key.CapsLock)?Visibility.Visible:Visibility.Collapsed;
        Activated+=(_,_)=>RefreshCaps();Loaded+=(_,_)=>RefreshCaps();
        AddHandler(System.Windows.Input.Keyboard.PreviewKeyDownEvent,new System.Windows.Input.KeyEventHandler((_,_)=>RefreshCaps()),true);
        AddHandler(System.Windows.Input.Keyboard.PreviewKeyUpEvent,new System.Windows.Input.KeyEventHandler((_,_)=>RefreshCaps()),true);
        show.Checked+=(_,_)=>{
            foreach(var (masked,visible) in passwords){
                visible.Text=masked.Password;masked.Visibility=Visibility.Collapsed;visible.Visibility=Visibility.Visible;
            }
        };
        void Hide(){
            foreach(var (masked,visible) in passwords){
                visible.Visibility=Visibility.Collapsed;visible.Clear();masked.Visibility=Visibility.Visible;
            }
        }
        show.Unchecked+=(_,_)=>Hide();Closed+=(_,_)=>Hide();
    }

    public Button Action(string caption, Action apply, bool enter = false)
    {
        var button = new Button { Content = Locale.T(caption), IsDefault = enter };
        buttons.Children.Add(button);
        button.Click += (_, _) =>
        {
            try { apply(); DialogResult = true; }
            catch (Exception ex) { status.Text = Locale.T(App.Friendly(ex)); }
        };
        return button;
    }
}

internal static class LocalDialogs
{
    public static bool SignIn(LocalAccess access)
    {
        var dialog = new LocalDialog(null, "Acesso local", null, "Informe seu login e senha para abrir o aplicativo.");
        var user = dialog.Field("Login", new TextBox());
        var password = dialog.PasswordField("Senha");
        dialog.AddPasswordOptions();
        dialog.Action("Entrar", () =>
        {
            if (!access.Accepts(user.Text, password.Password))
            {
                password.Clear(); password.Focus();
                throw new InvalidOperationException("Login ou senha incorretos.");
            }
        }, enter: true);
        dialog.Loaded += (_, _) => user.Focus();
        return dialog.ShowDialog() == true;
    }

    public static bool Configure(Window owner, LocalAccess access)
    {
        bool enabled = access.Enabled;
        if(enabled){
            var options=new LocalDialog(owner,"Bloqueio de acesso","Bloqueio de acesso","O bloqueio está ativo.");
            bool change=false;
            options.Action("Alterar login e senha",()=>change=true);
            options.Action("Desativar bloqueio",()=>change=false);
            if(options.ShowDialog()!=true)return false;
            if(!change){
                var remove=new LocalDialog(owner,"Desativar bloqueio","Desativar bloqueio","Confirme o login e a senha atuais.");
                var login=remove.Field("Login atual",new TextBox());
                var pass=remove.PasswordField("Senha atual");remove.AddPasswordOptions();
                remove.Action("Desativar bloqueio",()=>access.Disable(login.Text,pass.Password));
                return remove.ShowDialog()==true;
            }
        }
        var dialog = new LocalDialog(owner, "Bloqueio de acesso", "Bloqueio de acesso",
            enabled ? "Confirme os dados atuais e informe os novos." :
                      "Escolha um login e uma senha. O aplicativo vai pedi-los a cada abertura, mesmo sem internet.");
        var currentUser = enabled ? dialog.Field("Login atual", new TextBox()) : null;
        var currentPassword = enabled ? dialog.PasswordField("Senha atual") : null;
        var user = dialog.Field(enabled ? "Novo login" : "Login", new TextBox());
        var password = dialog.PasswordField(enabled ? "Nova senha" : "Senha");
        var repeat = dialog.PasswordField("Repetir senha");
        dialog.AddPasswordOptions();
        dialog.Action(enabled ? "Salvar alteração" : "Ativar bloqueio", () =>
        {
            if (password.Password != repeat.Password)
                throw new InvalidOperationException("As senhas digitadas são diferentes.");
            access.Save(user.Text, password.Password, currentUser?.Text ?? "", currentPassword?.Password ?? "");
        });
        return dialog.ShowDialog() == true;
    }

    public static bool ConfirmItem(Window owner,string action,string item,string effect)
    {
        var review=new LocalDialog(owner,Locale.T(action)+" · "+Locale.T("1 de 3"),"1 de 3 · Conferir o registro",item+"\n\n"+Locale.T(effect));
        review.Action("Avançar",()=>{});
        if(review.ShowDialog()!=true)return false;
        if(!ConfirmPhrase(owner,action,item+"\n\n","CONFIRMAR"))return false;
        var final=new LocalDialog(owner,Locale.T(action)+" · "+Locale.T("3 de 3"),"3 de 3 · Confirmar a alteração",item+"\n\n"+Locale.T(effect));
        final.Action(action,()=>{});
        return final.ShowDialog()==true;
    }

    static bool ConfirmPhrase(Window owner,string title,string item,string expected)
    {
        var phrase=new LocalDialog(owner,Locale.T(title)+" · "+Locale.T("2 de 3"),"2 de 3 · Confirmar a intenção",
            item+string.Format(Locale.T("Digite {0} para continuar."),expected));
        var input=phrase.Field("Frase de confirmação",new TextBox());
        var next=phrase.Action("Continuar",()=>{});
        next.IsEnabled=false;
        input.TextChanged+=(_,_)=>next.IsEnabled=input.Text==expected;
        phrase.Loaded+=(_,_)=>input.Focus();
        return phrase.ShowDialog()==true;
    }

    public static bool ConfirmCurrency(Window owner,string from,string to)
    {
        const string phrase="TROCAR MOEDA";
        var codes=new System.Globalization.RegionInfo(from).ISOCurrencySymbol+" → "+new System.Globalization.RegionInfo(to).ISOCurrencySymbol;
        var dialog=new LocalDialog(owner,"Moeda","Trocar moeda",codes+"\n\n"+
            Locale.T("Trocar a moeda apagará todos os cadastros e operações atuais. Seus backups serão preservados.")+
            "\n\n"+string.Format(Locale.T("Digite {0} para continuar."),phrase));
        var input=dialog.Field("Frase de confirmação",new TextBox());
        var confirm=dialog.Action("Trocar moeda",()=>{});
        confirm.IsEnabled=false;
        input.TextChanged+=(_,_)=>confirm.IsEnabled=string.Equals(input.Text,phrase,StringComparison.Ordinal);
        dialog.Loaded+=(_,_)=>input.Focus();
        return dialog.ShowDialog()==true;
    }

    public static bool ConfirmReset(Window owner)
    {
        var review = new LocalDialog(owner, "Limpeza de testes · 1 de 3", "1 de 3 · Revisar a limpeza",
            "Serão apagados todos os cadastros e operações deste banco, incluindo estoque, vendas, caixa, taxas horárias, disponibilidade e auditoria. Suas preferências e seu login serão mantidos.");
        review.Action("Quero limpar este banco", () => {});
        if (review.ShowDialog() != true) return false;

        if (!ConfirmPhrase(owner,"Limpeza de testes","","LIMPAR DADOS")) return false;

        var final = new LocalDialog(owner, "Limpeza de testes · 3 de 3", "3 de 3 · Apagar os dados?",
            "O aplicativo vai salvar e verificar um backup antes de esvaziar o banco. Você poderá recuperá-lo em Configurações → Restaurar backup.");
        final.Action("Apagar todos os dados de teste", () => {});
        return final.ShowDialog() == true;
    }
}
