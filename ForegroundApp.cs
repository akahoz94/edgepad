using System;
using System.Diagnostics;
using System.Text;

namespace EdgePad
{
    /// <summary>
    /// 前台窗口识别公共服务：提供进程名、窗口标题、友好应用名以及窗口置顶切换。
    /// 供 VideoMode、RadialMenuMode 等按软件分发的功能共用。
    /// </summary>
    public static class ForegroundApp
    {
        /// <summary>可注入的前台进程名获取器（测试用）。</summary>
        public static Func<string> ProcessResolver;
        /// <summary>可注入的前台窗口标题获取器（测试用）。</summary>
        public static Func<string> TitleResolver;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOPMOST = 0x00000008;

        public static string GetProcessName()
        {
            if (ProcessResolver != null)
            {
                try { return NormalizeProc(ProcessResolver()); }
                catch { return ""; }
            }
            try
            {
                IntPtr hwnd = Native.GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return "";
                uint pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return "";
                using (var proc = Process.GetProcessById((int)pid))
                    return NormalizeProc(proc.ProcessName);
            }
            catch { return ""; }
        }

        public static string GetWindowTitle()
        {
            if (TitleResolver != null)
            {
                try { return TitleResolver() ?? ""; }
                catch { return ""; }
            }
            try
            {
                IntPtr hwnd = Native.GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return "";
                string title = ReadWindowText(hwnd);
                if (string.IsNullOrWhiteSpace(title))
                {
                    IntPtr root = Native.GetAncestor(hwnd, 2); // GA_ROOT
                    if (root != IntPtr.Zero && root != hwnd)
                        title = ReadWindowText(root);
                }
                return title;
            }
            catch { return ""; }
        }

        private static string ReadWindowText(IntPtr hwnd)
        {
            var sb = new StringBuilder(512);
            Native.GetWindowTextW(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>
        /// 结合窗口标题解析实际生效的逻辑进程名：
        /// 解决 WPS Office 整合模式（All-in-One）下文字/表格/演示/PDF 共用 wps.exe 进程导致全部误判为 Word 的问题。
        /// </summary>
        public static string ResolveEffectiveProcess(string rawProc, string windowTitle)
        {
            string proc = NormalizeProc(rawProc);
            if (proc != "wps" && proc != "wpsoffice" && proc != "ksolaunch")
                return proc;

            string title = windowTitle ?? "";
            if (string.IsNullOrWhiteSpace(title)) return proc;

            // 1. WPS 表格（Excel）
            if (HasExtension(title, ".xlsx") || HasExtension(title, ".xls")
                || HasExtension(title, ".xlsm") || HasExtension(title, ".xlsb")
                || HasExtension(title, ".et") || HasExtension(title, ".ett")
                || HasExtension(title, ".csv")
                || ContainsIgnoreCase(title, "WPS 表格") || ContainsIgnoreCase(title, "WPS表格")
                || ContainsIgnoreCase(title, "Spreadsheets") || ContainsIgnoreCase(title, "工作簿"))
            {
                return "et";
            }

            // 2. WPS 演示（PowerPoint）
            if (HasExtension(title, ".pptx") || HasExtension(title, ".ppt")
                || HasExtension(title, ".pptm") || HasExtension(title, ".dps")
                || HasExtension(title, ".dpt") || HasExtension(title, ".potx")
                || ContainsIgnoreCase(title, "WPS 演示") || ContainsIgnoreCase(title, "WPS演示")
                || ContainsIgnoreCase(title, "Presentation") || ContainsIgnoreCase(title, "演示文稿"))
            {
                return "wpp";
            }

            // 3. WPS PDF（不误匹配 Word，回落到通用配置或用户自定义 PDF 配置）
            if (HasExtension(title, ".pdf") || ContainsIgnoreCase(title, "WPS PDF"))
            {
                return "wpspdf";
            }

            // 4. WPS 文字（Word）
            return "wps";
        }

        private static bool ContainsIgnoreCase(string text, string value)
        {
            return text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>匹配文件扩展名（要求扩展名后为字符串结尾或非字母数字边界，避免 .et 误匹配 .net 等）。</summary>
        private static bool HasExtension(string title, string ext)
        {
            int idx = 0;
            while (idx < title.Length)
            {
                int pos = title.IndexOf(ext, idx, StringComparison.OrdinalIgnoreCase);
                if (pos < 0) return false;
                // 扩展名前不能紧跟另一个点（如 ..et）
                bool leftOk = pos > 0 && title[pos - 1] != '.';
                int end = pos + ext.Length;
                bool rightOk = end >= title.Length || !char.IsLetterOrDigit(title[end]);
                if (leftOk && rightOk) return true;
                idx = pos + 1;
            }
            return false;
        }

        public static string NormalizeProc(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            string s = name.Trim().ToLowerInvariant();
            if (s.EndsWith(".exe", StringComparison.Ordinal))
                s = s.Substring(0, s.Length - 4);
            return s;
        }

        /// <summary>直接最大化当前前台窗口（即使窗口当前处于左/右半屏贴边状态也会真正最大化，不会变成 1/4 屏）。</summary>
        public static bool MaximizeForegroundWindow()
        {
            try
            {
                IntPtr hwnd = Native.GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return false;
                IntPtr root = Native.GetAncestor(hwnd, 2); // GA_ROOT
                if (root != IntPtr.Zero) hwnd = root;
                return Native.ShowWindow(hwnd, 3); // SW_MAXIMIZE
            }
            catch { return false; }
        }

        /// <summary>在最大化与还原之间切换当前前台窗口。</summary>
        public static bool ToggleForegroundMaximize()
        {
            try
            {
                IntPtr hwnd = Native.GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return false;
                IntPtr root = Native.GetAncestor(hwnd, 2); // GA_ROOT
                if (root != IntPtr.Zero) hwnd = root;
                return Native.ShowWindow(hwnd, Native.IsZoomed(hwnd) ? 9 : 3); // SW_RESTORE : SW_MAXIMIZE
            }
            catch { return false; }
        }

        /// <summary>切换当前前台窗口的置顶状态（WS_EX_TOPMOST）。返回切换后是否置顶。</summary>
        public static bool ToggleForegroundTopmost(out bool isTopmost)
        {
            isTopmost = false;
            try
            {
                IntPtr hwnd = Native.GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return false;
                int ex = Native.GetWindowLong(hwnd, GWL_EXSTYLE);
                bool currentlyTop = (ex & WS_EX_TOPMOST) != 0;
                IntPtr insertAfter = currentlyTop ? HWND_NOTOPMOST : HWND_TOPMOST;
                bool ok = Native.SetWindowPos(hwnd, insertAfter, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                isTopmost = !currentlyTop;
                return ok;
            }
            catch { return false; }
        }
    }
}
