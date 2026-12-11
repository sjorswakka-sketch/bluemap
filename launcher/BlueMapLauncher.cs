// BlueMap Quest launcher: looks up the newest published version, downloads it when needed, checks it and starts the game.
// It also shows the latest updates and what is being worked on, read from the game's own repository.
// Written for the C# 5 compiler that ships with Windows (.NET Framework 4), so it runs without installing anything.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// The version is also written into the program itself, so a downloaded launcher can be checked before it replaces this one.
[assembly: AssemblyVersion(BlueMapLauncher.Core.LauncherVersion)]
[assembly: AssemblyFileVersion(BlueMapLauncher.Core.LauncherVersion)]

namespace BlueMapLauncher
{
    public sealed class Manifest
    {
        public string Version, PackageName, PackageUrl, Sha256;
        public long Bytes;
    }

    public sealed class News
    {
        public string Working = "", Launcher = "";
        public readonly List<string> Updates = new List<string>();
    }

    public enum SelfUpdateResult { None, Skipped, Restarting, Fallback }

    public sealed class SelfUpdateOutcome
    {
        public SelfUpdateResult Result = SelfUpdateResult.None;
        public string Version = "", Message = "", Arguments = "";
        public int ExitCode;
    }

    public sealed class LauncherException : Exception
    {
        public LauncherException(string message) : base(message) { }
    }

    public static class Core
    {
        public const string LauncherVersion = "2.0.0";
        // The list of what is newest lives in the game's own repository; the launcher trusts nothing else.
        public const string ManifestUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/preview.json";
        // News is plain text for the window only: it never decides what is downloaded or started.
        public const string NewsUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/news.json";
        // Which launcher is newest, read from the same branch; it can only point at this repository's own release downloads.
        public const string LauncherManifestUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/launcher.json";
        public const string LauncherFileName = "BlueMapLauncher.exe";
        public const long MaximumLauncherBytes = 20L * 1024 * 1024;
        public const string HomePage = "https://github.com/sjorswakka-sketch/bluemap#readme";
        public const int MaximumUpdates = 8, MaximumNewsText = 400;
        public const string DownloadPrefix = "https://github.com/sjorswakka-sketch/bluemap/releases/download/";
        public const long MaximumPackageBytes = 600L * 1024 * 1024, MaximumUnpackedBytes = 4L * 1024 * 1024 * 1024;
        public const int MaximumEntries = 40000;
        // Home holds the launcher's own notes (log, chosen folder). Root is where the game is installed; the player may put it on another drive.
        public static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BlueMapQuest");
        public static string Root = Home;
        public const string FolderName = "BlueMapQuest", Marker = "bluemap-quest-folder.txt";
        public static bool AllowLocalPackage; // tests only, and only together with their own root
        public static bool AllowLocalLauncher; // tests only, together with their own root and --self-path
        // The program that replaces itself. Tests point this at a copy in their own folder (--self-path) and nothing is restarted then.
        public static string SelfPath = Assembly.GetExecutingAssembly().Location;
        public static bool SelfPathForTests, SelfUpdateEnabled = true, FailRestartForTests;
        public static string UpdatedFrom; // set by --updated-from: this run was started by the launcher it replaced
        public static string[] Arguments = new string[0];
        public static Func<Manifest> LauncherSource = FetchLauncherManifest;
        public static bool English = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "nl";

        public static string T(string dutch, string english) { return English ? english : dutch; }
        static string Versions { get { return Path.Combine(Root, "versions"); } }
        static string CurrentFile { get { return Path.Combine(Root, "current.txt"); } }
        static string NewsCache { get { return Path.Combine(Home, "news.json"); } }
        static string LocationFile { get { return Path.Combine(Home, "location.txt"); } }
        /// <summary>False on a first start: the player is then asked where the game should go.</summary>
        public static bool LocationChosen { get { return File.Exists(LocationFile) || InstalledVersion() != null; } }

