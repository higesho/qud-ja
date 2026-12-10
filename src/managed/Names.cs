// 表示名（DescriptionBuilder）を日本語の語順で組み立てる。
//   部品（形容詞・本体・節・タグ）を names.txt で訳し、
//   「of ～」「with ～」の節は本体の前へ（「～の」「～つきの」）、[タグ] や (状態) は後ろに置く。
//   訳のない部品が混じるときは英語の並びのまま（訳せた部品だけ日本語）。
using System;
using System.Collections.Generic;
using System.Text;
using XRL.World;

namespace CoQJP
{
    public static class Names
    {
        // 名前の組み立ては処理スレッドと画面スレッドの両方で走るので、作業用の入れ物はスレッドごと
        [ThreadStatic] static List<string> descsT;
        [ThreadStatic] static StringBuilder sbT;
        static List<string> descs => descsT ?? (descsT = new List<string>());
        static StringBuilder sb => sbT ?? (sbT = new StringBuilder());

        static bool IsJaChar(char c) => c >= 0x3000 && c < 0xA000 || c >= 0xFF00 && c < 0xFFF0;

        static char FirstVisible(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '{' && i + 1 < s.Length && s[i + 1] == '{') { int p = s.IndexOf('|', i); if (p > 0) { i = p; continue; } }
                if (c == '&' || c == '^') { i++; continue; }
                if (c == '}' ) continue;
                return c;
            }
            return ' ';
        }

        static char LastVisible(string s)
        {
            for (int i = s.Length - 1; i >= 0; i--)
            {
                char c = s[i];
                if (c == '}') continue;
                if (i > 0 && (s[i - 1] == '&' || s[i - 1] == '^')) { i--; continue; }
                return c;
            }
            return ' ';
        }

        public static string Build(DescriptionBuilder d)
        {
            d.Resolve();
            if (d.Count == 0) return "";
            descs.Clear();
            descs.AddRange(d.Keys);
            if (descs.Count > 1) descs.Sort(d.descOrderComparison);
            // 訳す
            var ja = new string[descs.Count];
            var ord = new int[descs.Count];
            bool anyJa = false;
            for (int i = 0; i < descs.Count; i++)
            {
                ord[i] = d[descs[i]];
                ja[i] = Part(descs[i], ord[i]);
                if (ja[i] != descs[i] && Tr.HasJa(ja[i])) anyJa = true;
            }
            sb.Clear();
            bool color = !string.IsNullOrEmpty(d.Color);
            if (descs.Count == 1)
            {
                var one = anyJa ? ja[0] : d.LastAdded ?? descs[0];
                if (!color) return one;
                return "{{" + d.Color + "|" + one + "}}";
            }
            if (!anyJa)
            {
                // 英語のまま（元の ToString と同じ）
                if (color) sb.Append("{{").Append(d.Color).Append('|');
                bool flag = color;
                for (int i = 0; i < descs.Count; i++)
                {
                    var text = descs[i];
                    if (i > 0)
                    {
                        if (flag && ord[i] > 600) { sb.Append("}}"); flag = false; }
                        if (text.Length < 1 || (text[0] != ':' && text[0] != ',' && text[0] != '-')) sb.Append(' ');
                    }
                    sb.Append(text);
                }
                if (flag) sb.Append("}}");
                return sb.ToString();
            }
            // 日本語の並び: [前置き(節で「の」終わり)] [形容詞・本体] [後置き(タグ)]
            var pre = new List<int>();
            var main = new List<int>();
            var post = new List<int>();
            for (int i = 0; i < descs.Count; i++)
            {
                if (ord[i] > 600 && ord[i] < 1100 && (ja[i].EndsWith("の") || ja[i].EndsWith("な") || ja[i].EndsWith("つき"))) pre.Add(i);
                else if (ord[i] >= 600) post.Add(i);
                else main.Add(i);
            }
            if (color) sb.Append("{{").Append(d.Color).Append('|');
            string prev = null;
            foreach (var i in pre) Join(ja[i] + (ja[i].EndsWith("つき") ? "の" : ""), ref prev);
            foreach (var i in main) Join(ja[i], ref prev);
            if (color) sb.Append("}}");
            foreach (var i in post) Join(ja[i], ref prev);
            return sb.ToString();
        }

        static void Join(string t, ref string prev)
        {
            if (t.Length == 0) return;
            if (prev != null)
            {
                char a = LastVisible(prev), b = FirstVisible(t);
                bool tight = IsJaChar(a) && IsJaChar(b) || t[0] == ',' || t[0] == ':' || b == '(' && IsJaChar(a) == false && false;
                if (IsJaChar(a) && (b == '[' || b == '(' || b == '<')) tight = false;
                if (!tight) sb.Append(' ');
            }
            sb.Append(t);
            prev = t;
        }

        // 部品 1 つ
        static string Part(string s, int order)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var t = Tr.Name(s);
            if (t != s) return t;
            // "with X and Y" → 「X と Y つき」
            if (s.StartsWith("with "))
            {
                var rest = s.Substring(5);
                var r = List(rest);
                if (r != rest) return r + "つき";
            }
            // "of X" → 「X の」
            if (s.StartsWith("of "))
            {
                var rest = s.Substring(3);
                var r = Tr.Name(rest);
                if (r != rest) return r + "の";
            }
            // ", X and Y"（称号）
            if (s.StartsWith(", ") || s.StartsWith("and "))
            {
                var rest = s.StartsWith(", ") ? s.Substring(2) : s.Substring(4);
                var r = List(rest);
                if (r != rest) return "、" + r;
            }
            return s;
        }

        // "A, B, and C" → 「A、B と C」
        static string List(string s)
        {
            var items = s.Replace(", and ", ", ").Replace(" and ", ", ").Split(new[] { ", " }, StringSplitOptions.None);
            bool any = false;
            for (int i = 0; i < items.Length; i++)
            {
                var r = Tr.Name(items[i]);
                if (r != items[i]) { items[i] = r; any = true; }
            }
            if (!any) return s;
            if (items.Length == 1) return items[0];
            return string.Join("、", items, 0, items.Length - 1) + "と" + items[items.Length - 1];
        }
    }
}
