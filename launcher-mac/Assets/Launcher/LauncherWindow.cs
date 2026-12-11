// The Mac launcher's window: the same layout, texts and flow as the Windows launcher 2.0 (launcher/BlueMapLauncher.cs), drawn with
// Unity's immediate GUI in the game's style. All real work (self-update, news, download, unpack) runs on background threads in
// MacLauncherCore.cs; results come back to the main thread through a queue that Update() empties.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;

namespace BlueMapMacLauncher
{
    public sealed class LauncherWindow : MonoBehaviour
    {
        // The window in game pixels; each is drawn as Pixel.Zoom screen pixels (2 by default).
        public const int ArtWidth = 334, ArtHeight = 340;

        // Set by the build (Assets/Editor/BuildMacLauncher.cs) from Assets/Launcher/Art.
        public TextAsset UiJson, FontJson;
        public Texture2D UiSheet, FontBody, FontSmall, BannerArt;

        enum Look { Paper, Link }

        sealed class Button
        {
            public RectInt Rect;
            public string Text = "";
            public bool Enabled = true, Visible = true, Main;
            public Look Look;
            public Action Click;
        }

        sealed class Row { public string Text = ""; public PixelFace Face; public Color Ink; public int Height; }

        readonly Button play = new Button { Rect = new RectInt(15, 305, 190, 20), Main = true, Enabled = false };
        readonly Button close = new Button { Rect = new RectInt(215, 305, 104, 20) };
        readonly Button change = new Button { Rect = new RectInt(227, 161, 92, 18) };
        readonly Button newer = new Button { Rect = new RectInt(15, 281, 304, 18), Look = Look.Link, Visible = false };
        Button pressed;

        string status = "", detail = "", where = "", newsText = "";
        int bar; // 0..1000
        readonly List<Row> rows = new List<Row>();
        int first, builtFor = -1;
        float wheel;
        RectInt newsRect = new RectInt(15, 185, 304, 114);
        const int PadLeft = 6, PadTop = 5, PadBottom = 7, Rail = 6;
        static readonly Regex VersionLine = new Regex(@"^[0-9]+\.[0-9]+(\.[0-9]+)?( |$)");

        readonly List<Action> pending = new List<Action>();
        volatile bool stopping;
        bool loaded, choosing, picking;
        string picked, newerVersion, note = "";
        Options options;

        // ------------------------------------------------------------------ start

        void Start()
        {
            string[] all = Environment.GetCommandLineArgs();
            string[] args = new string[Math.Max(0, all.Length - 1)];
            Array.Copy(all, 1, args, 0, args.Length);
            // Unity's Mono often reports no culture at all; Unity itself reads the Mac's language. --dutch / --english still win.
            if (Application.systemLanguage == SystemLanguage.Dutch) Core.English = false;
            var errors = new StringWriter();
            options = Core.Configure(args, errors);
            if (options == null) { Debug.LogError("BlueMap launcher: " + errors); Application.Quit(2); return; }
            if (options.Headless) { RunHeadless(); return; }
            // The .app that is running: Application.dataPath is <app>/Contents on a Mac. Tests name a copy with --self-path instead;
            // a test with its own root and no copy leaves the real launcher and what lies next to it alone.
            if (!Core.SelfPathForTests && !options.Custom)
            {
                string app = Path.GetDirectoryName(Application.dataPath.TrimEnd('/'));
                Core.SelfPath = app != null && app.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? app : null;
            }
            Application.targetFrameRate = 30; QualitySettings.vSyncCount = 0;
            // Two screen points per game pixel. On a Retina Mac a point is two (or more) real pixels, and the window is drawn in
            // real pixels (Retina support is on), so the pixel art stays sharp at four pixels per game pixel.
            int scale = BackingScale();
            Screen.SetResolution(ArtWidth * 2 * scale, ArtHeight * 2 * scale, FullScreenMode.Windowed);
            Pixel.Load(UiJson, UiSheet, FontJson, FontBody, FontSmall, BannerArt);
            loaded = true;
            change.Text = Core.T("Andere map…", "Other folder…");
            play.Text = Core.T("Spelen", "Play");
            close.Text = Core.T("Afsluiten", "Quit");
            // The link always opens the game's own page; nothing from the news decides where it goes.
            newer.Click = delegate { Application.OpenURL(Core.HomePage); };
            change.Click = Browse;
            close.Click = Quit;
            play.Click = Play;
            if (options.Screenshot != null) { Pretend(); StartCoroutine(Screenshot(options.Screenshot)); return; }
            // Started straight from Downloads: say so at once, not only when a newer launcher is waiting.
            if (Core.Translocated) note = Core.TranslocatedNote();
            // Started by an update: tell the swap script that this one is up, before anything else can fail.
            Core.ConfirmStarted();
            ShowNews(Core.CachedNews());
            new Thread(ReadNews) { IsBackground = true }.Start();
            // The launcher first brings itself up to date; only then is the game looked at.
            status = Core.T("Launcher controleren…", "Checking the launcher…");
            new Thread(UpdateSelf) { IsBackground = true }.Start();
        }

