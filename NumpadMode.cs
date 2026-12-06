using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace EdgePad
{
    public sealed class NumpadKeySpec
    {
        public string Id;
        public string Label;
        public string SubLabel;
        public int Col;
        public int Row;
        public int ColSpan = 1;
        public int RowSpan = 1;
        public string KeyChord;     // KeySender.SendChord 名称（若 UnicodeChar != 0 则走 Unicode 注入）
        public char UnicodeChar;    // 非 0 时直接发 KEYEVENTF_UNICODE（用于 '.' 避开中文输入法与 NumLock）
        public bool IsAnchor;       // 5 键中心视觉锚点
        public bool IsOperator;     // 运算符/编辑键（区分视觉层次）
        public bool Repeatable;     // 是否支持长按连发（退格键）
    }

    public sealed class NumpadVisualState
    {
        public bool Touching;
        public double Nx;
        public double Ny;
        public string HoverKeyId;
        public string FlashKeyId;
        public bool Dimmed;
        public bool Cancelled;
        public bool InDeadzone;
    }

    /// <summary>
    /// 纯软件模拟触控板数字小键盘（5×4 宽屏人体工学网格 + 抬指确认 + 滑偏修正 + 外圈取消）：
    /// - 布局：7-8-9 / ⌫，4-5(锚点)-6 * Tab，1-2-3 − ↵(2×高)，0(2×宽) . +
    /// - 盲操机制：落指高亮瞄准、抬指上屏、滑到邻键修正、滑出外圈留白取消、长按 ⌫(>400ms) 连发
    /// - 光标隔离：单指触控期间通过 ClickSuppressor 冻结光标移动与点击；抬手后释放不干扰外接鼠标
    /// - 多指与逃生舱：双指滚动原生放行；三指轻拍、顶边缘横划、全局热键 Alt+N、托盘菜单均可秒退
    /// - 智能防遗忘：30 秒无操作自动淡出或退出；回归物理键盘连续打字自动退出
    /// </summary>
    public static class NumpadMode
    {
        public const int Columns = 5;
        public const int Rows = 4;

        public static readonly NumpadKeySpec[] Keys = new NumpadKeySpec[]
        {
            // Row 0
            new NumpadKeySpec { Id = "7",    Label = "7",  Col = 0, Row = 0, KeyChord = "7" },
            new NumpadKeySpec { Id = "8",    Label = "8",  Col = 1, Row = 0, KeyChord = "8" },
            new NumpadKeySpec { Id = "9",    Label = "9",  Col = 2, Row = 0, KeyChord = "9" },
            new NumpadKeySpec { Id = "div",  Label = "/",  Col = 3, Row = 0, KeyChord = "NumDivide", IsOperator = true },
            new NumpadKeySpec { Id = "back", Label = "⌫", SubLabel = "退格", Col = 4, Row = 0, KeyChord = "Backspace", IsOperator = true, Repeatable = true },

            // Row 1
            new NumpadKeySpec { Id = "4",    Label = "4",  Col = 0, Row = 1, KeyChord = "4" },
            new NumpadKeySpec { Id = "5",    Label = "5",  SubLabel = "锚点", Col = 1, Row = 1, KeyChord = "5", IsAnchor = true },
            new NumpadKeySpec { Id = "6",    Label = "6",  Col = 2, Row = 1, KeyChord = "6" },
            new NumpadKeySpec { Id = "mul",  Label = "*",  Col = 3, Row = 1, KeyChord = "NumMultiply", IsOperator = true },
            new NumpadKeySpec { Id = "tab",  Label = "Tab", Col = 4, Row = 1, KeyChord = "Tab", IsOperator = true },

            // Row 2
            new NumpadKeySpec { Id = "1",    Label = "1",  Col = 0, Row = 2, KeyChord = "1" },
            new NumpadKeySpec { Id = "2",    Label = "2",  Col = 1, Row = 2, KeyChord = "2" },
            new NumpadKeySpec { Id = "3",    Label = "3",  Col = 2, Row = 2, KeyChord = "3" },
            new NumpadKeySpec { Id = "sub",  Label = "−",  Col = 3, Row = 2, KeyChord = "NumSubtract", IsOperator = true },
            new NumpadKeySpec { Id = "enter", Label = "↵", SubLabel = "回车", Col = 4, Row = 2, RowSpan = 2, KeyChord = "Enter", IsOperator = true },

            // Row 3
            new NumpadKeySpec { Id = "0",    Label = "0",  Col = 0, Row = 3, ColSpan = 2, KeyChord = "0" },
            new NumpadKeySpec { Id = "dot",  Label = ".",  Col = 2, Row = 3, UnicodeChar = '.' },
            new NumpadKeySpec { Id = "add",  Label = "+",  Col = 3, Row = 3, KeyChord = "NumAdd", IsOperator = true },
        };

        private static volatile bool _on;
        public static bool On { get { return _on; } }

        /// <summary>开关变化事件 (on, reason)。</summary>
        public static event Action<bool, string> Changed;
        /// <summary>视觉状态更新（触点光点、悬停键、触发闪烁、淡出状态）。</summary>
        public static event Action<NumpadVisualState> StateUpdated;
        /// <summary>供日志与自检观测已提交的按键（keyId, label）。</summary>
        public static event Action<string, string> KeyCommitted;

        // 单指瞄准状态
        private static bool _singleActive;
        private static bool _cancelledByMulti;
        private static bool _startedInTopMargin;
        private static double _sx, _sy;
        private static double _lastNx, _lastNy;
        private static long _lastSampleMs;
        private static NumpadKeySpec _hoverKey;
        private static bool _hadHoverKey;

        // 退格长按连发
        private static long _backHoldStartMs;
        private static long _lastRepeatMs;
        private static bool _repeatFired;

        // 三指轻拍退出
        private static bool _threeActive;
        private static long _threeStartMs;
        private static double _threeCx0, _threeCy0, _threeMaxDrift;

        // 智能防遗忘（无操作淡出 / 物理键盘打字自动退出）
        private static long _lastTouchActivityMs;
        private static bool _dimmed;
        private static long _lastInjectedMs;
        private static long _lastPhysKeyMs;
        private static int _physKeyCount;

        private const int PointerFreezeWindowMs = 160;
        private const int LiftClickSuppressMs = 140;
        private const int LiftGapMs = 80;
        private const int BackspaceHoldMs = 400;
        private const int BackspaceRepeatMs = 85;
        private const int ThreeTapMaxMs = 350;
        private const double ThreeTapMaxDrift = 0.055;
        private const double TopExitSwipeDx = 0.22;
        private const double TopExitSwipeMaxDy = 0.14;
        private const int InactivityMs = 30000;
        private const int TypingAutoExitKeys = 4;
        private const int TypingStreakWindowMs = 1500;

        public static void Set(bool on, string reason = null)
        {
            if (_on == on) return;
            _on = on;
            ResetTransientState();
            if (!on)
            {
                ClickSuppressor.DisarmPointerFreeze();
                ClickSuppressor.Disarm();
            }
            else
            {
                _lastTouchActivityMs = Environment.TickCount64;
                _dimmed = false;
                _physKeyCount = 0;
            }
            try { var h = Changed; if (h != null) h(on, reason); } catch { }
            if (on) EmitState(false, 0, 0, null, null, false, false);
        }

        public static void Toggle(string reason = null) { Set(!_on, reason); }

        private static void ResetTransientState()
        {
            _singleActive = false;
            _cancelledByMulti = false;
            _startedInTopMargin = false;
            _hoverKey = null;
            _hadHoverKey = false;
            _backHoldStartMs = 0;
            _lastRepeatMs = 0;
            _repeatFired = false;
            _threeActive = false;
            _threeMaxDrift = 0;
            _dimmed = false;
            _physKeyCount = 0;
        }

        /// <summary>返回当前配置下 5×4 有效按键区在触控板归一化坐标系 [0,1]×[0,1] 中的矩形。</summary>
        public static void GetActiveRect(Settings s, out double x0, out double y0, out double x1, out double y1)
        {
            double m = s != null ? s.NumpadMargin : 0.09;
            if (double.IsNaN(m) || m < 0.04) m = 0.04;
            if (m > 0.18) m = 0.18;

            if (s != null && s.NumpadRightAlign)
            {
                double rightMargin = Math.Min(m, 0.06);
                x1 = 1.0 - rightMargin;
                x0 = Math.Max(0.18, x1 - 0.75);
                y0 = m;
                y1 = 1.0 - m;
            }
            else
            {
                x0 = m;
                x1 = 1.0 - m;
                y0 = m;
                y1 = 1.0 - m;
            }
        }

        /// <summary>根据归一化坐标 (nx, ny) 命中按键；落在外圈防误触留白区时返回 null。</summary>
        public static NumpadKeySpec HitTest(double nx, double ny, Settings s)
        {
            double x0, y0, x1, y1;
            GetActiveRect(s, out x0, out y0, out x1, out y1);
            if (nx < x0 || nx > x1 || ny < y0 || ny > y1) return null;

            double u = (nx - x0) / Math.Max(0.001, x1 - x0);
            double v = (ny - y0) / Math.Max(0.001, y1 - y0);
            int col = (int)Math.Floor(u * Columns);
            int row = (int)Math.Floor(v * Rows);
            if (col < 0) col = 0; else if (col >= Columns) col = Columns - 1;
            if (row < 0) row = 0; else if (row >= Rows) row = Rows - 1;

            for (int i = 0; i < Keys.Length; i++)
            {
                var k = Keys[i];
                if (col >= k.Col && col < k.Col + k.ColSpan && row >= k.Row && row < k.Row + k.RowSpan)
                    return k;
            }
            return null;
        }

        /// <summary>
        /// 在 Engine.OnSample 最前端拦截报文（优先级高于 VideoMode 与常规边缘手势）。
        /// </summary>
        public static void HandleSample(List<Contact> contacts, int cc, int maxX, int maxY, long now, Settings s, bool dryRun = false)
        {
            if (!_on) return;

            int n = contacts == null ? 0 : contacts.Count;
            double invX = 1.0 / Math.Max(1, maxX);
            double invY = 1.0 / Math.Max(1, maxY);

            // 若之前有单指触控但报文间隔超过 80ms，先结算上一次抬指
            if (_singleActive && now - _lastSampleMs > LiftGapMs)
                CommitOrCancelSingle(_lastSampleMs, s, dryRun);

            _lastSampleMs = now;

            // ---- 全抬手 ----
            if (n == 0)
            {
                if (_threeActive)
                {
                    bool isThreeTap = (now - _threeStartMs <= ThreeTapMaxMs) && (_threeMaxDrift <= ThreeTapMaxDrift);
                    _threeActive = false;
                    if (isThreeTap)
                    {
                        Set(false, "三指轻拍退出");
                        return;
                    }
                }

                if (_singleActive)
                    CommitOrCancelSingle(now, s, dryRun);
                else if (_cancelledByMulti)
                {
                    _cancelledByMulti = false;
                    EmitState(false, _lastNx, _lastNy, null, null, false, false);
                }
                return;
            }

            _lastTouchActivityMs = now;
            if (_dimmed) _dimmed = false;

            // ---- 三指：轻拍退出小键盘模式 ----
            if (n == 3 || cc == 3)
            {
                CancelSingleForMulti(dryRun);
                if (n == 3)
                {
                    double cx = (contacts[0].X + contacts[1].X + contacts[2].X) * invX / 3.0;
                    double cy = (contacts[0].Y + contacts[1].Y + contacts[2].Y) * invY / 3.0;
                    if (!_threeActive)
                    {
                        _threeActive = true;
                        _threeStartMs = now;
                        _threeCx0 = cx;
                        _threeCy0 = cy;
                        _threeMaxDrift = 0;
                    }
                    else
                    {
                        double d = Math.Max(Math.Abs(cx - _threeCx0), Math.Abs(cy - _threeCy0));
                        if (d > _threeMaxDrift) _threeMaxDrift = d;
                    }
                }
                return;
            }

            // 离开三指状态（但还没全抬手）
            if (_threeActive)
            {
                bool isThreeTap = (now - _threeStartMs <= ThreeTapMaxMs) && (_threeMaxDrift <= ThreeTapMaxDrift);
                _threeActive = false;
                if (isThreeTap)
                {
                    Set(false, "三指轻拍退出");
                    return;
                }
            }

            // ---- 双指及以上（免退出逃生舱：原生双指滚动放行）----
            if (n >= 2 || cc >= 2)
            {
                CancelSingleForMulti(dryRun);
                return;
            }

            // ---- 单指：落指瞄准 + 滑偏修正 + 外圈取消 + 退格长按连发 ----
            if (_cancelledByMulti) return;

            var c = contacts[0];
            double nx = Math.Max(0, Math.Min(1, c.X * invX));
            double ny = Math.Max(0, Math.Min(1, c.Y * invY));
            _lastNx = nx;
            _lastNy = ny;

            if (!dryRun) ClickSuppressor.FreezePointer(PointerFreezeWindowMs);

            double x0, y0, x1, y1;
            GetActiveRect(s, out x0, out y0, out x1, out y1);

            if (!_singleActive)
            {
                _singleActive = true;
                _sx = nx;
                _sy = ny;
                _startedInTopMargin = ny < y0;
                _hoverKey = HitTest(nx, ny, s);
                _hadHoverKey = _hoverKey != null;
                _repeatFired = false;
                _backHoldStartMs = (_hoverKey != null && _hoverKey.Repeatable) ? now : 0;
                _lastRepeatMs = 0;
                EmitState(true, nx, ny, _hoverKey != null ? _hoverKey.Id : null, null, false, _hoverKey == null);
                return;
            }

            // 顶边缘外圈横向划出：快速退出小键盘
            if (_startedInTopMargin && Math.Abs(nx - _sx) >= TopExitSwipeDx && Math.Abs(ny - _sy) <= TopExitSwipeMaxDy)
            {
                if (!dryRun)
                {
                    ClickSuppressor.DisarmPointerFreeze();
                    ClickSuppressor.Arm(LiftClickSuppressMs);
                }
                Set(false, "顶边缘横划退出");
                return;
            }

            var hit = HitTest(nx, ny, s);
            bool keyChanged = !ReferenceEquals(hit, _hoverKey);
            _hoverKey = hit;
            if (hit != null) _hadHoverKey = true;

            // 长按退格键连发（>400ms 后每 85ms 连发一次）
            if (hit != null && hit.Repeatable)
            {
                if (keyChanged || _backHoldStartMs == 0)
                {
                    _backHoldStartMs = now;
                    _lastRepeatMs = 0;
                }
                else if (now - _backHoldStartMs >= BackspaceHoldMs
                         && (!_repeatFired || now - _lastRepeatMs >= BackspaceRepeatMs))
                {
                    _repeatFired = true;
                    _lastRepeatMs = now;
                    CommitKey(hit, s, dryRun);
                    EmitState(true, nx, ny, hit.Id, hit.Id, false, false);
                    return;
                }
            }
            else
            {
                _backHoldStartMs = 0;
            }

            EmitState(true, nx, ny, hit != null ? hit.Id : null, null, false, hit == null);
        }

        /// <summary>界面定时器驱动：无报文抬手结算 + 30 秒无操作自动淡出/退出。</summary>
        public static void Tick(long now, Settings s, bool dryRun = false)
        {
            if (!_on) return;

            if (_singleActive && now - _lastSampleMs > LiftGapMs)
            {
                CommitOrCancelSingle(_lastSampleMs, s, dryRun);
            }

            if (_threeActive && now - _lastSampleMs > LiftGapMs)
            {
                bool isThreeTap = (_lastSampleMs - _threeStartMs <= ThreeTapMaxMs) && (_threeMaxDrift <= ThreeTapMaxDrift);
                _threeActive = false;
                if (isThreeTap)
                {
                    Set(false, "三指轻拍退出");
                    return;
                }
            }

            if (!_singleActive && _lastTouchActivityMs > 0 && now - _lastTouchActivityMs >= InactivityMs)
            {
                if (s != null && s.NumpadAutoExit)
                {
                    Set(false, "30 秒无操作，已自动退出");
                    return;
                }
                if ((s == null || s.NumpadAutoDim) && !_dimmed)
                {
                    _dimmed = true;
                    EmitState(false, _lastNx, _lastNy, null, null, false, false);
                }
            }
        }

        /// <summary>物理键盘按键通知：连续输入字母时自动退出小键盘（忽略自身刚刚注入的数字键）。</summary>
        public static void OnPhysicalKeystroke(long now, Settings s)
        {
            if (!_on) return;
            if (s != null && !s.NumpadTypingExit) return;
            if (now - _lastInjectedMs < 200) return;

            if (now - _lastPhysKeyMs > TypingStreakWindowMs)
                _physKeyCount = 1;
            else
                _physKeyCount++;
            _lastPhysKeyMs = now;

            if (_physKeyCount >= TypingAutoExitKeys)
            {
                _physKeyCount = 0;
                Set(false, "检测到物理键盘连续输入，已自动退出");
            }
        }

        private static void CancelSingleForMulti(bool dryRun)
        {
            if (!dryRun)
            {
                ClickSuppressor.DisarmPointerFreeze();
                ClickSuppressor.Disarm();
            }
            if (_singleActive)
            {
                _singleActive = false;
                _hoverKey = null;
                _hadHoverKey = false;
                _repeatFired = false;
                _backHoldStartMs = 0;
                EmitState(false, _lastNx, _lastNy, null, null, false, false);
            }
            _cancelledByMulti = true;
        }

        private static void CommitOrCancelSingle(long now, Settings s, bool dryRun)
        {
            if (!dryRun)
            {
                ClickSuppressor.DisarmPointerFreeze();
                ClickSuppressor.Arm(LiftClickSuppressMs);
            }

            var keyToCommit = (!_cancelledByMulti && !_repeatFired) ? _hoverKey : null;
            bool wasCancelled = !_cancelledByMulti && !_repeatFired && keyToCommit == null && _hadHoverKey;

            _singleActive = false;
            _hoverKey = null;
            _hadHoverKey = false;
            _repeatFired = false;
            _backHoldStartMs = 0;
            _startedInTopMargin = false;

            if (keyToCommit != null)
            {
                CommitKey(keyToCommit, s, dryRun);
                EmitState(false, _lastNx, _lastNy, null, keyToCommit.Id, false, false);
            }
            else
            {
                EmitState(false, _lastNx, _lastNy, null, null, wasCancelled, false);
            }
        }

        private static void CommitKey(NumpadKeySpec key, Settings s, bool dryRun)
        {
            if (key == null) return;
            _lastInjectedMs = Environment.TickCount64;

            if (!dryRun)
            {
                if (key.UnicodeChar != '\0')
                    KeySender.SendUnicodeChar(key.UnicodeChar);
                else if (!string.IsNullOrEmpty(key.KeyChord))
                    KeySender.SendChord(key.KeyChord);

                if (s == null || s.NumpadSound)
                    NumpadSound.PlayClick();
            }

            try { var h = KeyCommitted; if (h != null) h(key.Id, key.Label); } catch { }
        }

        private static void EmitState(bool touching, double nx, double ny, string hoverId, string flashId, bool cancelled, bool inDeadzone)
        {
            var h = StateUpdated;
            if (h == null) return;
            try
            {
                h(new NumpadVisualState
                {
                    Touching = touching,
                    Nx = nx,
                    Ny = ny,
                    HoverKeyId = hoverId,
                    FlashKeyId = flashId,
                    Dimmed = _dimmed,
                    Cancelled = cancelled,
                    InDeadzone = inDeadzone
                });
            }
            catch { }
        }
    }

    /// <summary>
    /// 内存合成极轻短促点击音（约 18ms 阻尼高频脉冲），不依赖外部音频文件、不阻塞主线程。
    /// </summary>
    internal static class NumpadSound
    {
        private static readonly object Gate = new object();
        private static byte[] _wav;
        private static SoundPlayer _player;

        public static void PlayClick()
        {
            try
            {
                EnsureReady();
                if (_player != null) _player.Play();
            }
            catch { }
        }

        private static void EnsureReady()
        {
            if (_player != null) return;
            lock (Gate)
            {
                if (_player != null) return;
                _wav = BuildClickWav();
                var ms = new MemoryStream(_wav, false);
                _player = new SoundPlayer(ms);
                _player.Load();
            }
        }

        private static byte[] BuildClickWav()
        {
            const int sampleRate = 22050;
            const int samples = 380; // ~17ms
            int dataBytes = samples * 2;
            using (var ms = new MemoryStream(44 + dataBytes))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(new[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataBytes);
                bw.Write(new[] { 'W', 'A', 'V', 'E' });
                bw.Write(new[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1);               // PCM
                bw.Write((short)1);               // Mono
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(new[] { 'd', 'a', 't', 'a' });
                bw.Write(dataBytes);

                for (int i = 0; i < samples; i++)
                {
                    double t = (double)i / sampleRate;
                    // 快速指数衰减的双频微敲击声
                    double env = Math.Exp(-t * 320.0);
                    double wave = 0.65 * Math.Sin(2.0 * Math.PI * 1350.0 * t)
                                + 0.35 * Math.Sin(2.0 * Math.PI * 2400.0 * t);
                    double amp = wave * env * 0.16; // 轻柔不刺耳
                    short val = (short)Math.Max(-32767, Math.Min(32767, (int)(amp * 32767.0)));
                    bw.Write(val);
                }
                return ms.ToArray();
            }
        }
    }
}
