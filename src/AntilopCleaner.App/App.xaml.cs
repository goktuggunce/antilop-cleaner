using System.Windows;
using AntilopCleaner.Core;
namespace AntilopCleaner.App;

public partial class App : Application
{
    public App()
    {
        LanguageSetting.Load();
        Theme.Load();
        DispatcherUnhandledException += (_, e) =>
        {
            MessageBox.Show(new Text("Bir hata oluştu: ", "Something went wrong: ") + e.Exception.Message, "Antilop Cleaner", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        };
    }
}
