using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace EdgePad
{
    public sealed class WebDavException : Exception
    {
        public WebDavException(string message) : base(message) { }
    }

    /// <summary>
    /// 极简 WebDAV 客户端：GET / PUT / HEAD（不支持 HEAD 时用 PROPFIND 探测）。
    /// 只做“读写一个 json 文件”，不建目录、不做锁；远端目录需要先在 WebDAV 里存在。
    /// </summary>
    public static class WebDav
    {
        private static readonly HttpClient Client = Create();

        private static HttpClient Create()
        {
            var handler = new HttpClientHandler { AllowAutoRedirect = true };
            var c = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(35) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("EdgePad/" + Updates.CurrentVersionText);
            return c;
        }

        /// <summary>返回文件内容；远端还没有这个文件时返回 null。</summary>
        public static async Task<string> DownloadAsync(string url, string user, string password)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            using (var resp = await SendAsync(req, user, password).ConfigureAwait(false))
            {
                CheckAuth(resp);
                if (resp.StatusCode == HttpStatusCode.NotFound) return null;
                if (resp.StatusCode == HttpStatusCode.Conflict) return null;   // 父目录还没建，视为没有方案
                if (!resp.IsSuccessStatusCode) throw Fail("下载", resp);

                long? len = resp.Content.Headers.ContentLength;
                if (len.HasValue && len.Value > 4 * 1024 * 1024)
                    throw new WebDavException("云端方案文件过大（超过 4MB），已拒绝");

                return await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }

        public static async Task UploadAsync(string url, string user, string password, string content)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Put, url))
            {
                req.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(content ?? ""));
                req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };

                using (var resp = await SendAsync(req, user, password).ConfigureAwait(false))
                {
                    CheckAuth(resp);
                    if (!resp.IsSuccessStatusCode) throw Fail("上传", resp);
                }
            }
        }

        /// <summary>确保远端目录存在；不存在就 MKCOL。返回 true 表示本次新建。</summary>
        public static async Task<bool> EnsureCollectionAsync(string url, string user, string password)
        {
            using (var req = new HttpRequestMessage(new HttpMethod("MKCOL"), url))
            using (var resp = await SendAsync(req, user, password).ConfigureAwait(false))
            {
                CheckAuth(resp);
                int code = (int)resp.StatusCode;

                if (code == 201) return true;                       // 新建成功
                if (code == 200 || code == 204) return false;
                if (code == 405 || code == 301 || code == 302) return false;   // 已存在 / 重定向到带斜杠的目录
                if (code == 409) throw new WebDavException("父目录不存在，无法创建 EdgePad 文件夹（请检查 WebDAV 根地址）");
                if (!resp.IsSuccessStatusCode) throw Fail("创建目录", resp);
                return false;
            }
        }

        /// <summary>探测服务器是否可用；返回远端文件是否已存在。404 也算连通（只是还没上传）。</summary>
        public static async Task<bool> TestAsync(string url, string user, string password)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Head, url))
            using (var resp = await SendAsync(req, user, password).ConfigureAwait(false))
            {
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                    throw new WebDavException("认证失败：检查用户名 / 应用密码");
                if (resp.StatusCode == HttpStatusCode.Forbidden)
                    throw new WebDavException("服务器拒绝访问：没有权限");

                if (resp.StatusCode == HttpStatusCode.MethodNotAllowed || resp.StatusCode == HttpStatusCode.NotImplemented)
                    return await PropfindAsync(url, user, password).ConfigureAwait(false);

                if (resp.StatusCode == HttpStatusCode.NotFound) return false;
                if (resp.StatusCode == HttpStatusCode.Conflict) return false; // 父目录还没建，认证本身已通过
                if (!resp.IsSuccessStatusCode) throw Fail("测试连接", resp);
                return true;
            }
        }

        private static async Task<bool> PropfindAsync(string url, string user, string password)
        {
            using (var req = new HttpRequestMessage(new HttpMethod("PROPFIND"), url))
            {
                req.Headers.Add("Depth", "0");
                req.Content = new StringContent(
                    "<?xml version=\"1.0\"?><propfind xmlns=\"DAV:\"><prop><getlastmodified/></prop></propfind>",
                    Encoding.UTF8, "application/xml");

                using (var resp = await SendAsync(req, user, password).ConfigureAwait(false))
                {
                    CheckAuth(resp);
                    if (resp.StatusCode == HttpStatusCode.NotFound) return false;
                    if (!resp.IsSuccessStatusCode) throw Fail("测试连接", resp);
                    return true;
                }
            }
        }

        private static async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, string user, string password)
        {
            if (!string.IsNullOrEmpty(user))
            {
                string token = Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + (password ?? "")));
                req.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
            }

            try
            {
                return await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                throw new WebDavException("连接超时：检查地址 / 网络 / 代理");
            }
            catch (HttpRequestException ex)
            {
                throw new WebDavException("无法连接 WebDAV：" + ex.Message);
            }
        }

        private static void CheckAuth(HttpResponseMessage resp)
        {
            if (resp.StatusCode == HttpStatusCode.Unauthorized)
                throw new WebDavException("WebDAV 认证失败：检查用户名 / 应用密码");
            if (resp.StatusCode == HttpStatusCode.Forbidden)
                throw new WebDavException("WebDAV 拒绝访问：没有权限");
        }

        private static WebDavException Fail(string action, HttpResponseMessage resp)
        {
            int code = (int)resp.StatusCode;
            string extra = "";
            if (code == 404) extra = "（文件 / 目录不存在）";
            else if (code == 409) extra = "（远端目录还不存在，点「同步」会自动创建）";
            else if (code == 507) extra = "（云端空间不足）";
            else if (code == 405) extra = "（服务器不允许这个操作）";

            return new WebDavException(action + "失败：HTTP " + code + " " + resp.ReasonPhrase + extra);
        }
    }
}
