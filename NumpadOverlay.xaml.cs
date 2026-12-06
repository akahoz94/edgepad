using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace EdgePad
{
    /// <summary>
    /// 数字小键盘屏幕右下角悬浮实时映射窗（HUD）：
    /// - 置顶、不抢焦点（WS_EX_NOACTIVATE）、鼠标穿透（WS_EX_TRANSPARENT）
    /// - 实时显示触控板归一化触点光点、悬停高亮键、中心锚点 5、外圈留白取消提示与按键触发闪烁
    /// </summary>
    public partial class NumpadOverlay : Window
    {
        private static NumpadOverlay _instance;

        private const double CanvasW = 346;
        private const double CanvasH = 222;
        private const double KeyGap = 4.0;

        private readonly Dictionary<string, KeyVisual> _visuals = new Dictionary<string, KeyVisual>(StringComparer.Ordinal);
        private readonly DispatcherTimer _flashTimer;
        private readonly DispatcherTimer _hintTimer;
        private string _hoverKeyId;
        private string _flashKeyId;
        private bool _dimmed;
        private double _lastX0, _lastY0, _lastX1, _lastY1;

        private sealed class KeyVisual
        {
            public NumpadKeySpec Spec;
            public Border Box;
            public TextBlock MainText;
            public TextBlock SubText;
        }

        private static readonly Brush DigitBg = Freeze(new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x2C)));
        private static readonly Brush DigitBd = Freeze(new SolidColorBrush(Color.FromRgb(0x2D, 0x32, 0x48)));
        private static readonly Brush OpBg = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x26)));
        private static readonly Brush OpBd = Freeze(new SolidColorBrush(Color.FromRgb(0x32, 0x38, 0x52)));
        private static readonly Brush AnchorBg = Freeze(new SolidColorBrush(Color.FromRgb(0x17, 0x26, 0x40)));
        private static readonly Brush AnchorBd = Freeze(new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)));
        private static readonly Brush HoverBg = Freeze(new SolidColorBrush(Color.FromRgb(0x24, 0x3B, 0x6B)));
        private static readonly Brush HoverBd = Freeze(new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC)));
        private static readonly Brush FlashBg = Freeze(new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)));
        private static readonly Brush FlashBd = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF2, 0xFE)));
        private static readonly Brush NormalFg = Freeze(new SolidColorBrush(Color.FromRgb(0xEF, 0xF1, 0xF7)));
        private static readonly Brush OpFg = Freeze(new SolidColorBrush(Color.FromRgb(0xC4, 0xB5, 0xFD)));
        private static readonly Brush FlashFg = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x10, 0x1B)));
        private static readonly Brush SubFg = Freeze(new SolidColorBrush(Color.FromRgb(0x88, 0x92, 0xAE)));
        private static readonly Brush HaloNormal = Freeze(new SolidColorBrush(Color.FromArgb(0x48, 0x38, 0xBD, 0xF8)));
        private static readonly Brush CoreNormal = Freeze(new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC)));
        private static readonly Brush HaloCancel = Freeze(new SolidColorBrush(Color.FromArgb(0x48, 0xF5, 0x9E, 0x0B)));
        private static readonly Brush CoreCancel = Freeze(new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)));
        private static readonly Brush ActiveZoneBd = Freeze(new SolidColorBrush(Color.FromArgb(0x45, 0x8B, 0x6E, 0xFF)));

        private static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

        private NumpadOverlay(Settings settings)
        {
            InitializeComponent();
            Opacity = 0;

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                int ex = Native.GetWindowLong(h, -20);
                ex |= 0x08000000;   // WS_EX_NOACTIVATE
                ex |= 0x00000020;   // WS_EX_TRANSPARENT
                ex |= 0x00000080;   // WS_EX_TOOLWINDOW
                Native.SetWindowLong(h, -20, ex);
            };

            Loaded += (s, e) =>
            {
                PositionBottomRight();
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.94, TimeSpan.FromMilliseconds(140)));
            };

            _flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _flashTimer.Tick += (s, e) =>
            {
                _flashTimer.Stop();
                string prev = _flashKeyId;
                _flashKeyId = null;
                if (prev != null) RefreshKeyStyle(prev);
            };

            _hintTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
            _hintTimer.Tick += (s, e) =>
            {
                _hintTimer.Stop();
                TxtHint.Text = "三指轻拍 / Alt+N 退出";
                TxtHint.Foreground = SubFg;
            };

            RebuildGrid(settings);
        }

        private void PositionBottomRight()
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 24;
            Top = wa.Bottom - ActualHeight - 24;
        }

        public void RebuildGrid(Settings settings)
        {
            double x0, y0, x1, y1;
            NumpadMode.GetActiveRect(settings, out x0, out y0, out x1, out y1);
            if (_visuals.Count > 0
                && Math.Abs(x0 - _lastX0) < 0.001 && Math.Abs(y0 - _lastY0) < 0.001
                && Math.Abs(x1 - _lastX1) < 0.001 && Math.Abs(y1 - _lastY1) < 0.001)
                return;

            _lastX0 = x0; _lastY0 = y0; _lastX1 = x1; _lastY1 = y1;
            KeysLayer.Children.Clear();
            _visuals.Clear();

            double ax = x0 * CanvasW;
            double ay = y0 * CanvasH;
            double aw = Math.Max(40, (x1 - x0) * CanvasW);
            double ah = Math.Max(40, (y1 - y0) * CanvasH);

            // 有效按键区虚线边界（让外圈防误触留白一眼可见）
            var frame = new Rectangle
            {
                Width = aw + 4,
                Height = ah + 4,
                RadiusX = 8,
                RadiusY = 8,
                Stroke = ActiveZoneBd,
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 3, 3 },
                Fill = Brushes.Transparent
            };
            Canvas.SetLeft(frame, ax - 2);
            Canvas.SetTop(frame, ay - 2);
            KeysLayer.Children.Add(frame);

            double cellW = aw / NumpadMode.Columns;
            double cellH = ah / NumpadMode.Rows;

            for (int i = 0; i < NumpadMode.Keys.Length; i++)
            {
                var k = NumpadMode.Keys[i];
                double kx = ax + k.Col * cellW + KeyGap * 0.5;
                double ky = ay + k.Row * cellH + KeyGap * 0.5;
                double kw = Math.Max(10, k.ColSpan * cellW - KeyGap);
                double kh = Math.Max(10, k.RowSpan * cellH - KeyGap);

                var stack = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                var mainTb = new TextBlock
                {
                    Text = k.Label,
                    FontSize = k.Label.Length > 2 ? 11.5 : 14.5,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = k.IsOperator ? OpFg : NormalFg
                };
                stack.Children.Add(mainTb);

                TextBlock subTb = null;
                if (!string.IsNullOrEmpty(k.SubLabel))
                {
                    subTb = new TextBlock
                    {
                        Text = k.SubLabel,
                        FontSize = 8.5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Foreground = SubFg,
                        Margin = new Thickness(0, -1, 0, 0)
                    };
                    stack.Children.Add(subTb);
                }

                var grid = new Grid();
                grid.Children.Add(stack);

                // 5 键底部微小中心定位圆点
                if (k.IsAnchor)
                {
                    var dot = new Ellipse
                    {
                        Width = 4,
                        Height = 4,
                        Fill = AnchorBd,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 0, 3)
                    };
                    grid.Children.Add(dot);
                }

                var box = new Border
                {
                    Width = kw,
                    Height = kh,
                    CornerRadius = new CornerRadius(7),
                    BorderThickness = new Thickness(k.IsAnchor ? 1.3 : 1.0),
                    Child = grid
                };
                Canvas.SetLeft(box, kx);
                Canvas.SetTop(box, ky);
                KeysLayer.Children.Add(box);

                _visuals[k.Id] = new KeyVisual { Spec = k, Box = box, MainText = mainTb, SubText = subTb };
                RefreshKeyStyle(k.Id);
            }
        }

        public void ApplyVisualState(NumpadVisualState st)
        {
            if (st == null) return;

            // 1. 触点光点
            if (st.Touching)
            {
                double px = Math.Max(0, Math.Min(CanvasW, st.Nx * CanvasW));
                double py = Math.Max(0, Math.Min(CanvasH, st.Ny * CanvasH));
                Canvas.SetLeft(TouchDot, px - TouchDot.Width * 0.5);
                Canvas.SetTop(TouchDot, py - TouchDot.Height * 0.5);
                TouchHalo.Fill = st.InDeadzone ? HaloCancel : HaloNormal;
                TouchCore.Fill = st.InDeadzone ? CoreCancel : CoreNormal;
                TouchDot.Visibility = Visibility.Visible;
            }
            else
            {
                TouchDot.Visibility = Visibility.Collapsed;
            }

            // 2. 悬停高亮切换
            if (_hoverKeyId != st.HoverKeyId)
            {
                string prev = _hoverKeyId;
                _hoverKeyId = st.HoverKeyId;
                if (prev != null) RefreshKeyStyle(prev);
                if (_hoverKeyId != null) RefreshKeyStyle(_hoverKeyId);
            }

            // 3. 触发闪烁与状态提示
            if (!string.IsNullOrEmpty(st.FlashKeyId))
            {
                string prevFlash = _flashKeyId;
                _flashKeyId = st.FlashKeyId;
                if (prevFlash != null && prevFlash != _flashKeyId) RefreshKeyStyle(prevFlash);
                RefreshKeyStyle(_flashKeyId);
                _flashTimer.Stop();
                _flashTimer.Start();

                KeyVisual kv;
                if (_visuals.TryGetValue(_flashKeyId, out kv))
                    ShowHint("已输入 " + kv.Spec.Label, CoreNormal);
            }
            else if (st.Cancelled)
            {
                ShowHint("滑至外圈 · 已取消", CoreCancel);
            }

            // 4. 30 秒无操作淡出 / 触摸唤醒
            if (_dimmed != st.Dimmed)
            {
                _dimmed = st.Dimmed;
                double target = _dimmed ? 0.34 : 0.94;
                BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(220)));
            }
        }

        private void ShowHint(string text, Brush fg)
        {
            TxtHint.Text = text;
            TxtHint.Foreground = fg;
            _hintTimer.Stop();
            _hintTimer.Start();
        }

        private void RefreshKeyStyle(string keyId)
        {
            KeyVisual kv;
            if (!_visuals.TryGetValue(keyId, out kv)) return;

            if (keyId == _flashKeyId)
            {
                kv.Box.Background = FlashBg;
                kv.Box.BorderBrush = FlashBd;
                kv.MainText.Foreground = FlashFg;
                if (kv.SubText != null) kv.SubText.Foreground = FlashFg;
                return;
            }

            if (keyId == _hoverKeyId)
            {
                kv.Box.Background = HoverBg;
                kv.Box.BorderBrush = HoverBd;
                kv.MainText.Foreground = NormalFg;
                if (kv.SubText != null) kv.SubText.Foreground = CoreNormal;
                return;
            }

            if (kv.Spec.IsAnchor)
            {
                kv.Box.Background = AnchorBg;
                kv.Box.BorderBrush = AnchorBd;
                kv.MainText.Foreground = NormalFg;
                if (kv.SubText != null) kv.SubText.Foreground = CoreNormal;
                return;
            }

            kv.Box.Background = kv.Spec.IsOperator ? OpBg : DigitBg;
            kv.Box.BorderBrush = kv.Spec.IsOperator ? OpBd : DigitBd;
            kv.MainText.Foreground = kv.Spec.IsOperator ? OpFg : NormalFg;
            if (kv.SubText != null) kv.SubText.Foreground = SubFg;
        }

        public static void Sync(bool show, Settings settings)
        {
            if (!show)
            {
                HideOverlay();
                return;
            }
            if (_instance != null && _instance.IsVisible)
            {
                _instance.RebuildGrid(settings);
                return;
            }
            HideOverlay();
            var w = new NumpadOverlay(settings);
            _instance = w;
            w.Closed += (s, e) => { if (ReferenceEquals(_instance, w)) _instance = null; };
            try { w.Show(); } catch { _instance = null; }
        }

        public static void UpdateState(NumpadVisualState st)
        {
            var inst = _instance;
            if (inst == null || !inst.IsVisible) return;
            inst.ApplyVisualState(st);
        }

        public static void RefreshLayout(Settings settings)
        {
            var inst = _instance;
            if (inst == null || !inst.IsVisible) return;
            inst.RebuildGrid(settings);
        }

        public static void HideOverlay()
        {
            var inst = _instance;
            _instance = null;
            if (inst == null) return;
            try { inst._flashTimer.Stop(); inst._hintTimer.Stop(); inst.Close(); } catch { }
        }
    }
}
