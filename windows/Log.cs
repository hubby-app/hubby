using System;
using System.IO;
using System.Linq;

namespace HubbyApp
{
    /// What happened after "Привет, Хабби", to find out why it did not work. No words and no sound, only steps and loudness.
    static class Log
    {
        static readonly string FileName = Path.Combine(Program.DataDir, "voice.log");
        static readonly object gate = new();

        public static void Add(string line)
        {
            lock (gate)
                try
                {
                    if (File.Exists(FileName) && new FileInfo(FileName).Length > 60000) File.WriteAllLines(FileName, File.ReadAllLines(FileName).Reverse().Take(200).Reverse().ToArray());
                    File.AppendAllText(FileName, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.f ") + line + Environment.NewLine);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }
}
