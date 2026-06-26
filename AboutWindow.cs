using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using System.Reflection;

namespace LR1TrackEditor
{
    public class AboutWindow : Window
    {
        public AboutWindow()
        {
            Title = "About";
            Width = 380;
            SizeToContent = SizeToContent.Height;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            string version = "v" + Assembly.GetExecutingAssembly().GetName().Version.ToString();

            var text = new TextBlock
            {
                Text = "LR1 Track Editor\n\n" +
                       "Originally made by grappigegovert\n" +
                       "Maintained and updated by Dust Storm\n\n" +
                       "Uses LibLR1 by Will Kirkby\n\n" +
                       "Thanks to:\n" +
                       "Sluicer - for working out GDB and BMP formats\n" +
                       "WillKirkby - for LibLR1 and for the original GDB_Viewer\n\n" +
                       version,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };

            var ok = new Button { Content = "OK", MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Center };
            ok.Click += (_, _) => Close();

            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 8 };
            panel.Children.Add(text);
            panel.Children.Add(ok);
            Content = panel;
        }
    }
}
