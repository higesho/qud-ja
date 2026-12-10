// Harmony で差し込む場所の一覧。どれも失敗したらその一件を飛ばすだけにする（ゲームは英語のまま動く）。
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using XRL.World;

namespace CoQJP
{
    public static class Patches
    {
        static Harmony H;
        static readonly BindingFlags ALL = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static void P(Type t, string name, Type[] args, string prefix = null, string postfix = null)
        {
            try
            {
                MethodBase m;
                if (name == ".ctor") m = t.GetConstructor(ALL, null, args, null);
                else if (args == null) m = AccessTools.Method(t, name);
                else m = t.GetMethod(name, ALL, null, args, null);
                if (m == null) { Loader.Log("no method " + t.Name + "." + name); return; }
                H.Patch(m,
                    prefix == null ? null : new HarmonyMethod(typeof(Patches).GetMethod(prefix, ALL)),
                    postfix == null ? null : new HarmonyMethod(typeof(Patches).GetMethod(postfix, ALL)));
            }
            catch (Exception e) { Loader.Log("patch " + t.Name + "." + name + ": " + e); }
        }

        static Type TT(string n) => AccessTools.TypeByName(n);

        public static void Apply(Harmony h)
        {
            H = h;
            // 表示の直前
            P(TT("XRL.UI.UITextSkin"), "SetText", new[] { typeof(string) }, nameof(SkinSetText_Pre));
            P(TT("XRL.UI.UITextSkin"), "Apply", Type.EmptyTypes, nameof(Apply_Pre));
            P(TT("XRL.UI.Framework.KeyMenuOption"), "Render", new[] { typeof(string), typeof(string) }, nameof(KeyRender_Pre));
            P(TT("XRL.UI.ParticleManager"), "Add", new[] { typeof(string), typeof(float), typeof(float), typeof(float), typeof(float), typeof(int), typeof(float), typeof(float), typeof(long) }, nameof(Particle_Pre));
            P(TT("XRL.UI.UIHotkeySkin"), "SetText", new[] { typeof(string) }, nameof(SetText_Pre));
            P(TT("XRL.UI.UIHotkeySkin"), "Apply", Type.EmptyTypes, nameof(Apply_Pre));
            P(TT("XRL.UI.Sidebar"), "FormatToRTF", new[] { typeof(string), typeof(string) }, nameof(Str0_Pre));
            P(TT("Qud.UI.RTF"), "FormatToRTF", new[] { typeof(string), typeof(string), typeof(int), typeof(bool) }, nameof(Str0_Pre));
            P(TT("XRL.Messages.MessageQueue"), "AddPlayerMessage", new[] { typeof(string), typeof(string), typeof(bool) }, nameof(Msg_Pre));
            P(typeof(UnityEngine.UI.Text), "set_text", new[] { typeof(string) }, nameof(UText_Pre));
            // TextMeshPro: 画面部品に直接書かれた文字（"character creation" など）と、コードから直接入れる文字
            P(typeof(TMPro.TMP_Text), "set_text", new[] { typeof(string) }, nameof(TMP_Pre));
            P(typeof(TMPro.TextMeshProUGUI), "OnEnable", Type.EmptyTypes, null, nameof(TMPEn_Post));
            // クラシック画面（ScreenBuffer）は CP437 のタイル文字で描くので日本語が出ない。訳さない
            // P(TT("ConsoleLib.Console.ScreenBuffer"), "Write", new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(List<string>), typeof(int) }, nameof(Str0_Pre));
            // 生成元（変数の置換の前）
            foreach (var m in TT("XRL.GameText").GetMethods(BindingFlags.Static | BindingFlags.Public))
                if (m.Name == "Process" && m.GetParameters().Length > 0 && m.GetParameters()[0].ParameterType == typeof(StringBuilder))
                    try { H.Patch(m, new HarmonyMethod(typeof(Patches).GetMethod(nameof(Process_Pre), ALL)), new HarmonyMethod(typeof(Patches).GetMethod(nameof(Process_Post), ALL))); } catch (Exception e) { Loader.Log("Process: " + e); }
            // 世界・歴史・区画を作っている間は訳さない（作られた文や名前はセーブに入る。英語のまま残し、表示のときに訳す）
            foreach (var gm in new[] { "XRL.Annals.QudHistoryFactory/GenerateNewSultanHistory", "XRL.Annals.QudHistoryFactory/GenerateVillageEraHistory",
                                       "XRL.World.WorldFactory/BuildWorlds", "XRL.World.ZoneManager/GenerateZone", "HistoryKit.HistoricStringExpander/ExpandString" })
            {
                var sp = gm.Split('/');
                var gt = TT(sp[0]);
                if (gt == null) { Loader.Log("no type " + sp[0]); continue; }
                foreach (var m in gt.GetMethods(ALL))
                    if (m.Name == sp[1] && !m.IsAbstract)
                        try { H.Patch(m, prefix: new HarmonyMethod(typeof(Patches).GetMethod(nameof(Gen_Pre), ALL)), finalizer: new HarmonyMethod(typeof(Patches).GetMethod(nameof(Gen_Fin), ALL))); }
                        catch (Exception e) { Loader.Log("gen " + gm + ": " + e); }
            }
            // 名前
            P(TT("XRL.World.DescriptionBuilder"), "ToString", Type.EmptyTypes, nameof(DB_Pre));
            P(TT("XRL.World.GameObject"), "IndefiniteArticle", new[] { typeof(bool), typeof(string), typeof(bool), typeof(bool) }, null, nameof(Art_Post));
            P(TT("XRL.World.GameObject"), "DefiniteArticle", new[] { typeof(bool), typeof(string), typeof(string), typeof(bool), typeof(bool) }, null, nameof(Art_Post));
            // ゲームの C# MOD のコンパイル時に、ファイルを持たないこの DLL を参照に加えさせない（加えると全 MOD のコンパイルが失敗する）
            P(TT("XRL.ModManager"), "MainAssemblyPredicate", null, null, nameof(Pred_Post));
#if QJP_TEST
            // 試験中はワークショップの MOD（別の日本語化 MOD など）を読まない
            P(TT("XRL.ModManager"), "RefreshWorkshopSubscriptions", null, nameof(Skip_Pre));
#endif
            Grammar.Apply(h);
            Data.Apply(h);
            Wrap.Apply(h);
            Fonts.Apply(h);
#if QJP_TEST
            // 試験中は窓が裏にあっても止まらないように（Options.UpdateFlags が runInBackground を MusicBackground に合わせる）
            P(TT("XRL.UI.Options"), "UpdateFlags", new[] { typeof(string), typeof(bool) }, nameof(Bg_Pre));
            // ポップアップのホットキー（旧 Input で読む）を試験から押す: cmd "char g"
            P(TT("ControlManager"), "isCharDown", new[] { typeof(char) }, null, nameof(CharDown_Post));
#endif
            Loader.Log("patches applied");
        }

