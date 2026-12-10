// 読み込んだデータ（会話・本）をメモリ上で訳す。ファイルは書き換えない。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;

namespace CoQJP
{
    public static class Data
    {
        public static void Apply(Harmony h)
        {
            try
            {
                var t = AccessTools.TypeByName("XRL.World.Conversations.ConversationLoader");
                var m = AccessTools.Method(t, "LoadConversations");
                h.Patch(m, postfix: new HarmonyMethod(typeof(Data).GetMethod(nameof(Conv_Post), BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e) { Loader.Log("conv patch: " + e); }
            try
            {
                var t = AccessTools.TypeByName("XRL.UI.BookUI");
                var m = AccessTools.Method(t, "HandlePageNode");
                h.Patch(m, prefix: new HarmonyMethod(typeof(Data).GetMethod(nameof(Page_Pre), BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e) { Loader.Log("book patch: " + e); }
            // Text.txt の文（ゲーム開始時の導入文など）: $day などを差し込む前に訳す
            try
            {
                var m = AccessTools.Method(AccessTools.TypeByName("XRL.Data"), "GetText", new[] { typeof(string) });
                h.Patch(m, postfix: new HarmonyMethod(typeof(Data).GetMethod(nameof(GetText_Post), BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e) { Loader.Log("GetText patch: " + e); }
            // 液体の量 "[32 drams of fresh water]" → 「[真水 32ドラム]」（並べ替え用 ForSort は触らない）
            try
            {
                var m = AccessTools.Method(AccessTools.TypeByName("XRL.World.Parts.LiquidVolume"), "AppendLiquidDescription");
                h.Patch(m, prefix: new HarmonyMethod(typeof(Data).GetMethod(nameof(Liq_Pre), BindingFlags.Static | BindingFlags.NonPublic)),
                    postfix: new HarmonyMethod(typeof(Data).GetMethod(nameof(Liq_Post), BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e) { Loader.Log("liquid patch: " + e); }
            // 評判画面の説明文: 断片を組み合わせた完成文を、画面で折り返される前に訳す
            try
            {
                var t = AccessTools.TypeByName("XRL.World.Faction");
                var post = new HarmonyMethod(typeof(Data).GetMethod(nameof(TrResult_Post), BindingFlags.Static | BindingFlags.NonPublic));
                foreach (var n in new[] { "GetFeelingText", "GetRankText", "GetPetText", "GetHolyPlaceText", "GetPreferredSecretDescription", "GetFeelingDescription", "GetRepPageDescription" })
                    foreach (var m in AccessTools.GetDeclaredMethods(t))
                        if (m.Name == n && m.ReturnType == typeof(string)) h.Patch(m, postfix: post);
            }
            catch (Exception e) { Loader.Log("faction patch: " + e); }
            // 暦: "23rd" →「23日」、月名・時刻名は名前の表で訳す（比較には使われていない。日誌の文にはそのまま入る）
            try
            {
                var t = AccessTools.TypeByName("XRL.World.Calendar");
                var pd = new HarmonyMethod(typeof(Data).GetMethod(nameof(Day_Post), BindingFlags.Static | BindingFlags.NonPublic));
                var pn = new HarmonyMethod(typeof(Data).GetMethod(nameof(CalName_Post), BindingFlags.Static | BindingFlags.NonPublic));
                foreach (var m in AccessTools.GetDeclaredMethods(t))
                {
                    if (m.ReturnType != typeof(string) || m.GetParameters().Length != 1 || m.GetParameters()[0].ParameterType != typeof(int)) continue;
                    if (m.Name == "GetDay") h.Patch(m, postfix: pd);
                    else if (m.Name == "GetMonth" || m.Name == "GetTime") h.Patch(m, postfix: pn);
                }
            }
            catch (Exception e) { Loader.Log("calendar patch: " + e); }
        }

        static void Day_Post(ref string __result)
        {
            if (string.IsNullOrEmpty(__result)) return;
            if (__result == "Ides") { __result = "イデス"; return; }
            int i = 0;
            while (i < __result.Length && char.IsDigit(__result[i])) i++;
            if (i > 0) __result = __result.Substring(0, i) + "日";
        }

        static void CalName_Post(ref string __result)
        {
            if (!string.IsNullOrEmpty(__result)) __result = Tr.Name(__result);
        }

        static void TrResult_Post(ref string __result)
        {
            if (!string.IsNullOrEmpty(__result)) __result = Tr.T(__result);
        }

        static readonly System.Text.RegularExpressions.Regex liqRe = new System.Text.RegularExpressions.Regex(
            @"(?<n>(?:\{\{rules\|)?\d+(?:\}\})?) drams? of (?<l>.+?)(?=, (?:\{\{c\|)?sealed|\]|$)");

        static void Liq_Pre(StringBuilder SB, out int __state) { __state = SB != null ? SB.Length : -1; }

        static void Liq_Post(StringBuilder SB, bool ForSort, int __state)
        {
            try
            {
                if (ForSort || SB == null || __state < 0 || __state > SB.Length) return;
                var seg = SB.ToString(__state, SB.Length - __state);
                if (seg.IndexOf(" dram", StringComparison.Ordinal) < 0) return;
                var r = liqRe.Replace(seg, m => Tr.Name(m.Groups["l"].Value) + " " + m.Groups["n"].Value + "ドラム", 1);
                r = r.Replace("{{c|sealed}}", "{{c|密封}}");
                if (r.EndsWith(", sealed]")) r = r.Substring(0, r.Length - 9) + ", 密封]";
                if (r != seg) { SB.Length = __state; SB.Append(r); }
            }
            catch (Exception e) { Loader.Log("liq: " + e.Message); }
        }

        static void GetText_Post(ref string __result)
        {
            if (!string.IsNullOrEmpty(__result) && __result.IndexOf(' ') > 0) __result = Tr.Src(__result);
        }

        static int nConv, nConvTr;

        static void Conv_Post()
        {
            try
            {
                var ct = AccessTools.TypeByName("XRL.World.Conversations.Conversation");
                var dict = AccessTools.Field(ct, "_Blueprints").GetValue(null) as IDictionary;
                if (dict == null) return;
                nConv = nConvTr = 0;
                foreach (DictionaryEntry kv in dict) Walk(kv.Value);
                Loader.Log("conversations: " + nConvTr + "/" + nConv + " texts translated");
            }
            catch (Exception e) { Loader.Log("Conv_Post: " + e); }
        }

        static FieldInfo fText, fChildren, fAttrs;
        static readonly string[] attrKeys = { "Text", "Says", "Message", "PostMessage", "PreMessage" };

        static void Walk(object bp)
        {
            if (bp == null) return;
            if (fText == null)
            {
                var t = bp.GetType();
                fText = t.GetField("Text"); fChildren = t.GetField("Children"); fAttrs = t.GetField("Attributes");
            }
            var s = fText.GetValue(bp) as string;
            if (!string.IsNullOrEmpty(s))
            {
                nConv++;
                var r = Tr.Src(s);
                if (!ReferenceEquals(r, s) && r != s) { fText.SetValue(bp, r); nConvTr++; }
#if QJP_TEST
                else if (!Tr.HasJa(s)) Miss.Add("C", s);
#endif
            }
            if (fAttrs.GetValue(bp) is Dictionary<string, string> at)
            {
                foreach (var k in attrKeys)
                    if (at.TryGetValue(k, out var v) && !string.IsNullOrEmpty(v))
                    {
                        var r = Tr.Src(v);
                        if (r != v) at[k] = r;
                    }
            }
            if (fChildren.GetValue(bp) is IList ch)
                foreach (var c in ch) Walk(c);
        }

        // 本のページ: 原文で訳を引いてから、ゲームと同じ処理をする
        static FieldInfo fInc, fCorpus, fCur;
        static bool Page_Pre(XRL.XmlDataHelper Reader)
        {
            var bt = typeof(XRL.UI.BookUI);
            if (fInc == null)
            {
                fInc = AccessTools.Field(bt, "IncludeCorpusData"); fCorpus = AccessTools.Field(bt, "CorpusBuilder"); fCur = AccessTools.Field(bt, "CurrentBook");
            }
            var raw = Reader.ReadString();
            var ja = new StringBuilder(Tr.Src(raw));
            ConsoleLib.Console.Markup.Transform(ja, true);
            if ((bool)fInc.GetValue(null))
            {
                // コーパス（ランダムな本の材料）は英語の原文のまま
                var en = new StringBuilder(raw);
                ConsoleLib.Console.Markup.Transform(en, true);
                ((StringBuilder)fCorpus.GetValue(null)).Append(en).Append('\n');
            }
            var text = ja.ToString().Replace("[[", "").Replace("]]", "");
            ((XRL.UI.BookInfo)fCur.GetValue(null)).Texts.Add(text);
            Reader.DoneWithElement();
            return false;
        }
    }
}
