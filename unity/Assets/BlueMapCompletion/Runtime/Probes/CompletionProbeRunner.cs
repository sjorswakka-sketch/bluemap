using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BlueMapMigration.Farm;
using BlueMapMigration.Foundation;
using BlueMapMigration.Home;
using BlueMapMigration.Inventory;
using BlueMapMigration.Persistence;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using BlueMapMigration.Probe;
using BlueMapMigration.Route;
using UnityEngine;

namespace BlueMapMigration.Completion
{
    /// <summary>Native proof of the ending, New Game+, the way back to Godot, frame times and a long session through every map.</summary>
    public static class CompletionProbeRunner
    {
        [Serializable]
        public sealed class Result
        {
            public int schemaVersion = 1;
            public BuildIdentity identity;
            public bool success;
            public bool gameSaveAccessed = false;
            public Phase2Probe.Check[] checks = Array.Empty<Phase2Probe.Check>();
            public string[] frameMaps = Array.Empty<string>();
            public float[] frameAverageMs = Array.Empty<float>();
            public float[] frameSlowestMs = Array.Empty<float>();
            public int sessionMaps;
            public float sessionSimulatedMinutes;
            public int sessionErrors;
            public float sessionMemoryGrowthMb;
        }

        public static Result Last { get; private set; }
        public static PersistenceCoordinator Fixture { get; private set; }
        public const float FrameBudgetMs = 33.4f; // never below thirty pictures a second, also at low process priority

        public static IEnumerator Run(BuildIdentity identity, string output, PlayerWorld world,
            RouteWorldController route, Phase6Catalog catalog)
        {
            Last = new Result { identity = identity };
            var checks = new List<Phase2Probe.Check>();
            void Check(string name, bool passed)
            {
                if (checks.Any(row => row.name == name))
                    throw new InvalidOperationException("Duplicate completion proof " + name);
                checks.Add(new Phase2Probe.Check { name = name, passed = passed });
                Last.checks = checks.ToArray();
                if (!passed) Debug.Log("Completion native check failed: " + name);
            }

            var repository = FoundationWorldRepository.LoadRequired();
            // The way back: every recorded original save, written by this player, equals what the real Godot loaded.
            LegacyExportChecks.Verify(repository, Check);

            string root = PersistencePaths.Checked(Path.Combine(output, "completion-profiles"));
            if (Directory.Exists(root)) throw new IOException("Fresh completion profile required");
            route.CloseModal();
            Fixture = new PersistenceCoordinator(repository, world.InputSource, root);
            if (!route.BeginNew(Fixture)) throw new IOException(Fixture.Status);
            route.CombatSimulationEnabled = false;
            route.ResidentsSimulationEnabled = false;
            Check("completion_native_shared_state_and_profile", Fixture.Current.Snapshot.CopyOriginals().Count == 0 && route.Ending != null
                && !RouteWorldController.NgPlusAvailable(Fixture));

            var live = RunLiveEpisodes(output, repository, world, route, Check);
            while (live.MoveNext()) yield return live.Current;

            Check("completion_no_personal_saves_used", Fixture.Current.Snapshot.CopyOriginals().Count == 0
                && PersistencePaths.Within(PersistencePaths.Checked(output), root)
                && !PersistencePaths.Within(PersistencePaths.UnityDefault, root)
                && !PersistencePaths.Within(PersistencePaths.LegacyDefault, root));
            route.CloseModal();
            route.AtmosphereEnabled = false;
            route.Save();
            Last.success = checks.Count > 5 && checks.All(row => row.passed);
            Last.checks = checks.ToArray();
            File.WriteAllText(Path.Combine(output, "completion-result.json"), JsonUtility.ToJson(Last, true));
            Debug.Log("Completion native proof: " + checks.Count + " checks");
        }

        static IEnumerator RunLiveEpisodes(string output, FoundationWorldRepository repository,
            PlayerWorld world, RouteWorldController route, Action<string, bool> check)
        {
            var state = route.Gameplay.State;
            bool Travel(string map)
            {
                route.CloseModal();
                var source = repository.Read(map);
                string spawn = source.Arrivals.FirstOrDefault(row => row.Name == "start")?.Name ?? source.Arrivals[0].Name;
                if (!route.TryTravel(map, spawn)) { Debug.Log("Completion detail travel failed: " + map + " " + route.Message); return false; }
                state = route.Gameplay.State; route.Combat.ResetTransient(); route.Tick(0); return true;
            }
            void Detail(string name, params (string key, object value)[] parts)
                => Debug.Log("Completion detail " + name + ": " + String.Join(" ", parts.Select(part => part.key + "=" + part.value)));
            int captures = 0;
            void Capture(string name)
            {
                string path = Path.Combine(output, "screenshot-completion-" + name + ".png");
                if (File.Exists(path)) throw new IOException("Fresh completion capture required");
                var image = ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    if (image.width != 1152 || image.height != 648) throw new InvalidOperationException("Completion viewport differs");
                    File.WriteAllBytes(path, image.EncodeToPNG()); captures++;
                }
                finally { UnityEngine.Object.Destroy(image); }
            }
            var importer = new LegacySaveImporter(repository);
            string gear = importer.Rules.Require("gear").Entries[0].Key.AsString();

            // --- Frame times on the busiest maps, with day, weather and lamps drawn ---
            int oldVsync = QualitySettings.vSyncCount, oldTarget = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            route.AtmosphereEnabled = true; route.ResidentsSimulationEnabled = true;
            var frameMaps = new[] { "village", "forest", "ijsdal", "dorstvallei", "lake" };
            var averages = new List<float>(); var slowest = new List<float>(); bool measured = true;
            foreach (string map in frameMaps)
            {
                if (!Travel(map)) { measured = false; break; }
                state.DayTime = map == "forest" ? .8 : .3; route.Tick(0);
                for (int i = 0; i < 20; i++) { route.Tick(Time.unscaledDeltaTime); yield return null; }
                var samples = new List<float>();
                for (int i = 0; i < 150; i++) { route.Tick(Math.Min(.05, Time.unscaledDeltaTime)); yield return null; samples.Add(Time.unscaledDeltaTime * 1000f); }
                samples.Sort(); averages.Add(samples.Average()); slowest.Add(samples[(int)(samples.Count * .95f)]);
            }
            QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldTarget;
            route.ResidentsSimulationEnabled = false;
            Last.frameMaps = frameMaps; Last.frameAverageMs = averages.ToArray(); Last.frameSlowestMs = slowest.ToArray();
            Detail("frames", ("maps", String.Join(",", frameMaps)), ("averageMs", String.Join(",", averages.Select(v => v.ToString("0.00")))), ("slowestMs", String.Join(",", slowest.Select(v => v.ToString("0.00")))));
            check("completion_native_frame_time_within_budget", measured && averages.Count == frameMaps.Length && averages.All(v => v > 0 && v <= FrameBudgetMs));

            // --- A long session: every map, residents alive, days passing, saving and reloading on the way ---
            int errors = 0; void Logged(string message, string trace, LogType type) { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++; }
            Application.logMessageReceived += Logged;
            long memoryBefore = GC.GetTotalMemory(true); int visitedMaps = 0; double simulated = 0; bool sessionOk = true; long daysBefore = state.DayCount;
            route.ResidentsSimulationEnabled = true;
            try
            {
                foreach (string map in repository.MapIds)
                {
                    if (!Travel(map)) { sessionOk = false; Detail("session", ("refused", map)); continue; }
                    visitedMaps++; state.Hp = route.Gameplay.MaxHp;
                    for (int i = 0; i < 600; i++) { route.Tick(1.0 / 30); simulated += 1.0 / 30; if (i % 150 == 149) yield return null; }
                    if (state.Ended || !route.Running) { sessionOk = false; Detail("session", ("stopped", map)); break; }
                    if (visitedMaps % 9 == 0) { sessionOk &= route.Save() && route.Reload(false); route.Tick(0); state = route.Gameplay.State; route.ResidentsSimulationEnabled = true; }
                }
            }
            finally { Application.logMessageReceived -= Logged; }
            route.ResidentsSimulationEnabled = false;
            float growth = (GC.GetTotalMemory(true) - memoryBefore) / 1048576f;
            Last.sessionMaps = visitedMaps; Last.sessionSimulatedMinutes = (float)(simulated / 60); Last.sessionErrors = errors; Last.sessionMemoryGrowthMb = growth;
            bool session = sessionOk && visitedMaps == repository.MapIds.Count && visitedMaps == 37 && errors == 0 && growth < 200 && simulated >= 700 && state.DayCount >= daysBefore;
            Detail("session", ("maps", visitedMaps), ("minutes", (simulated / 60).ToString("0.0")), ("errors", errors), ("growthMb", growth.ToString("0.0")), ("days", state.DayCount));
            check("completion_native_long_session_through_all_maps", session);
            route.AtmosphereEnabled = false;

            // --- The ending: epilogue, your numbers, credits and a thank you ---
            Travel("temple");
            state.Set("inventory", InventoryModel.Replace(InventoryModel.Replace(InventoryModel.Replace(state.Get("inventory"), "heart_container", FoundationValue.Integer(2)), "boots", FoundationValue.Integer(1)), gear, FoundationValue.Integer(1)));
            route.Progression.SetWeapon("iron"); state.Set("kills", FoundationValue.Integer(42)); state.Coins = 77; route.Tick(0);
            bool lockedBefore = !RouteWorldController.NgPlusAvailable(Fixture) && !route.BeginNewGamePlus(Fixture) && route.Running;
            route.RequestEnding(); route.Tick(0);
            var ending = route.Ending;
            bool opened = route.Modal == "victory" && ending.IsOpen && ending.Pages.Count == 10 && state.Flag("game_completed") && state.MapId == "village"
                && Fixture.Current.Snapshot.State.Require("map").AsString() == "village";
            var stats = ending.Stats;
            bool numbers = stats.Count == 6 && stats[1].value == "42" && stats[2].value == "77" && stats[4].value == "7" && stats[3].value != "" && stats[0].value.Split(':').Length == 3;
            bool typing = !ending.LineComplete; route.Tick(.2); typing &= !ending.LineComplete; ending.Advance(); typing &= ending.LineComplete && ending.PageIndex == 0;
            yield return new WaitForEndOfFrame(); bool fits = ending.LayoutFits && ending.Draws > 0; Capture("epilogue");
            ending.Advance(); ending.Advance(); bool lines = ending.PageIndex == 0; ending.Advance(); ending.Advance(); ending.Advance(); lines &= ending.PageIndex == 1;
            int guard = 0; while (ending.IsOpen && ending.Current.Type == "text" && guard++ < 40) { ending.Advance(); yield return new WaitForEndOfFrame(); fits &= ending.LayoutFits; }
            bool onStats = ending.IsOpen && ending.Current.Type == "stats"; yield return new WaitForEndOfFrame(); fits &= ending.LayoutFits; Capture("stats");
            ending.Advance(); bool credits = ending.Current.Type == "credits" && EndingPanel.Credits.Length == 30; route.Tick(2); yield return new WaitForEndOfFrame();
            for (int i = 0; i < 80 && ending.IsOpen && ending.Current.Type == "credits"; i++) route.Tick(1);
            bool rolled = ending.IsOpen && ending.Current.Type == "end"; yield return new WaitForEndOfFrame(); fits &= ending.LayoutFits;
            ending.Advance(); bool closed = !ending.IsOpen && route.Modal == "" && route.Message != "";
            if (!(opened && numbers && typing && lines && onStats && credits && rolled && closed && fits)) Detail("ending", ("opened", opened), ("numbers", numbers), ("typing", typing), ("lines", lines), ("stats", onStats), ("credits", credits), ("rolled", rolled), ("closed", closed), ("fits", fits), ("page", ending.PageIndex), ("modal", route.Modal), ("values", String.Join("|", stats.Select(s => s.value))));
            check("completion_native_ending_epilogue_numbers_and_credits", lockedBefore && opened && numbers && typing && lines && onStats && credits && rolled && closed && fits);

            // --- What a finished round remembers ---
            var meta = Fixture.NgMeta; string revision = Fixture.Current.RevisionId;
            bool remembered = RouteWorldController.NgPlusAvailable(Fixture) && meta.Require("rounds").AsInt64() == 1 && meta.Require("weapon").AsString() == "iron"
                && meta.Require("hearts").AsInt64() == 2 && meta.Require("boots").AsBool() && meta.Require("gear_items").TryGet(gear, out _);
            bool quiet = route.RecordCompletion() && Fixture.Current.RevisionId == revision;
            route.Progression.SetWeapon("wood"); bool keepsBest = route.Save() && Fixture.NgMeta.Require("weapon").AsString() == "iron" && Fixture.NgMeta.Require("rounds").AsInt64() == 1;
            if (!(remembered && quiet && keepsBest)) Detail("memory", ("remembered", remembered), ("quiet", quiet), ("best", keepsBest), ("meta", FoundationJson.StringifyPlain(Fixture.NgMeta)));
            check("completion_native_finished_round_remembers_best_gear", remembered && quiet && keepsBest);

            // --- The way back to Godot: a folder of its own, never an existing one ---
            string folder = Path.Combine(output, "completion-godot-export");
            bool exported = Fixture.ExportForGodot(folder) && Fixture.LastExport.UnknownToGodot.Count == 0;
            string[] expected = { "LEESMIJ.txt", "meta.cfg", "ng_plus.cfg", "savegame.json" };
            bool files = exported && Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(expected);
            bool again = !Fixture.ExportForGodot(folder) && !Fixture.ExportForGodot(Path.Combine(PersistencePaths.LegacyDefault, "bluemap-probe-never-created"));
            bool reread = false, sameMeta = false, sameAchievements = false;
            if (files)
            {
                var source = LegacySourceSet.Read(folder); var converted = Fixture.Convert(source);
                var direct = importer.Import(LegacySaveExporter.Export(Fixture.Current.Snapshot.State).SaveJson).State.Snapshot();
                reread = FoundationJson.StringifyPlain(converted.State) == FoundationJson.StringifyPlain(direct) && converted.State.Require("map").AsString() == "village"
                    && converted.State.Require("coins").AsInt64() == 77 && converted.State.Require("flags").TryGet("game_completed", out _);
                var back = converted.Preferences.Require("ngMeta"); var mine = Fixture.NgMeta;
                sameMeta = back.Require("completed").AsBool() && back.Require("rounds").AsInt64() == 1 && back.Require("weapon").AsString() == "iron" && back.Require("hearts").AsInt64() == 2
                    && back.Require("boots").AsBool() && back.Require("gear_items").TryGet(gear, out _) && back.Require("hero_xp").AsInt64() == mine.Require("hero_xp").AsInt64();
                sameAchievements = state.Get("achievements").Items.All(id => converted.State.Require("achievements").Items.Any(v => v.AsString() == id.AsString()));
            }
            if (!(exported && files && again && reread && sameMeta && sameAchievements)) Detail("export", ("exported", exported), ("files", files), ("again", again), ("reread", reread), ("meta", sameMeta), ("achievements", sameAchievements), ("status", Fixture.Status));
            check("completion_native_export_folder_for_godot", exported && files && again && reread && sameMeta && sameAchievements);

