// 日本語の字形: ゲームに入っている Source Han Mono（Resources の Font、OFL）から TMP の動的フォント資産を作り、
// すべての TMP フォント資産のフォールバックの先頭に足す。配布物にフォントは入れない。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using TMPro;

namespace CoQJP
{
    public static class Fonts
    {
        public static TMP_FontAsset Ja;
        static Font src;
        static int lastCount = -1;
        static int next;

        static void Make()
        {
            if (src == null)
            {
                foreach (var f in Resources.LoadAll<Font>(""))
                    if (f && f.name == "SourceHanMono") { src = f; break; }
                if (src == null) { Loader.Log("SourceHanMono not found"); src = Font.CreateDynamicFontFromOSFont("BIZ UDGothic", 32); }
            }
            Ja = TMP_FontAsset.CreateFontAsset(src, 80, 8, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            Ja.name = "CoQJP SourceHanMono SDF";
            Thicken(Ja.material);
            Ja.hideFlags = HideFlags.DontUnloadUnusedAsset;
            UnityEngine.Object.DontDestroyOnLoad(Ja);
            Loader.Log("JP font made from " + src.name);
        }

        // マップ上に浮かぶ文字（叫び声など、CombatJuice の旧 TextMesh）。日本語のときだけ Source Han Mono に替える
        static readonly Dictionary<int, Font> origFont = new Dictionary<int, Font>();
        static readonly Dictionary<int, FontStyle> origStyle = new Dictionary<int, FontStyle>();
        static readonly Dictionary<int, Material> origMat = new Dictionary<int, Material>();
        static readonly Dictionary<Material, Material> jaMat = new Dictionary<Material, Material>();
        public static void JuiceText_Pre(ref string text)
        {
            if (!string.IsNullOrEmpty(text)) text = Tr.T(text);
        }
        public static void JuiceText_Post()
        {
            try
            {
                // 取り出したばかりの部品はプールの名前で見つからないことがあるので、全 TextMesh を見る
                foreach (var tm in UnityEngine.Object.FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
                {
                    if (tm == null || tm.text == null) continue;
                    int id = tm.GetInstanceID();
                    var r = tm.GetComponent<MeshRenderer>();
                    if (Wrap.HasWide(tm.text))
                    {
                        if (src == null) continue;
                        if (!origFont.ContainsKey(id)) { origFont[id] = tm.font; origMat[id] = r != null ? r.sharedMaterial : null; }
                        if (tm.font != src) tm.font = src;
                        if (!origStyle.ContainsKey(id)) origStyle[id] = tm.fontStyle;
                        tm.fontStyle = FontStyle.Bold;
                        if (r == null) continue;
                        // 元のシェーダー（色・太さ）のまま、字形の絵だけを日本語フォントのものにする
                        var om = origMat[id];
                        if (om == null) { r.sharedMaterial = src.material; continue; }
                        if (!jaMat.TryGetValue(om, out var jm) || jm == null) { jm = new Material(om); jm.name = om.name + " JP"; jaMat[om] = jm; }
                        jm.mainTexture = src.material.mainTexture;
                        r.sharedMaterial = jm;
                    }
                    else if (origFont.TryGetValue(id, out var of) && tm.font != of)
                    {
                        tm.font = of;
                        if (origStyle.TryGetValue(id, out var os)) tm.fontStyle = os;
                        if (r != null && origMat.TryGetValue(id, out var om) && om != null) r.sharedMaterial = om;
                    }
                }
            }
            catch (Exception e) { Loader.Log("juice font: " + e.Message); }
        }

        static bool metricsSet;
        const float Dilate = 0.3f;

        // 小さい表示で細い単独の横線（「ー」「一」）が薄まって消えるので、日本語字形の線を太らせる
        public static void Thicken(Material m)
        {
            if (m != null && m.HasProperty("_FaceDilate") && m.GetFloat("_FaceDilate") < Dilate) m.SetFloat("_FaceDilate", Dilate);
        }

        // ほかのフォントの代替として使うときの複製マテリアルにも同じ太さを付ける
        public static void Fallback_Post(Material __result)
        {
            try
            {
                if (Ja == null || __result == null || !__result.HasProperty("_MainTex")) return;
                var tex = __result.GetTexture("_MainTex");
                if (tex == null) return;
                foreach (var t in Ja.atlasTextures) if (t == tex) { Thicken(__result); return; }
            }
            catch { }
        }

        public static void Apply(HarmonyLib.Harmony h)
        {
            try
            {
                var mm = HarmonyLib.AccessTools.TypeByName("TMPro.TMP_MaterialManager");
                var post = new HarmonyLib.HarmonyMethod(typeof(Fonts).GetMethod(nameof(Fallback_Post)));
                foreach (var m in HarmonyLib.AccessTools.GetDeclaredMethods(mm))
                    if (m.Name == "GetFallbackMaterial" && m.ReturnType == typeof(Material)) h.Patch(m, postfix: post);
            }
            catch (Exception e) { Loader.Log("fallback patch: " + e.Message); }
            try
            {
                var cj = HarmonyLib.AccessTools.TypeByName("CombatJuice");
                var m = HarmonyLib.AccessTools.Method(cj, "_text");
                if (m != null)
                    h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(Fonts).GetMethod(nameof(JuiceText_Pre))),
                               postfix: new HarmonyLib.HarmonyMethod(typeof(Fonts).GetMethod(nameof(JuiceText_Post))));
            }
            catch (Exception e) { Loader.Log("juice patch: " + e.Message); }
            // 順番待ちを通る表示（叫び声）は start() の中で _text が展開されることがあるので、作るときに訳し、start の後で字体を直す
            try
            {
                var et = HarmonyLib.AccessTools.TypeByName("CombatJuiceEntryText");
                foreach (var c in HarmonyLib.AccessTools.GetDeclaredConstructors(et))
                    if (c.GetParameters().Any(p => p.Name == "text"))
                        h.Patch(c, prefix: new HarmonyLib.HarmonyMethod(typeof(Fonts).GetMethod(nameof(JuiceText_Pre))));
                var st = HarmonyLib.AccessTools.Method(et, "start");
                if (st != null) h.Patch(st, postfix: new HarmonyLib.HarmonyMethod(typeof(Fonts).GetMethod(nameof(JuiceText_Post))));
            }
            catch (Exception e) { Loader.Log("juice entry patch: " + e.Message); }
        }

