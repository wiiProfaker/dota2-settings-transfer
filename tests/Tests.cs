using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DotaSettings.Core;

namespace DotaSettings.Tests
{
    internal sealed class FakeApps : IRunningApps
    {
        public bool Steam;
        public bool Dota;
        public bool IsSteamRunning() { return Steam; }
        public bool IsDotaRunning() { return Dota; }
    }

    /// <summary>Временная папка Steam с двумя аккаунтами: 111 (источник) и 222 (получатель).</summary>
    internal sealed class FakeSteam : IDisposable
    {
        public readonly string Root = Path.Combine(Path.GetTempPath(), "dota-transfer-test-" + Guid.NewGuid().ToString("N"));
        public readonly FakeApps Apps = new FakeApps();

        public FakeSteam()
        {
            Put("111", @"remote\cfg\dotakeys_personal.lst", "keys-from-main");
            Put("111", @"remote\user_convars.vcfg", Convars("\n", "name", "Main", "dota_camera_speed", "4000"));
            Put("111", @"remote\cfg\hero_grid_config.json", "grid-from-main");
            Put("111", @"remote\guides\axe_1.build", "axe-main");
            Put("111", @"remote\cfg\stats.dat", "stats-main");
            Put("222", @"remote\cfg\dotakeys_personal.lst", "keys-old");
            Put("222", @"remote\user_convars.vcfg", Convars("\n", "name", "Second", "dota_camera_speed", "1000"));
            Put("222", @"remote\guides\pudge_1.build", "pudge-second");
            Put("222", @"remote\cfg\stats.dat", "stats-second");
        }

        public BackupStore Backups { get { return new BackupStore(Path.Combine(Root, "backups")); } }
        public SettingsTransfer Transfer { get { return new SettingsTransfer(Backups, Apps); } }

        public Account Account(string id)
        {
            return new Account(id, "Игрок " + id, Path.Combine(Root, "userdata", id, "570"), null, DateTime.MinValue);
        }

        public string FilePath(string id, string path) { return Path.Combine(Account(id).DotaFolder, path); }
        public string Read(string id, string path) { return File.ReadAllText(FilePath(id, path)); }

        public void Put(string id, string path, string text)
        {
            string full = FilePath(id, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, text);
        }

        public static string Convars(string newLine, params string[] pairs)
        {
            var lines = new List<string> { "\"config\"", "{", "\t\"convars\"", "\t{" };
            for (int i = 0; i < pairs.Length; i += 2) lines.Add("\t\t\"" + pairs[i] + "\"\t\t\"" + pairs[i + 1] + "\"");
            lines.AddRange(new[] { "\t}", "}", "" });
            return string.Join(newLine, lines);
        }

        public void Dispose()
        {
            foreach (string file in Directory.GetFiles(Root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
            Directory.Delete(Root, true);
        }
    }

    internal static class Tests
    {
        private static readonly IList<SettingsGroup> All = SettingsGroups.All;

        private static void TransferCopiesChosenSettings()
        {
            using (var steam = new FakeSteam())
            {
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);

                Equal("keys-from-main", steam.Read("222", @"remote\cfg\dotakeys_personal.lst"));
                Equal("grid-from-main", steam.Read("222", @"remote\cfg\hero_grid_config.json"));
                True(steam.Read("222", @"remote\user_convars.vcfg").Contains("4000"), "скорость камеры перенесена");
            }
        }

        private static void TransferLeavesStatsAndOwnGuides()
        {
            using (var steam = new FakeSteam())
            {
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);

                Equal("stats-second", steam.Read("222", @"remote\cfg\stats.dat"));
                Equal("pudge-second", steam.Read("222", @"remote\guides\pudge_1.build"));
                Equal("axe-main", steam.Read("222", @"remote\guides\axe_1.build"));
            }
        }

        private static void TransferTakesOnlyChosenGroups()
        {
            using (var steam = new FakeSteam())
            {
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All.Where(group => group.Key == "grid"));

                Equal("grid-from-main", steam.Read("222", @"remote\cfg\hero_grid_config.json"));
                Equal("keys-old", steam.Read("222", @"remote\cfg\dotakeys_personal.lst"));
            }
        }

