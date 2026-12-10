// 日本語の折り返し
//   ゲームの折り返し（TextBlock / StringFormat.ClipText / ClipTextToArray / ClipLine）は空白でしか切らず、
//   1 文字を 1 桁と数える。日本語を含む文だけ、先にこちらで改行を入れておく（全角は 2 桁、禁則あり）。
//   書式 {{X|…}} と &X ^X は幅に数えない。
using System;
using System.Text;
using HarmonyLib;
using XRL.UI;

namespace CoQJP
{
    public static class Wrap
    {
        public static bool IsWide(char c)
        {
            return (c >= 0x1100 && c <= 0x115F) || (c >= 0x2E80 && c <= 0xA4CF) || (c >= 0xAC00 && c <= 0xD7A3)
                || (c >= 0xF900 && c <= 0xFAFF) || (c >= 0xFE30 && c <= 0xFE4F) || (c >= 0xFF00 && c <= 0xFF60) || (c >= 0xFFE0 && c <= 0xFFE6);
        }

        public static bool HasWide(string s)
        {
            if (s == null) return false;
            foreach (var c in s) if (c >= 0x2E80 && IsWide(c)) return true;
            return false;
        }

        public static bool HasWide(StringBuilder s)
        {
            if (s == null) return false;
            for (int i = 0; i < s.Length; i++) { var c = s[i]; if (c >= 0x2E80 && IsWide(c)) return true; }
            return false;
        }

        // 行頭に来てはいけない文字
        const string NoHead = "、。，．,.・：；？！?!ー～…‥」』）］｝〉》】〕”’ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮヵヶ々ゝゞヽヾ%）)]}";
        // 行末に来てはいけない文字
        const string NoTail = "「『（［｛〈《【〔“‘([{";

        struct Tok { public int Start, End, Width; public bool Space, Newline, Wide; }

        // 書式を飛ばしながら、次の「切れる単位」を取り出す
        // 全角文字は 1 文字ずつ、半角の語はまとめて 1 単位。空白と改行は単独の単位。
        static int Unit(string s, int i, ref int depth, ref bool inCtl, out Tok t)
        {
            t = new Tok { Start = i };
            int w = 0;
            bool any = false;
            while (i < s.Length)
            {
                char c = s[i];
                if (inCtl) { if (c == '|') inCtl = false; i++; continue; }
                if (c == '{' && i + 1 < s.Length && s[i + 1] == '{') { inCtl = true; depth++; i += 2; continue; }
                if (depth > 0 && c == '}' && i + 1 < s.Length && s[i + 1] == '}') { depth--; i += 2; continue; }
                if ((c == '&' || c == '^') && i + 1 < s.Length)
                {
                    if (s[i + 1] == c) { w++; any = true; i += 2; continue; }
                    i += 2; continue;
                }
                if (c == ' ' || c == '\n')
                {
                    if (any) break;
                    t.Space = c == ' '; t.Newline = c == '\n'; i++; w = c == ' ' ? 1 : 0; any = true; break;
                }
                if (c == '\r') { i++; continue; }
                bool wide = IsWide(c);
                if (wide)
                {
                    if (any) break;
                    t.Wide = true; w = 2; i++; any = true;
                    // 後ろの行頭禁則文字・閉じ書式はこの単位にくっつける
                    while (i < s.Length)
                    {
                        char d = s[i];
                        if (NoHead.IndexOf(d) >= 0) { w += IsWide(d) ? 2 : 1; i++; continue; }
                        if (depth > 0 && d == '}' && i + 1 < s.Length && s[i + 1] == '}') { depth--; i += 2; continue; }
                        break;
                    }
                    break;
                }
                // 半角: 次が全角なら区切る
                w++; any = true; i++;
            }
            t.End = i; t.Width = w;
            return i;
        }

        // s を幅 width 桁で折り返した文字列を返す（既存の改行は残す）
        public static string Pre(string s, int width)
        {
            if (string.IsNullOrEmpty(s) || width < 4 || !HasWide(s)) return s;
            var sb = new StringBuilder(s.Length + 16);
            int col = 0, depth = 0, i = 0;
            bool inCtl = false;
            bool pendingSpace = false;
            while (i < s.Length)
            {
                i = Unit(s, i, ref depth, ref inCtl, out var t);
                if (t.End == t.Start) break;
                var piece = s.Substring(t.Start, t.End - t.Start);
                if (t.Newline) { sb.Append(piece); col = 0; pendingSpace = false; continue; }
                if (t.Space)
                {
                    if (col == 0) { continue; }
                    pendingSpace = true; continue;
                }
                int need = t.Width + (pendingSpace ? 1 : 0);
                if (col > 0 && col + need > width)
                {
                    // 改行（空白は捨てる。書式は piece の中に含まれるのでそのまま）
                    sb.Append('\n'); col = 0; pendingSpace = false;
                }
                if (pendingSpace) { sb.Append(' '); col++; pendingSpace = false; }
                sb.Append(piece); col += t.Width;
            }
            if (pendingSpace) sb.Append(' ');
            return sb.ToString();
        }

