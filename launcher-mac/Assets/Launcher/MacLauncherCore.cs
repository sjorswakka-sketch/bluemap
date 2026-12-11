// BlueMap Quest launcher for macOS: the rules, without anything from Unity.
// It looks up the newest published Mac version, downloads it when needed, checks it, unpacks it and starts the game; it also
// replaces itself with a newer launcher. The same rules as the Windows launcher (launcher/BlueMapLauncher.cs), ported to a Mac:
// the game is an .app, files get their exec bits back after unpacking, and the launcher swaps itself with a small shell script.
// Written for C# 5 so the Windows C# compiler (.NET Framework 4) can build a test host from this file (tools/build_mac_launcher.py);
// Unity (Mono) compiles the very same file into the launcher app.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BlueMapMacLauncher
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
        public string Version = "", Message = "", Arguments = "", Script = "";
    }

    public sealed class LauncherException : Exception
    {
        public LauncherException(string message) : base(message) { }
    }

    public sealed class ShellRun
    {
        public int ExitCode;
        public string Output = "", Errors = "";
    }

    /// <summary>What the command line asked for (the test switches included).</summary>
    public sealed class Options
    {
        public string ManifestFile, NewsFile, Choose, LauncherFile, SelfPath, Report, Screenshot;
        public bool Headless, Start = true, Custom;
    }

    /// <summary>A small, strict JSON reader: objects, arrays, strings, numbers (long or double), true, false, null. Anything else is refused.</summary>
    public static class Json
    {
        const int MaximumDepth = 32;

        public static object Parse(string text)
        {
            if (text == null) throw new FormatException("no text");
            int at = 0;
            if (text.Length > 0 && text[0] == '﻿') at = 1;
            object value = Value(text, ref at, 0);
            Space(text, ref at);
            if (at != text.Length) throw new FormatException("text after the end");
            return value;
        }

        static void Space(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++; }

        static void Expect(string s, ref int i, char c)
        {
            Space(s, ref i);
            if (i >= s.Length || s[i] != c) throw new FormatException("expected " + c);
            i++;
        }

        static bool Word(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false;
            i += word.Length; return true;
        }

        static object Value(string s, ref int i, int depth)
        {
            if (depth > MaximumDepth) throw new FormatException("too deep");
            Space(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end");
            char c = s[i];
            if (c == '{')
            {
                i++;
                var map = new Dictionary<string, object>(StringComparer.Ordinal);
                Space(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return map; }
                while (true)
                {
                    Space(s, ref i);
                    if (i >= s.Length || s[i] != '"') throw new FormatException("expected a key");
                    string key = Text(s, ref i);
                    Expect(s, ref i, ':');
                    object item = Value(s, ref i, depth + 1);
                    if (map.ContainsKey(key)) throw new FormatException("duplicate key");
                    map[key] = item;
                    Space(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, '}');
                    return map;
                }
            }
            if (c == '[')
            {
                i++;
                var list = new List<object>();
                Space(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return list; }
                while (true)
                {
                    list.Add(Value(s, ref i, depth + 1));
                    Space(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, ']');
                    return list;
                }
            }
            if (c == '"') return Text(s, ref i);
            if (Word(s, ref i, "true")) return true;
            if (Word(s, ref i, "false")) return false;
            if (Word(s, ref i, "null")) return null;
            return Number(s, ref i);
        }

        static string Text(string s, ref int i)
        {
            i++; // the opening quote
            var text = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("unterminated text");
                char c = s[i++];
                if (c == '"') return text.ToString();
                if (c < ' ') throw new FormatException("control character in text");
                if (c != '\\') { text.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("unterminated escape");
                char e = s[i++];
                switch (e)
                {
                    case '"': text.Append('"'); break;
                    case '\\': text.Append('\\'); break;
                    case '/': text.Append('/'); break;
                    case 'b': text.Append('\b'); break;
                    case 'f': text.Append('\f'); break;
                    case 'n': text.Append('\n'); break;
                    case 'r': text.Append('\r'); break;
                    case 't': text.Append('\t'); break;
                    case 'u':
                        int code;
                        if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code)) throw new FormatException("bad \\u escape");
                        text.Append((char)code); i += 4; break;
                    default: throw new FormatException("bad escape");
                }
            }
        }

        static object Number(string s, ref int i)
        {
            int start = i;
            if (i < s.Length && s[i] == '-') i++;
            if (i >= s.Length || !char.IsDigit(s[i]) || s[i] > '9') throw new FormatException("not a value");
            if (s[i] == '0') i++; else while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            bool whole = true;
            if (i < s.Length && s[i] == '.')
            {
                whole = false; i++;
                if (i >= s.Length || s[i] < '0' || s[i] > '9') throw new FormatException("bad number");
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                whole = false; i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                if (i >= s.Length || s[i] < '0' || s[i] > '9') throw new FormatException("bad number");
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            }
            string text = s.Substring(start, i - start);
            long number;
            if (whole && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number)) return number;
            return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }

    public static class Core
    {
        public const string LauncherVersion = "1.0.0";
        // The list of what is newest lives in the game's own repository; the launcher trusts nothing else. The Mac has its own list.
        public const string ManifestUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/preview-mac.json";
        // News is plain text for the window only: it never decides what is downloaded or started. Windows and Mac share it.
        public const string NewsUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/news.json";
        // Which Mac launcher is newest, read from the same branch; it can only point at this repository's own release downloads.
        public const string LauncherManifestUrl = "https://raw.githubusercontent.com/sjorswakka-sketch/bluemap/claude/affectionate-mendel-vc1idx/migration/launcher-mac.json";
        public const string LauncherPackageName = "BlueMapLauncher-Mac.zip", LauncherAppName = "BlueMapLauncher.app", BundleId = "nl.bluemap.launcher";
        public const string LauncherReleasePrefix = "launcher-mac-v";
        public const string GamePackageSuffix = "-macOS-universal.zip", GameReleasePrefix = "unity-phase";
        public const long MaximumLauncherBytes = 300L * 1024 * 1024;
        public const string HomePage = "https://github.com/sjorswakka-sketch/bluemap#readme";
        public const int MaximumUpdates = 8, MaximumNewsText = 400;
        public const string DownloadPrefix = "https://github.com/sjorswakka-sketch/bluemap/releases/download/";
        public const long MaximumPackageBytes = 600L * 1024 * 1024, MaximumUnpackedBytes = 4L * 1024 * 1024 * 1024;
        public const int MaximumEntries = 40000;
        public const string FolderName = "BlueMapQuest", Marker = "bluemap-quest-folder.txt";
        // The game's .app inside a version folder (the release build is BlueMapQuest.app; older probe builds BlueMapUnityProbe.app).
        static readonly string[] GameApps = { "BlueMapQuest.app", "BlueMapUnityProbe.app" };

        /// <summary>True on the Mac (and any system with /bin/sh); false on the Windows test host, which only prints shell scripts.</summary>
        public static readonly bool OnUnix = Path.DirectorySeparatorChar == '/';
        // Home holds the launcher's own notes (log, chosen folder, news). Root is where the game is installed; the player may pick another folder.
        public static string Home = DefaultHome();
        public static string Root = Home;
        public static bool AllowLocalPackage; // tests only, and only together with their own root
        public static bool AllowLocalLauncher; // tests only, together with their own root and --self-path
        // The .app that replaces itself. The window sets it from where Unity runs; tests point it at a copy in their own folder (--self-path).
        public static string SelfPath;
        public static bool SelfPathForTests, SelfUpdateEnabled = true;
        // Shell scripts are printed instead of run: always on a system without /bin/sh (the Windows test host).
        public static bool PrintShell = !OnUnix;
        public static string UpdatedFrom; // set by --updated-from: this run was started by the launcher it replaced
        public static string[] Arguments = new string[0];
        public static Func<Manifest> LauncherSource = FetchLauncherManifest;
        public static bool English = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "nl";
        // Headless output (the test host's console, or a --report file).
        public static TextWriter Output = TextWriter.Null;

        static string DefaultHome()
        {
            string home = Environment.GetEnvironmentVariable("HOME");
            if (string.IsNullOrEmpty(home)) home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            return Path.Combine(Path.Combine(Path.Combine(home ?? "", "Library"), "Application Support"), FolderName);
        }

        public static string T(string dutch, string english) { return English ? english : dutch; }
        static string Versions { get { return Path.Combine(Root, "versions"); } }
        static string CurrentFile { get { return Path.Combine(Root, "current.txt"); } }
        static string NewsCache { get { return Path.Combine(Home, "news.json"); } }
        static string LocationFile { get { return Path.Combine(Home, "location.txt"); } }
        /// <summary>False on a first start: the player is then asked where the game should go.</summary>
        public static bool LocationChosen { get { return File.Exists(LocationFile) || InstalledVersion() != null; } }

        public static void Say(string line)
        {
            lock (typeof(Core)) { try { Output.WriteLine(line); Output.Flush(); } catch (IOException) { } catch (ObjectDisposedException) { } }
        }

        // ------------------------------------------------------------------ the command line and its test switches

        /// <summary>
        /// Read the command line. The test switches can never touch a real installation: each needs a root of its own, a copy to
        /// replace must sit inside that root, and on a system without /bin/sh (the Windows test host) nothing runs without --root.
        /// Returns null, after saying why, when the switches do not fit together (exit code 2).
        /// </summary>
        public static Options Configure(string[] args, TextWriter errors)
        {
            var o = new Options();
            args = args ?? new string[0];
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--root" && i + 1 < args.Length) { Home = Root = Path.GetFullPath(args[++i]); o.Custom = true; }
                else if (args[i] == "--choose" && i + 1 < args.Length) o.Choose = args[++i];
                else if (args[i] == "--manifest-file" && i + 1 < args.Length) o.ManifestFile = args[++i];
                else if (args[i] == "--news-file" && i + 1 < args.Length) o.NewsFile = args[++i];
                else if (args[i] == "--launcher-manifest-file" && i + 1 < args.Length) o.LauncherFile = args[++i];
                else if (args[i] == "--self-path" && i + 1 < args.Length) o.SelfPath = args[++i];
                else if (args[i] == "--report" && i + 1 < args.Length) o.Report = args[++i];
                else if (args[i] == "--screenshot" && i + 1 < args.Length) o.Screenshot = args[++i];
                else if (args[i] == "--updated-from" && i + 1 < args.Length) UpdatedFrom = args[++i];
                else if (args[i] == "--no-self-update") SelfUpdateEnabled = false;
                else if (args[i] == "--headless") o.Headless = true;
                else if (args[i] == "--no-start") o.Start = false;
                else if (args[i] == "--dutch") English = false;
                else if (args[i] == "--english") English = true;
            }
            // Without /bin/sh (the Windows test host or a Windows smoke build) only a test's own root may be used.
            if (!OnUnix && !o.Custom) return Refuse(errors, "on this system the launcher only runs with --root (test use)");
            // A manifest from disk is a test feature and may never touch a real installation.
            if (o.ManifestFile != null && !o.Custom) return Refuse(errors, "--manifest-file needs --root");
            if (o.NewsFile != null && !(o.Custom && o.Headless)) return Refuse(errors, "--news-file needs --root and --headless");
            if (o.Report != null && !(o.Custom && o.Headless)) return Refuse(errors, "--report needs --root and --headless");
            // A picture of the window for the tests: made-up state, nothing fetched, installed, replaced or started.
            if (o.Screenshot != null && !o.Custom) return Refuse(errors, "--screenshot needs --root");
            if (o.Screenshot != null) SelfUpdateEnabled = false;
            // The updater may only replace a copy in a test's own folder, never the running launcher, when a test points it elsewhere.
            if (o.SelfPath != null && !o.Custom) return Refuse(errors, "--self-path needs --root");
            if (o.SelfPath != null && !Inside(Path.GetFullPath(o.SelfPath), Root)) return Refuse(errors, "--self-path must be inside --root");
            // A run with its own root never replaces the running launcher and never asks the internet for a newer one.
            if (o.Custom && o.SelfPath == null) SelfUpdateEnabled = false;
            if (o.SelfPath != null && SelfUpdateEnabled && o.LauncherFile == null) return Refuse(errors, "--self-path needs --launcher-manifest-file");
            if (o.LauncherFile != null && (!o.Custom || o.SelfPath == null)) return Refuse(errors, "--launcher-manifest-file needs --root and --self-path");
            AllowLocalPackage = o.ManifestFile != null;
            AllowLocalLauncher = o.LauncherFile != null;
            Arguments = args;
            if (o.SelfPath != null) { SelfPath = Path.GetFullPath(o.SelfPath).TrimEnd(Path.DirectorySeparatorChar); SelfPathForTests = true; }
            if (o.LauncherFile != null) { string file = o.LauncherFile; LauncherSource = delegate { return ParseLauncherManifest(File.ReadAllText(file, Encoding.UTF8)); }; }
            LoadLocation();
            return o;
        }

        static Options Refuse(TextWriter errors, string why)
        {
            if (errors != null) { errors.WriteLine(why); errors.Flush(); }
            return null;
        }

        static bool Inside(string path, string root)
        {
            string folder = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return path.StartsWith(folder, OnUnix ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------------ where the game goes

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
            string full = Path.GetFullPath(picked), trimmed = full.TrimEnd(Path.DirectorySeparatorChar);
            if (trimmed.Length == 0) trimmed = full; // the top of the disk: "/"
            if (trimmed.EndsWith(":", StringComparison.Ordinal)) trimmed += Path.DirectorySeparatorChar;
            return string.Equals(Path.GetFileName(trimmed), FolderName, StringComparison.OrdinalIgnoreCase) ? trimmed : Path.Combine(trimmed, FolderName);
        }

        // What the launcher itself writes into Home before the player has chosen a folder (log, news, notes, an unfinished download).
        static readonly string[] OwnFiles = { "launcher.log", "news.json", "location.txt", "launcher-update.txt", "download.part" };

        static bool SameFolder(string a, string b)
        {
            char sep = Path.DirectorySeparatorChar;
            return string.Equals(Path.GetFullPath(a).TrimEnd(sep), Path.GetFullPath(b).TrimEnd(sep), OnUnix ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
        }

        static bool OnlyOwnFiles(string folder)
        {
            foreach (string entry in Directory.GetFileSystemEntries(folder))
                if (!File.Exists(entry) || Array.IndexOf(OwnFiles, Path.GetFileName(entry)) < 0) return false;
            return true;
        }

        /// <summary>
        /// Remember where the game is installed. A folder that already holds something else is refused, because updates clean up inside it.
        /// The launcher's own folder (the default, which already holds its log and news) and a folder with only its notes count as its own.
        /// </summary>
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
                bool ours = SameFolder(target, Home) || File.Exists(Path.Combine(target, "current.txt")) || File.Exists(Path.Combine(target, Marker))
                    || (Directory.Exists(target) && OnlyOwnFiles(target));
                if (Directory.Exists(target) && !ours && Directory.GetFileSystemEntries(target).Length > 0)
                    throw new LauncherException(T("Daar staat al een map BlueMapQuest met andere bestanden. Kies een andere plek.", "A BlueMapQuest folder with other files is already there. Choose another place."));
                Directory.CreateDirectory(target); File.WriteAllText(Path.Combine(target, Marker), "BlueMap Quest", new UTF8Encoding(false));
                Directory.CreateDirectory(Home); File.WriteAllText(LocationFile, target, new UTF8Encoding(false));
            }
            catch (IOException error) { throw new LauncherException(T("In die map kan niet geschreven worden: ", "Cannot write in that folder: ") + error.Message); }
            // On a Mac this is also what the privacy rules give for Documents, Desktop, Downloads, iCloud Drive or an external drive.
            catch (UnauthorizedAccessException) { throw new LauncherException(DeniedFolder()); }
            Root = target; Log("location " + target);
        }

        public static string DeniedFolder()
        {
            return T("De launcher mag niet in die map schrijven (rechten of de privacy-instellingen van de Mac). Kies de standaardmap of /Users/Shared.",
                     "The launcher may not write in that folder (permissions or the Mac's privacy settings). Choose the default folder or /Users/Shared.");
        }

        /// <summary>The Mac's own folder chooser (osascript); null when the player cancels.</summary>
        public static string PickFolder(string prompt)
        {
            string apple = "POSIX path of (choose folder with prompt \"" + prompt.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\")";
            ShellRun run = Shell("choose-folder", "/usr/bin/osascript -e 'activate' -e " + ShellQuote(apple) + "\n");
            if (PrintShell || run.ExitCode != 0) return null;
            string chosen = run.Output.Trim('\r', '\n');
            return chosen.Length > 0 && Path.IsPathRooted(chosen) ? chosen : null;
        }

        public static void Log(string line)
        {
            try { Directory.CreateDirectory(Home); File.AppendAllText(Path.Combine(Home, "launcher.log"), DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture) + " " + line + Environment.NewLine, new UTF8Encoding(false)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ------------------------------------------------------------------ the lists: version list, launcher list, news

        static bool Hex64(string text)
        {
            if (text == null || text.Length != 64) return false;
            foreach (char c in text) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        public static bool SafeName(string text, int limit)
        {
            if (string.IsNullOrEmpty(text) || text.Length > limit) return false;
            foreach (char c in text) if (!(char.IsLetterOrDigit(c) && c < 128) && c != '.' && c != '-' && c != '_') return false;
            return text != "." && text != ".." && !text.StartsWith(".", StringComparison.Ordinal);
        }

        static readonly Regex ReleaseUrl = new Regex("^" + Regex.Escape(DownloadPrefix) + "([A-Za-z0-9._-]+)/([A-Za-z0-9._-]+)\\z");

        /// <summary>
        /// True only for a download of this repository's own releases, judged on the text as written: exactly one release name and one
        /// file name, no "." or ".." parts, no "\\" or "%", and nothing Uri would rewrite (it turns "a/../b" into "b").
        /// </summary>
        public static bool ReleaseDownload(string url, string fileName)
        {
            if (url == null) return false;
            var match = ReleaseUrl.Match(url);
            if (!match.Success || !SafeName(match.Groups[1].Value, 120) || match.Groups[2].Value != fileName) return false;
            Uri parsed;
            return Uri.TryCreate(url, UriKind.Absolute, out parsed) && parsed.AbsoluteUri == url;
        }

        static Dictionary<string, object> Read(string json, string unreadable, string empty)
        {
            object parsed;
            try { parsed = Json.Parse(json); }
            catch (FormatException) { throw new LauncherException(unreadable); }
            catch (OverflowException) { throw new LauncherException(unreadable); }
            var data = parsed as Dictionary<string, object>;
            if (data == null) throw new LauncherException(empty);
            return data;
        }

        static string Text(Dictionary<string, object> data, string key) { object value; return data.TryGetValue(key, out value) ? value as string : null; }

        static bool Whole(Dictionary<string, object> data, string key, out long number)
        {
            object value; number = 0;
            if (!data.TryGetValue(key, out value) || !(value is long)) return false;
            number = (long)value; return true;
        }

        public static Manifest ParseManifest(string json)
        {
            var data = Read(json, T("De versielijst is onleesbaar.", "The version list is unreadable."), T("De versielijst is leeg.", "The version list is empty."));
            long schema, bytes;
            if (!Whole(data, "schemaVersion", out schema) || schema != 1) throw new LauncherException(T("Deze launcher kent de versielijst niet; haal een nieuwere launcher op.", "This launcher does not know the version list; get a newer launcher."));
            var manifest = new Manifest { Version = Text(data, "previewVersion"), PackageName = Text(data, "packageName"), PackageUrl = Text(data, "packageUrl"), Sha256 = Text(data, "packageSha256") };
            string tag = Text(data, "releaseTag");
            if (!Whole(data, "packageBytes", out bytes)) throw new LauncherException(T("De versielijst mist de grootte.", "The version list misses the size."));
            manifest.Bytes = bytes;
            // The Mac list may only name the Mac package: a Windows zip is never unpacked here.
            if (!SafeName(manifest.Version, 40) || !SafeName(manifest.PackageName, 120) || !manifest.PackageName.EndsWith(GamePackageSuffix, StringComparison.Ordinal))
                throw new LauncherException(T("De versielijst bevat een ongeldige naam.", "The version list holds an invalid name."));
            if (!Hex64(manifest.Sha256) || manifest.Bytes <= 0 || manifest.Bytes > MaximumPackageBytes)
                throw new LauncherException(T("De versielijst bevat een ongeldige controlesom of grootte.", "The version list holds an invalid checksum or size."));
            bool local = AllowLocalPackage && manifest.PackageUrl != null && File.Exists(manifest.PackageUrl);
            // The address must be exactly the package of the game release the list names (unity-phase...), as tools/mac_release.py checks too.
            bool named = SafeName(tag, 120) && tag.StartsWith(GameReleasePrefix, StringComparison.Ordinal) && manifest.PackageUrl == DownloadPrefix + tag + "/" + manifest.PackageName;
            if (!local && (!named || !ReleaseDownload(manifest.PackageUrl, manifest.PackageName)))
                throw new LauncherException(T("De versielijst wijst niet naar de downloads van BlueMap Quest.", "The version list does not point at the BlueMap Quest downloads."));
            return manifest;
        }

        static HttpWebRequest Request(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "BlueMapLauncher-Mac/" + LauncherVersion; request.Timeout = 30000; request.ReadWriteTimeout = 60000; request.AllowAutoRedirect = true;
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

        public static Manifest FetchManifest()
        {
            string text;
            try { text = FetchText(ManifestUrl, 200000, T("De versielijst is te groot.", "The version list is too large.")); }
            catch (WebException error)
            {
                // Before the first Mac release the list is simply not there yet; that is not a broken connection.
                var response = error.Response as HttpWebResponse;
                if (response != null && response.StatusCode == HttpStatusCode.NotFound)
                    throw new LauncherException(T("Er is nog geen Mac-versie gepubliceerd. Probeer het later opnieuw.", "No Mac version has been published yet. Try again later."));
                throw;
            }
            return ParseManifest(text);
        }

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

        /// <summary>
        /// News is shown as plain text only; anything that does not fit is left out instead of trusted. The news is shared with Windows:
        /// "launcherVersion" names the Windows launcher, so the Mac launcher reads its own "macLauncherVersion" (and ignores the other).
        /// </summary>
        public static News ParseNews(string json)
        {
            string unknown = T("Deze launcher kent het nieuws niet.", "This launcher does not know the news.");
            var data = Read(json, T("Het nieuws is onleesbaar.", "The news is unreadable."), unknown);
            long schema; object value;
            if (!Whole(data, "schemaVersion", out schema) || schema != 1) throw new LauncherException(unknown);
            var news = new News();
            if (data.TryGetValue("working", out value)) news.Working = Pick(value);
            if (data.TryGetValue("macLauncherVersion", out value)) { string wanted = Plain(value, 20); if (SafeName(wanted, 20)) news.Launcher = wanted; }
            if (data.TryGetValue("updates", out value) && value is IEnumerable && !(value is string))
                foreach (object item in (IEnumerable)value)
                {
                    var entry = item as Dictionary<string, object>; if (entry == null || news.Updates.Count >= MaximumUpdates) continue;
                    object version, date, words; entry.TryGetValue("version", out version); entry.TryGetValue("date", out date); entry.TryGetValue("text", out words);
                    string head = Plain(version, 20), day = Plain(date, 20), text = Pick(words);
                    if (head.Length == 0 || text.Length == 0) continue;
                    news.Updates.Add(head + (day.Length > 0 ? "  -  " + day : "") + "\n" + text);
                }
            return news;
        }

        /// <summary>Fallback for when the launcher cannot replace itself: the news names the newest Mac launcher.</summary>
        public static bool LauncherOutdated(News news)
        {
            return news != null && IsNewer(news.Launcher, LauncherVersion);
        }

        public static string Describe(News news)
        {
            var text = new StringBuilder();
            if (news == null) return "";
            if (news.Working.Length > 0) text.Append(T("NU BEZIG", "WORKING ON NOW")).Append('\n').Append(news.Working).Append("\n\n");
            if (news.Updates.Count > 0) text.Append(T("LAATSTE UPDATES", "LATEST UPDATES")).Append('\n');
            foreach (string update in news.Updates) text.Append(update).Append("\n\n");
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

        /// <summary>The Mac launcher list: same strict rules as the version list; it may only name BlueMapLauncher-Mac.zip of its own release.</summary>
        public static Manifest ParseLauncherManifest(string json)
        {
            var data = Read(json, T("De launcherlijst is onleesbaar.", "The launcher list is unreadable."), T("De launcherlijst is leeg.", "The launcher list is empty."));
            long schema, bytes; Version parsed;
            if (!Whole(data, "schemaVersion", out schema) || schema != 1) throw new LauncherException(T("Deze launcher kent de launcherlijst niet.", "This launcher does not know the launcher list."));
            var manifest = new Manifest { Version = Text(data, "launcherVersion"), PackageName = Text(data, "packageName"), PackageUrl = Text(data, "packageUrl"), Sha256 = Text(data, "packageSha256") };
            if (!Whole(data, "packageBytes", out bytes)) throw new LauncherException(T("De launcherlijst mist de grootte.", "The launcher list misses the size."));
            manifest.Bytes = bytes;
            if (!SafeName(manifest.Version, 20) || !Version.TryParse(manifest.Version, out parsed) || manifest.PackageName != LauncherPackageName)
                throw new LauncherException(T("De launcherlijst bevat een ongeldige naam.", "The launcher list holds an invalid name."));
            if (!Hex64(manifest.Sha256) || manifest.Bytes <= 0 || manifest.Bytes > MaximumLauncherBytes)
                throw new LauncherException(T("De launcherlijst bevat een ongeldige controlesom of grootte.", "The launcher list holds an invalid checksum or size."));
            bool local = AllowLocalLauncher && manifest.PackageUrl != null && File.Exists(manifest.PackageUrl);
            // The address is not taken from the list: it must be exactly the release of the announced version.
            if (!local && (manifest.PackageUrl != LauncherDownload(manifest.Version) || !ReleaseDownload(manifest.PackageUrl, LauncherPackageName)))
                throw new LauncherException(T("De launcherlijst wijst niet naar de downloads van BlueMap Quest.", "The launcher list does not point at the BlueMap Quest downloads."));
            return manifest;
        }

        public static string LauncherDownload(string version) { return DownloadPrefix + LauncherReleasePrefix + version + "/" + LauncherPackageName; }

        public static Manifest FetchLauncherManifest() { return ParseLauncherManifest(FetchText(LauncherManifestUrl, 20000, T("De launcherlijst is te groot.", "The launcher list is too large."))); }

        static Version Normal(Version version) { return new Version(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0)); }

        public static bool IsNewer(string candidate, string than)
        {
            Version a, b;
            return !string.IsNullOrEmpty(candidate) && Version.TryParse(candidate, out a) && Version.TryParse(than, out b) && Normal(a) > Normal(b);
        }

        static bool SameVersion(string a, string b)
        {
            Version x, y;
            return Version.TryParse(a ?? "", out x) && Version.TryParse(b ?? "", out y) && Normal(x) == Normal(y);
        }

        public static string UpdatedNote() { return T("Launcher bijgewerkt naar ", "Launcher updated to ") + LauncherVersion + "."; }

        // ------------------------------------------------------------------ the shell (exec bits, quarantine, starting, swapping)

        /// <summary>Quote one word for /bin/sh: inside single quotes nothing is special, and a single quote itself becomes '\''.</summary>
        public static string ShellQuote(string word)
        {
            return "'" + (word ?? "").Replace("'", "'\\''") + "'";
        }

        /// <summary>
        /// Run a small /bin/sh script and wait for it. Every path goes into the script quoted, never onto a command line, so a folder
        /// with spaces or quotes is safe. Where there is no /bin/sh (the Windows test host) the script is printed instead.
        /// </summary>
        public static ShellRun Shell(string purpose, string script)
        {
            if (PrintShell) { Say("shell " + purpose + ":\n" + script.TrimEnd() + "\nshell-end"); return new ShellRun(); }
            string file = ScriptFile(script);
            try
            {
                var info = new ProcessStartInfo("/bin/sh", file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
                using (var process = Process.Start(info))
                {
                    var errors = new StringBuilder();
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) lock (errors) errors.AppendLine(e.Data); };
                    process.BeginErrorReadLine();
                    string output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit();
                    var run = new ShellRun { ExitCode = process.ExitCode, Output = output };
                    lock (errors) run.Errors = errors.ToString();
                    if (run.ExitCode != 0) Log("shell " + purpose + " exit " + run.ExitCode + " " + run.Errors.Trim());
                    return run;
                }
            }
            finally
            {
                try { File.Delete(file); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>Start a script that keeps running after this launcher has quit (the swap); it removes itself at the end.</summary>
        static void ShellDetached(string script)
        {
            string file = ScriptFile(script);
            Process.Start(new ProcessStartInfo("/bin/sh", file) { UseShellExecute = false, CreateNoWindow = true });
        }

        // The script file itself goes to a folder whose name needs no quoting on the command line (/bin/sh <file>).
        static string ScriptFile(string script)
        {
            string folder = Path.GetTempPath();
            foreach (char c in folder) if (!(char.IsLetterOrDigit(c) && c < 128) && c != '/' && c != '.' && c != '_' && c != '-') { folder = "/tmp"; break; }
            string file = Path.Combine(folder, "bluemap-launcher-" + Guid.NewGuid().ToString("N") + ".sh");
            File.WriteAllText(file, script, new UTF8Encoding(false));
            return file;
        }

        // ------------------------------------------------------------------ downloading and unpacking

        static string Sha256Of(string path)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static void Download(Manifest manifest, string target, Action<long, long> progress, Func<bool> cancelled, bool allowLocal)
        {
            if (allowLocal && File.Exists(manifest.PackageUrl))
            {
                // Tests only: a package from disk, still held to the announced size.
                if (new FileInfo(manifest.PackageUrl).Length > manifest.Bytes) throw new LauncherException(T("De download is groter dan aangekondigd.", "The download is larger than announced."));
                File.Copy(manifest.PackageUrl, target, true); progress(manifest.Bytes, manifest.Bytes); return;
            }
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

        /// <summary>What unpacking found that the file system has to be told afterwards: which files run, and which entries are links.</summary>
        sealed class Unpacked
        {
            public readonly List<string> Executables = new List<string>();
            public readonly List<KeyValuePair<string, string>> Links = new List<KeyValuePair<string, string>>();
            public readonly List<string> Entries = new List<string>();
            public bool KnowsModes;
        }

        // ZipArchiveEntry.ExternalAttributes holds the Unix mode in its top 16 bits. Read by name: not every runtime has it.
        static readonly PropertyInfo ExternalAttributes = typeof(ZipArchiveEntry).GetProperty("ExternalAttributes");

        static int UnixMode(ZipArchiveEntry entry)
        {
            if (ExternalAttributes == null) return 0;
            try { return (int)(((uint)(int)ExternalAttributes.GetValue(entry, null) >> 16) & 0xFFFF); }
            catch (Exception) { return 0; }
        }

        static string Unsafe() { return T("Het pakket bevat een onveilig pad.", "The package holds an unsafe path."); }

        /// <summary>
        /// Unpack a zip into an empty folder. Nothing may land outside it: no "..", no absolute paths, no link that points out.
        /// A single top folder is dropped (like on Windows), unless that folder is the .app itself.
        /// </summary>
        static Unpacked Extract(string package, string target)
        {
            string root = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var found = new Unpacked();
            using (var stream = File.OpenRead(package))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                if (archive.Entries.Count > MaximumEntries) throw new LauncherException(T("Het pakket bevat te veel bestanden.", "The package holds too many files."));
                long total = 0;
                string top = null; bool single = archive.Entries.Count > 0;
                foreach (var entry in archive.Entries)
                {
                    if (entry.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal)) continue;
                    int slash = entry.FullName.IndexOf('/');
                    if (slash <= 0) { single = false; break; }
                    string first = entry.FullName.Substring(0, slash + 1);
                    if (top == null) top = first; else if (top != first) { single = false; break; }
                }
                if (top == null || top.EndsWith(".app/", StringComparison.OrdinalIgnoreCase)) single = false;
                var buffer = new byte[81920];
                foreach (var entry in archive.Entries)
                {
                    // Finder's resource-fork copies are not part of the game.
                    if (entry.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal)) continue;
                    string inner = single ? entry.FullName.Substring(top.Length) : entry.FullName;
                    if (inner.Length == 0) continue;
                    if (inner.IndexOf('\\') >= 0 || inner.IndexOf(':') >= 0 || inner.IndexOf('\0') >= 0) throw new LauncherException(Unsafe());
                    string name = inner.Replace('/', Path.DirectorySeparatorChar);
                    string full = Path.GetFullPath(Path.Combine(root, name));
                    // Nothing may land outside the version's own folder.
                    if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(name)) throw new LauncherException(Unsafe());
                    found.Entries.Add(full.TrimEnd(Path.DirectorySeparatorChar));
                    if (name.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) { Directory.CreateDirectory(full); continue; }
                    int mode = UnixMode(entry);
                    if (mode != 0) found.KnowsModes = true;
                    if ((mode & 0xF000) == 0xA000)
                    {
                        // A link: its text is where it points. Only relative links that stay inside the folder are made (after unpacking).
                        if (entry.Length > 1024) throw new LauncherException(Unsafe());
                        string link;
                        using (var reader = new StreamReader(entry.Open(), new UTF8Encoding(false))) link = reader.ReadToEnd();
                        if (link.Length == 0 || link.StartsWith("/", StringComparison.Ordinal) || link.IndexOf('\\') >= 0 || link.IndexOf(':') >= 0 || link.IndexOf('\0') >= 0) throw new LauncherException(Unsafe());
                        string points = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(full), link.Replace('/', Path.DirectorySeparatorChar)));
                        if (!(points + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new LauncherException(Unsafe());
                        found.Links.Add(new KeyValuePair<string, string>(full, link));
                        Directory.CreateDirectory(Path.GetDirectoryName(full));
                        continue;
                    }
                    if ((mode & 0xF000) == 0x4000) { Directory.CreateDirectory(full); continue; }
                    if ((mode & 0xF000) != 0 && (mode & 0xF000) != 0x8000) throw new LauncherException(Unsafe()); // devices, pipes and the like
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    long written = 0;
                    using (var source = entry.Open())
                    using (var file = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        int read;
                        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            written += read; total += read;
                            if (total > MaximumUnpackedBytes || written > entry.Length) throw new LauncherException(T("Het pakket is uitgepakt te groot.", "The package is too large when unpacked."));
                            file.Write(buffer, 0, read);
                        }
                    }
                    if ((mode & 0x49) != 0) found.Executables.Add(full); // any x bit (0111)
                }
            }
            // A link may not stand where a real file or folder was unpacked (a later ln would then write into that folder).
            foreach (var link in found.Links)
                if (File.Exists(link.Key) || Directory.Exists(link.Key)) throw new LauncherException(Unsafe());
            CheckLinks(found, root);
            return found;
        }

        static List<string> Parts(string relative)
        {
            var parts = new List<string>();
            foreach (string part in relative.Split(new[] { '/', Path.DirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)) parts.Add(part);
            return parts;
        }

        // Folders are compared without case: a Mac disk usually ignores it, so "A/l" and "a/l" are the same place there.
        static string Key(List<string> parts, int count) { return string.Join("/", parts.GetRange(0, count).ToArray()).ToLowerInvariant(); }

        /// <summary>
        /// Links are checked as the Mac will follow them, not only as written: (1) nothing in the zip lies below a link, so every
        /// link and file is made in a real folder; (2) each link is followed through the other links of the zip (at most 40 steps)
        /// and must end inside the folder, never on the folder itself, the link's own folder or a folder above it ("." or ".." links).
        /// </summary>
        static void CheckLinks(Unpacked found, string root)
        {
            if (found.Links.Count == 0) return;
            var links = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var link in found.Links)
            {
                List<string> parts = Parts(link.Key.Substring(root.Length));
                string key = Key(parts, parts.Count);
                if (links.ContainsKey(key)) throw new LauncherException(Unsafe());
                links[key] = link.Value;
            }
            foreach (string entry in found.Entries)
            {
                if (entry.Length <= root.Length) continue;
                List<string> parts = Parts(entry.Substring(root.Length));
                for (int count = 1; count < parts.Count; count++) if (links.ContainsKey(Key(parts, count))) throw new LauncherException(Unsafe());
            }
            foreach (var link in found.Links)
            {
                List<string> place = Parts(link.Key.Substring(root.Length));
                List<string> folder = place.GetRange(0, place.Count - 1);
                List<string> at = new List<string>(folder);
                var todo = new List<string>(Parts(link.Value));
                int hops = 0;
                while (todo.Count > 0)
                {
                    string part = todo[0]; todo.RemoveAt(0);
                    if (part == ".") continue;
                    if (part == "..") { if (at.Count == 0) throw new LauncherException(Unsafe()); at.RemoveAt(at.Count - 1); continue; }
                    at.Add(part);
                    string through;
                    if (!links.TryGetValue(Key(at, at.Count), out through)) continue;
                    // Another link of the zip: the Mac goes on from where that one points.
                    if (++hops > 40) throw new LauncherException(Unsafe());
                    at.RemoveAt(at.Count - 1);
                    todo.InsertRange(0, Parts(through));
                }
                // The end may not be the folder itself, nor the link's own folder or any folder above it.
                bool above = at.Count <= folder.Count;
                for (int i = 0; above && i < at.Count; i++) if (!string.Equals(at[i], folder[i], StringComparison.OrdinalIgnoreCase)) above = false;
                if (at.Count == 0 || above) throw new LauncherException(Unsafe());
            }
        }

        static void AddBatch(StringBuilder script, string command, List<string> paths)
        {
            for (int i = 0; i < paths.Count; i += 40)
            {
                script.Append(command);
                for (int j = i; j < Math.Min(paths.Count, i + 40); j++) script.Append(' ').Append(ShellQuote(paths[j]));
                script.Append(" || fail=1\n");
            }
        }

        static IEnumerable<string> AppsIn(string folder)
        {
            var apps = new List<string>();
            foreach (string child in Directory.GetDirectories(folder))
            {
                if (child.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) apps.Add(child);
                else foreach (string nested in Directory.GetDirectories(child)) if (nested.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) apps.Add(nested);
            }
            return apps;
        }

        /// <summary>
        /// Make the unpacked files runnable on the Mac: a zip keeps no exec bits for .NET, so they are set again (everything in
        /// Contents/MacOS, and every file the zip marked executable; without marks also every .dylib), links are made, and any
        /// quarantine flag is removed. The launcher's own downloads get no quarantine flag; removing it is a safety net.
        /// </summary>
        static void Prepare(Unpacked found, string folder, string what)
        {
            var script = new StringBuilder("#!/bin/sh\n# BlueMap Quest launcher: make the unpacked " + what + " runnable.\nfail=0\n");
            foreach (string app in AppsIn(folder))
            {
                string programs = Path.Combine(Path.Combine(app, "Contents"), "MacOS");
                if (Directory.Exists(programs)) script.Append("/bin/chmod -R u+x,go+rx ").Append(ShellQuote(programs)).Append(" || fail=1\n");
            }
            AddBatch(script, "/bin/chmod +x", found.Executables);
            if (!found.KnowsModes) script.Append("/usr/bin/find ").Append(ShellQuote(folder)).Append(" -type f -name '*.dylib' -exec /bin/chmod +x {} + || fail=1\n");
            foreach (var link in found.Links)
                script.Append("/bin/ln -s ").Append(ShellQuote(link.Value)).Append(' ').Append(ShellQuote(link.Key)).Append(" || fail=1\n");
            // -s: a link itself is cleaned, never what it points at.
            script.Append("/usr/bin/xattr -d -r -s com.apple.quarantine ").Append(ShellQuote(folder)).Append(" 2>/dev/null || true\n");
            script.Append("exit $fail\n");
            Log("prepare " + what + ": " + found.Executables.Count + " marked executable, " + found.Links.Count + " links, modes " + (found.KnowsModes ? "from zip" : "unknown"));
            if (Shell("prepare-" + what, script.ToString()).ExitCode != 0)
                throw new LauncherException(T("De bestanden konden niet klaargezet worden.", "The files could not be prepared."));
        }

        static void DeleteFolder(string path)
        {
            try
            {
                if (!Directory.Exists(path) && !File.Exists(path)) return;
                // On the Mac rm removes a link itself, never what it points at.
                if (OnUnix && !PrintShell) { Shell("remove", "/bin/rm -rf " + ShellQuote(path) + "\n"); return; }
                if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ------------------------------------------------------------------ installing and starting the game

        public static string InstalledVersion()
        {
            try
            {
                if (!File.Exists(CurrentFile)) return null;
                string version = File.ReadAllText(CurrentFile, Encoding.UTF8).Trim();
                return SafeName(version, 40) && GameApp(version) != null ? version : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        static bool IsApp(string app)
        {
            string contents = Path.Combine(app, "Contents");
            return Directory.Exists(Path.Combine(contents, "MacOS")) && File.Exists(Path.Combine(contents, "Info.plist"));
        }

        static string FindGame(string folder)
        {
            if (!Directory.Exists(folder)) return null;
            foreach (string name in GameApps)
            {
                string direct = Path.Combine(folder, name); if (IsApp(direct)) return direct;
                foreach (string child in Directory.GetDirectories(folder)) { string nested = Path.Combine(child, name); if (IsApp(nested)) return nested; }
            }
            return null;
        }

        /// <summary>The game's .app inside an installed version, or null when that version is not complete.</summary>
        public static string GameApp(string version) { return FindGame(Path.Combine(Versions, version)); }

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
                DeleteFolder(staging); Directory.CreateDirectory(staging);
                var found = Extract(package, staging);
                if (FindGame(staging) == null) throw new LauncherException(T("Het pakket bevat de game niet.", "The package does not hold the game."));
                Prepare(found, staging, "game");
                DeleteFolder(target); Directory.Move(staging, target);
                if (GameApp(manifest.Version) == null) { DeleteFolder(target); throw new LauncherException(T("Het pakket bevat de game niet.", "The package does not hold the game.")); }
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
                try { if (File.Exists(package)) File.Delete(package); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                DeleteFolder(staging);
            }
        }

        /// <summary>Start the game with the Mac's own open (a new instance), so it runs as a normal app.</summary>
        public static bool Start(string version)
        {
            string app = version == null ? null : GameApp(version);
            if (app == null) return false;
            if (Shell("start", "/usr/bin/open -n " + ShellQuote(app) + "\n").ExitCode != 0) return false;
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

        // ------------------------------------------------------------------ replacing the launcher itself

        static string FailedFile { get { return Path.Combine(Home, "launcher-update.txt"); } }

        /// <summary>Started straight from Downloads, the Mac runs the app from a read-only copy (App Translocation).</summary>
        public static bool Translocated
        {
            get
            {
                string sep = Path.DirectorySeparatorChar.ToString();
                return !string.IsNullOrEmpty(SelfPath) && SelfPath.IndexOf(sep + "AppTranslocation" + sep, StringComparison.Ordinal) >= 0;
            }
        }

        public static string TranslocatedNote()
        {
            return T("Start de launcher vanuit de map Apps (Programma's), dan kan hij zichzelf bijwerken.", "Start the launcher from the Applications folder, so it can update itself.");
        }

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

        static void ForgetFailure()
        {
            try { if (File.Exists(FailedFile)) File.Delete(FailedFile); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // An update in progress keeps a note in its folder; a folder without a fresh note is a leftover.
        static bool Busy(string stage)
        {
            try
            {
                string note = Path.Combine(stage, "busy.txt");
                return File.Exists(note) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(note)).TotalMinutes < 10;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>
        /// Remove what an earlier update left next to the launcher: the replaced app (.old), its start note (.ok) and an unfinished
        /// download (.new). Right after a swap the swap script still needs them, so a launcher started by an update leaves them alone.
        /// </summary>
        public static void CleanUpOldLauncher()
        {
            if (string.IsNullOrEmpty(SelfPath) || UpdatedFrom != null) return;
            string old = SelfPath + ".old", stage = SelfPath + ".new", ok = SelfPath + ".ok";
            try
            {
                if (Directory.Exists(old) || File.Exists(old)) DeleteFolder(old);
                if (File.Exists(ok)) File.Delete(ok);
                if (Directory.Exists(stage) && !Busy(stage)) DeleteFolder(stage);
            }
            catch (IOException) { Log("old launcher stays until the next start"); }
            catch (UnauthorizedAccessException) { Log("old launcher stays until the next start"); }
        }

        /// <summary>A launcher started by an update says it is up (.ok next to the app), so the swap script knows it did not crash.</summary>
        public static void ConfirmStarted()
        {
            if (UpdatedFrom == null || string.IsNullOrEmpty(SelfPath)) return;
            try { File.WriteAllText(SelfPath + ".ok", LauncherVersion, new UTF8Encoding(false)); ForgetFailure(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>The same arguments as this run, plus which version was replaced (that also stops a second update in the new run).</summary>
        public static List<string> RestartArguments()
        {
            var line = new List<string>();
            for (int i = 0; i < Arguments.Length; i++)
            {
                if (Arguments[i] == "--updated-from") { i++; continue; }
                if (Arguments[i].StartsWith("-psn_", StringComparison.Ordinal)) continue; // added by old macOS versions when started from Finder
                line.Add(Arguments[i]);
            }
            line.Add("--updated-from"); line.Add(LauncherVersion);
            return line;
        }

        static readonly Regex PlistString = new Regex("<key>([A-Za-z]+)</key>\\s*<string>([^<]{0,200})</string>");

        /// <summary>The downloaded app is the launcher that was announced: its Info.plist names our bundle id and that version, and its program is there.</summary>
        static bool AnnouncedLauncher(string app, string version)
        {
            string plist = Path.Combine(Path.Combine(app, "Contents"), "Info.plist");
            if (!File.Exists(plist) || new FileInfo(plist).Length > 1024 * 1024) return false;
            var keys = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match match in PlistString.Matches(File.ReadAllText(plist, Encoding.UTF8))) keys[match.Groups[1].Value] = match.Groups[2].Value.Trim();
            string id, shown, program;
            if (!keys.TryGetValue("CFBundleIdentifier", out id) || id != BundleId) return false;
            if (!keys.TryGetValue("CFBundleShortVersionString", out shown) || !SameVersion(shown, version)) return false;
            if (!keys.TryGetValue("CFBundleExecutable", out program) || !SafeName(program, 80)) return false;
            return File.Exists(Path.Combine(Path.Combine(Path.Combine(app, "Contents"), "MacOS"), program));
        }

        /// <summary>
        /// The script that swaps the launcher after this one has quit. It waits for this process to end, moves the running app to .old and
        /// the new one into its place, and starts it. If a move fails the old app goes back; if the new launcher does not say it is up
        /// (.ok) and is not running, the old app goes back too and is started again. The player is never left without a launcher.
        /// </summary>
        public static string SwapScript(string self, string fresh, string stage, int processId, List<string> arguments)
        {
            string old = self + ".old", ok = self + ".ok", log = Path.Combine(Home, "launcher.log");
            var restart = new StringBuilder();
            foreach (string word in arguments) restart.Append(' ').Append(ShellQuote(word));
            var s = new StringBuilder();
            s.Append("#!/bin/sh\n");
            s.Append("# BlueMap Quest launcher " + LauncherVersion + ": swap in the new launcher once this one has quit.\n");
            s.Append("trap '' HUP\n");
            s.Append("pid=" + processId.ToString(CultureInfo.InvariantCulture) + "\n");
            s.Append("app=" + ShellQuote(self) + "\n");
            s.Append("new=" + ShellQuote(fresh) + "\n");
            s.Append("stage=" + ShellQuote(stage) + "\n");
            s.Append("old=" + ShellQuote(old) + "\n");
            s.Append("ok=" + ShellQuote(ok) + "\n");
            s.Append("log=" + ShellQuote(log) + "\n");
            s.Append("note() { printf '%s swap: %s\\n' \"$(/bin/date -u '+%Y-%m-%d %H:%M:%SZ')\" \"$1\" >> \"$log\" 2>/dev/null; }\n");
            s.Append("n=0\n");
            s.Append("while /bin/kill -0 \"$pid\" 2>/dev/null; do\n");
            s.Append("  n=$((n+1))\n");
            s.Append("  if [ \"$n\" -gt 600 ]; then note 'the old launcher did not quit; the update waits for the next start'; /bin/rm -rf \"$stage\"; /bin/rm -f \"$0\"; exit 1; fi\n");
            s.Append("  /bin/sleep 0.1\n");
            s.Append("done\n");
            s.Append("/bin/rm -rf \"$old\" \"$ok\"\n");
            s.Append("if ! /bin/mv \"$app\" \"$old\"; then\n");
            s.Append("  note 'cannot move the old launcher; it stays'\n");
            s.Append("  /bin/rm -rf \"$stage\"; /usr/bin/open -n \"$app\"; /bin/rm -f \"$0\"; exit 1\n");
            s.Append("fi\n");
            s.Append("if ! /bin/mv \"$new\" \"$app\"; then\n");
            s.Append("  note 'cannot move the new launcher in; the old one goes back'\n");
            s.Append("  /bin/rm -rf \"$app\"; /bin/mv \"$old\" \"$app\"\n");
            s.Append("  /bin/rm -rf \"$stage\"; /usr/bin/open -n \"$app\"; /bin/rm -f \"$0\"; exit 1\n");
            s.Append("fi\n");
            s.Append("/bin/rm -rf \"$stage\"\n");
            s.Append("/usr/bin/open -n \"$app\" --args" + restart + "\n");
            s.Append("n=0\n");
            s.Append("while [ ! -f \"$ok\" ] && [ \"$n\" -lt 300 ]; do n=$((n+1)); /bin/sleep 0.1; done\n");
            s.Append("if [ ! -f \"$ok\" ]; then\n");
            s.Append("  running=$(/bin/ps -axo command= 2>/dev/null)\n");
            s.Append("  case \"$running\" in\n");
            s.Append("    *\"$app/Contents/MacOS/\"*) note 'the new launcher is slow to start but running' ;;\n");
            s.Append("    *) note 'the new launcher did not start; the old one goes back'\n");
            s.Append("       /bin/rm -rf \"$app\"; /bin/mv \"$old\" \"$app\"; /usr/bin/open -n \"$app\"; /bin/rm -f \"$0\"; exit 1 ;;\n");
            s.Append("  esac\n");
            s.Append("fi\n");
            s.Append("/bin/rm -rf \"$old\" \"$ok\"\n");
            s.Append("note 'done'\n");
            s.Append("/bin/rm -f \"$0\"\n");
            s.Append("exit 0\n");
            return s.ToString();
        }

        /// <summary>
        /// Replace this launcher with a newer one: download next to it, check size and SHA256, unpack it, check that it is that launcher
        /// version, then hand over to the swap script and quit (Result Restarting). Any failure leaves this launcher as it is.
        /// </summary>
        public static SelfUpdateOutcome UpdateLauncher(Func<Manifest> source, Func<bool> cancelled)
        {
            var outcome = new SelfUpdateOutcome();
            // Loop guard: a launcher that was just started by an update never updates again in that run.
            if (UpdatedFrom != null) { outcome.Result = SelfUpdateResult.Skipped; outcome.Message = "updated from " + UpdatedFrom; return outcome; }
            Manifest manifest;
            try { manifest = source(); }
            catch (Exception error) { Log("launcher list: " + error.GetType().Name + " " + error.Message); outcome.Message = Explain(error); return outcome; }
            outcome.Version = manifest.Version;
            if (!IsNewer(manifest.Version, LauncherVersion)) return outcome;
            string self = SelfPath;
            outcome.Result = SelfUpdateResult.Fallback;
            if (string.IsNullOrEmpty(self) || !self.EndsWith(".app", StringComparison.OrdinalIgnoreCase) || !Directory.Exists(self)) { outcome.Message = "own program not found"; Log("self-update: " + outcome.Message); return outcome; }
            // An app started straight from Downloads runs from a read-only copy (App Translocation); it cannot replace itself there.
            if (Translocated)
            {
                outcome.Message = T("Zet de launcher eerst in de map Apps (Programma's) en start hem daar opnieuw.", "Move the launcher into the Applications folder first and start it from there.");
                Log("self-update: running translocated"); return outcome;
            }
            string attempt = manifest.Version + " " + manifest.Sha256 + " " + manifest.Bytes.ToString(CultureInfo.InvariantCulture);
            if (FailedRecently(attempt))
            {
                outcome.Message = T("Deze nieuwe launcher lukte eerder vandaag niet; morgen opnieuw.", "This new launcher failed earlier today; trying again tomorrow.");
                Log("self-update: " + manifest.Version + " failed earlier today"); return outcome;
            }
            string stage = self + ".new";
            if (Busy(stage)) { outcome.Message = T("Een andere launcher werkt zichzelf al bij.", "Another launcher is already updating itself."); return outcome; }
            // A folder this player may not write in keeps the old way: a link to download it by hand.
            try
            {
                DeleteFolder(stage);
                Directory.CreateDirectory(stage);
                File.WriteAllText(Path.Combine(stage, "busy.txt"), Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture), new UTF8Encoding(false));
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                outcome.Message = T("De map van de launcher is niet beschrijfbaar; download hem zelf.", "The launcher's folder is not writable; download it yourself.");
                Log("self-update: cannot write " + error.Message);
                DeleteFolder(stage);
                return outcome;
            }
            bool handedOver = false;
            try
            {
                Log("self-update " + LauncherVersion + " -> " + manifest.Version);
                string package = Path.Combine(stage, "download.zip"), unpacked = Path.Combine(stage, "unpacked");
                Download(manifest, package, delegate(long done, long all) { }, cancelled, AllowLocalLauncher);
                if (new FileInfo(package).Length != manifest.Bytes || Sha256Of(package) != manifest.Sha256)
                    throw new LauncherException(T("De nieuwe launcher klopt niet met de controlesom en is weggegooid.", "The new launcher does not match its checksum and was discarded."));
                Directory.CreateDirectory(unpacked);
                var found = Extract(package, unpacked);
                File.Delete(package);
                string fresh = Path.Combine(unpacked, LauncherAppName);
                // Exactly one thing at the top, the launcher app, with our bundle id and the announced version.
                if (Directory.GetFileSystemEntries(unpacked).Length != 1 || !IsApp(fresh) || !AnnouncedLauncher(fresh, manifest.Version))
                    throw new LauncherException(T("De download is niet de aangekondigde launcher en is weggegooid.", "The download is not the announced launcher and was discarded."));
                Prepare(found, unpacked, "launcher");
                if (cancelled()) throw new LauncherException(T("Gestopt.", "Stopped."));
                List<string> restart = RestartArguments();
                outcome.Arguments = string.Join(" ", restart.ToArray());
                outcome.Script = SwapScript(self, fresh, stage, Process.GetCurrentProcess().Id, restart);
                // Until the new launcher says it is up, this attempt counts as failed: one that crashes on start is not fetched again today.
                RememberFailure(attempt);
                if (SelfPathForTests) Say("swap-script:\n" + outcome.Script.TrimEnd() + "\nswap-script-end");
                else ShellDetached(outcome.Script);
                handedOver = true;
                outcome.Result = SelfUpdateResult.Restarting; Log("self-update handed over to the swap, restarting " + manifest.Version);
            }
            catch (Exception error)
            {
                Log("self-update failed: " + error.GetType().Name + " " + error.Message);
                outcome.Message = Explain(error);
                if (!cancelled()) RememberFailure(attempt);
            }
            finally
            {
                if (!handedOver) DeleteFolder(stage);
            }
            return outcome;
        }

        // ------------------------------------------------------------------ without a window (tests, and the smoke test of a build)

        /// <summary>The whole launcher without a window: update itself, fetch and install the game, start it. Exit code 0, or 1 on failure.</summary>
        public static int Headless(Options options)
        {
            try
            {
                // Started by an update: tell the swap script this one is up, before anything else can fail.
                ConfirmStarted();
                CleanUpOldLauncher();
                if (UpdatedFrom != null) Say("launcher-updated=" + LauncherVersion + " " + UpdatedNote());
                if (SelfUpdateEnabled)
                {
                    var outcome = UpdateLauncher(LauncherSource, delegate { return false; });
                    Say("self-update=" + outcome.Result.ToString().ToLowerInvariant() + " launcher=" + LauncherVersion + " newest=" + (outcome.Version.Length > 0 ? outcome.Version : "unknown") + (outcome.Message.Length > 0 ? " " + outcome.Message : ""));
                    if (outcome.Result == SelfUpdateResult.Restarting) { Say("restart=" + SelfPath + " " + outcome.Arguments); return 0; }
                }
                else Say("self-update=off");
                if (options.Choose != null) ChooseLocation(options.Choose);
                Say("folder=" + Root);
                if (options.NewsFile != null)
                {
                    // Unreadable news is reported and then ignored: the game is still fetched and started.
                    try { var latest = ParseNews(File.ReadAllText(options.NewsFile, Encoding.UTF8)); Say("news=" + latest.Updates.Count + " outdated=" + LauncherOutdated(latest)); Say(Describe(latest)); }
                    catch (LauncherException error) { Say("news=none " + error.Message); }
                }
                var manifest = options.ManifestFile != null ? ParseManifest(File.ReadAllText(options.ManifestFile, Encoding.UTF8)) : FetchManifest();
                string installed = InstalledVersion();
                Say("newest=" + manifest.Version + " installed=" + (installed ?? "none"));
                if (manifest.Version != installed)
                {
                    long last = -1;
                    Install(manifest, delegate(string step, long done, long all) { long tenth = all > 0 ? done * 10 / all : 0; if (tenth != last) { last = tenth; Say(step + " " + done + "/" + all); } }, delegate { return false; });
                    Say("installed=" + InstalledVersion());
                }
                else Say("up to date");
                Say("game=" + GameApp(InstalledVersion()));
                if (options.Start) Start(InstalledVersion());
                return 0;
            }
            catch (Exception error) { Log("failed: " + error.GetType().Name + " " + error.Message); Say("FAILED: " + Explain(error)); Say("installed=" + (InstalledVersion() ?? "none")); return 1; }
        }
    }
}
