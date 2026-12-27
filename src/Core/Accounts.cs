using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace DotaSettings.Core
{
    public sealed class Account
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string DotaFolder;
        public readonly string AvatarPath;
        public readonly DateTime LastPlayed;

        public Account(string id, string name, string dotaFolder, string avatarPath, DateTime lastPlayed)
        {
            Id = id;
            Name = name;
            DotaFolder = dotaFolder;
            AvatarPath = avatarPath;
            LastPlayed = lastPlayed;
        }
    }

    public static class SteamFolder
    {
        private static readonly string[][] RegistryPlaces =
        {
            new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath" },
            new[] { @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath" },
            new[] { @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath" }
        };

        /// <summary>Возвращает папку Steam или null, если она не найдена.</summary>
        public static string Locate()
        {
            return RegistryPlaces
                .Select(place => Registry.GetValue(place[0], place[1], null) as string)
                .Where(IsSteamFolder)
                .Select(Path.GetFullPath)
                .FirstOrDefault();
        }

        public static bool IsSteamFolder(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && Directory.Exists(Path.Combine(path, "userdata"));
        }
    }

    public static class AccountFinder
    {
        public const string DotaAppId = "570";
        private const ulong SteamIdOffset = 76561197960265728UL;

        /// <summary>Аккаунты, с которых на этом компьютере заходили в Dota 2. Недавние идут первыми.</summary>
        public static IList<Account> Find(string steamFolder)
        {
            VdfNode logins = ReadVdf(Path.Combine(steamFolder, "config", "loginusers.vdf"));
            return Directory.GetDirectories(Path.Combine(steamFolder, "userdata"))
                .Where(folder => IsAccountId(Path.GetFileName(folder)))
                .Where(folder => HasDotaSettings(Path.Combine(folder, DotaAppId)))
                .Select(folder => CreateAccount(steamFolder, folder, logins))
                .OrderByDescending(account => account.LastPlayed)
                .ToList();
        }

        private static bool IsAccountId(string name)
        {
            uint id;
            return uint.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
        }

        private static bool HasDotaSettings(string dotaFolder)
        {
            return Directory.Exists(Path.Combine(dotaFolder, "remote"))
                || Directory.Exists(Path.Combine(dotaFolder, "local"));
        }

        private static Account CreateAccount(string steamFolder, string accountFolder, VdfNode logins)
        {
            string id = Path.GetFileName(accountFolder);
            string steamId = (SteamIdOffset + ulong.Parse(id, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture);
            string avatar = Path.Combine(steamFolder, "config", "avatarcache", steamId + ".png");
            string dotaFolder = Path.Combine(accountFolder, DotaAppId);

            return new Account(
                id,
                FindName(accountFolder, logins, steamId) ?? "Аккаунт " + id,
                dotaFolder,
                File.Exists(avatar) ? avatar : null,
                FindLastPlayed(dotaFolder));
        }

        private static string FindName(string accountFolder, VdfNode logins, string steamId)
        {
            string name = logins == null ? null : logins.FindValue("users", steamId, "PersonaName");
            if (!string.IsNullOrWhiteSpace(name)) return name;

            VdfNode config = ReadVdf(Path.Combine(accountFolder, "config", "localconfig.vdf"));
            name = config == null ? null : config.FindValue("UserLocalConfigStore", "friends", "PersonaName");
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }

        /// <summary>Дата последнего матча. Берём файл, который перенос не меняет: иначе аккаунт-получатель
        /// стал бы самым свежим, и в следующий раз программа предложила бы его как источник.</summary>
        private static DateTime FindLastPlayed(string dotaFolder)
        {
            string lastMatch = Path.Combine(dotaFolder, @"remote\cfg\last_match.dat");
            return File.Exists(lastMatch) ? File.GetLastWriteTime(lastMatch) : DateTime.MinValue;
        }

        /// <summary>Имена нужны только для показа, поэтому нечитаемый файл не мешает работе: покажем номер аккаунта.</summary>
        private static VdfNode ReadVdf(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                return VdfReader.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (FormatException) { return null; }
        }
    }
}
