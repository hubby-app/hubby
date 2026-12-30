using System;
using System.Collections.Generic;
using System.IO;

namespace HubbyApp
{
    /// Choices that belong to this computer, one "name=value" per line.
    static class Settings
    {
        static readonly string FileName = Path.Combine(Program.DataDir, "settings.txt");
        static Dictionary<string, string> values;

        static Dictionary<string, string> Values
        {
            get
            {
                if (values != null) return values;
                values = new Dictionary<string, string>();
                try
                {
                    if (File.Exists(FileName))
                        foreach (var line in File.ReadAllLines(FileName))
                        {
                            int i = line.IndexOf('=');
                            if (i > 0) values[line.Substring(0, i)] = line.Substring(i + 1);
                        }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                return values;
            }
        }

        static string Get(string name, string other) => Values.TryGetValue(name, out var v) ? v : other;
        static void Set(string name, string value)
        {
            if (Get(name, null) == value) return;
            Values[name] = value;
            try { File.WriteAllLines(FileName, System.Linq.Enumerable.Select(Values, v => v.Key + "=" + v.Value)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        /// How long a notification stays on the screen; the same choice as for messages inside the window.
        public static int ToastSeconds
        {
            get => int.TryParse(Get("toast", "3"), out int n) ? Math.Max(1, Math.Min(n, 60)) : 3;
            set => Set("toast", value.ToString());
        }
        /// Reminders are shown even while Windows is in "do not disturb".
        public static bool Priority { get => Get("priority", "1") == "1"; set => Set("priority", value ? "1" : "0"); }
        /// A reminder in the corner stays until it is clicked or closed.
        public static bool Stay { get => Get("stay", "0") == "1"; set => Set("stay", value ? "1" : "0"); }
        /// Hubby answers to "Привет, Хабби".
        public static bool Wake { get => Get("wake", "0") == "1"; set => Set("wake", value ? "1" : "0"); }
    }
}
