using System;
using System.Linq;
using UnityEngine;
using PixelUi = BlueMapMigration.Completion.PixelUi;
using PixelText = BlueMapMigration.Completion.PixelText;
using TextTier = BlueMapMigration.Completion.TextTier;
using UiState = BlueMapMigration.Completion.UiState;
using UiTones = BlueMapMigration.Completion.UiTones;

namespace BlueMapMigration.Player
{
    /// <summary>A small real binding preview. Complete settings/menu conversion remains phase 24.</summary>
    public sealed class PlayerControlsPanel
    {
        readonly PlayerInputSource input;
        readonly string[] actions;
        string category = "keyboard";
        int selected;
        Vector2 scroll;
        float nextNavigation;
        float viewportHeight = 210, rowHeight = 30;
        bool captureGuard;
        public bool IsOpen { get; private set; }
        public bool PersistsChanges { get; set; }
        public bool BlocksShortcuts => input.Capturing || captureGuard;
        public PlayerControlsPanel(PlayerInputSource source)
        { input = source ?? throw new ArgumentNullException(nameof(source)); actions = input.RebindableActions.ToArray(); }

        public void Toggle()
        {
            IsOpen = !IsOpen; input.CancelCapture(); captureGuard = false;
            if (IsOpen) { category = input.ControllerActive ? "controller" : "keyboard"; nextNavigation = Time.unscaledTime + .2f; }
        }

        public void Handle(InputFrame frame)
        {
            if (!IsOpen) return;
            bool ignore = input.Capturing || captureGuard; captureGuard = input.Capturing;
            if (ignore) return;
            if (frame.Pressed("ui_cancel")) { Toggle(); return; }
            if (frame.Pressed("ui_prev_tab") || frame.Pressed("ui_next_tab")) category = category == "keyboard" ? "controller" : "keyboard";
            if (Time.unscaledTime >= nextNavigation)
            {
                int direction = frame.Held("ui_down") ? 1 : frame.Held("ui_up") ? -1 : 0;
                if (direction != 0)
                {
                    selected = Mathf.Clamp(selected + direction, 0, actions.Length - 1);
                    scroll.y = Mathf.Clamp(scroll.y, Mathf.Max(0, (selected + 1) * rowHeight - viewportHeight), selected * rowHeight);
                    nextNavigation = Time.unscaledTime + .16f;
                }
            }
            if (frame.ControllerActive) scroll.y = Mathf.Clamp(scroll.y + frame.UiScroll.y * 340 * Time.unscaledDeltaTime, 0, Mathf.Max(0, actions.Length * rowHeight - viewportHeight));
            if (frame.Pressed("ui_accept")) Begin();
        }

        void Begin() { input.BeginRebindCapture(actions[selected], category); captureGuard = true; }

        static string Label(InputBindingSpec binding)
        {
            string path = binding.path.Replace("<Keyboard>/", "").Replace("<Mouse>/", "Muis ").Replace("<Gamepad>/", "");
            if (binding.kind == "axis" || path.EndsWith("/x", StringComparison.Ordinal) || path.EndsWith("/y", StringComparison.Ordinal))
                path += binding.direction < 0 ? " −" : " +";
            if (binding.shift) path = "Shift + " + path;
            if (binding.ctrl) path = "Ctrl + " + path;
            if (binding.alt) path = "Alt + " + path;
            if (binding.meta) path = "Meta + " + path;
            return path;
        }

        /// <summary>True when the last drawn layout kept at least two action rows in view (probe-visible).</summary>
        public bool LayoutFits { get; private set; } = true;
        /// <summary>The window rect and the action list viewport of the last draw (logical units).</summary>
        public Rect Bounds { get; private set; }
        public Rect ListView { get; private set; }

        static TextTier Fit(string text, float width) => PixelText.Advance(text, TextTier.Body) <= width ? TextTier.Body : TextTier.Small;
        bool Button(Rect rect, string text, bool enabled)
        {
            var inner = PixelUi.Inset("button_normal", rect);
            return PixelUi.Button(rect, text, false, enabled, Fit(text, inner.width));
        }

