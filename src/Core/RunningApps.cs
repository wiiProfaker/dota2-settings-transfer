using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace DotaSettings.Core
{
    public interface IRunningApps
    {
        bool IsSteamRunning();
        bool IsDotaRunning();
    }

    public sealed class RunningApps : IRunningApps
    {
        private readonly string _onlyFromFolder;

        /// <param name="onlyFromFolder">null — считать любой запущенный Steam. Иначе только Steam из этой папки:
        /// нужно, когда папка задана вручную и к запущенному Steam не относится.</param>
        public RunningApps(string onlyFromFolder)
        {
            _onlyFromFolder = onlyFromFolder == null ? null : Path.GetFullPath(onlyFromFolder).TrimEnd('\\') + "\\";
        }

        public bool IsSteamRunning()
        {
            return Any("steam", process => _onlyFromFolder == null || IsFromFolder(process));
        }

        public bool IsDotaRunning()
        {
            return Any("dota2", process => true);
        }

        public static void CloseSteam(string steamFolder)
        {
            using (Process.Start(Path.Combine(steamFolder, "steam.exe"), "-shutdown")) { }
        }

        private static bool Any(string name, Func<Process, bool> matches)
        {
            Process[] processes = Process.GetProcessesByName(name);
            try { return processes.Any(matches); }
            finally { foreach (Process process in processes) process.Dispose(); }
        }

        private bool IsFromFolder(Process process)
        {
            try
            {
                return process.MainModule.FileName.StartsWith(_onlyFromFolder, StringComparison.OrdinalIgnoreCase);
            }
            catch (Win32Exception) { return true; }
            catch (InvalidOperationException) { return false; }
        }
    }
}