            // --- New Game+: your best gear against stronger enemies ---
            bool reloaded = route.Reload(false); route.Tick(0); state = route.Gameplay.State;
            bool kept = reloaded && state.Flag("game_completed") && RouteWorldController.NgPlusAvailable(Fixture);
            check("completion_native_reload_keeps_completion", kept);
            string oldProfile = Fixture.Current.ProfileId;
            bool started = route.BeginNewGamePlus(Fixture); route.Tick(0); state = route.Gameplay.State; route.CombatSimulationEnabled = false; route.ResidentsSimulationEnabled = false;
            bool fresh = started && Fixture.Current.ProfileId != oldProfile && state.MapId == "village" && !state.Flag("game_completed") && !state.Get("flags").TryGet("op_new_adventure", out _);
            bool carried = state.Get("ng_plus").AsInt64() == 1 && state.Coins == 100 && state.Get("weapon").AsString() == "iron" && state.Count("heart_container") == 2 && state.Count("boots") == 1
                && state.Count(gear) == 1 && state.Hp == 7 && route.Gameplay.MaxHp == 7;
            bool stronger = route.Combat.NgHp(4) == 6 && route.Combat.NgHp(3) == 5 && route.Combat.NgCoins(2) == 3;
            bool stillOpen = RouteWorldController.NgPlusAvailable(Fixture) && Fixture.NgMeta.Require("rounds").AsInt64() == 1;
            yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); Capture("new-game-plus");
            // Finishing this round counts it: the next one is round two.
            route.RequestEnding(); route.Tick(0); route.CloseModal(); bool second = Fixture.NgMeta.Require("rounds").AsInt64() == 2;
            if (!(fresh && carried && stronger && stillOpen && second)) Detail("ngplus", ("started", started), ("fresh", fresh), ("carried", carried), ("stronger", stronger), ("open", stillOpen), ("second", second), ("hp", state.Hp), ("coins", state.Coins), ("weapon", state.Get("weapon").AsString()), ("ng", state.Get("ng_plus").AsInt64()));
            check("completion_native_new_game_plus_best_gear_stronger_enemies", fresh && carried && stronger && stillOpen && second);
            check("completion_native_three_rendered_captures", captures == 3);

