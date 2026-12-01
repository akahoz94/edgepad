using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace EdgePad
{
    /// <summary>
    /// 屏幕亮度调节（后台线程合并写入，不阻塞 125Hz HID 报文线程）。
    /// 优先走 DDC/CI（dxva2.dll，支持外接显示器及部分内置屏），失败时回退到 WMI（WmiMonitorBrightnessMethods，笔记本内置屏）。
    /// </summary>
    public static class Brightness
    {
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int StepPercent = 5;
        private const long CacheTtlMs = 2000;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PHYSICAL_MONITOR
        {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(Native.POINT pt, uint dwFlags);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, PHYSICAL_MONITOR[] pPhysicalMonitorArray);

        private static readonly object Gate = new object();
        private static Thread _worker;
        private static bool _run;
        private static int _pendingSteps;
        private static Action<int, bool> _pendingCallback;
        private static volatile bool _inFlight;

        private static int _cachedPercent = -1;
        private static uint _cachedMin = 0, _cachedMax = 100;
        private static int _cachedBackend;   // 0=none, 1=DDC, 2=WMI
        private static long _cachedAtMs;
        private static IntPtr _cachedHMon;

        public static event Action<int, bool> Changed;

        /// <summary>异步调节亮度：steps 为正变亮、为负变暗（每档 StepPercent%）。多次连续触发自动合并。</summary>
        public static void Adjust(int steps, Action<int, bool> onDone = null)
        {
            if (steps == 0) return;
            lock (Gate)
            {
                EnsureWorker();
                _pendingSteps += steps;
                if (onDone != null) _pendingCallback = onDone;
                Monitor.Pulse(Gate);
            }
        }

        /// <summary>同步读取当前屏幕亮度（0~100），供测试或初始化使用。</summary>
        public static bool TryGet(out int percent, out string backend)
        {
            IntPtr hMon = GetTargetMonitor();
            uint min, cur, max;
            if (TryGetDdc(hMon, out min, out cur, out max))
            {
                percent = max > min ? (int)Math.Round((cur - min) * 100.0 / (max - min)) : (int)cur;
                percent = Clamp(percent);
                backend = "DDC/CI";
                return true;
            }
            if (TryGetWmi(out percent))
            {
                percent = Clamp(percent);
                backend = "WMI";
                return true;
            }
            percent = -1;
            backend = "none";
            return false;
        }

        /// <summary>同步设置屏幕亮度（0~100），供自检使用。</summary>
        public static bool TrySet(int percent, out string backend)
        {
            percent = Clamp(percent);
            IntPtr hMon = GetTargetMonitor();
            uint min, cur, max;
            if (TryGetDdc(hMon, out min, out cur, out max))
            {
                uint raw = min + (uint)Math.Round((max - min) * (percent / 100.0));
                if (TrySetDdc(hMon, raw))
                {
                    backend = "DDC/CI";
                    return true;
                }
            }
            if (TrySetWmi(percent))
            {
                backend = "WMI";
                return true;
            }
            backend = "none";
            return false;
        }

        public static bool Flush(int timeoutMs)
        {
            int waited = 0;
            while (waited < timeoutMs)
            {
                bool busy;
                lock (Gate) busy = _pendingSteps != 0 || _inFlight;
                if (!busy) return true;
                Thread.Sleep(5);
                waited += 5;
            }
            return false;
        }

        public static void Shutdown()
        {
            lock (Gate) { _run = false; Monitor.PulseAll(Gate); }
        }

        private static void EnsureWorker()
        {
            if (_worker != null) return;
            _run = true;
            _worker = new Thread(Loop)
            {
                IsBackground = true,
                Name = "EdgePad.Brightness"
            };
            _worker.SetApartmentState(ApartmentState.MTA);
            _worker.Start();
        }

        private static void Loop()
        {
            while (true)
            {
                int steps;
                Action<int, bool> cb;
                lock (Gate)
                {
                    while (_run && _pendingSteps == 0) Monitor.Wait(Gate, 300);
                    if (!_run) return;
                    steps = _pendingSteps;
                    _pendingSteps = 0;
                    cb = _pendingCallback;
                    _pendingCallback = null;
                    _inFlight = true;
                }

                int level = -1;
                bool ok = false;
                try
                {
                    ok = ApplyDelta(steps * StepPercent, out level);
                }
                catch { ok = false; }
                finally
                {
                    _inFlight = false;
                }

                try { cb?.Invoke(level, ok); } catch { }
                try { Changed?.Invoke(level, ok); } catch { }
            }
        }

        private static bool ApplyDelta(int deltaPercent, out int newPercent)
        {
            newPercent = -1;
            IntPtr hMon = GetTargetMonitor();
            long now = Environment.TickCount64;

            // 连续滑动期间使用本地缓存的目标值与范围，避免每次 DDC/CI 读回引入 30~50ms 延迟
            bool cacheValid = _cachedPercent >= 0 && _cachedBackend != 0 && _cachedHMon == hMon && (now - _cachedAtMs) < CacheTtlMs;

            if (cacheValid)
            {
                int target = Clamp(_cachedPercent + deltaPercent);
                bool ok = false;
                if (_cachedBackend == 1)
                {
                    uint raw = _cachedMin + (uint)Math.Round((_cachedMax - _cachedMin) * (target / 100.0));
                    ok = TrySetDdc(hMon, raw);
                }
                else if (_cachedBackend == 2)
                {
                    ok = TrySetWmi(target);
                }

                if (ok)
                {
                    _cachedPercent = target;
                    _cachedAtMs = Environment.TickCount64;
                    newPercent = target;
                    return true;
                }
                _cachedPercent = -1;
                _cachedBackend = 0;
            }

            uint min = 0, cur = 0, max = 100;
            if (TryGetDdc(hMon, out min, out cur, out max))
            {
                int curPct = max > min ? (int)Math.Round((cur - min) * 100.0 / (max - min)) : (int)cur;
                int target = Clamp(curPct + deltaPercent);
                uint raw = min + (uint)Math.Round((max - min) * (target / 100.0));
                if (TrySetDdc(hMon, raw))
                {
                    _cachedHMon = hMon;
                    _cachedMin = min;
                    _cachedMax = max;
                    _cachedBackend = 1;
                    _cachedPercent = target;
                    _cachedAtMs = Environment.TickCount64;
                    newPercent = target;
                    return true;
                }
            }

            int wmiCur;
            if (TryGetWmi(out wmiCur))
            {
                int target = Clamp(wmiCur + deltaPercent);
                if (TrySetWmi(target))
                {
                    _cachedHMon = hMon;
                    _cachedBackend = 2;
                    _cachedPercent = target;
                    _cachedAtMs = Environment.TickCount64;
                    newPercent = target;
                    return true;
                }
            }

            return false;
        }

        private static IntPtr GetTargetMonitor()
        {
            Native.POINT pt;
            if (!Native.GetCursorPos(out pt)) pt = new Native.POINT { X = 0, Y = 0 };
            return MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        }

        private static bool TryGetDdc(IntPtr hMon, out uint min, out uint cur, out uint max)
        {
            min = 0; cur = 0; max = 100;
            if (hMon == IntPtr.Zero) return false;
            uint count;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) return false;
            var arr = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, arr)) return false;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    if (GetMonitorBrightness(arr[i].hPhysicalMonitor, out min, out cur, out max))
                        return true;
                }
                return false;
            }
            finally
            {
                DestroyPhysicalMonitors(count, arr);
            }
        }

        private static bool TrySetDdc(IntPtr hMon, uint rawValue)
        {
            if (hMon == IntPtr.Zero) return false;
            uint count;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) return false;
            var arr = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, arr)) return false;
            try
            {
                bool any = false;
                for (int i = 0; i < count; i++)
                {
                    if (SetMonitorBrightness(arr[i].hPhysicalMonitor, rawValue)) any = true;
                }
                return any;
            }
            finally
            {
                DestroyPhysicalMonitors(count, arr);
            }
        }

        private static bool TryGetWmi(out int percent)
        {
            percent = -1;
            try
            {
                var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
                if (locatorType == null) return false;
                dynamic locator = Activator.CreateInstance(locatorType);
                dynamic svc = locator.ConnectServer(".", @"root\wmi");
                dynamic items = svc.ExecQuery("SELECT CurrentBrightness FROM WmiMonitorBrightness");
                foreach (dynamic item in items)
                {
                    percent = Convert.ToInt32(item.CurrentBrightness);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TrySetWmi(int percent)
        {
            try
            {
                var locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
                if (locatorType == null) return false;
                dynamic locator = Activator.CreateInstance(locatorType);
                dynamic svc = locator.ConnectServer(".", @"root\wmi");
                dynamic items = svc.ExecQuery("SELECT * FROM WmiMonitorBrightnessMethods");
                bool any = false;
                foreach (dynamic item in items)
                {
                    item.WmiSetBrightness(1, (byte)Clamp(percent));
                    any = true;
                }
                return any;
            }
            catch { return false; }
        }

        private static int Clamp(int v)
        {
            if (v < 0) return 0;
            if (v > 100) return 100;
            return v;
        }
    }
}
