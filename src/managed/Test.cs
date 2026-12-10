// 試験用（QJP_TEST のときだけ入る）: ゲームのフォルダの qudjp_cmd.txt の命令を実行し、結果を qudjp_out.txt に書く
//   fonts            読み込まれた TMP のフォント資産とフォールバック
//   texts [path]     表示中の TMP の文字（位置・フォント）
//   shot PATH        画面を PNG に
//   call TYPE METHOD [args..]   静的メソッドを呼ぶ（文字列引数のみ）
//   untr             訳せなかった文字列の記録を書き出す
#if QJP_TEST
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using TMPro;

namespace CoQJP
{
    public static class Test
    {
        const string CMD = "qudjp_cmd.txt", OUT = "qudjp_out.txt";
        public static System.Collections.Generic.Queue<string> Pending = new System.Collections.Generic.Queue<string>();
        static int wait;

        public static void Tick()
        {
            Inp.Tick();
            if (wait > 0) { wait--; return; }
            if (Inp.Busy) return;
            if (Pending.Count == 0)
            {
                if (!File.Exists(CMD)) return;
                string[] lines;
                try { lines = File.ReadAllLines(CMD); File.Delete(CMD); } catch { return; }
                foreach (var l in lines) Pending.Enqueue(l);
                Pending.Enqueue("#end");
                sb = new StringBuilder();
            }
            while (Pending.Count > 0)
            {
                var line = Pending.Dequeue().Trim();
                if (line == "#end") { sb.AppendLine("#done"); File.WriteAllText(OUT, sb.ToString(), Encoding.UTF8); return; }
                if (line.StartsWith("wait "))
                {
                    wait = int.Parse(line.Substring(5)); return;
                }
                try { Run(line, sb); } catch (Exception e) { sb.AppendLine("ERR " + line + ": " + e); }
            }
        }
        static StringBuilder sb;

        public static string PathOf(Transform t)
        {
            var s = t.name;
            for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
            return s;
        }

        static Type FindType(string n)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(n);
                if (t != null) return t;
            }
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { foreach (var t in a.GetTypes()) if (t.Name == n) return t; } catch { }
            }
            return null;
        }

        static void Run(string line, StringBuilder sb)
        {
            if (line.Length == 0) return;
            var a = line.Split(new[] { ' ' }, 2);
            switch (a[0])
            {
                case "fonts":
                    foreach (var f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                    {
                        sb.AppendLine(string.Format("{0}\tmode {1} chars {2} atlas {3}x{4} src {5} fb [{6}]", f.name, f.atlasPopulationMode,
                            f.characterTable != null ? f.characterTable.Count : -1, f.atlasWidth, f.atlasHeight,
                            f.sourceFontFile ? f.sourceFontFile.name : "-",
                            f.fallbackFontAssetTable == null ? "" : string.Join(",", f.fallbackFontAssetTable.Where(x => x).Select(x => x.name))));
                    }
                    if (TMP_Settings.instance != null && TMP_Settings.fallbackFontAssets != null)
                        sb.AppendLine("global fb: " + string.Join(",", TMP_Settings.fallbackFontAssets.Where(x => x).Select(x => x.name)));
                    foreach (var f in Resources.FindObjectsOfTypeAll<Font>()) sb.AppendLine("Font\t" + f.name + "\t" + f.dynamic);
                    break;
                case "texts":
                    sb.AppendLine("screen " + Screen.width + "x" + Screen.height);
                    foreach (var t in UnityEngine.Object.FindObjectsOfType<TMP_Text>())
                    {
                        if (!t.gameObject.activeInHierarchy || string.IsNullOrEmpty(t.text)) continue;
                        Vector3 p = t.transform.position;
                        var canvas = t.canvas;
                        if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                        {
                            var cam = canvas.worldCamera ?? Camera.main;
                            if (cam) p = cam.WorldToScreenPoint(p);
                        }
                        sb.AppendLine(string.Format("{0},{1}\t{2}\t{3}\t{4}", (int)p.x, (int)(Screen.height - p.y), a.Length > 1 ? PathOf(t.transform) : t.name, t.font ? t.font.name : "-", t.text.Replace("\n", "\\n")));
                    }
                    break;
                case "shot":
                    ScreenCapture.CaptureScreenshot(a[1]);
                    sb.AppendLine("shot " + a[1]);
                    break;
                case "call":
                    {
                        var p = a[1].Split(' ');
                        var t = FindType(p[0]);
                        if (t == null) { sb.AppendLine("no type " + p[0]); break; }
                        var args = p.Skip(2).ToArray();
                        var m = t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                            .FirstOrDefault(x => x.Name == p[1] && x.GetParameters().Length >= args.Length &&
                                x.GetParameters().Skip(args.Length).All(q => q.IsOptional));
                        if (m == null) { sb.AppendLine("no method " + p[1]); break; }
                        var ps = m.GetParameters();
                        var vals = new object[ps.Length];
                        for (int i = 0; i < ps.Length; i++)
                        {
                            if (i < args.Length)
                            {
                                var pt = ps[i].ParameterType;
                                vals[i] = pt == typeof(string) ? args[i].Replace("_", " ") : Convert.ChangeType(args[i], pt);
                            }
                            else vals[i] = ps[i].DefaultValue;
                        }
                        var r = m.Invoke(null, vals);
                        sb.AppendLine("ret " + (r == null ? "null" : r.ToString()));
                        break;
                    }
                case "reload":
                    Tr.Reload();
                    sb.AppendLine("ok " + Tr.D.Count);
                    break;
                case "untr":
                    Tr.DumpMisses();
                    sb.AppendLine("ok");
                    break;
                default:
                    if (!Inp.Run(a[0], a.Length > 1 ? a[1] : "", sb) && !Probe.Run(a[0], a.Length > 1 ? a[1] : "", sb)) sb.AppendLine("unknown " + a[0]);
                    break;
            }
        }
    }
}
#endif
