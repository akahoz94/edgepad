using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EdgePad
{
    public sealed class UpdateException : Exception
    {
        public UpdateException(string message) : base(message) { }
    }

    public sealed class UpdateInfo
    {
        public Version Version;
        public string Tag;
        public string Notes;
        public string AssetName;
        public string DownloadUrl;
        public long Size;
        public string Sha256;

        public string VersionText { get { return Version.ToString(3); } }

        public string SizeText
        {
            get
            {
                if (Size <= 0) return "大小未知";
                return (Size / 1048576.0).ToString("0.0") + " MB";
            }
        }
    }

    /// <summary>
    /// GitHub Releases 检查 / 下载 / 原地替换自身。
    ///
    /// 单文件分发下的自更新：新 exe 先落到 %TEMP%，再复制成程序目录里的 EdgePad.update.exe，
    /// 把正在运行的 exe 改名成 EdgePad.old.exe（Windows 允许重命名正在运行的映像，但不允许覆盖 / 删除），
    /// 把新 exe 放回原位，带 --relaunch 启动它，最后本进程退出。新进程起来后会尝试删除 .old。
    /// 任何一步失败都会把改名回滚，保证原来的 exe 还在。
    /// </summary>
    public static class Updates
    {
        private const string Owner = "lyfZhixing";
        private const string Repo = "edgepad";
        public const string ReleasesUrl = "https://github.com/" + Owner + "/" + Repo + "/releases";
        private const string ApiUrl = "https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest";
        private const long MinExeBytes = 64 * 1024;   // 再小就不像 EdgePad.exe 了（单文件版 ~190MB，框架依赖版 apphost ~190KB）

        private static readonly HttpClient Api = CreateClient(TimeSpan.FromSeconds(20));
        private static readonly HttpClient Transfer = CreateClient(Timeout.InfiniteTimeSpan);
        private static Version _current;

        public static Version CurrentVersion
        {
            get
            {
                if (_current == null)
                {
                    var asm = Assembly.GetEntryAssembly();
                    var v = asm != null ? asm.GetName().Version : null;
                    _current = v ?? new Version(0, 0, 0, 0);
                }
                return _current;
            }
        }

        public static string CurrentVersionText { get { return CurrentVersion.ToString(3); } }

        private static HttpClient CreateClient(TimeSpan timeout)
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                AllowAutoRedirect = true
            };
            var client = new HttpClient(handler) { Timeout = timeout };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EdgePad/" + CurrentVersionText);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return client;
        }

        /// <summary>查 GitHub 最新 release。已是最新（或还没有 release）返回 null。</summary>
        public static async Task<UpdateInfo> CheckAsync(CancellationToken ct)
        {
            string url = Environment.GetEnvironmentVariable("EDGEPAD_UPDATE_API");
            if (string.IsNullOrWhiteSpace(url)) url = ApiUrl;

            HttpResponseMessage resp = null;
            try
            {
                resp = await Api.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (resp.StatusCode == HttpStatusCode.NotFound) return null;
                if (resp.StatusCode == (HttpStatusCode)403 || resp.StatusCode == (HttpStatusCode)429)
                    throw new UpdateException("GitHub 接口访问太频繁，请过一会儿再试");
                if (!resp.IsSuccessStatusCode)
                    throw new UpdateException("GitHub 返回 HTTP " + (int)resp.StatusCode);

                string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return ParseRelease(json);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new UpdateException("连接 GitHub 超时");
            }
            catch (HttpRequestException ex)
            {
                throw new UpdateException("无法连接 GitHub（网络或代理问题）：" + ex.Message);
            }
            finally
            {
                if (resp != null) resp.Dispose();
            }
        }

        private static UpdateInfo ParseRelease(string json)
        {
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;

                JsonElement flag;
                if (root.TryGetProperty("draft", out flag) && flag.ValueKind == JsonValueKind.True) return null;
                if (root.TryGetProperty("prerelease", out flag) && flag.ValueKind == JsonValueKind.True) return null;

                string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
                Version version = ParseVersion(tag);
                if (version == null) throw new UpdateException("认不出 Release 版本号：" + tag);
                if (Compare(Normalize(version), Normalize(CurrentVersion)) <= 0) return null;

                string notes = root.TryGetProperty("body", out var b) ? b.GetString() : null;

                JsonElement assets;
                if (!root.TryGetProperty("assets", out assets) || assets.ValueKind != JsonValueKind.Array) return null;

                string name = null, url = null, sha = null;
                long size = 0;
                foreach (var asset in assets.EnumerateArray())
                {
                    string an = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                    if (string.IsNullOrEmpty(an) || !an.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

                    string dl = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    if (string.IsNullOrEmpty(dl)) continue;

                    long sz = 0;
                    JsonElement sizeEl;
                    if (asset.TryGetProperty("size", out sizeEl)) sizeEl.TryGetInt64(out sz);

                    string digest = null;
                    JsonElement digestEl;
                    if (asset.TryGetProperty("digest", out digestEl) && digestEl.ValueKind == JsonValueKind.String)
                        digest = NormalizeDigest(digestEl.GetString());

                    bool exact = string.Equals(an, "EdgePad.exe", StringComparison.OrdinalIgnoreCase);
                    if (name == null || exact)
                    {
                        name = an; url = dl; size = sz; sha = digest;
                        if (exact) break;
                    }
                }

                if (url == null) return null;   // 这个 release 没有可用的 exe 资产

                return new UpdateInfo
                {
                    Version = Normalize(version),
                    Tag = tag,
                    Notes = notes,
                    AssetName = name,
                    DownloadUrl = url,
                    Size = size,
                    Sha256 = sha
                };
            }
        }

        /// <summary>下载并校验更新包，返回本地 exe 路径。已下载且校验过就直接复用。</summary>
        public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<double> progress, CancellationToken ct)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(30));
                var token = timeout.Token;

                string dir = Path.Combine(Path.GetTempPath(), "EdgePadUpdate");
                Directory.CreateDirectory(dir);
                string target = Path.Combine(dir, "EdgePad-" + info.VersionText + ".exe");

                if (File.Exists(target)
                    && await Task.Run(() => VerifyFile(target, info.Size, info.Sha256), token).ConfigureAwait(false))
                    return target;

                string part = target + ".part";
                try { if (File.Exists(part)) File.Delete(part); } catch { }

                using (var request = new HttpRequestMessage(HttpMethod.Get, info.DownloadUrl))
                using (var resp = await Transfer.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode)
                        throw new UpdateException("下载失败：HTTP " + (int)resp.StatusCode);

                    long total = resp.Content.Headers.ContentLength ?? info.Size;
                    using (var src = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                    using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
                    {
                        byte[] buffer = new byte[128 * 1024];
                        long done = 0;
                        int lastPct = -1;
                        int read;
                        while ((read = await src.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0)
                        {
                            await dst.WriteAsync(buffer, 0, read, token).ConfigureAwait(false);
                            done += read;
                            if (total > 0)
                            {
                                int pct = (int)(done * 100 / total);
                                if (pct != lastPct)
                                {
                                    lastPct = pct;
                                    if (progress != null) progress.Report(pct / 100.0);
                                }
                            }
                        }
                    }
                }

                if (!await Task.Run(() => VerifyFile(part, info.Size, info.Sha256), token).ConfigureAwait(false))
                {
                    try { File.Delete(part); } catch { }
                    throw new UpdateException("下载的文件没通过校验（大小 / SHA256 / PE 头不对），已删除");
                }

                try { if (File.Exists(target)) File.Delete(target); } catch { }
                File.Move(part, target);
                return target;
            }
        }

        private static bool VerifyFile(string path, long expectedSize, string expectedSha256)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length < MinExeBytes) return false;
                if (expectedSize > 0 && fi.Length != expectedSize) return false;

                using (var fs = File.OpenRead(path))
                {
                    if (fs.ReadByte() != 'M' || fs.ReadByte() != 'Z') return false;
                }

                if (!string.IsNullOrEmpty(expectedSha256))
                {
                    using (var sha = SHA256.Create())
                    using (var fs = File.OpenRead(path))
                    {
                        string hash = Convert.ToHexString(sha.ComputeHash(fs));
                        if (!hash.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase)) return false;
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>把当前 exe 换成 downloadedPath，并带 --relaunch 启动新版本。成功后调用方应立即退出。</summary>
        public static void ApplyAndRestart(string downloadedPath)
        {
            string exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(downloadedPath))
                throw new UpdateException("找不到要替换的程序文件");

            // 开发时是 dotnet EdgePad.dll；那种情况下 ProcessPath 是 dotnet.exe，绝不能改名
            if (!string.Equals(Path.GetFileName(exe), "EdgePad.exe", StringComparison.OrdinalIgnoreCase))
                throw new UpdateException("当前不是以 EdgePad.exe 运行（可能是开发环境），无法自动替换，请手动下载");

            string dir = Path.GetDirectoryName(exe);
            if (string.IsNullOrEmpty(dir)) throw new UpdateException("拿不到程序所在目录");

            string backup = Path.Combine(dir, "EdgePad.old.exe");
            string staged = Path.Combine(dir, "EdgePad.update.exe");

            try
            {
                if (File.Exists(staged)) File.Delete(staged);
                File.Copy(downloadedPath, staged, true);
            }
            catch (Exception ex)
            {
                throw new UpdateException("写不进程序目录（可能没有权限）：" + ex.Message);
            }

            if (File.Exists(backup))
            {
                try { File.Delete(backup); }
                catch { /* 上一次的旧文件还锁着，改名会失败，下面会给出明确提示 */ }
            }

            try
            {
                MoveWithRetry(exe, backup);   // 运行中的 exe 可以改名，不能覆盖；杀软可能短暂占用，重试几次
            }
            catch (Exception ex)
            {
                try { File.Delete(staged); } catch { }
                throw new UpdateException("替换正在运行的 exe 失败：" + ex.Message);
            }

            try
            {
                MoveWithRetry(staged, exe);
            }
            catch (Exception ex)
            {
                try { File.Move(backup, exe); } catch { }
                try { File.Delete(staged); } catch { }
                throw new UpdateException("写入新版本失败，已回滚：" + ex.Message);
            }

            try
            {
                Process.Start(new ProcessStartInfo(exe)
                {
                    UseShellExecute = true,
                    WorkingDirectory = dir,
                    Arguments = "--relaunch"
                });
            }
            catch (Exception ex)
            {
                throw new UpdateException("文件已换成新版本，但启动失败：" + ex.Message + "\n请手动打开 " + exe);
            }
        }

        /// <summary>启动时清理上一次更新留下的 .old / .update 和临时下载。旧进程可能还没退干净，重试一会儿。</summary>
        public static void CleanUp()
        {
            try
            {
                string exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe)
                    && string.Equals(Path.GetFileName(exe), "EdgePad.exe", StringComparison.OrdinalIgnoreCase))
                {
                    string dir = Path.GetDirectoryName(exe);
                    foreach (var name in new[] { "EdgePad.old.exe", "EdgePad.update.exe" })
                    {
                        string path = Path.Combine(dir, name);
                        for (int i = 0; i < 20 && File.Exists(path); i++)
                        {
                            try { File.Delete(path); break; }
                            catch { Thread.Sleep(500); }
                        }
                    }
                }

                string temp = Path.Combine(Path.GetTempPath(), "EdgePadUpdate");
                if (Directory.Exists(temp))
                {
                    foreach (var pattern in new[] { "*.exe", "*.part" })
                    {
                        foreach (var f in Directory.GetFiles(temp, pattern))
                        {
                            try { File.Delete(f); } catch { }
                        }
                    }
                }
            }
            catch { }
        }

        public static void OpenReleasesPage()
        {
            try
            {
                Process.Start(new ProcessStartInfo(ReleasesUrl) { UseShellExecute = true });
            }
            catch { }
        }

        private static void MoveWithRetry(string from, string to, int attempts = 8)
        {
            Exception last = null;
            for (int i = 0; i < attempts; i++)
            {
                try
                {
                    File.Move(from, to);
                    return;
                }
                catch (IOException ex) { last = ex; }
                catch (UnauthorizedAccessException ex) { last = ex; }
                Thread.Sleep(250);
            }
            throw last ?? new IOException("移动文件失败");
        }

        private static Version ParseVersion(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            string s = tag.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            Version v;
            return Version.TryParse(s, out v) ? v : null;
        }

        private static Version Normalize(Version v)
        {
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
        }

        private static int Compare(Version a, Version b)
        {
            return a.CompareTo(b);
        }

        private static string NormalizeDigest(string digest)
        {
            if (string.IsNullOrEmpty(digest)) return null;
            int colon = digest.IndexOf(':');
            return colon >= 0 ? digest.Substring(colon + 1) : digest;
        }
    }
}
