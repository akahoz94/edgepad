using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        private readonly ComboBox _platform = new ComboBox();
        private readonly TextBox _server = new TextBox();
        private readonly StackPanel _serverPanel = new StackPanel();
        private readonly TextBlock _serverLabel = new TextBlock();
        private readonly TextBlock _pathHint = new TextBlock();
        private readonly StackPanel _jianguoyunHelp = new StackPanel();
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
            stack.Children.Add(Hint("选平台、填账号即可。云端没有 EdgePad 文件夹会自动创建，并把方案保存为 EdgePad/profile.json；「同步」按动作合并，「上传本地 / 下载远端」是覆盖。", 3));

            stack.Children.Add(new TextBlock { Text = "", Height = 8 });
            stack.Children.Add(Label("平台"));
            _platform.Height = 32;
            _platform.FontSize = 12;
            _platform.Items.Add(PlatformItem("坚果云（dav.jianguoyun.com）", "jianguoyun"));
            _platform.Items.Add(PlatformItem("Nextcloud / ownCloud", "nextcloud"));
            _platform.Items.Add(PlatformItem("其他 WebDAV（自定义目录）", "custom"));
            _platform.SelectionChanged += (s, e) => UpdatePlatformUi();
            stack.Children.Add(_platform);

            _serverPanel.Margin = new Thickness(0, 8, 0, 0);
            _serverLabel.Text = "服务器地址";
            _serverLabel.FontSize = 11.5;
            _serverLabel.Foreground = new SolidColorBrush(Color.FromRgb(0xA3, 0xA8, 0xBD));
            _serverLabel.Margin = new Thickness(0, 0, 0, 4);
            _serverPanel.Children.Add(_serverLabel);
            _server.Height = 32;
            _server.FontSize = 12;
            _server.TextChanged += (s, e) => UpdatePathHint();
            _serverPanel.Children.Add(_server);
            stack.Children.Add(_serverPanel);

            var account = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            account.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            account.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            account.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var userStack = new StackPanel();
            userStack.Children.Add(Label("用户名"));
            _user.Height = 32;
            _user.FontSize = 12;
            _user.Text = _settings.WebDavUser ?? "";
            _user.TextChanged += (s, e) => UpdatePathHint();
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

            _pathHint.FontSize = 11;
            _pathHint.Foreground = new SolidColorBrush(Color.FromRgb(0x6F, 0x74, 0x8B));
            _pathHint.TextWrapping = TextWrapping.Wrap;
            _pathHint.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(_pathHint);

            _jianguoyunHelp.Margin = new Thickness(0, 6, 0, 0);
            _jianguoyunHelp.Children.Add(new TextBlock
            {
                Text = "坚果云 WebDAV 要用「应用密码」，不是登录密码：网页版 → 账户信息 → 安全选项 → 第三方应用管理 → 添加应用密码。",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0xD6, 0xBD, 0x8A)),
                TextWrapping = TextWrapping.Wrap
            });
            var helpBtn = new Button
            {
                Content = "查看坚果云帮助",
                Style = (Style)Application.Current.FindResource("GhostButton"),
                Padding = new Thickness(12, 4, 12, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 6, 0, 0)
            };
            helpBtn.Click += (s, e) => OpenJianguoyunHelp();
            _jianguoyunHelp.Children.Add(helpBtn);
            stack.Children.Add(_jianguoyunHelp);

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

            LoadPlatformAndServer();
            UpdatePlatformUi();

            return Card(stack);
        }

        private static ComboBoxItem PlatformItem(string text, string tag)
        {
            return new ComboBoxItem { Content = text, Tag = tag };
        }

        private void LoadPlatformAndServer()
        {
            string platform = (_settings.WebDavPlatform ?? "").Trim();
            if (string.IsNullOrEmpty(platform))
            {
                string legacy = (_settings.WebDavUrl ?? "").Trim();
                if (legacy.IndexOf("jianguoyun.com", StringComparison.OrdinalIgnoreCase) >= 0) platform = "jianguoyun";
                else if (legacy.IndexOf("/remote.php/dav/files/", StringComparison.OrdinalIgnoreCase) >= 0) platform = "nextcloud";
                else platform = legacy.Length == 0 ? "jianguoyun" : "custom";
            }

            bool found = false;
            foreach (ComboBoxItem it in _platform.Items)
            {
                if ((it.Tag as string) == platform) { _platform.SelectedItem = it; found = true; break; }
            }
            if (!found) _platform.SelectedIndex = 0;

            string server = (_settings.WebDavServer ?? "").Trim();
            string old = (_settings.WebDavUrl ?? "").Trim();
            if (string.IsNullOrEmpty(server) && old.Length > 0)
            {
                if (platform == "nextcloud")
                {
                    int idx = old.IndexOf("/remote.php/dav/files/", StringComparison.OrdinalIgnoreCase);
                    if (idx > 0) server = old.Substring(0, idx);
                    else
                    {
                        Uri uri;
                        if (Uri.TryCreate(old, UriKind.Absolute, out uri)) server = uri.GetLeftPart(UriPartial.Authority);
                    }
                }
                else if (platform == "custom")
                {
                    string t = old.TrimEnd('/');
                    if (t.EndsWith("/EdgePad/profile.json", StringComparison.OrdinalIgnoreCase))
                        t = t.Substring(0, t.Length - "/EdgePad/profile.json".Length);
                    else if (t.EndsWith("/profile.json", StringComparison.OrdinalIgnoreCase))
                        t = t.Substring(0, t.Length - "/profile.json".Length);
                    server = t.TrimEnd('/');
                }
            }
            _server.Text = server;
        }

        private string SelectedPlatform()
        {
            var item = _platform.SelectedItem as ComboBoxItem;
            return item != null && item.Tag is string ? (string)item.Tag : "jianguoyun";
        }

        private void UpdatePlatformUi()
        {
            string platform = SelectedPlatform();
            _serverPanel.Visibility = platform == "jianguoyun" ? Visibility.Collapsed : Visibility.Visible;
            _serverLabel.Text = platform == "nextcloud"
                ? "服务器地址（例如 https://cloud.example.com）"
                : "WebDAV 目录地址（例如 https://dav.example.com/dav/）";
            _jianguoyunHelp.Visibility = platform == "jianguoyun" ? Visibility.Visible : Visibility.Collapsed;
            UpdatePathHint();
        }

        private static void OpenJianguoyunHelp()
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://help.jianguoyun.com/?tag=webdav") { UseShellExecute = true });
            }
            catch { }
        }

        private void UpdatePathHint()
        {
            string folder, file, error;
            if (TryBuildTarget(out folder, out file, out error))
                _pathHint.Text = "云端文件：" + file + "（不存在时自动创建 EdgePad 文件夹）";
            else
                _pathHint.Text = string.IsNullOrEmpty(error) ? "填写完整后显示云端文件路径" : error;
        }

        private bool TryBuildTarget(out string folder, out string file, out string error)
        {
            folder = null;
            file = null;
            error = null;
            string platform = SelectedPlatform();
            string baseUrl;

            if (platform == "jianguoyun")
            {
                baseUrl = "https://dav.jianguoyun.com/dav/";
            }
            else if (platform == "nextcloud")
            {
                string server = (_server.Text ?? "").Trim().TrimEnd('/');
                Uri uri;
                if (!Uri.TryCreate(server, UriKind.Absolute, out uri)
                    || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    error = "请填写 Nextcloud 服务器地址（https://...）";
                    return false;
                }
                if (User().Length == 0)
                {
                    error = "Nextcloud 需要用户名来拼云端目录";
                    return false;
                }

                if (server.IndexOf("/remote.php/dav/files/", StringComparison.OrdinalIgnoreCase) >= 0)
                    baseUrl = server + "/";
                else
                    baseUrl = server + "/remote.php/dav/files/" + Uri.EscapeDataString(User()) + "/";
            }
            else
            {
                string server = (_server.Text ?? "").Trim();
                Uri uri;
                if (!Uri.TryCreate(server, UriKind.Absolute, out uri)
                    || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    error = "请填写完整的 WebDAV 目录地址";
                    return false;
                }
                baseUrl = server;
            }

            baseUrl = baseUrl.TrimEnd('/') + "/";
            if (baseUrl.EndsWith("/profile.json", StringComparison.OrdinalIgnoreCase))
                baseUrl = baseUrl.Substring(0, baseUrl.Length - "/profile.json".Length);
            if (!baseUrl.EndsWith("/")) baseUrl += "/";

            folder = baseUrl.EndsWith("/EdgePad/", StringComparison.OrdinalIgnoreCase)
                ? baseUrl
                : baseUrl + "EdgePad/";
            file = folder + "profile.json";
            return true;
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
            RunWebDav(async (folder, file) =>
            {
                SetStatus("正在连接…", null);
                bool exists = await WebDav.TestAsync(file, User(), Password());
                SetStatus(exists ? "连接成功：认证通过，云端已有 EdgePad/profile.json" : "连接成功：认证通过；云端还没有方案，点「同步」会自动创建 EdgePad 文件夹", true);
            });
        }

        private void UploadLocal()
        {
            RunWebDav(async (folder, file) =>
            {
                SetStatus("正在创建目录并上传…", null);
                bool created = await WebDav.EnsureCollectionAsync(folder, User(), Password());
                var profile = GestureProfile.FromSettings(_settings, LocalStamp());
                profile.SavedAt = DateTime.UtcNow;
                await WebDav.UploadAsync(file, User(), Password(), profile.ToJson());
                SetStatus((created ? "已创建 EdgePad 文件夹并上传" : "已上传到云端") + "（" + profile.Bindings.Count + " 个动作）", true);
            });
        }

        private void DownloadRemote()
        {
            RunWebDav(async (folder, file) =>
            {
                SetStatus("正在下载…", null);
                string json = await WebDav.DownloadAsync(file, User(), Password());
                if (string.IsNullOrEmpty(json))
                {
                    SetStatus("云端还没有 EdgePad/profile.json", false);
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
            RunWebDav(async (folder, file) =>
            {
                SetStatus("正在检查云端…", null);
                bool created = await WebDav.EnsureCollectionAsync(folder, User(), Password());
                if (created)
                {
                    var fresh = GestureProfile.FromSettings(_settings, DateTime.UtcNow);
                    await WebDav.UploadAsync(file, User(), Password(), fresh.ToJson());
                    SetStatus("云端没有 EdgePad 文件夹，已创建并上传本地方案", true);
                    return;
                }

                string json = await WebDav.DownloadAsync(file, User(), Password());
                if (string.IsNullOrEmpty(json))
                {
                    await UploadLocalAsync(folder, file);
                    SetStatus("云端还没有方案，已上传本地方案", true);
                    return;
                }

                var remote = GestureProfile.Parse(json);
                var local = GestureProfile.FromSettings(_settings, LocalStamp());

                if (GestureProfile.SameContent(local, remote))
                {
                    SetStatus("云端与本地已是最新", true);
                    return;
                }

                int adopted, kept;
                var merged = GestureProfile.Merge(local, remote, out adopted, out kept);

                merged.ApplyTo(_settings);
                _settings.SaveWithTimestamp(DateTime.UtcNow);
                try { var h = _onApplied; if (h != null) h(); } catch { }

                if (!GestureProfile.SameContent(merged, remote))
                    await WebDav.UploadAsync(file, User(), Password(), merged.ToJson());

                string msg = adopted > 0 ? "已合并：采用云端 " + adopted + " 项" : "已合并";
                if (kept > 0) msg += "，保留本地 " + kept + " 项冲突";
                SetStatus(msg + "，并已同步", true);
            });
        }

        private async Task UploadLocalAsync(string folder, string file)
        {
            await WebDav.EnsureCollectionAsync(folder, User(), Password());
            var profile = GestureProfile.FromSettings(_settings, DateTime.UtcNow);
            await WebDav.UploadAsync(file, User(), Password(), profile.ToJson());
        }

        private void RunWebDav(Func<string, string, Task> action)
        {
            if (_busy) return;
            string folder, file, error;
            if (!TryBuildTarget(out folder, out file, out error))
            {
                SetStatus(error, false);
                return;
            }

            SaveCredentials();
            SetBusy(true);
            _ = RunWebDavCore(folder, file, action);
        }

        private async Task RunWebDavCore(string folder, string file, Func<string, string, Task> action)
        {
            try
            {
                await action(folder, file);
            }
            catch (ProfileException ex)
            {
                SetStatus("方案解析失败：" + ex.Message, false);
            }
            catch (WebDavException ex)
            {
                string msg = ex.Message;
                if (SelectedPlatform() == "jianguoyun"
                    && msg.IndexOf("认证", StringComparison.Ordinal) >= 0)
                {
                    msg += "\n坚果云要用「应用密码」：网页版 → 账户信息 → 安全选项 → 第三方应用管理 → 添加应用密码。登录密码会一直返回 401。";
                    try { _pass.Focus(); } catch { }
                }
                SetStatus(msg, false);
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
                _settings.WebDavPlatform = SelectedPlatform();
                _settings.WebDavServer = (_server.Text ?? "").Trim();
                _settings.WebDavUser = User();
                _settings.WebDavPassword = Secret.Protect(Password());

                string folder, file, error;
                _settings.WebDavUrl = TryBuildTarget(out folder, out file, out error) ? file : "";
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
