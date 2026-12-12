using System.Windows;
namespace Artesanal.Desktop;

public partial class BrandWindow : Window
{
    public BrandWindow() => InitializeComponent();

    internal static void ShowAbout(Window parent)
    {
        var dialog = new BrandWindow
        {
            Owner = parent,
            Title = Locale.T("Sobre o Triticum Administratio"),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false
        };
        dialog.Caption.Text = Locale.T("Versão")+" " + App.Release;
        dialog.CloseButton.Visibility = Visibility.Visible;
        dialog.ShowDialog();
    }
}
