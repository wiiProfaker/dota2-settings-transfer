using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DotaSettings.Core;

namespace DotaSettings.Ui
{
    internal sealed class MainWindow
    {
        private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1.5);
        private static readonly TimeSpan SteamCloseLimit = TimeSpan.FromSeconds(20);

        private readonly BackupStore _backups;
        private readonly IRunningApps _apps;
        private readonly SettingsTransfer _transfer;
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = CheckInterval };

        private readonly ListBox _sourceList;
        private readonly ListBox _targetList;
        private readonly Panel _groupsPanel;
        private readonly Ellipse _statusDot;
        private readonly TextBlock _statusText;
        private readonly Button _statusButton;
        private readonly Button _transferButton;
        private readonly TextBlock _transferLabel;
        private readonly Button _backupsButton;

        private string _steamFolder;
        private Action _statusAction;
        private Status _result;
        private string _lastBlocker;
        private bool _isBusy;
        private DateTime _steamCloseStarted = DateTime.MinValue;

        public Window Window { get; private set; }

        private sealed class Status
        {
            public readonly string Text;
            public readonly string Brush;
            public readonly string ButtonText;
            public readonly Action Action;

            public bool IsSuccess { get { return Brush == "Radiant"; } }

            public Status(string text, string brush, string buttonText = null, Action action = null)
            {
                Text = text;
                Brush = brush;
                ButtonText = buttonText;
                Action = action;
            }
        }

        public MainWindow(string steamFolder, BackupStore backups, IRunningApps apps)
        {
            _steamFolder = steamFolder;
            _backups = backups;
            _apps = apps;
            _transfer = new SettingsTransfer(backups, apps);

            Window = Xaml.LoadWindow("MainWindow.xaml");
            _sourceList = Window.Find<ListBox>("SourceList");
            _targetList = Window.Find<ListBox>("TargetList");
            _groupsPanel = Window.Find<Panel>("GroupsPanel");
            _statusDot = Window.Find<Ellipse>("StatusDot");
            _statusText = Window.Find<TextBlock>("StatusText");
            _statusButton = Window.Find<Button>("StatusButton");
            _transferButton = Window.Find<Button>("TransferButton");
            _transferLabel = Window.Find<TextBlock>("TransferLabel");
            _backupsButton = Window.Find<Button>("BackupsButton");

            CreateGroupBoxes();
            LoadAccounts();

            _sourceList.SelectionChanged += (sender, args) => OnAccountChanged(args, _targetList);
            _targetList.SelectionChanged += (sender, args) => OnAccountChanged(args, _sourceList);
            _statusButton.Click += (sender, args) => { if (_statusAction != null) _statusAction(); };
            _transferButton.Click += async (sender, args) => await TransferAsync();
            _backupsButton.Click += async (sender, args) => await RestoreAsync();
            _timer.Tick += (sender, args) => Refresh();
            Window.Closing += (sender, args) => args.Cancel = _isBusy; // не бросаем файлы записанными наполовину
            Window.Closed += (sender, args) => _timer.Stop();
            _timer.Start();
        }

        private Account Source { get { return SelectedAccount(_sourceList); } }
        private Account Target { get { return SelectedAccount(_targetList); } }

        private static Account SelectedAccount(ListBox list)
        {
            var row = list.SelectedItem as AccountRow;
            return row == null ? null : row.Account;
        }

        private IList<SettingsGroup> ChosenGroups
        {
            get
            {
                return _groupsPanel.Children.OfType<CheckBox>()
                    .Where(box => box.IsEnabled && box.IsChecked == true)
                    .Select(box => (SettingsGroup)box.Tag)
                    .ToList();
            }
        }

        private void CreateGroupBoxes()
        {
            foreach (SettingsGroup group in SettingsGroups.All)
            {
                var box = new CheckBox { Tag = group, Content = group.Title, IsChecked = true, Margin = new Thickness(0, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Left };
                box.Click += (sender, args) => ClearResultAndRefresh();
                _groupsPanel.Children.Add(box);
            }
        }

        private void LoadAccounts()
        {
            List<AccountRow> rows = _steamFolder == null
                ? new List<AccountRow>()
                : AccountFinder.Find(_steamFolder).Select(account => new AccountRow(account)).ToList();
            _sourceList.ItemsSource = rows;
            _targetList.ItemsSource = rows.ToList();
            _sourceList.SelectedIndex = rows.Count > 0 ? 0 : -1;
            _targetList.SelectedIndex = rows.Count > 1 ? 1 : -1;
            UpdateGroupBoxes();
            Refresh();
        }

        /// <summary>Один аккаунт нельзя выбрать с двух сторон: если выбрали тот же, стороны меняются местами.</summary>
        private void OnAccountChanged(SelectionChangedEventArgs args, ListBox otherList)
        {
            var added = args.AddedItems.OfType<AccountRow>().FirstOrDefault();
            var removed = args.RemovedItems.OfType<AccountRow>().FirstOrDefault();
            if (added != null && otherList.SelectedItem == added) otherList.SelectedItem = removed;
            UpdateGroupBoxes();
            ClearResultAndRefresh();
        }

        private void UpdateGroupBoxes()
        {
            foreach (CheckBox box in _groupsPanel.Children.OfType<CheckBox>())
            {
                var group = (SettingsGroup)box.Tag;
                bool isAvailable = Source != null && group.FindFiles(Source.DotaFolder).Count > 0;
                box.IsEnabled = isAvailable;
                box.Content = isAvailable || Source == null ? group.Title : group.Title + ": нет на этом аккаунте";
            }
        }

        private void ClearResultAndRefresh()
        {
            _result = null;
            Refresh();
        }

        private void Refresh()
        {
            if (_isBusy) return;
            bool isSteamRunning = _apps.IsSteamRunning();
            bool isDotaRunning = _apps.IsDotaRunning();

            Status blocker = FindBlocker(isSteamRunning, isDotaRunning);
            ForgetOutdatedError(blocker == null ? null : blocker.Text);
            ShowStatus(_result ?? blocker ?? new Status("Можно переносить. Прежние настройки сохранятся в копии.", "Radiant"));
            _transferButton.IsEnabled = blocker == null;
            _transferLabel.Text = Target == null ? "Перенести" : "Перенести на " + Target.Name;
            _backupsButton.IsEnabled = _steamFolder != null && !isSteamRunning && !isDotaRunning;
        }

        /// <summary>Ошибка теряет смысл, когда обстановка изменилась, например Steam закрыли.
        /// Сообщение об успехе остаётся: подсказка про облако нужна как раз при запуске Steam.</summary>
        private void ForgetOutdatedError(string blocker)
        {
            if (_result != null && !_result.IsSuccess && blocker != _lastBlocker) _result = null;
            _lastBlocker = blocker;
        }

        private Status FindBlocker(bool isSteamRunning, bool isDotaRunning)
        {
            if (_steamFolder == null) return new Status("Не нашли Steam на этом компьютере.", "Amber", "Указать папку", ChooseSteamFolder);
            if (_sourceList.Items.Count < 2) return new Status("Нужны два аккаунта. Зайдите в Dota 2 с каждого на этом компьютере.", "Amber", "Проверить снова", LoadAccounts);
            if (Source == null || Target == null) return new Status("Выберите, откуда и куда переносить.", "Amber");
            if (isDotaRunning) return new Status("Закройте Dota 2.", "Amber");
            if (isSteamRunning && DateTime.UtcNow - _steamCloseStarted < SteamCloseLimit) return new Status("Steam закрывается.", "Amber");
            if (isSteamRunning) return new Status("Закройте Steam, иначе он вернёт старые настройки.", "Amber", "Закрыть Steam", CloseSteam);
            if (ChosenGroups.Count == 0) return new Status("Выберите, что перенести.", "Amber");
            return null;
        }

        private void ShowStatus(Status status)
        {
            if (_statusText.Text != status.Text) _statusText.Text = status.Text;
            _statusDot.Fill = (Brush)Window.FindResource(status.Brush);
            _statusButton.Content = status.ButtonText;
            _statusButton.Visibility = status.ButtonText == null ? Visibility.Collapsed : Visibility.Visible;
            _statusAction = status.Action;
        }

        private void ChooseSteamFolder()
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Папка, где установлен Steam" })
            {
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                if (!SteamFolder.IsSteamFolder(dialog.SelectedPath))
                {
                    _result = new Status("В этой папке нет Steam. Нужна папка, где лежит steam.exe.", "Amber", "Указать папку", ChooseSteamFolder);
                    Refresh();
                    return;
                }
                _steamFolder = dialog.SelectedPath;
            }
            _result = null;
            LoadAccounts();
        }

        private void CloseSteam()
        {
            try
            {
                RunningApps.CloseSteam(_steamFolder);
                _steamCloseStarted = DateTime.UtcNow;
            }
            catch (Exception error)
            {
                _result = new Status("Не получилось закрыть Steam, закройте его сами. " + error.Message, "DireHover");
            }
            Refresh();
        }

        private async Task TransferAsync()
        {
            Account source = Source;
            Account target = Target;
            IList<SettingsGroup> groups = ChosenGroups;
            await RunAsync(() => _transfer.Transfer(source, target, groups), changed => changed == 0
                ? new Status("Настройки уже одинаковые, менять нечего.", "Radiant")
                : new Status("Готово. Зайдите в Dota 2 с аккаунта " + target.Name
                    + ". Если Steam спросит, какие файлы оставить, выберите файлы с этого компьютера.", "Radiant"));
        }

        private async Task RestoreAsync()
        {
            Backup backup = new BackupsWindow(_backups, Window).Choose();
            if (backup == null) return;

            Account target = _targetList.Items.OfType<AccountRow>().Select(row => row.Account)
                .FirstOrDefault(account => account.Id == backup.AccountId);
            if (target == null)
            {
                _result = new Status("Аккаунта " + backup.AccountName + " больше нет на этом компьютере.", "Amber");
                Refresh();
                return;
            }
            await RunAsync(() => _transfer.Restore(backup, target), changed => changed == 0
                ? new Status("Настройки уже такие же, как в копии.", "Radiant")
                : new Status("Прежние настройки вернулись на аккаунт " + target.Name + ".", "Radiant"));
        }

        private async Task RunAsync(Func<int> work, Func<int, Status> describe)
        {
            if (_isBusy) return;
            _isBusy = true;
            Window.IsEnabled = false;
            try
            {
                _result = describe(await Task.Run(work));
            }
            catch (Exception error)
            {
                _result = new Status(error.Message, "DireHover");
            }
            finally
            {
                _isBusy = false;
                Window.IsEnabled = true;
            }
            UpdateGroupBoxes();
            Refresh();
        }
    }
}
