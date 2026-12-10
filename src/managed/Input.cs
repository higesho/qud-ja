// 試験用（QJP_TEST のときだけ）: Input System にキー入力を直接流し込む（窓を前面に出さずに操作する）
//   key NAME [NAME..]   1 つずつ押して離す（space enter esc up down left right tab a..z 0..9 f1.. など、Key 列挙の名前）
//   hold NAME N         N フレーム押し続ける
//   shiftkey NAME       Shift を押しながら
#if QJP_TEST
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace CoQJP
{
    public static class Inp
    {
        struct Step { public Key[] Keys; public int Frames; }
        static readonly Queue<Step> q = new Queue<Step>();
        static int left;
        static bool down;
        static Step cur;
        static bool setup;

        static readonly Dictionary<string, Key> alias = new Dictionary<string, Key>(StringComparer.OrdinalIgnoreCase)
        {
            {"enter", Key.Enter}, {"esc", Key.Escape}, {"up", Key.UpArrow}, {"down", Key.DownArrow}, {"left", Key.LeftArrow},
            {"right", Key.RightArrow}, {"space", Key.Space}, {"tab", Key.Tab}, {"back", Key.Backspace}, {"pgup", Key.PageUp}, {"pgdn", Key.PageDown},
            {"0", Key.Digit0}, {"1", Key.Digit1}, {"2", Key.Digit2}, {"3", Key.Digit3}, {"4", Key.Digit4}, {"5", Key.Digit5},
            {"6", Key.Digit6}, {"7", Key.Digit7}, {"8", Key.Digit8}, {"9", Key.Digit9}, {"shift", Key.LeftShift}, {"ctrl", Key.LeftCtrl},
            {"np1", Key.Numpad1}, {"np2", Key.Numpad2}, {"np3", Key.Numpad3}, {"np4", Key.Numpad4}, {"np5", Key.Numpad5},
            {"np6", Key.Numpad6}, {"np7", Key.Numpad7}, {"np8", Key.Numpad8}, {"np9", Key.Numpad9},
        };

        public static Key Parse(string n)
        {
            if (alias.TryGetValue(n, out var k)) return k;
            return (Key)Enum.Parse(typeof(Key), n, true);
        }

        public static void Add(string[] names, int frames = 3)
        {
            var ks = new Key[names.Length];
            for (int i = 0; i < names.Length; i++) ks[i] = Parse(names[i]);
            q.Enqueue(new Step { Keys = ks, Frames = frames });
        }

        public static bool Busy => q.Count > 0 || left > 0 || CharFrames > 0;
        public static char Char;
        public static int CharFrames;

        public static void Tick()
        {
            if (!setup)
            {
                setup = true;
                try { InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; } catch { }
            }
            if (CharFrames > 0) CharFrames--;
            var kb = Keyboard.current;
            if (kb == null) return;
            if (left > 0)
            {
                left--;
                if (left == 0 && down)
                {
                    InputSystem.QueueStateEvent(kb, new KeyboardState());
                    down = false;
                    left = 3;   // 離してから次まで少し待つ
                }
                return;
            }
            if (q.Count == 0) return;
            cur = q.Dequeue();
            InputSystem.QueueStateEvent(kb, new KeyboardState(cur.Keys));
            // 文字キーは文字入力（ホットキーの読み取り）も送る
            if (cur.Keys.Length == 1 && cur.Keys[0] >= Key.A && cur.Keys[0] <= Key.Z)
                InputSystem.QueueTextEvent(kb, (char)('a' + (cur.Keys[0] - Key.A)));
            down = true;
            left = cur.Frames;
        }

        public static bool Run(string cmd, string arg, StringBuilder sb)
        {
            switch (cmd)
            {
                case "key":
                    foreach (var k in arg.Split(' ')) if (k.Length > 0) Add(k.Split('+'));
                    sb.AppendLine("queued");
                    return true;
                case "char":
                    if (arg.Length > 0) { Char = arg[0]; CharFrames = 2; }
                    sb.AppendLine("queued");
                    return true;
                case "hold":
                    {
                        var p = arg.Split(' ');
                        Add(p[0].Split('+'), int.Parse(p[1]));
                        sb.AppendLine("queued");
                        return true;
                    }
            }
            return false;
        }
    }
}
#endif