        /// <summary>Use the folder the player chose earlier, if any.</summary>
        public static void LoadLocation()
        {
            try
            {
                if (!File.Exists(LocationFile)) return;
                string chosen = File.ReadAllText(LocationFile, Encoding.UTF8).Trim();
                if (chosen.Length > 0 && Path.IsPathRooted(chosen)) Root = Path.GetFullPath(chosen);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
        }

        /// <summary>The game always gets a folder of its own inside the place the player picks.</summary>
        public static string LocationFor(string picked)
        {
            string full = Path.GetFullPath(picked).TrimEnd(Path.DirectorySeparatorChar);
            if (full.EndsWith(":", StringComparison.Ordinal)) full += Path.DirectorySeparatorChar;
            return string.Equals(Path.GetFileName(full), FolderName, StringComparison.OrdinalIgnoreCase) ? full : Path.Combine(full, FolderName);
        }

        /// <summary>Remember where the game is installed. A folder that already holds something else is refused, because updates clean up inside it.</summary>
        public static void ChooseLocation(string picked)
        {
            string target;
            try
            {
                if (picked == null || picked.Trim().Length == 0 || !Path.IsPathRooted(picked)) throw new ArgumentException("not rooted");
                target = LocationFor(picked);
            }
            catch (Exception error)
            {
                if (error is ArgumentException || error is NotSupportedException || error is PathTooLongException) throw new LauncherException(T("Dat is geen geldige map.", "That is not a valid folder."));
                throw;
            }
            try
            {
                bool ours = File.Exists(Path.Combine(target, "current.txt")) || File.Exists(Path.Combine(target, Marker));
                if (Directory.Exists(target) && !ours && Directory.GetFileSystemEntries(target).Length > 0)
                    throw new LauncherException(T("Daar staat al een map BlueMapQuest met andere bestanden. Kies een andere plek.", "A BlueMapQuest folder with other files is already there. Choose another place."));
                Directory.CreateDirectory(target); File.WriteAllText(Path.Combine(target, Marker), "BlueMap Quest", new UTF8Encoding(false));
                Directory.CreateDirectory(Home); File.WriteAllText(LocationFile, target, new UTF8Encoding(false));
            }
            catch (IOException error) { throw new LauncherException(T("In die map kan niet geschreven worden: ", "Cannot write in that folder: ") + error.Message); }
            catch (UnauthorizedAccessException error) { throw new LauncherException(T("In die map kan niet geschreven worden: ", "Cannot write in that folder: ") + error.Message); }
            Root = target; Log("location " + target);
        }

        public static void Log(string line)
        {
            try { Directory.CreateDirectory(Home); File.AppendAllText(Path.Combine(Home, "launcher.log"), DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture) + " " + line + Environment.NewLine, new UTF8Encoding(false)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static bool Hex64(string text)
        {
            if (text == null || text.Length != 64) return false;
            foreach (char c in text) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        static bool SafeName(string text, int limit)
        {
            if (string.IsNullOrEmpty(text) || text.Length > limit) return false;
            foreach (char c in text) if (!(char.IsLetterOrDigit(c) && c < 128) && c != '.' && c != '-' && c != '_') return false;
            return text != "." && text != ".." && !text.StartsWith(".", StringComparison.Ordinal);
        }

        static readonly System.Text.RegularExpressions.Regex ReleaseUrl = new System.Text.RegularExpressions.Regex(
            "^" + System.Text.RegularExpressions.Regex.Escape(DownloadPrefix) + "([A-Za-z0-9._-]+)/([A-Za-z0-9._-]+)\\z");

        /// <summary>
        /// True only for a download of this repository's own releases, judged on the text as written: exactly one release name and one
        /// file name, no "." or ".." parts, no "\\" or "%", and nothing Windows would rewrite (Uri turns "a/../b" into "b").
        /// </summary>
        public static bool ReleaseDownload(string url, string fileName)
        {
            if (url == null) return false;
            var match = ReleaseUrl.Match(url);
            if (!match.Success || !SafeName(match.Groups[1].Value, 120) || match.Groups[2].Value != fileName) return false;
            Uri parsed;
            return Uri.TryCreate(url, UriKind.Absolute, out parsed) && parsed.AbsoluteUri == url;
        }

        public static Manifest ParseManifest(string json)
        {
            Dictionary<string, object> data;
            try { data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); }
            catch (Exception error) { if (error is ArgumentException || error is InvalidOperationException) throw new LauncherException(T("De versielijst is onleesbaar.", "The version list is unreadable.")); throw; }
            if (data == null) throw new LauncherException(T("De versielijst is leeg.", "The version list is empty."));
            Func<string, string> text = delegate(string key) { object value; return data.TryGetValue(key, out value) && value is string ? (string)value : null; };
            object schema, bytes;
            if (!data.TryGetValue("schemaVersion", out schema) || Convert.ToInt64(schema, CultureInfo.InvariantCulture) != 1) throw new LauncherException(T("Deze launcher kent de versielijst niet; haal een nieuwere launcher op.", "This launcher does not know the version list; get a newer launcher."));
            var manifest = new Manifest { Version = text("previewVersion"), PackageName = text("packageName"), PackageUrl = text("packageUrl"), Sha256 = text("packageSha256") };
            if (!data.TryGetValue("packageBytes", out bytes)) throw new LauncherException(T("De versielijst mist de grootte.", "The version list misses the size."));
            manifest.Bytes = Convert.ToInt64(bytes, CultureInfo.InvariantCulture);
            if (!SafeName(manifest.Version, 40) || !SafeName(manifest.PackageName, 120) || !manifest.PackageName.EndsWith(".zip", StringComparison.Ordinal))
                throw new LauncherException(T("De versielijst bevat een ongeldige naam.", "The version list holds an invalid name."));
            if (!Hex64(manifest.Sha256) || manifest.Bytes <= 0 || manifest.Bytes > MaximumPackageBytes)
                throw new LauncherException(T("De versielijst bevat een ongeldige controlesom of grootte.", "The version list holds an invalid checksum or size."));
            bool local = AllowLocalPackage && manifest.PackageUrl != null && File.Exists(manifest.PackageUrl);
            if (!local && !ReleaseDownload(manifest.PackageUrl, manifest.PackageName))
                throw new LauncherException(T("De versielijst wijst niet naar de downloads van BlueMap Quest.", "The version list does not point at the BlueMap Quest downloads."));
            return manifest;
        }

        static HttpWebRequest Request(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "BlueMapLauncher/" + LauncherVersion; request.Timeout = 30000; request.ReadWriteTimeout = 60000; request.AllowAutoRedirect = true;
            return request;
        }

        static string FetchText(string url, int limit, string tooLarge)
        {
            using (var response = (HttpWebResponse)Request(url).GetResponse())
            using (var stream = response.GetResponseStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                var text = new StringBuilder(); var buffer = new char[4096]; int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0) { text.Append(buffer, 0, read); if (text.Length > limit) throw new LauncherException(tooLarge); }
                return text.ToString();
            }
        }

        public static Manifest FetchManifest() { return ParseManifest(FetchText(ManifestUrl, 200000, T("De versielijst is te groot.", "The version list is too large."))); }

        static string Plain(object value, int limit)
        {
            string text = value as string; if (text == null) return "";
            var clean = new StringBuilder();
            foreach (char c in text) { if (clean.Length >= limit) break; clean.Append(char.IsControl(c) ? ' ' : c); }
            return clean.ToString().Trim();
        }

        static string Pick(object value)
        {
            var both = value as Dictionary<string, object>; if (both == null) return "";
            object dutch, english; both.TryGetValue("nl", out dutch); both.TryGetValue("en", out english);
            string nl = Plain(dutch, MaximumNewsText), en = Plain(english, MaximumNewsText);
            return English && en.Length > 0 ? en : nl;
        }

        /// <summary>News is shown as plain text only; anything that does not fit is left out instead of trusted.</summary>
        public static News ParseNews(string json)
        {
            Dictionary<string, object> data;
            try { data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); }
            catch (Exception error) { if (error is ArgumentException || error is InvalidOperationException) throw new LauncherException(T("Het nieuws is onleesbaar.", "The news is unreadable.")); throw; }
            object schema, value;
            if (data == null || !data.TryGetValue("schemaVersion", out schema) || !(schema is int) || (int)schema != 1) throw new LauncherException(T("Deze launcher kent het nieuws niet.", "This launcher does not know the news."));
            var news = new News();
            if (data.TryGetValue("working", out value)) news.Working = Pick(value);
            if (data.TryGetValue("launcherVersion", out value)) { string wanted = Plain(value, 20); if (SafeName(wanted, 20)) news.Launcher = wanted; }
            if (data.TryGetValue("updates", out value) && value is IEnumerable && !(value is string))
                foreach (object item in (IEnumerable)value)
                {
                    var entry = item as Dictionary<string, object>; if (entry == null || news.Updates.Count >= MaximumUpdates) continue;
                    object version, date, words; entry.TryGetValue("version", out version); entry.TryGetValue("date", out date); entry.TryGetValue("text", out words);
                    string head = Plain(version, 20), day = Plain(date, 20), text = Pick(words);
                    if (head.Length == 0 || text.Length == 0) continue;
                    news.Updates.Add(head + (day.Length > 0 ? "  -  " + day : "") + Environment.NewLine + text);
                }
            return news;
        }

        /// <summary>Fallback for when the launcher cannot replace itself (and the only way 1.x launchers learn about 2.0): the news names the newest launcher.</summary>
        public static bool LauncherOutdated(News news)
        {
            Version mine, theirs;
            return news != null && Version.TryParse(LauncherVersion, out mine) && Version.TryParse(news.Launcher, out theirs) && theirs > mine;
        }

        public static string Describe(News news)
        {
            var text = new StringBuilder();
            if (news == null) return "";
            if (news.Working.Length > 0) text.Append(T("NU BEZIG", "WORKING ON NOW")).AppendLine().Append(news.Working).AppendLine().AppendLine();
            if (news.Updates.Count > 0) text.Append(T("LAATSTE UPDATES", "LATEST UPDATES")).AppendLine();
            foreach (string update in news.Updates) text.Append(update).AppendLine().AppendLine();
            return text.ToString().TrimEnd();
        }

        /// <summary>The news of the last successful start, so the window is not empty without internet.</summary>
        public static News CachedNews()
        {
            try { return File.Exists(NewsCache) ? ParseNews(File.ReadAllText(NewsCache, Encoding.UTF8)) : null; }
            catch (LauncherException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        public static News FetchNews()
        {
            string text = FetchText(NewsUrl, 100000, T("Het nieuws is te groot.", "The news is too large."));
            var news = ParseNews(text);
            try { Directory.CreateDirectory(Home); File.WriteAllText(NewsCache, text, new UTF8Encoding(false)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return news;
        }

        /// <summary>The launcher list: same strict rules as the version list, and it may only name BlueMapLauncher.exe in this repository's releases.</summary>
        public static Manifest ParseLauncherManifest(string json)
        {
            Dictionary<string, object> data;
            try { data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); }
            catch (Exception error) { if (error is ArgumentException || error is InvalidOperationException) throw new LauncherException(T("De launcherlijst is onleesbaar.", "The launcher list is unreadable.")); throw; }
            if (data == null) throw new LauncherException(T("De launcherlijst is leeg.", "The launcher list is empty."));
            Func<string, string> text = delegate(string key) { object value; return data.TryGetValue(key, out value) && value is string ? (string)value : null; };
            object schema, bytes; Version parsed;
            if (!data.TryGetValue("schemaVersion", out schema) || Convert.ToInt64(schema, CultureInfo.InvariantCulture) != 1) throw new LauncherException(T("Deze launcher kent de launcherlijst niet.", "This launcher does not know the launcher list."));
            var manifest = new Manifest { Version = text("launcherVersion"), PackageName = text("packageName"), PackageUrl = text("packageUrl"), Sha256 = text("packageSha256") };
            if (!data.TryGetValue("packageBytes", out bytes)) throw new LauncherException(T("De launcherlijst mist de grootte.", "The launcher list misses the size."));
            manifest.Bytes = Convert.ToInt64(bytes, CultureInfo.InvariantCulture);
            if (!SafeName(manifest.Version, 20) || !Version.TryParse(manifest.Version, out parsed) || manifest.PackageName != LauncherFileName)
                throw new LauncherException(T("De launcherlijst bevat een ongeldige naam.", "The launcher list holds an invalid name."));
            if (!Hex64(manifest.Sha256) || manifest.Bytes <= 0 || manifest.Bytes > MaximumLauncherBytes)
                throw new LauncherException(T("De launcherlijst bevat een ongeldige controlesom of grootte.", "The launcher list holds an invalid checksum or size."));
            bool local = AllowLocalLauncher && manifest.PackageUrl != null && File.Exists(manifest.PackageUrl);
            // The address is not taken from the list: it must be exactly the release of the announced version.
            if (!local && (manifest.PackageUrl != LauncherDownload(manifest.Version) || !ReleaseDownload(manifest.PackageUrl, LauncherFileName)))
                throw new LauncherException(T("De launcherlijst wijst niet naar de downloads van BlueMap Quest.", "The launcher list does not point at the BlueMap Quest downloads."));
            return manifest;
        }

        public static string LauncherDownload(string version) { return DownloadPrefix + "launcher-v" + version + "/" + LauncherFileName; }

        public static Manifest FetchLauncherManifest() { return ParseLauncherManifest(FetchText(LauncherManifestUrl, 20000, T("De launcherlijst is te groot.", "The launcher list is too large."))); }

        static Version Normal(Version version) { return new Version(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0)); }

        public static bool IsNewer(string candidate, string than)
        {
            Version a, b;
            return Version.TryParse(candidate, out a) && Version.TryParse(than, out b) && Normal(a) > Normal(b);
        }

        public static string UpdatedNote() { return T("Launcher bijgewerkt naar ", "Launcher updated to ") + LauncherVersion + "."; }

        /// <summary>One launcher at a time per program file: a second copy never deletes or swaps what the first is busy with.</summary>
        sealed class Turn : IDisposable
        {
            Mutex mutex;
            Turn(Mutex mutex) { this.mutex = mutex; }

            public static Turn Take(int waitMilliseconds)
            {
                string name;
                using (var hash = SHA256.Create())
                    name = @"Local\BlueMapLauncher-" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(SelfPath.ToLowerInvariant()))).Replace("-", "").Substring(0, 16);
                Mutex mutex;
                try { mutex = new Mutex(false, name); }
                catch (UnauthorizedAccessException) { return null; }
                bool mine;
                try { mine = mutex.WaitOne(waitMilliseconds); }
                catch (AbandonedMutexException) { mine = true; }
                if (mine) return new Turn(mutex);
                mutex.Dispose(); return null;
            }

            public void Dispose() { if (mutex == null) return; mutex.ReleaseMutex(); mutex.Dispose(); mutex = null; }
        }

        /// <summary>
        /// Remove the launcher that was replaced last time (and a stray download or start note). Just after a swap the old one may
        /// still be running, so a window started by the update waits a little; otherwise the next start tries again.
        /// </summary>
        public static void CleanUpOldLauncher(bool patient)
        {
            if (string.IsNullOrEmpty(SelfPath)) return;
            string old = SelfPath + ".old", next = SelfPath + ".new", ok = SelfPath + ".ok";
            using (var turn = Turn.Take(patient ? 3000 : 0))
            {
                if (turn == null) { Log("another launcher is busy; cleanup waits until the next start"); return; }
                for (int attempt = 0; attempt < (patient ? 12 : 1); attempt++)
                {
                    try
                    {
                        if (File.Exists(next)) File.Delete(next);
                        // The start note belongs to the launcher that restarted this one; it removes the note itself.
                        if (UpdatedFrom == null && File.Exists(ok)) File.Delete(ok);
                        if (File.Exists(old)) File.Delete(old);
                        return;
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    if (patient) Thread.Sleep(250);
                }
            }
            Log("old launcher stays until the next start");
        }

        /// <summary>A launcher started by an update says it is up, so the launcher it replaced knows the new one did not crash.</summary>
        public static void ConfirmStarted()
        {
            if (UpdatedFrom == null || string.IsNullOrEmpty(SelfPath)) return;
            try { File.WriteAllText(SelfPath + ".ok", LauncherVersion, new UTF8Encoding(false)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static string Quote(string argument)
        {
            if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return argument;
            var quoted = new StringBuilder("\""); int slashes = 0;
            foreach (char c in argument)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') quoted.Append('\\', slashes * 2 + 1); else quoted.Append('\\', slashes);
                quoted.Append(c); slashes = 0;
            }
            return quoted.Append('\\', slashes * 2).Append('"').ToString();
        }

        /// <summary>The same arguments as this run, plus which version was replaced (that also stops a second update in the new run).</summary>
        public static string RestartArguments()
        {
            var line = new List<string>();
            for (int i = 0; i < Arguments.Length; i++)
            {
                if (Arguments[i] == "--updated-from") { i++; continue; }
                line.Add(Quote(Arguments[i]));
            }
            line.Add("--updated-from"); line.Add(LauncherVersion);
            return string.Join(" ", line);
        }

        static bool StartsWithMz(string path)
        {
            using (var stream = File.OpenRead(path)) return stream.ReadByte() == 'M' && stream.ReadByte() == 'Z';
        }

        static void Retry(Action action)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { action(); return; }
                catch (IOException) { if (attempt >= 9) throw; }
                catch (UnauthorizedAccessException) { if (attempt >= 9) throw; }
                Thread.Sleep(200);
            }
        }

        // A launcher update that failed is not downloaded again for a day; until then the player gets the download link.
        static string FailedFile { get { return Path.Combine(Home, "launcher-update.txt"); } }

        static bool FailedRecently(string attempt)
        {
            try
            {
                if (!File.Exists(FailedFile)) return false;
                string[] lines = File.ReadAllLines(FailedFile, Encoding.UTF8); long ticks;
                return lines.Length >= 2 && lines[0] == attempt && long.TryParse(lines[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)
                    && DateTime.UtcNow.Ticks - ticks >= 0 && DateTime.UtcNow.Ticks - ticks < TimeSpan.TicksPerDay;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static void RememberFailure(string attempt)
        {
            try { Directory.CreateDirectory(Home); File.WriteAllText(FailedFile, attempt + "\n" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + "\n", new UTF8Encoding(false)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ERROR_SHARING_VIOLATION / ERROR_LOCK_VIOLATION: the file is in use (another launcher, antivirus), the folder itself is fine.
        static bool InUse(Exception error)
        {
            int code = Marshal.GetHRForException(error) & 0xffff;
            return error is IOException && (code == 32 || code == 33);
        }

        /// <summary>
        /// Wait until the new launcher says it is up (its .ok note). One that ends without saying so has crashed. One that is still busy
        /// after the wait is left running: it is slow, not broken.
        /// </summary>
        static bool StartedWell(Process started, string ok)
        {
            for (int waited = 0; waited < 20000; waited += 100)
            {
                if (File.Exists(ok)) return true;
                if (started.HasExited) return File.Exists(ok);
                Thread.Sleep(100);
            }
            return true;
        }

        /// <summary>
        /// Replace this launcher with a newer one: download next to it, check size, SHA256 and that it is that launcher version,
        /// then swap names and start it. Any failure puts the original back and the player carries on with this launcher.
        /// </summary>
        public static SelfUpdateOutcome UpdateLauncher(Func<Manifest> source, bool wait, Func<bool> cancelled)
        {
            var outcome = new SelfUpdateOutcome();
            // Loop guard: a launcher that was just started by an update never updates again in that run.
            if (UpdatedFrom != null) { outcome.Result = SelfUpdateResult.Skipped; outcome.Message = "updated from " + UpdatedFrom; return outcome; }
            Manifest manifest;
            try { manifest = source(); }
            catch (Exception error) { Log("launcher list: " + error.GetType().Name + " " + error.Message); outcome.Message = Explain(error); return outcome; }
            outcome.Version = manifest.Version;
            if (!IsNewer(manifest.Version, LauncherVersion)) return outcome;
            string self = SelfPath, next = self + ".new", old = self + ".old", ok = self + ".ok";
            outcome.Result = SelfUpdateResult.Fallback;
            if (string.IsNullOrEmpty(self) || !File.Exists(self)) { outcome.Message = "own program not found"; Log("self-update: " + outcome.Message); return outcome; }
            string attempt = manifest.Version + " " + manifest.Sha256 + " " + manifest.Bytes.ToString(CultureInfo.InvariantCulture);
            if (FailedRecently(attempt))
            {
                outcome.Message = T("Deze nieuwe launcher lukte eerder vandaag niet; morgen opnieuw.", "This new launcher failed earlier today; trying again tomorrow.");
                Log("self-update: " + manifest.Version + " failed earlier today"); return outcome;
            }
            Turn turn = Turn.Take(0);
            if (turn == null) { outcome.Message = T("Een andere launcher werkt zichzelf al bij.", "Another launcher is already updating itself."); return outcome; }
            // The swap must finish even when the window is closed halfway: this thread keeps the program alive until then.
            bool background = Thread.CurrentThread.IsBackground;
            Thread.CurrentThread.IsBackground = false;
            try
            {
                // A folder this player may not write in (such as Program Files) keeps the old way: a link to download it by hand.
                try { using (new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None)) { } }
                catch (Exception error)
                {
                    if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                    outcome.Message = InUse(error) ? T("De nieuwe launcher is nog in gebruik; de volgende keer opnieuw.", "The new launcher is still in use; trying again next time.")
                        : T("De map van de launcher is niet beschrijfbaar; download hem zelf.", "The launcher's folder is not writable; download it yourself.");
                    Log("self-update: cannot write " + error.Message); return outcome;
                }
                bool moved = false, swapped = false;
                try
                {
                    Log("self-update " + LauncherVersion + " -> " + manifest.Version);
                    Download(manifest, next, delegate(long done, long all) { }, cancelled, AllowLocalLauncher);
                    if (new FileInfo(next).Length != manifest.Bytes || Sha256Of(next) != manifest.Sha256)
                        throw new LauncherException(T("De nieuwe launcher klopt niet met de controlesom en is weggegooid.", "The new launcher does not match its checksum and was discarded."));
                    if (!StartsWithMz(next) || Normal(AssemblyName.GetAssemblyName(next).Version) != Normal(new Version(manifest.Version)))
                        throw new LauncherException(T("De download is niet de aangekondigde launcher en is weggegooid.", "The download is not the announced launcher and was discarded."));
                    if (cancelled()) throw new LauncherException(T("Gestopt.", "Stopped."));
                    if (File.Exists(old)) File.Delete(old);
                    // Wait for antivirus to let go of the new file first, so the two renames below follow each other at once.
                    Retry(delegate { using (new FileStream(next, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } });
                    File.Move(self, old); moved = true; // Windows allows renaming a running program.
                    File.Move(next, self); swapped = true;
                    // Checked again under its final name, so nothing can slip in between the check and the swap.
                    if (Sha256Of(self) != manifest.Sha256)
                        throw new LauncherException(T("De nieuwe launcher klopt niet met de controlesom en is weggegooid.", "The new launcher does not match its checksum and was discarded."));
                    outcome.Arguments = RestartArguments();
                    if (SelfPathForTests && FailRestartForTests) throw new LauncherException(T("Test: de nieuwe launcher start niet.", "Test: the new launcher does not start."));
                    if (!SelfPathForTests && !cancelled())
                    {
                        if (File.Exists(ok)) File.Delete(ok);
                        var started = Process.Start(new ProcessStartInfo(self, outcome.Arguments) { WorkingDirectory = Environment.CurrentDirectory, UseShellExecute = false });
                        turn.Dispose(); // the new launcher may clean up now
                        if (started != null && !StartedWell(started, ok))
                            throw new LauncherException(T("De nieuwe launcher startte niet goed; je speelt verder met deze.", "The new launcher did not start properly; you carry on with this one."));
                        try { if (File.Exists(ok)) File.Delete(ok); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                        if (wait && started != null) { started.WaitForExit(); outcome.ExitCode = started.ExitCode; }
                    }
                    outcome.Result = SelfUpdateResult.Restarting; Log("self-update done, restarting " + manifest.Version);
                    try { if (File.Exists(FailedFile)) File.Delete(FailedFile); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                catch (Exception error)
                {
                    Log("self-update failed: " + error.GetType().Name + " " + error.Message);
                    outcome.Message = error is BadImageFormatException ? T("De download is geen launcher en is weggegooid.", "The download is not a launcher and was discarded.") : Explain(error);
                    if (!cancelled()) RememberFailure(attempt);
                    // Roll back: the original program goes back under its own name, whatever step failed.
                    try
                    {
                        if (swapped && File.Exists(old)) Retry(delegate { File.Delete(self); });
                        if (moved && !File.Exists(self) && File.Exists(old)) File.Move(old, self);
                    }
                    catch (Exception undo) { Log("self-update rollback: " + undo.GetType().Name + " " + undo.Message); }
                }
                finally
                {
                    try { if (File.Exists(next)) File.Delete(next); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                return outcome;
            }
            finally
            {
                turn.Dispose();
                Thread.CurrentThread.IsBackground = background;
            }
        }

        public static string InstalledVersion()
        {
            try
            {
                if (!File.Exists(CurrentFile)) return null;
                string version = File.ReadAllText(CurrentFile, Encoding.UTF8).Trim();
                return SafeName(version, 40) && GameExe(version) != null ? version : null;
            }
            catch (IOException) { return null; }
        }

        /// <summary>The game's program inside an installed version, or null when that version is not complete.</summary>
        public static string GameExe(string version)
        {
            string folder = Path.Combine(Versions, version);
            if (!Directory.Exists(folder)) return null;
            foreach (string name in new[] { "BlueMapQuest.exe", "BlueMapUnityProbe.exe" })
            {
                string direct = Path.Combine(folder, name); if (File.Exists(direct)) return direct;
                foreach (string child in Directory.GetDirectories(folder)) { string nested = Path.Combine(child, name); if (File.Exists(nested)) return nested; }
            }
            return null;
        }

        static string Sha256Of(string path)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static void Download(Manifest manifest, string target, Action<long, long> progress, Func<bool> cancelled, bool allowLocal)
        {
            if (allowLocal && File.Exists(manifest.PackageUrl)) { File.Copy(manifest.PackageUrl, target, true); progress(manifest.Bytes, manifest.Bytes); return; }
            using (var response = (HttpWebResponse)Request(manifest.PackageUrl).GetResponse())
            {
                string host = response.ResponseUri.Host.ToLowerInvariant();
                if (response.ResponseUri.Scheme != "https" || !(host == "github.com" || host.EndsWith(".github.com", StringComparison.Ordinal) || host.EndsWith(".githubusercontent.com", StringComparison.Ordinal)))
                    throw new LauncherException(T("De download kwam niet van GitHub.", "The download did not come from GitHub."));
                using (var source = response.GetResponseStream())
                using (var file = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[81920]; long total = 0; int read;
                    while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (cancelled()) throw new LauncherException(T("Gestopt.", "Stopped."));
                        total += read; if (total > manifest.Bytes) throw new LauncherException(T("De download is groter dan aangekondigd.", "The download is larger than announced."));
                        file.Write(buffer, 0, read); progress(total, manifest.Bytes);
                    }
                }
            }
        }

        static void Extract(string package, string target)
        {
            string root = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            using (var archive = ZipFile.OpenRead(package))
            {
                if (archive.Entries.Count > MaximumEntries) throw new LauncherException(T("Het pakket bevat te veel bestanden.", "The package holds too many files."));
                long total = 0;
                // A package with one top folder is unpacked without it; that keeps paths short for Windows.
                string top = null; bool single = archive.Entries.Count > 0;
                foreach (var entry in archive.Entries)
                {
                    int slash = entry.FullName.IndexOf('/');
                    if (slash <= 0) { single = false; break; }
                    string first = entry.FullName.Substring(0, slash + 1);
                    if (top == null) top = first; else if (top != first) { single = false; break; }
                }
                foreach (var entry in archive.Entries)
                {
                    total += entry.Length; if (total > MaximumUnpackedBytes) throw new LauncherException(T("Het pakket is uitgepakt te groot.", "The package is too large when unpacked."));
                    string inner = single ? entry.FullName.Substring(top.Length) : entry.FullName;
                    if (inner.Length == 0) continue;
                    string name = inner.Replace('/', Path.DirectorySeparatorChar);
                    string full = Path.GetFullPath(Path.Combine(root, name));
                    // Nothing may land outside the version's own folder.
                    if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new LauncherException(T("Het pakket bevat een onveilig pad.", "The package holds an unsafe path."));
                    if (name.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) { Directory.CreateDirectory(full); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    entry.ExtractToFile(full, false);
                }
            }
        }

        static void DeleteFolder(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Download, check, unpack and switch. The version in use stays untouched until the new one is complete.</summary>
        public static void Install(Manifest manifest, Action<string, long, long> progress, Func<bool> cancelled)
        {
            Directory.CreateDirectory(Versions);
            string package = Path.Combine(Root, "download.part"), staging = Path.Combine(Versions, manifest.Version + ".new"), target = Path.Combine(Versions, manifest.Version);
            try
            {
                progress(T("Downloaden…", "Downloading…"), 0, manifest.Bytes);
                Download(manifest, package, delegate(long done, long all) { progress(T("Downloaden…", "Downloading…"), done, all); }, cancelled, AllowLocalPackage);
                progress(T("Controleren…", "Checking…"), 0, 0);
                if (new FileInfo(package).Length != manifest.Bytes || Sha256Of(package) != manifest.Sha256)
                    throw new LauncherException(T("De download klopt niet met de controlesom en is weggegooid.", "The download does not match its checksum and was discarded."));
                progress(T("Uitpakken…", "Unpacking…"), 0, 0);
                DeleteFolder(staging); Directory.CreateDirectory(staging); Extract(package, staging);
                DeleteFolder(target); Directory.Move(staging, target);
                if (GameExe(manifest.Version) == null) { DeleteFolder(target); throw new LauncherException(T("Het pakket bevat de game niet.", "The package does not hold the game.")); }
                string previous = InstalledVersion();
                string pointer = CurrentFile + ".new"; File.WriteAllText(pointer, manifest.Version, new UTF8Encoding(false));
                if (File.Exists(CurrentFile)) File.Delete(CurrentFile); File.Move(pointer, CurrentFile);
                // Keep the version you played before, remove older ones.
                foreach (string folder in Directory.GetDirectories(Versions))
                {
                    string name = Path.GetFileName(folder);
                    if (name != manifest.Version && name != previous) DeleteFolder(folder);
                }
                Log("installed " + manifest.Version);
            }
            finally
            {
                try { if (File.Exists(package)) File.Delete(package); } catch (IOException) { }
                DeleteFolder(staging);
            }
        }

        public static bool Start(string version)
        {
            string exe = version == null ? null : GameExe(version);
            if (exe == null) return false;
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false });
            Log("started " + version); return true;
        }

        public static string Explain(Exception error)
        {
            if (error is LauncherException) return error.Message;
            // The details of a network error are in the log; the window keeps it short.
            if (error is WebException) return T("Geen verbinding met GitHub. Probeer het later opnieuw.", "No connection to GitHub. Try again later.");
            if (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException) return T("Bestandsfout: ", "File error: ") + error.Message;
            return error.Message;
        }
    }

    /// <summary>One piece of the game's interface sheet (ui.png), with its 9-slice borders when it stretches.</summary>
    public sealed class Piece
    {
        public int X, Y, W, H;
        public int[] Slice, Inset;
        public bool Tile;
    }

    public sealed class Glyph
    {
        public int X, Y, W, H, Advance, Top;
    }

    /// <summary>The game's own pixel font: white glyphs in an atlas, tinted per colour and drawn at whole pixel sizes.</summary>
    public sealed class PixelFace
    {
        public Bitmap Atlas;
        public int LineHeight, LetterGap, CapTop, CapHeight, Notdef;
        public Dictionary<int, string> Fallbacks = new Dictionary<int, string>();
        public readonly Dictionary<int, Glyph> Glyphs = new Dictionary<int, Glyph>();
        public readonly Dictionary<long, int> Kerning = new Dictionary<long, int>();
        readonly Dictionary<int, Bitmap> tinted = new Dictionary<int, Bitmap>();

        public static long Pair(int left, int right) { return ((long)left << 32) | (uint)right; }

        void Add(List<int> codes, int code, bool fallback)
        {
            if (Glyphs.ContainsKey(code)) { codes.Add(code); return; }
            string instead;
            if (fallback && Fallbacks.TryGetValue(code, out instead)) { foreach (char c in instead) Add(codes, c, false); return; }
            if (Glyphs.ContainsKey(Notdef)) codes.Add(Notdef);
        }

        List<int> Codes(string text)
        {
            var codes = new List<int>();
            foreach (char c in text ?? "")
            {
                if (c == '\r' || c == '\n' || char.IsLowSurrogate(c)) continue;
                if (char.IsHighSurrogate(c)) { Add(codes, Notdef, false); continue; }
                Add(codes, c, true);
            }
            return codes;
        }

        int Kern(int previous, int code)
        {
            int amount;
            return previous >= 0 && Kerning.TryGetValue(Pair(previous, code), out amount) ? amount : 0;
        }

        public int Width(string text)
        {
            int pen = 0, previous = -1; var codes = Codes(text);
            foreach (int code in codes) { pen += Kern(previous, code) + Glyphs[code].Advance; previous = code; }
            return codes.Count > 0 ? pen - LetterGap : 0;
        }

        Bitmap Tint(Color ink)
        {
            Bitmap made;
            if (tinted.TryGetValue(ink.ToArgb(), out made)) return made;
            made = new Bitmap(Atlas.Width, Atlas.Height, PixelFormat.Format32bppArgb);
            for (int y = 0; y < Atlas.Height; y++)
                for (int x = 0; x < Atlas.Width; x++)
                {
                    Color dot = Atlas.GetPixel(x, y);
                    if (dot.A > 0) made.SetPixel(x, y, Color.FromArgb(dot.A * ink.A / 255, ink.R, ink.G, ink.B));
                }
            tinted[ink.ToArgb()] = made;
            return made;
        }

        /// <summary>Draw one line with its top-left at (x, y); size is a whole number of pixels per font pixel.</summary>
        public void Draw(Graphics g, string text, int x, int y, Color ink, int size)
        {
            Bitmap atlas = Tint(ink); int pen = 0, previous = -1;
            foreach (int code in Codes(text))
            {
                pen += Kern(previous, code);
                Glyph glyph = Glyphs[code];
                if (glyph.W > 0 && glyph.H > 0)
                    g.DrawImage(atlas, new Rectangle(x + pen * size, y + glyph.Top * size, glyph.W * size, glyph.H * size), glyph.X, glyph.Y, glyph.W, glyph.H, GraphicsUnit.Pixel, Pixel.Exact);
                pen += glyph.Advance; previous = code;
            }
        }
    }

    /// <summary>
    /// The game's style-2 look (UI variant B: wood and parchment), built into the program: interface pieces, pixel font, banner and colours.
    /// Everything is laid out in the game's own pixels and drawn at a whole number of screen pixels each, without smoothing.
    /// </summary>
    public static class Pixel
    {
        public static Bitmap Sheet, Banner;
        public static PixelFace Body, Small;
        public static readonly Dictionary<string, Piece> Pieces = new Dictionary<string, Piece>();
        static readonly Dictionary<string, Color> tones = new Dictionary<string, Color>();
        public static ImageAttributes Exact;
        public static int Zoom = 2; // screen pixels per game pixel
        static bool loaded;

        static Stream Resource(string name)
        {
            var stream = typeof(Pixel).Assembly.GetManifestResourceStream(name);
            if (stream == null) throw new LauncherException("missing " + name);
            return stream;
        }

        static Bitmap Picture(string name)
        {
            using (var stream = Resource(name))
            using (var image = Image.FromStream(stream))
            {
                var copy = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(copy)) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(image, new Rectangle(0, 0, image.Width, image.Height), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel); }
                return copy;
            }
        }

        static Dictionary<string, object> Json(string name)
        {
            using (var stream = Resource(name))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                return new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
        }

        static int Int(object value) { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }

        static int[] Four(Dictionary<string, object> data, string key)
        {
            object value; if (!data.TryGetValue(key, out value)) return null;
            var list = new List<int>(); foreach (object item in (IEnumerable)value) list.Add(Int(item));
            return list.Count == 4 ? list.ToArray() : null;
        }

        static PixelFace Face(Dictionary<string, object> font, Dictionary<int, string> fallbacks, string name)
        {
            var data = (Dictionary<string, object>)((Dictionary<string, object>)font["faces"])[name];
            var face = new PixelFace
            {
                Atlas = Picture((string)data["image"]), LineHeight = Int(data["lineHeight"]), LetterGap = Int(data["letterGap"]),
                CapTop = Int(data["capTop"]), CapHeight = Int(data["capHeight"]), Notdef = Int(font["notdef"]), Fallbacks = fallbacks
            };
            foreach (object item in (IEnumerable)data["glyphs"])
            {
                var glyph = (Dictionary<string, object>)item;
                face.Glyphs[Int(glyph["code"])] = new Glyph { X = Int(glyph["x"]), Y = Int(glyph["y"]), W = Int(glyph["w"]), H = Int(glyph["h"]), Advance = Int(glyph["advance"]), Top = Int(glyph["yOffset"]) };
            }
            foreach (object item in (IEnumerable)data["kerning"])
            {
                var pair = (Dictionary<string, object>)item;
                face.Kerning[PixelFace.Pair(Int(pair["left"]), Int(pair["right"]))] = Int(pair["amount"]);
            }
            return face;
        }

        public static void Load()
        {
            if (loaded) return;
            Exact = new ImageAttributes(); Exact.SetWrapMode(WrapMode.TileFlipXY);
            var ui = Json("ui.json");
            Sheet = Picture((string)ui["image"]);
            foreach (var entry in (Dictionary<string, object>)ui["pieces"])
            {
                var data = (Dictionary<string, object>)entry.Value; object edges;
                Pieces[entry.Key] = new Piece
                {
                    X = Int(data["x"]), Y = Int(data["y"]), W = Int(data["w"]), H = Int(data["h"]), Slice = Four(data, "slice"), Inset = Four(data, "inset") ?? new int[4],
                    Tile = data.TryGetValue("edges", out edges) && (edges as string) == "tile"
                };
            }
            foreach (string group in new[] { "colors", "text" })
                foreach (var entry in (Dictionary<string, object>)ui[group]) tones[entry.Key] = ColorTranslator.FromHtml((string)entry.Value);
            var font = Json("font.json"); var fallbacks = new Dictionary<int, string>();
            foreach (object item in (IEnumerable)font["fallbacks"]) { var pair = (Dictionary<string, object>)item; fallbacks[Int(pair["code"])] = (pair["to"] as string) ?? ""; }
            Body = Face(font, fallbacks, "body"); Small = Face(font, fallbacks, "small");
            // The banner is drawn at 2x; one game pixel is kept so it scales with the rest of the window.
            using (var full = Picture("banner.png"))
            {
                Banner = new Bitmap(full.Width / 2, full.Height / 2, PixelFormat.Format32bppArgb);
                for (int y = 0; y < Banner.Height; y++) for (int x = 0; x < Banner.Width; x++) Banner.SetPixel(x, y, full.GetPixel(x * 2, y * 2));
            }
            loaded = true;
        }

        public static Icon AppIcon() { using (var stream = Resource("icon.ico")) return new Icon(stream); }

        public static Color Tone(string name) { return tones[name]; }

        /// <summary>From here on one unit is one game pixel: whole screen pixels, nearest neighbour, no smoothing.</summary>
        public static void Prepare(Graphics g)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None; g.CompositingQuality = CompositingQuality.HighSpeed;
            g.ScaleTransform(Zoom, Zoom);
        }

        static void Blit(Graphics g, Bitmap from, int sx, int sy, int sw, int sh, int dx, int dy, int dw, int dh)
        {
            if (sw > 0 && sh > 0 && dw > 0 && dh > 0) g.DrawImage(from, new Rectangle(dx, dy, dw, dh), sx, sy, sw, sh, GraphicsUnit.Pixel, Exact);
        }

        public static void Picture(Graphics g, Bitmap from, int x, int y) { Blit(g, from, 0, 0, from.Width, from.Height, x, y, from.Width, from.Height); }

        static void Edge(Graphics g, bool tile, bool across, int sx, int sy, int sw, int sh, int dx, int dy, int dw, int dh)
        {
            if (!tile) { Blit(g, Sheet, sx, sy, sw, sh, dx, dy, dw, dh); return; }
            if (across) for (int x = 0; x < dw && sw > 0; x += sw) { int w = Math.Min(sw, dw - x); Blit(g, Sheet, sx, sy, w, sh, dx + x, dy, w, dh); }
            else for (int y = 0; y < dh && sh > 0; y += sh) { int h = Math.Min(sh, dh - y); Blit(g, Sheet, sx, sy, sw, h, dx, dy + y, dw, h); }
        }

        /// <summary>Draw a piece into a rectangle: corners as they are, edges tiled or stretched, the centre stretched (the 9-slice rules of ui.json).</summary>
        public static void Draw(Graphics g, string name, Rectangle to)
        {
            Piece p = Pieces[name];
            if (p.Slice == null) { Blit(g, Sheet, p.X, p.Y, p.W, p.H, to.X, to.Y, p.W, p.H); return; }
            int l = p.Slice[0], t = p.Slice[1], r = p.Slice[2], b = p.Slice[3];
            int sw = p.W - l - r, sh = p.H - t - b, dw = to.Width - l - r, dh = to.Height - t - b;
            Blit(g, Sheet, p.X, p.Y, l, t, to.X, to.Y, l, t);
            Blit(g, Sheet, p.X + p.W - r, p.Y, r, t, to.Right - r, to.Y, r, t);
            Blit(g, Sheet, p.X, p.Y + p.H - b, l, b, to.X, to.Bottom - b, l, b);
            Blit(g, Sheet, p.X + p.W - r, p.Y + p.H - b, r, b, to.Right - r, to.Bottom - b, r, b);
            Edge(g, p.Tile, true, p.X + l, p.Y, sw, t, to.X + l, to.Y, dw, t);
            Edge(g, p.Tile, true, p.X + l, p.Y + p.H - b, sw, b, to.X + l, to.Bottom - b, dw, b);
            Edge(g, p.Tile, false, p.X, p.Y + t, l, sh, to.X, to.Y + t, l, dh);
            Edge(g, p.Tile, false, p.X + p.W - r, p.Y + t, r, sh, to.Right - r, to.Y + t, r, dh);
            Blit(g, Sheet, p.X + l, p.Y + t, sw, sh, to.X + l, to.Y + t, dw, dh);
        }

        /// <summary>Text as the game draws it: a 1-pixel shadow down-right on wood and gold, none on parchment (pass Color.Empty).</summary>
        public static void Text(Graphics g, PixelFace face, string text, int x, int y, Color ink, Color shadow)
        {
            if (shadow.A > 0) face.Draw(g, text, x + 1, y + 1, shadow, 1);
            face.Draw(g, text, x, y, ink, 1);
        }

        public static void Fill(Graphics g, Color colour, int x, int y, int w, int h) { using (var brush = new SolidBrush(colour)) g.FillRectangle(brush, x, y, w, h); }

        /// <summary>Cut a line that is too wide and end it with an ellipsis.</summary>
        public static string Fit(PixelFace face, string text, int width)
        {
            text = text ?? "";
            if (face.Width(text) <= width) return text;
            while (text.Length > 0 && face.Width(text + "…") > width) text = text.Substring(0, text.Length - 1);
            return text.TrimEnd() + "…";
        }

        /// <summary>
        /// A folder line that is too wide keeps its start (up to the drive) and its last folders, and drops the middle:
        /// "Map: C:\…\Local\BlueMapQuest". The folder the player chooses is at the end, so that part must stay visible.
        /// </summary>
        public static string FitPath(PixelFace face, string text, int width)
        {
            text = text ?? "";
            if (face.Width(text) <= width) return text;
            string[] parts = text.Split('\\');
            for (int keep = parts.Length - 2; keep >= 1; keep--)
            {
                string tried = parts[0] + "\\…\\" + string.Join("\\", parts, parts.Length - keep, keep);
                if (face.Width(tried) <= width) return tried;
            }
            return Fit(face, parts.Length > 1 ? "…\\" + parts[parts.Length - 1] : text, width);
        }

        /// <summary>Break text into lines that fit, at spaces where possible.</summary>
        public static List<string> Wrap(PixelFace face, string text, int width)
        {
            var lines = new List<string>();
            foreach (string paragraph in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string line = "";
                foreach (string word in paragraph.Split(' '))
                {
                    string tried = line.Length == 0 ? word : line + " " + word;
                    if (face.Width(tried) <= width) { line = tried; continue; }
                    if (line.Length > 0) lines.Add(line);
                    string rest = word;
                    while (rest.Length > 1 && face.Width(rest) > width)
                    {
                        int cut = rest.Length - 1;
                        while (cut > 1 && face.Width(rest.Substring(0, cut)) > width) cut--;
                        lines.Add(rest.Substring(0, cut)); rest = rest.Substring(cut);
                    }
                    line = rest;
                }
                lines.Add(line);
            }
            return lines;
        }
    }

    /// <summary>A control that draws itself in game pixels.</summary>
    public abstract class PixelControl : Control
    {
        protected PixelControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor); Pixel.Prepare(e.Graphics);
            Draw(e.Graphics, Width / Pixel.Zoom, Height / Pixel.Zoom);
        }

        protected abstract void Draw(Graphics g, int w, int h);
    }

    /// <summary>Plain text in the pixel font, cut off with an ellipsis when it does not fit.</summary>
    public sealed class PixelLabel : PixelControl
    {
        public bool Small, Middle, IsPath;
        public int Lines = 1;
        public Color Ink;

        public PixelLabel() { SetStyle(ControlStyles.Selectable, false); TabStop = false; }

        protected override void Draw(Graphics g, int w, int h)
        {
            PixelFace face = Small ? Pixel.Small : Pixel.Body;
            List<string> lines = IsPath ? new List<string> { Pixel.FitPath(face, Text, w) } : Pixel.Wrap(face, Text, w);
            if (lines.Count > Lines) { string cut = Pixel.Fit(face, lines[Lines - 1] + " " + lines[Lines], w); lines.RemoveRange(Lines - 1, lines.Count - Lines + 1); lines.Add(cut); }
            if (lines.Count == 1 && lines[0].Length == 0) return;
            int y = Middle ? (h - lines.Count * face.LineHeight) / 2 : 0;
            foreach (string line in lines) { Pixel.Text(g, face, line, 0, y, Ink, Color.Empty); y += face.LineHeight; }
        }
    }

    /// <summary>The game's progress bar: a wooden track with a gold fill that turns green when done.</summary>
    public sealed class PixelBar : PixelControl
    {
        int maximum = 1000, value;
        public PixelBar() { SetStyle(ControlStyles.Selectable, false); TabStop = false; }
        public int Maximum { get { return maximum; } set { maximum = Math.Max(1, value); Invalidate(); } }
        public int Value { get { return value; } set { this.value = Math.Max(0, Math.Min(maximum, value)); Invalidate(); } }

        protected override void Draw(Graphics g, int w, int h)
        {
            Pixel.Draw(g, "bar_track", new Rectangle(0, 0, w, h));
            int[] inset = Pixel.Pieces["bar_track"].Inset;
            int room = w - inset[0] - inset[2], filled = (int)((long)room * value / maximum);
            if (filled > 0) Pixel.Draw(g, value >= maximum ? "bar_fill_done" : "bar_fill", new Rectangle(inset[0], inset[1], filled, h - inset[1] - inset[3]));
        }
    }

    public enum ButtonLook { Paper, Link }

    /// <summary>A real button (Tab, Enter, Space and screen readers keep working), drawn with the game's button pieces.</summary>
    public sealed class PixelButton : Button
    {
        public ButtonLook Look;
        public bool Main; // the default action: lit with the gold rim, like the game's focused button, with the focus arrow for the keyboard
        bool hover, down;

        public PixelButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            UseVisualStyleBackColor = false;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { hover = down = false; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); Pixel.Prepare(g);
            int w = Width / Pixel.Zoom, h = Height / Pixel.Zoom;
            bool lit = hover || (Focused && ShowFocusCues), pressed = down && hover;
            PixelFace face = Look == ButtonLook.Link ? Pixel.Small : Pixel.Body;
            string piece; Color ink, shadow = Color.Empty; int sink = 0;
            if (!Enabled) { piece = "button_disabled"; ink = Pixel.Tone("disabled"); }
            else if (Look == ButtonLook.Paper) { piece = pressed ? "button_pressed" : lit || Main ? "button_hover" : "button_normal"; ink = Pixel.Tone("onParchment"); }
            else
            {
                // The notice about a newer launcher: a wooden plaque, gold text until it is pointed at.
                piece = "board_wood"; sink = pressed ? 1 : 0;
                ink = Pixel.Tone(lit ? "onWood" : "highlight"); shadow = Pixel.Tone(lit ? "woodShadow" : "highlightShadow");
            }
            Pixel.Draw(g, piece, new Rectangle(0, 0, w, h));
            int[] inset = Pixel.Pieces[piece].Inset;
            int roomWidth = w - inset[0] - inset[2], roomHeight = h - inset[1] - inset[3];
            string label = Pixel.Fit(face, Text, roomWidth);
            int x = inset[0] + (roomWidth - face.Width(label)) / 2, y = inset[1] + (roomHeight - face.CapHeight) / 2 - face.CapTop + sink;
            Pixel.Text(g, face, label, x, y, ink, shadow);
            // The game shows keyboard focus on its main button with the focus arrow; the rim is already lit.
            if (Main && Enabled && Focused && ShowFocusCues) Pixel.Draw(g, "focus_arrow", new Rectangle(inset[0] + 2, (h - 2 - Pixel.Pieces["focus_arrow"].H) / 2, 0, 0));
        }
    }

    /// <summary>The news on a paper card, in the pixel font, scrolled with the mouse wheel, the arrow keys or a click on the rail.</summary>
    public sealed class PixelNews : PixelControl
    {
        sealed class Row { public string Text = ""; public PixelFace Face; public Color Ink; public int Height; }
        static readonly System.Text.RegularExpressions.Regex VersionLine = new System.Text.RegularExpressions.Regex(@"^[0-9]+\.[0-9]+(\.[0-9]+)?( |$)");
        const int PadLeft = 6, PadTop = 5, PadBottom = 7, Rail = 6;
        readonly List<Row> rows = new List<Row>();
        int first, builtFor = -1;

        public PixelNews() { SetStyle(ControlStyles.Selectable, true); TabStop = true; }

        protected override void OnTextChanged(EventArgs e) { builtFor = -1; first = 0; base.OnTextChanged(e); }
        protected override void OnResize(EventArgs e) { builtFor = -1; base.OnResize(e); }
        public void ScrollToTop() { first = 0; Invalidate(); }

        int Room { get { return Height / Pixel.Zoom - PadTop - PadBottom; } }
        int Columns { get { return Width / Pixel.Zoom - PadLeft - Rail - 12; } }

        void Build(int width)
        {
            if (builtFor == width) return;
            rows.Clear(); builtFor = width;
            string working = Core.T("NU BEZIG", "WORKING ON NOW"), latest = Core.T("LAATSTE UPDATES", "LATEST UPDATES");
            foreach (string paragraph in Text.Replace("\r", "").Split('\n'))
            {
                if (paragraph.Length == 0) { rows.Add(new Row { Face = Pixel.Small, Height = 5 }); continue; }
                bool heading = paragraph == working || paragraph == latest, version = !heading && VersionLine.IsMatch(paragraph);
                PixelFace face = heading || version ? Pixel.Body : Pixel.Small;
                Color ink = Pixel.Tone(heading ? "highlightOnParchment" : paragraph == Core.UpdatedNote() ? "good" : "onParchment");
                foreach (string line in Pixel.Wrap(face, paragraph, width)) rows.Add(new Row { Text = line, Face = face, Ink = ink, Height = face.LineHeight + (face == Pixel.Small ? 2 : 1) });
            }
        }

        int Last
        {
            get
            {
                Build(Columns); int room = Room, used = 0, index = rows.Count;
                while (index > 0 && used + rows[index - 1].Height <= room) { used += rows[index - 1].Height; index--; }
                return index;
            }
        }

        int Shown
        {
            get
            {
                Build(Columns); int room = Room, used = 0, count = 0;
                for (int i = first; i < rows.Count && used + rows[i].Height <= room; i++) { used += rows[i].Height; count++; }
                return Math.Max(1, count);
            }
        }

        public void ScrollBy(int lines) { int next = Math.Max(0, Math.Min(Last, first + lines)); if (next != first) { first = next; Invalidate(); } }
        public void Wheel(int delta) { ScrollBy(-delta / 40); }

        protected override bool IsInputKey(Keys key)
        {
            Keys plain = key & Keys.KeyCode;
            return plain == Keys.Up || plain == Keys.Down || plain == Keys.PageUp || plain == Keys.PageDown || plain == Keys.Home || plain == Keys.End || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up) ScrollBy(-1); else if (e.KeyCode == Keys.Down) ScrollBy(1);
            else if (e.KeyCode == Keys.PageUp) ScrollBy(-Shown); else if (e.KeyCode == Keys.PageDown) ScrollBy(Shown);
            else if (e.KeyCode == Keys.Home) ScrollBy(-rows.Count); else if (e.KeyCode == Keys.End) ScrollBy(rows.Count);
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int x = e.X / Pixel.Zoom, y = e.Y / Pixel.Zoom, w = Width / Pixel.Zoom;
            Rectangle thumb = Thumb(w);
            if (!thumb.IsEmpty && x >= w - PadBottom - Rail) ScrollBy(y < thumb.Y ? -Shown : y >= thumb.Bottom ? Shown : 0);
            base.OnMouseDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        Rectangle Thumb(int w)
        {
            Build(Columns);
            int last = Last; if (last == 0) return Rectangle.Empty;
            int room = Room, size = Math.Max(10, room * Shown / Math.Max(1, rows.Count));
            return new Rectangle(w - PadBottom - Rail, PadTop + (room - size) * first / last, Rail, size);
        }

        protected override void Draw(Graphics g, int w, int h)
        {
            Pixel.Draw(g, "panel_parchment", new Rectangle(0, 0, w, h));
            Rectangle thumb = Thumb(w);
            if (!thumb.IsEmpty) { Pixel.Draw(g, "scroll_rail", new Rectangle(thumb.X, PadTop, Rail, Room)); Pixel.Draw(g, "scroll_thumb", thumb); }
            if (Focused && ShowFocusCues)
            {
                Color cue = Pixel.Tone("highlightOnParchment");
                Pixel.Fill(g, cue, 0, 0, w, 1); Pixel.Fill(g, cue, 0, h - 1, w, 1); Pixel.Fill(g, cue, 0, 0, 1, h); Pixel.Fill(g, cue, w - 1, 0, 1, h);
            }
            int y = PadTop;
            for (int i = first; i < rows.Count && y + rows[i].Height <= PadTop + Room; i++)
            {
                if (rows[i].Text.Length > 0) Pixel.Text(g, rows[i].Face, rows[i].Text, PadLeft, y, rows[i].Ink, Color.Empty);
                y += rows[i].Height;
            }
        }
    }

    public sealed class LauncherForm : Form, IMessageFilter
    {
        // The window in game pixels; each is drawn as Pixel.Zoom screen pixels (2 at 100 %, more on sharper screens).
        public const int ArtWidth = 334, ArtHeight = 340;
        readonly PixelLabel status = new PixelLabel(), detail = new PixelLabel(), where = new PixelLabel();
        readonly PixelBar bar = new PixelBar();
        readonly PixelButton play = new PixelButton(), close = new PixelButton(), change = new PixelButton(), newer = new PixelButton();
        readonly PixelNews news = new PixelNews();
        volatile bool stopping;
        bool choosing; string picked;
        string newerVersion; // set when this launcher could not replace itself: the old download link is shown instead

        public LauncherForm() : this(false) { }

        LauncherForm(bool preview)
        {
            Pixel.Load(); if (!preview) Pixel.Zoom = PickZoom();
            Text = "BlueMap Quest"; AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(ArtWidth * Pixel.Zoom, ArtHeight * Pixel.Zoom); BackColor = Pixel.Tone("background"); DoubleBuffered = true;
            Icon = Pixel.AppIcon();
            Color parchment = Pixel.Tone("parchment");
            // The status card (the game's parchment panel): what is happening, a detail line under it and the progress bar.
            Place(status, 20, 103, 294, 24); status.Lines = 2; status.Middle = true; status.Ink = Pixel.Tone("onParchment"); status.BackColor = parchment;
            Place(detail, 20, 129, 294, 9); detail.Small = true; detail.Ink = Pixel.Tone("onParchmentQuiet"); detail.BackColor = parchment;
            Place(bar, 20, 141, 294, 8); bar.Maximum = 1000; bar.BackColor = parchment;
            Place(where, 15, 161, 208, 18); where.Small = true; where.Middle = true; where.IsPath = true; where.Ink = Pixel.Tone("onParchmentQuiet"); where.BackColor = parchment;
            Place(change, 227, 161, 92, 18); change.Text = Core.T("Andere map…", "Other folder…"); change.BackColor = parchment;
            PlaceNews(false); news.BackColor = parchment;
            Place(newer, 15, 281, 304, 18); newer.Look = ButtonLook.Link; newer.Visible = false; newer.BackColor = parchment;
            Place(play, 15, 305, 190, 20); play.Main = true; play.Text = Core.T("Spelen", "Play"); play.Enabled = false; play.BackColor = parchment;
            Place(close, 215, 305, 104, 20); close.Text = Core.T("Afsluiten", "Quit"); close.BackColor = parchment;
            // Enter plays (when the focus is not on another button), Esc quits, Tab walks the buttons; the news takes the arrow keys.
            news.TabIndex = 0; play.TabIndex = 1; close.TabIndex = 2; change.TabIndex = 3; newer.TabIndex = 4;
            AcceptButton = play; CancelButton = close;
            // The link always opens the game's own page; nothing from the news decides where it goes.
            newer.Click += delegate { try { Process.Start(Core.HomePage); } catch (Exception error) { Core.Log("page: " + error.Message); } };
            change.Click += delegate { Browse(); };
            play.Click += delegate
            {
                try
                {
                    if (choosing) { Core.ChooseLocation(picked); choosing = false; play.Text = Core.T("Spelen", "Play"); play.Enabled = false; ShowWhere(); Begin(); }
                    else if (Core.Start(Core.InstalledVersion())) Close();
                }
                catch (Exception error) { status.Text = Core.Explain(error); }
            };
            close.Click += delegate { Close(); };
            Controls.AddRange(new Control[] { status, detail, bar, where, change, news, newer, play, close });
            ActiveControl = news;
            if (preview) return;
            Application.AddMessageFilter(this);
            FormClosed += delegate { Application.RemoveMessageFilter(this); };
            Shown += delegate
            {
                // Started by an update: tell the launcher that was replaced that this one is up, before anything else can fail.
                Core.ConfirmStarted();
                ShowNews(Core.CachedNews()); var reader = new Thread(ReadNews) { IsBackground = true }; reader.Start();
                // The launcher first brings itself up to date; only then is the game looked at.
                status.Text = Core.T("Launcher controleren…", "Checking the launcher…");
                var updater = new Thread(UpdateSelf) { IsBackground = true }; updater.Start();
            };
            FormClosing += delegate { stopping = true; };
        }

        /// <summary>Two screen pixels per game pixel at 100 %, more on sharper screens, but never larger than the screen.</summary>
        static int PickZoom()
        {
            float dpi;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX;
            int zoom = Math.Max(1, (int)Math.Floor(dpi / 96f * 2f + 0.25f));
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            while (zoom > 1 && (ArtWidth * zoom + 24 > area.Width || ArtHeight * zoom + SystemInformation.CaptionHeight + 24 > area.Height)) zoom--;
            return zoom;
        }

        static void Place(Control control, int x, int y, int w, int h) { control.Bounds = new Rectangle(x * Pixel.Zoom, y * Pixel.Zoom, w * Pixel.Zoom, h * Pixel.Zoom); }

        // The news grows into the place of the link while there is no newer launcher to point at.
        void PlaceNews(bool link) { Place(news, 15, 185, 304, link ? 92 : 114); }

        public bool PreFilterMessage(ref Message m)
        {
            // The mouse wheel scrolls the news wherever the focus is, as long as the pointer is over it.
            if (m.Msg != 0x020A || !news.IsHandleCreated || !news.Visible || !news.ClientRectangle.Contains(news.PointToClient(Cursor.Position))) return false;
            news.Wheel((short)((m.WParam.ToInt64() >> 16) & 0xffff));
            return true;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { PaintScene(e.Graphics); }

        /// <summary>The window itself: the wooden frame, the banner with the name, the beam under it and the status card.</summary>
        void PaintScene(Graphics g)
        {
            g.Clear(Pixel.Tone("background")); Pixel.Prepare(g);
            Pixel.Draw(g, "frame_wood", new Rectangle(0, 0, ArtWidth, ArtHeight));
            Pixel.Picture(g, Pixel.Banner, 7, 7);
            // The name on a wooden plaque, as the game's own cards: the body font at its own size, a 1-pixel shadow down-right.
            // A beam of the frame's own wood between the banner and the parchment.
            string[] beam = { "#4c2e22", "#b98a5a", "#93633f", "#93633f", "#6e4630", "#4c2e22", "#c8b89c" };
            for (int i = 0; i < beam.Length; i++) Pixel.Fill(g, ColorTranslator.FromHtml(beam[i]), 7, 87 + i, ArtWidth - 14, 1);
            Color shade = Pixel.Tone("woodShadow");
            string title = "BlueMap Quest", under = "launcher " + Core.LauncherVersion;
            int[] inset = Pixel.Pieces["board_wood"].Inset;
            int plaque = Math.Max(Pixel.Body.Width(title), Pixel.Small.Width(under)) + 1 + inset[0] + inset[2] + 4;
            Pixel.Draw(g, "board_wood", new Rectangle(13, 12, plaque, 29));
            Pixel.Text(g, Pixel.Body, title, 13 + inset[0] + 2, 12 + inset[1], Pixel.Tone("onWood"), shade);
            Pixel.Text(g, Pixel.Small, under, 13 + inset[0] + 2, 12 + inset[1] + Pixel.Body.LineHeight + 1, Pixel.Tone("onWoodQuiet"), shade);
            Pixel.Draw(g, "panel_parchment", new Rectangle(15, 99, 304, 56));
        }

        /// <summary>Test only (--screenshot): the window with made-up state, saved as a picture. Nothing is fetched, installed or started.</summary>
        public static int Screenshot(string path)
        {
            Pixel.Load(); Pixel.Zoom = 2;
            using (var form = new LauncherForm(true))
            {
                form.Pretend();
                var size = form.ClientSize;
                using (var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(picture)) form.PaintScene(g);
                    for (int i = form.Controls.Count - 1; i >= 0; i--) form.Controls[i].DrawToBitmap(picture, form.Controls[i].Bounds);
                    picture.Save(path, ImageFormat.Png);
                }
                Console.WriteLine("screenshot=" + path + " " + size.Width + "x" + size.Height);
            }
            return 0;
        }

        void Pretend()
        {
            status.Text = Core.T("Downloaden…", "Downloading…") + "  412 / 1480 MB";
            detail.Text = Core.T("Nieuw: ", "New: ") + "0.76.0  (1480 MB)";
            bar.Value = 278;
            // A long folder, so the picture shows that the end of the path (the folder being chosen) stays readable.
            where.Text = Core.T("Map: ", "Folder: ") + @"C:\Users\Voorbeeldspeler met een lange naam\AppData\Local\BlueMapQuest";
            var sample = new News { Working = Core.T("De launcher krijgt de nieuwe stijl van de game en werkt zichzelf voortaan bij.", "The launcher gets the game's new style and from now on updates itself.") };
            sample.Updates.Add("0.75  -  11 dec" + Environment.NewLine + Core.T("Alles in stijl 2: de laatste oude tekeningen zijn opnieuw getekend, met warme kleuren en lijnen om alles heen.", "Everything in style 2: the last old drawings were redrawn, with warm colours and outlines around everything."));
            sample.Updates.Add("0.74  -  10 dec" + Environment.NewLine + Core.T("Sneller, met laadschermen. Een nieuw spel start in 4 seconden in plaats van 26.", "Faster, with loading screens. A new game starts in 4 seconds instead of 26."));
            ShowNews(sample); ShowNewer("2.1.0");
            play.Enabled = true;
        }

        void UpdateSelf()
        {
            var outcome = new SelfUpdateOutcome();
            try { Core.CleanUpOldLauncher(Core.UpdatedFrom != null); if (Core.SelfUpdateEnabled) outcome = Core.UpdateLauncher(Core.LauncherSource, false, delegate { return stopping; }); }
            catch (Exception error) { Core.Log("self-update: " + error.GetType().Name + " " + error.Message); outcome = new SelfUpdateOutcome(); }
            Ui(delegate
            {
                if (outcome.Result == SelfUpdateResult.Restarting) { Close(); return; }
                if (outcome.Result == SelfUpdateResult.Fallback) { newerVersion = outcome.Version; ShowNewer(newerVersion); }
                Continue();
            });
        }

        void Continue()
        {
            status.Text = "";
            if (Core.LocationChosen) { ShowWhere(); Begin(); return; }
            // First start: ask where the game should go before anything is downloaded.
            choosing = true; picked = Core.Home; ShowWhere();
            status.Text = Core.T("Waar wil je de game installeren?", "Where do you want to install the game?");
            detail.Text = Core.T("Ongeveer 1,5 GB vrije ruimte nodig. Kies gerust een andere schijf.", "About 1.5 GB of free space needed. Feel free to pick another drive.");
            play.Text = Core.T("Hier installeren", "Install here"); play.Enabled = true;
        }

        // After a self-update the news area starts with one line saying so.
        static string Note() { return Core.UpdatedFrom != null ? Core.UpdatedNote() + Environment.NewLine + Environment.NewLine : ""; }

        void ShowNews(News latest)
        {
            if (latest == null) { if (news.Text.Length == 0) news.Text = Note() + Core.T("Het nieuws wordt opgehaald…", "Fetching the news…"); return; }
            news.Text = Note() + Core.Describe(latest); news.ScrollToTop();
            if (Core.LauncherOutdated(latest)) ShowNewer(latest.Launcher);
            else if (newerVersion == null) { newer.Visible = false; PlaceNews(false); }
        }

        void ShowNewer(string version)
        {
            newer.Visible = true; PlaceNews(true);
            newer.Text = Core.T("Nieuwe launcher " + version + ": klik om hem te downloaden.", "New launcher " + version + ": click to download it.");
        }

        // News never stands in the way of playing: when it cannot be read, the last known news stays.
        void ReadNews()
        {
            try { var latest = Core.FetchNews(); Ui(delegate { ShowNews(latest); }); }
            catch (Exception error)
            {
                Core.Log("news: " + error.GetType().Name + " " + error.Message);
                Ui(delegate { if (news.Text.EndsWith(Core.T("Het nieuws wordt opgehaald…", "Fetching the news…"), StringComparison.Ordinal)) news.Text = Note() + Core.T("Het nieuws is nu niet bereikbaar.", "The news cannot be reached right now."); });
            }
        }

        void Begin() { change.Enabled = false; var worker = new Thread(Work) { IsBackground = true }; worker.Start(); }

        void ShowWhere() { where.Text = Core.T("Map: ", "Folder: ") + (choosing ? Core.LocationFor(picked) : Core.Root); }

        void Browse()
        {
            using (var dialog = new FolderBrowserDialog { Description = Core.T("Kies waar BlueMap Quest moet staan. De game krijgt daar een eigen map.", "Choose where BlueMap Quest should go. The game gets a folder of its own there."), ShowNewFolderButton = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (choosing) { Core.LocationFor(dialog.SelectedPath); picked = dialog.SelectedPath; ShowWhere(); return; }
                    string before = Core.Root;
                    Core.ChooseLocation(dialog.SelectedPath); ShowWhere();
                    if (!string.Equals(before, Core.Root, StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(before, "versions")))
                        MessageBox.Show(this, Core.T("De game wordt nu in de nieuwe map gezet. De oude kopie blijft staan in:\n", "The game now goes into the new folder. The old copy stays in:\n") + before + Core.T("\nDie map mag je zelf weggooien. Je opslag staat ergens anders en blijft bewaard.", "\nYou may delete that folder yourself. Your saves live elsewhere and are kept."), "BlueMap Quest");
                    play.Enabled = false; bar.Value = 0; Begin();
                }
                catch (Exception error) { status.Text = Core.Explain(error); }
            }
        }

        void Ui(Action action) { if (IsDisposed || stopping) return; try { BeginInvoke(action); } catch (InvalidOperationException) { } }

        void Work()
        {
            try { Fetch(); }
            finally { Ui(delegate { change.Enabled = true; }); }
        }

        void Fetch()
        {
            string installed = Core.InstalledVersion();
            Ui(delegate { status.Text = Core.T("Zoeken naar de nieuwste versie…", "Looking for the newest version…"); detail.Text = installed == null ? "" : Core.T("Geïnstalleerd: ", "Installed: ") + installed; play.Enabled = installed != null; });
            try
            {
                var manifest = Core.FetchManifest();
                if (manifest.Version == installed) { Ui(delegate { status.Text = Core.T("Je hebt de nieuwste versie.", "You have the newest version."); bar.Value = 1000; }); return; }
                Ui(delegate { play.Enabled = false; detail.Text = Core.T("Nieuw: ", "New: ") + manifest.Version + "  (" + (manifest.Bytes / 1048576) + " MB)"; });
                Core.Install(manifest, delegate(string step, long done, long all)
                {
                    Ui(delegate { status.Text = step + (all > 0 ? "  " + (done / 1048576) + " / " + (all / 1048576) + " MB" : ""); bar.Value = all > 0 ? (int)Math.Min(1000, done * 1000 / all) : bar.Value; });
                }, delegate { return stopping; });
                Ui(delegate { status.Text = Core.T("Bijgewerkt naar ", "Updated to ") + manifest.Version + "."; detail.Text = ""; bar.Value = 1000; play.Enabled = true; });
            }
            catch (Exception error)
            {
                Core.Log("failed: " + error.GetType().Name + " " + error.Message);
                string have = Core.InstalledVersion();
                Ui(delegate
                {
                    status.Text = Core.Explain(error); play.Enabled = have != null;
                    detail.Text = have != null ? Core.T("Je kunt verder spelen met versie ", "You can keep playing version ") + have + "." : Core.T("Er is nog geen versie geïnstalleerd.", "No version is installed yet.");
                });
            }
        }
    }

    static class NativeMethods
    {
        // The window draws its own pixels at a whole zoom, so Windows must not blur it by stretching.
        [DllImport("user32.dll")]
        internal static extern bool SetProcessDPIAware();
    }

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string manifestFile = null, newsFile = null, choose = null, launcherFile = null, selfPath = null, screenshot = null; bool headless = false, start = true, custom = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--root" && i + 1 < args.Length) { Core.Home = Core.Root = Path.GetFullPath(args[++i]); custom = true; }
                else if (args[i] == "--choose" && i + 1 < args.Length) choose = args[++i];
                else if (args[i] == "--manifest-file" && i + 1 < args.Length) manifestFile = args[++i];
                else if (args[i] == "--news-file" && i + 1 < args.Length) newsFile = args[++i];
                else if (args[i] == "--launcher-manifest-file" && i + 1 < args.Length) launcherFile = args[++i];
                else if (args[i] == "--self-path" && i + 1 < args.Length) selfPath = args[++i];
                else if (args[i] == "--screenshot" && i + 1 < args.Length) screenshot = args[++i];
                else if (args[i] == "--updated-from" && i + 1 < args.Length) Core.UpdatedFrom = args[++i];
                else if (args[i] == "--no-self-update") Core.SelfUpdateEnabled = false;
                else if (args[i] == "--test-fail-restart") Core.FailRestartForTests = true;
                else if (args[i] == "--headless") headless = true;
                else if (args[i] == "--no-start") start = false;
                else if (args[i] == "--dutch") Core.English = false;
                else if (args[i] == "--english") Core.English = true;
            }
            // A manifest from disk is a test feature and may never touch a real installation.
            if (manifestFile != null && !custom) { Console.Error.WriteLine("--manifest-file needs --root"); return 2; }
            if (newsFile != null && !(custom && headless)) { Console.Error.WriteLine("--news-file needs --root and --headless"); return 2; }
            Core.AllowLocalPackage = manifestFile != null;
            // The updater may only replace a copy in a test's own folder, never the running launcher, when a test points it elsewhere.
            if (selfPath != null && !custom) { Console.Error.WriteLine("--self-path needs --root"); return 2; }
            // A test copy lives inside the test's own folder; the player's real launcher can never be named.
            if (selfPath != null && !Path.GetFullPath(selfPath).StartsWith(Core.Root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            { Console.Error.WriteLine("--self-path must be inside --root"); return 2; }
            // A run with its own root never replaces the running launcher and never asks the internet for a newer one.
            if (custom && selfPath == null) Core.SelfUpdateEnabled = false;
            if (selfPath != null && Core.SelfUpdateEnabled && launcherFile == null) { Console.Error.WriteLine("--self-path needs --launcher-manifest-file"); return 2; }
            if (Core.FailRestartForTests && selfPath == null) { Console.Error.WriteLine("--test-fail-restart needs --root and --self-path"); return 2; }
            if (launcherFile != null && (!custom || selfPath == null)) { Console.Error.WriteLine("--launcher-manifest-file needs --root and --self-path"); return 2; }
            Core.AllowLocalLauncher = launcherFile != null;
            // A picture of the window for the tests: made-up state, nothing fetched, installed, replaced or started.
            if (screenshot != null && !custom) { Console.Error.WriteLine("--screenshot needs --root"); return 2; }
            if (screenshot != null)
            {
                try { return LauncherForm.Screenshot(Path.GetFullPath(screenshot)); }
                catch (Exception error) { Console.WriteLine("FAILED: " + error.GetType().Name + " " + error.Message); return 1; }
            }
            Core.Arguments = args;
            if (selfPath != null) { Core.SelfPath = Path.GetFullPath(selfPath); Core.SelfPathForTests = true; }
            if (launcherFile != null) Core.LauncherSource = delegate { return Core.ParseLauncherManifest(File.ReadAllText(launcherFile, Encoding.UTF8)); };
            Core.LoadLocation();
            if (!headless) { NativeMethods.SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new LauncherForm()); return 0; }
            try
            {
                // The launcher brings itself up to date before the game; a failure only means this launcher carries on.
                Core.ConfirmStarted();
                // Without a window the launcher that restarted this one waits for it to finish, so its .old cannot be removed now: the next start does that.
                Core.CleanUpOldLauncher(false);
                if (Core.UpdatedFrom != null) Console.WriteLine("launcher-updated=" + Core.LauncherVersion + " " + Core.UpdatedNote());
                if (Core.SelfUpdateEnabled)
                {
                    var outcome = Core.UpdateLauncher(Core.LauncherSource, true, delegate { return false; });
                    Console.WriteLine("self-update=" + outcome.Result.ToString().ToLowerInvariant() + " launcher=" + Core.LauncherVersion + " newest=" + (outcome.Version.Length > 0 ? outcome.Version : "unknown") + (outcome.Message.Length > 0 ? " " + outcome.Message : ""));
                    if (outcome.Result == SelfUpdateResult.Restarting) { Console.WriteLine("restart=" + Core.SelfPath + " " + outcome.Arguments); return outcome.ExitCode; }
                }
                else Console.WriteLine("self-update=off");
                if (choose != null) Core.ChooseLocation(choose);
                Console.WriteLine("folder=" + Core.Root);
                if (newsFile != null)
                {
                    // Unreadable news is reported and then ignored: the game is still fetched and started.
                    try { var latest = Core.ParseNews(File.ReadAllText(newsFile, Encoding.UTF8)); Console.WriteLine("news=" + latest.Updates.Count + " outdated=" + Core.LauncherOutdated(latest)); Console.WriteLine(Core.Describe(latest)); }
                    catch (LauncherException error) { Console.WriteLine("news=none " + error.Message); }
                }
                var manifest = manifestFile != null ? Core.ParseManifest(File.ReadAllText(manifestFile, Encoding.UTF8)) : Core.FetchManifest();
                string installed = Core.InstalledVersion();
                Console.WriteLine("newest=" + manifest.Version + " installed=" + (installed ?? "none"));
                if (manifest.Version != installed)
                {
                    long last = -1;
                    Core.Install(manifest, delegate(string step, long done, long all) { long tenth = all > 0 ? done * 10 / all : 0; if (tenth != last) { last = tenth; Console.WriteLine(step + " " + done + "/" + all); } }, delegate { return false; });
                    Console.WriteLine("installed=" + Core.InstalledVersion());
                }
                else Console.WriteLine("up to date");
                Console.WriteLine("game=" + Core.GameExe(Core.InstalledVersion()));
                if (start) Core.Start(Core.InstalledVersion());
                return 0;
            }
            catch (Exception error) { Core.Log("failed: " + error.GetType().Name + " " + error.Message); Console.WriteLine("FAILED: " + Core.Explain(error)); Console.WriteLine("installed=" + (Core.InstalledVersion() ?? "none")); return 1; }
        }
    }
}