        // ---------- パッチ ----------
        public static void Apply(Harmony h)
        {
            var sf = typeof(StringFormat);
            var tb = typeof(TextBlock);
            Pt(h, sf.GetMethod("ClipText", new[] { typeof(string), typeof(int), typeof(bool), typeof(bool), typeof(bool) }), "ClipText_Pre");
            Pt(h, sf.GetMethod("ClipTextToArray", new[] { typeof(string), typeof(int), typeof(int).MakeByRefType(), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }), "ClipArr_Pre");
            Pt(h, sf.GetMethod("ClipLine", new[] { typeof(StringBuilder), typeof(int), typeof(bool), typeof(StringBuilder) }), "ClipLine_Pre");
            Pt(h, tb.GetMethod("Format", new[] { typeof(string) }), "TB_Pre");
            Pt(h, tb.GetMethod("Format", new[] { typeof(StringBuilder) }), "TBsb_Pre");
        }

        static void Pt(Harmony h, System.Reflection.MethodBase m, string pre)
        {
            try
            {
                if (m == null) { Loader.Log("wrap: no method for " + pre); return; }
                h.Patch(m, new HarmonyMethod(typeof(Wrap).GetMethod(pre, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)));
            }
            catch (Exception e) { Loader.Log("wrap patch " + pre + ": " + e); }
        }

        static void ClipText_Pre(ref string Input, int MaxWidth, ref bool KeepNewlines)
        {
            if (!HasWide(Input)) return;
            if (!KeepNewlines) Input = Input.Replace("\r\n", " ").Replace('\n', ' ');
            Input = Pre(Input, MaxWidth);
            KeepNewlines = true;
        }

        static void ClipArr_Pre(ref string Input, int MaxWidth, ref bool KeepNewlines)
        {
            if (!HasWide(Input)) return;
            if (!KeepNewlines) Input = Input.Replace("\r\n", " ").Replace('\n', ' ');
            Input = Pre(Input, MaxWidth);
            KeepNewlines = true;
        }

        static void TB_Pre(TextBlock __instance, ref string String)
        {
            if (HasWide(String)) String = Pre(String, __instance.Width);
        }

        static void TBsb_Pre(TextBlock __instance, StringBuilder stringBuilder)
        {
            if (!HasWide(stringBuilder)) return;
            var s = Pre(stringBuilder.ToString(), __instance.Width);
            stringBuilder.Length = 0; stringBuilder.Append(s);
        }

        // 1 行に切り詰める（全角は 2 桁）
        static bool ClipLine_Pre(StringBuilder Input, int MaxWidth, bool AddEllipsis, ref StringBuilder Return, ref string __result)
        {
            if (!HasWide(Input)) return true;
            bool given = Return != null;
            var r = Return ?? new StringBuilder();
            r.Length = 0;
            var s = Input.ToString();
            int total = 0, depthAll = 0; bool ic = false;
            for (int i = 0; i < s.Length;)
            {
                i = Unit(s, i, ref depthAll, ref ic, out var t0);
                if (t0.End == t0.Start) break;
                if (t0.Newline) break;
                total += t0.Width;
            }
            int limit = total > MaxWidth && AddEllipsis ? MaxWidth - 3 : MaxWidth;
            int col = 0, depth = 0; bool inCtl = false;
            for (int i = 0; i < s.Length;)
            {
                int d0 = depth;
                int start = i;
                i = Unit(s, i, ref depth, ref inCtl, out var t);
                if (t.End == t.Start) break;
                if (t.Newline) { break; }
                if (col + t.Width > limit)
                {
                    depth = d0;
                    // 半角の長い語は文字単位で詰める
                    if (!t.Wide && !t.Space)
                    {
                        for (int k = t.Start; k < t.End && col < limit; k++)
                        {
                            char c = s[k];
                            r.Append(c);
                            if (c == '{' || c == '}' || c == '|' || c == '&' || c == '^') continue;
                            col++;
                        }
                    }
                    break;
                }
                r.Append(s, t.Start, t.End - t.Start); col += t.Width;
            }
            // 開いたままの書式を閉じる
            int open = 0;
            var rs = r.ToString();
            for (int k = 0; k + 1 < rs.Length; k++)
            {
                if (rs[k] == '{' && rs[k + 1] == '{') { open++; k++; }
                else if (rs[k] == '}' && rs[k + 1] == '}') { if (open > 0) open--; k++; }
            }
            for (int k = 0; k < open; k++) r.Append("}}");
            if (total > MaxWidth && AddEllipsis) r.Append("&y...");
            Return = r;
            __result = given ? null : r.ToString();
            return false;
        }
    }
}
