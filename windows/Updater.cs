using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace HubbyApp
{
    /// Replaces Hubby.exe with a newer one from the site. Only a file signed with the owner's
    /// private key is accepted, so a broken download or a hacked server cannot install anything.
    static class Updater
    {
        const string Site = "https://hubby.rovex.cc/";
        const string PublicKey = "<RSAKeyValue><Modulus>vhRMK9OyoGFNCb3VCh5XXyOnUowLokLspnUVM+w4xWOcBmg1dxBIrtwFaGIQg3qTu8CSj2DE/7nCaijXPg08Yn3xWFLvmYjMb455i+Oy4/pV2YrPz+LVPxgIq8cggv0vd0t36ZsSrZiV2by3hHDdwGNzUrhIIXl7WWRnZHUT+nJHh2hWA/J9IUSPAsoc7bM7yihoUGdbMVMwkQsCWW2jwQ6edthS8+czGnO/VMnH7lTkQPVbC8Rh2XCJh1NI6BLkBDo3okCuLIJ/f4gsKfV6zOUucWu/grePZ844xK7uuaUyP/cGYLpepAiyb0QA9NL1H/laqxOsTk/sNgULiXmdQ3ZQKjbfEK4Rp9E1e46yHS+cgjPJpWSW6A4zH+VHXW6PWHYGVtH1YUqwCRvBeFkGM9XAuXzmv2FDS8s7YrErIKZ14jf3+ND0NXieXjn1FX9W5nLd8H7/+sYN/m/vfa1hCn8VKJrkW0sFw6N8jDzD0qLcfaruWH3YDFC2ZDprKvi9</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        const int MaxSize = 50 * 1024 * 1024;

        static readonly string Folder = Path.Combine(Program.DataDir, "update");
        static readonly string StagedExe = Path.Combine(Folder, "Hubby.exe");
        static readonly string StagedInfo = Path.Combine(Folder, "update.json");

        public static readonly Version Current = Three(Assembly.GetExecutingAssembly().GetName().Version);

        /// A verified newer version is on disk and waits to be put in place.
        public static bool Ready { get; private set; }

        public enum Result { Latest, Found, Failed }

        static Version Three(Version v) => new Version(v.Major, v.Minor, Math.Max(v.Build, 0));

        public static Task<Result> CheckAsync() => Task.Run(() =>
        {
            try
            {
                if (Ready) return Result.Found;
                string info = Encoding.UTF8.GetString(Download(Site + "update.json?t=" + DateTime.UtcNow.Ticks, 65536));
                var version = ReadInfo(info, out _, out _);
                if (version <= Current) return Result.Latest;
                byte[] exe = Download(Site + "Hubby.exe?v=" + version, MaxSize);
                Verify(info, exe);
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(StagedExe, exe);
                File.WriteAllText(StagedInfo, info);
                Ready = true;
                return Result.Found;
            }
            catch (Exception ex) when (Expected(ex)) { return Result.Failed; } // tried again later
        });

        /// Puts the waiting version in place of the running file and starts it. False: nothing was changed.
        public static bool Apply(bool tray)
        {
            string path = Assembly.GetExecutingAssembly().Location, fresh = path + ".new", old = path + ".old";
            try
            {
                if (!File.Exists(StagedInfo) || !File.Exists(StagedExe)) return false;
                byte[] exe = File.ReadAllBytes(StagedExe);
                var version = Verify(File.ReadAllText(StagedInfo), exe);
                if (version <= Current) { Discard(); return false; }

                File.WriteAllBytes(fresh, exe);
                if (Three(Version.Parse(FileVersionInfo.GetVersionInfo(fresh).FileVersion)) != version)
                    throw new InvalidDataException("version");
                if (File.Exists(old)) File.Delete(old);
                File.Move(path, old); // a running file cannot be overwritten, but it can be renamed
                try { File.Move(fresh, path); }
                catch { File.Move(old, path); throw; }
                try { File.SetAttributes(old, FileAttributes.Hidden); } catch (IOException) { }
                Discard();
                Process.Start(new ProcessStartInfo(path, "--updated" + (tray ? " --tray" : "")) { UseShellExecute = false });
                return true;
            }
            catch (Exception ex) when (Expected(ex))
            {
                // for example a folder without write access: go on with the current version
                try { if (File.Exists(path) && File.Exists(fresh)) File.Delete(fresh); } catch (Exception e) when (Expected(e)) { }
                Discard();
                return false;
            }
        }

        /// The previous version is still closing when the new one starts, so its file goes a little later.
        public static async void RemoveOldFile()
        {
            string old = Assembly.GetExecutingAssembly().Location + ".old";
            for (int i = 0; i < 10 && File.Exists(old); i++)
            {
                await Task.Delay(2000);
                try { File.SetAttributes(old, FileAttributes.Normal); File.Delete(old); }
                catch (Exception ex) when (Expected(ex)) { }
            }
        }

        static void Discard()
        {
            Ready = false;
            try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch (Exception ex) when (Expected(ex)) { }
        }

        static Version ReadInfo(string info, out string sha, out int size)
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(info);
            string version = (string)d["version"];
            sha = (string)d["sha256"];
            size = (int)d["size"];
            using var rsa = RSA.Create();
            rsa.FromXmlString(PublicKey);
            byte[] signed = Encoding.UTF8.GetBytes("Hubby update\n" + version + "\n" + sha + "\n" + size);
            if (!rsa.VerifyData(signed, Convert.FromBase64String((string)d["signature"]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new CryptographicException("signature");
            return Three(Version.Parse(version));
        }

        static Version Verify(string info, byte[] exe)
        {
            var version = ReadInfo(info, out string sha, out int size);
            using var h = SHA256.Create();
            string actual = BitConverter.ToString(h.ComputeHash(exe)).Replace("-", "");
            if (exe.Length != size || !actual.Equals(sha, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("content");
            return version;
        }

        static byte[] Download(string url, int max)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = 20000;
            request.ReadWriteTimeout = 60000;
            request.UserAgent = "Hubby/" + Current;
            using var response = request.GetResponse();
            using var stream = response.GetResponseStream();
            using var memory = new MemoryStream();
            var buffer = new byte[65536];
            for (int n; (n = stream.Read(buffer, 0, buffer.Length)) > 0;)
            {
                memory.Write(buffer, 0, n);
                if (memory.Length > max) throw new InvalidDataException("size");
            }
            return memory.ToArray();
        }

        static bool Expected(Exception ex) => ex is WebException || ex is IOException || ex is UnauthorizedAccessException || ex is CryptographicException ||
            ex is InvalidDataException || ex is ArgumentException || ex is FormatException || ex is OverflowException || ex is KeyNotFoundException ||
            ex is InvalidCastException || ex is InvalidOperationException || ex is NullReferenceException || ex is System.ComponentModel.Win32Exception;
    }
}
