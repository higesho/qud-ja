// 生成された歴史の文（スルタンの年代記・墓碑・村の言い伝え・格言・遺物の名など）を、
// 文法（HistorySpice.json）から作った「部品」と、コードから取り出した「骨組み」で読み解いて訳す。
//   訳は CavesOfQud_JP\history.tsv（UTF-8、タブ区切り）:
//     C <TAB> 区分 <TAB> 部品の番号,番号,…           区分（"elements.glass.nouns" など。辞書のキー名は 区分.!keys）
//     A <TAB> 番号 <TAB> 差し込みの種類;… <TAB> 後処理;… <TAB> 英語 <TAB> 日本語     部品
//     F <TAB> 番号 <TAB> 差し込みの種類;… <TAB> 後処理;… <TAB> 英語 <TAB> 日本語     骨組み
//   英語・日本語の {0} {1} … が差し込み。種類は spice:区分（* は何でも）、pron.subj など、name・text など（何でも）。
// 起動時には読まない。歴史の文らしいものが初めて表示されたときに読み、索引を作る。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CoQJP
{
    public static partial class Tr
    {
        sealed class HTpl
        {
            public string[] Lit;     // Lit[i] は差し込み i の前の固定文字（小文字）。最後の要素は末尾
            public int[] Slot;       // 並び順の差し込み番号
            public string[] Types, Mods;
            public string Ja;
            public int Letters;      // 固定文字の英字数（多いものから試す）
        }

        static bool hLoaded;
        static List<HTpl> hAlts = new List<HTpl>();
        static Dictionary<string, int[]> hCats = new Dictionary<string, int[]>(StringComparer.Ordinal);
        static List<HTpl> hFrames = new List<HTpl>();
        static Dictionary<string, List<HTpl>> hAnchor = new Dictionary<string, List<HTpl>>(StringComparer.Ordinal);
        static Dictionary<string, string> hPlain = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<string, int[]> hCatCache = new Dictionary<string, int[]>(StringComparer.Ordinal);
        static Dictionary<string, Dictionary<string, int>> hPlainCat = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        static Dictionary<string, string> hCache = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Regex hSlotRe = new Regex(@"(?<!\{)\{(\d+)\}(?!\})");
        static readonly Regex hWordRe = new Regex(@"[a-z][a-z']{3,}");
        static readonly Regex hAnRe = new Regex(@"\b([Aa])n\b");
        static readonly Regex hOrdRe = new Regex(@"^(-?\d+)(?:st|nd|rd|th)$");
        static List<HTpl> hNoAnch = new List<HTpl>();

        static void HLoad()
        {
            hLoaded = true;
            var p = Path.Combine(Loader.Dir ?? ".", "history.tsv");
            if (!File.Exists(p)) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                foreach (var line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    if (line.Length < 3 || line[0] == '#') continue;
                    var f = line.Split('\t');
                    if (f[0] == "C" && f.Length >= 3)
                    {
                        var ps = f[2].Split(',');
                        var ids = new int[ps.Length];
                        for (int i = 0; i < ps.Length; i++) int.TryParse(ps[i], out ids[i]);
                        hCats[f[1]] = ids;
                    }
                    else if ((f[0] == "A" || f[0] == "F") && f.Length >= 6)
                    {
                        int.TryParse(f[1], out var idx);
                        var t = HMake(Unesc(f[4]), Unesc(f[5]), f[2], f[3]);
                        if (f[0] == "A")
                        {
                            while (hAlts.Count <= idx) hAlts.Add(null);
                            hAlts[idx] = t;
                        }
                        else hFrames.Add(t);
                    }
                }
                // 骨組みと、差し込みを持つ部品を、固定文字のいちばん長い語で引けるようにする
                foreach (var t in hFrames) HIndex(t, true);
                foreach (var t in hAlts)
                {
                    if (t == null) continue;
                    if (t.Slot.Length > 0) HIndex(t, false);
                    else if (t.Lit[0].IndexOf(' ') > 0 && t.Ja.Length > 0) hPlain[t.Lit[0]] = t.Ja;   // 2 語以上の部品はそのまま引く
                }
                foreach (var l in hAnchor.Values) l.Sort((a, b) => b.Letters - a.Letters);
            }
            catch (Exception e) { Loader.Log("history.tsv: " + e.Message); }
            Loader.Log("history: alts " + hAlts.Count + " frames " + hFrames.Count + " cats " + hCats.Count + " in " + sw.ElapsedMilliseconds + " ms");
        }

        static HTpl HMake(string en, string ja, string types, string mods)
        {
            var t = new HTpl { Ja = ja };
            en = hAnRe.Replace(en, "$1");   // a と an は区別しない（Grammar.ConvertAtoAn の後の文と合わせる）
            var lit = new List<string>();
            var slot = new List<int>();
            int last = 0;
            foreach (Match m in hSlotRe.Matches(en))
            {
                lit.Add(en.Substring(last, m.Index - last).Replace("{{", "{").Replace("}}", "}").ToLowerInvariant());
                slot.Add(int.Parse(m.Groups[1].Value));
                last = m.Index + m.Length;
            }
            lit.Add(en.Substring(last).Replace("{{", "{").Replace("}}", "}").ToLowerInvariant());
            t.Lit = lit.ToArray();
            t.Slot = slot.ToArray();
            t.Types = types.Length > 0 ? types.Split(';') : new string[0];
            t.Mods = mods.Length > 0 ? mods.Split(';') : new string[0];
            foreach (var s in t.Lit) foreach (var c in s) if (c < 128 && char.IsLetter(c)) t.Letters++;
            return t;
        }

        static bool HConstrained(string type)
        {
            foreach (var y in type.Split('|'))
                if (!(y.StartsWith("spice:", StringComparison.Ordinal) || y == "ordinal" || y.StartsWith("pron", StringComparison.Ordinal))) return false;
            return true;
        }

        static void HIndex(HTpl t, bool frame)
        {
            string best = null;
            foreach (var l in t.Lit)
                foreach (Match m in hWordRe.Matches(l))
                    if (best == null || m.Length > best.Length) best = m.Value;
            if (best == null)
            {
                // 固定語のない骨組み（遺跡の名 "Ellipse 0th Qakh" など）は、種類の決まった差し込みがあり、
                // 何でも入る差し込みが 1 つまでのものだけ、短い文で試す
                if (!frame || t.Slot.Length == 0 || (t.Slot.Length == 1 && t.Lit[0].Length == 0 && t.Lit[1] == ".")) return;
                int con = 0, free = 0;
                foreach (var n in t.Slot) { if (n < t.Types.Length && HConstrained(t.Types[n])) con++; else free++; }
                if (con > 0 && free <= 1) hNoAnch.Add(t);
                return;
            }
            if (!hAnchor.TryGetValue(best, out var list)) hAnchor[best] = list = new List<HTpl>();
            list.Add(t);
        }

        // 区分（* を含んでよい。末尾の .!random は一覧の要素か辞書のキー名）→ 部品の番号
        static int[] HCat(string path)
        {
            if (hCatCache.TryGetValue(path, out var r)) return r;
            var names = new List<string>();
            if (path.EndsWith(".!random")) { var b = path.Substring(0, path.Length - 8); names.Add(b); names.Add(b + ".!keys"); }
            else names.Add(path);
            var set = new SortedSet<int>();
            foreach (var n in names)
            {
                if (n.IndexOf('*') < 0) { if (hCats.TryGetValue(n, out var ids)) foreach (var i in ids) set.Add(i); continue; }
                var rx = new Regex("^" + Regex.Escape(n).Replace(@"\*", @"[^.]+") + "$");
                foreach (var kv in hCats) if (rx.IsMatch(kv.Key)) foreach (var i in kv.Value) set.Add(i);
            }
            r = new int[set.Count];
            set.CopyTo(r);
            hCatCache[path] = r;
            return r;
        }

        static Dictionary<string, int> HPlainOf(string path)
        {
            if (hPlainCat.TryGetValue(path, out var d)) return d;
            d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var i in HCat(path))
            {
                var a = i < hAlts.Count ? hAlts[i] : null;
                if (a == null || a.Slot.Length > 0) continue;
                if (!d.ContainsKey(a.Lit[0])) d[a.Lit[0]] = i;
            }
            hPlainCat[path] = d;
            return d;
        }

        static readonly string[] hArts = { "a ", "an ", "the ", "some " };
        static Dictionary<string, string> hPlural = new Dictionary<string, string>(StringComparer.Ordinal);
        static string HPluralize(string w)
        {
            if (hPlural.TryGetValue(w, out var p)) return p;
            try { p = XRL.Language.Grammar.Pluralize(w).ToLowerInvariant(); } catch { p = w + "s"; }
            hPlural[w] = p;
            return p;
        }

        // 値 v を区分 path の部品として読む。読めたら日本語、だめなら null
        static string HCatJa(string path, string mods, string v, int depth)
        {
            if (v.Length == 0) return "";
            if (depth > 12) return null;
            var low = v.ToLowerInvariant();
            var key = path + "\u0001" + mods + "\u0001" + low;
            if (hCache.TryGetValue(key, out var cached)) return cached;
            hCache[key] = null;   // 計算中（自分を含む区分の再帰を止める）
            string res = null;
            var cands = new List<string> { low };
            if (mods.IndexOf("article", StringComparison.Ordinal) >= 0)
                foreach (var a in hArts) if (low.StartsWith(a, StringComparison.Ordinal)) cands.Add(low.Substring(a.Length));
            var plain = HPlainOf(path);
            foreach (var c in cands)
            {
                if (plain.TryGetValue(c, out var i)) { res = hAlts[i].Ja; break; }
                if (mods.IndexOf("pluralize", StringComparison.Ordinal) >= 0)
                    foreach (var kv in plain) if (HPluralize(kv.Key) == c) { res = hAlts[kv.Value].Ja; break; }
                if (res != null) break;
            }
            if (res == null)
                foreach (var i in HCat(path))
                {
                    var a = i < hAlts.Count ? hAlts[i] : null;
                    if (a == null || a.Slot.Length == 0) continue;
                    foreach (var c in cands)
                    {
                        var sub = c.Length == low.Length ? v : v.Substring(v.Length - c.Length);
                        res = HMatch(a, sub, depth + 1);
                        if (res != null) break;
                    }
                    if (res != null) break;
                }
            if (hCache.Count > 50000) hCache.Clear();
            hCache[key] = res;
            return res;
        }

        static readonly HashSet<string> hPron = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "she", "he", "they", "it", "her", "him", "them", "its", "his", "their", "hers", "theirs", "xe", "xem", "xyr", "ze", "zir", "hir",
            "herself", "himself", "themselves", "itself", "themself", "one", "one's", "oneself" };

        static string HPronJa(string v)
        {
            switch (v.ToLowerInvariant())
            {
                case "she": case "her": case "hers": case "herself": return "彼女";
                case "he": case "him": case "his": case "himself": return "彼";
                case "they": case "them": case "their": case "theirs": case "themselves": case "themself": return "彼ら";
                case "it": case "its": case "itself": return "それ";
                default: return "その者";
            }
        }

        static readonly Regex hArtRe = new Regex(@"^(?:[Tt]he|[Ss]ome|[Aa]n?) (.+)$");
        static readonly Regex hWrapRe = new Regex(@"^\{\{([^|{}]+)\|([^{}]*)\}\}$");
        static readonly Regex hSentRe =new Regex(@"[.!?][""']? +[A-Z]");

        // 何でも入る差し込み（名前など）の訳
        static string HFreeJa(string type, string v, int depth)
        {
            if (!HasLetters(v)) return v;
            if (depth > 8) return v;
            if (type == "number" || type == "age") { var nj = HNumJa(v); if (nj != null) return nj; }
            // 冠詞（"some concentrated … paste" "the {{…|Promise of Glass}}"）と色の包みを外して訳す
            var am = hArtRe.Match(v);
            if (am.Success) { var t = HFreeJa(type, am.Groups[1].Value, depth + 1); if (t != am.Groups[1].Value) return t; }
            var wm = hWrapRe.Match(v);
            if (wm.Success) { var t = HFreeJa(type, wm.Groups[2].Value, depth + 1); if (t != wm.Groups[2].Value) return "{{" + wm.Groups[1].Value + "|" + t + "}}"; }
            var r = Slot(v, depth / 2 + 1);
            if (!HasJa(r) || Latin(r))
            {
                var h = HAny(v, depth + 1);
                if (h != null) return h;
                var nj = HNumJa(v);
                if (nj != null) return nj;
            }
            return r;
        }

        // "twenty-two" "three" → 22 3
        static readonly Dictionary<string, int> hNum = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) {
            {"zero",0},{"one",1},{"two",2},{"three",3},{"four",4},{"five",5},{"six",6},{"seven",7},{"eight",8},{"nine",9},{"ten",10},
            {"eleven",11},{"twelve",12},{"thirteen",13},{"fourteen",14},{"fifteen",15},{"sixteen",16},{"seventeen",17},{"eighteen",18},{"nineteen",19},
            {"twenty",20},{"thirty",30},{"forty",40},{"fifty",50},{"sixty",60},{"seventy",70},{"eighty",80},{"ninety",90} };
        static string HNumJa(string v)
        {
            int total = 0, cur = 0; bool any = false;
            foreach (var w in v.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (w.Equals("and", StringComparison.OrdinalIgnoreCase)) continue;
                if (hNum.TryGetValue(w, out var n)) { cur += n; any = true; }
                else if (w.Equals("hundred", StringComparison.OrdinalIgnoreCase)) { cur = (cur == 0 ? 1 : cur) * 100; any = true; }
                else if (w.Equals("thousand", StringComparison.OrdinalIgnoreCase)) { total += (cur == 0 ? 1 : cur) * 1000; cur = 0; any = true; }
                else return null;
            }
            return any ? (total + cur).ToString() : null;
        }

        static bool HFreeOk(string type, string v)
        {
            if (v.Length == 0 || v.Length > 160) return false;
            if (char.IsWhiteSpace(v[0]) || char.IsWhiteSpace(v[v.Length - 1])) return false;
            if (type != "text" && hSentRe.IsMatch(v)) return false;
            return true;
        }

        // 型 t を s 全体に当てはめる。成功なら日本語
        static string HMatch(HTpl t, string s, int depth)
        {
            var sl = s.ToLowerInvariant();
            if (!sl.StartsWith(t.Lit[0], StringComparison.Ordinal)) return null;
            if (!sl.EndsWith(t.Lit[t.Lit.Length - 1], StringComparison.Ordinal)) return null;
            if (t.Slot.Length == 0) return sl == t.Lit[0] ? t.Ja : null;
            var vals = new string[t.Slot.Length];
            var jas = new string[t.Slot.Length];
            var fail = new HashSet<long>();
            if (!HGo(t, s, sl, 0, t.Lit[0].Length, vals, jas, fail, depth)) return null;
            var sb = new StringBuilder(t.Ja.Length + 64);
            var ja = t.Ja;
            for (int i = 0; i < ja.Length; i++)
            {
                if (ja[i] == '{' && i + 2 < ja.Length && char.IsDigit(ja[i + 1]))
                {
                    int j = i + 1, n = 0;
                    while (j < ja.Length && char.IsDigit(ja[j])) { n = n * 10 + (ja[j] - '0'); j++; }
                    if (j < ja.Length && ja[j] == '}')
                    {
                        int k = Array.IndexOf(t.Slot, n);
                        if (k >= 0) sb.Append(jas[k]);
                        i = j;
                        continue;
                    }
                }
                sb.Append(ja[i]);
            }
            return sb.ToString();
        }

        static bool HGo(HTpl t, string s, string sl, int k, int pos, string[] vals, string[] jas, HashSet<long> fail, int depth)
        {
            if (k == t.Slot.Length) return pos == s.Length;
            long key = ((long)k << 32) | (uint)pos;
            if (fail.Contains(key)) return false;
            int n = t.Slot[k];
            string type = n < t.Types.Length ? t.Types[n] : "text";
            string mods = n < t.Mods.Length ? t.Mods[n] : "";
            var next = t.Lit[k + 1];
            bool lastSlot = k == t.Slot.Length - 1;
            // 差し込みの終わりの候補: 次の固定文字が現れる所（最後の差し込みなら末尾の固定文字の前）
            var ends = new List<int>();
            if (lastSlot) { int e = s.Length - next.Length; if (e >= pos) ends.Add(e); }
            else if (next.Length == 0) { for (int e = pos; e <= s.Length; e++) ends.Add(e); }
            else { int j = sl.IndexOf(next, pos, StringComparison.Ordinal); while (j >= 0) { ends.Add(j); j = sl.IndexOf(next, j + 1, StringComparison.Ordinal); } }
            foreach (var e in ends)
            {
                var v = s.Substring(pos, e - pos);
                string ja = null;
                foreach (var ty in type.Split('|'))
                {
                    if (ty.StartsWith("spice:", StringComparison.Ordinal)) ja = HCatJa(ty.Substring(6), mods, v, depth + 1);
                    else if (ty == "ordinal") { var om = hOrdRe.Match(v); if (om.Success) ja = "第" + om.Groups[1].Value; }
                    else if (ty.StartsWith("pron", StringComparison.Ordinal) || ty.EndsWith("Pronoun", StringComparison.Ordinal))
                    {
                        if (hPron.Contains(v))
                        {
                            ja = HPronJa(v);
                            // 所有の代名詞（his/her/their/its）は「彼の」。骨組みの側の「の」と重なれば後で一つにする
                            if (ty == "pron.poss" || ty.StartsWith("entity:possessive", StringComparison.Ordinal)) ja += "の";
                        }
                    }
                    else if (HFreeOk(ty, v)) ja = "\u0002";   // 何でも入る差し込みは、全体が合ってから訳す
                    if (ja != null) { type = ty; break; }
                }
                if (ja == null) continue;
                if (!HGo(t, s, sl, k + 1, e + next.Length, vals, jas, fail, depth)) continue;
                vals[k] = v;
                jas[k] = ja == "\u0002" ? HFreeJa(type, v, depth + 1) : ja;
                return true;
            }
            fail.Add(key);
            return false;
        }

        // どの区分か分からない値を、骨組み・部品として読む
        static string HAny(string s, int depth)
        {
            if (!hLoaded) HLoad();
            if (hFrames.Count == 0 && hAlts.Count == 0) return null;
            if (s.Length < 4 || s.IndexOf(' ') < 0) return null;
            var key = "\u0003" + s;
            if (hCache.TryGetValue(key, out var c)) return c;
            hCache[key] = null;   // 自分自身への再帰を止める
            var n = s.IndexOf("an", StringComparison.OrdinalIgnoreCase) >= 0 ? hAnRe.Replace(s, "$1") : s;
            string res = HAny0(n, depth);
            // 文末の句点を外しても試す（格言 "<spice.proverbs.!random.capitalize>." など）
            if (res == null && n.Length > 2 && ".!?".IndexOf(n[n.Length - 1]) >= 0 && ".!?".IndexOf(n[n.Length - 2]) < 0)
            {
                var r2 = HAny0(n.Substring(0, n.Length - 1), depth);
                if (r2 != null) res = r2 + (n[n.Length - 1] == '.' ? "。" : n[n.Length - 1] == '!' ? "！" : "？");
            }
            hCache[key] = res;
            return res;
        }

        static string HAny0(string s, int depth)
        {
            if (hPlain.TryGetValue(s.Trim(), out var pj)) return pj;
            var sl = s.ToLowerInvariant();
            var cand = new List<HTpl>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in hWordRe.Matches(sl))
                if (seen.Add(m.Value) && hAnchor.TryGetValue(m.Value, out var l)) cand.AddRange(l);
            if (cand.Count > 1) cand.Sort((a, b) => b.Letters - a.Letters);
            if (s.Length <= 48 && CountSp(s) <= 4) cand.AddRange(hNoAnch);
            int tries = 0;
            foreach (var t in cand)
            {
                if (++tries > 250) break;
                var res = HMatch(t, s, depth + 1);
                if (res != null) return res;
            }
            return null;
        }

        static int CountSp(string s) { int n = 0; foreach (var ch in s) if (ch == ' ') n++; return n; }

        // 表示の訳の入口（TCore から）。歴史の文として読めたら日本語、だめなら null
        static string HTry(string s, int depth)
        {
            if (depth > 2 || s.Length < 8) return null;
            // 村の言い伝えは "本文|番号" の形で持たれる
            string tail = "";
            var tm = hIdTailRe.Match(s);
            if (tm.Success) { tail = tm.Value; s = s.Substring(0, tm.Index); }
            var r = HAny(s, depth * 3);
            if (r == null || Latin(r) && !HasJa(r)) return null;
            return HClean(r) + tail;
        }

        static readonly Regex hIdTailRe = new Regex(@"\|\d+$");
        static readonly Regex hDupRe = new Regex(@"(彼女|彼ら|彼|それ)(?:の)?\1|のの|でで|をを|にに|はは(?!は)|がが");
        // 部品を組み合わせたときに生じる重なり（「彼の彼の」「のの」）を一つにする
        static string HClean(string r)
        {
            return hDupRe.Replace(r, m => m.Value.Length == 2 && m.Value[0] == m.Value[1] ? m.Value.Substring(0, 1) : m.Groups[1].Success ? m.Groups[1].Value + (m.Value.Contains("の") ? "の" : "") : m.Value);
        }
    }
}
