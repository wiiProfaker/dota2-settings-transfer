using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DotaSettings.Core;

namespace DotaSettings.Ui
{
    /// <summary>Окно выбора копии, к которой нужно вернуться.</summary>
    internal sealed class BackupsWindow
    {
        private readonly Window _window;
        private readonly ListBox _list;

        public BackupsWindow(BackupStore backups, Window owner)
        {
            _window = Xaml.LoadWindow("BackupsWindow.xaml");
            _window.Owner = owner;
            _list = _window.Find<ListBox>("BackupList");
            _list.ItemsSource = backups.List().Select(backup => new BackupRow(backup)).ToList();
            _list.SelectedIndex = _list.Items.Count > 0 ? 0 : -1;

            var restore = _window.Find<Button>("RestoreButton");
            restore.IsEnabled = _list.Items.Count > 0;
            restore.Content = _list.Items.Count > 0 ? "Вернуть" : "Копий пока нет";
            restore.Click += (sender, args) => _window.DialogResult = true;

            var folder = _window.Find<Button>("FolderButton");
            folder.IsEnabled = Directory.Exists(backups.Root);
            folder.Click += (sender, args) => { using (Process.Start("explorer.exe", "\"" + backups.Root + "\"")) { } };
        }

        /// <summary>Возвращает выбранную копию или null, если окно закрыли.</summary>
        public Backup Choose()
        {
            if (_window.ShowDialog() != true) return null;
            var row = _list.SelectedItem as BackupRow;
            return row == null ? null : row.Backup;
        }
    }
}
