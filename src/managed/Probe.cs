// 試験用の追加命令（QJP_TEST のときだけ）
//   utexts              UnityEngine.UI.Text の一覧
//   settext SUBSTR TEXT 表示中の TMP で SUBSTR を含むものの文字を TEXT に（試験表示）
//   alltmp              非表示も含む TMP の一覧（名前と文字）
#if QJP_TEST
using System;
using System.Text;
using UnityEngine;
using TMPro;

namespace CoQJP
{
    public static class Probe
    {
        public static bool Run(string cmd, string arg, StringBuilder sb)
        {
            switch (cmd)
            {
                case "utexts":
                    foreach (var t in UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Text>())
                        sb.AppendLine(Test.PathOf(t.transform) + "\t" + (t.font ? t.font.name : "-") + "\t" + t.text.Replace("\n", "\\n"));
                    return true;
                case "alltmp":
                    foreach (var t in Resources.FindObjectsOfTypeAll<TMP_Text>())
                        if (t.gameObject.scene.IsValid())
                            sb.AppendLine((t.gameObject.activeInHierarchy ? "A " : "- ") + Test.PathOf(t.transform) + "\t" + (t.font ? t.font.name : "-") + "\t" + (t.text ?? "").Replace("\n", "\\n"));
                    return true;
                case "settext":
                    {
                        var p = arg.Split(new[] { ' ' }, 2);
                        foreach (var t in UnityEngine.Object.FindObjectsOfType<TMP_Text>())
                            if (t.text != null && t.text.Contains(p[0])) { t.text = p[1]; sb.AppendLine("set " + Test.PathOf(t.transform)); }
                        foreach (var t in UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Text>())
                            if (t.text != null && t.text.Contains(p[0])) { t.text = p[1]; sb.AppendLine("set " + Test.PathOf(t.transform)); }
                        foreach (var sk in UnityEngine.Object.FindObjectsOfType<XRL.UI.UITextSkin>())
                            if (sk.text != null && sk.text.Contains(p[0])) { sk.SetText(p[1]); sb.AppendLine("skin " + Test.PathOf(sk.transform)); }
                        return true;
                    }
                case "hasch":
                    {
                        uint cp = Convert.ToUInt32(arg, 16);
                        foreach (var fa in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                        {
                            bool has = fa.characterLookupTable != null && fa.characterLookupTable.ContainsKey(cp);
                            if (has)
                            {
                                var ch = fa.characterLookupTable[cp];
                                sb.AppendLine(fa.name + " has " + arg + " glyph " + (ch.glyph != null ? ch.glyph.glyphRect.width + "x" + ch.glyph.glyphRect.height + " adv " + ch.glyph.metrics.horizontalAdvance : "null"));
                            }
                        }
                        foreach (var t in UnityEngine.Object.FindObjectsOfType<TMP_Text>())
                            if (t.text != null && t.text.IndexOf((char)cp) >= 0) sb.AppendLine("used in " + Test.PathOf(t.transform) + " font " + (t.font ? t.font.name : "-"));
                        return true;
                    }
                case "tmpinfo":
                    foreach (var t in UnityEngine.Object.FindObjectsOfType<TMP_Text>())
                    {
                        var p = Test.PathOf(t.transform);
                        if (p.IndexOf(arg, StringComparison.Ordinal) < 0) continue;
                        var rt = t.rectTransform.rect;
                        sb.AppendLine(p.Substring(Math.Max(0, p.Length - 60)) + " | rect " + rt.width + "x" + rt.height + " size " + t.fontSize + " auto " + t.enableAutoSizing + " ovf " + t.overflowMode + " wrap " + t.enableWordWrapping
                            + " col " + t.color + " alpha " + t.alpha + " chars " + t.textInfo.characterCount + " lines " + t.textInfo.lineCount + " vis " + t.maxVisibleCharacters + "/" + t.maxVisibleLines
                            + " pref " + t.preferredHeight + " en " + t.enabled + " act " + t.gameObject.activeInHierarchy + " | " + (t.text ?? "").Replace("\n", "\\n"));
                    }
                    return true;
                case "histdump":
                    {
                        // 世界の歴史（出来事の属性、実体の属性・一覧）と日誌の文を、英語<TAB>訳<TAB>出どころ で書き出す
                        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                        var outl = new System.Collections.Generic.List<string>();
                        int n = 0, ok = 0;
                        Action<string, string> add = (src, v) =>
                        {
                            if (string.IsNullOrEmpty(v) || v.IndexOf(' ') < 0 || !seen.Add(v)) return;
                            var ja = Tr.T(v); n++;
                            if (ja != v && !System.Text.RegularExpressions.Regex.IsMatch(ja, "(?<![A-Za-z])[a-z]{2,}")) ok++;
                            outl.Add(v.Replace("\n", "\\n") + "\t" + ja.Replace("\n", "\\n") + "\t" + src);
                        };
                        var h = XRL.The.Game?.sultanHistory;
                        if (h != null)
                        {
                            foreach (var ev in h.events)
                            {
                                if (ev.eventProperties != null) foreach (var kv in ev.eventProperties) add("ev." + kv.Key, kv.Value);
                                if (ev.entityProperties != null) foreach (var kv in ev.entityProperties) add("event." + kv.Key, kv.Value);
                                if (ev.addedListProperties != null) foreach (var kv in ev.addedListProperties) foreach (var v in kv.Value) add("evlist." + kv.Key, v);
                            }
                            foreach (var e in h.entities)
                            {
                                var s = e.GetCurrentSnapshot();
                                foreach (var kv in s.properties) add("ent." + kv.Key, kv.Value);
                                foreach (var kv in s.listProperties) foreach (var v in kv.Value) add("entlist." + kv.Key, v);
                            }
                        }
                        foreach (var note in Qud.API.JournalAPI.NotesByID.Values)
                        {
                            add("note." + note.GetType().Name, note.Text);
                            add("notehist." + note.GetType().Name, note.History);
                        }
                        System.IO.File.WriteAllLines(System.IO.Path.Combine(Loader.Dir, "qudjp_hist.txt"), outl);
                        sb.AppendLine("histdump " + n + " ok " + ok);
                        return true;
                    }
                case "factint":
                    {
                        // 全派閥の関心事の句と、組み立て済みの説明文（訳す前の英語）を書き出す
                        var all = new System.Collections.Generic.SortedSet<string>(StringComparer.Ordinal);
                        foreach (var f in XRL.World.Factions.Loop())
                        {
                            foreach (var i in f.Interests)
                                try { var d = i.GetDescription(f); if (!string.IsNullOrEmpty(d)) all.Add(d); } catch { }
                            all.Add(f.GetFormattedName());
                        }
                        System.IO.File.WriteAllLines(System.IO.Path.Combine(Loader.Dir, "qudjp_factint.txt"), all);
                        sb.AppendLine("factint " + all.Count);
                        return true;
                    }
                case "matinfo":
                    foreach (var fa in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                    {
                        if (arg.Length > 0 && fa.name.IndexOf(arg, StringComparison.Ordinal) < 0 && fa != Fonts.Ja) continue;
                        var mt = fa.material;
                        if (mt == null) { sb.AppendLine(fa.name + " no material"); continue; }
                        var l = new StringBuilder(fa.name + " shader " + mt.shader.name + " kw " + string.Join(",", mt.shaderKeywords));
                        foreach (var pn in new[] { "_FaceDilate", "_WeightNormal", "_WeightBold", "_GradientScale", "_ScaleRatioA", "_ScaleRatioB", "_ScaleRatioC", "_Sharpness", "_OutlineWidth", "_OutlineSoftness", "_FaceSoftness", "_TextureWidth", "_TextureHeight", "_PerspectiveFilter", "_UnderlayDilate" })
                            if (mt.HasProperty(pn)) l.Append(" ").Append(pn).Append("=").Append(mt.GetFloat(pn));
                        l.Append(" atlasPad ").Append(fa.atlasPadding).Append(" pt ").Append(fa.faceInfo.pointSize).Append(" mode ").Append(fa.atlasRenderMode);
                        sb.AppendLine(l.ToString());
                    }
                    // ー を含む表示中の文字の実際のマテリアル
                    foreach (var t in UnityEngine.Object.FindObjectsOfType<TMP_Text>())
                    {
                        if (t.text == null || t.text.IndexOf('ー') < 0) continue;
                        var ms = t.fontSharedMaterials;
                        var l = new StringBuilder("USE " + Test.PathOf(t.transform) + " size " + t.fontSize + " mats:");
                        foreach (var mt in ms) if (mt) { l.Append(" [").Append(mt.name); foreach (var pn in new[] { "_FaceDilate", "_GradientScale", "_ScaleRatioA", "_Sharpness", "_OutlineWidth" }) if (mt.HasProperty(pn)) l.Append(" ").Append(pn).Append("=").Append(mt.GetFloat(pn)); l.Append("]"); }
                        sb.AppendLine(l.ToString());
                    }
                    return true;
                case "tr":
                    arg = arg.Replace("\\n", "\n");
                    sb.AppendLine("T: " + Tr.T(arg).Replace("\n", "\\n"));
                    sb.AppendLine("N: " + Tr.Name(arg).Replace("\n", "\\n"));
                    return true;
                case "wish":
                    {
                        var w = arg;
                        GameManager.Instance.gameQueue.queueTask(() => { try { XRL.World.Capabilities.Wishing.HandleWish(XRL.The.Player, w); } catch (Exception e) { Loader.Log("wish: " + e); } });
                        sb.AppendLine("wish " + w);
                        return true;
                    }
                case "float":
                    {
                        var w = arg;
                        GameManager.Instance.gameQueue.queueTask(() => { try { CombatJuice.floatingText(XRL.The.Player, w, UnityEngine.Color.yellow, 6f, 24f, 1f, true); } catch (Exception e) { Loader.Log("float: " + e); } });
                        sb.AppendLine("float " + w);
                        return true;
                    }
                case "particle":
                    {
                        var w = arg;
                        GameManager.Instance.gameQueue.queueTask(() => { try { XRL.The.Player.ParticleText("{{W|" + w + "}}", 0.4f, -0.2f, ' ', true); } catch (Exception e) { Loader.Log("particle: " + e); } });
                        sb.AppendLine("particle " + w);
                        return true;
                    }
                case "trade":
                    {
                        XRL.World.GameObject who = null;
                        foreach (var o in XRL.The.Player.CurrentZone.GetObjectsWithPart("ConversationScript"))
                            if (o.Blueprint == arg || o.GetPart<XRL.World.Parts.ConversationScript>().ConversationID == arg) { who = o; break; }
                        if (who == null) { sb.AppendLine("no trader " + arg); return true; }
                        GameManager.Instance.gameQueue.queueTask(() => { try { XRL.UI.TradeUI.ShowTradeScreen(who); } catch (Exception e) { Loader.Log("trade: " + e); } });
                        sb.AppendLine("trading " + who.Blueprint);
                        return true;
                    }
                case "lookat":
                    {
                        // 周りの物か持ち物で、設計図名か名前に arg を含む最初のものを「調べる」
                        XRL.World.GameObject who = null;
                        foreach (var o in XRL.The.Player.CurrentZone.GetObjects())
                            if (o.Blueprint == arg) { who = o; break; }
                        if (who == null)
                            foreach (var o in XRL.The.Player.GetInventoryAndEquipment())
                                if (o.Blueprint == arg || (o.DisplayNameOnlyStripped ?? "").Contains(arg)) { who = o; break; }
                        if (who == null) { sb.AppendLine("no object " + arg); return true; }
                        var w = who;
                        GameManager.Instance.gameQueue.queueTask(() => { try { XRL.World.InventoryActionEvent.Check(w, XRL.The.Player, w, "Look"); } catch (Exception e) { Loader.Log("lookat: " + e); } });
                        sb.AppendLine("looking " + who.Blueprint);
                        return true;
                    }
                case "talkers":
                    foreach (var o in XRL.The.Player.CurrentZone.GetObjectsWithPart("ConversationScript"))
                        sb.AppendLine(o.Blueprint + "\t" + o.DisplayNameOnlyStripped + "\t" + o.GetPart<XRL.World.Parts.ConversationScript>().ConversationID);
                    return true;
                case "talk":
                    {
                        XRL.World.GameObject who = null;
                        foreach (var o in XRL.The.Player.CurrentZone.GetObjectsWithPart("ConversationScript"))
                            if (o.Blueprint == arg || o.GetPart<XRL.World.Parts.ConversationScript>().ConversationID == arg) { who = o; break; }
                        if (who == null) { sb.AppendLine("no talker " + arg); return true; }
                        var cs = who.GetPart<XRL.World.Parts.ConversationScript>();
                        GameManager.Instance.gameQueue.queueTask(() => { try { XRL.UI.ConversationUI.HaveConversation(cs.ConversationID, who, XRL.The.Player); } catch (Exception e) { Loader.Log("talk: " + e); } });
                        sb.AppendLine("talking " + who.Blueprint);
                        return true;
                    }
                case "cjkin":
                    foreach (var fa in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                    {
                        if (fa.characterLookupTable == null) continue;
                        var l = new StringBuilder();
                        foreach (var kv in fa.characterLookupTable) if (kv.Key >= 0x2000) l.Append(((int)kv.Key).ToString("X4")).Append(' ');
                        sb.AppendLine(fa.name + ": " + l);
                    }
                    return true;
                case "harvest":
                    Harvest(arg, sb);
                    return true;
            }
            return false;
        }

        // 実行時に作られる文を一通り作らせて、未訳を miss に記録させる
        //   harvest muts / harvest effects / harvest objs START COUNT
        static void Harvest(string arg, StringBuilder sb)
        {
            var a = arg.Split(' ');
            int n = 0, err = 0;
            if (a[0] == "muts")
            {
                foreach (var e in XRL.MutationFactory.AllMutationEntries())
                {
                    try
                    {
                        Tr.T(e.GetDisplayName());
                        var m = e.CreateInstance();
                        if (m == null) continue;
                        try { Tr.T(m.GetDescription()); } catch { err++; }
                        for (int l = 1; l <= 10; l++) { try { Tr.T(m.GetLevelText(l)); n++; } catch { err++; } }
                    }
                    catch { err++; }
                }
            }
            else if (a[0] == "effects")
            {
                var bt = typeof(XRL.World.Effect);
                foreach (var t in bt.Assembly.GetTypes())
                {
                    if (t.IsAbstract || !bt.IsAssignableFrom(t) || t.GetConstructor(Type.EmptyTypes) == null) continue;
                    try
                    {
                        var e = (XRL.World.Effect)Activator.CreateInstance(t);
                        try { var d = e.GetDescription(); if (d != null) Tr.T(d); n++; } catch { err++; }
                        try { var d = e.GetDetails(); if (d != null) Tr.T(d); } catch { err++; }
                    }
                    catch { err++; }
                }
            }
            else if (a[0] == "objs")
            {
                int st = a.Length > 1 ? int.Parse(a[1]) : 0, cnt = a.Length > 2 ? int.Parse(a[2]) : 300;
                var list = XRL.World.GameObjectFactory.Factory.BlueprintList;
                for (int i = st; i < Math.Min(list.Count, st + cnt); i++)
                {
                    var bp = list[i];
                    if (bp.Name.StartsWith("Base") || bp.HasTag("BaseObject")) continue;
                    XRL.World.GameObject o = null;
                    try
                    {
                        o = XRL.World.GameObject.Create(bp.Name);
                        if (o == null) continue;
                        Tr.T(o.DisplayName);
                        var d = o.GetPart<XRL.World.Parts.Description>();
                        if (d != null) Tr.T(d.GetLongDescription());
                        n++;
                    }
                    catch { err++; }
                    try { o?.Obliterate(); } catch { }
                }
                sb.AppendLine("total " + list.Count);
            }
            sb.AppendLine("harvest " + a[0] + " " + n + " err " + err);
        }
    }
}
#endif
