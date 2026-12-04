using System;
using System.Security.Cryptography;
using System.Text;

namespace EdgePad
{
    /// <summary>
    /// 用 Windows DPAPI（当前用户）加密 WebDAV 密码，settings.json 里不落明文。
    /// 换 Windows 账户后解不开，会退回空密码，重新填一次即可。
    /// </summary>
    public static class Secret
    {
        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(plain);
                byte[] enc = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(enc);
            }
            catch
            {
                return "";
            }
        }

        public static string Unprotect(string encrypted)
        {
            if (string.IsNullOrEmpty(encrypted)) return "";
            try
            {
                byte[] data = Convert.FromBase64String(encrypted);
                byte[] dec = ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(dec);
            }
            catch
            {
                return "";
            }
        }
    }
}
