using System;
using System.Linq;
using BlueMapMigration.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using PixelUi = BlueMapMigration.Completion.PixelUi;
using PixelText = BlueMapMigration.Completion.PixelText;
using PixelTextField = BlueMapMigration.Completion.PixelTextField;
using TextTier = BlueMapMigration.Completion.TextTier;
using UiState = BlueMapMigration.Completion.UiState;
using UiTones = BlueMapMigration.Completion.UiTones;

namespace BlueMapMigration.Persistence
{
    /// <summary>Explicit import and isolated profile controls. Drawing never discovers or opens legacy player files.</summary>
    public sealed class PersistencePanel
    {
        PersistenceCoordinator coordinator;
        PlayerInputSource input;
        string sourceDirectory = "";
        int selectedProfile, focus, lastFrame = -1;
        float nextNavigation, nextActivation;
        bool visible, wasAccept;
        bool editingSourceDirectory;
        Vector2 profileScroll;
        float rowHeight = 28, listView = 112;
        int editStartFrame = -1;
        public event Action WalkRequested;
        public event Action ControlsRequested;
        public event Action NewAdventureRequested;
        public event Action ContinueAdventureRequested;
        public event Action NewGamePlusRequested;
        public Func<bool> NewGamePlusAvailable = () => false;
        public bool EditingSourceDirectory => visible && editingSourceDirectory;
        public bool Visible
        {
            get => visible;
            set { if (visible == value) return; visible = value; editingSourceDirectory = false; nextActivation = Time.unscaledTime + .25f; nextNavigation = nextActivation; wasAccept = true; }
        }
        public void Initialize(PersistenceCoordinator owner, PlayerInputSource source)
        {
            coordinator = owner ?? throw new ArgumentNullException(nameof(owner));
            input = source ?? throw new ArgumentNullException(nameof(source));
            sourceDirectory = owner.SourceDirectory ?? "";
        }
        public void SetSourceDirectory(string path) { sourceDirectory = path ?? ""; }
        string T(string dutch, string english) => coordinator.Preferences.Locale == "en" ? english : dutch;

