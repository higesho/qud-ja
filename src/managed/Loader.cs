// Caves of Qud 日本語化: version.dll から読み込まれる C# の部分。
// 訳文はゲームのフォルダの CavesOfQud_JP\ 以下（UTF-8 のテキスト）。version.dll と一緒に消せば英語に戻る。
using System;
using System.IO;
using UnityEngine;
using HarmonyLib;

namespace CoQJP
{
    public static class Loader
    {
        public static string Dir;
        public static int Frame;
        public static Harmony H;

        public static void Log(string s)
        {
#if QJP_TEST
            try { File.AppendAllText(Path.Combine(Dir ?? ".", "qudjp_cs.txt"), "[" + Frame + "] " + s + "\n"); } catch { }
#endif
        }

        public static void Init()
        {
            Dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "CavesOfQud_JP");
            Log("init " + Dir);
            try { Tr.Load(); } catch (Exception e) { Log("Tr.Load: " + e); }
            H = new Harmony("higesho.coqjp");
            try { Patches.Apply(H); } catch (Exception e) { Log("Patches: " + e); }
            var go = new GameObject("CoQJP");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<Runner>();
#if QJP_TEST
            Application.runInBackground = true;
#endif
        }
    }

    public class Runner : MonoBehaviour
    {
#if QJP_TEST
        // ゲーム開始時のオプション適用で runInBackground が false に戻され、裏で止まるのを防ぐ（試験版のみ）
        void LateUpdate() { if (!Application.runInBackground) Application.runInBackground = true; }
#endif
        void Update()
        {
#if QJP_TEST
            if (!Application.runInBackground) Application.runInBackground = true;
#endif
            Loader.Frame++;
            try { Fonts.Tick(); } catch (Exception e) { Loader.Log("Fonts.Tick: " + e); }
#if QJP_TEST
            try { Test.Tick(); } catch (Exception e) { Loader.Log("Test.Tick: " + e); }
#endif
        }
    }
}
