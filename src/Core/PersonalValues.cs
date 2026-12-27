using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DotaSettings.Core
{
    /// <summary>
    /// В файлах convars рядом с настройками лежат личные данные аккаунта: имя игрока, пароль лобби, счётчики.
    /// При переносе они остаются такими, какими были на аккаунте-получателе.
    /// </summary>
    public static class PersonalValues
    {
        // Latin1 переводит каждый байт в один символ и обратно, поэтому текст в любой кодировке не портится.
        private static readonly Encoding Bytes = Encoding.GetEncoding("ISO-8859-1");
        private static readonly Regex ValueLine = new Regex("^\\s*\"([^\"]+)\"\\s+\"", RegexOptions.Compiled);

        private static readonly HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "name",
            "password",
            "dota_client_first_session",
            "dota_conduct_scorecard_latest_ack_seq_num",
            "dota_dashboard_launch_count",
            "dota_last_acknowledged_plus_status",
            "dota_new_player",
            "dota_new_player_pool_matches_played",
            "dota_new_player_seen_learn_tab",
            "dota_turbo_matches_played"
        };

        public static bool MayContain(string relativePath)
        {
            return relativePath.IndexOf("convars", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Настройки из source, личные значения из target. target равен null, если файла ещё нет.
        /// Возвращает null, если в source нет ни одной настройки и переносить нечего.
        /// </summary>
        public static byte[] Keep(byte[] source, byte[] target)
        {
            string[] sourceLines = Bytes.GetString(source).Split('\n');
            string ending = sourceLines[0].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "";

            IList<string> settings = sourceLines.Where(line => !IsPersonal(line)).ToList();
            IList<string> personal = target == null
                ? new List<string>()
                : Bytes.GetString(target).Split('\n').Where(IsPersonal).Select(line => line.TrimEnd('\r') + ending).ToList();

            int insertAt = settings.TakeWhile(line => !ValueLine.IsMatch(line)).Count();
            if (insertAt == settings.Count) return null;

            IEnumerable<string> merged = settings.Take(insertAt).Concat(personal).Concat(settings.Skip(insertAt));
            return Bytes.GetBytes(string.Join("\n", merged));
        }

        private static bool IsPersonal(string line)
        {
            Match match = ValueLine.Match(line);
            return match.Success && Names.Contains(match.Groups[1].Value);
        }
    }
}
