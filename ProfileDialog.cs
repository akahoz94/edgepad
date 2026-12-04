using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace EdgePad
{
    /// <summary>
    /// 配置方案：本地 JSON 导入 / 导出 + WebDAV 上传 / 下载 / 同步。
    /// 只操作手势方案（映射和阈值），不碰托盘、开机自启、WebDAV 账号这些机器相关设置。
    /// </summary>
    public sealed class ProfileDialog : Window
    {
        private readonly Settings _settings;
        private readonly Action _onApplied;

        private readonly TextBox _url = new TextBox();
        private readonly TextBox _user = new TextBox();
        private readonly PasswordBox _pass = new PasswordBox();
        private readonly TextBlock _status = new TextBlock();
        private readonly List<Button> _webDavButtons = new List<Button>();

        private bool _busy;

        public ProfileDialog(Settings settings, Action onApplied)
        {
            _settings = settings;
            _onApplied = onApplied;

            Title = "配置方案";
            Width = 620;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromRgb(0x10, 0x11, 0x18));
            Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0xF1, 0xF7));
            SourceInitialized += (s, e) => ActionDialog.ApplyDarkTitleBar(this);

            BuildUi();
            Closing += (s, e) => SaveCredentials();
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

            root.Children.Add(new TextBlock
            {
                Text = "配置方案",
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0xF1, 0xF7))
            });
            root.Children.Add(new TextBlock
            {
                Text = "导出手势映射和阈值，或通过 WebDAV 在多台机器之间同步。",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6F, 0x74, 0x8B)),
                Margin = new Thickness(0, 4, 0, 16)
            });

            root.Children.Add(BuildLocalCard());
            root.Children.Add(BuildWebDavCard());

            var close = new Button
            {
                Content = "关闭",
                Style = (Style)Application.Current.FindResource("GhostButton"),
                Padding = new Thickness(22, 7, 22, 7),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 2, 0, 0)
            };
            close.Click += (s, e) => Close();
            root.Children.Add(close);

            Content = shell;
        }

        private static Border Card(UIElement child)
        {
            return new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x23)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x23, 0x26, 0x38)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 14),
                Child = child
            };
        }

        private static TextBlock SectionTitle(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0xF1, 0xF7))
            };
        }

        private static TextBlock Hint(string text, double top = 4)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6F, 0x74, 0x8B)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, top, 0, 0)
            };
        }

        private static TextBlock Label(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0xA3, 0xA8, 0xBD)),
                Margin = new Thickness(0, 0, 0, 4)
            };
        }

        private Border BuildLocalCard()
        {
            var stack = new StackPanel();
            stack.Children.Add(SectionTitle("本地方案"));
            stack.Children.Add(Hint("把当前手势映射和阈值导出成 JSON 文件，换机器或备份用；导入会覆盖当前映射。", 3));

            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var export = new Button
            {
                Content = "导出到文件…",
                Style = (Style)Application.Current.FindResource("GhostButton"),
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0)
            };
            export.Click += (s, e) => ExportToFile();
            var import = new Button
            {
                Content = "从文件导入…",
                Style = (Style)Application.Current.FindResource("GhostButton"),
                Padding = new Thickness(14, 6, 14, 6)
            };
            import.Click += (s, e) => ImportFromFile();
            row.Children.Add(export);
            row.Children.Add(import);
            stack.Children.Add(row);
            return Card(stack);
        }

        private Border BuildWebDavCard()
        {
            var stack = new StackPanel();
            stack.Children.Add(SectionTitle("WebDAV 同步"));
            stack.Children.Add(Hint("填到文件的完整地址（目录要已经存在），例如 https://dav.jianguoyun.com/dav/EdgePad/profile.json；密码建议用应用专用密码。", 3));

            stack.Children.Add(new TextBlock { Text = "", Height = 8 });
            stack.Children.Add(Label("服务器文件地址"));
            _url.Height = 32;
            _url.FontSize = 12;
            _url.Text = _settings.WebDavUrl ?? "";
            stack.Children.Add(_url);

            var account = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            account.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            account.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            account.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var userStack = new StackPanel();
            userStack.Children.Add(Label("用户名"));
            _user.Height = 32;
            _user.FontSize = 12;
            _user.Text = _settings.WebDavUser ?? "";
            userStack.Children.Add(_user);
            Grid.SetColumn(userStack, 0);
            account.Children.Add(userStack);

            var passStack = new StackPanel();
            passStack.Children.Add(Label("密码 / 应用密码"));
            _pass.Height = 32;
            _pass.FontSize = 12;
            _pass.Padding = new Thickness(8, 4, 8, 4);
            _pass.VerticalContentAlignment = VerticalAlignment.Center;
            _pass.Password = Secret.Unprotect(_settings.WebDavPassword);
            passStack.Children.Add(_pass);
            Grid.SetColumn(passStack, 2);
            account.Children.Add(passStack);

            stack.Children.Add(account);
            stack.Children.Add(Hint("密码用 Windows DPAPI 加密后保存在本机；换 Windows 账户需要重新填。", 5));

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var test = MakeWebDavButton("测试连接", (s, e) => TestConnection());
            var upload = MakeWebDavButton("上传本地", (s, e) => UploadLocal());
            var download = MakeWebDavButton("下载远端", (s, e) => DownloadRemote());
            var sync = MakeWebDavButton("同步", (s, e) => Sync());
            sync.Style = (Style)Application.Current.FindResource("PrimaryButton");
            sync.Padding = new Thickness(18, 6, 18, 6);
            buttons.Children.Add(test);
            buttons.Children.Add(upload);
            buttons.Children.Add(download);
            buttons.Children.Add(sync);
            stack.Children.Add(buttons);

            _status.Text = "未连接";
            _status.FontSize = 11.5;
            _status.Foreground = new SolidColorBrush(Color.FromRgb(0x6F, 0x74, 0x8B));
            _status.TextWrapping = TextWrapping.Wrap;
            _status.MinHeight = 18;
            _status.Margin = new Thickness(0, 9, 0, 0);
            stack.Children.Add(_status);

            return Card(stack);
        }

        private Button MakeWebDavButton(string text, RoutedEventHandler click)
        {
            var b = new Button
            {
                Content = text,
                Style = (Style)Application.Current.FindResource("GhostButton"),
                Padding = new Thickness(13, 6, 13, 6),
                Margin = new Thickness(0, 0, 8, 0)
            };
            b.Click += click;
            _webDavButtons.Add(b);
            return b;
        }

        // ---------------- 本地文件 ----------------

        private void ExportToFile()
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
                var profile = GestureProfile.FromSettings(_settings, LocalStamp());
                File.WriteAllText(dlg.FileName, profile.ToJson(), new UTF8Encoding(false));
                SetStatus("已导出到 " + Path.GetFileName(dlg.FileName) + "（" + profile.Bindings.Count + " 个动作）", true);
            }
            catch (Exception ex)
            {
                SetStatus("导出失败：" + ex.Message, false);
            }
        }

        private void ImportFromFile()
        {
            var dlg = new OpenFileDialog
            {
                Title = "导入手势方案",
                Filter = "EdgePad 方案 (*.json)|*.json|所有文件 (*.*)|*.*",
                CheckFileExists = true
            };
            if (dlg.ShowDialog(this) != true) return;

            try
            {
                var profile = GestureProfile.Parse(File.ReadAllText(dlg.FileName));
                var answer = MessageBox.Show(this,
                    "方案保存于 " + profile.SavedAt.ToLocalTime().ToString("g")
                    + "，包含 " + profile.Bindings.Count + " 个动作。\n\n"
                    + "导入会覆盖当前手势映射和阈值。只导入你信任的文件。\n\n继续吗？",
                    "导入手势方案", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes) return;

                ApplyProfile(profile, "已从文件导入方案");
            }
            catch (ProfileException ex)
            {
                SetStatus("导入失败：" + ex.Message, false);
            }
            catch (Exception ex)
            {
                SetStatus("导入失败：" + ex.Message, false);
            }
        }

        // ---------------- WebDAV ----------------

        private void TestConnection()
        {
            RunWebDav(async url =>
            {
                SetStatus("正在连接…", null);
                bool exists = await WebDav.TestAsync(url, User(), Password());
                SetStatus(exists ? "连接成功：云端文件已存在" : "连接成功：服务器可访问，云端还没有方案文件", true);
            });
        }

        private void UploadLocal()
        {
            RunWebDav(async url =>
            {
                SetStatus("正在上传…", null);
                await UploadLocalAsync(url);
            });
        }

        private void DownloadRemote()
        {
            RunWebDav(async url =>
            {
                SetStatus("正在下载…", null);
                string json = await WebDav.DownloadAsync(url, User(), Password());
                if (string.IsNullOrEmpty(json))
                {
                    SetStatus("云端还没有方案文件", false);
                    return;
                }

                var profile = GestureProfile.Parse(json);
                var answer = MessageBox.Show(this,
                    "云端方案保存于 " + profile.SavedAt.ToLocalTime().ToString("g")
                    + "，包含 " + profile.Bindings.Count + " 个动作。\n\n"
                    + "下载会覆盖当前手势映射；方案里的「运行命令」动作会照常执行。\n\n继续吗？",
                    "下载云端方案", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes)
                {
                    SetStatus("已取消下载");
                    return;
                }

                ApplyProfile(profile, "已从云端下载方案");
            });
        }

        private void Sync()
        {
            RunWebDav(async url =>
            {
                SetStatus("正在同步…", null);
                string json = await WebDav.DownloadAsync(url, User(), Password());
                if (string.IsNullOrEmpty(json))
                {
                    await UploadLocalAsync(url);
                    return;
                }

                var remote = GestureProfile.Parse(json);
                var local = GestureProfile.FromSettings(_settings, LocalStamp());

                if (remote.SavedAt > local.SavedAt.AddSeconds(3))
                {
                    var answer = MessageBox.Show(this,
                        "云端方案较新：\n\n云端 " + remote.SavedAt.ToLocalTime().ToString("g")
                        + "\n本地 " + local.SavedAt.ToLocalTime().ToString("g")
                        + "\n\n要用云端覆盖本地吗？（方案里的命令动作会照常执行）",
                        "同步", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (answer == MessageBoxResult.Yes) ApplyProfile(remote, "已用云端方案覆盖本地");
                    else SetStatus("已取消同步");
                }
                else if (local.SavedAt > remote.SavedAt.AddSeconds(3))
                {
                    await UploadLocalAsync(url);
                }
                else
                {
                    SetStatus("云端与本地已是最新（" + remote.SavedAt.ToLocalTime().ToString("g") + "）", true);
                }
            });
        }

        private async Task UploadLocalAsync(string url)
        {
            var profile = GestureProfile.FromSettings(_settings, LocalStamp());
            await WebDav.UploadAsync(url, User(), Password(), profile.ToJson());
            SetStatus("已上传到云端（" + profile.Bindings.Count + " 个动作）", true);
        }

        private void RunWebDav(Func<string, Task> action)
        {
            if (_busy) return;
            string url = (_url.Text ?? "").Trim();
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                SetStatus("请填写完整的 http(s) WebDAV 文件地址", false);
                return;
            }

            SaveCredentials();
            SetBusy(true);
            _ = RunWebDavCore(url, action);
        }

        private async Task RunWebDavCore(string url, Func<string, Task> action)
        {
            try
            {
                await action(url);
            }
            catch (ProfileException ex)
            {
                SetStatus("方案解析失败：" + ex.Message, false);
            }
            catch (WebDavException ex)
            {
                SetStatus(ex.Message, false);
            }
            catch (Exception ex)
            {
                SetStatus("操作失败：" + ex.Message, false);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            foreach (var b in _webDavButtons) b.IsEnabled = !busy;
            Mouse.OverrideCursor = busy ? Cursors.Wait : null;
        }

        // ---------------- 工具 ----------------

        private string User() { return (_user.Text ?? "").Trim(); }
        private string Password() { return _pass.Password ?? ""; }

        private DateTime LocalStamp()
        {
            return _settings.ProfileSavedAt == default(DateTime) ? DateTime.UtcNow : _settings.ProfileSavedAt;
        }

        private void ApplyProfile(GestureProfile profile, string message)
        {
            profile.ApplyTo(_settings);

            // 导入文件里的时间可能异常（未来时间 / 没写），不能让本地方案“被未来”
            DateTime stamp = profile.SavedAt;
            if (stamp == default(DateTime) || stamp > DateTime.UtcNow) stamp = DateTime.UtcNow;
            _settings.SaveWithTimestamp(stamp);

            try { var h = _onApplied; if (h != null) h(); } catch { }
            SetStatus(message + "（" + profile.Bindings.Count + " 个动作）", true);
        }

        private void SaveCredentials()
        {
            try
            {
                _settings.WebDavUrl = (_url.Text ?? "").Trim();
                _settings.WebDavUser = (_user.Text ?? "").Trim();
                _settings.WebDavPassword = Secret.Protect(_pass.Password ?? "");
                _settings.Save();
            }
            catch { }
        }

        private void SetStatus(string text, bool? ok = null)
        {
            _status.Text = text;
            _status.Foreground = new SolidColorBrush(ok == true
                ? Color.FromRgb(0x34, 0xD3, 0x99)
                : ok == false ? Color.FromRgb(0xF5, 0x9E, 0x0B) : Color.FromRgb(0xA3, 0xA8, 0xBD));
        }
    }
}