        /// <summary>
        /// How many real pixels one screen point has: 2 on a Retina screen, else 1. Unity reports the screen's density; a Retina
        /// panel is far above 140 dots per inch (or reports 144 = 2 x 72), an ordinary screen below it. Unknown counts as 1.
        /// </summary>
        static int BackingScale()
        {
            if (Application.platform != RuntimePlatform.OSXPlayer) return 1;
            float dpi = Screen.dpi;
            return dpi >= 140f ? 2 : 1;
        }

        void RunHeadless()
        {
            TextWriter report = null;
            var log = new StringWriter();
            int code;
            try
            {
                if (options.Report != null) report = new StreamWriter(options.Report, false, new UTF8Encoding(false));
                Core.Output = report ?? (TextWriter)log;
                code = Core.Headless(options);
            }
            catch (Exception error) { Debug.LogError(error); code = 1; }
            finally { if (report != null) report.Dispose(); }
            if (log.GetStringBuilder().Length > 0) Debug.Log(log.ToString());
            Application.Quit(code);
        }

        void OnApplicationQuit() { stopping = true; }

        void Quit() { stopping = true; Application.Quit(); }

        // ------------------------------------------------------------------ the main thread

        void Ui(Action action) { if (stopping) return; lock (pending) pending.Add(action); }

        void Update()
        {
            Action[] now;
            lock (pending) { now = pending.ToArray(); pending.Clear(); }
            foreach (Action action in now)
            {
                try { action(); }
                catch (Exception error) { Core.Log("window: " + error.GetType().Name + " " + error.Message); }
            }
        }

        // ------------------------------------------------------------------ the flow (as the Windows launcher)

        void UpdateSelf()
        {
            var outcome = new SelfUpdateOutcome();
            try { Core.CleanUpOldLauncher(); if (Core.SelfUpdateEnabled) outcome = Core.UpdateLauncher(Core.LauncherSource, delegate { return stopping; }); }
            catch (Exception error) { Core.Log("self-update: " + error.GetType().Name + " " + error.Message); outcome = new SelfUpdateOutcome(); }
            Ui(delegate
            {
                if (outcome.Result == SelfUpdateResult.Restarting)
                {
                    // The swap script waits for this launcher to quit, then puts the new one in place and starts it.
                    if (!Core.SelfPathForTests) { Quit(); return; }
                    Core.Log("test: the swap script was printed, nothing was swapped");
                }
                if (outcome.Result == SelfUpdateResult.Fallback)
                {
                    newerVersion = outcome.Version; ShowNewer(newerVersion);
                    if (outcome.Message.Length > 0) { note = outcome.Message; ShowNews(null); }
                }
                Continue();
            });
        }