        public void Draw(Rect bounds)
        {
            if (!IsOpen) return;
            Bounds = bounds;
            // Pointer widgets follow the same one-device policy as gameplay.
            bool pointer = !input.ControllerActive && !input.Capturing;
            var ui = PixelUi.UiPx; float g = 3 * ui.y, body = PixelText.LineHeight(TextTier.Body), button = body + 7 * ui.y;
            string[] categories = { "keyboard", "controller" }, names = { "Toetsenbord / muis", "Controller" };
            Rect TabRect(int index, bool chosen)
            {
                float x = bounds.x + 14 * ui.x;
                for (int i = 0; i < index; i++) x += PixelText.Advance(names[i], TextTier.Body) + 16 * ui.x + 2 * ui.x;
                return new Rect(x, bounds.y - 14 * ui.y, PixelText.Advance(names[index], TextTier.Body) + 16 * ui.x, (chosen ? 20 : 16) * ui.y);
            }
            int current = category == "controller" ? 1 : 0;
            // Unselected tabs lie behind the window, the selected one in front of it.
            for (int i = 0; i < 2; i++) if (i != current && PixelUi.Tab(TabRect(i, false), names[i], false) && pointer) category = categories[i];
            PixelUi.Frame("window", bounds);
            PixelUi.Tab(TabRect(current, true), names[current], true);
            if (PixelUi.Close(bounds) && pointer) { Toggle(); return; }
            var content = PixelUi.Inset("window", bounds);
            float x0 = content.x + 4 * ui.x, width = content.xMax - 4 * ui.x - x0, y = content.y + ui.y, bottom = content.yMax - ui.y;
            float large = PixelText.LineHeight(TextTier.Large);
            PixelText.Draw(new Rect(x0, y, width, large), PersistsChanges ? "Bediening — je Unity-profiel" : "Bediening — deze proefsessie", TextTier.Large, UiTones.Ink, null, TextAnchor.UpperLeft, false); y += large;
            string intro = PersistsChanges ? "Wijzigingen worden opgeslagen in je aparte Unity-profiel." : "Open of importeer een Unity-profiel om je wijzigingen te bewaren.";
            float introHeight = PixelText.Height(intro, TextTier.Small, width);
            PixelText.Draw(new Rect(x0, y, width, introHeight), intro, TextTier.Small, UiTones.InkQuiet); y += introHeight + g;

            // From the bottom up: the hint lines, the capture prompt, the three buttons; the list takes the rest.
            string hint = "Rechterstick: lijst schuiven. Conflicten wisselen koppelingen; Esc en richten blijven bereikbaar.";
            string help = input.Capturing ? null : "D-pad / linkerstick: actie  ·  A / Enter: wijzigen  ·  B / Esc: sluiten  ·  LB / RB: apparaat";
            float hintHeight = PixelText.Height(hint, TextTier.Small, width), helpHeight = help == null ? 0 : PixelText.Height(help, TextTier.Small, width);
            float at = bottom - hintHeight;
            PixelText.Draw(new Rect(x0, at, width, hintHeight), hint, TextTier.Small, UiTones.InkQuiet);
            if (help != null) { at -= helpHeight; PixelText.Draw(new Rect(x0, at, width, helpHeight), help, TextTier.Small, UiTones.InkQuiet); }
            else
            {
                string prompt = "Druk nieuwe invoer voor: " + input.ActionLabel(actions[selected]);
                string message = input.CaptureMessage == "" ? "Kies " + (category == "controller" ? "een knop, stickrichting of trigger (rechterstick blijft richten)." : "een toets of muisknop; Esc annuleert.") : input.CaptureMessage;
                float messageHeight = PixelText.Height(message, TextTier.Body, width), promptHeight = PixelText.Height(prompt, TextTier.Body, width);
                at -= messageHeight; PixelText.Draw(new Rect(x0, at, width, messageHeight), message, TextTier.Body, UiTones.Ink);
                at -= promptHeight; PixelText.Draw(new Rect(x0, at, width, promptHeight), prompt, TextTier.Body, UiTones.GoldOnParchment);
            }
            at -= g + button;
            float buttonGap = 6 * ui.x, share = width - 2 * buttonGap, first = share * .42f, second = share * .36f, third = share - first - second;
            if (Button(new Rect(x0, at, first, button), "Geselecteerde actie wijzigen", pointer) && pointer) Begin();
            if (Button(new Rect(x0 + first + buttonGap, at, second, button), "Herstel deze categorie", pointer) && pointer) input.ResetBindings(category);
            if (Button(new Rect(x0 + first + second + 2 * buttonGap, at, third, button), "Sluiten", pointer) && pointer) { Toggle(); return; }

            // The action list: a ledger card with rows; the selected row has the gold rim and the focus arrow.
            var list = new Rect(x0, y, width, Mathf.Max(2 * button + 9 * ui.y, at - g - y));
            PixelUi.Frame("window_inner", list); var view = PixelUi.Inset("window_inner", list);
            rowHeight = button; viewportHeight = Mathf.Max(rowHeight, view.height);
            float full = actions.Length * rowHeight; if (full > view.height) view.width -= 3 + 7 * ui.x;
            ListView = view; LayoutFits = view.height >= 2 * rowHeight - .01f && list.yMax <= at - g + .01f;
            var e = Event.current; bool inside = view.Contains(e.mousePosition);
            if (pointer && inside && e.type == EventType.ScrollWheel) { scroll.y += e.delta.y * rowHeight / 3; e.Use(); }
            scroll.y = pointer ? PixelUi.Rail(view, scroll.y, full) : Mathf.Clamp(scroll.y, 0, Mathf.Max(0, full - view.height));
            if (!pointer) PixelUi.RailFace(view, scroll.y, full);
            float labelWidth = Mathf.Min(320, view.width * .45f), indent = 10 * ui.x;
            GUI.BeginGroup(view);
            for (int index = 0; index < actions.Length; index++)
            {
                float rowY = index * rowHeight - scroll.y; if (rowY + rowHeight < 0 || rowY > view.height) continue;
                var row = new Rect(indent, rowY, labelWidth, rowHeight - ui.y); bool chosen = selected == index;
                string name = input.ActionLabel(actions[index]); var face = PixelUi.Inset("button_normal", row);
                PixelUi.Frame("button", row, chosen ? UiState.Selected : UiState.Normal); if (chosen) PixelUi.FocusArrow(row);
                PixelText.Draw(face, name, Fit(name, face.width), UiTones.Ink, null, TextAnchor.MiddleCenter, false);
                if (pointer && inside && PixelUi.Clicked(row)) selected = index;
                string bindings = string.Join(" / ", input.Bindings(actions[index]).Where(b => b.category == category).Select(Label));
                if (bindings == "") bindings = "Niet ingesteld";
                var text = new Rect(row.xMax + 6 * ui.x, rowY, view.width - row.xMax - 6 * ui.x, rowHeight - ui.y);
                PixelText.Draw(text, bindings, Fit(bindings, text.width), bindings == "Niet ingesteld" ? UiTones.InkQuiet : UiTones.Ink, null, TextAnchor.MiddleLeft, false);
            }
            GUI.EndGroup();
        }
    }
}
