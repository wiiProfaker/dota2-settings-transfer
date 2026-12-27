using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;

namespace DotaSettings.Ui
{
    /// <summary>Загружает разметку, вложенную в exe.</summary>
    internal static class Xaml
    {
        private const int DarkTitleBarAttribute = 20;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static T Load<T>(string resourceName)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                return (T)XamlReader.Load(stream);
            }
        }

        public static Window LoadWindow(string resourceName)
        {
            var window = Load<Window>(resourceName);
            window.SourceInitialized += (sender, args) =>
            {
                // На старых Windows вызов вернёт ошибку, и заголовок останется светлым.
                int enabled = 1;
                DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, DarkTitleBarAttribute, ref enabled, sizeof(int));
            };
            return window;
        }

        public static T Find<T>(this FrameworkElement root, string name) where T : class
        {
            var element = root.FindName(name) as T;
            if (element == null) throw new InvalidOperationException("В разметке нет элемента " + name);
            return element;
        }
    }
}
