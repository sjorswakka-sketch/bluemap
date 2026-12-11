using System;
using System.Collections.Generic;
using System.Linq;
using BlueMapMigration.Completion;
using BlueMapMigration.Foundation;
using BlueMapMigration.Phase6;
using BlueMapMigration.Player;
using UnityEngine;

namespace BlueMapMigration.Inventory
{
    /// <summary>
    /// The original six-column backpack and two-column stock ledger share one selected item contract.
    /// The route owns the input source, world lock and physical-store context. This view never opens a
    /// save, changes a world object, polls a second device, or supplies materials from a remote store.
    /// Coordinates use the route HUD's 1152 by 648 logical canvas; every interactive area is clipped.
    /// Drawn in style 2 (wood and parchment): PixelUi pieces, PixelText bitmap text and PixelTextField search.
    /// </summary>
    public sealed class InventoryPanel
    {
        public const int Columns = 6, PageSize = 24;
        // Ledger rows scroll inside the parchment of the window_inner card, clear of its wooden rim. The scrolled area holds
        // exactly LedgerRows whole rows and the scroll always stops on a row edge, so no row is ever cut at the top or bottom.
        const int LedgerRows = 5;
        const float LedgerPad = 12f;
        public const float RowHeight = 34f, LedgerHeight = LedgerRows * RowHeight + 2 * LedgerPad, StickRepeatSeconds = .13f;
        const float LedgerInner = LedgerHeight - 2 * LedgerPad;
        public static readonly Rect PanelRect = new Rect(76, 68, 1000, 556);
        public static readonly Rect BagGridRect = new Rect(98, 208, 496, 328);
        public static readonly Rect BagListRect = new Rect(98, 208, 468, LedgerHeight);
        public static readonly Rect StockListRect = new Rect(586, 208, 468, LedgerHeight);
        readonly InventoryModel model;
        readonly Phase6Catalog catalog;
        readonly Func<string, string> translate;
        readonly Func<string, string, string> bilingual;
        readonly HashSet<string> consumables;
        readonly Dictionary<string, Texture2D> sheets = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        readonly Dictionary<string, string> aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, int> densities = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly List<string>[] rows = { new List<string>(), new List<string>() };
        readonly int[] indices = { 0, 0 };
        readonly float[] scroll = { 0, 0 };
        readonly string[] selected = { "", "" };
        readonly string[] categoriesNl = { "Alles", "Grondstoffen", "Landbouw", "Eten & drinken", "Gereedschap & uitrusting", "Verhaal & sleutels" };
        readonly string[] categoriesEn = { "Everything", "Materials", "Farming", "Food & drink", "Tools & equipment", "Story & keys" };
        readonly string[] sortsNl = { "Gevonden", "Categorie", "Naam", "Aantal" };
        readonly string[] sortsEn = { "Found", "Category", "Name", "Quantity" };
        string query = "", message = "", pending = "", pendingItem = "";
        long pendingAmount;
        bool pendingDeposit, pendingConfirm = true, controller, letters, clearSearchFocus, searchHasFocus, requestSearchFocus, blocked;
        int category, focus, actionIndex, letterIndex;
        InputFrame lastHandledFrame;
        float stickWait, repeatWait, detailScroll;
        bool onlyFavorites;
        public bool IsOpen { get; private set; }
        public string Kind { get; private set; } = "bag";
        public bool IsStorage => Kind != "bag";
        public bool IsReadOnly => IsStorage && model.NearbyKind != Kind;
        public bool ControllerActive => controller;
        public bool LettersVisible => letters;
        public bool SearchEditing => !controller && searchHasFocus && !letters && pending == "";
        public bool ConfirmationVisible => pending != "";
        public string PendingAction => pending;
        public long PendingQuantity => pendingAmount;
        public int ActivePane { get; private set; }
        public int FocusZone => focus;
        public string FocusName => letters ? "letters" : pending != "" ? "confirmation" : new[] { "items", "search", "category", "sort", "favorites", "actions", "bulk", "details", "destination", "close", "character" }[focus];
        public string Query => query;
        public int Category => category;
        public bool FavoritesOnly => onlyFavorites;
        public int Page => IsStorage ? 0 : SelectedIndex / PageSize;
        public int LastRowsDrawn { get; private set; }
        public int VisibleRows => IsStorage ? (int)(LedgerInner / RowHeight) : PageSize;
        /// <summary>Style-2 pieces and glyph quads drawn by the last repaint of this panel (probe evidence).</summary>
        public int PixelFramesDrawn { get; private set; }
        public int GlyphsDrawn { get; private set; }
        /// <summary>The window frame of the last repaint in screen px; every edge lies on the ui-px grid.</summary>
        public Rect PanelScreenRect { get; private set; }
        public int Repaints { get; private set; }
        public IReadOnlyList<string> Ids => rows[ActivePane];
        public IReadOnlyList<string> BagIds => rows[0];
        public IReadOnlyList<string> StockIds => rows[1];
        public string SelectedId => rows[ActivePane].Count == 0 ? "" : rows[ActivePane][Mathf.Clamp(indices[ActivePane], 0, rows[ActivePane].Count - 1)];
        public int SelectedIndex
        {
            get => indices[ActivePane];
            set { indices[ActivePane] = Mathf.Clamp(value, 0, Math.Max(0, rows[ActivePane].Count - 1)); RememberSelection(); EnsureVisible(); }
        }
        public float Scroll
        {
            get => scroll[ActivePane];
            set { scroll[ActivePane] = Mathf.Clamp(value, 0, MaximumScroll(ActivePane)); }
        }
        public Rect ViewportRect => IsStorage ? (ActivePane == 0 ? BagListRect : StockListRect) : BagGridRect;
        public Rect SelectedScreenRect
        {
            get
            {
                if (SelectedId == "") return Rect.zero;
                if (IsStorage) { Rect view = ViewportRect; return new Rect(view.x + LedgerPad, view.y + LedgerPad + SelectedIndex * RowHeight - Scroll, view.width - 2 * LedgerPad - 16, RowHeight); }
                int local = SelectedIndex % PageSize; return new Rect(BagGridRect.x + local % Columns * 84, BagGridRect.y + local / Columns * 84, 76, 76);
            }
        }
        public Rect RenderedSelectedBounds { get; private set; }
        /// <summary>The last item icon of the last repaint in screen px (style-2 icon or source fallback): square, a whole multiple of 16 ui px, on the ui-px grid.</summary>
        public Rect IconScreenRect { get; private set; }
        /// <summary>True when that icon was the style-2 icon; false when the source sheet was the fallback (only for an icon style 2 does not have; style 2 is always on).</summary>
        public bool IconStyle2 { get; private set; }
        public bool SelectionVisible => SelectedId == "" || Contains(ViewportRect, SelectedScreenRect);
        public bool LayoutFits => LayoutRects().All(r => Contains(new Rect(0, 0, 1152, 648), r));
        public string SummaryText { get; set; } = "";
        public Func<string, bool> CanUse { get; set; }
        public Func<string, string> ItemUses { get; set; }
        public event Action<string> UseRequested;
        public event Action Closed;
        public event Action<string> ContextRequested;
        public event Action CharacterRequested;

