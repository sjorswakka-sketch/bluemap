// BlueMap Quest launcher: looks up the newest published version, downloads it when needed, checks it and starts the game.
// It also shows the latest updates and what is being worked on, read from the game's own repository.
// Written for the C# 5 compiler that ships with Windows (.NET Framework 4), so it runs without installing anything.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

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

    public sealed class LauncherException : Exception
    {
        public LauncherException(string message) : base(message) { }
    }

    public static class Core
    {
        public const string LauncherVersion = "1.2.0";
        // The list of what is newest lives in the game's own repository; the launcher trusts nothing else.
        public const string ManifestUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/preview.json";
        // News is plain text for the window only: it never decides what is downloaded or started.
        public const string NewsUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/news.json";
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
            if (!local && (manifest.PackageUrl == null || !manifest.PackageUrl.StartsWith(DownloadPrefix, StringComparison.Ordinal) || !manifest.PackageUrl.EndsWith("/" + manifest.PackageName, StringComparison.Ordinal)))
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

        /// <summary>The launcher does not replace itself; it only tells the player when a newer one exists.</summary>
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

        static void Download(Manifest manifest, string target, Action<long, long> progress, Func<bool> cancelled)
        {
            if (AllowLocalPackage && File.Exists(manifest.PackageUrl)) { File.Copy(manifest.PackageUrl, target, true); progress(manifest.Bytes, manifest.Bytes); return; }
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
                Download(manifest, package, delegate(long done, long all) { progress(T("Downloaden…", "Downloading…"), done, all); }, cancelled);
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
            if (error is WebException) return T("Geen verbinding met GitHub. ", "No connection to GitHub. ") + error.Message;
            if (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException) return T("Bestandsfout: ", "File error: ") + error.Message;
            return error.Message;
        }
    }

    public sealed class LauncherForm : Form
    {
        readonly Label status = new Label(), detail = new Label(), where = new Label();
        readonly ProgressBar bar = new ProgressBar();
        readonly Button play = new Button(), close = new Button(), change = new Button();
        readonly TextBox news = new TextBox();
        readonly LinkLabel newer = new LinkLabel();
        volatile bool stopping;
        bool choosing; string picked;

        public LauncherForm()
        {
            Text = "BlueMap Quest"; ClientSize = new Size(520, 540); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(15, 24, 46); ForeColor = Color.White; Font = new Font("Segoe UI", 10f);
            // Drawings from the game itself, built into the program, with the name on top.
            var title = new PictureBox { Bounds = new Rectangle(0, 0, 520, 140), BackColor = Color.FromArgb(28, 60, 44) };
            var art = typeof(Core).Assembly.GetManifestResourceStream("banner.png");
            if (art != null) title.Image = Image.FromStream(art);
            var titleFont = new Font("Segoe UI", 20f, FontStyle.Bold); var smallFont = new Font("Segoe UI", 8f);
            title.Paint += delegate(object sender, PaintEventArgs e)
            {
                e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                using (var shade = new SolidBrush(Color.FromArgb(190, 8, 16, 30)))
                using (var light = new SolidBrush(Color.White))
                {
                    for (int dx = -2; dx <= 2; dx++) for (int dy = -1; dy <= 3; dy++) e.Graphics.DrawString("BlueMap Quest", titleFont, shade, 16 + dx, 4 + dy);
                    e.Graphics.DrawString("BlueMap Quest", titleFont, light, 16, 4);
                    string version = "launcher " + Core.LauncherVersion; var size = e.Graphics.MeasureString(version, smallFont);
                    e.Graphics.DrawString(version, smallFont, shade, 513 - size.Width, 7); e.Graphics.DrawString(version, smallFont, light, 512 - size.Width, 6);
                }
            };
            status.Bounds = new Rectangle(24, 150, 472, 26); detail.Bounds = new Rectangle(24, 178, 472, 22); detail.ForeColor = Color.FromArgb(173, 199, 219);
            bar.Bounds = new Rectangle(24, 208, 472, 18); bar.Maximum = 1000;
            news.Multiline = true; news.ReadOnly = true; news.BorderStyle = BorderStyle.None; news.ScrollBars = ScrollBars.Vertical; news.TabStop = false;
            news.BackColor = Color.FromArgb(22, 34, 62); news.ForeColor = Color.FromArgb(222, 233, 244); news.Font = new Font("Segoe UI", 9f); news.Bounds = new Rectangle(24, 274, 472, 170);
            newer.Bounds = new Rectangle(24, 450, 472, 22); newer.Visible = false; newer.LinkColor = newer.ActiveLinkColor = newer.VisitedLinkColor = Color.FromArgb(255, 214, 102); newer.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            // The link always opens the game's own page; nothing from the news decides where it goes.
            newer.LinkClicked += delegate { try { Process.Start(Core.HomePage); } catch (Exception error) { Core.Log("page: " + error.Message); } };
            play.Text = Core.T("Spelen", "Play"); play.Bounds = new Rectangle(24, 482, 230, 40); play.Enabled = false; play.FlatStyle = FlatStyle.Flat; play.BackColor = Color.FromArgb(34, 70, 110);
            close.Text = Core.T("Afsluiten", "Quit"); close.Bounds = new Rectangle(266, 482, 230, 40); close.FlatStyle = FlatStyle.Flat; close.BackColor = Color.FromArgb(28, 40, 66);
            where.Bounds = new Rectangle(24, 240, 352, 22); where.ForeColor = Color.FromArgb(173, 199, 219); where.AutoEllipsis = true; where.Font = new Font("Segoe UI", 8.5f);
            change.Text = Core.T("Andere map…", "Other folder…"); change.Bounds = new Rectangle(386, 236, 110, 28); change.FlatStyle = FlatStyle.Flat; change.BackColor = Color.FromArgb(28, 40, 66); change.Font = new Font("Segoe UI", 8.5f);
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
            Controls.AddRange(new Control[] { title, status, detail, bar, where, change, news, newer, play, close });
            Shown += delegate
            {
                ShowNews(Core.CachedNews()); var reader = new Thread(ReadNews) { IsBackground = true }; reader.Start();
                if (Core.LocationChosen) { ShowWhere(); Begin(); return; }
                // First start: ask where the game should go before anything is downloaded.
                choosing = true; picked = Core.Home; ShowWhere();
                status.Text = Core.T("Waar wil je de game installeren?", "Where do you want to install the game?");
                detail.Text = Core.T("Ongeveer 1,5 GB vrije ruimte nodig. Kies gerust een andere schijf.", "About 1.5 GB of free space needed. Feel free to pick another drive.");
                play.Text = Core.T("Hier installeren", "Install here"); play.Enabled = true;
            };
            FormClosing += delegate { stopping = true; };
        }

        void ShowNews(News latest)
        {
            if (latest == null) { if (news.Text.Length == 0) news.Text = Core.T("Het nieuws wordt opgehaald…", "Fetching the news…"); return; }
            news.Text = Core.Describe(latest); news.Select(0, 0);
            newer.Visible = Core.LauncherOutdated(latest);
            newer.Text = Core.T("Er is een nieuwere launcher (" + latest.Launcher + "). Klik hier en download hem opnieuw.", "There is a newer launcher (" + latest.Launcher + "). Click here and download it again.");
        }

        // News never stands in the way of playing: when it cannot be read, the last known news stays.
        void ReadNews()
        {
            try { var latest = Core.FetchNews(); Ui(delegate { ShowNews(latest); }); }
            catch (Exception error)
            {
                Core.Log("news: " + error.GetType().Name + " " + error.Message);
                Ui(delegate { if (news.Text == Core.T("Het nieuws wordt opgehaald…", "Fetching the news…")) news.Text = Core.T("Het nieuws is nu niet bereikbaar.", "The news cannot be reached right now."); });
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

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string manifestFile = null, newsFile = null, choose = null; bool headless = false, start = true, custom = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--root" && i + 1 < args.Length) { Core.Home = Core.Root = Path.GetFullPath(args[++i]); custom = true; }
                else if (args[i] == "--choose" && i + 1 < args.Length) choose = args[++i];
                else if (args[i] == "--manifest-file" && i + 1 < args.Length) manifestFile = args[++i];
                else if (args[i] == "--news-file" && i + 1 < args.Length) newsFile = args[++i];
                else if (args[i] == "--headless") headless = true;
                else if (args[i] == "--no-start") start = false;
                else if (args[i] == "--dutch") Core.English = false;
                else if (args[i] == "--english") Core.English = true;
            }
            // A manifest from disk is a test feature and may never touch a real installation.
            if (manifestFile != null && !custom) { Console.Error.WriteLine("--manifest-file needs --root"); return 2; }
            if (newsFile != null && !(custom && headless)) { Console.Error.WriteLine("--news-file needs --root and --headless"); return 2; }
            Core.AllowLocalPackage = manifestFile != null;
            Core.LoadLocation();
            if (!headless) { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new LauncherForm()); return 0; }
            try
            {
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
            catch (Exception error) { Console.WriteLine("FAILED: " + Core.Explain(error)); Console.WriteLine("installed=" + (Core.InstalledVersion() ?? "none")); return 1; }
        }
    }
}