        void Navigate()
        {
            if (lastFrame == Time.frameCount) return; lastFrame = Time.frameCount;
            if (!Application.isFocused) { wasAccept = true; nextActivation = Time.unscaledTime + .2f; nextNavigation = nextActivation; return; }
            bool controller = input.ControllerActive; var pad = controller ? InputSystem.GetDeviceById(input.ControllerDeviceId) as Gamepad : null;
            var keyboard = controller ? null : Keyboard.current;
            bool accept = pad != null ? pad.buttonSouth.isPressed : keyboard != null && keyboard.enterKey.isPressed;
            int vertical = pad != null ? (pad.dpad.down.isPressed || pad.leftStick.y.ReadValue() < -.5f ? 1 : pad.dpad.up.isPressed || pad.leftStick.y.ReadValue() > .5f ? -1 : 0)
                : keyboard != null && !editingSourceDirectory ? (keyboard.downArrowKey.isPressed ? 1 : keyboard.upArrowKey.isPressed ? -1 : 0) : 0;
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame) vertical = keyboard.shiftKey.isPressed ? -1 : 1;
            if (vertical != 0 && Time.unscaledTime >= nextNavigation)
            {
                focus = Mathf.Clamp(focus + vertical, 0, 17); editingSourceDirectory = false; nextNavigation = Time.unscaledTime + .18f;
            }
            if (pad != null && focus == 3 && coordinator.Profiles.Count > 0)
            {
                int horizontal = pad.dpad.right.isPressed || pad.leftStick.x.ReadValue() > .5f ? 1 : pad.dpad.left.isPressed || pad.leftStick.x.ReadValue() < -.5f ? -1 : 0;
                if (horizontal != 0 && Time.unscaledTime >= nextNavigation)
                { selectedProfile = Mathf.Clamp(selectedProfile + horizontal, 0, coordinator.Profiles.Count - 1); profileScroll.y = Mathf.Max(0, Mathf.Clamp(profileScroll.y, (selectedProfile + 1) * rowHeight - listView, selectedProfile * rowHeight)); nextNavigation = Time.unscaledTime + .18f; }
                float scroll = PlayerInputSource.CircularDeadzone(pad.rightStick.ReadUnprocessedValue(), input.Oracle.aimDeadzone).y;
                profileScroll.y = Mathf.Clamp(profileScroll.y - scroll * 260 * Time.unscaledDeltaTime, 0, Mathf.Max(0, coordinator.Profiles.Count * rowHeight - listView));
            }
            // Return while typing belongs to the field (it ends typing); it must not also press the focused control.
            if (editingSourceDirectory) wasAccept = true;
            if (accept && !wasAccept && Time.unscaledTime >= nextActivation) { Activate(focus); nextActivation = Time.unscaledTime + .2f; }
            wasAccept = accept;
        }
        void Activate(int id)
        {
            var preferences = coordinator.Preferences;
            switch (id)
            {
                case 0: if (!input.ControllerActive) { editingSourceDirectory = true; editStartFrame = Time.frameCount; } break;
                case 1: coordinator.ImportSource(sourceDirectory); break;
                case 2: coordinator.RefreshProfiles(); selectedProfile = Mathf.Clamp(selectedProfile, 0, Mathf.Max(0, coordinator.Profiles.Count - 1)); break;
                case 3: if (coordinator.Profiles.Count > 0) selectedProfile = (selectedProfile + 1) % coordinator.Profiles.Count; break;
                case 4: if (coordinator.Profiles.Count > 0) coordinator.OpenProfile(coordinator.Profiles[Mathf.Clamp(selectedProfile, 0, coordinator.Profiles.Count - 1)]); break;
                case 5:
                    if (coordinator.HasProfile) coordinator.RecoverPrevious();
                    else if (coordinator.Profiles.Count > 0) coordinator.RecoverProfile(coordinator.Profiles[Mathf.Clamp(selectedProfile, 0, coordinator.Profiles.Count - 1)]);
                    break;
                case 6: coordinator.SetPreferences(new LegacyPreferences(preferences.Locale == "nl" ? "en" : "nl", preferences.Muted, preferences.MusicVolume, preferences.SfxVolume)); break;
                case 7: coordinator.SetPreferences(new LegacyPreferences(preferences.Locale, !preferences.Muted, preferences.MusicVolume, preferences.SfxVolume)); break;
                case 8: ChangeVolume(true, -.1); break; case 9: ChangeVolume(true, .1); break;
                case 10: ChangeVolume(false, -.1); break; case 11: ChangeVolume(false, .1); break;
                case 12: WalkRequested?.Invoke(); break;
                case 14: NewAdventureRequested?.Invoke();break;
                case 15: if(coordinator.HasProfile)ContinueAdventureRequested?.Invoke();break;
                case 16: if(NewGamePlusAvailable())NewGamePlusRequested?.Invoke();break;
                case 17: if(coordinator.HasProfile)coordinator.ExportForGodot();break;
                case 13: ControlsRequested?.Invoke(); break;
            }
        }
        void ChangeVolume(bool music, double delta)
        {
            var p = coordinator.Preferences;
            coordinator.SetPreferences(new LegacyPreferences(p.Locale, p.Muted, p.MusicVolume + (music ? delta : 0), p.SfxVolume + (music ? 0 : delta)));
        }
        void Button(int id, Rect rect, string text, TextTier tier, bool enabled = true)
        {
            // The whole panel follows the one-device policy: the pointer only acts while no controller is active.
            var inner = PixelUi.Inset("button_normal", rect);
            if (tier == TextTier.Body && PixelText.Advance(text, tier) > inner.width) tier = TextTier.Small;
            if (PixelUi.Button(rect, text, focus == id, enabled, tier) && !input.ControllerActive) { focus = id; Activate(id); }
        }
        void Volume(int down, int up, Rect row, string text, TextTier tier)
        {
            var left = new Rect(row.x, row.y, row.height, row.height); var right = new Rect(row.xMax - row.height, row.y, row.height, row.height);
            if (PixelUi.Step(left, false, focus == down) && !input.ControllerActive) { focus = down; Activate(down); }
            if (PixelUi.Step(right, true, focus == up) && !input.ControllerActive) { focus = up; Activate(up); }
            PixelText.Draw(new Rect(left.xMax, row.y, row.width - 2 * row.height, row.height), text, tier, UiTones.Ink, null, TextAnchor.MiddleCenter, false);
        }
        /// <summary>True when the last drawn layout fitted inside the window (probe-visible).</summary>
        public bool LayoutFits { get; private set; } = true;
        /// <summary>The text tier of the labels and buttons in the last drawn layout: Body, or Small when Body does not fit.</summary>
        public TextTier LayoutTier { get; private set; } = TextTier.Body;
        /// <summary>The window rect of the last draw.</summary>
        public Rect Bounds { get; private set; }

