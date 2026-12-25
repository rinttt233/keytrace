using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Keytrace
{
    public class Recorder
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const int WM_QUIT = 0x0012;
        private const int WM_APP = 0x8000;
        private const int WM_REHOOK = WM_APP + 10;
        private const int WM_FLUSH = WM_APP + 11;
        private const int THREAD_PRIORITY_TIME_CRITICAL = 15;
        private static readonly IntPtr InjectTag = (IntPtr)0x4B545200;

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public INPUTUNION U;
        }

        [DllImport("user32.dll")]
        private static extern uint SendInput(uint nInputs, ref INPUT pInputs, int cbSize);
        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
        [DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref MSG lpMsg);
        [DllImport("user32.dll")]
        private static extern IntPtr DispatchMessage(ref MSG lpMsg);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetThreadPriority(IntPtr hThread, int nPriority);

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        private class Press
        {
            public DateTime Wall;
            public double Down;
            public double Last;
        }

        private Store store;
        private readonly object storeGate = new object();
        private readonly object gate = new object();
        private readonly Dictionary<int, Press> pressed = new Dictionary<int, Press>();
        private readonly Dictionary<Key, Stat> pending = new Dictionary<Key, Stat>();
        private class HeldCombo
        {
            public KeyCombo Target;
            public List<int> Lifted = new List<int>();
        }

        private volatile List<MappingRule> keyMap = new List<MappingRule>();
        private readonly HashSet<int> physicalDown = new HashSet<int>();
        private readonly Dictionary<int, HeldCombo> comboHeld = new Dictionary<int, HeldCombo>();
        private readonly Dictionary<int, int> targetRefs = new Dictionary<int, int>();
        private readonly HashSet<int> swallowUps = new HashSet<int>();
        private bool captureActive;
        private readonly HashSet<int> captureDown = new HashSet<int>();
        private Action<KeyCombo> captureCallback;
        private volatile bool numpadArrows = true;
        private readonly object mapGate = new object();
        private readonly ManualResetEvent flushEvent = new ManualResetEvent(false);
        private readonly ManualResetEvent ready = new ManualResetEvent(false);
        private readonly HookProc proc;

        private Thread hookThread;
        private Thread flushThread;
        private IntPtr hook;
        private uint hookTid;
        private volatile bool stop;
        public volatile bool Ok;
        public volatile string Error;
        public long TotalPresses;
        public double TotalHoldMs;

        public Recorder(Store store)
        {
            this.store = store;
            proc = new HookProc(OnHook);
        }

        public void Start()
        {
            flushThread = new Thread(FlushLoop);
            flushThread.IsBackground = true;
            flushThread.Name = "keytrace-flush";
            flushThread.Start();

            hookThread = new Thread(HookLoop);
            hookThread.IsBackground = true;
            hookThread.Name = "keytrace-hook";
            hookThread.Start();

            ready.WaitOne(3000);
        }

        private void HookLoop()
        {
            try
            {
                hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
                if (hook == IntPtr.Zero)
                {
                    Error = "SetWindowsHookEx failed: " + Marshal.GetLastWin32Error();
                    ready.Set();
                    return;
                }
                hookTid = GetCurrentThreadId();
                SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_TIME_CRITICAL);
                Ok = true;
                ready.Set();

                MSG msg;
                while (true)
                {
                    int ret = GetMessage(out msg, IntPtr.Zero, 0, 0);
                    if (ret == 0) break;
                    if (ret == -1) break;
                    if (msg.message == WM_REHOOK) { Reinstall(); continue; }
                    if (msg.message == WM_FLUSH) { flushEvent.Set(); continue; }
                    TranslateMessage(ref msg);
                    DispatchMessage(ref msg);
                }
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                ready.Set();
            }
            finally
            {
                if (hook != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(hook);
                    hook = IntPtr.Zero;
                }
            }
        }

        private void Reinstall()
        {
            try
            {
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
                hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
                Ok = hook != IntPtr.Zero;
                if (!Ok) Error = "rehook failed";
            }
            catch (Exception ex) { Error = ex.Message; }
        }

        private IntPtr OnHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                KBDLLHOOKSTRUCT kb = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                bool numpadPhysical = IsNumpadDirection((int)kb.scanCode, (kb.flags & 0x01) != 0);
                int vk = KeyCombo.NormalizeNumpadEvent((int)kb.vkCode, (int)kb.scanCode, (kb.flags & 0x01) != 0);
                int msg = (int)wParam;
                bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                bool injected = (kb.flags & 0x10) != 0;
                bool ownsInject = injected && kb.dwExtraInfo == InjectTag;

                bool handled = false;
                bool suppressRecord = false;
                Action<KeyCombo> callback = null;
                KeyCombo captured = null;
                if (!ownsInject && (down || up))
                {
                    lock (mapGate)
                    {
                        handled = HandleInputLocked(vk, down, up, numpadPhysical, out suppressRecord, ref callback, ref captured);
                    }
                    if (callback != null)
                    {
                        try { callback(captured); } catch { }
                    }
                }

                if (!ownsInject && !suppressRecord)
                {
                    double now = (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
                    if (down)
                    {
                        Press p;
                        if (pressed.TryGetValue(vk, out p))
                        {
                            if (now - p.Last > 2.0) pressed[vk] = NewPress(now);
                            else p.Last = now;
                        }
                        else pressed[vk] = NewPress(now);
                    }
                    else if (up)
                    {
                        Press p;
                        if (pressed.TryGetValue(vk, out p))
                        {
                            pressed.Remove(vk);
                            double hold = (now - p.Down) * 1000.0;
                            if (hold < 0) hold = 0;
                            if (hold > 60000) hold = 60000;
                            AddPress(p.Wall, vk, hold);
                        }
                    }
                }

                if (handled) return (IntPtr)1;
            }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        private static bool IsNumpadNavVk(int vk)
        {
            switch (vk)
            {
                case 0x24: case 0x26: case 0x21: case 0x25: case 0x0C:
                case 0x27: case 0x23: case 0x28: case 0x22:
                    return true;
            }
            return false;
        }

        private static bool IsNumpadDirection(int scan, bool extended)
        {
            if (extended) return false;
            switch (scan)
            {
                case 0x47: case 0x48: case 0x49: case 0x4B: case 0x4C:
                case 0x4D: case 0x4F: case 0x50: case 0x51:
                    return true;
            }
            return false;
        }

        private bool HandleInputLocked(int vk, bool down, bool up, bool numpadPhysical, out bool suppressRecord,
            ref Action<KeyCombo> callback, ref KeyCombo captured)
        {
            suppressRecord = false;
            if (captureActive)
            {
                suppressRecord = true;
                if (down)
                {
                    if (vk == 0x1B)
                    {
                        callback = captureCallback;
                        captured = null;
                        captureCallback = null;
                        captureActive = false;
                        foreach (int k in captureDown) swallowUps.Add(k);
                        swallowUps.Add(vk);
                        captureDown.Clear();
                        return true;
                    }
                    if (captureDown.Contains(vk)) return true;
                    captureDown.Add(vk);
                    if (!KeyCombo.IsModifier(vk))
                    {
                        KeyCombo c = new KeyCombo(captureDown);
                        foreach (int k in captureDown) swallowUps.Add(k);
                        callback = captureCallback;
                        captured = c;
                        captureCallback = null;
                        captureActive = false;
                        captureDown.Clear();
                    }
                    return true;
                }
                if (up)
                {
                    if (!captureDown.Contains(vk)) return true;
                    if (KeyCombo.IsModifier(vk))
                    {
                        KeyCombo c = new KeyCombo(captureDown);
                        foreach (int k in captureDown) swallowUps.Add(k);
                        callback = captureCallback;
                        captured = c;
                        captureCallback = null;
                        captureActive = false;
                        captureDown.Clear();
                    }
                    else
                    {
                        captureDown.Remove(vk);
                    }
                    return true;
                }
                return true;
            }

            if (swallowUps.Contains(vk))
            {
                if (up) swallowUps.Remove(vk);
                suppressRecord = true;
                return true;
            }
            if (down) physicalDown.Add(vk);
            else if (up) physicalDown.Remove(vk);

            if (down)
            {
                if (comboHeld.ContainsKey(vk)) return true;
                List<MappingRule> map = keyMap;
                // 先找修饰键完全匹配的规则，再允许规则未写出的多余修饰键（如按住 Shift 时的映射键）。
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < map.Count; i++)
                    {
                        MappingRule r = map[i];
                        KeyCombo src = r.Source;
                        int main = src.MainKey;
                        int curMask = CurrentModifierMaskLocked();
                        int needMask = src.ModifierMask;
                        bool modMatch = pass == 0 ? curMask == needMask : (curMask & needMask) == needMask;
                        if (!modMatch) continue;
                        if (main != 0)
                        {
                            if (vk != main) continue;
                        }
                        else
                        {
                            if (!KeyCombo.IsModifier(vk)) continue;
                        }
                        if (!AllComboKeysHeldLocked(src)) continue;
                        comboHeld[vk] = HoldTargetLocked(r.Target, needMask, vk);
                        return true;
                    }
                }
                // 小键盘方向兼容：没有自定义规则的小键盘方向键，也按方向输出，避免 Shift 反转 NumLock 后变成数字键。
                if (numpadArrows && numpadPhysical && IsNumpadNavVk(vk))
                {
                    comboHeld[vk] = HoldTargetLocked(new KeyCombo(new int[] { vk }), 0, vk);
                    return true;
                }
                return false;
            }
            if (up)
            {
                HeldCombo held;
                if (comboHeld.TryGetValue(vk, out held))
                {
                    comboHeld.Remove(vk);
                    ReleaseTargetLocked(held);
                    return true;
                }
                return false;
            }
            return false;
        }

        private int CurrentModifierMaskLocked()
        {
            int mask = 0;
            foreach (int k in physicalDown)
            {
                int r = KeyCombo.ModifierRank(k);
                if (r >= 0) mask |= (1 << r);
            }
            return mask;
        }

        private bool AllComboKeysHeldLocked(KeyCombo c)
        {
            int mask = CurrentModifierMaskLocked();
            for (int i = 0; i < c.Keys.Count; i++)
            {
                int k = c.Keys[i];
                int r = KeyCombo.ModifierRank(k);
                if (r >= 0)
                {
                    if ((mask & (1 << r)) == 0) return false;
                }
                else if (!physicalDown.Contains(k)) return false;
            }
            return true;
        }

        private HeldCombo HoldTargetLocked(KeyCombo target, int sourceModMask, int triggerVk)
        {
            HeldCombo hc = new HeldCombo();
            hc.Target = target.Clone();
            if (sourceModMask != 0)
            {
                foreach (int k in physicalDown)
                {
                    int r = KeyCombo.ModifierRank(k);
                    if (r >= 0 && (sourceModMask & (1 << r)) != 0)
                    {
                        if (k == triggerVk) continue;
                        SendKey(k, true);
                        hc.Lifted.Add(k);
                    }
                }
            }
            for (int i = 0; i < target.Keys.Count; i++)
            {
                // 多个物理键映射到同一个目标键时用引用计数，先松开的那个不能把仍被另一个源需要的目标键提前松开。
                int n;
                targetRefs.TryGetValue(target.Keys[i], out n);
                targetRefs[target.Keys[i]] = n + 1;
                if (n == 0) SendKey(target.Keys[i], false);
            }
            return hc;
        }

        private void ReleaseTargetLocked(HeldCombo hc)
        {
            if (hc == null) return;
            for (int i = hc.Target.Keys.Count - 1; i >= 0; i--)
            {
                int k = hc.Target.Keys[i];
                int n;
                if (targetRefs.TryGetValue(k, out n))
                {
                    n--;
                    if (n > 0) { targetRefs[k] = n; continue; }
                    targetRefs.Remove(k);
                }
                if (!physicalDown.Contains(k)) SendKey(k, true);
            }
            for (int i = 0; i < hc.Lifted.Count; i++)
                if (physicalDown.Contains(hc.Lifted[i])) SendKey(hc.Lifted[i], false);
        }

        private void ReleaseAllHeldLocked()
        {
            foreach (KeyValuePair<int, HeldCombo> kv in comboHeld) ReleaseTargetLocked(kv.Value);
            comboHeld.Clear();
            foreach (int k in targetRefs.Keys)
                if (!physicalDown.Contains(k)) SendKey(k, true);
            targetRefs.Clear();
        }

        /// <summary>切换当前生效的映射；释放已按住的映射目标，避免卡键。</summary>
        public void SetMapping(List<MappingRule> map, bool numpadArrowsEnabled)
        {
            lock (mapGate)
            {
                ReleaseAllHeldLocked();
                numpadArrows = numpadArrowsEnabled;
                List<MappingRule> list = new List<MappingRule>();
                if (map != null)
                {
                    for (int i = 0; i < map.Count; i++) list.Add(map[i].Clone());
                }
                keyMap = list;
            }
        }

        /// <summary>进入按键监听：期间吞掉按键，完成（或 Esc 取消）后回调；取消时参数为 null。</summary>
        public void StartCapture(Action<KeyCombo> callback)
        {
            lock (mapGate)
            {
                captureActive = true;
                captureDown.Clear();
                captureCallback = callback;
            }
        }

        public void CancelCapture()
        {
            lock (mapGate)
            {
                if (!captureActive) return;
                foreach (int k in captureDown) swallowUps.Add(k);
                captureDown.Clear();
                captureCallback = null;
                captureActive = false;
            }
        }

        private static bool IsExtendedKey(int vk)
        {
            if (vk >= 0x21 && vk <= 0x28) return true;
            if (vk == 0x2D || vk == 0x2E || vk == 0x24 || vk == 0x23 || vk == 0x22) return true;
            if (vk == 0x5B || vk == 0x5C || vk == 0x5D) return true;
            if (vk == 0x90 || vk == 0xA3 || vk == 0xA5 || vk == 0x6F) return true;
            return false;
        }

        private static void SendKey(int vk, bool up)
        {
            if (vk <= 0) return;
            try
            {
                uint scan = MapVirtualKey((uint)vk, 0);
                uint flags = up ? 2u : 0u;
                if (IsExtendedKey(vk)) flags |= 1u;
                INPUT input = new INPUT();
                input.type = 1;
                input.U.ki.wVk = (ushort)vk;
                input.U.ki.wScan = (ushort)scan;
                input.U.ki.dwFlags = flags;
                input.U.ki.time = 0;
                input.U.ki.dwExtraInfo = InjectTag;
                SendInput(1, ref input, Marshal.SizeOf(typeof(INPUT)));
            }
            catch { }
        }

        private Press NewPress(double now)
        {
            Press p = new Press();
            p.Wall = DateTime.Now;
            p.Down = now;
            p.Last = now;
            return p;
        }

        private void AddPress(DateTime wall, int vk, double holdMs)
        {
            long hour = EpochHour(wall);
            Key k = new Key(hour, vk);
            lock (gate)
            {
                Stat st;
                if (!pending.TryGetValue(k, out st)) { st = new Stat(); pending[k] = st; }
                st.Count++;
                st.HoldMs += holdMs;
                TotalPresses++;
                TotalHoldMs += holdMs;
            }
        }

        private static long EpochHour(DateTime local)
        {
            DateTime utc = local.ToUniversalTime();
            long sec = (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            return sec / 3600 * 3600;
        }

        // ---------------------------------------------------------- 落库

        private void FlushLoop()
        {
            while (true)
            {
                flushEvent.WaitOne(10000);
                if (stop) break;
                FlushPending();
                flushEvent.Reset();
            }
            FlushPending();
        }

        public void FlushPending()
        {
            lock (storeGate)
            {
                FlushLocked();
            }
        }

        private void FlushLocked()
        {
            List<KeyValuePair<Key, Stat>> rows = null;
            lock (gate)
            {
                if (pending.Count > 0)
                {
                    rows = new List<KeyValuePair<Key, Stat>>(pending.Count);
                    foreach (KeyValuePair<Key, Stat> kv in pending)
                    {
                        Stat copy = new Stat();
                        copy.Count = kv.Value.Count;
                        copy.HoldMs = kv.Value.HoldMs;
                        rows.Add(new KeyValuePair<Key, Stat>(kv.Key, copy));
                    }
                    pending.Clear();
                }
            }
            if (rows != null) store.Append(rows);
        }

        /// <summary>切换记录目标。先把待写数据落到旧存储，再切换到新存储。</summary>
        public void SwitchStore(Store next)
        {
            if (next == null) return;
            lock (storeGate)
            {
                FlushLocked();
                store = next;
            }
        }

        public void RequestFlush() { flushEvent.Set(); }

        public void RequestRehook()
        {
            if (hookTid != 0) PostThreadMessage(hookTid, WM_REHOOK, IntPtr.Zero, IntPtr.Zero);
        }

        public void Stop()
        {
            stop = true;
            flushEvent.Set();
            if (hookTid != 0) PostThreadMessage(hookTid, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            try { if (hookThread != null) hookThread.Join(2000); } catch { }
            try { if (flushThread != null) flushThread.Join(3000); } catch { }
            lock (mapGate)
            {
                captureActive = false;
                captureCallback = null;
                captureDown.Clear();
                keyMap = new List<MappingRule>();
                ReleaseAllHeldLocked();
                swallowUps.Clear();
                physicalDown.Clear();
            }
            FlushPending();
            Ok = false;
        }
    }
}
