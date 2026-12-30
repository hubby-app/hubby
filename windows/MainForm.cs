using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace HubbyApp
{
    class MainForm : Form
    {
        const string Host = "hubby.rovex.cc";
        const string Home = "https://" + Host + "/app/";
        const string OldHost = "reminder.rovex.cc"; // the address used by version 1.0
        const string SessionCookie = "__Host-hubby";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string RunName = "Hubby";
        static readonly string BoundsFile = Path.Combine(Program.DataDir, "window.txt");
        static readonly string ForgetFile = Path.Combine(Program.DataDir, "forget-session"); // "Remember me" is off
        static readonly string MovedFile = Path.Combine(Program.DataDir, "moved-to-hubby");
        static readonly string HintFile = Path.Combine(Program.DataDir, "tray-hint-shown");

        readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(0x11, 0x0e, 0x1a) };
        readonly Panel offline = new() { Dock = DockStyle.Fill, Visible = false, BackColor = Color.FromArgb(0x11, 0x0e, 0x1a) };
        readonly NotifyIcon tray = new();
        readonly System.Windows.Forms.Timer syncTimer = new() { Interval = 20000 };
        readonly System.Windows.Forms.Timer retryTimer = new() { Interval = 15000 };
        readonly System.Windows.Forms.Timer checkTimer = new() { Interval = 30000 };
        readonly System.Windows.Forms.Timer quietTimer = new() { Interval = 2000 };
        readonly System.Windows.Forms.Timer callTimer = new() { Interval = 40000 };
        readonly ToolStripMenuItem wakeItem = new("Откликаться на «Привет, Хабби»");
        bool russian;
        CallWindow call; // the small window in the corner
        readonly System.Windows.Forms.Timer applyTimer = new() { Interval = 10000 };
        readonly JavaScriptSerializer json = new();
        bool startHidden, exiting, moving, updating;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public MainForm(bool startHidden)
        {
            this.startHidden = startHidden;
            Text = "Hubby";
            using (var s = Program.Resource("hubby.ico")) Icon = new Icon(s);
            BackColor = Color.FromArgb(0x11, 0x0e, 0x1a);
            float k = DeviceDpi / 96f;
            MinimumSize = new Size((int)(380 * k), (int)(560 * k));
            Size = new Size((int)(1100 * k), (int)(800 * k));
            StartPosition = FormStartPosition.CenterScreen;
            RestoreBounds_();

            var label = new Label { Dock = DockStyle.Fill, ForeColor = Color.White, Font = new Font("Segoe UI", 13), TextAlign = ContentAlignment.MiddleCenter,
                Text = "Нет связи с сервером Hubby.\nПриложение подключится само, как только появится интернет." };
            offline.Controls.Add(label);
            Controls.Add(web);
            Controls.Add(offline);
            SetupTray();

            // While hidden, the page itself stops syncing: fetch what was added on the phone.
            syncTimer.Tick += (_, _) => Script("if (document.hidden && window.hubbyRefresh) hubbyRefresh()");
            retryTimer.Tick += (_, _) => { retryTimer.Stop(); web.CoreWebView2?.Navigate(Home); };
            checkTimer.Tick += async (_, _) =>
            {
                checkTimer.Interval = 60 * 60 * 1000; // soon after the start, then every hour
                await Updater.CheckAsync();
            };
            applyTimer.Tick += (_, _) => { if (Updater.Ready && !Visible && call == null) ApplyUpdate(); };
            // the page plays the sound of a reminder itself
            quietTimer.Tick += (_, _) => { if (web.CoreWebView2 != null) web.CoreWebView2.IsMuted = Toasts.Quiet; };
            quietTimer.Start();
            callTimer.Tick += (_, _) => EndCall(); // the page did not answer
            Wake.Changed += () => Later(SendState);
            Wake.Called += () => Later(OnCalled);
            Wake.Sound += (pcm, before) => Later(() => web.CoreWebView2?.PostWebMessageAsJson("{\"type\":\"voice-sound\",\"before\":" + (before ? "true" : "false") + ",\"data\":\"" + Convert.ToBase64String(pcm) + "\"}"));
            checkTimer.Start();
            applyTimer.Start();
            var _h = Handle; // the page must run even when started straight to the tray
            SetDark(true);
            BeginInvoke(new Action(InitWeb));
        }

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden) { startHidden = false; value = false; }
            base.SetVisibleCore(value);
        }

        async void InitWeb()
        {
            try
            {
                CoreWebView2Environment.SetLoaderDllFolderPath(Program.DataDir);
                // reminders must fire on time while the window is hidden
                var options = new CoreWebView2EnvironmentOptions("--disable-background-timer-throttling --disable-renderer-backgrounding " +
                    "--disable-backgrounding-occluded-windows --autoplay-policy=no-user-gesture-required --disable-features=IntensiveWakeUpThrottling");
                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.DataDir, "WebView2"), options);
                await web.EnsureCoreWebView2Async(env);
                var core = web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = true;

                core.PermissionRequested += (_, e) =>
                {
                    if (e.PermissionKind == CoreWebView2PermissionKind.Notifications && IsHost(e.Uri, Host)) e.State = CoreWebView2PermissionState.Allow;
                };
                core.NavigationStarting += (_, e) => { if (!IsHome(e.Uri) && !(moving && IsHost(e.Uri, OldHost))) { e.Cancel = true; OpenExternal(e.Uri); } };
                core.NewWindowRequested += (_, e) => { e.Handled = true; OpenExternal(e.Uri); };
                core.NavigationCompleted += (_, e) =>
                {
                    if (moving) return;
                    if (!e.IsSuccess && e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                    offline.Visible = !e.IsSuccess;
                    web.Visible = e.IsSuccess;
                    if (!e.IsSuccess) retryTimer.Start();
                };
                core.ProcessFailed += (_, e) =>
                {
                    if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) core.Reload();
                    else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) { exiting = true; Application.Restart(); }
                };
                core.WebMessageReceived += OnMessage;
                bool forget = File.Exists(ForgetFile);
                if (!File.Exists(MovedFile)) await MoveFromOldAddress(core, forget);
                using (var r = new StreamReader(Program.Resource("bridge.js"), Encoding.UTF8))
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(r.ReadToEnd());
                await core.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Notifications, "https://" + Host, CoreWebView2PermissionState.Allow);
                if (forget) core.CookieManager.DeleteCookies(SessionCookie, Home);
                core.Navigate(Home);
                syncTimer.Start();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                Fail("Не найден компонент Microsoft Edge WebView2 Runtime.\nУстановите его с сайта Microsoft и запустите Hubby снова.");
            }
            catch (Exception ex) { Fail("Не удалось запустить Hubby:\n" + ex.Message); }
        }

        void Fail(string text)
        {
            MessageBox.Show(text, "Hubby", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Exit();
        }

        static bool IsHost(string uri, string host) => Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host == host;
        static bool IsHome(string uri) => IsHost(uri, Host) && new Uri(uri).AbsolutePath.StartsWith("/app/", StringComparison.Ordinal);

        // Version 1.0 worked at another address. Its sign-in, settings, reminders and drafts are taken along once.
        async Task MoveFromOldAddress(CoreWebView2 core, bool forget)
        {
            moving = true;
            try
            {
                var done = new TaskCompletionSource<bool>();
                void Completed(object s, CoreWebView2NavigationCompletedEventArgs e) => done.TrySetResult(e.IsSuccess);
                core.NavigationCompleted += Completed;
                core.Navigate("https://" + OldHost + "/styles.css"); // any small file of the old site opens its storage
                bool ok = await Task.WhenAny(done.Task, Task.Delay(10000)) == done.Task && done.Task.Result;
                core.NavigationCompleted -= Completed;
                if (!ok) return; // offline: tried again at the next start

                string data = await core.ExecuteScriptAsync("Object.fromEntries(Object.entries(localStorage).filter(([k]) => k.startsWith('hubby')))");
                if (data != "null" && data != "{}")
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(
                        "if (location.origin === 'https://" + Host + "' && !localStorage.getItem('hubbyApp.moved')) {" +
                        "localStorage.setItem('hubbyApp.moved', '1');" +
                        "for (const [k, v] of Object.entries(" + data + ")) if (localStorage.getItem(k) === null) localStorage.setItem(k, v); }");
                var here = await core.CookieManager.GetCookiesAsync(Home);
                if (!forget && !here.Any(c => c.Name == SessionCookie))
                    foreach (var old in await core.CookieManager.GetCookiesAsync("https://" + OldHost + "/"))
                    {
                        if (old.Name != SessionCookie) continue;
                        var cookie = core.CookieManager.CreateCookie(old.Name, old.Value, Host, "/");
                        cookie.IsSecure = true;
                        cookie.IsHttpOnly = true;
                        cookie.SameSite = CoreWebView2CookieSameSiteKind.Strict;
                        cookie.Expires = old.Expires;
                        core.CookieManager.AddOrUpdateCookie(cookie);
                    }
                File.WriteAllText(MovedFile, "");
            }
            catch (Exception ex) when (ex is COMException || ex is IOException || ex is ArgumentException) { }
            finally { moving = false; }
        }

        static void OpenExternal(string uri)
        {
            if (Uri.TryCreate(uri, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http" || u.Scheme == "mailto"))
                Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
        }

        async void Script(string code)
        {
            try { if (web.CoreWebView2 != null) await web.CoreWebView2.ExecuteScriptAsync(code); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is COMException) { }
        }

        void Later(Action act)
        {
            try { BeginInvoke(act); } catch (InvalidOperationException) { } // closing
        }

        // ---------- "Привет, Хабби" ----------

        void UpdateWake()
        {
            if (Settings.Wake && russian && !exiting) Wake.Start(); else Wake.Stop();
            SendState();
        }

        void SetWake(bool on)
        {
            if (on && Wake.Now == Wake.State.Failed) Wake.Stop(); // try again
            Settings.Wake = on;
            UpdateWake();
        }

        async void OnCalled()
        {
            callTimer.Stop();
            callTimer.Start();
            // somebody who works in the window sees everything there, otherwise the corner is enough
            bool corner = !Visible || WindowState == FormWindowState.Minimized || ActiveForm != this;
            string accepted = "no page";
            try { if (web.CoreWebView2 != null) accepted = await web.CoreWebView2.ExecuteScriptAsync("window.hubbyVoice ? hubbyVoice.called(" + (corner ? "true" : "false") + ") : 'old page'"); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is COMException) { }
            Log.Add("called, corner " + corner + ", page: " + accepted);
            if (accepted != "true") EndCall();
        }

        void EndCall()
        {
            callTimer.Stop();
            Wake.EndStream();
        }

        void CallStep(Dictionary<string, object> m)
        {
            string Str(string name) => m.TryGetValue(name, out var v) ? v as string ?? "" : "";
            string step = Str("step");
            if (step != "level") Log.Add("step " + step + " " + Str("info"));
            if (step == "gone") { call?.Close(); return; }
            if (step == "level" && call == null) return;
            if (call == null)
            {
                call = new CallWindow(CallAnswer);
                call.FormClosed += (_, _) => call = null;
            }
            if (step == "listen") call.Listen(0);
            else if (step == "level") call.Listen(Convert.ToDouble(m["level"]));
            else if (step == "busy") call.Busy();
            else if (step == "result") call.Result(Str("title"), Str("when"), Str("details"), Str("said"), Equals(m["ready"], true));
            else if (step == "note") call.Note(Str("text"), Equals(m["good"], true), Convert.ToDouble(m["seconds"]));
            if (call != null && !call.Visible) call.Show();
        }

        async void CallAnswer(string what)
        {
            Log.Add("answer " + what);
            if (what == "edit") ShowWindow();
            string done = "null";
            try { if (web.CoreWebView2 != null) done = await web.CoreWebView2.ExecuteScriptAsync("window.hubbyVoice ? hubbyVoice.answer('" + what + "') : null"); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is COMException) { }
            if (done != "true") call?.Close();
        }

        void SendState()
        {
            wakeItem.Checked = Settings.Wake;
            web.CoreWebView2?.PostWebMessageAsJson(json.Serialize(new Dictionary<string, object> {
                ["type"] = "app-state", ["priority"] = Settings.Priority, ["stay"] = Settings.Stay, ["wake"] = Settings.Wake, ["wakeState"] = Wake.Now.ToString(), ["percent"] = Wake.Percent }));
        }

        void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!IsHome(e.Source)) return;
            var msg = json.Deserialize<Dictionary<string, object>>(e.TryGetWebMessageAsString());
            string Str(string name) => msg.TryGetValue(name, out var v) ? v as string ?? "" : "";
            if (Str("type") == "theme") SetDark(Equals(msg["dark"], true));
            else if (Str("type") == "app-state") SendState();
            else if (Str("type") == "toast-time") { if (msg["seconds"] is int n) Settings.ToastSeconds = n; }
            else if (Str("type") == "priority") { Settings.Priority = Equals(msg["on"], true); SendState(); }
            else if (Str("type") == "stay") { Settings.Stay = Equals(msg["on"], true); SendState(); }
            else if (Str("type") == "wake") SetWake(Equals(msg["on"], true));
            else if (Str("type") == "language") { russian = Str("lang") == "ru"; UpdateWake(); }
            else if (Str("type") == "voice-end") EndCall();
            else if (Str("type") == "voice-step") CallStep(msg);
            else if (Str("type") == "autostart-state") SendAutostart();
            else if (Str("type") == "autostart") SetAutostart(Equals(msg["on"], true));
            else if (Str("type") == "remember")
            {
                if (Equals(msg["on"], true)) File.Delete(ForgetFile);
                else File.WriteAllText(ForgetFile, "");
            }
            else if (Str("type") == "notify")
            {
                string id = Str("id");
                var buttons = ((System.Collections.IEnumerable)msg["actions"]).Cast<Dictionary<string, object>>()
                    .Select(a => new KeyValuePair<string, string>((string)a["action"], (string)a["title"]));
                try { Toasts.Show(Str("title"), Str("body"), buttons, action => BeginInvoke(new Action(() => OnToast(action, id)))); }
                catch (Exception) { tray.ShowBalloonTip(10000, Str("title"), Str("body") + " ", ToolTipIcon.None); }
            }
        }

        void OnToast(string action, string id)
        {
            if (action != "done" && action != "snooze") { action = "open"; ShowWindow(); }
            if (id == "") return;
            // the same message the site's service worker sends after a click on its notification
            Script("navigator.serviceWorker.dispatchEvent(new MessageEvent('message', { data: " +
                json.Serialize(new Dictionary<string, string> { ["action"] = action, ["id"] = id }) + " }))");
        }

        // Only while nobody looks at the window and no reminder is open in it.
        async void ApplyUpdate()
        {
            if (updating) return;
            updating = true;
            try
            {
                if (web.CoreWebView2 != null && await web.CoreWebView2.ExecuteScriptAsync("!document.querySelector('dialog[open]')") == "false") return;
                bool tray = !Visible;
                if (!Updater.Apply(tray)) return;
                exiting = true;
                Close();
                Application.Exit();
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is COMException) { }
            finally { if (!exiting) updating = false; }
        }

        async void CheckByHand()
        {
            var result = await Updater.CheckAsync();
            if (result == Updater.Result.Found) { ApplyUpdate(); return; }
            string text = result == Updater.Result.Latest ? "У вас последняя версия: " + Updater.Current : "Не удалось проверить обновления. Попробуйте позже.";
            try { Toasts.Show("Hubby", text, new KeyValuePair<string, string>[0], _ => { }, 5); } catch (Exception) { }
        }

        void SetupTray()
        {
            var auto = new ToolStripMenuItem("Запускать вместе с Windows");
            auto.Click += (_, _) => SetAutostart(!AutostartOn());
            var menu = new ContextMenuStrip();
            menu.Items.Add("Открыть Hubby", null, (_, _) => ShowWindow());
            menu.Items.Add("Новое напоминание", null, (_, _) => { ShowWindow(); Script("if (typeof auth !== 'undefined' && auth.user && !document.querySelector('dialog[open]')) openEditor()"); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(auto);
            wakeItem.Click += (_, _) => SetWake(!Settings.Wake);
            menu.Items.Add(wakeItem);
            menu.Items.Add("Проверить обновления (" + Updater.Current + ")", null, (_, _) => CheckByHand());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выход", null, (_, _) => Exit());
            menu.Opening += (_, _) => { auto.Checked = AutostartOn(); wakeItem.Checked = Settings.Wake; wakeItem.Visible = russian; };
            tray.Icon = Icon;
            tray.Text = "Hubby";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
            tray.Visible = true;
            if (AutostartOn()) WriteAutostart(); // the exe may have been moved
        }

        static bool AutostartOn()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            if (key?.GetValue(RunName) == null) return false;
            // switched off in Task Manager: the entry stays, but Windows marks it with an odd first byte
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return !(approved?.GetValue(RunName) is byte[] b && b.Length > 0 && (b[0] & 1) == 1);
        }

        static void WriteAutostart()
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            key.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --tray");
        }

        void SetAutostart(bool on)
        {
            try
            {
                if (on) WriteAutostart();
                else using (var key = Registry.CurrentUser.CreateSubKey(RunKey)) key.DeleteValue(RunName, false);
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, true);
                approved?.DeleteValue(RunName, false);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is IOException)
            {
                MessageBox.Show(this, "Не удалось изменить автозагрузку:\n" + ex.Message, "Hubby", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            SendAutostart(); // the switches always show what is really set
        }

        void SendAutostart() => web.CoreWebView2?.PostWebMessageAsJson("{\"type\":\"autostart\",\"on\":" + (AutostartOn() ? "true" : "false") + "}");

        public void ShowWindow()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        void Exit() { exiting = true; Close(); Application.Exit(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveBounds();
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!File.Exists(HintFile))
                {
                    File.WriteAllText(HintFile, "");
                    try { Toasts.Show("Hubby работает в фоне", "Напоминания продолжат приходить. Закрыть совсем: значок в трее → Выход.", new KeyValuePair<string, string>[0], _ => BeginInvoke(new Action(ShowWindow)), 8); }
                    catch (Exception) { }
                }
                return;
            }
            Wake.Stop();
            call?.Close();
            tray.Visible = false;
            if (!updating) Toasts.Clear();
            base.OnFormClosing(e);
        }

        void SaveBounds()
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (b.Width < 100) return;
            try { File.WriteAllText(BoundsFile, $"{b.X} {b.Y} {b.Width} {b.Height} {(WindowState == FormWindowState.Maximized ? 1 : 0)}"); }
            catch (IOException) { }
        }

        void RestoreBounds_()
        {
            try
            {
                if (!File.Exists(BoundsFile)) return;
                var n = File.ReadAllText(BoundsFile).Split(' ').Select(int.Parse).ToArray();
                var b = new Rectangle(n[0], n[1], n[2], n[3]);
                if (!Screen.AllScreens.Any(s => { var i = Rectangle.Intersect(s.WorkingArea, b); return i.Width > 100 && i.Height > 100; })) return;
                StartPosition = FormStartPosition.Manual;
                Bounds = b;
                if (n[4] == 1) WindowState = FormWindowState.Maximized;
            }
            catch (Exception ex) when (ex is FormatException || ex is IndexOutOfRangeException || ex is IOException) { }
        }

        void SetDark(bool dark)
        {
            int v = dark ? 1 : 0;
            DwmSetWindowAttribute(Handle, 20, ref v, 4); // DWMWA_USE_IMMERSIVE_DARK_MODE
        }
    }
}