        [Serializable] sealed class AliasManifest { public AliasEntry[] aliases = Array.Empty<AliasEntry>(); }
        [Serializable] sealed class AliasEntry { public string name = "", originalTextureId = "", detailedTextureId = ""; public int density = 1; }

        public InventoryPanel(InventoryModel inventory, Phase6Catalog sourceCatalog, Func<string, string> translateSource, Func<string, string, string> text)
        {
            model = inventory ?? throw new ArgumentNullException(nameof(inventory));
            catalog = sourceCatalog;
            translate = translateSource ?? (s => s);
            bilingual = text ?? ((nl, en) => nl);
            consumables = new HashSet<string>(model.Oracle.Require("catalogs").Require("consumables").Items.Select(value => value.AsString()), StringComparer.Ordinal);
            if (catalog != null && catalog.graphicsSource != null)
            {
                var manifest = JsonUtility.FromJson<AliasManifest>(catalog.graphicsSource.text);
                foreach (var alias in manifest?.aliases ?? Array.Empty<AliasEntry>())
                    if (!string.IsNullOrEmpty(alias.name) && !string.IsNullOrEmpty(alias.detailedTextureId))
                    { aliases[alias.name] = alias.detailedTextureId; densities[alias.name] = Math.Max(1, alias.density); }
            }
        }
        string T(string nl, string en) => bilingual(nl, en);
        string Tr(string value) => translate(value ?? "");
        // The old per-store accents, mapped to the nearest style-2 ramp tone 3 (contract section 5).
        Color Accent => UiTones.NearestTone3(Kind == "home" ? new Color(.70f, .83f, .57f) : Kind == "coast" ? new Color(.45f, .78f, .85f) : new Color(.57f, .77f, .92f));
        static Color Ink => UiTones.Ink;
        static Color Quiet => UiTones.InkQuiet;
        static bool Contains(Rect outer, Rect inner) => inner.xMin >= outer.xMin - .5f && inner.yMin >= outer.yMin - .5f && inner.xMax <= outer.xMax + .5f && inner.yMax <= outer.yMax + .5f;
        public IReadOnlyList<Rect> LayoutRects() => new[] { PanelRect, new Rect(98, 82, 380, 36), HeroRect, SearchRect, LettersRect, CategoryRect, SortRect, FavoritesRect, BagGridRect, BagListRect, StockListRect, BagDetailRect, LedgerDetailRect, new Rect(98, ActionY, 956, ButtonHeight), new Rect(98, BulkY, 956, ButtonHeight), HintRect, TabRect(0, true), TabRect(2, true), LettersBox, ConfirmBox };
        // Storage rows under the two ledgers: the detail card (name line + at least two small lines also at 960x540), the
        // transfer buttons and the bulk buttons. Buttons are 36 high: Body fits the face at 1152 (18 ui px), Small at 960 (15 ui px).
        const float ButtonHeight = 36f, ActionY = 508f, BulkY = 552f;
        static readonly Rect BagDetailRect = new Rect(624, 208, 430, 328), LedgerDetailRect = new Rect(98, 410, 956, 90);
        // The overlay boxes leave the confirm frame's 11-ui-px inset clear of their content also at 960x540 (2.4 logical per ui px).
        static readonly Rect HintRect = new Rect(98, 628, 956, 18), LettersBox = new Rect(130, 190, 892, 278), ConfirmBox = new Rect(296, 210, 560, 236);
        // Filter row: each face fits its longest NL/EN label (Body at 1152, Small at 960); the hero button sits below the window's top band.
        // The filter row is 34 high, so Body sits on the face at 1152 (17 ui px); the hero button (30) uses Small at every size.
        static readonly Rect HeroRect = new Rect(494, 90, 122, 30), SearchRect = new Rect(98, 148, 210, 34), LettersRect = new Rect(316, 148, 90, 34),
            CategoryRect = new Rect(414, 148, 250, 34), SortRect = new Rect(672, 148, 205, 34), FavoritesRect = new Rect(885, 148, 167, 34);
        static Rect TabRect(int index, bool selected) { Vector2 ui = PixelUi.UiPx; return new Rect(628 + index * 132, PanelRect.y - 14 * ui.y, 122, (selected ? 20 : 16) * ui.y); }

        public void Open(string kind = "bag")
        {
            if (kind != "bag" && kind != "home" && kind != "coast") throw new ArgumentOutOfRangeException(nameof(kind));
            ContextRequested?.Invoke(kind);
            Kind = kind; IsOpen = true; ActivePane = 0; focus = 0; letters = false; pending = ""; message = ""; clearSearchFocus = true;
            query = ""; category = 0; onlyFavorites = false; detailScroll = 0; searchHasFocus = false;
            for (int pane = 0; pane < 2; pane++) { indices[pane] = 0; scroll[pane] = 0; selected[pane] = ""; }
            stickWait = repeatWait = 0; lastHandledFrame = null; Refresh(); EnsureVisible();
        }
        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false; letters = false; pending = ""; Closed?.Invoke();
        }
        public void SetControllerActive(bool active)
        {
            if (active && !controller) { EnsureVisible(); clearSearchFocus = true; searchHasFocus = false; }
            controller = active;
        }
        public void ChangeKind(string kind)
        {
            if (kind != "bag" && kind != "home" && kind != "coast") throw new ArgumentOutOfRangeException(nameof(kind));
            if (kind == Kind) return;
            ContextRequested?.Invoke(kind); Kind = kind; ActivePane = 0; focus = 0; letters = false; pending = ""; message = ""; clearSearchFocus = true; Refresh(); EnsureVisible();
        }
        public void SetQuery(string value) { query = value ?? ""; Refresh(); }
        public void FocusSearch() { focus = 1; requestSearchFocus = true; clearSearchFocus = false; }
        public void SetCategory(int value) { category = Mathf.Clamp(value, 0, 5); Refresh(); }
        public void SetFavoritesOnly(bool value) { onlyFavorites = value; Refresh(); }
        public void SetSort(int value) { model.SetSort(Mathf.Clamp(value, 0, 3)); Refresh(); }
        public void SetFocus(int value) { focus = Mathf.Clamp(value, 0, 10); if (!IsStorage && focus == 6) focus = 7; if (focus != 1) clearSearchFocus = true; }
        public void SwitchPane(int pane) { ActivePane = IsStorage ? Mathf.Clamp(pane, 0, 1) : 0; focus = 0; clearSearchFocus = true; RememberSelection(); EnsureVisible(); }
        public void MoveSelection(int delta)
        {
            if (rows[ActivePane].Count == 0) return;
            SelectedIndex = Mathf.Clamp(SelectedIndex + delta, 0, rows[ActivePane].Count - 1); focus = 0;
        }
        public void Refresh()
        {
            for (int pane = 0; pane < 2; pane++)
            {
                string old = selected[pane]; int oldIndex = indices[pane];
                rows[pane].Clear();
                if (pane == 0) rows[pane].AddRange(model.Ids(model.State.Get("inventory"), query, category, onlyFavorites));
                else if (IsStorage) rows[pane].AddRange(model.Ids(model.Stock(Kind), query, category, onlyFavorites));
                int existing = old == "" ? -1 : rows[pane].IndexOf(old);
                indices[pane] = existing >= 0 ? existing : Mathf.Clamp(oldIndex, 0, Math.Max(0, rows[pane].Count - 1));
                selected[pane] = rows[pane].Count == 0 ? "" : rows[pane][indices[pane]];
                scroll[pane] = Mathf.Clamp(scroll[pane], 0, MaximumScroll(pane));
            }
            EnsureVisible();
        }
        void RememberSelection() { selected[ActivePane] = SelectedId; detailScroll = 0; }
        float MaximumScroll(int pane) => Math.Max(0, rows[pane].Count * RowHeight - LedgerInner);
        void EnsureVisible()
        {
            if (!IsStorage) return;
            float top = indices[ActivePane] * RowHeight;
            if (top < scroll[ActivePane]) scroll[ActivePane] = top;
            else if (top + RowHeight > scroll[ActivePane] + LedgerInner) scroll[ActivePane] = top + RowHeight - LedgerInner;
            scroll[ActivePane] = Mathf.Clamp(scroll[ActivePane], 0, MaximumScroll(ActivePane));
        }