        static void Pred_Post(System.Reflection.Assembly assembly, ref bool __result)
        {
            if (__result && (assembly == typeof(Patches).Assembly || assembly.GetName().Name == "CoQJP")) __result = false;
        }

        static bool Skip_Pre() => false;

        // ---------- 表示の直前 ----------
#if QJP_TEST
        static void CharDown_Post(char c, ref bool __result)
        {
            if (Inp.CharFrames > 0 && Inp.Char == c) __result = true;
        }
        static void Bg_Pre()
        {
            try { AccessTools.Field(TT("XRL.UI.Options"), "MusicBackground").SetValue(null, true); } catch { }
        }
#endif

        static void SetText_Pre(ref string text)
        {
            if (text != null) text = Tr.T(text);
        }

        // UITextSkin は blockWrap 桁でゲーム自身が空白で折り返す。空白のない日本語はここで先に折り返す
        static readonly FieldInfo fUseWrap = AccessTools.Field(TT("XRL.UI.UITextSkin"), "useBlockWrap");
        static readonly FieldInfo fWrap = AccessTools.Field(TT("XRL.UI.UITextSkin"), "blockWrap");
        static void SkinSetText_Pre(object __instance, ref string text)
        {
            if (text == null) return;
            text = Tr.T(text);
            try
            {
                if (fUseWrap != null && fWrap != null && (bool)fUseWrap.GetValue(__instance))
                {
                    int w = (int)fWrap.GetValue(__instance);
                    if (w > 0 && Wrap.HasWide(text)) text = Wrap.Pre(text, w);
                }
            }
            catch { }
        }

        // マップの上に文字タイルで流れる文（叫び声など）はタイルで日本語を描けないので、
        // 訳せたものは CombatJuice の浮かぶ文字（日本語の字体に替えてある）で出し直す
        static bool Particle_Pre(string Text, float x, float y)
        {
            try
            {
                if (string.IsNullOrEmpty(Text) || Text.Length < 6 || Text.IndexOf(' ') < 0) return true;
                if (!XRL.UI.Options.UseCombatText) return true;
                var t = Tr.T(Text);
                if (!Wrap.HasWide(t)) return true;
                var z = XRL.The.ZoneManager?.ActiveZone;
                var c = z?.GetCell((int)x, (int)y);
                if (c == null) return true;
                var m = ConsoleLib.Console.Markup.Transform(t);
                char col = ConsoleLib.Console.ColorUtility.ParseForegroundColor(m);
                var plain = ConsoleLib.Console.ColorUtility.StripFormatting(m);
                if (!ConsoleLib.Console.ColorUtility.ColorMap.TryGetValue(col, out var color)) color = UnityEngine.Color.white;
                CombatJuice.floatingText(c, plain, color, 3f, 24f, 1f, true, null);
                return false;
            }
            catch { return true; }
        }

