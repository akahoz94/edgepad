using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace EdgePad
{
    /// <summary>
    /// 恢复默认设置的深色主题确认弹窗，替代原生 MessageBox，支持一键先导出备份。
    /// </summary>
    public sealed class ResetConfirmDialog : Window
    {
        private readonly Settings _settings;
        private readonly TextBlock _exportStatus = new TextBlock();
        private Button _cancelBtn;

        private ResetConfirmDialog(Window owner, Settings settings)
        {
            _settings = settings;

            Title = "恢复默认设置";
            Owner = owner;
            Width = 468;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(0x10, 0x11, 0x18));
            Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0xF1, 0xF7));

            SourceInitialized += (s, e) => ActionDialog.ApplyDarkTitleBar(this);
            Loaded += (s, e) => _cancelBtn?.Focus();
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    DialogResult = false;
                    Close();
                    e.Handled = true;
                }
            };

            BuildUi();
        }

        public static bool Show(Window owner, Settings settings)
        {
            var dlg = new ResetConfirmDialog(owner, settings);
            return dlg.ShowDialog() == true;
        }

        private void BuildUi()
        {
            var root = new StackPanel();
            var shell = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x10, 0x11, 0x18)),
                Padding = new Thickness(22, 20, 22, 20),
                Child = root
            };

            // 顶部标题与警告图标
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var iconBadge = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x20, 0x10)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x69, 0x4B, 0x1A)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = BuildWarningIcon()
            };
            DockPanel.SetDock(iconBadge, Dock.Left);
            header.Children.Add(iconBadge);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = "确认恢复默认设置？",
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0xF1, 0xF7))
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = "此操作将把当前手势方案还原为初始状态",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6F, 0x74, 0x8B)),
                Margin = new Thickness(0, 3, 0, 0)
            });
            header.Children.Add(titleStack);
            root.Children.Add(header);

            // 影响范围卡片（将重置 / 会保留）
            var impactCard = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x23)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x23, 0x26, 0x38)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var impactStack = new StackPanel();
            impactStack.Children.Add(BuildImpactRow(
                "将重置",
                Color.FromRgb(0x2B, 0x20, 0x10),
                Color.FromRgb(0x69, 0x4B, 0x1A),
                Color.FromRgb(0xFC, 0xD3, 0x4D),
                "当前手势映射、触发阈值及各手势开关，恢复为初始设置。",
                Color.FromRgb(0xEF, 0xF1, 0xF7)));

            impactStack.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x26, 0x38)),
                Margin = new Thickness(0, 10, 0, 10)
            });

            impactStack.Children.Add(BuildImpactRow(
                "会保留",
                Color.FromRgb(0x11, 0x27, 0x20),
                Color.FromRgb(0x1F, 0x57, 0x44),
                Color.FromRgb(0x34, 0xD3, 0x99),
                "WebDAV 同步配置、开机自启、托盘与更新设置不受影响。",
                Color.FromRgb(0xA3, 0xA8, 0xBD)));

            impactCard.Child = impactStack;
            root.Children.Add(impactCard);

            // 自动备份提示条
            var backupBox = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x20)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x23, 0x26, 0x38)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 16)
            };
            var backupRow = new DockPanel();
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = new SolidColorBrush(Color.FromRgb(0x8B, 0x6E, 0xFF)),
                Margin = new Thickness(0, 5, 9, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            DockPanel.SetDock(dot, Dock.Left);
            backupRow.Children.Add(dot);
            backupRow.Children.Add(new TextBlock
            {
                Text = "恢复前会自动备份当前配置到 EdgePad 配置目录；也可以先点左下角手动导出方案文件。",
                FontSize = 11.5,
                LineHeight = 18,
                Foreground = new SolidColorBrush(Color.FromRgb(0xA3, 0xA8, 0xBD)),
                TextWrapping = TextWrapping.Wrap
            });
            backupBox.Child = backupRow;
            root.Children.Add(backupBox);

            // 导出备份后的内联状态反馈
            _exportStatus.FontSize = 11.5;
            _exportStatus.TextWrapping = TextWrapping.Wrap;
            _exportStatus.Margin = new Thickness(2, -8, 2, 12);
            _exportStatus.Visibility = Visibility.Collapsed;
            root.Children.Add(_exportStatus);

            // 底部按钮栏
            var btnRow = new DockPanel { LastChildFill = false };

            if (_settings != null)
            {
                var exportBtn = new Button
                {
                    Content = "先导出备份…",
                    Style = (Style)Application.Current.FindResource("GhostButton"),
                    Padding = new Thickness(12, 6, 12, 6)
                };
                exportBtn.Click += (s, e) => ExportBackup();
                DockPanel.SetDock(exportBtn, Dock.Left);
                btnRow.Children.Add(exportBtn);
            }

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };

            _cancelBtn = new Button
            {
                Content = "取消",
                Style = (Style)Application.Current.FindResource("GhostButton"),
                Padding = new Thickness(16, 6, 16, 6),
                Margin = new Thickness(0, 0, 8, 0),
                IsCancel = true
            };
            _cancelBtn.Click += (s, e) => { DialogResult = false; Close(); };

            var confirmBtn = new Button
            {
                Content = "恢复默认",
                Style = (Style)Application.Current.FindResource("WarnButton"),
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Padding = new Thickness(16, 6, 16, 6)
            };
            confirmBtn.Click += (s, e) => { DialogResult = true; Close(); };

            rightBtns.Children.Add(_cancelBtn);
            rightBtns.Children.Add(confirmBtn);
            DockPanel.SetDock(rightBtns, Dock.Right);
            btnRow.Children.Add(rightBtns);
            root.Children.Add(btnRow);

            Content = shell;
        }

        private static UIElement BuildWarningIcon()
        {
            var canvas = new Canvas
            {
                Width = 18,
                Height = 18,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var amber = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));

            canvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 9,2 L 16.6,15.2 A 1,1 0 0 1 15.7,16.7 L 2.3,16.7 A 1,1 0 0 1 1.4,15.2 Z"),
                Stroke = amber,
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round
            });
            canvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 9,6.8 L 9,11.2"),
                Stroke = amber,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            var dot = new Ellipse { Width = 2.1, Height = 2.1, Fill = amber };
            Canvas.SetLeft(dot, 7.95);
            Canvas.SetTop(dot, 13.0);
            canvas.Children.Add(dot);

            return canvas;
        }

        private static DockPanel BuildImpactRow(
            string tag, Color tagBg, Color tagBorder, Color tagFg,
            string desc, Color descFg)
        {
            var row = new DockPanel();
            var pill = new Border
            {
                Background = new SolidColorBrush(tagBg),
                BorderBrush = new SolidColorBrush(tagBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 1, 10, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = tag,
                    FontSize = 11,
                    FontWeight = FontWeights.Medium,
                    Foreground = new SolidColorBrush(tagFg)
                }
            };
            DockPanel.SetDock(pill, Dock.Left);
            row.Children.Add(pill);

            row.Children.Add(new TextBlock
            {
                Text = desc,
                FontSize = 12,
                LineHeight = 19,
                Foreground = new SolidColorBrush(descFg),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            });
            return row;
        }

        private void ExportBackup()
        {
            var dlg = new SaveFileDialog
            {
                Title = "导出手势方案",
                Filter = "EdgePad 方案 (*.json)|*.json|所有文件 (*.*)|*.*",
                DefaultExt = ".json",
                AddExtension = true,
                FileName = "edgepad-profile-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".json"
            };
            if (dlg.ShowDialog(this) != true) return;

            try
            {
                var stamp = _settings.ProfileSavedAt == default(DateTime) ? DateTime.UtcNow : _settings.ProfileSavedAt;
                var profile = GestureProfile.FromSettings(_settings, stamp);
                File.WriteAllText(dlg.FileName, profile.ToJson(), new UTF8Encoding(false));
                _exportStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
                _exportStatus.Text = "已导出备份：" + System.IO.Path.GetFileName(dlg.FileName) + "（" + profile.Bindings.Count + " 个动作）";
                _exportStatus.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                _exportStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
                _exportStatus.Text = "导出失败：" + ex.Message;
                _exportStatus.Visibility = Visibility.Visible;
            }
        }
    }
}