        /// <summary>Consumes the route's already-arbitrated snapshot, including real right-stick events.</summary>
        public void HandleInput(InputFrame frame, double delta)
        {
            if (!IsOpen || frame == null) return;
            // A sample is consumed once. Synchronous native probes can legitimately deliver several
            // distinct Input System samples before the next rendered frame.
            if (ReferenceEquals(lastHandledFrame, frame)) return;
            lastHandledFrame = frame; SetControllerActive(frame.ControllerActive);
            stickWait = Math.Max(0, stickWait - (float)delta); repeatWait = Math.Max(0, repeatWait - (float)delta);
            if (frame.Pressed("ui_cancel") || frame.Pressed("pause") && !SearchEditing)
            {
                if (pending != "") { pending = ""; return; }
                if (letters) { letters = false; focus = 1; return; }
                Close(); return;
            }
            bool accept = frame.Pressed("ui_accept") || frame.Pressed("interact");
            int horizontal = frame.Pressed("ui_right") ? 1 : frame.Pressed("ui_left") ? -1 : 0;
            int vertical = frame.Pressed("ui_down") ? 1 : frame.Pressed("ui_up") ? -1 : 0;
            if (pending != "")
            {
                if (horizontal != 0 || vertical != 0) pendingConfirm = !pendingConfirm;
                if (accept) { if (pendingConfirm) ConfirmPending(); else pending = ""; }
                return;
            }
            if (letters)
            {
                if (horizontal != 0) letterIndex = Mathf.Clamp(letterIndex + horizontal, 0, 29);
                if (vertical > 0) letterIndex = letterIndex < 13 ? letterIndex + 13 : letterIndex < 26 ? 26 + Math.Min(3, (letterIndex - 13) / 4) : letterIndex;
                if (vertical < 0) letterIndex = letterIndex >= 26 ? Math.Min(25, 13 + (letterIndex - 26) * 4) : Math.Max(0, letterIndex - 13);
                if (accept) ActivateLetter(letterIndex);
                return;
            }
            if (frame.Pressed("ui_next_tab")) CycleFocus(1);
            if (frame.Pressed("ui_prev_tab")) CycleFocus(-1);
            if (!controller && !IsStorage && !SearchEditing && frame.UiScroll.y != 0)
            {
                Vector2 point = new Vector2(frame.MousePosition.x * 1152f / Math.Max(1, Screen.width), (Screen.height - frame.MousePosition.y) * 648f / Math.Max(1, Screen.height));
                if (BagGridRect.Contains(point)) MoveSelection((frame.UiScroll.y < 0 ? 1 : -1) * Columns);
            }
            if (controller && frame.UiScroll.magnitude > .45f && stickWait <= 0)
            {
                if (focus == 7) detailScroll = Math.Max(0, detailScroll + Math.Sign(frame.UiScroll.y) * 28);
                else if (IsStorage && Math.Abs(frame.UiScroll.x) > Math.Abs(frame.UiScroll.y)) SwitchPane(frame.UiScroll.x < 0 ? 0 : 1);
                else if (Math.Abs(frame.UiScroll.y) > .3f) MoveSelection((frame.UiScroll.y > 0 ? 1 : -1) * (IsStorage ? 1 : Columns));
                stickWait = StickRepeatSeconds;
            }
            if (SearchEditing) return; // Typed A/W/S/D/P/I belongs to the search field.
            if (vertical == 0 && horizontal == 0 && repeatWait <= 0 && (controller || focus == 0))
            {
                if (frame.Held("ui_down")) vertical = 1; else if (frame.Held("ui_up")) vertical = -1;
                if (frame.Held("ui_right")) horizontal = 1; else if (frame.Held("ui_left")) horizontal = -1;
            }
            if (vertical != 0 || horizontal != 0) { Navigate(horizontal, vertical); repeatWait = .16f; }
            if (accept) ActivateFocused();
        }
        void CycleFocus(int direction)
        {
            focus = (focus + direction + 11) % 11;
            if (!IsStorage && focus == 6) focus = (focus + direction + 11) % 11;
            actionIndex = 0; if (focus != 1) clearSearchFocus = true;
        }
        void Navigate(int horizontal, int vertical)
        {
            switch (focus)
            {
                case 0:
                    if (IsStorage) { if (horizontal != 0) SwitchPane(horizontal < 0 ? 0 : 1); if (vertical != 0) MoveSelection(vertical); }
                    else MoveSelection(horizontal + vertical * Columns);
                    break;
                case 1: if (vertical != 0) CycleFocus(vertical); break;
                case 2: SetCategory((category + (horizontal != 0 ? horizontal : vertical) + 6) % 6); break;
                case 3: SetSort((model.Sort + (horizontal != 0 ? horizontal : vertical) + 4) % 4); break;
                case 4: if (horizontal != 0 || vertical != 0) SetFavoritesOnly(!onlyFavorites); break;
                case 5: actionIndex = Mathf.Clamp(actionIndex + (horizontal != 0 ? horizontal : vertical), 0, IsStorage ? 3 : 1); break;
                case 6: actionIndex = Mathf.Clamp(actionIndex + (horizontal != 0 ? horizontal : vertical), 0, 1); break;
                case 7: detailScroll = Math.Max(0, detailScroll + (vertical != 0 ? vertical : horizontal) * 24); break;
                case 8: ChangeKind((horizontal != 0 ? horizontal : vertical) > 0 ? Kind == "bag" ? "home" : Kind == "home" ? "coast" : "bag" : Kind == "bag" ? "coast" : Kind == "coast" ? "home" : "bag"); focus = 8; break;
                case 9: break;
                case 10: break;
            }
        }
        void ActivateFocused()
        {
            switch (focus)
            {
                case 0: if (IsStorage) ActivateTransfer(1); else UseSelected(); break;
                case 1: letters = true; letterIndex = 0; break;
                case 2: SetCategory((category + 1) % 6); break;
                case 3: SetSort((model.Sort + 1) % 4); break;
                case 4: SetFavoritesOnly(!onlyFavorites); break;
                case 5:
                    if (IsStorage) { if (actionIndex == 3) ToggleFavorite(); else ActivateTransfer(actionIndex == 0 ? 1 : actionIndex == 1 ? 10 : 0); }
                    else if (actionIndex == 0) UseSelected(); else ToggleFavorite();
                    break;
                case 6: RequestBulk(actionIndex == 0); break;
                case 7: focus = 0; break;
                case 8: ChangeKind(Kind == "bag" ? "home" : Kind == "home" ? "coast" : "bag"); focus = 8; break;
                case 9: Close(); break;
                case 10: CharacterRequested?.Invoke(); break;
            }
        }
        void UseSelected()
        {
            string id = SelectedId;
            if (id == "" || CanUse == null || !CanUse(id)) return;
            UseRequested?.Invoke(id); Refresh();
        }
        public void ToggleFavorite()
        {
            if (SelectedId == "") return;
            model.ToggleFavorite(SelectedId); Refresh();
        }
        public void ActivateTransfer(long amount)
        {
            if (!IsStorage || SelectedId == "" || IsReadOnly) return;
            bool deposit = ActivePane == 0; long movable = model.Movable(SelectedId, deposit, Kind);
            if (amount == 0)
            {
                if (movable == 0) return;
                pending = "stack"; pendingItem = SelectedId; pendingAmount = movable; pendingDeposit = deposit; pendingConfirm = true;
            }
            else if (amount > 0 && amount <= movable)
            { if (model.Transfer(SelectedId, amount, deposit, Kind)) message = amount + T(" verplaatst.", " moved."); Refresh(); }
        }
        public void RequestBulk(bool existingOnly)
        {
            if (!IsStorage || IsReadOnly) return;
            pendingAmount = 0;
            foreach (string id in model.Ids(model.State.Get("inventory")))
            {
                if (model.Favorite(id) || (existingOnly ? model.StockCount(id, Kind) == 0 : model.ItemType(id) != "material")) continue;
                pendingAmount += model.Movable(id, true, Kind);
            }
            if (pendingAmount == 0) { message = T("Niets te verplaatsen. Favorieten blijven bij je.", "Nothing to move. Favorites stay with you."); return; }
            pending = existingOnly ? "existing" : "materials"; pendingItem = ""; pendingConfirm = true;
        }
        public void ConfirmPending()
        {
            if (pending == "") return;
            string action = pending; pending = "";
            // Revalidate at the moment of commit: opening a confirmation does not reserve storage room.
            if (IsReadOnly) { message = T("Loop naar de kist om te verplaatsen.", "Walk to the chest to move items."); return; }
            if (action == "stack")
            {
                if (pendingAmount > 0 && pendingAmount <= model.Movable(pendingItem, pendingDeposit, Kind) && model.Transfer(pendingItem, pendingAmount, pendingDeposit, Kind))
                    message = pendingAmount + T(" verplaatst.", " moved.");
                else message = T("De voorraad is veranderd. Kies de stapel opnieuw.", "The stock changed. Select the stack again.");
            }
            else { long moved = model.Bulk(action == "existing", Kind); message = moved + T(" verplaatst. Favorieten zijn overgeslagen.", " moved. Favorites were skipped."); }
            Refresh();
        }
        void ActivateLetter(int index)
        {
            if (index < 26) SetQuery(query + (char)('A' + index));
            else if (index == 26) SetQuery(query + " ");
            else if (index == 27) SetQuery(query.Length == 0 ? "" : query.Substring(0, query.Length - 1));
            else if (index == 28) SetQuery("");
            else { letters = false; focus = 0; }
        }

