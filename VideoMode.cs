using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Control;

namespace EdgePad
{
    public sealed class VideoFeedback
    {
        public string Title;
        public string Detail;
        public int Percent;   // -1 表示不显示进度条
    }

    /// <summary>
    /// 手动的“视频模式”：不猜窗口，由用户自己开关。
    /// 开启后：底部边缘左右拖动 = 快退 / 快进，双击底部边缘 = 播放 / 暂停。
    /// 媒体控制全部走 SMTC 的当前会话（和系统的播放/暂停是同一个通道），不依赖窗口检测。
    /// </summary>
    public static class VideoMode
    {
        private static volatile bool _on;
        public static bool On { get { return _on; } }

        public static event Action<bool> Changed;
        public static event Action<VideoFeedback> Feedback;
        public static VideoFeedback LastFeedback;

        private static volatile GlobalSystemMediaTransportControlsSessionManager _manager;
        private static volatile GlobalSystemMediaTransportControlsSession _scrubSession;

        private static readonly object Gate = new object();
        private static readonly object SeekGate = new object();

        private static bool _scrubActive;
        private static bool _seekUnsupported;
        private static TimeSpan _startPos, _basePos, _minPos, _maxPos, _duration;

        private static bool _seeking;
        private static TimeSpan? _pending;

        /// <summary>提前在后台把 SMTC 管理器拿到手，避免手势发生时在界面线程上等 COM。</summary>
        public static void WarmUp()
        {
            if (_manager != null) return;
            Task.Run(() =>
            {
                try
                {
                    var op = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
                    if (op.Wait(2000) && op.Result != null) _manager = op.Result;
                }
                catch { }
            });
        }

        public static void Set(bool on)
        {
            if (_on == on) return;
            _on = on;
            if (!on) EndScrub();
            try { var h = Changed; if (h != null) h(on); } catch { }
        }

        public static void Toggle() { Set(!_on); }

        /// <summary>命令行自检用：打印当前 SMTC 会话。</summary>
        public static string Probe()
        {
            try
            {
                var s = SessionBlocking();
                if (s == null) return "目前没有媒体会话";
                var info = s.GetPlaybackInfo();
                var t = s.GetTimelineProperties();
                string status = info != null ? info.PlaybackStatus.ToString() : "?";
                if (t == null) return "app=" + s.SourceAppUserModelId + " status=" + status + " timeline=null";
                return "app=" + s.SourceAppUserModelId + " status=" + status
                       + " pos=" + t.Position + " start=" + t.StartTime + " end=" + t.EndTime
                       + " seek=" + t.MinSeekTime + ".." + t.MaxSeekTime;
            }
            catch (Exception ex) { return "异常：" + ex.Message; }
        }

