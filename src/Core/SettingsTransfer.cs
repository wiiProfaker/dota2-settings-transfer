using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DotaSettings.Core
{
    /// <summary>Ошибка с текстом, который можно показать пользователю.</summary>
    public sealed class TransferException : Exception
    {
        public TransferException(string message) : base(message) { }
        public TransferException(string message, Exception inner) : base(message, inner) { }
    }

    public sealed class SettingsTransfer
    {
        private const string TempSuffix = ".transfer-tmp";
        private readonly BackupStore _backups;
        private readonly IRunningApps _apps;

        public SettingsTransfer(BackupStore backups, IRunningApps apps)
        {
            _backups = backups;
            _apps = apps;
        }

        /// <summary>Переносит выбранные группы и возвращает число изменённых файлов.</summary>
        public int Transfer(Account source, Account target, IEnumerable<SettingsGroup> groups)
        {
            if (source.Id == target.Id) throw new TransferException("Выберите два разных аккаунта.");

            IList<FileChange> changes = groups
                .SelectMany(group => group.FindFiles(source.DotaFolder))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => ReadChange(source, target, path))
                .Where(change => change != null)
                .ToList();
            return Apply(target, changes, "Перед переносом с «" + source.Name + "»");
        }

        /// <summary>Возвращает настройки из копии. Текущие тоже сохраняются, поэтому возврат можно отменить.</summary>
        public int Restore(Backup backup, Account target)
        {
            if (backup.AccountId != target.Id) throw new TransferException("Эта копия сделана для другого аккаунта.");
            return Apply(target, backup.ToChanges(), "Перед возвратом настроек");
        }

        /// <summary>Возвращает null, если в файле нет настроек для переноса.</summary>
        private static FileChange ReadChange(Account source, Account target, string path)
        {
            byte[] content = File.ReadAllBytes(SafePath.Combine(source.DotaFolder, path));
            if (!PersonalValues.MayContain(path)) return new FileChange(path, content);

            string current = SafePath.Combine(target.DotaFolder, path);
            byte[] merged = PersonalValues.Keep(content, File.Exists(current) ? File.ReadAllBytes(current) : null);
            return merged == null ? null : new FileChange(path, merged);
        }

        private int Apply(Account target, IList<FileChange> changes, string reason)
        {
            EnsureNothingRuns();
            IList<FileChange> needed = changes.Where(change => IsNeeded(target, change)).ToList();
            if (needed.Count == 0) return 0;

            Backup backup = _backups.Save(target, needed, reason);
            try
            {
                foreach (FileChange change in needed) Write(target, change);
            }
            catch (Exception error)
            {
                throw Undo(target, backup, error);
            }
            return needed.Count;
        }

        private void EnsureNothingRuns()
        {
            if (_apps.IsDotaRunning()) throw new TransferException("Закройте Dota 2 и попробуйте ещё раз.");
            if (_apps.IsSteamRunning()) throw new TransferException("Закройте Steam и попробуйте ещё раз.");
        }

        private static bool IsNeeded(Account target, FileChange change)
        {
            string path = SafePath.Combine(target.DotaFolder, change.RelativePath);
            if (!File.Exists(path)) return change.Content != null;
            return change.Content == null || !File.ReadAllBytes(path).SequenceEqual(change.Content);
        }

        /// <summary>Возвращает только изменившиеся файлы: занятый файл остался прежним, и трогать его незачем.</summary>
        private static TransferException Undo(Account target, Backup backup, Exception error)
        {
            try
            {
                foreach (FileChange change in backup.ToChanges().Where(change => IsNeeded(target, change))) Write(target, change);
                return new TransferException("Не получилось записать файлы, прежние настройки на месте. " + error.Message, error);
            }
            catch (Exception undoError)
            {
                return new TransferException(
                    "Не получилось записать файлы и вернуть прежние настройки. Копия лежит здесь: " + backup.Folder
                    + ". " + undoError.Message, error);
            }
        }

        /// <summary>Пишет через временный файл, чтобы сбой не оставил половину настроек.
        /// Время файла становится текущим: по нему Steam понимает, что файл новее облачного.</summary>
        private static void Write(Account target, FileChange change)
        {
            string path = SafePath.Combine(target.DotaFolder, change.RelativePath);
            FileAttributes attributes = File.Exists(path) ? File.GetAttributes(path) : FileAttributes.Normal;
            if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
            if (change.Content == null)
            {
                File.Delete(path);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + TempSuffix;
            try
            {
                File.WriteAllBytes(temp, change.Content);
                if (File.Exists(path)) File.Replace(temp, path, null, true);
                else File.Move(temp, path);
                File.SetLastWriteTime(path, DateTime.Now);
            }
            finally
            {
                if (File.Exists(path)) File.SetAttributes(path, attributes);
                DeleteTemp(temp);
            }
        }

        /// <summary>Лишний временный файл безвреден, поэтому не даём ему заслонить основную ошибку.</summary>
        private static void DeleteTemp(string temp)
        {
            try { File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