        /// <summary>Every NL/EN string this panel can draw in the current language, plus all item names and descriptions (glyph census).</summary>
        public string CoverageText()
        {
            var all = new System.Text.StringBuilder();
            foreach (string s in categoriesNl.Concat(categoriesEn).Concat(sortsNl).Concat(sortsEn)) all.Append(s);
            all.Append("Huisvoorraad Home stock Havenkist Harbor chest Je spullen Your belongings Je held Your hero Tas Backpack Huis Home Haven Harbor ★☆›‹×–→←·… 0123456789/");
            all.Append("Alles wat je bij je draagt; geen limiet op het aantal soorten. Everything you carry; no limit on the number of item kinds.");
            all.Append("Voorraad op afstand · loop naar de kist om voorwerpen te verplaatsen. Viewing stock remotely · walk to the chest to move items.");
            all.Append("Binnen bereik · recepten gebruiken eerst je tas, daarna deze kist. Within reach · recipes use your backpack first, then this chest.");
            all.Append("Rechterstick: bladeren · schouderknoppen: bediening kiezen · A: bevestigen · B: terug Right stick: browse · shoulder buttons: select a control · A: confirm · B: back");
            all.Append("Pijlen: kiezen · E / Enter: gebruiken · PageUp / PageDown: bediening kiezen · Esc: terug Arrows: select · E / Enter: use · PageUp / PageDown: select a control · Esc: back");
            all.Append("Zoek een voorwerp… Search for an item… Letters Volgorde: Order: Favorieten Favorites Bij je Carried soorten kinds Geselecteerd voorwerp Selected item Geen voorwerpen No items");
            all.Append("Kies een voorwerp om de beschrijving te lezen. Select an item to read its description. Gebruiken Use Favoriet verwijderen Remove favorite Favoriet bewaren Keep as favorite");
            all.Append("per stapel per stack verplaatsbaar movable Hele stapel Whole stack Favoriet Favorite Bestaande stapels aanvullen Top up existing stacks Grondstoffen opbergen Store materials");
            all.Append("Kies links wat je wilt opbergen, of rechts wat je wilt meenemen. Choose items to store on the left, or items to take on the right.");
            all.Append("Geen voorwerpen met deze filters. No items match these filters. Hier is het nog leeg. There is nothing here yet.");
            all.Append("Zoekletters Search letters Spatie Space Wis letter Delete letter Wis zoekveld Clear search Klaar Done Pijlen: kiezen · A: letter · B: terug Directions: select · A: letter · B: back");
            all.Append("Voorwerpen verplaatsen? Move these items? naar de kist. to the chest. naar je tas. to your backpack. voorwerpen naar de kist. Favorieten blijven bij je. items to the chest. Favorites stay with you.");
            all.Append("Verplaatsen Move Annuleren Cancel verplaatst. moved. Niets te verplaatsen. Nothing to move. Loop naar de kist om te verplaatsen. Walk to the chest to move items.");
            all.Append("De voorraad is veranderd. Kies de stapel opnieuw. The stock changed. Select the stack again. Favorieten zijn overgeslagen. Favorites were skipped.");
            foreach (var item in model.Items.Entries)
            {
                string id = item.Key.AsString(); all.Append(Tr(model.ItemName(id))).Append(Tr(model.ItemDescription(id)));
                string uses = ItemUses?.Invoke(id) ?? ""; if (uses != "") all.Append(Tr(uses));
            }
            all.Append(SummaryText); return all.ToString();
        }

