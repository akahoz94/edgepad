using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using System.Windows.Interop;

namespace EdgePad
{
    /// <summary>
    /// 搜索框和下拉列表合二为一：点开就是完整列表，输入即过滤（支持模糊匹配 / 拼音首字母），
    /// ↑↓ 移动、Enter 或单击确认，Esc 取消。给动作绑定对话框用。
    /// </summary>
    public sealed class SearchCombo : Grid
    {
        public sealed class Item
        {
            public readonly string Tag;
            public readonly string Name;
            public readonly string Keys;   // 额外的搜索词（拼音首字母等）

            public Item(string tag, string name, string keys = null)
            {
                Tag = tag;
                Name = name;
                Keys = keys ?? "";
            }
        }

        private static readonly Brush BoxBg = new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x23));
        private static readonly Brush BoxLine = new SolidColorBrush(Color.FromRgb(0x2B, 0x2E, 0x43));
        private static readonly Brush AccentLine = new SolidColorBrush(Color.FromRgb(0x8B, 0x6E, 0xFF));
        private static readonly Brush RowFg = new SolidColorBrush(Color.FromRgb(0xD7, 0xDA, 0xE6));
        private static readonly Brush RowHiFg = new SolidColorBrush(Color.FromRgb(0xC4, 0xB5, 0xFD));
        private static readonly Brush RowHiBg = new SolidColorBrush(Color.FromRgb(0x2C, 0x24, 0x4E));
        private static readonly Brush DimFg = new SolidColorBrush(Color.FromRgb(0x6F, 0x74, 0x8B));

        private readonly List<Item> _all = new List<Item>();
        private List<Item> _shown = new List<Item>();
        private readonly TextBox _input;
        private readonly Border _box;
        private readonly Border _chevronHost;
        private readonly Popup _popup;
        private readonly StackPanel _rows = new StackPanel();
        private readonly ScrollViewer _scroll;

        private int _highlight = -1;
        private bool _updating;
        private string _selectedTag = "__none";
        private string _selectedName = "";
        private string _lastCommittedTag = "__none";

        public event Action SelectionChanged;

        public string SelectedTag { get { return _selectedTag; } }
        public string SelectedName { get { return _selectedName; } }
        public bool HasSelection { get { return _selectedTag != IdNoResult; } }

        private const string IdNoResult = "__noresult";

        public SearchCombo()
        {
            Height = 34;
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

            _box = new Border
            {
                Background = BoxBg,
                BorderBrush = BoxLine,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8)
            };
            SetColumnSpan(_box, 2);
            Children.Add(_box);

            _input = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 0, 4, 0),
                FontSize = 12.5,
                VerticalContentAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0xF1, 0xF7))
            };
            _input.GotFocus += (s, e) =>
            {
                _box.BorderBrush = AccentLine;
                _input.SelectAll();
            };
            _input.LostFocus += (s, e) =>
            {
                _box.BorderBrush = BoxLine;
                CommitDisplay();
                _popup.IsOpen = false;
            };
            _input.TextChanged += OnTextChanged;
            _input.PreviewKeyDown += OnKeyDown;
            _input.PreviewMouseLeftButtonDown += (s, e) => QueueOpen();
            SetColumn(_input, 0);
            Children.Add(_input);

            var chevron = new TextBlock
            {
                Text = "▾",
                Foreground = DimFg,
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _chevronHost = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            _chevronHost.Child = chevron;
            _chevronHost.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                if (_popup.IsOpen)
                {
                    CommitDisplay();
                    _popup.IsOpen = false;
                }
                else
                {
                    _input.Focus();
                    _input.SelectAll();
                    QueueOpen();
                }
            };
            _chevronHost.MouseEnter += (s, e) => chevron.Foreground = RowHiFg;
            _chevronHost.MouseLeave += (s, e) => chevron.Foreground = DimFg;
            SetColumn(_chevronHost, 1);
            Children.Add(_chevronHost);

            _scroll = new ScrollViewer
            {
                Content = _rows,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 260
            };

            var shell = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x12, 0x13, 0x1B)),
                BorderBrush = BoxLine,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(4),
                Child = _scroll,
                Effect = new DropShadowEffect
                {
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Opacity = 0.45,
                    Color = Colors.Black
                }
            };

            _popup = new Popup
            {
                PlacementTarget = this,
                Placement = PlacementMode.Bottom,
                VerticalOffset = 4,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
                Child = shell
            };
            _popup.Closed += (s, e) => CommitDisplay();
        }

        public void SetItems(IEnumerable<Item> items)
        {
            _all.Clear();
            foreach (var it in items) if (it != null) _all.Add(it);
            SetSelection("__none");
        }

        public void SetSelection(string tag)
        {
            Item found = null;
            foreach (var it in _all)
            {
                if (string.Equals(it.Tag, tag, StringComparison.Ordinal)) { found = it; break; }
            }
            if (found == null) found = _all.Count > 0 ? _all[0] : null;

            _selectedTag = found != null ? found.Tag : "__none";
            _selectedName = found != null ? found.Name : "";
            _lastCommittedTag = _selectedTag;
            SetText(_selectedName);
            _popup.IsOpen = false;
            Raise();
        }

        private void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_updating) return;
            if (!_popup.IsOpen) OpenPopup();
            Rebuild(_input.Text ?? "");
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Down:
                    e.Handled = true;
                    if (!_popup.IsOpen) OpenAll();
                    else Move(1);
                    break;

                case Key.Up:
                    e.Handled = true;
                    if (!_popup.IsOpen) OpenAll();
                    else Move(-1);
                    break;

                case Key.Enter:
                    e.Handled = true;
                    Commit();
                    break;

                case Key.Escape:
                    e.Handled = true;
                    Revert();
                    break;

                case Key.Tab:
                    CommitDisplay();
                    _popup.IsOpen = false;
                    break;
            }
        }

        private void OpenAll()
        {
            if (_all.Count == 0) return;
            if (!_popup.IsOpen) OpenPopup();
            Rebuild("");
        }

        /// <summary>
        /// 第一次点击就同步开 Popup 时，对话框可能还没完成激活，Popup 的 owner 会落到主窗口；
        /// 主窗口被模态对话框禁用后，列表看起来就在对话框后面、点不动。
        /// 推迟到本次鼠标事件处理完、对话框激活以后再开。
        /// </summary>
        private void QueueOpen()
        {
            if (_popup.IsOpen) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                var win = Window.GetWindow(this);
                if (win != null && !win.IsActive) win.Activate();
                _input.Focus();
                OpenAll();
            }));
        }

        private void OpenPopup()
        {
            _popup.Width = Math.Max(260, ActualWidth);
            _popup.IsOpen = true;
            EnsurePopupOwner();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(EnsurePopupOwner));
            if (!_input.IsKeyboardFocusWithin) _input.Focus();
        }

        /// <summary>
        /// 兜底：把 Popup 的 Win32 owner 强制设成动作对话框本身。
        /// 如果它被归到主窗口，模态对话框会把主窗口禁用，列表就会变灰、沉到对话框后面点不中。
        /// </summary>
        private void EnsurePopupOwner()
        {
            var win = Window.GetWindow(this);
            if (win == null) return;

            var source = PresentationSource.FromVisual(_popup.Child) as HwndSource;
            if (source == null) return;

            IntPtr owner = new WindowInteropHelper(win).Handle;
            if (owner == IntPtr.Zero) return;

            IntPtr current = Native.GetWindow(source.Handle, 4);   // GW_OWNER
            if (current == owner) return;

            Native.SetWindowLongPtr(source.Handle, -8, owner);     // GWL_HWNDPARENT
            Native.SetWindowPos(source.Handle, IntPtr.Zero, 0, 0, 0, 0,
                                0x0001 | 0x0002 | 0x0010);          // NOSIZE | NOMOVE | NOACTIVATE
        }

        private void Move(int delta)
        {
            if (_shown.Count == 0) return;
            int start = _highlight < 0 ? 0 : _highlight;
            int next = (start + delta) % _shown.Count;
            if (next < 0) next += _shown.Count;
            Highlight(next);
        }

        private void Rebuild(string query)
        {
            string q = Normalize(query);
            List<Item> list = new List<Item>();

            if (q.Length == 0)
            {
                list.AddRange(_all);
            }
            else
            {
                var scored = new List<Scored>();
                for (int i = 0; i < _all.Count; i++)
                {
                    var it = _all[i];
                    int score = Math.Max(Score(q, it.Name), Math.Max(Score(q, it.Tag), Score(q, it.Keys)));
                    if (score > 0) scored.Add(new Scored { Item = it, Score = score, Order = i });
                }
                scored.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Order.CompareTo(b.Order));
                foreach (var s in scored) list.Add(s.Item);
            }

            _shown = list;
            _rows.Children.Clear();

            if (list.Count == 0)
            {
                _rows.Children.Add(new Border
                {
                    Padding = new Thickness(10, 8, 10, 8),
                    Child = new TextBlock
                    {
                        Text = "没有匹配的动作",
                        Foreground = DimFg,
                        FontSize = 12
                    }
                });
                _highlight = -1;
                SetSelected(IdNoResult, "");
                return;
            }

            int pick = 0;
            if (q.Length == 0)
            {
                string prefer = string.IsNullOrEmpty(_lastCommittedTag) ? _selectedTag : _lastCommittedTag;
                for (int i = 0; i < list.Count; i++)
                {
                    if (string.Equals(list[i].Tag, prefer, StringComparison.Ordinal)) { pick = i; break; }
                }
            }

            for (int i = 0; i < list.Count; i++)
            {
                int index = i;
                var item = list[i];
                var text = new TextBlock { Text = item.Name, Foreground = RowFg, FontSize = 12.5 };
                var row = new Border
                {
                    Background = Brushes.Transparent,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(2, 1, 2, 1),
                    Cursor = Cursors.Hand,
                    Child = text
                };
                row.MouseEnter += (s, e) => Highlight(index);
                row.MouseLeftButtonDown += (s, e) => { Highlight(index); Commit(); e.Handled = true; };
                _rows.Children.Add(row);
            }

            Highlight(pick);
        }

        private void Highlight(int index)
        {
            if (index < 0 || index >= _shown.Count) return;
            for (int i = 0; i < _rows.Children.Count && i < _shown.Count; i++)
            {
                var row = _rows.Children[i] as Border;
                if (row == null) continue;
                bool on = i == index;
                row.Background = on ? RowHiBg : Brushes.Transparent;
                var text = row.Child as TextBlock;
                if (text != null) text.Foreground = on ? RowHiFg : RowFg;
            }

            _highlight = index;
            var item = _shown[index];
            SetSelected(item.Tag, item.Name);
            try { var el = _rows.Children[index] as FrameworkElement; if (el != null) el.BringIntoView(); } catch { }
        }

        private void SetSelected(string tag, string name)
        {
            bool changed = !string.Equals(_selectedTag, tag, StringComparison.Ordinal)
                           || !string.Equals(_selectedName, name, StringComparison.Ordinal);
            _selectedTag = tag;
            _selectedName = name;
            if (changed) Raise();
        }

        private void Commit()
        {
            if (_highlight < 0 || _highlight >= _shown.Count) return;
            var item = _shown[_highlight];
            _selectedTag = item.Tag;
            _selectedName = item.Name;
            _lastCommittedTag = item.Tag;
            SetText(item.Name);
            Raise();
            _popup.IsOpen = false;
        }

        private void CommitDisplay()
        {
            if (_updating) return;
            if (string.Equals(_selectedTag, IdNoResult, StringComparison.Ordinal)) return;
            if (string.IsNullOrEmpty(_selectedName)) return;
            _lastCommittedTag = _selectedTag;
            if (!string.Equals(_input.Text, _selectedName, StringComparison.Ordinal)) SetText(_selectedName);
        }

        /// <summary>Esc：放弃当前搜索，回到上一次确认的选择。</summary>
        private void Revert()
        {
            Item found = null;
            foreach (var it in _all)
            {
                if (string.Equals(it.Tag, _lastCommittedTag, StringComparison.Ordinal)) { found = it; break; }
            }
            if (found != null)
            {
                _selectedTag = found.Tag;
                _selectedName = found.Name;
                SetText(found.Name);
                Raise();
            }
            _popup.IsOpen = false;
        }

        private void SetText(string text)
        {
            _updating = true;
            _input.Text = text ?? "";
            _updating = false;
        }

        private void Raise()
        {
            try { var h = SelectionChanged; if (h != null) h(); } catch { }
        }

        private sealed class Scored
        {
            public Item Item;
            public int Score;
            public int Order;
        }

        private static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (char.IsWhiteSpace(c)) continue;
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>
        /// 模糊匹配打分：完全相等 > 前缀 > 包含 > 按顺序的子序列（允许跳字）。
        /// 中文靠包含匹配，拼音靠 Item.Keys 匹配。
        /// </summary>
        private static int Score(string q, string text)
        {
            if (q.Length == 0) return 1;
            string hay = Normalize(text);
            if (hay.Length == 0) return 0;

            if (hay == q) return 1000;
            int idx = hay.IndexOf(q, StringComparison.Ordinal);
            if (idx == 0) return 920;
            if (idx > 0) return 860 - Math.Min(idx, 200);

            int pos = 0, gaps = 0;
            foreach (char c in q)
            {
                int found = hay.IndexOf(c, pos);
                if (found < 0) return 0;
                gaps += found - pos;
                pos = found + 1;
            }
            return Math.Max(1, 500 - gaps * 2);
        }
    }
}