        void Continue()
        {
            status = "";
            if (Core.LocationChosen) { ShowWhere(); Begin(); return; }
            // First start: ask where the game should go before anything is downloaded.
            choosing = true; picked = Core.Home; ShowWhere();
            status = Core.T("Waar wil je de game installeren?", "Where do you want to install the game?");
            detail = Core.T("Ongeveer 1,5 GB vrije ruimte nodig. Kies gerust een andere schijf.", "About 1.5 GB of free space needed. Feel free to pick another drive.");
            play.Text = Core.T("Hier installeren", "Install here"); play.Enabled = true;
        }

        void Play()
        {
            try
            {
                if (choosing) { Core.ChooseLocation(picked); choosing = false; play.Text = Core.T("Spelen", "Play"); play.Enabled = false; ShowWhere(); Begin(); }
                else if (Core.Start(Core.InstalledVersion())) Quit();
            }
            catch (Exception error) { status = Core.Explain(error); }
        }

        // After a self-update (or a note about it) the news area starts with one line saying so.
        string Note()
        {
            var text = new StringBuilder();
            if (Core.UpdatedFrom != null) text.Append(Core.UpdatedNote()).Append("\n\n");
            if (note.Length > 0) text.Append(note).Append("\n\n");
            return text.ToString();
        }

        News lastNews;

        void ShowNews(News latest)
        {
            if (latest != null) lastNews = latest;
            if (lastNews == null)
            {
                string waiting = Core.T("Het nieuws wordt opgehaald…", "Fetching the news…");
                if (newsText.Length == 0 || newsText.EndsWith(waiting, StringComparison.Ordinal)) SetNews(Note() + waiting);
                return;
            }
            SetNews(Note() + Core.Describe(lastNews)); first = 0;
            if (Core.LauncherOutdated(lastNews)) ShowNewer(lastNews.Launcher);
            else if (newerVersion == null) { newer.Visible = false; PlaceNews(false); }
        }

        void ShowNewer(string version)
        {
            newer.Visible = true; PlaceNews(true);
            newer.Text = Core.T("Nieuwe launcher " + version + ": klik om hem te downloaden.", "New launcher " + version + ": click to download it.");
        }

        // The news grows into the place of the link while there is no newer launcher to point at.
        void PlaceNews(bool link) { newsRect = new RectInt(15, 185, 304, link ? 92 : 114); builtFor = -1; }

        // News never stands in the way of playing: when it cannot be read, the last known news stays.
        void ReadNews()
        {
            try { var latest = Core.FetchNews(); Ui(delegate { ShowNews(latest); }); }
            catch (Exception error)
            {
                Core.Log("news: " + error.GetType().Name + " " + error.Message);
                Ui(delegate { if (newsText.EndsWith(Core.T("Het nieuws wordt opgehaald…", "Fetching the news…"), StringComparison.Ordinal)) SetNews(Note() + Core.T("Het nieuws is nu niet bereikbaar.", "The news cannot be reached right now.")); });
            }
        }

        void Begin() { change.Enabled = false; new Thread(Work) { IsBackground = true }.Start(); }

        void ShowWhere() { where = Core.T("Map: ", "Folder: ") + (choosing ? Core.LocationFor(picked) : Core.Root); }

        /// <summary>The Mac's own folder chooser (osascript), on a background thread so the window keeps drawing.</summary>
        void Browse()
        {
            if (picking) return;
            picking = true; change.Enabled = false;
            string prompt = Core.T("Kies waar BlueMap Quest moet staan. De game krijgt daar een eigen map.", "Choose where BlueMap Quest should go. The game gets a folder of its own there.");
            new Thread(delegate()
            {
                string folder = null;
                try { folder = Core.PickFolder(prompt); }
                catch (Exception error) { Core.Log("folder chooser: " + error.GetType().Name + " " + error.Message); }
                Ui(delegate { picking = false; change.Enabled = true; if (folder != null) Picked(folder); });
            }) { IsBackground = true }.Start();
        }