        // 操作ヒントの説明側（"[Delete] Delete" の後ろ）はキー名と同じ語でも訳す
        static void KeyRender_Pre(ref string text)
        {
            if (text != null && text.Length < 16 && Tr.IsKeyName(text)) text = Tr.Word(text);
        }

        static readonly FieldInfo fSkinText = AccessTools.Field(TT("XRL.UI.UITextSkin"), "text");
        static readonly FieldInfo fHotText = AccessTools.Field(TT("XRL.UI.UIHotkeySkin"), "text");
        static void Apply_Pre(object __instance)
        {
            var f = __instance.GetType().Name == "UIHotkeySkin" ? fHotText : fSkinText;
            if (f == null) return;
            var s = f.GetValue(__instance) as string;
            if (s == null) return;
            var t = Tr.T(s);
            if (!ReferenceEquals(s, t)) f.SetValue(__instance, t);
        }

        static void Str0_Pre(ref string __0)
        {
            if (__0 != null) __0 = Tr.T(__0);
        }

        static void Msg_Pre(ref string Message)
        {
            if (Message != null) Message = Tr.T(Message);
        }

        static void UText_Pre(ref string value)
        {
            if (value != null) value = Tr.T(value);
        }

        // 入力欄の文字（プレイヤー名など）は訳さない
        static readonly Dictionary<int, bool> isInput = new Dictionary<int, bool>();
        static bool IsInput(TMPro.TMP_Text t)
        {
            int id = t.GetInstanceID();
            if (!isInput.TryGetValue(id, out var r))
            {
                r = t.GetComponentInParent<TMPro.TMP_InputField>(true) != null;
                if (isInput.Count > 50000) isInput.Clear();
                isInput[id] = r;
            }
            return r;
        }

        static void TMP_Pre(TMPro.TMP_Text __instance, ref string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 6000) return;
            try { if (IsInput(__instance)) return; } catch { return; }
            value = Tr.T(value);
        }

        static void TMPEn_Post(TMPro.TextMeshProUGUI __instance)
        {
            try
            {
                var v = __instance.text;
                if (string.IsNullOrEmpty(v) || v.Length > 6000 || Tr.HasJa(v) || IsInput(__instance)) return;
                var t = Tr.T(v);
                if (t != v) __instance.text = t;
            }
            catch { }
        }

        // ---------- 変数の置換の前に原文を訳す ----------
        static void Process_Pre(StringBuilder Message)
        {
            if (Gen > 0) return;
            if (Message == null || Message.Length == 0) return;
            var s = Message.ToString();
            var t = Tr.Src(s);
            if (!ReferenceEquals(s, t) && t != s) { Message.Clear(); Message.Append(t); }
        }

        static void Process_Post(StringBuilder Message)
        {
            if (Gen > 0) return;
            if (Message == null || Message.Length == 0) return;
            var s = Message.ToString();
            if (!Tr.HasJa(s)) return;
            var t = Tr.Mixed(s);
            if (t != s) { Message.Clear(); Message.Append(t); }
        }

        // ---------- 名前の組み立て ----------
        // 生成中の深さ（スレッドごと）。0 より大きい間は名前・文を英語のままにする
        [ThreadStatic] public static int Gen;
        static void Gen_Pre() { Gen++; }
        static Exception Gen_Fin(Exception __exception) { if (Gen > 0) Gen--; return __exception; }

        static bool DB_Pre(DescriptionBuilder __instance, ref string __result)
        {
            if (Gen > 0) return true;
            try { __result = Names.Build(__instance); return false; }
            catch (Exception e) { Loader.Log("DB: " + e); return true; }
        }

        static void Art_Post(string Word, ref string __result)
        {
            if (string.IsNullOrEmpty(__result) || Word == null || !Tr.HasJa(Word)) return;
            var a = __result.Trim();
            switch (a)
            {
                case "the": case "The": case "a": case "A": case "an": case "An": case "some": case "Some": __result = ""; return;
                case "your": case "Your": __result = "あなたの"; return;
            }
            if (a.EndsWith("の")) __result = a;
        }
    }
}
