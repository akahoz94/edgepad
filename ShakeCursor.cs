using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace EdgePad
{
    /// <summary>
    /// 仿 macOS「晃动鼠标指针以定位」检测器（纯算术、零分配，可直接运行在低级鼠标钩子线程并单独做单元测试）。
    /// 核心判定：短时间窗（450ms）内同一轴向上快速大幅来回折返 >= 4 次且累计路程 >= 650px，
    /// 避免日常 S 型移动、瞄准微调、单向快甩或慢速移动产生误触发。
    /// </summary>
    public sealed class ShakeDetector
    {
        private const int WindowMs = 450;         // 晃动统计时间窗
        private const int MinReversals = 4;       // 同轴窗口内至少折返 4 次（如 右→左→右→左→右）
        private const int MinStrokePx = 45;       // 单段至少走够 45px 才算有效折返
        private const int MaxStrokeMs = 190;      // 单段耗时超过 190ms 不算快速晃动
        private const double MinTotalDist = 650;  // 窗口内累计位移下限（像素）
        private const int HoldMs = 380;           // 停止晃动后保持放大时间
        private const int BucketMs = 16;          // 路程按 16ms 分桶，兼容 125Hz~1000Hz 鼠标回报率

        private bool _hasPrev;
        private int _px, _py;
        private long _lastMs;

        private int _dirX, _dirY;
        private int _strokeX, _strokeY;
        private long _strokeXMs, _strokeYMs;

        // X / Y 分轴记录折返时间戳，防止日常斜向/弧线移动把双轴次数混加导致误触发
        private readonly long[] _revX = new long[8];
        private readonly long[] _revY = new long[8];
        private int _revXIdx, _revYIdx;

        // 32 个 16ms 路程桶（覆盖 512ms，无 GC，不受鼠标轮询率影响）
        private readonly long[] _bucketId = new long[32];
        private readonly double[] _bucketDist = new double[32];

        private long _activeUntilMs;

        public void Reset()
        {
            _hasPrev = false;
            _dirX = 0; _dirY = 0;
            _strokeX = 0; _strokeY = 0;
            _activeUntilMs = 0;
            Array.Clear(_revX, 0, _revX.Length);
            Array.Clear(_revY, 0, _revY.Length);
            Array.Clear(_bucketId, 0, _bucketId.Length);
            Array.Clear(_bucketDist, 0, _bucketDist.Length);
        }

        public bool IsActive(long nowMs)
        {
            return nowMs <= Volatile.Read(ref _activeUntilMs);
        }

        /// <summary>喂入一次鼠标绝对坐标，返回当前是否应处于「指针放大」状态。</summary>
        public bool Feed(int x, int y, long nowMs)
        {
            if (!_hasPrev || nowMs - _lastMs > WindowMs)
            {
                _hasPrev = true;
                _px = x; _py = y;
                _lastMs = nowMs;
                _dirX = 0; _dirY = 0;
                _strokeX = 0; _strokeY = 0;
                _strokeXMs = nowMs; _strokeYMs = nowMs;
                return IsActive(nowMs);
            }

            int dx = x - _px;
            int dy = y - _py;
            _px = x; _py = y;
            _lastMs = nowMs;

            if (dx == 0 && dy == 0) return IsActive(nowMs);

            double step = Math.Sqrt((double)dx * dx + (double)dy * dy);
            AddDistance(step, nowMs);

            // X / Y 分轴检测快速折返（横向晃或纵向晃均可，互不混加）
            TrackAxis(dx, nowMs, ref _dirX, ref _strokeX, ref _strokeXMs, _revX, ref _revXIdx);
            TrackAxis(dy, nowMs, ref _dirY, ref _strokeY, ref _strokeYMs, _revY, ref _revYIdx);

            int maxRev = Math.Max(CountRecent(_revX, nowMs), CountRecent(_revY, nowMs));
            double recentDist = SumRecentDist(nowMs);

            // 已在放大期间：仅当仍在持续来回晃动时续期；一旦停晃去点目标，立刻准备收回
            if (IsActive(nowMs))
            {
                if (maxRev >= 3 && recentDist >= 360)
                    Volatile.Write(ref _activeUntilMs, nowMs + HoldMs);
                return true;
            }

            if (maxRev >= MinReversals && recentDist >= MinTotalDist)
            {
                Volatile.Write(ref _activeUntilMs, nowMs + HoldMs);
                return true;
            }

            return false;
        }

        private void AddDistance(double step, long nowMs)
        {
            long bid = nowMs / BucketMs;
            int slot = (int)(bid & 31);
            if (_bucketId[slot] != bid)
            {
                _bucketId[slot] = bid;
                _bucketDist[slot] = step;
            }
            else
            {
                _bucketDist[slot] += step;
            }
        }

        private static void TrackAxis(int d, long nowMs, ref int dir, ref int stroke, ref long strokeMs,
                                      long[] revTs, ref int revIdx)
        {
            if (d == 0) return;
            int s = d > 0 ? 1 : -1;
            if (dir == 0)
            {
                dir = s;
                stroke = Math.Abs(d);
                strokeMs = nowMs;
                return;
            }
            if (s == dir)
            {
                stroke += Math.Abs(d);
                return;
            }

            // 方向反转：前一段位移足够且够快，记为一次有效折返
            if (stroke >= MinStrokePx && nowMs - strokeMs <= MaxStrokeMs)
            {
                revTs[revIdx] = nowMs;
                revIdx = (revIdx + 1) % revTs.Length;
            }
            dir = s;
            stroke = Math.Abs(d);
            strokeMs = nowMs;
        }

        private static int CountRecent(long[] revTs, long nowMs)
        {
            int count = 0;
            long cutoff = nowMs - WindowMs;
            for (int i = 0; i < revTs.Length; i++)
                if (revTs[i] > cutoff && revTs[i] <= nowMs) count++;
            return count;
        }

        private double SumRecentDist(long nowMs)
        {
            double sum = 0;
            long minBid = (nowMs - WindowMs) / BucketMs;
            long maxBid = nowMs / BucketMs;
            for (int i = 0; i < _bucketId.Length; i++)
                if (_bucketId[i] >= minBid && _bucketId[i] <= maxBid) sum += _bucketDist[i];
            return sum;
        }
    }

    /// <summary>
    /// 透明穿透的高对比度矢量指针浮层：
    /// 不修改 Windows 系统光标/注册表（崩溃或强杀零残留），以 60fps 平滑放大与收回，
    /// 黑色箭体 + 亮白描边 + 柔光阴影，在纯白与纯黑背景下都一目了然。
    /// </summary>
    public sealed class CursorMagnifier : IDisposable
    {
        private const double CanvasSize = 180;
        private const double AnchorPad = 28;      // 留给阴影与白边的外边距
        private const double MaxScale = 3.5;

        private readonly Dispatcher _dispatcher;
        private readonly ShakeDetector _detector = new ShakeDetector();
        private Window _win;
        private ScaleTransform _scaleTransform;
        private DispatcherTimer _anim;

        private volatile bool _enabled = true;
        private volatile bool _disposed;
        private int _wakeQueued;
        private double _scale = 1.0;

        public bool Enabled
        {
            get { return _enabled; }
            set
            {
                _enabled = value;
                if (!value)
                {
                    _detector.Reset();
                    _dispatcher.BeginInvoke(new Action(HideImmediate));
                }
            }
        }

        public CursorMagnifier(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
            ClickSuppressor.MouseMoved += OnMouseMoved;
        }

        private void OnMouseMoved(int x, int y, long nowMs)
        {
            if (!_enabled || _disposed) return;
            if (_detector.Feed(x, y, nowMs))
            {
                if (Interlocked.Exchange(ref _wakeQueued, 1) == 0)
                    _dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(WakeOverlay));
            }
        }

        private void WakeOverlay()
        {
            Interlocked.Exchange(ref _wakeQueued, 0);
            if (_disposed || !_enabled) return;

            EnsureWindow();
            if (!_win.IsVisible)
            {
                _scale = 1.15;
                _scaleTransform.ScaleX = _scale;
                _scaleTransform.ScaleY = _scale;
                _win.Opacity = 0;
                _win.Show();
                PositionAtCursor();
                _win.Opacity = 0.85;
            }
            if (!_anim.IsEnabled) _anim.Start();
        }

        private void EnsureWindow()
        {
            if (_win != null) return;

            _scaleTransform = new ScaleTransform(1.0, 1.0, 0, 0);

            // 经典 macOS 箭头轮廓（尖端严格位于 (0,0)，高对比黑底 + 粗白边）
            var arrow = new Path
            {
                Data = Geometry.Parse("M 0,0 L 0,22.5 L 5.4,17.5 L 9.2,26.2 L 12.6,24.7 L 8.9,16.1 L 16.0,16.1 Z"),
                Fill = new SolidColorBrush(Color.FromRgb(0x0E, 0x0F, 0x14)),
                Stroke = Brushes.White,
                StrokeThickness = 1.65,
                StrokeLineJoin = PenLineJoin.Round,
                RenderTransform = _scaleTransform,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 10,
                    ShadowDepth = 2,
                    Direction = 300,
                    Opacity = 0.52
                }
            };

            var canvas = new Canvas
            {
                Width = CanvasSize,
                Height = CanvasSize,
                Background = Brushes.Transparent,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(arrow, AnchorPad);
            Canvas.SetTop(arrow, AnchorPad);
            canvas.Children.Add(arrow);

            _win = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
                ResizeMode = ResizeMode.NoResize,
                Width = CanvasSize,
                Height = CanvasSize,
                WindowStartupLocation = WindowStartupLocation.Manual,
                IsHitTestVisible = false,
                Content = canvas
            };

            _win.SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(_win).Handle;
                int ex = Native.GetWindowLong(h, -20);
                ex |= 0x08000000;   // WS_EX_NOACTIVATE
                ex |= 0x00000020;   // WS_EX_TRANSPARENT（鼠标完全穿透）
                ex |= 0x00000080;   // WS_EX_TOOLWINDOW（不进 Alt+Tab）
                Native.SetWindowLong(h, -20, ex);
            };

            _anim = new DispatcherTimer(DispatcherPriority.Render, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(16)
            };
            _anim.Tick += OnAnimTick;
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            if (_disposed || !_enabled || _win == null)
            {
                HideImmediate();
                return;
            }

            long nowMs = Environment.TickCount64;
            bool active = _detector.IsActive(nowMs);
            double target = active ? MaxScale : 1.0;

            double rate = active ? 0.28 : 0.22;
            _scale += (target - _scale) * rate;

            if (!active && _scale <= 1.08)
            {
                HideImmediate();
                return;
            }

            _scaleTransform.ScaleX = _scale;
            _scaleTransform.ScaleY = _scale;
            _win.Opacity = active ? 1.0 : Math.Max(0.0, Math.Min(1.0, (_scale - 1.06) / 0.35));
            PositionAtCursor();
        }

        private void PositionAtCursor()
        {
            if (_win == null) return;
            Native.POINT pt;
            if (!Native.GetCursorPos(out pt)) return;

            double dipX = pt.X;
            double dipY = pt.Y;
            var src = PresentationSource.FromVisual(_win);
            if (src != null && src.CompositionTarget != null)
            {
                var p = src.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y));
                dipX = p.X;
                dipY = p.Y;
            }

            _win.Left = dipX - AnchorPad;
            _win.Top = dipY - AnchorPad;
        }

        private void HideImmediate()
        {
            if (_anim != null && _anim.IsEnabled) _anim.Stop();
            _scale = 1.0;
            if (_win != null && _win.IsVisible) _win.Hide();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ClickSuppressor.MouseMoved -= OnMouseMoved;
            try
            {
                if (_anim != null) _anim.Stop();
                if (_win != null) _win.Close();
            }
            catch { }
        }
    }
}
