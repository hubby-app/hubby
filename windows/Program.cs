using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace HubbyApp
{
    static class Program
    {
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HubbyApp");

        [STAThread]
        static void Main(string[] args)
        {
            using var mutex = new Mutex(true, @"Local\HubbyApp.Single", out bool first);
            using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HubbyApp.Show");
            bool tray = Array.IndexOf(args, "--tray") >= 0;
            // after an update the previous version is still closing
            if (!first && Array.IndexOf(args, "--updated") >= 0)
            {
                try { first = mutex.WaitOne(20000); } catch (AbandonedMutexException) { first = true; }
            }
            if (!first) { showSignal.Set(); return; }

            AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            {
                using var s = Resource(new AssemblyName(e.Name).Name + ".dll");
                return s == null ? null : Assembly.Load(ReadAll(s));
            };
            Directory.CreateDirectory(DataDir);
            if (Updater.Apply(tray)) return; // a version downloaded earlier takes over
            Updater.RemoveOldFile();
            Extract("WebView2Loader.dll");
            Extract("icon.png");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Run(showSignal, tray);
            GC.KeepAlive(mutex);
        }

        // Separate method: WebView2 types may load only after AssemblyResolve is set.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Run(EventWaitHandle showSignal, bool tray)
        {
            Toasts.Register();
            using var form = new MainForm(tray);
            var wait = ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) =>
            {
                try { form.BeginInvoke(new Action(form.ShowWindow)); } catch (InvalidOperationException) { }
            }, null, -1, false);
            Application.Run(form);
            wait.Unregister(null);
        }

        public static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name);

        public static byte[] ReadAll(Stream s)
        {
            using var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        }

        static void Extract(string name)
        {
            string path = Path.Combine(DataDir, name);
            using var s = Resource(name);
            if (File.Exists(path) && new FileInfo(path).Length == s.Length) return;
            File.WriteAllBytes(path, ReadAll(s));
        }
    }
}
