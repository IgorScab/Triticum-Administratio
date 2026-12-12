using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Artesanal.Desktop;

internal sealed class SproutWindow : Window
{
    public SproutWindow()
    {
        Title="Triticum · "+Locale.T("Abrindo o aplicativo…"); Width=214; Height=214; WindowStyle=WindowStyle.None;
        AllowsTransparency=true; Background=Brushes.Transparent; ShowInTaskbar=false;
        ResizeMode=ResizeMode.NoResize; WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var disk=new Grid{Width=200,Height=200,Clip=new EllipseGeometry(new Point(100,100),100,100),
            Background=new SolidColorBrush(Color.FromRgb(100,30,50))};
        Content=disk;
        var gold=new SolidColorBrush(Color.FromRgb(237,210,153));
        disk.Children.Add(new Ellipse{Margin=new Thickness(4),Stroke=gold,StrokeThickness=1,Opacity=.55});
        var grain=new Ellipse{Width=10,Height=6,Fill=gold,Margin=new Thickness(0,34,0,0)};
        disk.Children.Add(grain);
        var reveal=new RectangleGeometry(new Rect(0,0,96,96));
        var image=new Image{Source=new BitmapImage(new Uri("pack://application:,,,/Marca.png")),Width=96,Height=96,
            Margin=new Thickness(0,0,0,36),Clip=reveal};
        disk.Children.Add(image);
        disk.Children.Add(new TextBlock{Text="Triticum",FontFamily=new FontFamily("Georgia"),FontStyle=FontStyles.Italic,
            FontSize=26,Foreground=gold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,135,0,0)});
        Loaded+=(_,_)=>{
            if(!SystemParameters.ClientAreaAnimation){grain.Visibility=Visibility.Hidden;return;}
            reveal.BeginAnimation(RectangleGeometry.RectProperty,new RectAnimation(new Rect(0,96,96,0),new Rect(0,0,96,96),TimeSpan.FromMilliseconds(1020)){
              BeginTime=TimeSpan.FromMilliseconds(100),EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
            grain.BeginAnimation(OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(350)));
        };
    }
}
