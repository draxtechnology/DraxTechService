#region usings
using System.Configuration;
using System.IO;
using System.Text.RegularExpressions;
#endregion

namespace DraxTechnology
{
    internal static class AmxFolders
    {
        // AMX's own root folder: where its Temp\Current.Nwm, its logs and the
        // network-manager inis live. The installer puts each service instance
        // one level down (C:\AMX1\NWM1..4, Product.wxs) and stamps that folder
        // into Configuration, so the root is its parent. A single legacy
        // install configured straight at C:\AMX1 has no NWM{n} leaf and is its
        // own root. AmxRoot in App.config overrides both for an AMX that lives
        // somewhere else entirely.
        public static string Root(string basefolder)
        {
            string configured = ConfigurationManager.AppSettings["AmxRoot"]?.Trim();
            if (!string.IsNullOrEmpty(configured))
                return configured;

            string trimmed = basefolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string leaf = Path.GetFileName(trimmed);
            if (Regex.IsMatch(leaf, @"^NWM\d+$", RegexOptions.IgnoreCase))
            {
                string parent = Path.GetDirectoryName(trimmed);
                if (!string.IsNullOrEmpty(parent))
                    return parent;
            }
            return basefolder;
        }

        // The ESPA / ARM events database (text name -> node, loop, device),
        // under the instance's data folder.  SQLite creates the file but not
        // the folder, so a fresh NWM1 folder failed with "SQLite Error 14:
        // unable to open database file" and the panel never started (Mike's
        // Autronica site, 2026-12-09).  An install that moved from C:\AMX1 to
        // C:\AMX1\NWM1 left its database at the root: copy it across once so
        // the devices keep the addresses AMX already has.
        public static string EventsDbPath(string basefolder, System.Action<string> log = null)
        {
            string dbPath = Path.Combine(basefolder, "data", "events.db");
            Directory.CreateDirectory(Path.GetDirectoryName(dbPath));
            if (!File.Exists(dbPath))
            {
                string legacy = Path.Combine(Root(basefolder), "data", "events.db");
                if (File.Exists(legacy) && !string.Equals(Path.GetFullPath(legacy), Path.GetFullPath(dbPath), System.StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(legacy, dbPath);
                    log?.Invoke("Events DB: copied " + legacy + " to " + dbPath);
                }
            }
            return dbPath;
        }
    }
}
