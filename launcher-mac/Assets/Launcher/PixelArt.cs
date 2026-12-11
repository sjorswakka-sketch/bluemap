// The game's style-2 look for the Mac launcher (UI variant B: wood and parchment): interface pieces from ui.png/ui.json, the pixel
// font from font-*.png/font.json and the banner, the same art the Windows launcher 2.0 uses. Everything is laid out in game pixels
// and drawn with Unity's immediate GUI at a whole number of screen pixels each, point-filtered, without smoothing.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace BlueMapMacLauncher
{
    /// <summary>One piece of the interface sheet, with its 9-slice borders when it stretches.</summary>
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

    /// <summary>The game's own pixel font: white glyphs in an atlas, tinted per colour.</summary>
    public sealed class PixelFace
    {
        public Texture2D Atlas;
        public int LineHeight, LetterGap, CapTop, CapHeight, Notdef;
        public Dictionary<int, string> Fallbacks = new Dictionary<int, string>();
        public readonly Dictionary<int, Glyph> Glyphs = new Dictionary<int, Glyph>();
        public readonly Dictionary<long, int> Kerning = new Dictionary<long, int>();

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

        /// <summary>Draw one line with its top-left at (x, y), in game pixels.</summary>
        public void Draw(string text, int x, int y, Color ink)
        {
            Color before = GUI.color; GUI.color = ink;
            int pen = 0, previous = -1;
            foreach (int code in Codes(text))
            {
                pen += Kern(previous, code);
                Glyph glyph = Glyphs[code];
                if (glyph.W > 0 && glyph.H > 0) Pixel.Blit(Atlas, glyph.X, glyph.Y, glyph.W, glyph.H, x + pen, y + glyph.Top, glyph.W, glyph.H);
                pen += glyph.Advance; previous = code;
            }
            GUI.color = before;
        }
    }

    public static class Pixel
    {
        public static Texture2D Sheet, Banner;
        public static PixelFace Body, Small;
        public static readonly Dictionary<string, Piece> Pieces = new Dictionary<string, Piece>();
        static readonly Dictionary<string, Color> tones = new Dictionary<string, Color>();
        public static int Zoom = 2; // screen pixels per game pixel
        public static Vector2 Origin; // where game pixel (0, 0) is on the screen
        public static readonly Color None = new Color(0, 0, 0, 0);

        static int Int(object value) { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }

        static Dictionary<string, object> Map(object value) { return (Dictionary<string, object>)value; }

        static int[] Four(Dictionary<string, object> data, string key)
        {
            object value; if (!data.TryGetValue(key, out value) || value == null) return null;
            var list = new List<int>(); foreach (object item in (IEnumerable)value) list.Add(Int(item));
            return list.Count == 4 ? list.ToArray() : null;
        }

        public static Color Html(string text)
        {
            Color colour;
            return ColorUtility.TryParseHtmlString(text, out colour) ? colour : Color.magenta;
        }

        static PixelFace Face(Dictionary<string, object> font, Dictionary<int, string> fallbacks, string name, Texture2D atlas)
        {
            var data = Map(Map(font["faces"])[name]);
            var face = new PixelFace
            {
                Atlas = atlas, LineHeight = Int(data["lineHeight"]), LetterGap = Int(data["letterGap"]),
                CapTop = Int(data["capTop"]), CapHeight = Int(data["capHeight"]), Notdef = Int(font["notdef"]), Fallbacks = fallbacks
            };
            foreach (object item in (IEnumerable)data["glyphs"])
            {
                var glyph = Map(item);
                face.Glyphs[Int(glyph["code"])] = new Glyph { X = Int(glyph["x"]), Y = Int(glyph["y"]), W = Int(glyph["w"]), H = Int(glyph["h"]), Advance = Int(glyph["advance"]), Top = Int(glyph["yOffset"]) };
            }
            foreach (object item in (IEnumerable)data["kerning"])
            {
                var pair = Map(item);
                face.Kerning[PixelFace.Pair(Int(pair["left"]), Int(pair["right"]))] = Int(pair["amount"]);
            }
            return face;
        }

        public static void Load(TextAsset ui, Texture2D sheet, TextAsset font, Texture2D body, Texture2D small, Texture2D banner)
        {
            Sheet = sheet; Banner = banner;
            foreach (var texture in new[] { sheet, body, small, banner }) { texture.filterMode = FilterMode.Point; texture.wrapMode = TextureWrapMode.Clamp; }
            var data = Map(Json.Parse(ui.text));
            Pieces.Clear(); tones.Clear();
            foreach (var entry in Map(data["pieces"]))
            {
                var piece = Map(entry.Value); object edges;
                Pieces[entry.Key] = new Piece
                {
                    X = Int(piece["x"]), Y = Int(piece["y"]), W = Int(piece["w"]), H = Int(piece["h"]), Slice = Four(piece, "slice"), Inset = Four(piece, "inset") ?? new int[4],
                    Tile = piece.TryGetValue("edges", out edges) && (edges as string) == "tile"
                };
            }
            foreach (string group in new[] { "colors", "text" })
                foreach (var entry in Map(data[group])) tones[entry.Key] = Html((string)entry.Value);
            var fonts = Map(Json.Parse(font.text)); var fallbacks = new Dictionary<int, string>();
            foreach (object item in (IEnumerable)fonts["fallbacks"]) { var pair = Map(item); fallbacks[Int(pair["code"])] = (pair["to"] as string) ?? ""; }
            Body = Face(fonts, fallbacks, "body", body); Small = Face(fonts, fallbacks, "small", small);
        }

        public static Color Tone(string name) { return tones[name]; }

        /// <summary>Copy a rectangle of a texture (source pixels, origin top-left) to game pixels on the screen.</summary>
        public static void Blit(Texture2D from, int sx, int sy, int sw, int sh, int dx, int dy, int dw, int dh)
        {
            if (from == null || sw <= 0 || sh <= 0 || dw <= 0 || dh <= 0) return;
            float w = from.width, h = from.height;
            GUI.DrawTextureWithTexCoords(new Rect(Origin.x + dx * Zoom, Origin.y + dy * Zoom, dw * Zoom, dh * Zoom), from, new Rect(sx / w, 1f - (sy + sh) / h, sw / w, sh / h));
        }

        public static void Picture(Texture2D from, int x, int y, int w, int h) { Blit(from, 0, 0, from.width, from.height, x, y, w, h); }

        static void Edge(bool tile, bool across, int sx, int sy, int sw, int sh, int dx, int dy, int dw, int dh)
        {
            if (!tile) { Blit(Sheet, sx, sy, sw, sh, dx, dy, dw, dh); return; }
            if (across) for (int x = 0; x < dw && sw > 0; x += sw) { int w = Math.Min(sw, dw - x); Blit(Sheet, sx, sy, w, sh, dx + x, dy, w, dh); }
            else for (int y = 0; y < dh && sh > 0; y += sh) { int h = Math.Min(sh, dh - y); Blit(Sheet, sx, sy, sw, h, dx, dy + y, dw, h); }
        }

        /// <summary>Draw a piece into a rectangle: corners as they are, edges tiled or stretched, the centre stretched (the 9-slice rules of ui.json).</summary>
        public static void Draw(string name, RectInt to)
        {
            Piece p = Pieces[name];
            if (p.Slice == null) { Blit(Sheet, p.X, p.Y, p.W, p.H, to.x, to.y, p.W, p.H); return; }
            int l = p.Slice[0], t = p.Slice[1], r = p.Slice[2], b = p.Slice[3];
            int sw = p.W - l - r, sh = p.H - t - b, dw = to.width - l - r, dh = to.height - t - b;
            int right = to.x + to.width, bottom = to.y + to.height;
            Blit(Sheet, p.X, p.Y, l, t, to.x, to.y, l, t);
            Blit(Sheet, p.X + p.W - r, p.Y, r, t, right - r, to.y, r, t);
            Blit(Sheet, p.X, p.Y + p.H - b, l, b, to.x, bottom - b, l, b);
            Blit(Sheet, p.X + p.W - r, p.Y + p.H - b, r, b, right - r, bottom - b, r, b);
            Edge(p.Tile, true, p.X + l, p.Y, sw, t, to.x + l, to.y, dw, t);
            Edge(p.Tile, true, p.X + l, p.Y + p.H - b, sw, b, to.x + l, bottom - b, dw, b);
            Edge(p.Tile, false, p.X, p.Y + t, l, sh, to.x, to.y + t, l, dh);
            Edge(p.Tile, false, p.X + p.W - r, p.Y + t, r, sh, right - r, to.y + t, r, dh);
            Blit(Sheet, p.X + l, p.Y + t, sw, sh, to.x + l, to.y + t, dw, dh);
        }

        /// <summary>Text as the game draws it: a 1-pixel shadow down-right on wood and gold, none on parchment (pass None).</summary>
        public static void Text(PixelFace face, string text, int x, int y, Color ink, Color shadow)
        {
            if (shadow.a > 0) face.Draw(text, x + 1, y + 1, shadow);
            face.Draw(text, x, y, ink);
        }

        public static void Fill(Color colour, int x, int y, int w, int h)
        {
            Color before = GUI.color; GUI.color = colour;
            GUI.DrawTexture(new Rect(Origin.x + x * Zoom, Origin.y + y * Zoom, w * Zoom, h * Zoom), Texture2D.whiteTexture);
            GUI.color = before;
        }

        /// <summary>Cut a line that is too wide and end it with an ellipsis.</summary>
        public static string Fit(PixelFace face, string text, int width)
        {
            text = text ?? "";
            if (face.Width(text) <= width) return text;
            while (text.Length > 0 && face.Width(text + "…") > width) text = text.Substring(0, text.Length - 1);
            return text.TrimEnd() + "…";
        }

        /// <summary>
        /// A folder line that is too wide keeps its start and its last folders, and drops the middle: "Map: /Users/…/Application Support/BlueMapQuest".
        /// The folder the player chooses is at the end, so that part must stay visible.
        /// </summary>
        public static string FitPath(PixelFace face, string text, int width)
        {
            text = text ?? "";
            if (face.Width(text) <= width) return text;
            char separator = text.IndexOf('/') >= 0 ? '/' : '\\';
            string mark = separator.ToString();
            string[] parts = text.Split(separator);
            for (int keep = parts.Length - 2; keep >= 1; keep--)
            {
                string tried = parts[0] + mark + "…" + mark + string.Join(mark, parts, parts.Length - keep, keep);
                if (face.Width(tried) <= width) return tried;
            }
            return Fit(face, parts.Length > 1 ? "…" + mark + parts[parts.Length - 1] : text, width);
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
}
