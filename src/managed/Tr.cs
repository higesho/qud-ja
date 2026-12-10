// 訳の表と引き方。
//   CavesOfQud_JP\*.txt（UTF-8、1 行 1 件「英語<TAB>日本語」、\n \t \\ はエスケープ）を読む。
//   {0}〜{9} を含む行は雛形（{n} は任意の文字列に一致し、訳文の同じ番号の位置に入る）。
//   names.txt は名前・語句（表示名の部品）用。user.txt は最後に読み、ほかを上書きする。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CoQJP
{
    public class Tpl
    {
        public Regex Re;
        public string Ja;
        public bool LongWord;
        public int Lit;      // 英語側の固定部分の長さ（長いものを優先）
        public string Src;
        public bool Multi;   // 固定部分が文の区切りを含む（含まなければ差し込みも文をまたがない）
        public int Letters;  // 固定部分の英字の数（短い雛形は差し込みが訳せたときだけ使う）
        public bool Generic; // "{0} and {1}" のように前後が差し込みで固定部分が短い（語句にだけ使う）
    }

    public static partial class Tr
    {
        public static Dictionary<string, string> D = new Dictionary<string, string>(StringComparer.Ordinal);
        public static Dictionary<string, string> N = new Dictionary<string, string>(StringComparer.Ordinal);
        public static Dictionary<string, string> NI = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // 大文字だけで表示される見出し（"SKILLS" "ATTRIBUTES & POWERS"）用。短い文だけ
        public static Dictionary<string, string> DI = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<string, List<Tpl>> TByHead = new Dictionary<string, List<Tpl>>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<string, List<Tpl>> TByTail = new Dictionary<string, List<Tpl>>(StringComparer.OrdinalIgnoreCase);
        static List<Tpl> TLoose = new List<Tpl>();
        static Dictionary<string, string> cache = new Dictionary<string, string>(StringComparer.Ordinal);
        static Dictionary<string, string> ncache = new Dictionary<string, string>(StringComparer.Ordinal);
        public static bool Ready;
        // ゲームの処理スレッドと画面スレッドの両方から呼ばれる。キャッシュの Dictionary を壊さないよう排他する
        static readonly object L = new object();

        public static string Unesc(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var b = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    if (n == 'n') b.Append('\n');
                    else if (n == 't') b.Append('\t');
                    else if (n == 'r') b.Append('\r');
                    else if (n == 'x' && i + 2 < s.Length) { b.Append((char)Convert.ToInt32(s.Substring(i + 1, 2), 16)); i += 2; }
                    else b.Append(n);
                }
                else b.Append(c);
            }
            return b.ToString();
        }

        public static void Reload()
        {
            lock (L) {
            D.Clear(); N.Clear(); NI.Clear(); DI.Clear(); TByHead.Clear(); TByTail.Clear(); TLoose.Clear(); cache.Clear(); ncache.Clear();
            Load();
            }
        }

        public static void Load()
        {
            if (!Directory.Exists(Loader.Dir)) return;
            var files = new List<string>(Directory.GetFiles(Loader.Dir, "*.txt"));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            // user.txt は最後
            files.Sort((a, b) => (Path.GetFileName(a).ToLowerInvariant() == "user.txt" ? 1 : 0) - (Path.GetFileName(b).ToLowerInvariant() == "user.txt" ? 1 : 0));
            int n = 0, t = 0;
            foreach (var f in files)
            {
                var name = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                if (name.StartsWith("qudjp_") || name.StartsWith("miss") || name.StartsWith("readme") || name.Contains("読んで")) continue;
                bool isName = name == "names";
                foreach (var raw in File.ReadAllLines(f, Encoding.UTF8))
                {
                    if (raw.Length == 0 || raw[0] == '#') continue;
                    int tab = raw.IndexOf('\t');
                    if (tab <= 0) continue;
                    var en = Unesc(raw.Substring(0, tab));
                    var ja = Unesc(raw.Substring(tab + 1));
                    if (ja.Length == 0) continue;
                    // $day $month のような差し込み（Text.txt）も雛形にする
                    if ((en.IndexOf('$') >= 0 || en.IndexOf('*') >= 0) && dollarRe.IsMatch(en))
                    {
                        int k = 0;
                        while (en.Contains("{" + k + "}")) k++;
                        foreach (Match dm in dollarRe.Matches(en))
                        {
                            var tok = dm.Value;
                            if (en.IndexOf(tok, StringComparison.Ordinal) < 0 || k > 9) continue;
                            // 訳文にも同じ印があり、まわりに十分な文があるときだけ（"*overburdened*" 単独は普通の訳）
                            if (en.Length < tok.Length + 12) continue;
                            if (ja.IndexOf(tok, StringComparison.Ordinal) < 0)
                            {
                                // *skin* は訳文では *皮膚* のように訳されている（実行時は feathers などに置き換わる）
                                var jm = starRe.Matches(ja);
                                if (tok[0] != '*' || jm.Count != 1) continue;
                                ja = ja.Replace(jm[0].Value, tok);
                            }
                            en = en.Replace(tok, "{" + k + "}"); ja = ja.Replace(tok, "{" + k + "}"); k++;
                        }
                    }
                    if (HasSlot(en)) { AddTpl(en, ja); t++; continue; }
                    if (isName) { N[en] = ja; NI[en] = ja; }
                    else { D[Norm(en)] = ja; if (en.Length <= 40 && !DI.ContainsKey(en)) DI[en] = ja; }
                    n++;
                }
            }
            TLoose.Sort((a, b) => b.Lit - a.Lit);
            Ready = true;
            Loader.Log("Tr loaded " + n + " entries, " + t + " templates, loose " + TLoose.Count);
        }

        static bool HasSlot(string s)
        {
            for (int i = 0; i + 2 < s.Length; i++)
                if (s[i] == '{' && s[i + 1] >= '0' && s[i + 1] <= '9' && s[i + 2] == '}') return true;
            return false;
        }

        static readonly Regex slotRe = new Regex(@"\{([0-9])\}");

        static void AddTpl(string en, string ja)
        {
            en = Norm(en);
            var sb = new StringBuilder("^");
            int last = 0, lit = 0;
            var used = new HashSet<string>();
            foreach (Match m in slotRe.Matches(en))
            {
                var part = en.Substring(last, m.Index - last);
                lit += part.Length;
                sb.Append(Regex.Escape(part));
                var g = "g" + m.Groups[1].Value;
                // 改行を含まない雛形の差し込みは行をまたがない
                if (used.Add(g)) sb.Append(en.IndexOf('\n') >= 0 ? "(?<" + g + ">.+?)" : "(?<" + g + ">[^\\n]+?)");
                else sb.Append(@"\k<" + g + ">");
                last = m.Index + m.Length;
            }
            var tail = en.Substring(last);
            lit += tail.Length;
            sb.Append(Regex.Escape(tail)).Append("$");
            var tp = new Tpl { Re = new Regex(sb.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant), Ja = ja, Lit = lit, Src = en, Multi = sbRe.IsMatch(en) };
            foreach (var ch in slotRe.Replace(en, "")) if (ch < 128 && char.IsLetter(ch)) tp.Letters++;
            {
                var tt = en.TrimEnd('.', '!', '?', ' ', ':', ',');
                tp.LongWord = longWordRe.IsMatch(slotRe.Replace(en, " "));
                tp.Generic = tp.Letters < 12 && ((en.StartsWith("{") && tt.EndsWith("}")) || (en.Length > 0 && char.IsLower(en[0])));
            }
            // 差し込みが隣り合う短い雛形（"You {0} {1}{2}"）は区切りが決まらないので使わない
            if (tp.Letters < 12 && adjRe.IsMatch(en)) return;
            var pre = en.Substring(0, slotRe.Match(en).Index);
            var head = FirstWord(pre);
            // 先頭の語が差し込みにくっついている（"[{0} lbs.]"）と、入力側の先頭語は "[9" になって引けない
            if (head.Length > 0 && pre.TrimStart(' ', '\n').Length == head.Length) head = "";
            var tl = LastWord(tail);
            // 末尾の語が差し込みにくっついている（"{0}]"）ときも同じ
            if (tl.Length > 0 && tail.TrimEnd(' ', '\n').Length == tl.Length && tail.Length > 0 && tail[0] != ' ' && tail[0] != '\n') tl = "";
            if (head.Length > 0) Add(TByHead, head, tp);
            else if (tl.Length > 0) Add(TByTail, tl, tp);
            else TLoose.Add(tp);
        }

        static void Add(Dictionary<string, List<Tpl>> d, string k, Tpl t)
        {
            if (!d.TryGetValue(k, out var l)) d[k] = l = new List<Tpl>();
            l.Add(t);
            l.Sort((a, b) => b.Lit - a.Lit);
        }

        // 先頭の語（空白・{ まで）。書式（{{x| や &x）は飛ばす
        static string FirstWord(string s)
        {
            int i = 0;
            while (i < s.Length && (s[i] == ' ' || s[i] == '\n')) i++;
            int j = i;
            while (j < s.Length && s[j] != ' ' && s[j] != '\n' && s[j] != '{') j++;
            return s.Substring(i, j - i);
        }

        static string LastWord(string s)
        {
            int j = s.Length;
            while (j > 0 && (s[j - 1] == ' ' || s[j - 1] == '\n')) j--;
            int i = j;
            while (i > 0 && s[i - 1] != ' ' && s[i - 1] != '\n' && s[i - 1] != '}') i--;
            return s.Substring(i, j - i);
        }

        // 行ごとの前後の空白を落とし、改行を \n にそろえる
        public static string Norm(string s)
        {
            if (s.IndexOf('\r') >= 0) s = s.Replace("\r\n", "\n").Replace('\r', '\n');
            if (s.IndexOf('\n') < 0) return s.Trim();
            var ls = s.Split('\n');
            for (int i = 0; i < ls.Length; i++) ls[i] = ls[i].Trim();
            return string.Join("\n", ls).Trim();
        }

        // 日本語の文に残った英語の語（変数に入った呼びかけ・名前など）を名前の表で訳す
        static readonly Regex mixRe = new Regex(@"(?<![&^{|=A-Za-z])[A-Za-z][A-Za-z'\-]*(?: [A-Za-z][A-Za-z'\-]*)*(?![|A-Za-z=])", RegexOptions.CultureInvariant);
        public static string Mixed(string s) { lock (L) return MixedL(s); }
        static string MixedL(string s)
        {
            if (!Ready || string.IsNullOrEmpty(s) || !HasJa(s)) return s;
            return mixRe.Replace(s, m =>
            {
                var v = m.Value;
                if (v.Length < 3) return v;
                var r = Name(v);
                if (r != v && HasJa(r)) return r;
                // 語の並びの一部だけ名前になっている場合は語ごとに
                if (v.IndexOf(' ') > 0)
                {
                    var w = v.Split(' ');
                    bool any = false;
                    for (int i = 0; i < w.Length; i++)
                    {
                        if (w[i].Length < 3) continue;
                        var x = Name(w[i]);
                        if (x != w[i] && HasJa(x)) { w[i] = x; any = true; }
                    }
                    if (any) return string.Join(" ", w);
                }
                return v;
            });
        }

        public static bool HasJa(string s)
        {
            foreach (var c in s) if (c >= 0x3000 && c < 0xA000 || c >= 0xFF00 && c < 0xFFF0) return true;
            return false;
        }

        static bool HasLetters(string s)
        {
            int run = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z') { if (++run >= 2) return true; }
                else run = 0;
            }
            return false;
        }

        // ---------- 表示の直前で訳す ----------
        public static string T(string s) { lock (L) return TL(s); }
        static string TL(string s)
        {
            if (!Ready || string.IsNullOrEmpty(s) || !HasLetters(s)) return s;
            if (cache.TryGetValue(s, out var r)) return r;
            r = TCore(s, 0);
            if (r.IndexOf('[') >= 0) r = TagJa(r);   // "[off]" "[on]" など、残った小さな印
            if (cache.Count > 20000) cache.Clear();
            cache[s] = r;
#if QJP_TEST
            if (r == s) Miss.Add("T", s);
#endif
            return r;
        }

        static readonly Regex wrapRe = new Regex(@"^\{\{([^|{}]+)\|(.*)\}\}$", RegexOptions.Singleline);
        static readonly Regex verbTailRe = new Regex(@"^(.+?) (?:(?:are|is|were|was|have|has|do|does|can|cannot|can't|don't|doesn't|aren't|isn't|will|won't)|[a-z]+(?:s|ed))$");
        static readonly Regex possRe = new Regex(@"^(?:the |)(?:his|her|its|their|your|my|hir|xyr|zir) (.+)$");
        static readonly Regex longWordRe =new Regex("[A-Za-z]{5,}");
        static readonly Regex adjRe = new Regex(@"\{\d\}\{\d\}");
        static readonly Regex starRe = new Regex(@"\*[^*\s]+\*");
        static readonly Regex dollarRe = new Regex(@"\$[a-z][A-Za-z]*\b|\*[a-z][a-z]*\*");   // $day、説明文の *skin* など
        static readonly Regex tagRe = new Regex(@"^([A-Za-z][^\[\]{}()\n]*?)((?: +(?:\[[^\]\n]*\]|\{\{[^|{}]+\|(?:[^{}\n]|\{\{[^{}\n]*\}\})*\}\}|\((?:[0-9x+-]+|[A-Z]|\{\{[^|{}]+\|(?:[0-9x+-]+|[A-Z])\}\})\)|<[^<>\n]{1,12}>))+)$");
        static readonly Regex inHotRe = new Regex(@"\{\{(?:hotkey|W|Y|w)\|([A-Za-z])\}\}(?=[A-Za-z])|(?<=[A-Za-z])\{\{(?:hotkey|W|Y|w)\|([A-Za-z])\}\}");
        static readonly Regex keyPfxRe = new Regex(@"^((?:\{\{[^{}|]+\|(?:[^{}]|\{\{(?:[^{}]|\{\{[^{}]*\}\})*\}\})*\}\}|\([^()]*\)|[A-Z][A-Za-z0-9]{0,5}) +)([a-z][a-z ]*[a-z])$");
        static readonly Regex bulletRe = new Regex(@"^((?:\{\{[^|{}]+\|[^{}A-Za-z]*\}\}|\[[^\]A-Za-z0-9]?\]|[^A-Za-z0-9{}&\s\[]{1,2}) +)([A-Za-z{&].*)$", RegexOptions.Singleline);
        static readonly Regex quoteRe =new Regex(@"^'([^'\n].*[^ ])'([.!?]?)$", RegexOptions.Singleline);
        static readonly Regex ampRe = new Regex(@"^((?:&[A-Za-z]|\^[A-Za-z])+)(.*)$", RegexOptions.Singleline);
        static readonly Regex sentRe = new Regex(@"(?<=[.!?。！？]\}*)\s+(?=[A-Z{&""'\[])");

        // キーの名前（操作のヒントに出る）は訳さない
        static readonly HashSet<string> KeyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Space", "Delete", "Enter", "Esc", "Escape", "Tab", "Backspace", "Home", "End", "Insert", "Shift", "Ctrl", "Alt",
            "PgUp", "PgDn", "PgDown", "Page Up", "Page Down", "Up", "Down", "Left", "Right", "Return", "Del", "Ins", "Caps Lock",
            "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12", "Num Lock", "Backquote", "Minus", "Equals", "Slash", "Backslash",
            "Period", "Comma", "Semicolon", "Quote", "Left Bracket", "Right Bracket", "Mouse", "LMB", "RMB", "MMB" };
        // キー名の保護を通さずに表を引く
        public static string Word(string s)
        {
            lock (L)
            {
                if (!Ready) return s;
                if (D.TryGetValue(s, out var r) || N.TryGetValue(s, out r)) return r;
                return s;
            }
        }
        public static bool IsKeyName(string s)
        {
            var t = s.Trim();
            if (KeyNames.Contains(t)) return true;
            if (t.StartsWith("Num ") || t.StartsWith("Keypad ") || t.StartsWith("Numpad ") || t.StartsWith("Ctrl+") || t.StartsWith("Shift+") || t.StartsWith("Alt+")) return true;
            return false;
        }

        static string TCore(string s, int depth)
        {
            if (depth > 4) return s;
            if (s.Length < 16 && IsKeyName(s)) return s;
            string r;
            if (D.TryGetValue(s, out r)) return r;
            // 前後の空白を保つ
            int a = 0, b = s.Length;
            while (a < b && char.IsWhiteSpace(s[a])) a++;
            while (b > a && char.IsWhiteSpace(s[b - 1])) b--;
            if (a == b) return s;
            if (a > 0 || b < s.Length)
            {
                var inner = s.Substring(a, b - a);
                var t = TCore(inner, depth);
                return t == inner ? s : s.Substring(0, a) + t + s.Substring(b);
            }
            var n = Norm(s);
            if (!ReferenceEquals(n, s) && n != s && D.TryGetValue(n, out r)) return r;
            if (!HasLetters(s)) return s;
            // 生成された歴史の文（文法の部品と骨組みで読む。TrHist.cs）
            if (s.Length >= 40 && s.IndexOf(' ') > 0 && (r = HTry(s, depth)) != null) return r;
            // 色の包み（英語が残る部分訳は控えにして、全体の雛形を先に試す）
            string part = null;
            var m = wrapRe.Match(s);
            if (m.Success && Balanced(m.Groups[2].Value))
            {
                var t = TCore(m.Groups[2].Value, depth + 1);
                if (t != m.Groups[2].Value)
                {
                    var w = "{{" + m.Groups[1].Value + "|" + t + "}}";
                    if (!Latin(t)) return w;
                    part = w;
                }
            }
            // 語の中のホットキーの強調（"mark {{hotkey|i}}mportant"、"{{W|l}}ock"）を外して引く（キーは [i] で別に出ている）
            if (s.IndexOf("{{", StringComparison.Ordinal) >= 0)
            {
                var u = inHotRe.Replace(s, "$1$2");
                if (u != s)
                {
                    var t = TCore(u, depth + 1);
                    if (t == u) t = NameCore(u, depth + 1);
                    if (t != u) return t;
                }
            }
            // 「 | 」で区切った操作説明（"Look | Esc | (F1) lock | W walk"）は区切りごとに
            if (depth < 3 && s.IndexOf(" | ", StringComparison.Ordinal) > 0 && s.IndexOf('\n') < 0)
            {
                var ps = s.Split(new[] { " | " }, StringSplitOptions.None);
                bool any = false;
                for (int i = 0; i < ps.Length; i++)
                {
                    var p = ps[i];
                    if (!HasLetters(p)) continue;
                    var t = TCore(p, depth + 1);
                    if (t == p) t = NameCore(p, depth + 1);
                    if (t == p)
                    {
                        var km = keyPfxRe.Match(p);
                        if (km.Success)
                        {
                            var w = km.Groups[2].Value;
                            var tw = NameCore(w, depth + 1);
                            if (tw == w) tw = TCore(w, depth + 1);
                            if (tw != w) t = km.Groups[1].Value + tw;
                        }
                    }
                    if (t != p) { ps[i] = t; any = true; }
                }
                if (any) return string.Join(" | ", ps);
            }
            // 文字のない頭の印（"{{c|ù}} Mutations" の箇条書き記号など）を外して残りを訳す
            m = bulletRe.Match(s);
            if (m.Success)
            {
                var rest = m.Groups[2].Value;
                var t = TCore(rest, depth + 1);
                if (t == rest) t = NameCore(rest, depth + 1);
                if (t != rest) return m.Groups[1].Value + t;
            }
            // 'せりふ' は中身を訳して「」に
            m = quoteRe.Match(s);
            if (m.Success)
            {
                var q = m.Groups[1].Value;
                var t = TCore(q, depth + 1);
                if (t == q) t = TCore(q + m.Groups[2].Value, depth + 1) is var t2 && t2 != q + m.Groups[2].Value ? t2 : q;
                if (t != q && !Latin(t)) return "「" + t + "」";
            }
            m = ampRe.Match(s);
            if (m.Success && m.Groups[2].Length > 0)
            {
                var t = TCore(m.Groups[2].Value, depth + 1);
                if (t != m.Groups[2].Value)
                {
                    if (!Latin(t)) return m.Groups[1].Value + t;
                    if (part == null) part = m.Groups[1].Value + t;
                }
            }
            // 名前の表に完全一致するものは雛形より先
            if (N.TryGetValue(s, out r) || (!ReferenceEquals(n, s) && N.TryGetValue(n, out r))) return r;
            if (s.Length <= 40 && AllCaps(s) && (DI.TryGetValue(s, out r) || NI.TryGetValue(s, out r))) return r;
            // 末尾の印（"Beak [V]" "Horns {{c|[V]}}" "x (2)"）は外して訳す
            m = tagRe.Match(s);
            if (m.Success)
            {
                var head = m.Groups[1].Value;
                var t = TCore(head, depth + 1);
                if (t == head) t = Name(head);
                if (t != head) return t + TagJa(m.Groups[2].Value);
            }
            // 雛形
            r = TryTpl(s, depth);
            if (r != null) return r;
            // 短い歴史の語句（遺跡の名など）は、表と雛形で訳せなかったときだけ
            if (s.Length >= 8 && s.Length < 40 && s.IndexOf(' ') > 0 && (r = HTry(s, depth)) != null) return r;
            // 行に分ける
            if (s.IndexOf('\n') >= 0)
            {
                var ls = s.Split('\n');
                bool any = false;
                for (int i = 0; i < ls.Length; i++)
                {
                    if (ls[i].Length == 0) continue;
                    var t = TCore(ls[i], depth + 1);
                    if (t != ls[i]) { ls[i] = t; any = true; }
                }
                if (any) return string.Join("\n", ls);
                return s;
            }
            // 文に分ける
            var ss = sentRe.Split(s);
            if (ss.Length > 1)
            {
                bool any = false;
                var sb = new StringBuilder();
                for (int i = 0; i < ss.Length; i++)
                {
                    var t = TCore(ss[i], depth + 1);
                    if (t != ss[i]) any = true;
                    if (i > 0 && !(HasJa(t) && sb.Length > 0 && HasJa(sb[sb.Length - 1].ToString()))) sb.Append(' ');
                    sb.Append(t);
                }
                if (any) return sb.ToString();
            }
            // 名前として
            if (N.TryGetValue(s, out r)) return r;
            // 色の部品ごとに（"{{R|Dehydrated}}, {{W|Hungry}}"、"<color=#..>Actions </color>"）
            if (s.IndexOf("{{", StringComparison.Ordinal) >= 0 || s.IndexOf("<color", StringComparison.Ordinal) >= 0)
            {
                bool any = false;
                var o = segRe.Replace(s, mm =>
                {
                    var g = mm.Groups["b"].Success ? mm.Groups["b"] : mm.Groups["d"];
                    var v = g.Value;
                    if (!HasLetters(v)) return mm.Value;
                    var t = TCore(v, depth + 1);
                    if (t == v) t = Name(v.Trim()) is var nm && nm != v.Trim() ? v.Replace(v.Trim(), nm) : v;
                    if (t == v) return mm.Value;
                    any = true;
                    return mm.Value.Substring(0, g.Index - mm.Index) + t + mm.Value.Substring(g.Index - mm.Index + g.Length);
                });
                if (any) return o;
            }
            if (part != null) return part;
            // 最後に、短い語句は大文字小文字を無視して引く（変異の別名 "Casque" など）
            if (s.Length <= 30 && s.IndexOf('\n') < 0 && (DI.TryGetValue(s, out r) || NI.TryGetValue(s, out r))) return r;
            // 品名に大きさの形容が付いたもの（"small {{C|turquoise}} tube"）
            int sp = s.IndexOf(' ');
            if (sp > 0 && s.Length <= 60 && s.IndexOf('\n') < 0 && SizeWords.Contains(s.Substring(0, sp)))
            {
                var t = NameCore(s, depth + 1);
                if (t != s && !Latin(t)) return t;
            }
            return s;
        }
        static readonly Regex segRe = new Regex(@"\{\{[^|{}]+\|(?<b>[^{}]*)\}\}|(?<=>)(?<d>[^<>]+)|^(?<d>[^<>]+)(?=<)", RegexOptions.CultureInvariant);

        static bool Enclosed(string v)
        {
            if (v.Length > 2 && v[0] == '\'' && v[v.Length - 1] == '\'' && v.IndexOf('\'', 1) == v.Length - 1) return true;
            if (v.Length > 2 && v[0] == '"' && v[v.Length - 1] == '"' && v.IndexOf('"', 1) == v.Length - 1) return true;
            var m = wrapRe.Match(v);
            return m.Success && Balanced(m.Groups[2].Value) && Enclosed(m.Groups[2].Value);
        }

        static bool Balanced(string s)
        {
            int d = 0;
            for (int i = 0; i + 1 < s.Length; i++)
            {
                if (s[i] == '{' && s[i + 1] == '{') { d++; i++; }
                else if (s[i] == '}' && s[i + 1] == '}') { if (--d < 0) return false; i++; }
            }
            return d == 0;
        }

        static string TryTpl(string s, int depth)
        {
            string r;
            var h = FirstWord(s);
            if (h.Length > 0 && TByHead.TryGetValue(h, out var l) && (r = Apply(l, s, depth)) != null) return r;
            var t = LastWord(s);
            if (t.Length > 0 && TByTail.TryGetValue(t, out l) && (r = Apply(l, s, depth)) != null) return r;
            // 語末の記号を含めた語でも引く（"damage." など）
            if (t.Length > 1)
            {
                var t2 = t.TrimEnd('.', '!', '?', ':', ',', ')', ']', '\'', '"');
                if (t2 != t && t2.Length > 0 && TByTail.TryGetValue(t2, out l) && (r = Apply(l, s, depth)) != null) return r;
                // 雛形の末尾が差し込み＋記号だけ（"…about {1}."）のもの
                if (t2 != t && TByTail.TryGetValue(t.Substring(t2.Length), out l) && (r = Apply(l, s, depth)) != null) return r;
            }
            if (TLoose.Count > 0 && (r = Apply(TLoose, s, depth)) != null) return r;
            return null;
        }

        static string Apply(List<Tpl> l, string s, int depth)
        {
            foreach (var tp in l)
            {
                if (tp.Generic && !tp.LongWord && (depth > 1 || s.Length > 40 || s.IndexOf('\n') >= 0 || s.EndsWith(".") || s.EndsWith("?") || s.EndsWith("!"))) continue;
                var m = tp.Re.Match(s);
                if (!m.Success) continue;
                var ja = tp.Ja;
                var sb = new StringBuilder(ja.Length + 32);
                bool slotJa = false, anySlot = false, slotEn = false;
                for (int i = 0; i < ja.Length; i++)
                {
                    if (ja[i] == '{' && i + 2 < ja.Length && ja[i + 1] >= '0' && ja[i + 1] <= '9' && ja[i + 2] == '}')
                    {
                        var g = m.Groups["g" + ja[i + 1]];
                        if (g.Success)
                        {
                            // 汎用の短い雛形で、差し込みの括弧が閉じていないものは使わない（"[8 drams" "honey]"）
                            if (tp.Generic && !BracketsOk(g.Value)) { sb = null; break; }
                            // 1 文の雛形の差し込みが文の区切りをまたぐなら使わない
                            //（引用符や色の包みで丸ごと囲まれたせりふは一かたまりとして許す）
                            if (!tp.Multi && sbRe.IsMatch(g.Value) && !Enclosed(g.Value)) { sb = null; break; }
                            var sv = Slot(g.Value, depth);
                            // 文頭の差し込みが「名前＋英語の動詞」（Does("miss") → "スナップジョー misses"）なら動詞を落とす。訳文の側に動詞の意味がある
                            if (g.Index == 0 && Latin(sv) && tp.Src.Length > 3 && tp.Src[3] == ' ')
                            {
                                var vm = verbTailRe.Match(g.Value);
                                if (vm.Success)
                                {
                                    var subj = vm.Groups[1].Value;
                                    var st = Slot(subj, depth);
                                    if (!Latin(st) && (st != subj || HasJa(subj))) sv = st;
                                }
                            }
                            // 所有の代名詞＋訳せた語（"her 噛みつき"）は代名詞を落とす
                            if (Latin(sv))
                            {
                                var pm = possRe.Match(sv);
                                if (pm.Success)
                                {
                                    var rest = pm.Groups[1].Value;
                                    if (Latin(rest)) rest = Slot(rest, depth);
                                    if (!Latin(rest)) sv = rest;
                                }
                            }
                            // 数字まじりの一語（シード値などの ID）は訳さなくてよい値として扱う
                            bool idLike = sv.Trim().IndexOf(' ') < 0 && Regex.IsMatch(sv, "[0-9]");
                            anySlot = true;
                            if (sv != g.Value || !HasLetters(g.Value) || idLike) slotJa = true;
                            else if (HasLetters(sv) && !HasJa(sv)) slotEn = true;
                            // 英語が残る（"水weeps"、"スナップジョー misses"）
                            if (Latin(sv) && !idLike) slotEn = true;
                            sb.Append(sv);
                        }
                        i += 2;
                    }
                    else sb.Append(ja[i]);
                }
                if (sb == null) continue;
                if (anySlot && !slotJa && tp.Letters < 10) continue;
                // 汎用の短い雛形は、差し込みが一つでも英語のままなら使わない（"Cult of the Coiled Lamb" →「Cultの…」を防ぐ）
                if ((tp.Generic || tp.Letters < 12) && slotEn) continue;
                return sb.ToString();
            }
            return null;
        }

        // 文の区切り（". The" など）
        static readonly Regex sbRe = new Regex(@"[.!?][""']? +[A-Z{&]");
        static readonly Regex mkRe = new Regex(@"\{\{[^|{}]*\||\}\}|[&^][A-Za-z]|<[^<>]*>");
        // 書式を除いて英字の並びが残っているか
        // 書式を除いて、小文字で始まる英単語（訳し残し）が残っているか。大文字始まりの固有名は許す
        static readonly Regex lowWordRe = new Regex(@"(?<![A-Za-z])[a-z][a-z]+");
        static bool Latin(string t) => lowWordRe.IsMatch(mkRe.Replace(t, ""));

        // 末尾の印のうち "[on]" "[off]" "{{g|[on]}}" などの語は表で訳す（キー名・数字はそのまま）
        static readonly Regex tagWordRe = new Regex(@"\[(?:\{\{[^|{}]+\|)?([a-z][a-z ]+)(?:\}\})?\]");
        static readonly Regex leftRe = new Regex(@"\[(\d+)(?: [a-z]+)? left\]");
        static string TagJa(string tags)
        {
            if (tags.IndexOf(" left]", StringComparison.Ordinal) > 0) tags = leftRe.Replace(tags, "[残り$1]");
            return tagWordRe.Replace(tags, mm =>
            {
                var w = mm.Groups[1].Value;
                if (IsKeyName(w)) return mm.Value;
                if (N.TryGetValue(w, out var r) || D.TryGetValue(w, out r)) return mm.Value.Replace(w, r);
                return mm.Value;
            });
        }

        // 差し込み値の括弧 [ ] ( ) が対応しているか
        static bool BracketsOk(string v)
        {
            int sq = 0, pa = 0;
            foreach (var c in v)
            {
                if (c == '[') sq++; else if (c == ']') { if (--sq < 0) return false; }
                else if (c == '(') pa++; else if (c == ')') { if (--pa < 0) return false; }
            }
            return sq == 0 && pa == 0;
        }

        // 雛形の差し込み部分: 名前・語句として訳し、だめなら文として訳す
        static string Slot(string v, int depth)
        {
            if (!HasLetters(v)) return v;
            // 入力させる確認語（"Type QUIT to confirm" の QUIT）はそのまま
            var vt = v.Trim('\'', '"', ' ');
            if (vt.Length <= 12 && vt.IndexOf(' ') < 0 && AllCaps(vt)) return v;
            // 表にそのままあるものを先に。無ければ並び（"A, B, and C"）を項目ごとに
            if (N.TryGetValue(v, out var ex) || D.TryGetValue(v, out ex)) return ex;
            var l = ListJa(v, depth);
            if (l != null) return l;
            var r = Name(v);
            if (r != v && !Latin(r)) return r;
            r = TCore(v, depth + 1);
            // 一部だけ訳せて英語が混ざるなら、差し込みは英語のまま
            if (r != v && Latin(r)) return v;
            return r;
        }

        // "A, B, and C" / "A and B" → 「A、B、C」（全部訳せたときだけ）
        static string ListJa(string v, int depth)
        {
            if (v.IndexOf(", ", StringComparison.Ordinal) < 0 && v.IndexOf(" and ", StringComparison.Ordinal) < 0) return null;
            var items = v.Replace(", and ", ", ").Replace(" and ", ", ").Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries);
            if (items.Length < 2) return null;
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                var t = Name(it);
                if (t == it) t = TCore(it, depth + 1);
                if (Latin(t)) return null;   // 一つでも英語（の一部）が残るなら並べない
                items[i] = t;
            }
            return string.Join("、", items);
        }

        // ---------- 名前・語句 ----------
        static readonly Regex artRe = new Regex(@"^(?:the|a|an|some|The|A|An|Some) ");
        public static string Name(string s) { lock (L) return NameL(s); }
        static string NameL(string s)
        {
            if (!Ready || string.IsNullOrEmpty(s) || !HasLetters(s)) return s;
            if (ncache.TryGetValue(s, out var r)) return r;
            r = NameCore(s, 0);
            if (ncache.Count > 20000) ncache.Clear();
            ncache[s] = r;
#if QJP_TEST
            if (r == s) Miss.Add("N", s);
#endif
            return r;
        }

        // 英字がすべて大文字で 2 文字以上
        static bool AllCaps(string s)
        {
            int up = 0;
            foreach (var c in s)
            {
                if (c >= 'a' && c <= 'z') return false;
                if (c >= 'A' && c <= 'Z') up++;
            }
            return up >= 2;
        }

        static string NameCore(string s, int depth)
        {
            if (depth > 4) return s;
            if (s.Length < 16 && IsKeyName(s)) return s;
            string r;
            if (N.TryGetValue(s, out r)) return r;
            if (D.TryGetValue(s, out r)) return r;
            if (NI.TryGetValue(s, out r)) return r;
            int a = 0, b = s.Length;
            while (a < b && s[a] == ' ') a++;
            while (b > a && s[b - 1] == ' ') b--;
            if (a > 0 || b < s.Length)
            {
                if (a == b) return s;
                var inner = s.Substring(a, b - a);
                var t = NameCore(inner, depth);
                return t == inner ? s : s.Substring(0, a) + t + s.Substring(b);
            }
            var m = wrapRe.Match(s);
            if (m.Success && Balanced(m.Groups[2].Value))
            {
                var t = NameCore(m.Groups[2].Value, depth + 1);
                if (t != m.Groups[2].Value) return "{{" + m.Groups[1].Value + "|" + t + "}}";
            }
            m = ampRe.Match(s);
            if (m.Success && m.Groups[2].Length > 0)
            {
                var t = NameCore(m.Groups[2].Value, depth + 1);
                if (t != m.Groups[2].Value) return m.Groups[1].Value + t;
            }
            m = artRe.Match(s);
            if (m.Success)
            {
                var rest = s.Substring(m.Length);
                var t = NameCore(rest, depth + 1);
                if (t != rest) return t;
            }
            r = TryTpl(s, depth);
            if (r != null) return r;
            // 大きさの形容（"small turquoise tube"）は外して残りを訳し、前に付ける
            int sp = s.IndexOf(' ');
            if (sp > 0 && SizeWords.Contains(s.Substring(0, sp)) && N.TryGetValue(s.Substring(0, sp), out var aj))
            {
                var rest = s.Substring(sp + 1);
                var t = NameCore(rest, depth + 1);
                if (t != rest && !Latin(t)) return aj + t;
            }
            return s;
        }
        static readonly HashSet<string> SizeWords = new HashSet<string> { "small", "large", "tiny", "huge", "little", "big" };

        // ---------- 生成元の原文（=subject.t= などの変数を含む）を訳す ----------
        public static string Src(string s) { lock (L) return SrcL(s); }
        static string SrcL(string s)
        {
            if (!Ready || string.IsNullOrEmpty(s) || !HasLetters(s)) return s;
            if (cache.TryGetValue(s, out var r)) return r;
            if (!D.TryGetValue(s, out r))
            {
                var n = Norm(s);
                if (!D.TryGetValue(n, out r))
                {
                    // ~ で区切った言い換えの候補はまとめて訳してあるはず。なければ行ごと
                    r = s;
                    if (n.IndexOf('\n') >= 0)
                    {
                        var ls = n.Split('\n');
                        bool any = false;
                        for (int i = 0; i < ls.Length; i++)
                            if (ls[i].Length > 0 && D.TryGetValue(ls[i], out var t)) { ls[i] = t; any = true; }
                        if (any) r = string.Join("\n", ls);
                    }
                    if (r == s) { var t = TryTpl(n, 0); if (t != null) r = t; }
                }
            }
            if (cache.Count > 20000) cache.Clear();
            cache[s] = r;
#if QJP_TEST
            if (r == s) Miss.Add("S", s);
#endif
            return r;
        }

        public static void DumpMisses()
        {
#if QJP_TEST
            Miss.Dump();
#endif
        }
    }

#if QJP_TEST
    // 訳せなかった文字列の記録（試験版のみ）
    public static class Miss
    {
        static Dictionary<string, int> m = new Dictionary<string, int>(StringComparer.Ordinal);
        public static string Where = "";
        public static void Add(string kind, string s)
        {
            if (s.Length > 4000) s = s.Substring(0, 4000);
            var k = kind + "\t" + Where + "\t" + s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\t", "\\t");
            lock (m) { m.TryGetValue(k, out var c); m[k] = c + 1; }
        }
        public static void Dump()
        {
            var sb = new StringBuilder();
            lock (m) foreach (var kv in m) sb.Append(kv.Value).Append('\t').Append(kv.Key).Append('\n');
            File.WriteAllText(Path.Combine(Loader.Dir, "miss.txt"), sb.ToString(), Encoding.UTF8);
        }
    }
#endif
}