        void Picked(string folder)
        {
            try
            {
                if (choosing) { Core.LocationFor(folder); picked = folder; ShowWhere(); return; }
                string before = Core.Root;
                Core.ChooseLocation(folder); ShowWhere();
                if (!string.Equals(before, Core.Root, StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(before, "versions")))
                {
                    note = Core.T("De game wordt nu in de nieuwe map gezet. De oude kopie blijft staan in: ", "The game now goes into the new folder. The old copy stays in: ") + before
                        + Core.T(". Die map mag je zelf weggooien. Je opslag staat ergens anders en blijft bewaard.", ". You may delete that folder yourself. Your saves live elsewhere and are kept.");
                    ShowNews(null);
                }
                play.Enabled = false; bar = 0; Begin();
            }
            catch (Exception error) { status = Core.Explain(error); }
        }

        void Work()
        {
            try { Fetch(); }
            finally { Ui(delegate { change.Enabled = true; }); }
        }

        void Fetch()
        {
            string installed = Core.InstalledVersion();
            Ui(delegate { status = Core.T("Zoeken naar de nieuwste versie…", "Looking for the newest version…"); detail = installed == null ? "" : Core.T("Geïnstalleerd: ", "Installed: ") + installed; play.Enabled = installed != null; });
            try
            {
                var manifest = Core.FetchManifest();
                if (manifest.Version == installed) { Ui(delegate { status = Core.T("Je hebt de nieuwste versie.", "You have the newest version."); bar = 1000; }); return; }
                Ui(delegate { play.Enabled = false; detail = Core.T("Nieuw: ", "New: ") + manifest.Version + "  (" + (manifest.Bytes / 1048576) + " MB)"; });
                Core.Install(manifest, delegate(string step, long done, long all)
                {
                    Ui(delegate { status = step + (all > 0 ? "  " + (done / 1048576) + " / " + (all / 1048576) + " MB" : ""); if (all > 0) bar = (int)Math.Min(1000, done * 1000 / all); });
                }, delegate { return stopping; });
                Ui(delegate { status = Core.T("Bijgewerkt naar ", "Updated to ") + manifest.Version + "."; detail = ""; bar = 1000; play.Enabled = true; });
            }
            catch (Exception error)
            {
                Core.Log("failed: " + error.GetType().Name + " " + error.Message);
                string have = Core.InstalledVersion();
                Ui(delegate
                {
                    status = Core.Explain(error); play.Enabled = have != null;
                    detail = have != null ? Core.T("Je kunt verder spelen met versie ", "You can keep playing version ") + have + "." : Core.T("Er is nog geen versie geïnstalleerd.", "No version is installed yet.");
                });
            }
        }

        // ------------------------------------------------------------------ test only: a picture of the window with made-up state

        void Pretend()
        {
            status = Core.T("Downloaden…", "Downloading…") + "  412 / 1480 MB";
            detail = Core.T("Nieuw: ", "New: ") + "0.76.0  (1480 MB)";
            bar = 278;
            where = Core.T("Map: ", "Folder: ") + "/Users/voorbeeldspeler met een lange naam/Library/Application Support/BlueMapQuest";
            var sample = new News { Working = Core.T("De launcher is er nu ook voor de Mac, in de stijl van de game.", "The launcher is now on the Mac too, in the game's style.") };
            sample.Updates.Add("0.75  -  11 dec\n" + Core.T("Alles in stijl 2: de laatste oude tekeningen zijn opnieuw getekend, met warme kleuren en lijnen om alles heen.", "Everything in style 2: the last old drawings were redrawn, with warm colours and outlines around everything."));
            sample.Updates.Add("0.74  -  10 dec\n" + Core.T("Sneller, met laadschermen. Een nieuw spel start in 4 seconden in plaats van 26.", "Faster, with loading screens. A new game starts in 4 seconds instead of 26."));
            ShowNews(sample); ShowNewer("1.1.0");
            play.Enabled = true;
        }