        /// <summary>底部边缘按下的那一刻调用：抓住当前播放位置，后面按相对秒数算目标。</summary>
        public static bool BeginScrub()
        {
            if (!_on) return false;

            var s = SessionFast();
            if (s == null)
            {
                Post("视频模式", "没有检测到正在播放的媒体", -1);
                return false;
            }

            try
            {
                var t = s.GetTimelineProperties();
                if (t == null) { Post("视频模式", "读不到播放进度", -1); return false; }

                TimeSpan start = t.StartTime, end = t.EndTime;
                if (end <= start)
                {
                    Post("视频模式", "直播或未知时长，无法拖动进度", -1);
                    return false;
                }

                TimeSpan pos = t.Position;
                bool playing = false;
                try
                {
                    var info = s.GetPlaybackInfo();
                    playing = info != null && info.PlaybackStatus.ToString() == "Playing";
                }
                catch { }

                if (playing && t.LastUpdatedTime != default(DateTimeOffset))
                {
                    double age = (DateTimeOffset.Now - t.LastUpdatedTime).TotalSeconds;
                    if (age > 0 && age < 10) pos += TimeSpan.FromSeconds(age);
                }
                if (pos < start) pos = start;
                if (pos > end) pos = end;

                TimeSpan min = t.MinSeekTime > start ? t.MinSeekTime : start;
                TimeSpan max = t.MaxSeekTime >= min ? t.MaxSeekTime : end;
                if (max <= min) { min = start; max = end; }

                lock (Gate)
                {
                    _scrubSession = s;
                    _scrubActive = true;
                    _seekUnsupported = false;
                    _startPos = start;
                    _basePos = pos;
                    _minPos = min;
                    _maxPos = max;
                    _duration = end - start;
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("视频模式：读取进度失败 " + ex.Message);
                Post("视频模式", "读不到播放进度", -1);
                return false;
            }
        }

        /// <summary>相对底部边缘起点的秒数（右正左负）。从起点位置重算，不会越跳越偏。</summary>
        public static void Scrub(int seconds)
        {
            TimeSpan target, duration, start;
            lock (Gate)
            {
                if (!_scrubActive || _seekUnsupported) return;
                target = _basePos + TimeSpan.FromSeconds(seconds);
                if (target < _minPos) target = _minPos;
                if (target > _maxPos) target = _maxPos;
                duration = _duration;
                start = _startPos;
            }

            TimeSpan rel = target - start;
            int percent = duration.TotalSeconds > 0
                ? (int)Math.Round(rel.TotalSeconds / duration.TotalSeconds * 100)
                : -1;
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;

            Post((seconds > 0 ? "快进 " : "快退 ") + Math.Abs(seconds) + " 秒",
                 Format(rel) + " / " + Format(duration), percent);

            RequestSeek(target);
        }

        public static void EndScrub()
        {
            lock (Gate)
            {
                _scrubActive = false;
                _scrubSession = null;
            }
        }

        /// <summary>双击底部边缘：定向播放 / 暂停，失败时退回媒体键。</summary>
        public static void TogglePlayPause()
        {
            Task.Run(() =>
            {
                var s = SessionBlocking();
                if (s == null)
                {
                    FallbackMediaKey("没读到播放器信息");
                    return;
                }

                try
                {
                    var op = s.TryTogglePlayPauseAsync().AsTask();
                    bool ok = op.Wait(1500) && op.Result;
                    if (!ok) { FallbackMediaKey("播放器没有响应"); return; }

                    Thread.Sleep(120);
                    var info = s.GetPlaybackInfo();
                    string status = info != null ? info.PlaybackStatus.ToString() : "";
                    Post("播放 / 暂停",
                         status == "Playing" ? "正在播放" : status == "Paused" ? "已暂停" : "已切换",
                         -1);
                }
                catch (Exception ex)
                {
                    Log.Write("视频模式：切换播放暂停失败 " + ex.Message);
                    FallbackMediaKey("控制失败");
                }
            });
        }

        private static void FallbackMediaKey(string why)
        {
            try
            {
                Engine.Run(new ActionSpec { Kind = "keys", Value = "MediaPlayPause", Display = "播放 / 暂停" });
                Post("播放 / 暂停", "已发送媒体键（" + why + "）", -1);
            }
            catch { Post("播放 / 暂停", "控制失败", -1); }
        }

        private static GlobalSystemMediaTransportControlsSession SessionFast()
        {
            try
            {
                var mgr = _manager;
                return mgr == null ? null : mgr.GetCurrentSession();
            }
            catch
            {
                _manager = null;
                return null;
            }
        }

        private static GlobalSystemMediaTransportControlsSession SessionBlocking()
        {
            try
            {
                if (_manager == null)
                {
                    var op = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
                    if (!op.Wait(2000)) return null;
                    _manager = op.Result;
                }
                return _manager == null ? null : _manager.GetCurrentSession();
            }
            catch
            {
                _manager = null;
                return null;
            }
        }

        private static void RequestSeek(TimeSpan target)
        {
            lock (SeekGate)
            {
                _pending = target;
                if (_seeking) return;
                _seeking = true;
            }
            Task.Run(SeekLoop);
        }

        /// <summary>单线程消费：只保留最新目标，快速连滑时不会把 SMTC 调用堆成一串。</summary>
        private static void SeekLoop()
        {
            while (true)
            {
                TimeSpan target;
                GlobalSystemMediaTransportControlsSession session;
                lock (SeekGate)
                {
                    session = _scrubSession;
                    if (!_pending.HasValue || session == null)
                    {
                        _seeking = false;
                        return;
                    }
                    target = _pending.Value;
                    _pending = null;
                }

                bool ok = false;
                try
                {
                    var op = session.TryChangePlaybackPositionAsync(target.Ticks).AsTask();
                    ok = op.Wait(1200) && op.Result;
                }
                catch (Exception ex)
                {
                    Log.Write("视频模式：跳转异常 " + ex.Message);
                }

                if (!ok)
                {
                    bool first;
                    lock (Gate)
                    {
                        first = !_seekUnsupported;
                        _seekUnsupported = true;
                    }
                    if (first)
                    {
                        Log.Write("视频模式：播放器不支持精确跳转");
                        Post("视频模式", "这个播放器不支持精确跳转", -1);
                    }
                }
            }
        }

        private static void Post(string title, string detail, int percent)
        {
            var f = new VideoFeedback { Title = title, Detail = detail, Percent = percent < 0 ? -1 : percent };
            LastFeedback = f;
            try { var h = Feedback; if (h != null) h(f); } catch { }
        }

        private static string Format(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            int total = (int)t.TotalSeconds;
            int h = total / 3600;
            int m = (total % 3600) / 60;
            int s = total % 60;
            return h > 0 ? h + ":" + m.ToString("00") + ":" + s.ToString("00") : m + ":" + s.ToString("00");
        }
    }
}
