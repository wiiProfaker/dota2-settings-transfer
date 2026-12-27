using System;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DotaSettings.Core;

namespace DotaSettings.Ui
{
    /// <summary>Строка списка аккаунтов.</summary>
    public sealed class AccountRow
    {
        private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

        public Account Account { get; private set; }
        public ImageSource Avatar { get; private set; }

        public AccountRow(Account account)
        {
            Account = account;
            Avatar = LoadAvatar(account.AvatarPath);
        }

        public string Title { get { return Account.Name; } }

        public string Initial
        {
            get { return StringInfo.GetNextTextElement(Account.Name).ToUpper(Russian); }
        }

        public string Detail
        {
            get
            {
                return Account.LastPlayed == DateTime.MinValue
                    ? "ID " + Account.Id
                    : "Последняя игра " +Account.LastPlayed.ToString("d MMMM yyyy", Russian);
            }
        }

        /// <summary>Без аватара строка остаётся понятной: вместо него видна первая буква имени.</summary>
        private static ImageSource LoadAvatar(string path)
        {
            if (path == null) return null;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 80;
                image.UriSource = new Uri(path);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (NotSupportedException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }

    /// <summary>Строка списка сохранённых копий.</summary>
    public sealed class BackupRow
    {
        private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

        public Backup Backup { get; private set; }

        public BackupRow(Backup backup)
        {
            Backup = backup;
        }

        public string Title { get { return Backup.AccountName; } }

        public string Detail
        {
            get { return Backup.CreatedAt.ToString("d MMMM yyyy, HH:mm", Russian) + ". " + Backup.Reason; }
        }
    }
}
