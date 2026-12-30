using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace HubbyApp
{
    /// Listens for "Привет, Хабби" on this computer (Vosk, offline). Nothing is sent or stored until the
    /// phrase is heard; after that the sound goes to the page, which records it like the microphone button does.
    static class Wake
    {
        public enum State { Off, Loading, Listening, NoMicrophone, Failed }

        const string Package = "ear1"; // a new package gets a new name
        const string PackageUrl = "https://hubby.rovex.cc/" + Package + ".";
        const int PackageParts = 7;
        const string PackageSha = "d8f5d0554b5e3e8b239202eba6dcf0e4da04f496ebf3d0d62d3a86a8c6b6a2c8";
        static readonly string Folder = Path.Combine(Program.DataDir, Package);
        static readonly string Complete = Path.Combine(Folder, "complete");

        // "хабби" is not in the dictionary of the model: these are the words it hears instead
        static readonly Regex Phrase = new(@"привет (ходьбе|хаби|хобби)(?!\S)");
        const string Heard = "привет ходьбе|привет хаби|привет хобби";
        // similar and frequent words, so that ordinary talk is not forced into the phrase
        const string Others = "привет|привет как|привет как дела|привет любимая|привет бабушка|привет ребята|привет габи|привет хабиб|привет москва|привет всем|привет мама|привет папа|привет хорошая|привет хозяин|привет хотел|привет а|привет и|привет катя|привет артём|привет дима|привет саша|привет оля|привет лёша|привет хасан|привет хабаровск|привет наташа|приветливый|приветствую|приветствие|при этом|хобби|ходьба|хабиб|хабаровск|хабаровский|президент|передай привет|габи|хозяин|как|что|это|и|в|на|я|не|он|мы|ты|вы|все|кто|а|но|да|нет|по|за|из|к|с|у|о|так|уже|ещё|если|только|или|когда|где|хорошо|можно|сегодня|завтра|вчера|дома|домой|работа|время|день|вечер|новый|школа|дети|хлеб|купить|напомни|позвонить";

        const int Rate = 16000, Chunk = Rate / 10; // 100 ms

        static Thread thread;
        static volatile bool stop, streaming;
        static volatile int percent;
        static State state = State.Off;

        public static event Action Changed = delegate { };       // on a background thread
        public static event Action Called = delegate { };        // the phrase was heard
        public static event Action<byte[], bool> Sound = delegate { }; // 16 kHz mono; true: spoken before Called

        public static State Now => state;
        public static int Percent => percent;

        public static void Start()
        {
            if (thread != null) return;
            stop = false;
            streaming = false;
            thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "wake" };
            thread.Start();
        }

        public static void Stop()
        {
            var t = thread;
            if (t == null) return;
            stop = true;
            t.Join(3000);
            thread = null;
            Set(State.Off);
        }

        /// The page has enough: back to waiting for the phrase.
        public static void EndStream() => streaming = false;

        static void Set(State s) { if (state == s && s != State.Loading) return; state = s; Changed(); }

        static void Run()
        {
            IntPtr model = IntPtr.Zero;
            try
            {
                if (!File.Exists(Complete)) { Set(State.Loading); Load(); }
                if (stop) return;
                string lib = Path.Combine(Folder, "libvosk.dll");
                if (LoadLibraryEx(lib, IntPtr.Zero, 8) == IntPtr.Zero) throw new DllNotFoundException("libvosk"); // 8: its neighbours are looked up next to it
                vosk_set_log_level(-1);
                model = vosk_model_new(Utf8(ShortPath(Path.Combine(Folder, "model"))));
                if (model == IntPtr.Zero) throw new InvalidDataException("model");
                while (!stop)
                {
                    Listen(model);
                    for (int i = 0; i < 50 && !stop; i++) Thread.Sleep(100); // the microphone may come back
                }
            }
            catch (Exception ex) when (ex is IOException || ex is WebException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
                ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is BadImageFormatException || ex is OperationCanceledException)
            {
                if (!stop) Set(State.Failed);
            }
            finally { if (model != IntPtr.Zero) vosk_model_free(model); }
        }

        // ---------- the offline model, downloaded once ----------

        static void Load()
        {
            string temp = Folder + ".new";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            string zip = Path.Combine(temp, "package.zip");
            using (var file = File.Create(zip))
                for (int part = 1; part <= PackageParts; part++)
                {
                    var request = (HttpWebRequest)WebRequest.Create(PackageUrl + part.ToString("00") + ".bin");
                    request.Timeout = 20000;
                    request.ReadWriteTimeout = 60000;
                    request.UserAgent = "Hubby/" + Updater.Current;
                    using var response = request.GetResponse();
                    using var stream = response.GetResponseStream();
                    var buffer = new byte[65536];
                    long done = 0;
                    for (int n; (n = stream.Read(buffer, 0, buffer.Length)) > 0;)
                    {
                        if (stop) throw new OperationCanceledException();
                        file.Write(buffer, 0, n);
                        done += n;
                        if (done > 20000000) throw new InvalidDataException("size");
                        int now = (int)((part - 1 + (double)done / Math.Max(1, response.ContentLength)) * 100 / PackageParts);
                        if (now != percent) { percent = Math.Min(now, 99); Set(State.Loading); }
                    }
                }
            using (var h = SHA256.Create())
            using (var file = File.OpenRead(zip))
                if (!BitConverter.ToString(h.ComputeHash(file)).Replace("-", "").Equals(PackageSha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("content");
            ZipFile.ExtractToDirectory(zip, temp);
            File.Delete(zip);
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.Move(temp, Folder);
            File.WriteAllText(Complete, "");
        }

        // ---------- listening ----------

        static void Listen(IntPtr model)
        {
            var format = new WaveFormat { Tag = 1, Channels = 1, Rate = Rate, Bytes = Rate * 2, Align = 2, Bits = 16 };
            using var ready = new AutoResetEvent(false);
            if (waveInOpen(out IntPtr mic, -1, ref format, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000) != 0) { Set(State.NoMicrophone); return; }
            const int count = 8;
            int size = Marshal.SizeOf(typeof(WaveHeader));
            var headers = new IntPtr[count];
            IntPtr rec = IntPtr.Zero;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    headers[i] = Marshal.AllocHGlobal(size + Chunk * 2);
                    Marshal.StructureToPtr(new WaveHeader { Data = headers[i] + size, Length = Chunk * 2 }, headers[i], false);
                    if (waveInPrepareHeader(mic, headers[i], size) != 0 || waveInAddBuffer(mic, headers[i], size) != 0) { Set(State.NoMicrophone); return; }
                }
                if (waveInStart(mic) != 0) { Set(State.NoMicrophone); return; }
                rec = vosk_recognizer_new_grm(model, Rate, Utf8("[\"" + (Heard + "|" + Others).Replace("|", "\",\"") + "\",\"[unk]\"]"));
                if (rec == IntPtr.Zero) throw new InvalidDataException("grammar");
                Set(State.Listening);
                var detector = new Detector(rec);
                int next = 0;
                while (!stop)
                {
                    if (!ready.WaitOne(3000)) return; // the microphone was unplugged
                    for (; ; next = (next + 1) % count)
                    {
                        var h = (WaveHeader)Marshal.PtrToStructure(headers[next], typeof(WaveHeader));
                        if ((h.Flags & 1) == 0) break; // not filled yet
                        var pcm = new byte[h.Recorded];
                        Marshal.Copy(h.Data, pcm, 0, pcm.Length);
                        if (waveInAddBuffer(mic, headers[next], size) != 0) return;
                        if (streaming) { Sound(pcm, false); continue; }
                        var before = detector.Hear(pcm);
                        if (before == null) continue;
                        streaming = true;
                        Called();
                        foreach (var x in before) Sound(x, true);
                    }
                }
            }
            finally
            {
                waveInReset(mic);
                foreach (var h in headers) if (h != IntPtr.Zero) { waveInUnprepareHeader(mic, h, size); Marshal.FreeHGlobal(h); }
                waveInClose(mic);
                if (rec != IntPtr.Zero) vosk_recognizer_free(rec);
            }
        }

        /// Finds the phrase in a stream of 100 ms pieces.
        public sealed class Detector
        {
            const int Kept = 40; // 4 seconds
            readonly IntPtr rec;
            readonly Queue<byte[]> recent = new();
            double floor = 200;
            int loudAgo = 1000, greetingAgo = -1, seen;

            public Detector(IntPtr rec) { this.rec = rec; }

            /// Returns the sound since the beginning of the phrase when it has just been said.
            public List<byte[]> Hear(byte[] pcm)
            {
                recent.Enqueue(pcm);
                if (recent.Count > Kept) recent.Dequeue();
                double sum = 0;
                for (int i = 0; i + 1 < pcm.Length; i += 2) { double v = (short)(pcm[i] | pcm[i + 1] << 8); sum += v * v; }
                double level = Math.Sqrt(sum / Math.Max(1, pcm.Length / 2));
                floor = Math.Min(floor * 1.01, Math.Max(level, 8));
                bool was = loudAgo < 15;
                loudAgo = level > Math.Max(floor * 1.6, 30) ? 0 : loudAgo + 1;
                bool active = loudAgo < 15;
                if (!active)
                {
                    // silence costs nothing: the model rests
                    if (was) Reset();
                    return null;
                }
                if (!was) // the beginning of the word was too quiet to notice
                {
                    var all = recent.ToArray();
                    for (int i = Math.Max(0, all.Length - 5); i < all.Length - 1; i++) vosk_recognizer_accept_waveform(rec, all[i], all[i].Length);
                }
                bool end = vosk_recognizer_accept_waveform(rec, pcm, pcm.Length) != 0;
                string text = Read(end ? vosk_recognizer_result(rec) : vosk_recognizer_partial_result(rec));
                if (greetingAgo >= 0) greetingAgo++;
                int at = text.LastIndexOf("привет", StringComparison.Ordinal);
                if (at < 0) greetingAgo = -1;
                else if (greetingAgo < 0 || text.EndsWith("привет", StringComparison.Ordinal) && greetingAgo > 15) greetingAgo = 0;
                // "привет, хабенский" looks like the phrase for a moment
                seen = Phrase.IsMatch(text) ? seen + 1 : 0;
                bool called = seen >= 4 || end && seen > 0;
                if (!called) { if (end) greetingAgo = -1; return null; }
                var sound = recent.ToArray();
                int from = Math.Max(0, sound.Length - Math.Max(greetingAgo, 0) - 9);
                Reset();
                return new List<byte[]>(new ArraySegment<byte[]>(sound, from, sound.Length - from));
            }

            void Reset()
            {
                vosk_recognizer_reset(rec);
                greetingAgo = -1;
                seen = 0;
            }
        }

        static string Read(IntPtr utf8)
        {
            int n = 0;
            while (Marshal.ReadByte(utf8, n) != 0) n++;
            var b = new byte[n];
            Marshal.Copy(utf8, b, 0, n);
            var m = Regex.Match(Encoding.UTF8.GetString(b), "\"(?:text|partial)\"\\s*:\\s*\"([^\"]*)\"");
            return m.Groups[1].Value;
        }

        static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + "\0");

        // the library opens files by an 8-bit name: a user name in Russian must not matter
        static string ShortPath(string path)
        {
            var b = new StringBuilder(1000);
            return GetShortPathName(path, b, b.Capacity) > 0 ? b.ToString() : path;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct WaveFormat { public short Tag, Channels; public int Rate, Bytes; public short Align, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct WaveHeader { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }

        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int device, ref WaveFormat f, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string name, IntPtr file, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetShortPathName(string path, StringBuilder result, int size);

        const string Vosk = "libvosk";
        const CallingConvention C = CallingConvention.Cdecl;
        [DllImport(Vosk, CallingConvention = C)] static extern void vosk_set_log_level(int level);
        [DllImport(Vosk, CallingConvention = C)] static extern IntPtr vosk_model_new(byte[] path);
        [DllImport(Vosk, CallingConvention = C)] static extern void vosk_model_free(IntPtr model);
        [DllImport(Vosk, CallingConvention = C)] static extern IntPtr vosk_recognizer_new_grm(IntPtr model, float rate, byte[] grammar);
        [DllImport(Vosk, CallingConvention = C)] static extern int vosk_recognizer_accept_waveform(IntPtr rec, byte[] data, int length);
        [DllImport(Vosk, CallingConvention = C)] static extern IntPtr vosk_recognizer_result(IntPtr rec);
        [DllImport(Vosk, CallingConvention = C)] static extern IntPtr vosk_recognizer_partial_result(IntPtr rec);
        [DllImport(Vosk, CallingConvention = C)] static extern void vosk_recognizer_reset(IntPtr rec);
        [DllImport(Vosk, CallingConvention = C)] static extern void vosk_recognizer_free(IntPtr rec);

        /// Only for tests: runs the detector over a WAV file and tells when the phrase was heard.
        internal static string Try(string folder, string[] files)
        {
            if (LoadLibraryEx(Path.Combine(folder, "libvosk.dll"), IntPtr.Zero, 8) == IntPtr.Zero) return "no library " + Marshal.GetLastWin32Error();
            vosk_set_log_level(-1);
            IntPtr model = vosk_model_new(Utf8(ShortPath(Path.Combine(folder, "model"))));
            var report = new StringBuilder();
            foreach (var f in files)
            {
                IntPtr rec = vosk_recognizer_new_grm(model, Rate, Utf8("[\"" + (Heard + "|" + Others).Replace("|", "\",\"") + "\",\"[unk]\"]"));
                var d = new Detector(rec);
                var b = File.ReadAllBytes(f);
                var hits = new List<string>();
                for (int i = 44; i + Chunk * 2 <= b.Length; i += Chunk * 2)
                {
                    var pcm = new byte[Chunk * 2];
                    Buffer.BlockCopy(b, i, pcm, 0, pcm.Length);
                    var x = d.Hear(pcm);
                    if (x != null) hits.Add(((i - 44) / 32000.0).ToString("0.0") + "s-" + x.Count * 0.1);
                }
                vosk_recognizer_free(rec);
                report.AppendLine(Path.GetFileName(f) + " " + string.Join(" ", hits));
            }
            return report.ToString();
        }
    }
}
