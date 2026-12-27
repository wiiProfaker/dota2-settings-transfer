using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DotaSettings.Core
{
    /// <summary>Группа настроек, которую можно перенести отдельно от других.</summary>
    public sealed class SettingsGroup
    {
        public readonly string Key;
        public readonly string Title;
        private readonly string[] _patterns;

        public SettingsGroup(string key, string title, params string[] patterns)
        {
            Key = key;
            Title = title;
            _patterns = patterns;
        }

        /// <summary>Пути файлов группы относительно папки 570, которые есть на аккаунте.</summary>
        public IList<string> FindFiles(string dotaFolder)
        {
            return _patterns
                .SelectMany(pattern => FindByPattern(dotaFolder, pattern))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static IEnumerable<string> FindByPattern(string dotaFolder, string pattern)
        {
            string relativeFolder = Path.GetDirectoryName(pattern);
            string folder = Path.Combine(dotaFolder, relativeFolder);
            if (!Directory.Exists(folder)) return Enumerable.Empty<string>();

            return Directory.GetFiles(folder, Path.GetFileName(pattern))
                .Select(file => Path.Combine(relativeFolder, Path.GetFileName(file)));
        }
    }

    public static class SettingsGroups
    {
        /// <summary>
        /// Dota держит настройки в трёх копиях: облачная (remote), рабочая (local) и «как было в облаке» (_lastclouded).
        /// Переносим все три, иначе игра посчитает их разными и может вернуть старые.
        /// </summary>
        public static readonly IList<SettingsGroup> All = new[]
        {
            new SettingsGroup("keys", "Горячие клавиши",
                @"remote\cfg\dotakeys_personal.lst",
                @"remote\user_keys.vcfg",
                @"local\cfg\user_keys_0_slot*.vcfg",
                @"local\cfg\user_keys_0_slot*.vcfg_lastclouded",
                @"remote\scripts\control_groups.txt"),
            new SettingsGroup("game", "Настройки игры и колесо чата",
                @"remote\user_convars.vcfg",
                @"local\cfg\user_convars_0_slot*.vcfg",
                @"local\cfg\user_convars_0_slot*.vcfg_lastclouded"),
            new SettingsGroup("video", "Графика и звук",
                @"local\cfg\video.txt",
                @"local\cfg\machine_convars.vcfg"),
            new SettingsGroup("grid", "Сетка героев",
                @"remote\cfg\hero_grid_config.json"),
            new SettingsGroup("guides", "Гайды",
                @"remote\guides\*.build",
                @"remote\cfg\herobuilds.cfg")
        };
    }
}