        private static void TransferDoesNotTouchSource()
        {
            using (var steam = new FakeSteam())
            {
                string before = Snapshot(steam.Account("111").DotaFolder);
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);
                Equal(before, Snapshot(steam.Account("111").DotaFolder));
            }
        }

        private static void TransferSetsCurrentFileTime()
        {
            using (var steam = new FakeSteam())
            {
                string path = @"remote\cfg\dotakeys_personal.lst";
                File.SetLastWriteTime(steam.FilePath("111", path), new DateTime(2020, 1, 1));
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);
                True(DateTime.Now - File.GetLastWriteTime(steam.FilePath("222", path)) < TimeSpan.FromMinutes(1), "время файла обновлено");
            }
        }

        private static void TransferOverwritesReadOnlyFile()
        {
            using (var steam = new FakeSteam())
            {
                string path = steam.FilePath("222", @"remote\cfg\dotakeys_personal.lst");
                File.SetAttributes(path, FileAttributes.ReadOnly);
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);
                Equal("keys-from-main", File.ReadAllText(path));
                True((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0, "защита от записи сохранилась");
            }
        }

        private static void SecondTransferChangesNothing()
        {
            using (var steam = new FakeSteam())
            {
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);
                int changed = steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);
                Equal("0", changed.ToString());
                Equal("1", steam.Backups.List().Count.ToString());
            }
        }

        private static void RestoreReturnsEverythingAsItWas()
        {
            using (var steam = new FakeSteam())
            {
                string before = Snapshot(steam.Account("222").DotaFolder);
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);
                True(before != Snapshot(steam.Account("222").DotaFolder), "перенос что-то изменил");

                steam.Transfer.Restore(steam.Backups.List().Single(), steam.Account("222"));
                Equal(before, Snapshot(steam.Account("222").DotaFolder));
            }
        }

        private static void RestoreCanBeUndone()
        {
            using (var steam = new FakeSteam())
            {
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);
                string transferred = Snapshot(steam.Account("222").DotaFolder);
                steam.Transfer.Restore(steam.Backups.List().Single(), steam.Account("222"));
                steam.Transfer.Restore(steam.Backups.List().First(), steam.Account("222"));
                Equal(transferred, Snapshot(steam.Account("222").DotaFolder));
            }
        }

        private static void FailedTransferReturnsOldSettings()
        {
            using (var steam = new FakeSteam())
            {
                string before = Snapshot(steam.Account("222").DotaFolder);
                string locked = steam.FilePath("222", @"remote\user_convars.vcfg");
                using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Throws<TransferException>(() => steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All));
                }
                Equal(before, Snapshot(steam.Account("222").DotaFolder));
            }
        }

        private static void FailedTransferRemovesAddedFiles()
        {
            using (var steam = new FakeSteam())
            {
                steam.Put("222", @"remote\guides\axe_1.build", "axe-second");
                string before = Snapshot(steam.Account("222").DotaFolder);
                string message = null;
                using (new FileStream(steam.FilePath("222", @"remote\guides\axe_1.build"), FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All); }
                    catch (TransferException error) { message = error.Message; }
                }
                Equal(before, Snapshot(steam.Account("222").DotaFolder));
                True(message != null && message.Contains("прежние настройки на месте"), "сообщение об откате: " + message);
            }
        }

        private static void RunningSteamOrDotaStopsTransfer()
        {
            using (var steam = new FakeSteam())
            {
                string before = Snapshot(steam.Account("222").DotaFolder);
                steam.Apps.Steam = true;
                Throws<TransferException>(() => steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All));
                steam.Apps.Steam = false;
                steam.Apps.Dota = true;
                Throws<TransferException>(() => steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All));
                Equal(before, Snapshot(steam.Account("222").DotaFolder));
            }
        }

        private static void SameAccountIsRejected()
        {
            using (var steam = new FakeSteam())
            {
                Throws<TransferException>(() => steam.Transfer.Transfer(steam.Account("111"), steam.Account("111"), All));
            }
        }

        private static void BackupOfOtherAccountIsRejected()
        {
            using (var steam = new FakeSteam())
            {
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);
                Throws<TransferException>(() => steam.Transfer.Restore(steam.Backups.List().Single(), steam.Account("111")));
            }
        }

        private static void BackupCannotWriteOutsideDotaFolder()
        {
            using (var steam = new FakeSteam())
            {
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);
                string manifest = Path.Combine(steam.Backups.List().Single().Folder, "backup.txt");
                File.AppendAllText(manifest, "missing=..\\..\\111\\570\\remote\\cfg\\stats.dat\r\n");

                Throws<InvalidDataException>(() => steam.Transfer.Restore(steam.Backups.List().Single(), steam.Account("222")));
                Equal("stats-main", steam.Read("111", @"remote\cfg\stats.dat"));
            }
        }

        private static void EmptyPathIsRejected()
        {
            Throws<InvalidDataException>(() => SafePath.Combine(Path.GetTempPath(), ""));
        }

        private static void BrokenBackupIsNotListed()
        {
            using (var steam = new FakeSteam())
            {
                Directory.CreateDirectory(Path.Combine(steam.Backups.Root, "empty"));
                string broken = Path.Combine(steam.Backups.Root, "broken");
                Directory.CreateDirectory(broken);
                File.WriteAllText(Path.Combine(broken, "backup.txt"), "dota2-settings-backup 1\r\naccount=222\r\ndate=мусор");
                Equal("0", steam.Backups.List().Count.ToString());
            }
        }

        private static void PersonalValuesStayOnTarget()
        {
            byte[] source = Encoding.UTF8.GetBytes(FakeSteam.Convars("\r\n", "name", "Главный", "password", "secret-main", "volume", "0.5"));
            byte[] target = Encoding.UTF8.GetBytes(FakeSteam.Convars("\r\n", "name", "Второй", "password", "secret-second", "volume", "1"));

            string merged = Encoding.UTF8.GetString(PersonalValues.Keep(source, target));

            Equal(FakeSteam.Convars("\r\n", "name", "Второй", "password", "secret-second", "volume", "0.5"), merged);
        }

        private static void PersonalValuesAreDroppedForNewFile()
        {
            byte[] source = Encoding.UTF8.GetBytes(FakeSteam.Convars("\n", "name", "Main", "password", "secret", "volume", "0.5"));
            Equal(FakeSteam.Convars("\n", "volume", "0.5"), Encoding.UTF8.GetString(PersonalValues.Keep(source, null)));
        }

        private static void ConvarsWithoutSettingsAreSkipped()
        {
            using (var steam = new FakeSteam())
            {
                string before = steam.Read("222", @"remote\user_convars.vcfg");
                steam.Put("111", @"remote\user_convars.vcfg", FakeSteam.Convars("\n", "name", "Main"));
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);

                Equal(before, steam.Read("222", @"remote\user_convars.vcfg"));
                Equal("keys-from-main", steam.Read("222", @"remote\cfg\dotakeys_personal.lst"));
            }
        }

        private static void FinderReadsNamesAndSkipsForeignFolders()
        {
            using (var steam = new FakeSteam())
            {
                Directory.CreateDirectory(Path.Combine(steam.Root, "config"));
                File.WriteAllText(Path.Combine(steam.Root, "config", "loginusers.vdf"),
                    "\"users\"\n{\n\t\"76561197960265839\"\n\t{\n\t\t\"PersonaName\"\t\t\"Игрок \\\"Один\\\"\"\n\t}\n}\n");
                Directory.CreateDirectory(Path.Combine(steam.Root, "userdata", "0", "570", "remote"));
                Directory.CreateDirectory(Path.Combine(steam.Root, "userdata", "ac", "570", "remote"));
                Directory.CreateDirectory(Path.Combine(steam.Root, "userdata", "333", "730"));

                IDictionary<string, string> names = AccountFinder.Find(steam.Root).ToDictionary(a => a.Id, a => a.Name);

                Equal("111,222", string.Join(",", names.Keys.OrderBy(id => id)));
                Equal("Игрок \"Один\"", names["111"]);
                Equal("Аккаунт 222", names["222"]);
            }
        }

        private static void TransferDoesNotChangeAccountOrder()
        {
            using (var steam = new FakeSteam())
            {
                foreach (string id in new[] { "111", "222" })
                {
                    steam.Put(id, @"remote\cfg\last_match.dat", "match");
                    foreach (string file in Directory.GetFiles(steam.Account(id).DotaFolder, "*", SearchOption.AllDirectories))
                    {
                        File.SetLastWriteTime(file, id == "111" ? new DateTime(2026, 12, 17) : new DateTime(2026, 11, 25));
                    }
                }
                steam.Transfer.Transfer(steam.Account("111"), steam.Account("222"), All);

                IList<Account> accounts = AccountFinder.Find(steam.Root);
                Equal("111,222", string.Join(",", accounts.Select(account => account.Id)));
                Equal("2026-11-25", accounts[1].LastPlayed.ToString("yyyy-MM-dd"));
            }
        }

        private static void VdfSurvivesBrokenText()
        {
            foreach (string text in new[] { "", "{", "}", "\"a", "\"a\" {", "\"a\" \"b", "a b } c", "// x" }) VdfReader.Parse(text);
        }

        private static string Snapshot(string folder)
        {
            return string.Join("\n", Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => path.Substring(folder.Length) + "=" + File.ReadAllText(path)));
        }

        private static void Equal(string expected, string actual)
        {
            if (expected != actual) throw new Exception("ожидали:\n" + expected + "\nполучили:\n" + actual);
        }

        private static void True(bool condition, string what)
        {
            if (!condition) throw new Exception("не выполнено: " + what);
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception("ожидали ошибку " + typeof(T).Name);
        }

        private static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            MethodInfo[] tests = typeof(Tests).GetMethods(BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(method => method.GetParameters().Length == 0 && method.ReturnType == typeof(void))
                .Where(method => !method.Name.StartsWith("<", StringComparison.Ordinal)) // лямбды компилятора
                .ToArray();
            int failed = 0;
            foreach (MethodInfo test in tests)
            {
                try
                {
                    test.Invoke(null, null);
                    Console.WriteLine("ok    " + test.Name);
                }
                catch (TargetInvocationException error)
                {
                    failed++;
                    Console.WriteLine("FAIL  " + test.Name + ": " + error.InnerException.Message);
                }
            }
            Console.WriteLine("Всего " + tests.Length + ", с ошибкой " + failed);
            return failed == 0 ? 0 : 1;
        }
    }
}
