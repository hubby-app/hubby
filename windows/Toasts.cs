using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace HubbyApp
{
    /// Reminders in the corner of the screen. The own window keeps to the chosen time and can break through
    /// "do not disturb"; a copy without a pop-up goes to the notification centre of Windows.
    static class Toasts
    {
        const string AppId = "Hubby.Desktop";
        static readonly List<ToastNotification> alive = new(); // keeps click handlers from being collected

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string id);

        public static void Register()
        {
            SetCurrentProcessExplicitAppUserModelID(AppId);
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId);
            key.SetValue("DisplayName", "Hubby");
            key.SetValue("IconUri", Path.Combine(Program.DataDir, "icon.png"));
        }

        // onAction is called on a background thread
        public static void Show(string title, string body, IEnumerable<KeyValuePair<string, string>> buttons, Action<string> onAction, int seconds = 0)
        {
            var notifier = ToastNotificationManager.CreateToastNotifier(AppId);
            var setting = notifier.Setting;
            if (setting == NotificationSetting.DisabledForApplication) return; // Hubby itself was switched off in Windows
            var list = new List<KeyValuePair<string, string>>(buttons);
            ToastNotification copy = null;
            if (setting == NotificationSetting.Enabled) copy = ShowCopy(notifier, title, body, list, onAction);
            if (Quiet) return;
            Popup.Open(title, body, list, action =>
            {
                try { if (copy != null) notifier.Hide(copy); } catch (Exception) { }
                onAction(action);
            }, seconds > 0 ? seconds : Settings.Stay ? 0 : Settings.ToastSeconds);
        }

        /// Windows asks for silence and the priority mode of Hubby is off.
        public static bool Quiet => !Settings.Priority && (DoNotDisturb() || Muted());

        static bool Muted()
        {
            try { return ToastNotificationManager.CreateToastNotifier(AppId).Setting != NotificationSetting.Enabled; }
            catch (Exception) { return false; }
        }

        // The state behind the "do not disturb" / "focus assist" button: 0 off, 1 priority only, 2 alarms only.
        [System.Runtime.InteropServices.DllImport("ntdll.dll")]
        static extern int NtQueryWnfStateData(ref ulong name, IntPtr type, IntPtr scope, out uint stamp, out int data, ref uint size);
        internal static bool DoNotDisturb()
        {
            try
            {
                ulong name = 0x0D83063EA3BF1C75;
                uint size = 4;
                return NtQueryWnfStateData(ref name, IntPtr.Zero, IntPtr.Zero, out _, out int data, ref size) == 0 && size == 4 && data > 0;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { return false; }
        }

        static ToastNotification ShowCopy(ToastNotifier notifier, string title, string body, List<KeyValuePair<string, string>> buttons, Action<string> onAction)
        {
            var xml = new StringBuilder("<toast launch=\"open\" scenario=\"default\"><visual><binding template=\"ToastGeneric\"><text>")
                .Append(Esc(title)).Append("</text><text>").Append(Esc(body)).Append("</text></binding></visual>");
            xml.Append("<audio silent=\"true\"/><actions>"); // the page plays its own sound, if it is turned on
            foreach (var b in buttons)
                xml.Append("<action activationType=\"foreground\" arguments=\"").Append(Esc(b.Key)).Append("\" content=\"").Append(Esc(b.Value)).Append("\"/>");
            xml.Append("</actions></toast>");

            var doc = new XmlDocument();
            doc.LoadXml(xml.ToString());
            var toast = new ToastNotification(doc) { SuppressPopup = true };
            toast.Activated += (_, e) => onAction((e as ToastActivatedEventArgs)?.Arguments ?? "open");
            alive.Add(toast);
            if (alive.Count > 100) alive.RemoveAt(0);
            notifier.Show(toast);
            return toast;
        }

        // After exit nobody would react to a click on them.
        public static void Clear()
        {
            try { ToastNotificationManager.History.Clear(AppId); } catch (Exception) { }
        }

        static string Esc(string s)
        {
            var clean = new StringBuilder();
            foreach (char c in s ?? "") if (c >= ' ' || c == '\n') clean.Append(c);
            return SecurityElement.Escape(clean.ToString());
        }
    }
}