        // 行の高さ・上下の線を英字フォント（Source Code Pro）と同じ比率にする。
        // 日本語の方が行が高いと、1 行ぶんの高さしかない欄（持ち物の品名など）で行ごと消える。
        static void Match(TMP_FontAsset r)
        {
            try
            {
                var a = r.faceInfo; var fi = Ja.faceInfo;
                if (a.pointSize <= 0) return;
                float k = fi.pointSize / a.pointSize;
                Loader.Log("JP face before: asc " + fi.ascentLine + " desc " + fi.descentLine + " lh " + fi.lineHeight + " / ref asc " + a.ascentLine + " desc " + a.descentLine + " lh " + a.lineHeight + " pt " + a.pointSize);
                fi.ascentLine = a.ascentLine * k;
                fi.descentLine = a.descentLine * k;
                fi.lineHeight = a.lineHeight * k;
                Ja.faceInfo = fi;
                metricsSet = true;
            }
            catch (Exception e) { Loader.Log("font metrics: " + e.Message); }
        }

        public static void Tick()
        {
            if (Loader.Frame < next) return;
            next = Loader.Frame + 30;
            if (Ja == null) Make();
            if (Ja == null) return;
            var all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (all.Length == lastCount) return;
            lastCount = all.Length;
            if (!metricsSet)
                foreach (var f in all)
                    if (f && f.name == "SourceCodePro-Regular SDF") { Match(f); break; }
            foreach (var f in all)
            {
                if (f == Ja) continue;
                if (f.fallbackFontAssetTable == null) f.fallbackFontAssetTable = new List<TMP_FontAsset>();
                if (!f.fallbackFontAssetTable.Contains(Ja)) f.fallbackFontAssetTable.Add(Ja);
            }
            var g = TMP_Settings.fallbackFontAssets;
            if (g != null && !g.Contains(Ja)) g.Add(Ja);
        }
    }
}
