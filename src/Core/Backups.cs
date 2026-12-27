using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DotaSettings.Core
{
    /// <summary>Изменение одного файла в папке 570. Content равен null, если файл нужно удалить.</summary>
    public sealed class FileChange
    {
        public readonly string RelativePath;
        public readonly byte[] Content;

        public FileChange(string relativePath, byte[] content)
        {
            RelativePath = relativePath;
            Content = content;
        }
    }

    public sealed class Backup
    {
        public readonly string Folder;
        public readonly string AccountId;
        public readonly string AccountName;
        public readonly string Reason;
        public readonly DateTime CreatedAt;
        /// <summary>Файлы, которые были до изменения: их содержимое лежит в копии.</summary>
        public readonly IList<string> Saved;
        /// <summary>Файлы, которых до изменения не было: при возврате их нужно удалить.</summary>
        public readonly IList<string> Missing;

        public Backup(string folder, string accountId, string accountName, string reason, DateTime createdAt,
            IList<string> saved, IList<string> missing)
        {
            Folder = folder;
            AccountId = accountId;
            AccountName = accountName;
            Reason = reason;
            CreatedAt = createdAt;
            Saved = saved;
            Missing = missing;
        }

        /// <summary>Изменения, которые вернут аккаунт к состоянию из этой копии.</summary>
        public IList<FileChange> ToChanges()
        {
            string files = Path.Combine(Folder, BackupStore.FilesFolder);
            return Saved.Select(path => new FileChange(path, File.ReadAllBytes(SafePath.Combine(files, path))))
                .Concat(Missing.Select(path => new FileChange(path, null)))
                .ToList();
        }
    }

    public static class SafePath
    {
        /// <summary>Соединяет пути и не даёт выйти за пределы папки root.</summary>
        public static string Combine(string root, string relativePath)
        {
            string fullRoot = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            string fullPath = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
            bool isInside = fullPath.Length > fullRoot.Length && fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
            if (!isInside)
            {
                throw new InvalidDataException("Недопустимый путь в списке файлов: " + relativePath);
            }
            return fullPath;
        }
    }

    public sealed class BackupStore
    {
        public const string FilesFolder = "files";
        private const string ManifestName = "backup.txt";
        private const string ManifestHeader = "dota2-settings-backup 1";

        public readonly string Root;

        public BackupStore(string root)
        {
            Root = root;
        }

        public static string DefaultRoot
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Dota2SettingsTransfer", "backups");
            }
        }

        /// <summary>Сохраняет текущее состояние файлов, которые сейчас изменятся. Список пишется последним:
        /// недописанная копия не попадёт в список доступных.</summary>
        public Backup Save(Account account, IList<FileChange> changes, string reason)
        {
            DateTime now = DateTime.Now;
            string folder = CreateFolder(account.Id, now);
            var saved = new List<string>();
            var missing = new List<string>();

            foreach (FileChange change in changes)
            {
                string current = SafePath.Combine(account.DotaFolder, change.RelativePath);
                if (!File.Exists(current))
                {
                    missing.Add(change.RelativePath);
                    continue;
                }
                string copy = SafePath.Combine(Path.Combine(folder, FilesFolder), change.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(copy));
                File.WriteAllBytes(copy, File.ReadAllBytes(current));
                saved.Add(change.RelativePath);
            }

            var backup = new Backup(folder, account.Id, account.Name, reason, now, saved, missing);
            WriteManifest(backup);
            return backup;
        }

        /// <summary>Все целые копии, новые идут первыми.</summary>
        public IList<Backup> List()
        {
            if (!Directory.Exists(Root)) return new List<Backup>();
            return Directory.GetDirectories(Root)
                .Select(ReadManifest)
                .Where(backup => backup != null)
                .OrderByDescending(backup => backup.CreatedAt)
                .ToList();
        }

        private string CreateFolder(string accountId, DateTime now)
        {
            string name = now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + " " + accountId;
            string folder = Path.Combine(Root, name);
            for (int number = 2; Directory.Exists(folder); number++)
            {
                folder = Path.Combine(Root, name + " (" + number + ")");
            }
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static void WriteManifest(Backup backup)
        {
            var lines = new List<string>
            {
                ManifestHeader,
                "account=" + backup.AccountId,
                "name=" + OneLine(backup.AccountName),
                "reason=" + OneLine(backup.Reason),
                "date=" + backup.CreatedAt.ToString("o", CultureInfo.InvariantCulture)
            };
            lines.AddRange(backup.Saved.Select(path => "saved=" + path));
            lines.AddRange(backup.Missing.Select(path => "missing=" + path));
            File.WriteAllLines(Path.Combine(backup.Folder, ManifestName), lines, Encoding.UTF8);
        }

        private static string OneLine(string text)
        {
            return text.Replace('\r', ' ').Replace('\n', ' ');
        }

        private static Backup ReadManifest(string folder)
        {
            string path = Path.Combine(folder, ManifestName);
            if (!File.Exists(path)) return null;

            string[] lines;
            try { lines = File.ReadAllLines(path, Encoding.UTF8); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            if (lines.Length == 0 || lines[0] != ManifestHeader) return null;

            ILookup<string, string> values = lines.Skip(1)
                .Select(line => line.Split(new[] { '=' }, 2))
                .Where(pair => pair.Length == 2)
                .ToLookup(pair => pair[0], pair => pair[1]);

            DateTime createdAt;
            string accountId = values["account"].FirstOrDefault();
            if (accountId == null || !DateTime.TryParse(values["date"].FirstOrDefault(),
                CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out createdAt))
            {
                return null;
            }

            return new Backup(folder, accountId, values["name"].FirstOrDefault() ?? accountId,
                values["reason"].FirstOrDefault() ?? "", createdAt,
                values["saved"].ToList(), values["missing"].ToList());
        }
    }
}
