using System;
using System.Reflection;
using System.Runtime.Versioning;
using System.Windows;
using DotaSettings.Core;

[assembly: AssemblyTitle("Перенос настроек Dota 2")]
[assembly: AssemblyProduct("Перенос настроек Dota 2")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.6.2")]

namespace DotaSettings.Ui
{
    internal static class Program
    {
        /// <summary>
        /// --steam "папка"   работать с указанной папкой Steam, а не с найденной;
        /// --backups "папка" хранить копии в указанной папке.
        /// </summary>
        [STAThread]
        private static void Main(string[] args)
        {
            try
            {
                string customSteam = FindOption(args, "--steam");
                var app = new Application();
                app.Resources = Xaml.Load<ResourceDictionary>("Theme.xaml");
                app.DispatcherUnhandledException += (sender, error) =>
                {
                    ShowError(error.Exception);
                    error.Handled = true;
                };

                var backups = new BackupStore(FindOption(args, "--backups") ?? BackupStore.DefaultRoot);
                var main = new MainWindow(customSteam ?? SteamFolder.Locate(), backups, new RunningApps(customSteam));
                app.Run(main.Window);
            }
            catch (Exception error)
            {
                ShowError(error);
            }
        }

        private static string FindOption(string[] args, string name)
        {
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        private static void ShowError(Exception error)
        {
            MessageBox.Show(error.Message, "Перенос настроек Dota 2", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