        public void Draw(Rect bounds)
        {
            if (!Visible || coordinator == null) return;
            Navigate(); Bounds = bounds;
            bool pointer = !input.ControllerActive;
            PixelUi.Frame("window", bounds);
            var ui = PixelUi.UiPx; var content = PixelUi.Inset("window", bounds);
            // 4 ui px inside the window inset, so the focus arrow (8 ui px left of a control) lands on the parchment.
            float x = content.x + 4 * ui.x, width = content.xMax - 4 * ui.x - x, top = content.y + ui.y, bottom = content.yMax - ui.y, g = 0;
            float leftWidth = Mathf.Floor(width * .55f), gap = Mathf.Max(26, 10 * ui.x), rightX = x + leftWidth + gap, rightWidth = width - leftWidth - gap;
            string title = T("Je avontuur veilig meenemen", "Bring your adventure safely");
            string intro = T("Importeer een kopie van je Godot-opslag naar een apart Unity-profiel. Je kunt ook direct een nieuw avontuur starten. Je oorspronkelijke spelbestanden blijven behouden.", "Import a copy of your Godot save into a separate Unity profile. You can also start a new adventure directly. Your original game files remain preserved.");
            string note = T("Import start alleen na jouw keuze. Ontbrekende of beschadigde onderdelen worden zichtbaar gemeld.", "Import only starts when you choose it. Missing or damaged parts are reported visibly.");
            string keep = T("Voortgang, uiterlijk en bezittingen blijven bewaard. De loopproef verandert je oorspronkelijke avontuur niet.", "Progress, appearance and items stay preserved. The movement preview does not change your original adventure.");
            string footer = input.ControllerActive ? T("D-pad / linkerstick: kiezen  ·  A: gebruiken  ·  links/rechts bij profielen: profiel kiezen  ·  rechterstick: lijst schuiven", "D-pad / left stick: select  ·  A: use  ·  left/right in profiles: choose profile  ·  right stick: scroll list") : T("Muis: kiezen  ·  Tab / pijlen: navigeren  ·  Enter: gebruiken  ·  F9: opgeslagen bediening", "Mouse: select  ·  Tab / arrows: navigate  ·  Enter: use  ·  F9: saved controls");
            // Shrink to fit: Body labels and buttons, or Small when the two columns do not fit between the header and the status bar.
            float small = PixelText.LineHeight(TextTier.Small), statusHeight = 2 * small + 9 * ui.y, footerHeight = PixelText.Height(footer, TextTier.Small, width);
            float line = 0, button = 0, headerHeight = 0, middleTop = 0, middleBottom = 0; TextTier tier = TextTier.Body, titleTier = TextTier.Large; bool fits = false;
            for (;;)
            {
                titleTier = tier == TextTier.Body ? TextTier.Large : TextTier.Body;
                // The Small layout also closes the gaps to 2 ui px: at 960x540 the 3-px gaps alone overflow it by about one pixel.
                g = (tier == TextTier.Body ? 3 : 2) * ui.y;
                line = PixelText.LineHeight(tier); button = line + 7 * ui.y;
                headerHeight = PixelText.LineHeight(titleTier) + g + PixelText.Height(intro, TextTier.Small, width) + 2 * g;
                middleTop = top + headerHeight; middleBottom = bottom - footerHeight - g - button - g - statusHeight - 2 * g;
                float leftNeed = line + g + button + g + button + g + PixelText.Height(note, TextTier.Small, leftWidth) + g + line + g + (2 * button + 9 * ui.y) + g + button;
                float rightNeed = line + g + 3 * (button + g) + PixelText.Height(keep, TextTier.Small, rightWidth) + g + button;
                fits = Mathf.Max(leftNeed, rightNeed) <= middleBottom - middleTop + .01f;
                if (fits || tier == TextTier.Small) break; tier = TextTier.Small;
            }
            LayoutFits = fits; LayoutTier = tier;
            PixelText.Draw(new Rect(x, top, width, PixelText.LineHeight(titleTier)), title, titleTier, UiTones.Ink, null, TextAnchor.UpperLeft, false);
            float y = top + PixelText.LineHeight(titleTier) + g;
            PixelText.Draw(new Rect(x, y, width, middleTop - y), intro, TextTier.Small, UiTones.InkQuiet);

            // Left column: import, then the profiles.
            float ly = middleTop;
            PixelText.Draw(new Rect(x, ly, leftWidth, line), T("1. Kies de map met je oorspronkelijke opslag", "1. Choose the folder containing your original save"), tier, UiTones.Ink, null, TextAnchor.UpperLeft, false); ly += line + g;
            var field = new Rect(x, ly, leftWidth, button);
            if (pointer)
            {
                // The Return that opened the field (Activate on Enter) must not close it again in the same frame.
                var key = Event.current; if (key.type == EventType.KeyDown && Time.frameCount == editStartFrame && (key.keyCode == KeyCode.Return || key.keyCode == KeyCode.KeypadEnter)) key.Use();
                bool typing = editingSourceDirectory; sourceDirectory = PixelTextField.Draw(field, sourceDirectory, ref typing, 1024);
                if (typing && !editingSourceDirectory) focus = 0; editingSourceDirectory = typing;
            }
            else { editingSourceDirectory = false; if (Event.current.type == EventType.Repaint) { bool idle = false; PixelTextField.Draw(field, sourceDirectory, ref idle, 1024); } }
            if (focus == 0) PixelUi.FocusArrow(field);
            ly += button + g;
            Button(1, new Rect(x, ly, leftWidth * .62f - 5, button), T("Kopie importeren", "Import a copy"), tier);
            Button(2, new Rect(x + leftWidth * .62f + 5, ly, leftWidth * .38f - 5, button), T("Profielen verversen", "Refresh profiles"), tier); ly += button + g;
            float noteHeight = PixelText.Height(note, TextTier.Small, leftWidth);
            PixelText.Draw(new Rect(x, ly, leftWidth, noteHeight), note, TextTier.Small, UiTones.InkQuiet); ly += noteHeight + g;
            PixelText.Draw(new Rect(x, ly, leftWidth, line), T("2. Bestaande Unity-profielen", "2. Existing Unity profiles"), tier, UiTones.Ink, null, TextAnchor.UpperLeft, false); ly += line + g;
            var profiles = coordinator.Profiles; selectedProfile = Mathf.Clamp(selectedProfile, 0, Mathf.Max(0, profiles.Count - 1));
            var list = new Rect(x, ly, leftWidth, Mathf.Max(2 * button + 9 * ui.y, middleBottom - g - button - ly));
            PixelUi.Frame("window_inner", list); var view = PixelUi.Inset("window_inner", list);
            if (focus == 3) PixelUi.FocusArrow(list);
            rowHeight = button; listView = view.height;
            if (profiles.Count == 0) PixelText.Draw(new Rect(view.x + 2 * ui.x, view.y + ui.y, view.width - 4 * ui.x, view.height - ui.y), T("Nog geen profiel. Start hieronder een nieuw avontuur, of importeer een kopie.", "No profile yet. Start a new adventure below, or import a copy."), TextTier.Small, UiTones.InkQuiet);
            else
            {
                float full = profiles.Count * rowHeight; if (full > view.height) view.width -= 3 + 7 * ui.x;
                var e = Event.current; bool inside = view.Contains(e.mousePosition);
                if (pointer && inside && e.type == EventType.ScrollWheel) { profileScroll.y += e.delta.y * rowHeight / 3; e.Use(); }
                profileScroll.y = pointer ? PixelUi.Rail(view, profileScroll.y, full) : Mathf.Clamp(profileScroll.y, 0, Mathf.Max(0, full - view.height));
                if (!pointer) PixelUi.RailFace(view, profileScroll.y, full);
                GUI.BeginGroup(view);
                for (int index = 0; index < profiles.Count; index++)
                {
                    var row = new Rect(0, index * rowHeight - profileScroll.y, view.width, rowHeight - ui.y);
                    if (row.yMax < 0 || row.y > view.height) continue;
                    PixelUi.Frame("button", row, selectedProfile == index ? UiState.Selected : UiState.Normal);
                    PixelText.Draw(PixelUi.Inset("button_normal", row), profiles[index], tier, UiTones.Ink, null, TextAnchor.MiddleLeft, false);
                    if (pointer && inside && PixelUi.Clicked(row)) { selectedProfile = index; focus = 3; }
                }
                GUI.EndGroup();
            }
            float half = leftWidth * .53f;
            Button(4, new Rect(x, middleBottom - button, half - 5, button), T("Gekozen profiel openen", "Open selected profile"), tier, profiles.Count > 0);
            Button(5, new Rect(x + half + 5, middleBottom - button, leftWidth - half - 5, button), coordinator.HasProfile ? T("Vorige versie herstellen", "Restore previous version") : T("Profiel herstellen", "Recover profile"), tier, coordinator.HasProfile || profiles.Count > 0);

            // Right column: language and audio.
            var preferences = coordinator.Preferences; float ry = middleTop, rightHalf = rightWidth * .5f;
            PixelText.Draw(new Rect(rightX, ry, rightWidth, line), T("Taal en geluid", "Language and audio"), tier, UiTones.Ink, null, TextAnchor.UpperLeft, false); ry += line + g;
            Button(6, new Rect(rightX, ry, rightHalf - 5, button), preferences.Locale == "nl" ? "Taal: Nederlands" : "Language: English", tier);
            var sound = new Rect(rightX + rightHalf + 5 + 10 * ui.x, ry, rightHalf - 5 - 10 * ui.x, button); bool on = !preferences.Muted;
            if (PixelUi.Toggle(sound, on, on ? T("Geluid: aan", "Sound: on") : T("Geluid: uit", "Sound: off")) != on && pointer) { focus = 7; Activate(7); }
            if (focus == 7) PixelUi.FocusArrow(sound);
            ry += button + g;
            Volume(8, 9, new Rect(rightX, ry, rightWidth, button), T("Muziek: ", "Music: ") + Mathf.RoundToInt((float)preferences.MusicVolume * 100) + "%", tier); ry += button + g;
            Volume(10, 11, new Rect(rightX, ry, rightWidth, button), T("Effecten: ", "Effects: ") + Mathf.RoundToInt((float)preferences.SfxVolume * 100) + "%", tier); ry += button + g;
            PixelText.Draw(new Rect(rightX, ry, rightWidth, middleBottom - button - g - ry), keep, TextTier.Small, UiTones.InkQuiet);
            Button(12, new Rect(rightX, middleBottom - button, rightHalf - 5, button), T("Loopproef", "Movement preview"), tier);
            Button(13, new Rect(rightX + rightHalf + 5, middleBottom - button, rightHalf - 5, button), T("Bediening aanpassen", "Edit controls"), tier);

            // Status, the four adventure buttons and the hint line.
            float statusY = middleBottom + 2 * g; var status = new Rect(x, statusY, width, statusHeight);
            PixelUi.Frame("window_inner", status);
            PixelText.Draw(PixelUi.Inset("window_inner", status), coordinator.Status ?? T("Kies een opslagmap of een bestaand profiel.", "Choose a save folder or an existing profile."), TextTier.Small, UiTones.Ink);
            float rowY = statusY + statusHeight + g, quarter = (width - 3 * gap) / 4f;
            Button(14, new Rect(x, rowY, quarter, button), T("Nieuw avontuur", "New adventure"), tier);
            Button(15, new Rect(x + quarter + gap, rowY, quarter, button), coordinator.IsRouteProfile ? T("Verder spelen", "Continue adventure") : T("Speel een veilige kopie", "Play a safe copy"), tier, coordinator.HasProfile);
            Button(16, new Rect(x + (quarter + gap) * 2, rowY, quarter, button), T("Nieuw spel+", "New Game+"), tier, NewGamePlusAvailable());
            Button(17, new Rect(x + (quarter + gap) * 3, rowY, quarter, button), T("Kopie voor Godot", "Copy for Godot"), tier, coordinator.HasProfile);
            PixelText.Draw(new Rect(x, bottom - footerHeight, width, footerHeight), footer, TextTier.Small, UiTones.InkQuiet);
        }
    }
}