        IEnumerator Screenshot(string path)
        {
            yield return null; yield return null; yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(path));
            for (int i = 0; i < 10; i++) yield return null;
            Application.Quit(0);
        }

        // ------------------------------------------------------------------ input

        Vector2Int Mouse(Vector2 position) { return new Vector2Int(Mathf.FloorToInt((position.x - Pixel.Origin.x) / Pixel.Zoom), Mathf.FloorToInt((position.y - Pixel.Origin.y) / Pixel.Zoom)); }

        static bool Inside(RectInt rect, Vector2Int point) { return point.x >= rect.x && point.y >= rect.y && point.x < rect.x + rect.width && point.y < rect.y + rect.height; }

        IEnumerable<Button> Buttons() { yield return play; yield return close; yield return change; yield return newer; }

        void Handle(Event e)
        {
            Vector2Int at = Mouse(e.mousePosition);
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                pressed = null;
                foreach (Button button in Buttons()) if (button.Visible && button.Enabled && Inside(button.Rect, at)) pressed = button;
                if (pressed == null && Inside(newsRect, at)) RailClick(at);
                e.Use();
            }
            else if (e.type == EventType.MouseUp && e.button == 0)
            {
                Button was = pressed; pressed = null;
                if (was != null && was.Visible && was.Enabled && Inside(was.Rect, at) && was.Click != null) was.Click();
                e.Use();
            }
            else if (e.type == EventType.ScrollWheel && Inside(newsRect, at))
            {
                // Trackpads send small steps: they add up to whole lines.
                wheel += e.delta.y;
                int lines = (int)wheel;
                if (lines != 0) { wheel -= lines; ScrollBy(lines); }
                e.Use();
            }
            else if (e.type == EventType.KeyDown)
            {
                // Enter plays, Esc quits, the arrow keys scroll the news.
                if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && play.Enabled) play.Click();
                else if (e.keyCode == KeyCode.Escape) Quit();
                else if (e.keyCode == KeyCode.UpArrow) ScrollBy(-1);
                else if (e.keyCode == KeyCode.DownArrow) ScrollBy(1);
                else if (e.keyCode == KeyCode.PageUp) ScrollBy(-Shown);
                else if (e.keyCode == KeyCode.PageDown) ScrollBy(Shown);
                else if (e.keyCode == KeyCode.Home) ScrollBy(-rows.Count);
                else if (e.keyCode == KeyCode.End) ScrollBy(rows.Count);
                else return;
                e.Use();
            }
        }

        // ------------------------------------------------------------------ the news card

        void SetNews(string text) { newsText = text ?? ""; builtFor = -1; first = 0; }

        int Room { get { return newsRect.height - PadTop - PadBottom; } }
        int Columns { get { return newsRect.width - PadLeft - Rail - 12; } }

        void Build()
        {
            int width = Columns;
            if (builtFor == width) return;
            rows.Clear(); builtFor = width;
            string working = Core.T("NU BEZIG", "WORKING ON NOW"), latest = Core.T("LAATSTE UPDATES", "LATEST UPDATES");
            foreach (string paragraph in newsText.Replace("\r", "").Split('\n'))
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
                Build(); int room = Room, used = 0, index = rows.Count;
                while (index > 0 && used + rows[index - 1].Height <= room) { used += rows[index - 1].Height; index--; }
                return index;
            }
        }

        int Shown
        {
            get
            {
                Build(); int room = Room, used = 0, count = 0;
                for (int i = first; i < rows.Count && used + rows[i].Height <= room; i++) { used += rows[i].Height; count++; }
                return Math.Max(1, count);
            }
        }

        void ScrollBy(int lines) { first = Math.Max(0, Math.Min(Last, first + lines)); }

        RectInt Thumb()
        {
            Build();
            int last = Last; if (last == 0) return new RectInt(0, 0, 0, 0);
            int room = Room, size = Math.Max(10, room * Shown / Math.Max(1, rows.Count));
            return new RectInt(newsRect.x + newsRect.width - PadBottom - Rail, newsRect.y + PadTop + (room - size) * first / last, Rail, size);
        }

        void RailClick(Vector2Int at)
        {
            RectInt thumb = Thumb();
            if (thumb.width > 0 && at.x >= thumb.x) ScrollBy(at.y < thumb.y ? -Shown : at.y >= thumb.y + thumb.height ? Shown : 0);
        }

        void DrawNews()
        {
            Pixel.Draw("panel_parchment", newsRect);
            RectInt thumb = Thumb();
            if (thumb.width > 0) { Pixel.Draw("scroll_rail", new RectInt(thumb.x, newsRect.y + PadTop, Rail, Room)); Pixel.Draw("scroll_thumb", thumb); }
            int y = newsRect.y + PadTop;
            for (int i = first; i < rows.Count && y + rows[i].Height <= newsRect.y + PadTop + Room; i++)
            {
                if (rows[i].Text.Length > 0) Pixel.Text(rows[i].Face, rows[i].Text, newsRect.x + PadLeft, y, rows[i].Ink, Pixel.None);
                y += rows[i].Height;
            }
        }

        // ------------------------------------------------------------------ drawing

        void OnGUI()
        {
            if (!loaded) return;
            Pixel.Zoom = Math.Max(1, Math.Min(Screen.width / ArtWidth, Screen.height / ArtHeight));
            Pixel.Origin = new Vector2((Screen.width - ArtWidth * Pixel.Zoom) / 2, (Screen.height - ArtHeight * Pixel.Zoom) / 2);
            Event e = Event.current;
            if (e.type != EventType.Repaint && e.type != EventType.Layout) { Handle(e); return; }
            if (e.type != EventType.Repaint) return;
            GUI.color = Color.white;
            Color before = GUI.color; GUI.color = Pixel.Tone("background");
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = before;
            Vector2Int mouse = Mouse(e.mousePosition);
            PaintScene();
            Color quiet = Pixel.Tone("onParchmentQuiet");
            // The status card (the game's parchment panel): what is happening, a detail line under it and the progress bar.
            Label(Pixel.Body, status, new RectInt(20, 103, 294, 24), 2, true, Pixel.Tone("onParchment"));
            Label(Pixel.Small, detail, new RectInt(20, 129, 294, 9), 1, false, quiet);
            DrawBar(new RectInt(20, 141, 294, 8));
            string path = Pixel.FitPath(Pixel.Small, where, 208);
            Pixel.Text(Pixel.Small, path, 15, 161 + (18 - Pixel.Small.LineHeight) / 2, quiet, Pixel.None);
            DrawNews();
            foreach (Button button in Buttons()) if (button.Visible) DrawButton(button, mouse);
        }

        /// <summary>The window itself: the wooden frame, the banner with the name, the beam under it and the status card.</summary>
        void PaintScene()
        {
            Pixel.Draw("frame_wood", new RectInt(0, 0, ArtWidth, ArtHeight));
            // The banner is drawn at 2x in its file; one game pixel is two of its pixels.
            Pixel.Picture(Pixel.Banner, 7, 7, Pixel.Banner.width / 2, Pixel.Banner.height / 2);
            // A beam of the frame's own wood between the banner and the parchment.
            string[] beam = { "#4c2e22", "#b98a5a", "#93633f", "#93633f", "#6e4630", "#4c2e22", "#c8b89c" };
            for (int i = 0; i < beam.Length; i++) Pixel.Fill(Pixel.Html(beam[i]), 7, 87 + i, ArtWidth - 14, 1);
            Color shade = Pixel.Tone("woodShadow");
            // The name on a wooden plaque, as the game's own cards: the body font at its own size, a 1-pixel shadow down-right.
            string title = "BlueMap Quest", under = Core.T("launcher ", "launcher ") + Core.LauncherVersion + Core.T(" voor Mac", " for Mac");
            int[] inset = Pixel.Pieces["board_wood"].Inset;
            int plaque = Math.Max(Pixel.Body.Width(title), Pixel.Small.Width(under)) + 1 + inset[0] + inset[2] + 4;
            Pixel.Draw("board_wood", new RectInt(13, 12, plaque, 29));
            Pixel.Text(Pixel.Body, title, 13 + inset[0] + 2, 12 + inset[1], Pixel.Tone("onWood"), shade);
            Pixel.Text(Pixel.Small, under, 13 + inset[0] + 2, 12 + inset[1] + Pixel.Body.LineHeight + 1, Pixel.Tone("onWoodQuiet"), shade);
            Pixel.Draw("panel_parchment", new RectInt(15, 99, 304, 56));
        }

        void Label(PixelFace face, string text, RectInt box, int most, bool middle, Color ink)
        {
            List<string> lines = Pixel.Wrap(face, text, box.width);
            if (lines.Count > most) { string cut = Pixel.Fit(face, lines[most - 1] + " " + lines[most], box.width); lines.RemoveRange(most - 1, lines.Count - most + 1); lines.Add(cut); }
            if (lines.Count == 1 && lines[0].Length == 0) return;
            int y = box.y + (middle ? (box.height - lines.Count * face.LineHeight) / 2 : 0);
            foreach (string line in lines) { Pixel.Text(face, line, box.x, y, ink, Pixel.None); y += face.LineHeight; }
        }

        /// <summary>The game's progress bar: a wooden track with a gold fill that turns green when done.</summary>
        void DrawBar(RectInt box)
        {
            Pixel.Draw("bar_track", box);
            int[] inset = Pixel.Pieces["bar_track"].Inset;
            int room = box.width - inset[0] - inset[2], filled = (int)((long)room * bar / 1000);
            if (filled > 0) Pixel.Draw(bar >= 1000 ? "bar_fill_done" : "bar_fill", new RectInt(box.x + inset[0], box.y + inset[1], filled, box.height - inset[1] - inset[3]));
        }

        void DrawButton(Button button, Vector2Int mouse)
        {
            RectInt r = button.Rect;
            bool hover = button.Enabled && Inside(r, mouse), down = pressed == button && hover;
            PixelFace face = button.Look == Look.Link ? Pixel.Small : Pixel.Body;
            string piece; Color ink, shadow = Pixel.None; int sink = 0;
            if (!button.Enabled) { piece = "button_disabled"; ink = Pixel.Tone("disabled"); }
            else if (button.Look == Look.Paper) { piece = down ? "button_pressed" : hover || button.Main ? "button_hover" : "button_normal"; ink = Pixel.Tone("onParchment"); }
            else
            {
                // The notice about a newer launcher: a wooden plaque, gold text until it is pointed at.
                piece = "board_wood"; sink = down ? 1 : 0;
                ink = Pixel.Tone(hover ? "onWood" : "highlight"); shadow = Pixel.Tone(hover ? "woodShadow" : "highlightShadow");
            }
            Pixel.Draw(piece, r);
            int[] inset = Pixel.Pieces[piece].Inset;
            int roomWidth = r.width - inset[0] - inset[2], roomHeight = r.height - inset[1] - inset[3];
            string label = Pixel.Fit(face, button.Text, roomWidth);
            int x = r.x + inset[0] + (roomWidth - face.Width(label)) / 2, y = r.y + inset[1] + (roomHeight - face.CapHeight) / 2 - face.CapTop + sink;
            Pixel.Text(face, label, x, y, ink, shadow);
        }
    }
}
