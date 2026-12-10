// 英語の文法処理（冠詞・複数形・所有格・列挙）を、日本語の語には当てないようにする。
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace CoQJP
{
    public static class Grammar
    {
        static Type G => AccessTools.TypeByName("XRL.Language.Grammar");

        static void P(Harmony h, string name, Type[] args, string prefix)
        {
            try
            {
                var m = G.GetMethod(name, BindingFlags.Static | BindingFlags.Public, null, args, null);
                if (m == null) { Loader.Log("no Grammar." + name); return; }
                h.Patch(m, new HarmonyMethod(typeof(Grammar).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e) { Loader.Log("Grammar." + name + ": " + e); }
        }

        public static void Apply(Harmony h)
        {
            P(h, "Pluralize", new[] { typeof(string) }, nameof(Same_Pre));
            P(h, "MakePossessive", new[] { typeof(string) }, nameof(Poss_Pre));
            P(h, "A", new[] { typeof(string), typeof(bool) }, nameof(Same2_Pre));
            P(h, "IndefiniteArticle", new[] { typeof(string), typeof(bool) }, nameof(Empty_Pre));
            P(h, "MakeAndList", new[] { typeof(IReadOnlyList<string>), typeof(bool) }, nameof(And_Pre));
            P(h, "MakeOrList", new[] { typeof(string[]), typeof(bool) }, nameof(OrA_Pre));
            P(h, "MakeOrList", new[] { typeof(List<string>), typeof(bool) }, nameof(OrL_Pre));
            P(h, "InitCap", new[] { typeof(string) }, nameof(Same_Pre));
        }

        static bool Same_Pre(string word, ref string __result)
        {
            if (word == null || !Tr.HasJa(word)) return true;
            __result = word; return false;
        }

        static bool Same2_Pre(string Word, ref string __result)
        {
            if (Word == null || !Tr.HasJa(Word)) return true;
            __result = Word; return false;
        }

        static bool Empty_Pre(string Word, ref string __result)
        {
            if (Word == null || !Tr.HasJa(Word)) return true;
            __result = ""; return false;
        }

        static bool Poss_Pre(string word, ref string __result)
        {
            if (word == null) return true;
            if (word == "you" || word == "You") { __result = "あなたの"; return false; }
            if (!Tr.HasJa(word)) return true;
            __result = word + "の"; return false;
        }

        static bool AnyJa(IEnumerable<string> l)
        {
            foreach (var s in l) if (s != null && Tr.HasJa(s)) return true;
            return false;
        }

        static string Join(IReadOnlyList<string> w, string last)
        {
            if (w.Count == 0) return "";
            if (w.Count == 1) return w[0];
            var a = new string[w.Count - 1];
            for (int i = 0; i < a.Length; i++) a[i] = w[i];
            return string.Join("、", a) + last + w[w.Count - 1];
        }

        static bool And_Pre(IReadOnlyList<string> Words, ref string __result)
        {
            if (Words == null || !AnyJa(Words)) return true;
            __result = Join(Words, "と"); return false;
        }

        static bool OrA_Pre(string[] Words, ref string __result)
        {
            if (Words == null || !AnyJa(Words)) return true;
            __result = Join(Words, "か"); return false;
        }

        static bool OrL_Pre(List<string> Words, ref string __result)
        {
            if (Words == null || !AnyJa(Words)) return true;
            __result = Join(Words, "か"); return false;
        }
    }
}