        // ---- style-2 drawing helpers (variant B, wood and parchment) ----
        bool Live => !blocked && !controller;
        static TextTier Fit(string value, TextTier tier, float width) { while (tier > TextTier.Small && PixelText.Advance(value, tier) > width) tier--; return tier; }
        static void Text(Rect rect, string value, TextTier tier, Color ink, TextAnchor align = TextAnchor.UpperLeft, bool wrap = false, bool fit = false)
        {
            value = value ?? "";
            if (fit && !wrap) tier = Fit(value, tier, rect.width);
            else if (fit) while (tier > TextTier.Small && PixelText.Height(value, tier, rect.width) > rect.height) tier--;
            PixelText.DrawAuto(rect, value, tier, ink, align, wrap);
        }
        /// <summary>Body only when its line fits the snapped face of button_normal (1 ui px of the lower lip as slack), else Small; then shrunk to the width.</summary>
        static TextTier ButtonTier(Rect rect, string label)
        {
            float face = PixelUi.Inset("button_normal", rect).height + PixelUi.UiPx.y + .01f;
            return Fit(label, PixelText.LineHeight(TextTier.Body) <= face ? TextTier.Body : TextTier.Small, rect.width - 10 * PixelUi.UiPx.x);
        }
        bool Button(Rect rect, string label, bool focused = false, bool enabled = true)
        { PixelUi.ButtonFace(rect, label, focused, enabled, ButtonTier(rect, label)); return enabled && Live && PixelUi.Clicked(rect); }
        public void Draw()
        {
            if (!IsOpen) return;
            Event e = Event.current;
            if (clearSearchFocus) { clearSearchFocus = false; searchHasFocus = false; }
            // The input source decides device ownership before OnGUI. Residual pointer events cannot
            // operate a scrollbar or focused text field while the controller still owns the menu.
            if (controller && (e.isMouse || e.type == EventType.ScrollWheel)) e.Use();
            if (!controller && e.type == EventType.MouseDown && e.button == 1)
            {
                if (pending != "") pending = "";
                else if (letters) letters = false;
                else Close();
                e.Use(); if (!IsOpen) return;
            }
            if (!controller && !IsStorage && !letters && pending == "" && e.type == EventType.ScrollWheel && e.delta.y != 0 && BagGridRect.Contains(e.mousePosition))
            { if (lastHandledFrame == null || lastHandledFrame.UiScroll.y == 0) MoveSelection((e.delta.y > 0 ? 1 : -1) * Columns); e.Use(); }
            bool repaint = e.type == EventType.Repaint; int countedBefore = PixelUi.CountedFrame, framesBefore = PixelUi.Frames, glyphsBefore = PixelText.Glyphs;
            LastRowsDrawn = 0; RenderedSelectedBounds = Rect.zero; IconScreenRect = Rect.zero; IconStyle2 = false; blocked = letters || pending != "";
            PixelUi.Dim();
            string[] destinations = { "bag", "home", "coast" };
            string[] destinationNames = { T("Tas", "Backpack"), T("Huis", "Home"), T("Haven", "Harbor") };
            int current = Math.Max(0, Array.IndexOf(destinations, Kind));
            // Unselected tabs stand behind the window; the selected tab runs over its top band into the parchment.
            for (int i = 0; i < 3; i++) if (i != current) PixelUi.Tab(TabRect(i, false), destinationNames[i], false);
            PixelUi.Frame("window", PanelRect); if (repaint) PanelScreenRect = PixelUi.LastFrameScreen;
            PixelUi.Tab(TabRect(current, true), destinationNames[current], true);
            if (focus == 8 && controller) PixelUi.FocusArrow(TabRect(current, false));
            string heading = Kind == "home" ? T("Huisvoorraad", "Home stock") : Kind == "coast" ? T("Havenkist", "Harbor chest") : T("Je spullen", "Your belongings");
            TextTier headingTier = Fit(heading, PixelText.FitTier(36), 380);
            Text(new Rect(98, 82, 380, 34), heading, headingTier, Ink, TextAnchor.MiddleLeft);
            Vector2 ui = PixelUi.UiPx; PixelUi.Fill(new Rect(98, 116, Math.Min(380, PixelText.Advance(heading, headingTier)), 2 * ui.y), Accent);
            if (Button(HeroRect, T("Je held", "Your hero"), focus == 10 && controller)) CharacterRequested?.Invoke();
            string subtitle = !IsStorage ? T("Alles wat je bij je draagt; geen limiet op het aantal soorten.", "Everything you carry; no limit on the number of item kinds.")
                : IsReadOnly ? T("Voorraad op afstand · loop naar de kist om voorwerpen te verplaatsen.", "Viewing stock remotely · walk to the chest to move items.")
                : T("Binnen bereik · recepten gebruiken eerst je tas, daarna deze kist.", "Within reach · recipes use your backpack first, then this chest.");
            Text(new Rect(98, 121, 956, 20), subtitle, TextTier.Small, Quiet, TextAnchor.MiddleLeft);
            DrawFilters();
            if (IsStorage) DrawLedger(); else DrawBag();
            // The hint line sits on the dimmed ground under the window: cream ink with its wood shadow.
            Text(HintRect, message != "" ? message : controller
                ? T("Rechterstick: bladeren · schouderknoppen: bediening kiezen · A: bevestigen · B: terug", "Right stick: browse · shoulder buttons: select a control · A: confirm · B: back")
                : T("Pijlen: kiezen · E / Enter: gebruiken · PageUp / PageDown: bediening kiezen · Esc: terug", "Arrows: select · E / Enter: use · PageUp / PageDown: select a control · Esc: back"), TextTier.Small, message != "" ? UiTones.GoldFocus : UiTones.InkOnWood, TextAnchor.MiddleLeft);
            if (!blocked) for (int i = 0; i < 3; i++) if (i != current && Live && PixelUi.Clicked(TabRect(i, false))) { ChangeKind(destinations[i]); break; }
            bool closeClicked = PixelUi.Close(PanelRect, focus == 9 && controller) && Live;
            blocked = false;
            if (letters) DrawLetters();
            if (pending != "") DrawConfirmation();
            if (repaint)
            {
                bool fresh = PixelUi.CountedFrame != countedBefore; Repaints++;
                PixelFramesDrawn = fresh ? PixelUi.Frames : PixelUi.Frames - framesBefore; GlyphsDrawn = fresh ? PixelText.Glyphs : PixelText.Glyphs - glyphsBefore;
            }
            if (closeClicked) Close();
        }
        void DrawFilters()
        {
            Rect searchRect = SearchRect;
            if (controller) searchHasFocus = false;
            if (requestSearchFocus && !controller && !blocked) { searchHasFocus = true; requestSearchFocus = false; }
            bool wasSearchFocused = searchHasFocus;
            if (Live) { string next = PixelTextField.Draw(searchRect, query, ref searchHasFocus, 40); if (next != query) SetQuery(next); }
            // Under an overlay or while the controller owns the menu the field is only drawn: it must not take a click or a key.
            else if (Event.current.type == EventType.Repaint) { bool idle = false; PixelTextField.Draw(searchRect, query, ref idle, 40); }
            if (searchHasFocus) focus = 1;
            else if (focus == 1 && wasSearchFocused) focus = 0;
            if (query == "" && !searchHasFocus) Text(PixelUi.Inset("text_field", searchRect), T("Zoek een voorwerp…", "Search for an item…"), TextTier.Small, Quiet, TextAnchor.MiddleLeft);
            if (focus == 1 && controller) PixelUi.FocusArrow(searchRect);
            if (Button(LettersRect, T("Letters", "Letters"), focus == 1 && controller)) { letters = true; letterIndex = 0; }
            string categoryLabel = T(categoriesNl[category], categoriesEn[category]);
            if (Button(CategoryRect, categoryLabel + " ›", focus == 2 && controller)) { SetCategory((category + 1) % 6); focus = 2; }
            if (Button(SortRect, T("Volgorde: ", "Order: ") + T(sortsNl[model.Sort], sortsEn[model.Sort]) + " ›", focus == 3 && controller)) { SetSort((model.Sort + 1) % 4); focus = 3; }
            if (Button(FavoritesRect, (onlyFavorites ? "★ " : "☆ ") + T("Favorieten", "Favorites"), focus == 4 && controller)) { SetFavoritesOnly(!onlyFavorites); focus = 4; }
        }
        void DrawBag()
        {
            Text(new Rect(98, 186, 496, 18), T("Bij je", "Carried") + " · " + rows[0].Count + T(" soorten", " kinds"), TextTier.Small, focus == 0 ? UiTones.GoldOnParchment : Quiet, TextAnchor.MiddleLeft);
            Text(new Rect(624, 186, 430, 18), T("Geselecteerd voorwerp", "Selected item"), TextTier.Small, focus == 7 ? UiTones.GoldOnParchment : Quiet, TextAnchor.MiddleLeft);
            int first = Page * PageSize, last = Math.Min(first + PageSize, rows[0].Count);
            float countLine = PixelText.LineHeight(TextTier.Small); Vector2 ui = PixelUi.UiPx;
            for (int i = first; i < first + PageSize; i++)
            {
                int local = i - first; Rect rect = new Rect(98 + local % Columns * 84, 208 + local / Columns * 84, 76, 76);
                bool occupied = i < last, chosen = occupied && i == SelectedIndex; string id = occupied ? rows[0][i] : "";
                PixelUi.Slot(rect, chosen, occupied && model.Favorite(id));
                if (!occupied) continue;
                Rect inner = PixelUi.SlotInset(rect);
                DrawIcon(id, new Rect(inner.x, inner.y, inner.width, Math.Max(inner.height - countLine, 16 * ui.y)));
                Text(new Rect(inner.x, inner.yMax - countLine, inner.width - ui.x, countLine), "×" + model.State.Count(id), TextTier.Small, Ink, TextAnchor.MiddleRight);
                if (Live && PixelUi.Clicked(rect)) { SwitchPane(0); SelectedIndex = i; if (Event.current.clickCount > 1) UseSelected(); }
                LastRowsDrawn++; if (chosen) RenderedSelectedBounds = rect;
            }
            if (rows[0].Count == 0) { Rect empty = new Rect(119, 334, 454, 54); PixelUi.Frame("window_inner", empty); Text(PixelUi.Inset("window_inner", empty), EmptyText(), TextTier.Body, Ink, TextAnchor.MiddleCenter, true, true); }
            DrawBagDetail();
            if (Page > 0) { if (PixelUi.Step(new Rect(98, 548, 74, 34), false) && Live) SelectedIndex = Math.Max(0, first - PageSize); }
            Text(new Rect(184, 553, 322, 24), rows[0].Count == 0 ? T("Geen voorwerpen", "No items") : (first + 1) + "–" + last + " / " + rows[0].Count, TextTier.Body, Ink, TextAnchor.MiddleCenter, false, true);
            if (last < rows[0].Count) { if (PixelUi.Step(new Rect(520, 548, 74, 34), true) && Live) SelectedIndex = Math.Min(rows[0].Count - 1, first + PageSize); }
            Text(new Rect(624, 547, 430, 37), SummaryText, TextTier.Small, Quiet, TextAnchor.UpperLeft, true);
        }
        void DrawBagDetail()
        {
            Rect card = BagDetailRect; PixelUi.Frame("window_inner", card);
            if (focus == 7 && controller) PixelUi.FocusArrow(card);
            string id = SelectedId;
            if (id == "") { Text(new Rect(646, 230, 386, 80), T("Kies een voorwerp om de beschrijving te lezen.", "Select an item to read its description."), TextTier.Body, Quiet, TextAnchor.UpperLeft, true); return; }
            DrawIcon(id, new Rect(640, 224, 64, 64)); Text(new Rect(716, 226, 316, 58), Tr(model.ItemName(id)), TextTier.Body, Ink, TextAnchor.MiddleLeft, true, true);
            string body = Tr(model.ItemDescription(id)); string uses = ItemUses?.Invoke(id) ?? "";
            if (uses != "") body += "\n\n" + Tr(uses);
            // Whole Body lines down to 432 (5 at 1152, 4 at 960), then the two 36-high buttons above the card's lower rim.
            DrawDescription(new Rect(646, 296, 386, 136), body, TextTier.Body);
            bool usable = CanUse != null && CanUse(id);
            if (Button(new Rect(646, 440, 386, ButtonHeight), consumables.Contains(id) ? T("Gebruiken", "Use") : T("Bij je · ", "Carried · ") + model.State.Count(id), focus == 5 && actionIndex == 0 && controller, usable)) UseSelected();
            if (Button(new Rect(646, 482, 386, ButtonHeight), model.Favorite(id) ? T("★ Favoriet verwijderen", "★ Remove favorite") : T("☆ Favoriet bewaren", "☆ Keep as favorite"), focus == 5 && actionIndex == 1 && controller)) ToggleFavorite();
        }
        void DrawLedger()
        {
            Text(new Rect(98, 186, 468, 18), T("Bij je", "Carried") + " · " + rows[0].Count + T(" soorten", " kinds"), TextTier.Small, focus == 0 && ActivePane == 0 ? UiTones.GoldOnParchment : Quiet, TextAnchor.MiddleLeft, false, true);
            int count = model.Stock(Kind).Entries.Count();
            Text(new Rect(586, 186, 468, 18), (Kind == "home" ? T("Huis", "Home") : T("Haven", "Harbor")) + " · " + count + (Kind == "home" ? "/144" : "/12") + T(" soorten · ", " kinds · ") + (Kind == "home" ? "999" : "99") + T(" per stapel", " per stack"), TextTier.Small, focus == 0 && ActivePane == 1 ? UiTones.GoldOnParchment : Quiet, TextAnchor.MiddleLeft, false, true);
            DrawList(0, BagListRect); DrawList(1, StockListRect);
            Rect detail = LedgerDetailRect; PixelUi.Frame("window_inner", detail);
            if (focus == 7 && controller) PixelUi.FocusArrow(detail);
            // Everything inside the card's parchment: the name takes one Body line, the description the whole Small lines under it.
            Rect content = PixelUi.Inset("window_inner", detail); content.xMin += 6; content.xMax -= 6;
            string id = SelectedId;
            if (id == "") Text(content, T("Kies links wat je wilt opbergen, of rechts wat je wilt meenemen.", "Choose items to store on the left, or items to take on the right."), TextTier.Body, Quiet, TextAnchor.MiddleLeft, true, true);
            else
            {
                float nameHeight = PixelText.LineHeight(TextTier.Body), textX = content.x + 48;
                DrawIcon(id, new Rect(content.x, content.y, 40, 40));
                Text(new Rect(textX, content.y, content.xMax - textX, nameHeight), Tr(model.ItemName(id)), TextTier.Body, Ink, TextAnchor.MiddleLeft, false, true);
                string body = Tr(model.ItemDescription(id)); string uses = ItemUses?.Invoke(id) ?? ""; if (uses != "") body += "\n" + Tr(uses);
                DrawDescription(new Rect(textX, content.y + nameHeight, content.xMax - textX - 4, content.yMax - content.y - nameHeight), body, TextTier.Small);
            }
            long movable = id == "" ? 0 : model.Movable(id, ActivePane == 0, Kind);
            string arrow = ActivePane == 0 ? " →" : " ←";
            if (Button(new Rect(98, ActionY, 130, ButtonHeight), "1" + arrow, focus == 5 && actionIndex == 0 && controller, movable >= 1)) ActivateTransfer(1);
            if (Button(new Rect(236, ActionY, 142, ButtonHeight), "10" + arrow, focus == 5 && actionIndex == 1 && controller, movable >= 10)) ActivateTransfer(10);
            if (Button(new Rect(386, ActionY, 218, ButtonHeight), T("Hele stapel", "Whole stack") + arrow, focus == 5 && actionIndex == 2 && controller, movable >= 1)) ActivateTransfer(0);
            if (Button(new Rect(612, ActionY, 218, ButtonHeight), id != "" && model.Favorite(id) ? T("★ Favoriet", "★ Favorite") : T("☆ Favoriet", "☆ Favorite"), focus == 5 && actionIndex == 3 && controller, id != "")) ToggleFavorite();
            Text(new Rect(842, ActionY, 212, ButtonHeight), movable + T(" verplaatsbaar", " movable"), TextTier.Body, Quiet, TextAnchor.MiddleLeft, false, true);
            if (Button(new Rect(98, BulkY, 468, ButtonHeight), T("Bestaande stapels aanvullen", "Top up existing stacks"), focus == 6 && actionIndex == 0 && controller, !IsReadOnly)) RequestBulk(true);
            if (Button(new Rect(586, BulkY, 468, ButtonHeight), T("Grondstoffen opbergen", "Store materials"), focus == 6 && actionIndex == 1 && controller, !IsReadOnly)) RequestBulk(false);
        }
        void DrawList(int pane, Rect view)
        {
            PixelUi.Frame("window_inner", view);
            Rect inner = new Rect(view.x + LedgerPad, view.y + LedgerPad, view.width - 2 * LedgerPad, LedgerInner);
            float rowWidth = inner.width - 16, content = rows[pane].Count * RowHeight; Event e = Event.current;
            // One wheel notch moves one whole row; the rail may be dragged freely but the list always rests on a row edge.
            if (Live && e.type == EventType.ScrollWheel && e.delta.y != 0 && view.Contains(e.mousePosition))
            { scroll[pane] = Mathf.Clamp(scroll[pane] + Math.Sign(e.delta.y) * RowHeight, 0, MaximumScroll(pane)); e.Use(); }
            Rect railView = new Rect(inner.x, inner.y, rowWidth, inner.height);
            if (Live) scroll[pane] = PixelUi.Rail(railView, scroll[pane], content); else PixelUi.RailFace(railView, scroll[pane], content);
            scroll[pane] = Mathf.Clamp(Mathf.Round(scroll[pane] / RowHeight) * RowHeight, 0, MaximumScroll(pane));
            int first = Math.Max(0, Mathf.RoundToInt(scroll[pane] / RowHeight)), last = Math.Min(rows[pane].Count, first + LedgerRows);
            GUI.BeginGroup(inner);
            // Row grounds first, so an icon that is a little taller than a row at 960x540 is not cut by the next row's ground.
            for (int i = first; i < last; i++)
            {
                Rect row = new Rect(0, i * RowHeight - scroll[pane] + 1, rowWidth, RowHeight - 2); bool chosen = ActivePane == pane && i == indices[pane];
                if (chosen) { PixelUi.Frame("button_focus", row); RenderedSelectedBounds = new Rect(inner.x + row.x, inner.y + row.y, row.width, row.height); }
                else if (i % 2 == 0) PixelUi.Fill(row, UiTones.Tone("linen", 3));
            }
            for (int i = first; i < last; i++)
            {
                Rect row = new Rect(0, i * RowHeight - scroll[pane] + 1, rowWidth, RowHeight - 2); string id = rows[pane][i];
                DrawIcon(id, new Rect(4, i * RowHeight - scroll[pane], 32, RowHeight));
                Text(new Rect(42, row.y, rowWidth - 132, row.height), (model.Favorite(id) ? "★ " : "") + Tr(model.ItemName(id)), TextTier.Body, Ink, TextAnchor.MiddleLeft, false, true);
                long amount = pane == 0 ? model.State.Count(id) : model.StockCount(id, Kind);
                Text(new Rect(rowWidth - 86, row.y, 78, row.height), "×" + amount, TextTier.Body, Ink, TextAnchor.MiddleRight, false, true);
                if (Live && PixelUi.Clicked(row) && e.mousePosition.y >= 0 && e.mousePosition.y <= inner.height)
                { SwitchPane(pane); SelectedIndex = i; if (e.clickCount > 1) ActivateTransfer(1); }
                LastRowsDrawn++;
            }
            GUI.EndGroup();
            if (rows[pane].Count == 0) Text(new Rect(view.x + 16, view.y + 70, view.width - 32, 62), EmptyText(), TextTier.Body, Quiet, TextAnchor.MiddleCenter, true, true);
        }
        string EmptyText() => query != "" || category != 0 || onlyFavorites ? T("Geen voorwerpen met deze filters.", "No items match these filters.") : T("Hier is het nog leeg.", "There is nothing here yet.");
        void DrawDescription(Rect rect, string body, TextTier tier)
        {
            // The view shows whole lines only and scrolls by whole lines, from a grid-snapped top: no line is ever cut or overlaps.
            rect = PixelUi.Snap(rect);
            float width = rect.width - 16, line = PixelText.LineHeight(tier);
            int lines = Math.Max(1, Mathf.RoundToInt(PixelText.Height(body, tier, width) / line)), shown = Math.Max(1, (int)((rect.height + .01f) / line));
            float view = Math.Min(lines, shown) * line, contentHeight = Math.Max(view, lines * line), maximum = contentHeight - view;
            Event e = Event.current;
            if (Live && e.type == EventType.ScrollWheel && e.delta.y != 0 && maximum > 0 && rect.Contains(e.mousePosition))
            { detailScroll += Math.Sign(e.delta.y) * line; e.Use(); }
            detailScroll = Mathf.Clamp(Mathf.Round(detailScroll / line) * line, 0, maximum);
            Rect railView = new Rect(rect.x, rect.y, width, shown * line); float railContent = Math.Max(shown, lines) * line;
            if (Live) detailScroll = PixelUi.Rail(railView, detailScroll, railContent); else PixelUi.RailFace(railView, detailScroll, railContent);
            detailScroll = Mathf.Clamp(Mathf.Round(detailScroll / line) * line, 0, maximum);
            GUI.BeginGroup(new Rect(rect.x, rect.y, width, view)); PixelText.Draw(new Rect(0, -detailScroll, width, contentHeight), body, tier, Ink); GUI.EndGroup();
        }
        void DrawIcon(string id, Rect rect)
        {
            // The style-2 icon comes first; the original sheet is only the fallback for an icon style 2 does not have.
            if (id != "" && PixelIcons.Draw(model.ItemSheet(id), model.ItemIcon(id), rect)) { IconScreenRect = PixelIcons.LastScreenPlace; IconStyle2 = true; return; }
            if (!TryIcon(id, out Texture2D texture, out Rect atlasRect)) return;
            // The source icon (16 px a tile, times its density) gets the same placement as a style-2 icon: the largest whole
            // multiple of 16 ui px that fits (at least 1), centred, on the screen ui-px grid, so its pixels stay square.
            PixelUi.Map(); float u = PixelUi.Unit; Rect px = PixelUi.SnapPx(rect);
            int times = Math.Max(1, Mathf.FloorToInt(Math.Min(px.width, px.height) / (16 * u) + .001f));
            float size = 16 * times * u, x = px.x + Mathf.Floor((px.width / u - 16 * times) / 2) * u, y = px.y + Mathf.Floor((px.height / u - 16 * times) / 2) * u;
            IconScreenRect = new Rect(x, y, size, size); IconStyle2 = false;
            if (Event.current == null || Event.current.type == EventType.Repaint) GUI.DrawTextureWithTexCoords(PixelUi.FromPx(x, y, size, size), texture, atlasRect);
        }
        public bool HasSourceIcon(string id) => TryIcon(id, out _, out _);
        bool TryIcon(string id, out Texture2D texture, out Rect atlasRect)
        {
            texture = null; atlasRect = Rect.zero;
            if (catalog == null || id == "") return false;
            string sheet = model.ItemSheet(id); string textureId = sheet == "items_equipment" ? "generated:equipment-icons" : aliases.TryGetValue(sheet, out string alias) ? alias : "png:assets/" + sheet + ".png";
            int density = densities.TryGetValue(sheet, out int value) ? value : 1;
            if (!sheets.TryGetValue(textureId, out texture))
            {
                texture = catalog.textures.FirstOrDefault(t => t.definition.id == textureId)?.texture;
                sheets[textureId] = texture;
            }
            if (texture == null) return false;
            float tile = 16 * density, left = model.ItemIcon(id) * tile;
            if (left < 0 || left + tile > texture.width || tile > texture.height) return false;
            atlasRect = new Rect(left / texture.width, (texture.height - tile) / texture.height, tile / texture.width, tile / texture.height); return true;
        }
        void DrawLetters()
        {
            PixelUi.Dim(); PixelUi.Frame("confirm", LettersBox);
            Text(new Rect(164, 224, 824, 28), T("Zoekletters", "Search letters") + " · " + query, TextTier.Body, Ink, TextAnchor.MiddleLeft, false, true);
            for (int i = 0; i < 26; i++) if (Button(new Rect(164 + i % 13 * 64, 271 + i / 13 * 46, 56, 38), ((char)('A' + i)).ToString(), controller && letterIndex == i)) ActivateLetter(i);
            string[] edits = { T("Spatie", "Space"), T("Wis letter", "Delete letter"), T("Wis zoekveld", "Clear search"), T("Klaar", "Done") };
            for (int i = 0; i < 4; i++) if (Button(new Rect(164 + i * 208, 370, 200, 38), edits[i], controller && letterIndex == i + 26)) ActivateLetter(i + 26);
            Text(new Rect(164, 420, 824, 20), T("Pijlen: kiezen · A: letter · B: terug", "Directions: select · A: letter · B: back"), TextTier.Small, Quiet, TextAnchor.MiddleLeft);
        }
        void DrawConfirmation()
        {
            PixelUi.Dim(); PixelUi.Frame("confirm", ConfirmBox);
            TextTier titleTier = PixelText.LineHeight(TextTier.Large) <= 48 ? TextTier.Large : TextTier.Body;
            Text(new Rect(328, 242, 496, 48), T("Voorwerpen verplaatsen?", "Move these items?"), titleTier, Ink, TextAnchor.MiddleLeft, false, true);
            string body = pending == "stack" ? pendingAmount + " × " + Tr(model.ItemName(pendingItem)) + (pendingDeposit ? T(" naar de kist.", " to the chest.") : T(" naar je tas.", " to your backpack."))
                : pendingAmount + T(" voorwerpen naar de kist. Favorieten blijven bij je.", " items to the chest. Favorites stay with you.");
            Text(new Rect(328, 294, 496, 74), body, TextTier.Body, Ink, TextAnchor.UpperLeft, true, true);
            if (Button(new Rect(344, 375, 222, 38), T("Verplaatsen", "Move"), controller && pendingConfirm)) ConfirmPending();
            if (Button(new Rect(590, 375, 222, 38), T("Annuleren", "Cancel"), controller && !pendingConfirm)) pending = "";
        }
    }
}
