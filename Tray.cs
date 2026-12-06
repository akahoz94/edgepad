using System;
using System.Drawing;
using System.Windows;
using WF = System.Windows.Forms;

namespace EdgePad
{
    /// <summary>托盘图标。用托盘是唯一能让“关掉窗口但手势还在”可发现的做法，所以退出入口放在这里。</summary>
    public sealed class Tray : IDisposable
    {
        private readonly WF.NotifyIcon _icon;
        private readonly WF.ToolStripMenuItem _enabled;
        private readonly WF.ToolStripMenuItem _video;
        private readonly WF.ToolStripMenuItem _mini;
        private readonly WF.ToolStripMenuItem _update;
        private readonly WF.ToolStripMenuItem _autoUpdate;

        public event Action OpenClicked;
        public event Action MiniClicked;
        public event Action UpdateClicked;
        public event Action AutoUpdateToggled;
        public event Action VideoModeClicked;
        public event Action EnabledToggled;
        public event Action ExitClicked;

        public Tray(bool enabled, bool miniShown, bool autoUpdate)
        {
            _enabled = new WF.ToolStripMenuItem("启用边缘手势", null, (s, e) => { var h = EnabledToggled; if (h != null) h(); })
            {
                Checked = enabled,
                CheckOnClick = false
            };
            _mini = new WF.ToolStripMenuItem("悬浮窗", null, (s, e) => { var h = MiniClicked; if (h != null) h(); })
            {
                Checked = miniShown,
                CheckOnClick = false
            };
            _video = new WF.ToolStripMenuItem("视频模式", null, (s, e) => { var h = VideoModeClicked; if (h != null) h(); })
            {
                Checked = false,
                CheckOnClick = false
            };
            _update = new WF.ToolStripMenuItem("检查更新…", null, (s, e) => { var h = UpdateClicked; if (h != null) h(); });
            _autoUpdate = new WF.ToolStripMenuItem("自动检查更新", null, (s, e) => { var h = AutoUpdateToggled; if (h != null) h(); })
            {
                Checked = autoUpdate,
                CheckOnClick = false
            };

            var menu = new WF.ContextMenuStrip();
            menu.Items.Add(new WF.ToolStripMenuItem("打开主界面", null, (s, e) => { var h = OpenClicked; if (h != null) h(); }));
            menu.Items.Add(_mini);
            menu.Items.Add(_update);
            menu.Items.Add(_autoUpdate);
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(_enabled);
            menu.Items.Add(_video);
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(new WF.ToolStripMenuItem("退出 EdgePad", null, (s, e) => { var h = ExitClicked; if (h != null) h(); }));

            _icon = new WF.NotifyIcon
            {
                Icon = LoadIcon(),
                Text = "EdgePad · 触控板边缘手势",
                Visible = true,
                ContextMenuStrip = menu
            };
            _icon.DoubleClick += (s, e) => { var h = OpenClicked; if (h != null) h(); };
        }

        internal static Icon LoadIcon()
        {
            try
            {
                var res = Application.GetResourceStream(new Uri("app.ico", UriKind.Relative));
                if (res != null) return new Icon(res.Stream);
            }
            catch { }
            return SystemIcons.Application;
        }

        public void SetState(bool enabled, bool miniShown, bool autoUpdate)
        {
            _enabled.Checked = enabled;
            _mini.Checked = miniShown;
            _autoUpdate.Checked = autoUpdate;
        }

        /// <summary>发现新版本后把菜单入口改成“更新到 vX”，没发现时恢复“检查更新…”。</summary>
        public void SetUpdateText(string text)
        {
            try { _update.Text = text; } catch { }
        }

        private bool _videoOn;
        private BatteryInfo _lastBattery;

        public void SetVideoMode(bool on)
        {
            _videoOn = on;
            try { _video.Checked = on; } catch { }
            RefreshTrayText();
        }

        public void SetBattery(BatteryInfo info)
        {
            _lastBattery = info;
            RefreshTrayText();
        }

        private void RefreshTrayText()
        {
            try
            {
                string text;
                if (_videoOn)
                    text = "EdgePad · 视频模式已开启";
                else if (_lastBattery == null)
                    text = "EdgePad · 触控板边缘手势";
                else
                    text = "EdgePad · 触摸板电量 " + _lastBattery.Percent + "%" + (_lastBattery.Charging ? "（充电中）" : "");
                if (text.Length > 63) text = text.Substring(0, 63);
                _icon.Text = text;
            }
            catch { }
        }

        public void Notify(string title, string text)
        {
            try { _icon.ShowBalloonTip(2500, title, text, WF.ToolTipIcon.Info); }
            catch { }
        }

        public void Dispose()
        {
            try { _icon.Visible = false; _icon.Dispose(); }
            catch { }
        }
    }
}