            // --- A normal start: the title screen, the opening pages and a heart for every life ---
            route.CloseModal(); bool can = false; var chosen = new List<string>();
            var title = new TitlePanel(route.Catalog, route.T) { Version = "v" + Application.version };
            title.CanContinue = () => can; title.CanNewGamePlus = () => can; title.Chosen += chosen.Add;
            title.Show(); bool startsOnNew = TitlePanel.Entries[title.Focus] == "new" && !title.Activate("continue") && !title.Activate("new_plus") && title.Activate("new");
            title.Move(1); bool skips = TitlePanel.Entries[title.Focus] == "settings"; title.Move(-1); title.Move(-1); bool wraps = TitlePanel.Entries[title.Focus] == "language";
            can = true; title.Show(); bool onContinue = TitlePanel.Entries[title.Focus] == "continue" && title.Activate("new_plus") && title.Activate("quit") && chosen.SequenceEqual(new[] { "new", "new_plus", "quit" });
            Phase2Probe.TitlePreview = title; yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            bool titleDrawn = title.Draws > 0 && title.LayoutFits && title.Label("language").Contains(route.Locale == "en" ? "English" : "Nederlands"); Capture("title");
            Phase2Probe.TitlePreview = null; title.Hide(); bool hidden = !title.Activate("new");
            yield return new WaitForSecondsRealtime(1.1f);
            bool latest = route.Save() && Fixture.LatestRouteProfile() == Fixture.Current.ProfileId;
            var firstPages = new EndingPanel(route.Catalog, route.Translate, route.T, route.BindingLabel); firstPages.OpenIntro(0);
            bool intro = firstPages.Pages.Count == 1 && route.OpenIntro() && route.Modal == "intro" && route.Intro.Kind == "intro" && route.Intro.Pages.Count == 4 && route.Ending.Kind == "ending";
            yield return new WaitForEndOfFrame(); intro &= route.Intro.Draws > 0 && route.Intro.LayoutFits;
            for (int i = 0; i < 8 && route.Intro.IsOpen; i++) route.Intro.Advance();
            bool introDone = !route.Intro.IsOpen && route.Modal == ""; bool skipped = route.OpenIntro(); route.Intro.Skip(); skipped &= route.Modal == "" && !route.Intro.IsOpen;
            state.Hp = route.Gameplay.MaxHp; yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            bool hearts = route.Hud.LastHeartCount == route.Gameplay.MaxHp && route.Hud.LastFullHearts == route.Gameplay.MaxHp && route.Hud.LastHeartsBounds.width > 0 && route.Hud.LastHeartsBounds.width <= 270.5f;
            state.Hp = 3; yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); hearts &= route.Hud.LastFullHearts == 3 && route.Hud.LastHeartCount == route.Gameplay.MaxHp; state.Hp = route.Gameplay.MaxHp;
            if (!(startsOnNew && skips && wraps && onContinue && titleDrawn && hidden && latest && intro && introDone && skipped && hearts)) Detail("finish", ("new", startsOnNew), ("skips", skips), ("wraps", wraps), ("continue", onContinue), ("drawn", titleDrawn), ("hidden", hidden), ("latest", latest), ("intro", intro), ("introDone", introDone), ("skipped", skipped), ("hearts", hearts), ("count", route.Hud.LastHeartCount), ("full", route.Hud.LastFullHearts));
            check("completion_native_title_intro_and_hearts", startsOnNew && skips && wraps && onContinue && titleDrawn && hidden && latest && intro && introDone && skipped && hearts && captures == 4);

            // --- Unity-owned content: added on top of the original catalogs, never in their place ---
            var originalItems = route.Inventory.Oracle.Require("catalogs").Require("items"); int originalCount = originalItems.Entries.Count;
            bool shippedEmpty = ContentExtensions.Ids("items").Count == 0 && ReferenceEquals(route.Inventory.Items, originalItems);
            ContentExtensions.UseForTest("{\"schema\":\"bluemap.unity.extensions.v1\",\"items\":{\"ext_proefmunt\":{\"name\":\"Proefmunt van Unity\",\"desc\":\"Bestaat alleen in de test.\",\"icon\":2,\"type\":\"material\"}},\"translations\":{\"Proefmunt van Unity\":\"Unity test token\",\"Bestaat alleen in de test.\":\"Exists only in the test.\"}}");
            bool added = route.Inventory.Items.Entries.Count == originalCount + 1 && route.Inventory.ItemIcon("ext_proefmunt") == 2 && route.Inventory.ItemType("ext_proefmunt") == "material"
                && route.Inventory.ItemName("potion") != "" && ContentExtensions.Translate("Proefmunt van Unity", "nl") == null && ContentExtensions.Translate("Proefmunt van Unity", "en") == "Unity test token";
            if (route.Locale != "nl") route.ToggleLanguage();
            bool dutch = route.Inventory.ItemName("ext_proefmunt") == "Proefmunt van Unity" && route.Translate("Bestaat alleen in de test.") == "Bestaat alleen in de test.";
            route.ToggleLanguage(); route.Tick(0); bool english = route.Locale == "en" && route.Translate("Bestaat alleen in de test.") == "Exists only in the test." && route.Translate("Dag") != "Dag";
            route.ToggleLanguage(); route.Tick(0);
            state.Set("inventory", InventoryModel.Replace(state.Get("inventory"), "ext_proefmunt", FoundationValue.Integer(3)));
            bool ownCarried = route.Save() && route.Reload(false); route.Tick(0); state = route.Gameplay.State; ownCarried &= state.Count("ext_proefmunt") == 3;
            var returned = LegacySaveExporter.Export(state.Snapshot());
            bool toGodot = returned.UnknownToGodot.Count == 0 && importer.Import(returned.SaveJson).State.Count("ext_proefmunt") == 3;
            bool noReplace = false; try { ContentExtensions.UseForTest("{\"schema\":\"bluemap.unity.extensions.v1\",\"items\":{\"potion\":{\"name\":\"Nep\",\"icon\":1}}}"); var ignored = route.Inventory.Items; } catch (FormatException) { noReplace = true; }
            bool noUnknown = false; try { ContentExtensions.UseForTest("{\"schema\":\"bluemap.unity.extensions.v1\",\"maps\":{}}"); } catch (FormatException) { noUnknown = true; }
            ContentExtensions.UseForTest(null);
            state.Set("inventory", InventoryModel.Replace(state.Get("inventory"), "ext_proefmunt", FoundationValue.Integer(0), true));
            bool restored = ReferenceEquals(route.Inventory.Items, route.Inventory.Oracle.Require("catalogs").Require("items")) && route.Save() && state.Count("ext_proefmunt") == 0;
            if (!(shippedEmpty && added && dutch && english && ownCarried && toGodot && noReplace && noUnknown && restored)) Detail("content", ("empty", shippedEmpty), ("added", added), ("dutch", dutch), ("english", english), ("carried", ownCarried), ("godot", toGodot), ("noReplace", noReplace), ("noUnknown", noUnknown), ("restored", restored));
            check("completion_native_unity_owned_content_layer", shippedEmpty && added && dutch && english && ownCarried && toGodot && noReplace && noUnknown && restored);

            // --- Moving water: glints on the lake, flow and ripples, steam and the geyser ---
            bool offByDefault = !route.WaterEffectsEnabled; route.WaterEffectsEnabled = true;
            bool rhythm = Enumerable.Range(0, 240).Any(i => RouteWorldController.GlintsAt(3, 4, i * .05, out _)) && !Enumerable.Range(0, 240).All(i => RouteWorldController.GlintsAt(3, 4, i * .05, out _))
                && Mathf.Abs(RouteWorldController.GeyserHeightAt(1.5) - 82) < .01f && RouteWorldController.GeyserHeightAt(6) == 0 && RouteWorldController.GeyserHeightAt(13.5) > 80;
            Travel("lake"); var lake = WaterModel.Describe("lake").OrderByDescending(f => f.Cells.Count).First(); var lakeCell = lake.Cells[lake.Cells.Count / 2];
            world.Teleport(new Vector2(lakeCell.X * 32 + 16, lakeCell.Y * 32 + 16)); world.FocusCameraOnPlayer(); int mostGlints = 0, mostMarks = 0;
            for (int i = 0; i < 140; i++) { route.Tick(.05); mostGlints = Math.Max(mostGlints, route.WaterGlints); mostMarks = Math.Max(mostMarks, route.WaterFlowMarks); }
            bool sparkle = route.WaterSparkles && route.WaterFeatureCount > 0 && mostGlints > 0 && mostMarks > 0;
            string steamMap = WaterModel.MapIds.FirstOrDefault(id => WaterModel.Describe(id).Any(f => f.Kind == "hot_spring")); bool steam = steamMap != null;
            if (steam)
            {
                Travel(steamMap); var spring = WaterModel.Describe(steamMap).First(f => f.Kind == "hot_spring"); world.Teleport(spring.Center + new Vector2(0, 70)); world.FocusCameraOnPlayer();
                route.Tick(.1); steam = route.WaterSteamPuffs == 6 && !route.WaterSparkles; yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); Capture("water");
            }
            string geyserMap = WaterModel.MapIds.FirstOrDefault(id => WaterModel.Describe(id).Any(f => f.Kind == "geyser")); bool geyser = true;
            if (geyserMap != null)
            {
                Travel(geyserMap); var vent = WaterModel.Describe(geyserMap).First(f => f.Kind == "geyser"); world.Teleport(vent.Center + new Vector2(0, 70)); world.FocusCameraOnPlayer();
                bool erupted = false, rested = false; for (int i = 0; i < 130; i++) { route.Tick(.1); if (route.GeyserErupting) erupted = true; else rested = true; } geyser = erupted && rested;
            }
            route.WaterEffectsEnabled = false; route.Tick(.1); bool still = route.WaterGlints == 0 && route.WaterFlowMarks == 0 && route.WaterSteamPuffs == 0;
            if (!(offByDefault && rhythm && sparkle && steam && geyser && still)) Detail("water", ("off", offByDefault), ("rhythm", rhythm), ("sparkle", sparkle), ("glints", mostGlints), ("marks", mostMarks), ("steam", steam), ("steamMap", steamMap ?? "none"), ("geyser", geyser), ("geyserMap", geyserMap ?? "none"), ("quiet", still));
            check("completion_native_moving_water", offByDefault && rhythm && sparkle && steam && geyser && still && captures == 5);
            check("completion_native_game_identity", Application.productName == "BlueMapQuest" && Application.companyName == "BlueMap" && Application.version == "0.75.0-phase79");

            // --- How a hit feels: sparks, shock rings, a camera that looks ahead and a short rumble ---
            Travel("village"); bool feelOff = !route.FeelEffectsEnabled; route.Burst(world.Position, Color.white, 5); feelOff &= route.ActiveEffects == 0 && route.BurstsStarted == 0;
            route.FeelEffectsEnabled = true; var spot = world.Position;
            route.OnEnemyHit(spot); bool hit = route.ActiveEffects == 1 && route.BurstsStarted == 1 && route.RumbleTime > 0 && route.RumbleStrength > 0;
            route.Tick(.3); bool flying = route.ActiveEffects == 1; route.Tick(.35); bool faded = route.ActiveEffects == 0 && route.RumbleTime == 0 && route.RumbleStrength == 0;
            route.OnEnemyFell(spot, new Color(.7f, 1, .7f)); route.Ring(spot, 56, new Color(.7f, .85f, 1)); route.OnPickedUp(spot + new Vector2(40, 0));
            bool many = route.ActiveEffects == 3 && route.BurstsStarted == 3 && route.RingsStarted == 1; route.Tick(.15);
            yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); Capture("sparks");
            route.Tick(.3); bool ringGone = route.ActiveEffects == 2; route.Tick(.3); bool allGone = route.ActiveEffects == 0;
            route.OnPlayerHurt(1); double light = route.RumbleTime; route.Tick(1); route.OnPlayerHurt(3); bool harder = route.RumbleTime > light && light > 0; route.OnPlayerHurt(0); route.Tick(1);
            var lead = RouteWorldController.LeadToward(Vector2.zero, new Vector2(120, 0), .1); var settled = Vector2.zero; for (int i = 0; i < 80; i++) settled = RouteWorldController.LeadToward(settled, new Vector2(0, -90), .05);
            bool ahead = lead.x > 0 && lead.x < RouteWorldController.CameraLeadPixels && Mathf.Abs(settled.y + RouteWorldController.CameraLeadPixels) < .5f && Mathf.Abs(settled.x) < .01f
                && RouteWorldController.LeadToward(settled, Vector2.zero, 5) == Vector2.zero;
            route.Tick(.2); bool resting = route.CameraLead.magnitude < .01f && world.CameraLead == route.CameraLead;
            route.FeelEffectsEnabled = false; route.Tick(.1); bool calm = route.ActiveEffects == 0 && world.CameraLead == Vector2.zero && route.RumbleTime == 0;
            if (!(feelOff && hit && flying && faded && many && ringGone && allGone && harder && ahead && resting && calm)) Detail("feel", ("off", feelOff), ("hit", hit), ("flying", flying), ("faded", faded), ("many", many), ("ringGone", ringGone), ("allGone", allGone), ("harder", harder), ("ahead", ahead), ("resting", resting), ("calm", calm), ("effects", route.ActiveEffects));
            check("completion_native_sparks_rings_camera_lead_and_rumble", feelOff && hit && flying && faded && many && ringGone && allGone && harder && ahead && resting && calm && captures == 6);

            // --- A world that moves by itself: fireflies, butterflies, leaves, footprints and a leaping fish ---
            Travel("village"); route.Tick(.1); bool livingOff = !route.LivingWorldEnabled && route.Fireflies == 0 && route.Butterflies == 0;
            RouteWorldController.LifeFor(true, "", 1, 0, false, out bool f1, out bool b1, out bool l1); RouteWorldController.LifeFor(true, "", 0, 0, true, out bool f2, out bool b2, out bool l2);
            RouteWorldController.LifeFor(true, "snow", 1, 0, true, out bool f3, out bool b3, out bool l3); RouteWorldController.LifeFor(false, "", 1, 0, true, out bool f4, out bool b4, out bool l4);
            RouteWorldController.LifeFor(true, "", 0, 1, false, out bool f5, out bool b5, out bool l5);
            bool belongs = f1 && !b1 && !l1 && !f2 && b2 && l2 && !f3 && !b3 && l3 && !f4 && !b4 && !l4 && !f5 && !b5;
            route.LivingWorldEnabled = true; route.FeelEffectsEnabled = true; route.AtmosphereEnabled = true; state.DayCount = 0; state.DayTime = .8; route.Tick(.1);
            bool night = route.Fireflies == RouteWorldController.FireflyCount && route.Butterflies == 0 && route.FallingLeaves == 0;
            yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); Capture("living");
            state.DayTime = .3; route.Tick(.1); bool daytime = route.Fireflies == 0 && route.Butterflies == RouteWorldController.ButterflyCount;
            Travel("forest"); route.Tick(.1); bool forestLeaves = route.FallingLeaves == RouteWorldController.LeafCount;
            Travel("shop"); route.Tick(.1); bool indoors = route.Fireflies == 0 && route.Butterflies == 0 && route.FallingLeaves == 0;
            Travel("ijsdal"); var from = world.Position; for (int i = 1; i <= 5; i++) { world.Teleport(from + new Vector2(20 * i, 0)); route.Tick(.05); }
            bool prints = route.Footprints == 5; world.Teleport(from + new Vector2(400, 0)); route.Tick(.05); prints &= route.Footprints == 5; route.Tick(6.5); bool melted = route.Footprints == 0;
            Travel("village"); var dry = world.Position; for (int i = 1; i <= 4; i++) { world.Teleport(dry + new Vector2(20 * i, 0)); route.Tick(.05); } bool noPrints = route.Footprints == 0;
            Travel("lake"); var water = WaterModel.Describe("lake").OrderByDescending(f => f.Cells.Count).First(); var middle = water.Cells[water.Cells.Count / 2];
            world.Teleport(new Vector2(middle.X * 32 + 16, middle.Y * 32 + 16)); int ringsBefore = route.RingsStarted; bool airborne = false;
            for (int i = 0; i < 400 && route.FishJumps < 1; i++) { route.Tick(.05); } for (int i = 0; i < 30; i++) { airborne |= route.FishJumping; route.Tick(.05); }
            var a = new Vector2(10, 100); var b = new Vector2(30, 104);
            bool fish = route.FishJumps >= 1 && airborne && route.RingsStarted >= ringsBefore + 2 && RouteWorldController.FishAt(a, b, 0) == a && RouteWorldController.FishAt(a, b, RouteWorldController.FishJumpTime) == b
                && Mathf.Abs(RouteWorldController.FishAt(a, b, RouteWorldController.FishJumpTime / 2).y - (102 - RouteWorldController.FishJumpHeight)) < .01f;
            route.LivingWorldEnabled = false; route.FeelEffectsEnabled = false; route.AtmosphereEnabled = false; route.Tick(.1); bool lifeless = route.Fireflies == 0 && route.Butterflies == 0 && route.Footprints == 0 && !route.FishJumping;
            if (!(livingOff && belongs && night && daytime && forestLeaves && indoors && prints && melted && noPrints && fish && lifeless)) Detail("living", ("off", livingOff), ("belongs", belongs), ("night", night), ("day", daytime), ("leaves", forestLeaves), ("indoors", indoors), ("prints", prints), ("count", route.Footprints), ("melted", melted), ("noPrints", noPrints), ("fish", fish), ("jumps", route.FishJumps), ("airborne", airborne), ("lifeless", lifeless), ("fireflies", route.Fireflies), ("butterflies", route.Butterflies));
            check("completion_native_living_world_life_footprints_and_fish", livingOff && belongs && night && daytime && forestLeaves && indoors && prints && melted && noPrints && fish && lifeless && captures == 7);

            // --- The settings screen: your profile's language and sound, and the switches of this computer ---
            // What a player on this computer stored in the real game is theirs: the proof only has to leave it exactly as it was.
            string storedBefore = String.Join(";", GameSettings.Keys.Select(key => PlayerPrefs.HasKey(GameSettings.Prefix + key) ? key + "=" + PlayerPrefs.GetInt(GameSettings.Prefix + key) : key));
            Travel("village"); bool untouched = GameSettings.MemoryOnly && GameSettings.Rumble && GameSettings.CameraLead && GameSettings.Sparks && GameSettings.LivingWorld && GameSettings.MovingWater && !GameSettings.Fullscreen;
            route.OpenPause(); route.ActivatePause(9); var settings = route.Settings;
            bool shown = route.Modal == "settings" && settings.IsOpen && settings.Rows.Count == 11 && settings.Rows[0].Id == "language" && settings.Rows[10].Id == "close" && !settings.Rows.Any(row => row.Id == "pixel_art" || row.Id == "warm_style" || row.Id == "outlines");
            yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); shown &= settings.Draws > 0 && settings.LayoutFits; Capture("settings");
            settings.Move(-1); bool wrapsRows = settings.Selected == 10; settings.Move(1); wrapsRows &= settings.Selected == 0;
            route.FeelEffectsEnabled = true; route.LivingWorldEnabled = true; route.WaterEffectsEnabled = true; route.CloseModal(); route.OpenSettings();
            settings.Select("rumble"); settings.Change(1); route.CloseModal(); route.OnPlayerHurt(2); bool noRumble = !GameSettings.Rumble && route.RumbleTime == 0; GameSettings.Toggle("rumble"); route.OnPlayerHurt(2); bool rumbleBack = route.RumbleTime > 0; route.Tick(1);
            GameSettings.Toggle("sparks"); route.OnEnemyHit(world.Position); bool noSparks = route.ActiveEffects == 0; GameSettings.Toggle("sparks"); route.OnEnemyHit(world.Position); bool sparksBack = route.ActiveEffects == 1; route.Tick(1);
            state.DayCount = 0; state.DayTime = .8; route.Tick(.1); bool alive = route.Fireflies > 0; GameSettings.Toggle("living_world"); route.Tick(.1); bool quietWorld = !route.LivingWorldEnabled && route.Fireflies == 0; GameSettings.Toggle("living_world"); route.Tick(.1); alive &= route.Fireflies > 0; state.DayTime = .3;
            GameSettings.Toggle("moving_water"); bool stillWater = !route.WaterEffectsEnabled; GameSettings.Toggle("moving_water"); stillWater &= route.WaterEffectsEnabled;
            GameSettings.Toggle("camera_lead"); route.Tick(.1); bool noLead = !GameSettings.CameraLead && route.CameraLead == Vector2.zero; GameSettings.Toggle("camera_lead");
            bool windowBefore = Screen.fullScreen; GameSettings.Toggle("fullscreen"); bool windowLeftAlone = GameSettings.Fullscreen && Screen.fullScreen == windowBefore; GameSettings.Toggle("fullscreen");
            route.OpenSettings(); string wasLocale = route.Locale; settings.Select("language"); settings.Change(1); bool language = route.Locale != wasLocale && settings.Label("language").Contains(route.Locale == "en" ? "English" : "Nederlands"); settings.Change(1); language &= route.Locale == wasLocale;
            double music = route.Persistence.Preferences.MusicVolume; settings.Select("music"); settings.Change(music > 0 ? -1 : 1); bool volume = Math.Abs(route.Persistence.Preferences.MusicVolume - (music > 0 ? music - .1 : .1)) < 1e-9; settings.Change(music > 0 ? 1 : -1); volume &= Math.Abs(route.Persistence.Preferences.MusicVolume - music) < 1e-9;
            for (int i = 0; i < 14; i++) settings.Change(1); bool capped = route.Persistence.Preferences.MusicVolume == 1; for (int i = 0; i < 10 - (int)Math.Round(music * 10); i++) settings.Change(-1); capped &= Math.Abs(route.Persistence.Preferences.MusicVolume - music) < 1e-9;
            bool wasMuted = route.Persistence.Preferences.Muted; settings.Select("mute"); settings.Change(1); bool mute = route.Persistence.Preferences.Muted != wasMuted; settings.Change(1); mute &= route.Persistence.Preferences.Muted == wasMuted;
            settings.Select("close"); settings.Change(1); bool backToPause = route.Modal == "pause" && !settings.IsOpen; route.CloseModal();
            bool nothingStored = storedBefore == String.Join(";", GameSettings.Keys.Select(key => PlayerPrefs.HasKey(GameSettings.Prefix + key) ? key + "=" + PlayerPrefs.GetInt(GameSettings.Prefix + key) : key)) && GameSettings.Changes == 12;
            route.FeelEffectsEnabled = false; route.LivingWorldEnabled = false; route.WaterEffectsEnabled = false; route.Tick(.1);
            if (!(untouched && shown && wrapsRows && noRumble && rumbleBack && noSparks && sparksBack && alive && quietWorld && stillWater && noLead && windowLeftAlone && language && volume && capped && mute && backToPause && nothingStored)) Detail("settings", ("untouched", untouched), ("shown", shown), ("wraps", wrapsRows), ("noRumble", noRumble), ("rumbleBack", rumbleBack), ("noSparks", noSparks), ("sparksBack", sparksBack), ("alive", alive), ("quietWorld", quietWorld), ("stillWater", stillWater), ("noLead", noLead), ("window", windowLeftAlone), ("language", language), ("volume", volume), ("capped", capped), ("mute", mute), ("pause", backToPause), ("stored", nothingStored), ("changes", GameSettings.Changes));
            check("completion_native_settings_screen_and_switches", untouched && shown && wrapsRows && noRumble && rumbleBack && noSparks && sparksBack && alive && quietWorld && stillWater && noLead && windowLeftAlone && language && volume && capped && mute && backToPause && nothingStored && captures == 8);

            // --- Unity-owned story: a new talk for someone who already lives here, a dialogue with a choice and a quest ---
            Travel("village"); route.CloseModal(); var story = route.Story; var originalStory = story.Catalogs;
            bool plainStory = originalStory.Require("quests").Entries.Count == 33 && originalStory.Require("dialogues").Entries.Count == 244 && ReferenceEquals(story.Catalogs, originalStory);
            int bramRules = originalStory.Require("npcs").Require("bram").Require("rules").Items.Count;
            ContentExtensions.UseForTest("{\"schema\":\"bluemap.unity.extensions.v1\",\"dialogues\":{\"ext_bram_vraag\":{\"speaker\":\"Oudste Bram\",\"lines\":[\"Proefvraag van Unity.\"],\"choices\":[{\"text\":\"Ik doe het.\",\"do\":[[\"start_quest\",\"ext_proef\"]],\"next\":\"ext_bram_dank\"},{\"text\":\"Nu niet.\"}]},\"ext_bram_dank\":{\"speaker\":\"Oudste Bram\",\"lines\":[\"Proefdank van Unity.\"],\"do\":[[\"set_flag\",\"ext_begonnen\"]]}},\"quests\":{\"ext_proef\":{\"title\":\"Proefopdracht van Unity\",\"steps\":[{\"text\":\"Proefstap een.\",\"advance_if\":[[\"flag\",\"ext_stap\"]]},{\"text\":\"Proefstap twee.\"}]}},\"npcRules\":{\"bram\":[{\"if\":[[\"flag\",\"ext_vraag\"]],\"talk\":\"ext_bram_vraag\"}]},\"translations\":{\"Proefopdracht van Unity\":\"Unity test quest\",\"Proefstap een.\":\"Test step one.\"}}");
            var extended = story.Catalogs; var rulesNow = extended.Require("npcs").Require("bram").Require("rules").Items;
            bool layered = extended.Require("quests").Entries.Count == 34 && extended.Require("dialogues").Entries.Count == 246 && rulesNow.Count == bramRules + 1 && rulesNow[0].Require("talk").AsString() == "ext_bram_vraag"
                && extended.Require("quests").TryGet("main", out _) && extended.Require("npcs").Entries.Count == 35 && ReferenceEquals(story.Catalogs, extended);
            bool usual = story.Talk("bram") && story.Dialogue != null && !story.Dialogue.Id.StartsWith("ext_", StringComparison.Ordinal); story.CloseDialogue();
            state.SetFlag("ext_vraag", true); bool asked = story.Talk("bram") && story.Dialogue != null && story.Dialogue.Id == "ext_bram_vraag" && story.Dialogue.Lines[0] == "Proefvraag van Unity.";
            for (int i = 0; i < 4 && story.Dialogue != null && !story.Dialogue.ChoicesReady; i++) story.Advance();
            bool choice = story.Dialogue != null && story.Dialogue.ChoicesReady && story.Dialogue.Choices.Count == 2 && story.Choose(0);
            bool accepted = story.QuestState("ext_proef") == "active" && story.Dialogue != null && story.Dialogue.Id == "ext_bram_dank";
            for (int i = 0; i < 4 && story.Dialogue != null; i++) story.Advance(); accepted &= story.Dialogue == null && state.Flag("ext_begonnen");
            bool steps = story.QuestText("ext_proef").Contains("Proefstap een.") && story.QuestStep("ext_proef") == 0; state.SetFlag("ext_stap", true); story.RefreshQuests();
            steps &= story.QuestStep("ext_proef") == 1 && story.QuestText("ext_proef").Contains("Proefstap twee.");
            if (route.Locale != "nl") route.ToggleLanguage(); bool dutchTitle = story.QuestTitle("ext_proef") == "Proefopdracht van Unity"; route.ToggleLanguage(); route.Tick(0);
            bool englishTitle = route.Story.QuestTitle("ext_proef") == "Unity test quest"; route.ToggleLanguage(); route.Tick(0);
            bool storyKept = route.Save() && route.Reload(false); route.Tick(0); state = route.Gameplay.State; story = route.Story;
            storyKept &= story.QuestState("ext_proef") == "active" && story.QuestStep("ext_proef") == 1 && state.Flag("ext_begonnen");
            var storyBack = importer.Import(LegacySaveExporter.Export(state.Snapshot()).SaveJson).State; bool storyToGodot = storyBack.Get("quests").TryGet("ext_proef", out _) && storyBack.Flag("ext_begonnen");
            bool finished = story.FinishQuest("ext_proef") && story.QuestState("ext_proef") == "done";
            ContentExtensions.Suspended = true; bool suspended = story.Catalogs.Require("quests").Entries.Count == 33; ContentExtensions.Suspended = false; suspended &= story.Catalogs.Require("quests").Entries.Count == 34;
            bool noStranger = false; try { ContentExtensions.UseForTest("{\"schema\":\"bluemap.unity.extensions.v1\",\"dialogues\":{\"ext_a\":{\"lines\":[\"Dag\"]}},\"npcRules\":{\"niemand\":[{\"if\":[[\"flag\",\"x\"]],\"talk\":\"ext_a\"}]}}"); var ignoredStory = story.Catalogs; } catch (FormatException) { noStranger = true; }
            bool noTakeover = false; try { ContentExtensions.UseForTest("{\"schema\":\"bluemap.unity.extensions.v1\",\"dialogues\":{\"ext_a\":{\"lines\":[\"Dag\"]}},\"npcRules\":{\"bram\":[{\"talk\":\"ext_a\"}]}}"); } catch (FormatException) { noTakeover = true; }
            bool noQuestReplace = false; try { ContentExtensions.UseForTest("{\"schema\":\"bluemap.unity.extensions.v1\",\"quests\":{\"main\":{\"title\":\"Nep\",\"steps\":[{\"text\":\"Nep\"}]}}}"); var ignoredQuests = story.Catalogs; } catch (FormatException) { noQuestReplace = true; }
            ContentExtensions.UseForTest(null); bool storyRestored = ReferenceEquals(story.Catalogs, originalStory);
            state.Set("quests", InventoryModel.Replace(state.Get("quests"), "ext_proef", FoundationValue.Integer(0), true)); foreach (string flag in new[] { "ext_vraag", "ext_begonnen", "ext_stap" }) state.Set("flags", InventoryModel.Replace(state.Get("flags"), flag, FoundationValue.Boolean(false), true));
            storyRestored &= route.Save() && !state.Get("quests").TryGet("ext_proef", out _);
            if (!(plainStory && layered && usual && asked && choice && accepted && steps && dutchTitle && englishTitle && storyKept && storyToGodot && finished && suspended && noStranger && noTakeover && noQuestReplace && storyRestored)) Detail("story-layer", ("plain", plainStory), ("layered", layered), ("usual", usual), ("asked", asked), ("choice", choice), ("accepted", accepted), ("steps", steps), ("dutch", dutchTitle), ("english", englishTitle), ("kept", storyKept), ("godot", storyToGodot), ("finished", finished), ("suspended", suspended), ("stranger", noStranger), ("takeover", noTakeover), ("replace", noQuestReplace), ("restored", storyRestored));
            check("completion_native_unity_owned_dialogue_quest_and_talk", plainStory && layered && usual && asked && choice && accepted && steps && dutchTitle && englishTitle && storyKept && storyToGodot && finished && suspended && noStranger && noTakeover && noQuestReplace && storyRestored);

            // --- The chosen look: the warm story picture and a thin line around figures and enemies, part of style 2 and always on (0.75) ---
            Travel("village"); route.AtmosphereEnabled = false; state.DayTime = .3; route.Tick(.1);
            // No setting any more: no key, no row, and the settings refuse the old keys, so nothing a player does can turn the look off.
            bool NoSetting(string key) { if (GameSettings.Keys.Contains(key) || route.Settings.Rows.Any(row => row.Id == key)) return false; try { GameSettings.Set(key, false); return false; } catch (ArgumentException) { return true; } }
            bool plainLook = route.StyleEnabled && route.WarmStoryActive && route.OutlinesActive && NoSetting("warm_style") && NoSetting("outlines");
            float[] Measure()
            {
                var image = ScreenCapture.CaptureScreenshotAsTexture();
                try { var centre = image.GetPixels(456, 224, 240, 200); var edge = image.GetPixels(4, 130, 56, 130); return new[] { centre.Average(p => p.r - p.b), centre.Average(p => (p.r + p.g + p.b) / 3f), edge.Average(p => (p.r + p.g + p.b) / 3f) }; }
                finally { UnityEngine.Object.Destroy(image); }
            }
            // The warm light is measured against the same style-2 art with the effect held off for a moment: only the proof can do that,
            // and the next tick of the adventure puts it back on by itself.
            // The HUD cards of style 2 are opaque wood: they are hidden while the world picture is measured, so only the art is compared.
            route.Hud.LayoutProofActive = true; var warmEffect = route.Camera.GetComponent<WarmStoryEffect>();
            route.Tick(.6); if (warmEffect != null) warmEffect.Active = false; bool heldOff = warmEffect != null && !route.WarmStoryActive; yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); var lookBefore = Measure();
            route.Tick(.6); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); var lookAfter = Measure(); Capture("style"); route.Hud.LayoutProofActive = false;
            bool warmer = lookAfter[0] > lookBefore[0] + .008f, corners = lookAfter[2] / lookAfter[1] < lookBefore[2] / lookBefore[1] * .97f;
            bool effect = route.WarmStoryActive && route.WarmStoryReady && route.WarmStoryApplied > 0;
            // The player and the residents carry the line. Dark copies are drawn only behind pictures without lines of their own (style-2
            // sheets draw their own coloured lines), so the number of copies follows how many such pictures are left; every copy is counted.
            // Copies of a figure that was switched inactive keep their last count, so inactive figures are searched as well.
            var copyNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(node => node.enabled && node.gameObject.name == "outline").ToArray();
            bool figureLines = route.OutlinesActive && route.OutlinedFigures >= 2 && copyNodes.Length == route.OutlineCopiesShown && copyNodes.All(node => node.sprite != null && !FigureOutline.OwnLines(node.sprite));
            // The warm picture cannot be switched off: no setting for it, and held off by force it is back on after one tick.
            bool lookSwitch = heldOff && NoSetting("warm_style") && route.WarmStoryActive; if (warmEffect != null) { warmEffect.Active = false; warmEffect.enabled = false; } route.Tick(.1); lookSwitch &= route.WarmStoryActive && warmEffect != null && warmEffect.enabled;
            // The lines cannot be switched off either, and a picture without its own lines really gets its four dark copies.
            FigureOutline.Enabled = false; route.Tick(.1); bool lineSwitch = route.OutlinesActive && NoSetting("outlines") && route.WarmStoryActive;
            var lineProbe = new GameObject("probe line figure"); lineProbe.transform.position = new Vector3(-1000, -1000, 0); var lineSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(.5f, .5f), 32);
            lineProbe.AddComponent<SpriteRenderer>().sprite = lineSprite; var lineOutline = lineProbe.AddComponent<FigureOutline>(); lineOutline.OwnOnly = true; yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            int lineCopies = lineOutline.Visible; lineSwitch &= lineCopies == 4; UnityEngine.Object.Destroy(lineProbe); UnityEngine.Object.Destroy(lineSprite);
            // Still all on after leaving the village and coming back: every map shows the whole look.
            Travel("shop"); route.Tick(.1); bool plainAgain = route.StyleEnabled && route.WarmStoryActive && route.OutlinesActive && route.PixelPictureActive;
            Travel("village"); route.Tick(.1); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); plainAgain &= route.StyleEnabled && route.WarmStoryActive && route.OutlinesActive && route.PixelPictureActive;
            if (!(plainLook && warmer && corners && effect && figureLines && lookSwitch && lineSwitch && plainAgain)) Detail("style", ("plain", plainLook), ("warmer", warmer), ("corners", corners), ("effect", effect), ("ready", route.WarmStoryReady), ("applied", route.WarmStoryApplied), ("lines", figureLines), ("figures", route.OutlinedFigures), ("copies", route.OutlineCopiesShown), ("found", copyNodes.Length), ("held", heldOff), ("lineCopies", lineCopies), ("lookSwitch", lookSwitch), ("lineSwitch", lineSwitch), ("again", plainAgain), ("before", String.Join("/", lookBefore.Select(v => v.ToString("0.000")))), ("after", String.Join("/", lookAfter.Select(v => v.ToString("0.000")))));
            check("completion_native_warm_story_look_and_figure_outlines", plainLook && warmer && corners && effect && figureLines && lookSwitch && lineSwitch && plainAgain && captures == 9);

            // --- The new pixel-art look, step 1: the picture at whole multiples, the switch and the sheets ---
            var p648 = PixelPicture.For(1152, 648); var p720 = PixelPicture.For(1280, 720); var p1080 = PixelPicture.For(1920, 1080); var p1440 = PixelPicture.For(2560, 1440); var p2160 = PixelPicture.For(3840, 2160);
            // Style 2: about 640 x 360 drawn pixels of 32 per tile, at whole multiples.
            bool wholeMultiples = p648.Scale == 2 && p720.Scale == 2 && p1080.Scale == 3 && p1440.Scale == 4 && p2160.Scale == 6 && p648.OrthographicSize == 5.0625f && p648.SourceViewHeight == 324f
                && p720.OrthographicSize == 5.625f && p1080.OrthographicSize == 5.625f && p1440.OrthographicSize == 5.625f && p2160.OrthographicSize == 5.625f && p1080.Width == 640 && p1080.Height == 360 && p2160.Width == 640;
            // Style 2 is on by default: right after a Travel the picture is at whole multiples already, and there is no setting for it.
            bool pixelOnByDefault = route.StyleEnabled && !GameSettings.Keys.Contains("pixel_art") && route.PixelPictureActive && route.PixelScale > 0;
            route.Tick(.1); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            Vector3 eye = route.Camera.transform.position;
            bool pixelOn = route.PixelPictureActive && route.PixelScale == 2 && route.Camera.orthographicSize == 5.0625f && Mathf.Abs(eye.x * 32 - Mathf.Round(eye.x * 32)) < .001f && Mathf.Abs(eye.y * 32 - Mathf.Round(eye.y * 32)) < .001f;
            // Step 2: with the new look on, grass, path and water are drawn anew over the original tiles.
            var ground = route.PixelGround; var groundNodes = ground == null || ground.Root == null ? new SpriteRenderer[0] : ground.Root.GetComponentsInChildren<SpriteRenderer>();
            bool groundOn = ground != null && ground.Ground > 100 && ground.Joined > 10 && ground.Details > 0 && ground.Pages >= 1 && groundNodes.Length == ground.Ground + ground.Details + ground.Standing
                && groundNodes.All(node => node.sprite != null && node.sprite.texture.filterMode == FilterMode.Point && (node.sortingOrder == PixelTerrain.GroundOrder || node.sortingOrder == PixelTerrain.DetailOrder || node.sortingOrder >= 0));
            // Step 3: the objects that are part of the map are drawn anew too, and every ordinary tree shows the new tree.
            int newTrees = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(node => node.sprite != null && node.sprite.name.StartsWith("objects:tree:", StringComparison.Ordinal));
            int roofTiles = groundNodes.Count(node => node.sprite.name.StartsWith("objects:roof:", StringComparison.Ordinal)), wallTiles = groundNodes.Count(node => node.sprite.name.StartsWith("objects:wall:", StringComparison.Ordinal));
            int fronts = groundNodes.Count(node => node.sprite.name == "objects:window:0" || node.sprite.name == "objects:door:0"), bridgeTiles = groundNodes.Count(node => node.sprite.name.StartsWith("objects:bridge:", StringComparison.Ordinal));
            // The loose drawings of the village: the landmark layer over the houses, the lanterns, signs, fountain and save stones.
            // Loose pictures are stored at 1x, 32 per tile (since 0.75; twice as large at 64 per tile until 0.74): as large in the world as the captures.
            var looseNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null && node.sprite.name.StartsWith("loose:", StringComparison.Ordinal)).ToArray();
            bool looseOn = route.PixelLoose >= 15 && looseNodes.Any(node => node.sprite.rect.width == 68 && node.sprite.rect.height == 74) && looseNodes.Length == route.PixelLoose && looseNodes.Any(node => node.sprite.rect.width == 1060 && node.sprite.rect.height == 670)
                && looseNodes.All(node => node.sprite.pixelsPerUnit == 32 && node.sprite.texture.filterMode == FilterMode.Point);
            int looseShown = route.PixelLoose;
            // The hero of the new look: one sheet per direction; facing right mirrors the left-facing pictures.
            Vector2 heroFacing = world.Motor.Facing;
            world.Motor.Facing = Vector2.right; world.UpdateAppearance(); bool heroRight = world.PixelHero.StartsWith("hero:left:", StringComparison.Ordinal) && world.PixelHeroMirrored;
            world.Motor.Facing = Vector2.left; world.UpdateAppearance(); bool heroLeft = world.PixelHero.StartsWith("hero:left:", StringComparison.Ordinal) && !world.PixelHeroMirrored;
            world.Motor.Facing = Vector2.down; world.UpdateAppearance(); bool heroUp = world.PixelHero.StartsWith("hero:up:", StringComparison.Ordinal);
            world.Motor.Facing = Vector2.up; world.UpdateAppearance(); bool heroDown = world.PixelHero.StartsWith("hero:down:", StringComparison.Ordinal) && !world.PixelHeroMirrored;
            world.Motor.Facing = heroFacing; world.UpdateAppearance(); string heroShown = route.PixelHero;
            yield return new WaitForEndOfFrame();
            var heroNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null && node.sprite.name.StartsWith("hero:", StringComparison.Ordinal)).ToArray();
            bool heroOn = heroRight && heroLeft && heroUp && heroDown && heroNodes.Length == 1 && heroNodes[0].sprite.rect.width == 64 && heroNodes[0].sprite.rect.height == 96
                && heroNodes[0].sprite.pixelsPerUnit == 32 && heroNodes[0].sprite.texture.filterMode == FilterMode.Point;
            // The villagers of the new look: as tall as the hero, standing on their feet.
            var peopleNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.enabled && node.sprite != null && node.sprite.name.StartsWith("people:", StringComparison.Ordinal)).ToArray();
            bool peopleOn = peopleNodes.Length >= 3 && peopleNodes.Any(node => node.sprite.name.StartsWith("people:op_", StringComparison.Ordinal)) && peopleNodes.Select(node => node.sprite.name.Split(':')[1]).Distinct().Count() >= 3
                && peopleNodes.All(node => node.sprite.rect.width == 64 && node.sprite.rect.height == 96 && node.sprite.pixelsPerUnit == 32 && node.sprite.texture.filterMode == FilterMode.Point);
            // The first creatures of the new look: each frame as large as its original cell (stored at 1x) at twice the density, like the original under its scale of 2, so nothing changes size.
            string[] foeNames = { "slime", "slime_red", "slime_blue", "bat", "trail_hare", "trail_moth", "trail_gull", "trail_fox", "npc_muis", "zandhaas", "woestijnvos", "moerasvors", "waterslang", "slime_spitter", "mage", "prism_moth", "skeleton",
                "rf_listener", "rf_bramble", "lw_stalker", "lw_warden", "lw_singer", "snow_macaque", "crystal_beetle", "hb_moth", "hb_root", "cv_slinger", "cv_ram", "ad_crab", "ad_wisp", "ad_keeper", "golem", "golem_void", "king", "guardian" };
            var foeNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.enabled && node.sprite != null && node.sprite.name.StartsWith("foe:", StringComparison.Ordinal)).ToArray();
            int foeFrames = foeNames.Count(name => { var frame = BlueMapMigration.Combat.EncounterPresentation.PixelFrame(name, 0); return frame != null && frame.rect.width >= 32 && frame.rect.width == frame.rect.height && frame.pixelsPerUnit == 64 && frame.texture.filterMode == FilterMode.Point && BlueMapMigration.Combat.EncounterPresentation.PixelFrame(name, 99) != null; });
            bool foesOn = foeFrames == 35 && BlueMapMigration.Combat.EncounterPresentation.PixelFrame("no_such_creature", 0) == null && BlueMapMigration.Combat.EncounterPresentation.PixelFrame("guardian", 7).rect.width == 96 && BlueMapMigration.Combat.EncounterPresentation.PixelFrame("golem", 0).rect.width == 64 && BlueMapMigration.Combat.EncounterPresentation.PixelFrame("slime", 0, 1) == null
                && BlueMapMigration.Combat.EncounterPresentation.PixelFrame("skeleton", 3, 3) != null && BlueMapMigration.Combat.EncounterPresentation.PixelFrame("skeleton", 3, 3) != BlueMapMigration.Combat.EncounterPresentation.PixelFrame("skeleton", 3, 2)
                && BlueMapMigration.Combat.EncounterPresentation.PixelFrame("bat", 2) != BlueMapMigration.Combat.EncounterPresentation.PixelFrame("bat", 0);
            bool objectsOn = newTrees > 20 && newTrees == route.PixelTrees && roofTiles > 8 && wallTiles > 8 && fronts > 2 && fronts < wallTiles && bridgeTiles > 0;
            int groundCount = ground == null ? 0 : ground.Ground, groundJoined = ground == null ? 0 : ground.Joined, groundDetails = ground == null ? 0 : ground.Details, groundPages = ground == null ? 0 : ground.Pages;
            // The village has no creatures: go to the forest, stand beside one and look at it resting and fighting.
            string lookMap = state.MapId; Travel("forest"); route.Tick(.1);
            // The forest itself: its loose drawings and the ruin wall are the new ones.
            int forestLoose = route.PixelLoose, forestWall = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(node => node.sprite != null && node.sprite.name.StartsWith("objects:ruinwall:", StringComparison.Ordinal));
            bool forestArt = forestLoose >= 25 && forestWall == 68;
            string[] foeFirst = { "hb_root", "hb_moth", "golem", "slime_spitter" };
            var foeActor = route.Encounter.Actors.Where(actor => BlueMapMigration.Combat.EncounterPresentation.PixelFrame(actor.Text("sheet", actor.Kind), 0) != null).OrderBy(actor => { int at = Array.IndexOf(foeFirst, actor.Text("sheet", actor.Kind)); return at < 0 ? 9 : at; }).FirstOrDefault();
            if (foeActor != null) { world.Teleport(foeActor.Position + new Vector2(44, 10)); world.FocusCameraOnPlayer(); }
            route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            Func<SpriteRenderer[]> foesShown = () => UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.enabled && node.gameObject.activeInHierarchy && node.sprite != null && node.sprite.name.StartsWith("foe:", StringComparison.Ordinal)).ToArray();
            // Every drawn creature body (named after its combat address) is a foe: frame of style 2; a cell of an original sheet would be an old picture.
            Func<int> foeOriginals = () => { var bodies = new HashSet<string>(route.Encounter.Actors.Where(actor => actor.Address != null).Select(actor => "Original combat " + actor.Address), StringComparer.Ordinal);
                return UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(node => node.enabled && node.gameObject.activeInHierarchy && node.sprite != null && bodies.Contains(node.gameObject.name) && !node.sprite.name.StartsWith("foe:", StringComparison.Ordinal)); };
            int foeOld = foeOriginals();
            var foeResting = foesShown(); string foeKinds = String.Join(",", foeResting.Select(node => node.sprite.name.Split(':')[1]).Distinct().OrderBy(name => name, StringComparer.Ordinal));
            // The pixels of the original cell at twice the density (64 per unit): as large in the world as the original cell of 32 at 64 per unit.
            bool foeSized = foeResting.All(node => Mathf.Abs(node.sprite.bounds.size.x - node.sprite.rect.width / 64f) < .0001f && node.sprite.texture.filterMode == FilterMode.Point);
            route.CombatSimulationEnabled = true; route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            int foeFighting = route.Encounter.PixelFoes, foeFightNodes = foesShown().Length; foeOld += foeOriginals();
            route.CombatSimulationEnabled = false; route.Tick(.05);
            // The coast: every cell has new ground, with the sea, the beach and the boardwalk among it. The picture of the look is taken here.
            Travel("coast"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var coastNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null && node.sortingOrder == PixelTerrain.GroundOrder).ToArray();
            Func<string, int> coastKind = kind => coastNodes.Count(node => node != null && node.sprite != null && (node.sprite.name.StartsWith("terrain:" + kind + ":", StringComparison.Ordinal) || node.sprite.name == "terrain:joined:" + kind));
            int coastGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, coastSea = coastKind("sea"), coastSand = coastKind("sand"), coastPlanks = coastNodes.Count(node => node.sprite.name.StartsWith("objects:boardwalk:", StringComparison.Ordinal));
            int coastLoose = route.PixelLoose;
            bool coastArt = coastLoose >= 6 && coastGround == 58 * 36 && coastNodes.Length == coastGround && coastSea == 788 && coastSand == 272 && coastPlanks == 70 && coastKind("shore") == 107 && coastKind("dune") == 212 && coastKind("cliff") == 53;
            // The cave: every cell has new ground, the rock around the floor, crystals and stalagmites on it. The picture of the look is taken here.
            Travel("cave"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var caveNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null && node.sortingOrder == PixelTerrain.GroundOrder).ToArray();
            int caveGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, caveDetails = route.PixelGround == null ? 0 : route.PixelGround.Details, caveLoose = route.PixelLoose;
            int caveRock = caveNodes.Count(node => node.sprite.name.StartsWith("terrain:rock:", StringComparison.Ordinal));
            bool caveArt = caveGround == 48 * 36 && caveNodes.Length == caveGround && caveRock == 956 && caveDetails == 54 && caveLoose >= 4;
            // The snow: every cell has new ground, the ice among it, and every pine shows the new tree. The picture of the look is taken here.
            Travel("ijsdal"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var snowNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null && node.sortingOrder == PixelTerrain.GroundOrder).ToArray();
            Func<string, int> snowKind = kind => snowNodes.Count(node => node != null && node.sprite != null && (node.sprite.name.StartsWith("terrain:" + kind + ":", StringComparison.Ordinal) || node.sprite.name == "terrain:joined:" + kind));
            int snowGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, snowDetails = route.PixelGround == null ? 0 : route.PixelGround.Details, snowLoose = route.PixelLoose;
            int snowCells = snowKind("snow"), iceCells = snowKind("ice"), pines = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(node => node.sprite != null && node.sprite.name.StartsWith("objects:pine:", StringComparison.Ordinal));
            bool snowArt = snowGround == 50 * 36 && snowNodes.Length == snowGround && snowCells > 1400 && iceCells == 71 && pines == 374 && pines == route.PixelTrees && snowDetails > 280 && snowKind("grass") == 0 && snowLoose >= 4;
            // The desert: every cell has new ground, the sandstone and the sand among it, and every cactus is a standing drawing. The picture of the look is taken here.
            Travel("dorstvallei"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var desertNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null && node.sortingOrder == PixelTerrain.GroundOrder).ToArray();
            Func<string, int> desertKind = kind => desertNodes.Count(node => node != null && node.sprite != null && (node.sprite.name.StartsWith("terrain:" + kind + ":", StringComparison.Ordinal) || node.sprite.name == "terrain:joined:" + kind));
            int desertGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, desertDetails = route.PixelGround == null ? 0 : route.PixelGround.Details, desertLoose = route.PixelLoose;
            int desertSand = desertKind("desert"), desertStone = desertKind("sandstone"), cacti = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(node => node.sprite != null && node.sprite.name.StartsWith("objects:cactus:", StringComparison.Ordinal));
            bool desertArt = desertGround == 48 * 34 && desertNodes.Length == desertGround && desertSand == 966 && desertStone == 385 && desertKind("grass") == 34 && cacti == 11 && desertDetails == 260 && desertLoose >= 3;
            // The marsh: every cell has new ground, bog water and mud among it, every willow shows the new tree and every reed is a standing drawing. The picture of the look is taken here.
            Travel("kruipmoeras"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var marshNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null && node.sortingOrder == PixelTerrain.GroundOrder).ToArray();
            Func<string, int> marshKind = kind => marshNodes.Count(node => node != null && node.sprite != null && (node.sprite.name.StartsWith("terrain:" + kind + ":", StringComparison.Ordinal) || node.sprite.name == "terrain:joined:" + kind));
            Func<string, int> marshShown = prefix => UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(node => node.sprite != null && node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int marshGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, marshDetails = route.PixelGround == null ? 0 : route.PixelGround.Details, marshLoose = route.PixelLoose;
            int bogCells = marshKind("bog"), mudCells = marshKind("mud"), willows = marshShown("objects:willow:"), reeds = marshShown("objects:reed:");
            bool marshArt = marshGround == 48 * 34 && marshNodes.Length == marshGround && bogCells > 100 && mudCells > 200 && marshKind("grass") > 1100 && willows == 319 && willows == route.PixelTrees && reeds == 136 && marshDetails > 240;
            // The ruins: every cell is a whole new tile: floor, wall top or wall face; cracks lie on the floor and every pillar is a standing drawing. The picture of the look is taken here.
            Travel("ruins"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var vaultNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string, int> vaultShown = prefix => vaultNodes.Count(node => node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int vaultGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, vaultTiles = vaultNodes.Count(node => node.sortingOrder == PixelTerrain.GroundOrder), vaultLoose = route.PixelLoose;
            int vaultFloors = vaultShown("objects:vaultfloor"), vaultWalls = vaultShown("objects:vaultwall:"), vaultFaces = vaultShown("objects:vaultface:"), vaultCracks = vaultShown("objects:vaultcrack:"), vaultPillars = vaultShown("objects:vaultpillar:");
            bool vaultArt = vaultGround == 42 * 34 && vaultTiles == vaultGround && vaultFloors == 678 && vaultWalls + vaultFaces == 749 && vaultFaces > 20 && vaultCracks == 16 && vaultPillars == 13 && vaultShown("objects:ruinstairs:") == 1;
            // The temple hall: every cell is a whole new tile: floor, runner, wall, stairs or door, and every rune lies on its floor tile. The picture of the look is taken here.
            Travel("temple"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var templeNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string, int> templeShown = prefix => templeNodes.Count(node => node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int templeGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, templeTiles = templeNodes.Count(node => node.sortingOrder == PixelTerrain.GroundOrder), templeLoose = route.PixelLoose;
            int templeFloors = templeShown("objects:templefloor"), templeWalls = templeShown("objects:templetop:") + templeShown("objects:templeface:"), templeRunes = templeShown("objects:templerune:"), templeCarpet = templeShown("objects:templecarpet:");
            bool templeArt = templeGround == 24 * 22 && templeTiles == templeGround && templeFloors == 259 && templeWalls == 237 && templeShown("objects:templeface:") > 10 && templeRunes == 24 && templeCarpet == 29 && templeShown("objects:templestairs:") == 2 && templeShown("objects:templedoor:") == 1 && templeShown("objects:stonewall:") == 0;
            // The arena: every cell is a whole new tile: sand, wall, bench, gate or arch. The picture of the look is taken here.
            Travel("arena"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var arenaNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string, int> arenaShown = prefix => arenaNodes.Count(node => node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int arenaGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, arenaTiles = arenaNodes.Count(node => node.sortingOrder == PixelTerrain.GroundOrder), arenaLoose = route.PixelLoose;
            int arenaSand = arenaShown("objects:arenasand"), arenaWalls = arenaShown("objects:arenatop:") + arenaShown("objects:arenaface:"), arenaBenches = arenaShown("objects:arenabench:"), arenaGates = arenaShown("objects:arenagate:");
            bool arenaArt = arenaGround == 26 * 20 && arenaTiles == arenaGround && arenaSand == 198 && arenaWalls == 146 && arenaShown("objects:arenaface:") > 20 && arenaBenches == 168 && arenaGates == 6 && arenaShown("objects:arenaarch:") == 2;
            // The depths: every cell is a whole new tile: floor, wall or stairs; the rune plates lie on the floor and every crystal is a standing drawing. The picture of the look is taken here.
            Travel("depths1"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var deepNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string, int> deepShown = prefix => deepNodes.Count(node => node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int deepGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, deepTiles = deepNodes.Count(node => node.sortingOrder == PixelTerrain.GroundOrder), deepLoose = route.PixelLoose;
            int deepFloors = deepShown("objects:deepfloor"), deepWalls = deepShown("objects:deeptop:") + deepShown("objects:deepface:"), deepPads = deepShown("objects:deeppad:"), deepCrystals = deepShown("objects:deepcrystal:");
            bool deepArt = deepGround == 40 * 30 && deepTiles == deepGround && deepFloors == 551 && deepWalls == 646 && deepShown("objects:deepface:") > 20 && deepPads == 13 && deepCrystals == 26 && deepShown("objects:templestairs:") == 3;
            // The tidal hollow: every cell is a new tile: wet floor, sea wall, the sea of the coast or the boardwalk; strips lie on the sea under the stone. The picture of the look is taken here.
            Travel("tidal_hollow"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var tidalNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string, int> tidalShown = prefix => tidalNodes.Count(node => node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int tidalGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, tidalTiles = tidalNodes.Count(node => node.sortingOrder == PixelTerrain.GroundOrder);
            int tidalFloors = tidalShown("objects:tidalfloor"), tidalWalls = tidalShown("objects:tidaltop:") + tidalShown("objects:tidalface:"), tidalSea = tidalShown("terrain:sea:"), tidalPlanks = tidalShown("objects:boardwalk:"), tidalQuays = tidalShown("objects:tidalquay:"), tidalWash = tidalShown("objects:tidalwash:");
            bool tidalArt = tidalGround == 64 * 40 && tidalTiles == tidalGround && tidalFloors == 1272 && tidalWalls == 1117 && tidalShown("objects:tidalface:") > 20 && tidalSea + tidalPlanks == 171 && tidalPlanks >= 12 && tidalQuays > 0 && tidalWash > 0;
            // The rooms: every cell is a whole new tile. The library: timber wall, bookcases, parquet and the green rug. The inn: wall, bookcases and planks, with counters, beds and mats on them. The picture of the look is taken in the inn.
            Travel("library"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame();
            var studyNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string, int> studyShown = prefix => studyNodes.Count(node => node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int studyGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, studyWalls = studyShown("objects:indoortop:") + studyShown("objects:indoorface:"), studyShelves = studyShown("objects:indoorshelf:"), studyParquet = studyShown("objects:indoorparquet"), studyRug = studyShown("objects:indoorrug:");
            bool studyArt = studyGround == 24 * 14 && studyWalls == 92 && studyShelves + studyParquet == 221 && studyShelves >= 55 && studyRug == 23 && studyShown("objects:indoorcounter:") == 11 && studyShown("objects:indoormat:") == 2;
            Travel("inn"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var innNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string, int> innShown = prefix => innNodes.Count(node => node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int innGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, innTiles = innNodes.Count(node => node.sortingOrder == PixelTerrain.GroundOrder), innLoose = route.PixelLoose;
            int innWalls = innShown("objects:indoortop:") + innShown("objects:indoorface:"), innShelves = innShown("objects:indoorshelf:"), innPlanks = innShown("objects:arenawood"), innCounters = innShown("objects:indoorcounter:"), innBeds = innShown("objects:indoorbed:"), innMats = innShown("objects:indoormat:");
            bool indoorArt = studyArt && innGround == 22 * 10 && innTiles == innGround && innWalls == 71 && innShown("objects:indoorface:") > 5 && innShelves == 8 && innPlanks == 141 && innCounters == 9 && innBeds == 3 && innMats == 2 && innLoose > 0;
            // The lake: every cell has new ground; its beach is sand, and reeds, mooring posts and water lilies stand in the water. The picture of the look is taken here.
            Travel("lake"); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var lakeNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string, int> lakeShown = prefix => lakeNodes.Count(node => node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int lakeGround = route.PixelGround == null ? 0 : route.PixelGround.Ground, lakeTiles = lakeNodes.Count(node => node.sortingOrder == PixelTerrain.GroundOrder), lakeLoose = route.PixelLoose;
            int lakeSand = lakeShown("terrain:sand:") + lakeShown("terrain:joined:sand"), lakeReeds = lakeShown("objects:reed:"), lakePosts = lakeShown("objects:lakepost:"), lakeLilies = lakeShown("objects:lakelily:");
            bool lakeArt = lakeGround == 44 * 32 && lakeTiles == lakeGround && lakeSand == 152 && lakeReeds == 25 && lakePosts == 16 && lakeLilies == 28 && lakeLoose > 0;
            // The leftovers: the home stations of the village are new drawings, and a figure that is taller than its original keeps its place through its pivot. The picture of the look is taken here.
            Travel("village"); world.Teleport(new Vector2(336, 944)); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var restNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string[], int> restShown = keys => restNodes.Count(node => keys.Any(key => node.sprite.name.StartsWith("loose:node-" + key, StringComparison.Ordinal)));
            int restHives = restShown(new[] { "2deb49", "97dd19", "1c7725", "d3ae83" }), restBarrels = restShown(new[] { "1986da", "adb72b", "4a44da", "08b1c7" }), restCompost = restShown(new[] { "831ac0", "c3e74a", "f37910" }), restLoose = route.PixelLoose;
            IReadOnlyList<Sprite> restFigure = null;
            bool restArt = restLoose > 0 && PixelArtLibrary.Shared.TryFrames("loose:node-50257ebf3f7c85eef2aa", out restFigure) && restFigure[0].rect.width == 32 && restFigure[0].rect.height == 51 && restFigure[0].pivot.x == 4 && restFigure[0].pivot.y == 37;
            Debug.Log("Completion detail rest: hives=" + restHives + " barrels=" + restBarrels + " compost=" + restCompost + " loose=" + restLoose);
            // The last leftovers: the crowd of the arena is one picture of new figures, taller than its original. The picture of the look is taken here.
            Travel("arena"); world.Teleport(new Vector2(300, 170)); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            int lastCrowd = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Count(node => node.sprite != null && node.sprite.name.StartsWith("loose:node-2e80595b41861fba9b3f:", StringComparison.Ordinal)), lastLoose = route.PixelLoose;
            IReadOnlyList<Sprite> lastFigure = null;
            bool lastArt = lastLoose > 0 && PixelArtLibrary.Shared.TryFrames("loose:node-2e80595b41861fba9b3f", out lastFigure) && lastFigure[0].rect.width == 771 && lastFigure[0].rect.height == 593 && lastFigure[0].pivot.x == 4;
            Debug.Log("Completion detail last: crowd=" + lastCrowd + " loose=" + lastLoose);
            // The steam peak: its large old picture has made way; the rock shows its face under the terraces and stairs lie in the path. The picture of the look is taken here.
            Travel("steampeak"); world.Teleport(new Vector2(784, 400)); route.Tick(.1); world.FocusCameraOnPlayer(); route.Tick(.05); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var peakNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray();
            Func<string, int> peakShown = prefix => peakNodes.Count(node => node.sprite.name.StartsWith(prefix, StringComparison.Ordinal));
            int peakFaces = peakShown("objects:peakface:"), peakStairs = peakShown("objects:peakstairs:"), peakGone = peakShown("loose:node-f44d3838f755803f4e91:"), peakGround = route.PixelGround == null ? 0 : route.PixelGround.Ground;
            bool peakArt = peakGround > 4000 && peakFaces > 100 && peakStairs > 0 && peakGone == 1;
            Debug.Log("Completion detail peak: faces=" + peakFaces + " stairs=" + peakStairs + " gone=" + peakGone + " ground=" + peakGround);
            // The hero's wardrobe: the hero wears what the player chose. A dress, a wide hat, a scarf and long fair hair give another sheet in other colours; the picture of the look is taken so.
            world.Motor.Facing = Vector2.up; world.UpdateAppearance(); string wornBefore = world.PixelHeroLook; int paintedBefore = world.PixelHeroPainted;
            FoundationValue clothingBefore = state.Get("clothing"), appearanceBefore = state.Get("appearance");
            Func<string, long, FoundationValue> piece = (item, dye) => FoundationValue.Object(new Dictionary<string, FoundationValue> { { "item", FoundationValue.StringValue(item) }, { "dye", FoundationValue.Integer(dye) } });
            state.Set("clothing", FoundationValue.Object(new Dictionary<string, FoundationValue> { { "top", piece("cloth_dress", 5) }, { "hat", piece("cloth_straw_hat", 0) }, { "back", piece("cloth_scarf", 3) } }));
            state.Set("appearance", FoundationValue.Object(new Dictionary<string, FoundationValue> { { "hair", FoundationValue.StringValue("v_lang") }, { "hair_color", FoundationValue.Integer(6) } }));
            world.UpdateAppearance(); string wornDressed = world.PixelHeroLook; int paintedDressed = world.PixelHeroPainted;
            // More hair and clothing: a skirt under a tunic, a headband and a braid lay other layers together; the picture of the look is taken so.
            state.Set("clothing", FoundationValue.Object(new Dictionary<string, FoundationValue> { { "top", piece("cloth_tunic", 5) }, { "bottom", piece("cloth_skirt", 2) }, { "hat", piece("cloth_headband", 1) }, { "back", piece("cloth_scarf", 3) } }));
            state.Set("appearance", FoundationValue.Object(new Dictionary<string, FoundationValue> { { "hair", FoundationValue.StringValue("m_vlecht") }, { "hair_color", FoundationValue.Integer(6) } }));
            world.UpdateAppearance(); string wornSecond = world.PixelHeroLook; int paintedSecond = world.PixelHeroPainted;
            yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var wornNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null && node.sprite.name.StartsWith("hero:", StringComparison.Ordinal)).ToArray();
            int wornBlue = wornNodes.Length == 1 && wornNodes[0].sprite.texture.isReadable ? wornNodes[0].sprite.texture.GetPixels32().Count(pixel => pixel.a == 255 && pixel.b > pixel.r + 40 && pixel.b > pixel.g + 20) : -1;
            bool wornShown = wornNodes.Length == 1 && wornNodes[0].sprite.name.StartsWith("hero:down:", StringComparison.Ordinal) && wornNodes[0].sprite.texture.name == "hero-wardrobe" && wornNodes[0].sprite.rect.width == 64 && wornNodes[0].sprite.rect.height == 96
                && wornNodes[0].sprite.pixelsPerUnit == 32 && wornNodes[0].sprite.texture.filterMode == FilterMode.Point && wornNodes[0].sprite.texture.width == 1792 && wornNodes[0].sprite.texture.height == 288;
            // The icons: things laid on the ground show the icon of the new look (16 px at 1x, 32 per unit), twice enlarged like the original; the bag draws its icons in the new look, a whole number of times enlarged.
            var iconArt = world.RoutePresentation; string[] iconItems = { "potion", "sword_iron", "prof_copper_ore", "or_pumpkin", "gear_iron_armor", "heart" }; int iconsBefore = iconArt.PixelPickups;
            for (int i = 0; i < iconItems.Length; i++) iconArt.SpawnPickup("probe-icon/" + i, iconItems[i], world.Position + new Vector2(-100 + i * 40, 76));
            var iconNodes = Enumerable.Range(0, iconItems.Length).Select(i => iconArt.Objects.TryGetValue("probe-icon/" + i, out var node) ? node.GetComponent<SpriteRenderer>() : null).ToArray();
            string iconNames = string.Join(",", iconNodes.Select(node => node == null || node.sprite == null ? "-" : node.sprite.name));
            bool iconShown = iconArt.PixelPickups == iconsBefore + 6 && iconNodes.All(node => node != null && node.sprite.rect.width == 16 && node.sprite.rect.height == 16 && node.sprite.pixelsPerUnit == 32 && node.sprite.texture.filterMode == FilterMode.Point && node.transform.localScale == Vector3.one * 2);
            FoundationValue bagBefore = state.Get("inventory"); int iconsDrawnBefore = BlueMapMigration.Completion.PixelIcons.Drawn;
            state.Set("inventory", FoundationValue.Object(new Dictionary<string, FoundationValue> { { "potion", FoundationValue.Integer(3) }, { "sword_iron", FoundationValue.Integer(1) }, { "prof_copper_ore", FoundationValue.Integer(5) }, { "or_pumpkin", FoundationValue.Integer(2) } }));
            route.OpenInventory(); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            int iconsDrawn = BlueMapMigration.Completion.PixelIcons.Drawn - iconsDrawnBefore; Rect iconPlace = BlueMapMigration.Completion.PixelIcons.LastScreenPlace; int iconUnit = BlueMapMigration.Completion.PixelUi.U; Func<float, float, bool> onGrid = (value, step) => Mathf.Abs(value / step - Mathf.Round(value / step)) < .001f; string iconLast = BlueMapMigration.Completion.PixelIcons.LastName;
            route.CloseModal(); state.Set("inventory", bagBefore); yield return new WaitForEndOfFrame();
            bool iconMenu = iconsDrawn >= 4 && iconLast.StartsWith("icon:", StringComparison.Ordinal) && iconPlace.width > 0 && iconPlace.width == iconPlace.height && onGrid(iconPlace.width, 16 * iconUnit) && onGrid(iconPlace.x, iconUnit) && onGrid(iconPlace.y, iconUnit)
                && BlueMapMigration.Completion.PixelIcons.Sprite("items_beroepen", 64) != null && BlueMapMigration.Completion.PixelIcons.Sprite("items", 99) == null;
            // What the hero holds: the bow and the sword of the new look, in the picture of the direction aimed at, never turned. The picture of the look shows the swing.
            bool handCombat = route.CombatSimulationEnabled; route.CombatSimulationEnabled = true; var fighter = world.Combat.Player; Vector2 attackBefore = fighter.AttackDirection, bowBefore = fighter.BowDirection; bool comboBefore = fighter.ComboSweep; string weaponNow = state.Get("weapon").AsString();
            Func<string, SpriteRenderer[]> held = prefix => UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.enabled && node.gameObject.activeInHierarchy && node.sprite != null && node.sprite.name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            fighter.BowAnim = .25; fighter.BowDirection = Vector2.left; world.UpdateAppearance(); string bowShown = world.PixelBow; var bowNodes = held("hand:bow:"); Vector2 bowAt = world.PixelBowAt; bool bowMirrored = world.PixelHeroMirrored && world.PixelHero.StartsWith("hero:down:act", StringComparison.Ordinal);
            bool bowArt = bowShown == "hand:bow:rest:12" && bowNodes.Length == 1 && bowNodes[0].sprite.rect.width == 56 && bowNodes[0].transform.localRotation == Quaternion.identity && bowNodes[0].sprite.texture.filterMode == FilterMode.Point;
            fighter.BowAnim = 0; fighter.ComboSweep = true; fighter.AttackDirection = Vector2.right; fighter.AttackTimer = .09; world.UpdateAppearance(); string comboShown = world.PixelSword;
            // Seen from the front the hero aims left over his other shoulder: he is mirrored, and the arm starts left of his middle.
            fighter.AttackDirection = Vector2.left; fighter.AttackTimer = .09; world.UpdateAppearance(); bool armLeft = world.PixelHeroMirrored && world.PixelSwordAt.x < -.05f && bowMirrored && bowAt.x < -.05f && bowAt.y > .15f;
            fighter.ComboSweep = false; fighter.AttackDirection = new Vector2(1, .4f).normalized; fighter.AttackTimer = .09; world.UpdateAppearance(); string swordShown = world.PixelSword; var swordNodes = held("hand:sword:"); Vector2 swordAt = world.PixelSwordAt;
            bool swordArt = comboShown == "hand:sword:" + weaponNow + ":true:0" && swordShown.StartsWith("hand:sword:" + weaponNow + ":false:", StringComparison.Ordinal) && swordNodes.Length == 1 && swordNodes[0].transform.localRotation == Quaternion.identity
                && swordNodes[0].sprite.pixelsPerUnit == 32 && swordNodes[0].sprite.texture.filterMode == FilterMode.Point && held("hand:bow:").Length == 0
                // The arm starts at the shoulder: right of and above the hero's middle, on whole pixels.
                && armLeft && !world.PixelHeroMirrored && swordAt.x > .1f && swordAt.y > .1f && Mathf.Abs(swordAt.x * 64 - Mathf.Round(swordAt.x * 64)) < .001f && Mathf.Abs(swordAt.y * 64 - Mathf.Round(swordAt.y * 64)) < .001f;
            // The effects: the lines of a technique being prepared (the bar over the hero and the line of the aim) are painted on the pixel grid in colours of the palette; the faint one as a checkerboard.
            string phaseBefore = fighter.Phase; FoundationValue profileBefore = fighter.Profile; double elapsedBefore = fighter.Elapsed; bool rangedBefore = fighter.Ranged; Vector2 techniqueBefore = fighter.TechniqueDirection;
            fighter.Phase = "prepare"; fighter.Profile = FoundationValue.Object(new Dictionary<string, FoundationValue> { { "mode", FoundationValue.StringValue("probe") }, { "windup", FoundationValue.Number(1) } }); fighter.Elapsed = .6; fighter.Ranged = true; fighter.TechniqueDirection = new Vector2(1, .4f).normalized;
            fighter.AttackTimer = .09; world.UpdateAppearance(); int fxStrokes = world.PixelStrokes, fxPixels = world.PixelLinePixels; bool fxPalette = world.PixelLinesInPalette;
            bool fxLines = !UnityEngine.Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None).Any(line => line.gameObject.activeInHierarchy && line.name == "Original player technique draw");
            // What flies: one of every kind laid around the hero and drawn without letting time pass. Each shows its new picture in the frame of its direction, never turned, on whole pixels.
            var shotField = route.Encounter; var shotList = new List<BlueMapMigration.Combat.EncounterProjectile>(); string shotNames = ""; bool shotStraight = false;
            if (shotField != null)
            {
                Vector2 heroAt = world.Position; string[] shotKinds = { "arrow", "rock", "slimeball", "arcane_orb", "guardian_shard", "cv_thorn" };
                for (int i = 0; i < shotKinds.Length; i++) shotList.Add(shotField.SpawnProjectile(shotKinds[i], heroAt + new Vector2(-100 + i * 40, -44), new Vector2(1, .4f), .001f, 0, "probe"));
                shotField.SpawnArrow(new BlueMapMigration.Combat.CombatArrow { Position = heroAt + new Vector2(-60, 40), Direction = Vector2.left, Speed = 0, Damage = 0, MaxRange = 100, LaunchDistance = 0 }); shotList.Add(shotField.Projectiles[shotField.Projectiles.Count - 1]);
                shotField.Redraw(); shotNames = string.Join(",", shotField.PixelShots); var shotNodes = held("shot:");
                shotStraight = shotNodes.Length == 7 && shotNodes.All(node => node.transform.localRotation == Quaternion.identity && node.transform.localScale == Vector3.one && node.sprite.rect.width == 32 && node.sprite.pixelsPerUnit == 32 && node.sprite.texture.filterMode == FilterMode.Point
                    && Mathf.Abs(node.transform.localPosition.x * 64 - Mathf.Round(node.transform.localPosition.x * 64)) < .01f && Mathf.Abs(node.transform.localPosition.y * 64 - Mathf.Round(node.transform.localPosition.y * 64)) < .01f);
            }
            yield return new WaitForEndOfFrame(); fighter.AttackTimer = .09; world.UpdateAppearance(); yield return new WaitForEndOfFrame();
            Capture("pixel");
            foreach (var shot in shotList) shot.Dead = true; shotField?.Redraw(); int shotsAfter = held("shot:").Length;
            int iconsGone = 0; for (int i = 0; i < iconItems.Length; i++) if (iconArt.RemovePickup("probe-icon/" + i)) iconsGone++;
            bool iconArtOk = iconNames == "icon:items:1,icon:items:12,icon:items_beroepen:5,icon:items_orchard:7,icon:items_equipment:3,icon:heart:0" && iconShown && iconMenu && iconsGone == 6 && iconArt.PixelPickups == iconsBefore;
            Debug.Log("Completion detail icons: names=" + iconNames + " shown=" + iconShown + " drawn=" + iconsDrawn + " last=" + iconLast + " place=" + iconPlace + " gone=" + iconsGone);
            bool shotArt = shotNames == "shot:bolt:1,shot:rock:0,shot:slime:0,shot:orb:0,shot:shard:1,shot:thorn:1,shot:arrow:12" && shotStraight && shotsAfter == 0
                && BlueMapMigration.Combat.EncounterPresentation.PixelShot("rock", false, Mathf.PI, 0).name == "shot:rock:4" && BlueMapMigration.Combat.EncounterPresentation.PixelShot("guardian_shard", false, -Mathf.PI / 2, .1).name == "shot:shard:lit:18" && BlueMapMigration.Combat.EncounterPresentation.PixelShot("prism_spark", false, 3, .25).name == "shot:orb:3";
            Debug.Log("Completion detail shots: names=" + shotNames + " straight=" + shotStraight + " after=" + shotsAfter + " field=" + (shotField != null));
            fighter.Phase = phaseBefore; fighter.Profile = profileBefore; fighter.Elapsed = elapsedBefore; fighter.Ranged = rangedBefore; fighter.TechniqueDirection = techniqueBefore;
            fighter.AttackTimer = 0; fighter.AttackDirection = attackBefore; fighter.BowDirection = bowBefore; fighter.ComboSweep = comboBefore; world.UpdateAppearance(); string swordAfter = world.PixelSword, bowAfter = world.PixelBow; route.CombatSimulationEnabled = handCombat;
            bool fxArt = fxStrokes == 4 && fxPixels > 75 && fxPalette && fxLines && world.PixelStrokes == 0;
            Debug.Log("Completion detail effects: strokes=" + fxStrokes + " pixels=" + fxPixels + " palette=" + fxPalette + " smooth=" + !fxLines + " after=" + world.PixelStrokes);
            bool handArt = iconArtOk && shotArt && fxArt && bowArt && swordArt && swordAfter == "" && bowAfter == "" && held("hand:").Length == 0;
            Debug.Log("Completion detail hand: bow=" + bowShown + " bowNodes=" + bowNodes.Length + " combo=" + comboShown + " sword=" + swordShown + " swordNodes=" + swordNodes.Length + " weapon=" + weaponNow + " left=" + armLeft + " bowAt=" + bowAt.x.ToString("0.000") + "," + bowAt.y.ToString("0.000") + " at=" + swordAt.x.ToString("0.000") + "," + swordAt.y.ToString("0.000") + " after=" + held("hand:").Length);
            state.Set("clothing", clothingBefore); state.Set("appearance", appearanceBefore); world.UpdateAppearance(); string wornAfter = world.PixelHeroLook;
            bool wardrobeArt = wornBefore.StartsWith("body-", StringComparison.Ordinal) && wornDressed.StartsWith("body-13+hair-lang+hat-1|", StringComparison.Ordinal) && wornSecond.StartsWith("body-23+hair-vlecht+hat-4|", StringComparison.Ordinal) && wornDressed != wornBefore && paintedDressed == paintedBefore + 1 && paintedSecond == paintedDressed + 1 && wornShown && wornBlue > 500 && wornAfter == wornBefore;
            Debug.Log("Completion detail wardrobe: before=" + wornBefore + " dressed=" + wornDressed + " second=" + wornSecond + " after=" + wornAfter + " painted=" + paintedBefore + ">" + paintedDressed + " blue=" + wornBlue + " shown=" + wornShown + " nodes=" + wornNodes.Length);
            Travel(lookMap); route.Tick(.1); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var pixelArt = PixelArtLibrary.Shared; IReadOnlyList<Sprite> heroIdle = null, heroWalk = null;
            bool sheets = forestArt && coastArt && caveArt && snowArt && desertArt && marshArt && vaultArt && templeArt && arenaArt && deepArt && tidalArt && indoorArt && lakeArt && restArt && lastArt && peakArt && wardrobeArt && handArt && pixelArt.Crisp && pixelArt.Sheets == 893 && pixelArt.Sprites == 4222 && pixelArt.Packed == 59 && HeroSheets(pixelArt) && pixelArt.TryFrames("hero:down:idle", out heroIdle) && heroIdle.Count == 6 && pixelArt.TryFrames("hero:down:walk", out heroWalk) && heroWalk.Count == 8
                && heroIdle.Concat(heroWalk).All(frame => frame.rect.width == 64 && frame.rect.height == 96 && frame.pixelsPerUnit == 32 && frame.texture.filterMode == FilterMode.Point) && !pixelArt.TryFrames("missing", out _);
            // Back in the village after the round trip through every area: style 2 is still the whole look by itself, nothing turned it off.
            route.Tick(.1); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            var allNodes = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.sprite != null).ToArray(); var shownNodes = allNodes.Where(node => node.enabled && node.gameObject.activeInHierarchy).ToArray();
            bool pixelStays = route.StyleEnabled && route.PixelPictureActive && route.PixelScale == 2 && route.Camera.orthographicSize == 5.0625f;
            // Nothing of the original ground shows: every original tile lies under the new ground (order -20000), none is drawn above it.
            var tileOriginals = new HashSet<Sprite>(route.Catalog.sprites.Where(row => row.sprite != null && row.definition.id.StartsWith("tile:", StringComparison.Ordinal)).Select(row => row.sprite));
            int tilesUncovered = shownNodes.Count(node => node.sortingOrder > -20000 && tileOriginals.Contains(node.sprite));
            bool groundStays = route.PixelGround != null && route.PixelGround.Root != null && route.PixelGround.Root.activeInHierarchy && route.PixelGround.Ground > 100 && shownNodes.Any(node => node.sortingOrder == PixelTerrain.GroundOrder) && tilesUncovered == 0;
            IReadOnlyList<Sprite> grassSheet = null, flowerSheet = null;
            bool groundSheets = pixelArt.TryFrames("terrain:grass", out grassSheet) && grassSheet.Count == 1 && grassSheet[0].rect.width == 128 && pixelArt.TryFrames("terrain:flowers", out flowerSheet) && flowerSheet.Count == 8 && flowerSheet[0].rect.width == 32;
            if (!(wholeMultiples && pixelOnByDefault && pixelOn && sheets && pixelStays)) Detail("pixel", ("multiples", wholeMultiples), ("onByDefault", pixelOnByDefault), ("on", pixelOn), ("scale", route.PixelScale), ("size", route.Camera.orthographicSize), ("eye", eye.x + "/" + eye.y), ("sheets", sheets), ("count", pixelArt.Sheets + "/" + pixelArt.Sprites + " forest " + forestLoose + "/" + forestWall + " packed " + pixelArt.Packed + " coast " + coastGround + "/" + coastNodes.Length + " sea " + coastSea + " sand " + coastSand + " planks " + coastPlanks + " loose " + coastLoose + " cave " + caveGround + "/" + caveNodes.Length + " rock " + caveRock + " details " + caveDetails + " loose " + caveLoose + " snow " + snowGround + "/" + snowNodes.Length + " cells " + snowCells + " ice " + iceCells + " pines " + pines + "/" + route.PixelTrees + " details " + snowDetails + " loose " + snowLoose + " desert " + desertGround + "/" + desertNodes.Length + " sand " + desertSand + " stone " + desertStone + " cacti " + cacti + " details " + desertDetails + " loose " + desertLoose + " marsh " + marshGround + "/" + marshNodes.Length + " bog " + marshKind("bog") + " mud " + marshKind("mud") + " grass " + marshKind("grass") + " willows " + willows + " reeds " + reeds + " details " + marshDetails + " loose " + marshLoose + " vault " + vaultGround + "/" + vaultTiles + " floors " + vaultFloors + " walls " + vaultWalls + " faces " + vaultFaces + " cracks " + vaultCracks + " pillars " + vaultPillars + " loose " + vaultLoose + " temple " + templeGround + "/" + templeTiles + " floors " + templeFloors + " walls " + templeWalls + " runes " + templeRunes + " carpet " + templeCarpet + " loose " + templeLoose + " arena " + arenaGround + "/" + arenaTiles + " sand " + arenaSand + " walls " + arenaWalls + " benches " + arenaBenches + " gates " + arenaGates + " loose " + arenaLoose + " deep " + deepGround + "/" + deepTiles + " floors " + deepFloors + " walls " + deepWalls + " pads " + deepPads + " crystals " + deepCrystals + " loose " + deepLoose + " tidal " + tidalGround + "/" + tidalTiles + " floors " + tidalFloors + " walls " + tidalWalls + " sea " + tidalSea + " planks " + tidalPlanks + " quays " + tidalQuays + " wash " + tidalWash + " study " + studyGround + " walls " + studyWalls + " shelves " + studyShelves + " parquet " + studyParquet + " rug " + studyRug + " inn " + innGround + "/" + innTiles + " walls " + innWalls + " shelves " + innShelves + " planks " + innPlanks + " counters " + innCounters + " beds " + innBeds + " mats " + innMats + " loose " + innLoose + " lake " + lakeGround + "/" + lakeTiles + " sand " + lakeSand + " reeds " + lakeReeds + " posts " + lakePosts + " lilies " + lakeLilies + " loose " + lakeLoose), ("crisp", pixelArt.Crisp), ("stays", pixelStays));
            check("completion_native_pixel_picture_whole_multiples_and_sheets", wholeMultiples && pixelOnByDefault && pixelOn && sheets && pixelStays && captures == 10);
            if (!(groundOn && groundStays && groundSheets)) Detail("ground", ("on", groundOn), ("ground", groundCount), ("joined", groundJoined), ("details", groundDetails), ("pages", groundPages), ("nodes", groundNodes.Length), ("stays", groundStays), ("now", route.PixelGround == null ? 0 : route.PixelGround.Ground), ("uncovered", tilesUncovered), ("sheets", groundSheets));
            check("completion_native_pixel_terrain_joins_grass_path_and_water", groundOn && groundStays && groundSheets);
            // Every ordinary tree is the new tree again, and the houses and the bridge are drawn anew.
            int treesNow = allNodes.Count(node => node.sprite.name.StartsWith("objects:tree:", StringComparison.Ordinal));
            bool objectsStays = route.PixelTrees == newTrees && treesNow == newTrees && allNodes.Any(node => node.sprite.name.StartsWith("objects:roof:", StringComparison.Ordinal)) && allNodes.Any(node => node.sprite.name.StartsWith("objects:bridge:", StringComparison.Ordinal));
            if (!(objectsOn && objectsStays)) Detail("objects", ("on", objectsOn), ("trees", newTrees), ("shown", route.PixelTrees), ("now", treesNow), ("roof", roofTiles), ("wall", wallTiles), ("fronts", fronts), ("bridge", bridgeTiles), ("stays", objectsStays));
            check("completion_native_pixel_objects_trees_houses_and_bridge", objectsOn && objectsStays);
            int looseNow = allNodes.Count(node => node.sprite.name.StartsWith("loose:", StringComparison.Ordinal));
            bool looseStays = route.PixelLoose >= 15 && looseNow == route.PixelLoose;
            if (!(looseOn && looseStays)) Detail("loose", ("on", looseOn), ("shown", looseShown), ("nodes", looseNodes.Length), ("now", route.PixelLoose + "/" + looseNow), ("stays", looseStays));
            check("completion_native_pixel_loose_landmarks_lanterns_and_signs", looseOn && looseStays);
            world.UpdateAppearance();
            // The hero is one picture of style 2; no original player picture and no layer of the original figure shows.
            var playerOriginals = new HashSet<Sprite>(route.Catalog.sprites.Where(row => row.sprite != null && row.definition.id.StartsWith("player:", StringComparison.Ordinal)).Select(row => row.sprite));
            var heroShownNow = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Where(node => node.enabled && node.gameObject.activeInHierarchy && node.sprite != null && node.gameObject.name != "outline").ToArray();
            int heroNow = heroShownNow.Count(node => node.sprite.name.StartsWith("hero:", StringComparison.Ordinal)), heroOld = heroShownNow.Count(node => playerOriginals.Contains(node.sprite) || node.gameObject.name.StartsWith("Original appearance layer", StringComparison.Ordinal));
            bool heroStays = route.PixelHero != "" && heroNow == 1 && heroOld == 0;
            if (!(heroOn && heroStays)) Detail("hero", ("right", heroRight), ("left", heroLeft), ("up", heroUp), ("down", heroDown), ("shown", heroShown), ("nodes", heroNodes.Length), ("now", heroNow), ("old", heroOld), ("stays", heroStays));
            check("completion_native_pixel_hero_four_directions", heroOn && heroStays);
            int peopleNow = shownNodes.Count(node => node.sprite.name.StartsWith("people:", StringComparison.Ordinal));
            bool peopleStays = peopleNow >= 3;
            if (!(peopleOn && peopleStays)) Detail("people", ("on", peopleOn), ("nodes", peopleNodes.Length), ("now", peopleNow), ("stays", peopleStays));
            check("completion_native_pixel_villagers_new_figures", peopleOn && peopleStays);
            // The creatures keep their new drawings: resting and fighting in the forest, no body showed a cell of an original sheet.
            bool foesStays = BlueMapMigration.Combat.EncounterPresentation.PixelFrame("golem", 0) != null && foeOld == 0;
            bool foesSeen = foeActor != null && foeResting.Length >= 1 && foeSized && foeFighting >= 1 && foeFightNodes >= foeFighting;
            Detail("creatures", ("on", foesOn), ("frames", foeFrames), ("village", foeNodes.Length), ("resting", foeResting.Length), ("kinds", foeKinds), ("sized", foeSized), ("fighting", foeFighting), ("fightNodes", foeFightNodes), ("old", foeOld), ("stays", foesStays));
            check("completion_native_pixel_first_creatures", foesOn && foesSeen && foesStays);

            // --- The UI of style 2: every text in the bitmap font, every piece on the ui-px grid, no default skin left ---
            var texts = new HashSet<string>(StringComparer.Ordinal);
            void Collect(FoundationValue value)
            {
                if (value == null) return;
                if (value.Kind == "string" || value.Kind == "string_name") { texts.Add(value.AsString()); return; }
                if (value.Items != null) foreach (var item in value.Items) Collect(item);
                if (value.Entries != null) foreach (var pair in value.Entries) { Collect(pair.Key); Collect(pair.Value); }
            }
            Collect(route.Story.Catalogs);
            var census = new TitlePanel(route.Catalog, route.T) { Version = "v" + Application.version, Notice = "" };
            string localeBefore = route.Locale;
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var text in census.Texts.Concat(route.Settings.Texts).Concat(route.Ending.Texts).Concat(route.Intro.Texts)) texts.Add(text ?? "");
                foreach (var source in texts.ToArray()) texts.Add(route.Translate(source));
                route.ToggleLanguage(); route.Tick(0);
            }
            if (route.Locale != localeBefore) { route.ToggleLanguage(); route.Tick(0); }
            texts.Add(LoadingScreen.CaptionFor(true)); texts.Add(LoadingScreen.CaptionFor(false));
            string missingGlyphs = PixelText.MissingGlyphs(String.Join("\n", texts));
            bool glyphsCovered = PixelText.Ready && texts.Count > 500 && missingGlyphs == "" && route.Locale == localeBefore;
            if (!glyphsCovered) Detail("ui2-glyphs", ("ready", PixelText.Ready), ("texts", texts.Count), ("missing", String.Join(" ", missingGlyphs.Select(c => "U+" + ((int)c).ToString("X4")))), ("locale", route.Locale));
            check("ui_style2_glyph_coverage", glyphsCovered);

            // Title and settings at 960x540 (u=2, 2.4 logical per ui px), 1920x1080 (u=3) and 1152x648 (u=2): frames and text land on the
            // ui-px grid of the screen, and every layout still fits.
            Func<float, float, bool> grid = (value, step) => Mathf.Abs(value / step - Mathf.Round(value / step)) < .001f;
            var gridNotes = new List<string>(); bool uiOnGrid = true, uiCaptured = false;
            var uiTitle = new TitlePanel(route.Catalog, route.T) { Version = "v" + Application.version }; uiTitle.CanContinue = () => true; uiTitle.CanNewGamePlus = () => true;
            Travel("village"); route.Tick(0);
            foreach (var size in new[] { new Vector2Int(960, 540), new Vector2Int(1920, 1080), new Vector2Int(1152, 648) })
            {
                if (Screen.width != size.x || Screen.height != size.y)
                {
                    Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                    for (int i = 0; i < 30 && (Screen.width != size.x || Screen.height != size.y); i++) yield return null;
                }
                bool sized = Screen.width == size.x && Screen.height == size.y; yield return new WaitForEndOfFrame();
                int unit = PixelUi.U;
                bool Proof(string what, bool fits)
                {
                    var r = PixelUi.LastFrameScreen;
                    bool ok = sized && fits && PixelUi.CountedFrame == Time.frameCount && PixelUi.Frames > 0 && PixelText.Glyphs > 0 && r.width > 0 && r.height > 0
                        && grid(r.x, unit) && grid(r.y, unit) && grid(r.width, unit) && grid(r.height, unit) && PixelUi.MissingPieces == 0;
                    if (!ok) gridNotes.Add(what + "@" + size.x + "x" + size.y + ":sized=" + sized + ",fits=" + fits + ",frame=" + PixelUi.CountedFrame + "/" + Time.frameCount + ",frames=" + PixelUi.Frames + ",glyphs=" + PixelText.Glyphs + ",last=" + PixelUi.LastFramePiece + " " + r + ",u=" + unit);
                    return ok;
                }
                uiTitle.Show(); Phase2Probe.TitlePreview = uiTitle; yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
                uiOnGrid &= Proof("title", uiTitle.Draws > 0 && uiTitle.LayoutFits);
                if (size.x == 1152 && sized) Capture("ui2-title");
                Phase2Probe.TitlePreview = null; uiTitle.Hide();
                bool settingsOpen = route.OpenSettings(); yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
                uiOnGrid &= Proof("settings", settingsOpen && route.Settings.Draws > 0 && route.Settings.LayoutFits);
                if (size.x == 1152 && sized) { Capture("ui2-settings"); uiCaptured = true; }
                route.CloseModal(); yield return new WaitForEndOfFrame();
            }
            uiOnGrid &= Screen.width == 1152 && Screen.height == 648 && uiCaptured;
            if (!uiOnGrid) Detail("ui2-grid", ("notes", String.Join(" | ", gridNotes)), ("screen", Screen.width + "x" + Screen.height));
            check("ui_style2_pixel_grid", uiOnGrid && captures == 12);

            // No GUI.Button, Box, TextField or Toggle of Unity's default skin is left, no piece or font sheet was missing.
            bool noDefaultSkin = PixelUi.FallbackCalls == 0 && PixelUi.MissingPieces == 0 && PixelText.MissingFont == 0 && PixelText.Ready;
            if (!noDefaultSkin) Detail("ui2-skin", ("fallbacks", PixelUi.FallbackCalls), ("missingPieces", PixelUi.MissingPieces), ("missingFont", PixelText.MissingFont), ("ready", PixelText.Ready));
            check("ui_style2_no_default_skin", noDefaultSkin);
        }
        /// <summary>Every direction has its four sheets: standing 6, walking 8, running 8 and acting 6 frames.</summary>
        static bool HeroSheets(PixelArtLibrary art)
        {
            foreach (string view in new[] { "down", "up", "left" })
                foreach (var part in new[] { ("idle", 6), ("walk", 8), ("run", 8), ("act", 6) })
                    if (!art.TryFrames("hero:" + view + ":" + part.Item1, out var frames) || frames.Count != part.Item2) return false;
            return true;
        }
    }
}
