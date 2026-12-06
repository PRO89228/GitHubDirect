using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace GitHubPanel
{
    /// <summary>更新清单内容。</summary>
    internal sealed class UpdateInfo
    {
        public string Version;
        public string Url;
        public string Sha256;
        public string Notes;
    }

    /// <summary>
    /// 自动更新：读取清单 → 比对版本 → 下载 → 校验 → 替换自身并重启。
    /// 只信任 https 地址，清单里给了 sha256 就强校验。
    /// </summary>
    internal static class Updater
    {
        // ===== 更新源配置 =====
        // 方式一（推荐，改地址不用重新编译）：在 exe 同目录放一个 update.txt，
        //         第一行写清单地址，例如：
        //         https://gitee.com/你的用户名/你的仓库/raw/main/version.txt
        //
        // 方式二：直接把清单地址写进下面的数组（可以写多个，按顺序尝试）。
        //         留空表示不启用云端检查。
        //
        // 清单 version.txt 内容（纯文本，一行一项，# 开头是注释）：
        //   version=1.3.0.0
        //   url=https://你的地址/GitHub直达.exe
        //   sha256=9f2c...（可选，填了就会强校验）
        //   notes=修复了 xxx
        private static readonly string[] BuiltinManifests = new string[]
        {
            // "https://raw.githubusercontent.com/<用户名>/<仓库>/main/version.txt",
            // "https://gitee.com/<用户名>/<仓库>/raw/main/version.txt"
        };

        // ===== 更新源：GitHub Releases =====
        // 更省事的方式：exe 同目录放 update.txt，写一行
        //     repo=用户名/仓库名
        // 程序就去 https://api.github.com/repos/用户名/仓库名/releases/latest 取最新版，
        // 读 tag 的版本号，再从 assets 里挑一个 .exe 下载。发版不用再维护清单文件。
        // 也可以直接把这个仓库名写进下面的 BuiltinRepo（改一次就不用带 update.txt）。
        private const string BuiltinRepo = "PRO89228/GitHubDirect";

        private const int ManifestLimit = 64 * 1024;
        private const int PackageLimit = 32 * 1024 * 1024;
        private const string TempName = "GitHubDirect-update.exe";

        public static string LocalVersion()
        {
            try
            {
                Assembly asm = Assembly.GetEntryAssembly();
                if (asm != null)
                {
                    return asm.GetName().Version.ToString();
                }
            }
            catch (Exception)
            {
            }
            return "0.0.0.0";
        }

        /// <summary>优先读 exe 同目录的 update.txt，其次用内置地址；都没有返回 null。</summary>
        public static string ManifestUrl()
        {
            try
            {
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update.txt");
                if (File.Exists(file))
                {
                    foreach (string raw in File.ReadAllLines(file))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        if (line.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        {
                            return line;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }

            foreach (string url in BuiltinManifests)
            {
                if (!string.IsNullOrEmpty(url) && url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    return url;
                }
            }
            return null;
        }

        /// <summary>读 update.txt 里的 repo=用户名/仓库名；没配就返回内置值（可能为空）。</summary>
        public static string Repo()
        {
            try
            {
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update.txt");
                if (File.Exists(file))
                {
                    foreach (string raw in File.ReadAllLines(file))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        if (line.StartsWith("repo=", StringComparison.OrdinalIgnoreCase))
                        {
                            string value = line.Substring(5).Trim().Trim('/');
                            if (value.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                            {
                                value = value.Substring("https://github.com/".Length).Trim('/');
                            }
                            int cut = value.IndexOf('/');
                            if (cut > 0)
                            {
                                value = value.Substring(0, cut) + "/" + value.Substring(cut + 1).Split('/')[0];
                            }
                            if (value.IndexOf('/') > 0)
                            {
                                return value;
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return BuiltinRepo.Length == 0 ? null : BuiltinRepo;
        }

        /// <summary>从 GitHub Releases 的 latest 读版本号与 exe 下载地址。</summary>
        public static UpdateInfo FetchRelease(string repo)
        {
            string api = "https://api.github.com/repos/" + repo + "/releases/latest";
            Log.Write("更新：请求 " + api);
            string json = Encoding.UTF8.GetString(Download(api, 12000, 512 * 1024));

            System.Web.Script.Serialization.JavaScriptSerializer ser =
                new System.Web.Script.Serialization.JavaScriptSerializer();
            ser.MaxJsonLength = 4 * 1024 * 1024;
            System.Collections.Generic.Dictionary<string, object> root =
                ser.DeserializeObject(json) as System.Collections.Generic.Dictionary<string, object>;
            if (root == null)
            {
                throw new Exception("接口返回无法解析");
            }
            if (root.ContainsKey("message") && !root.ContainsKey("tag_name"))
            {
                throw new Exception("仓库或发布不存在：" + Convert.ToString(root["message"]));
            }

            UpdateInfo info = new UpdateInfo();
            info.Version = NormalizeVersion(Convert.ToString(root.ContainsKey("tag_name") ? root["tag_name"] : null));
            if (info.Version == null)
            {
                throw new Exception("没有可用的版本号");
            }

            object[] assets = null;
            if (root.ContainsKey("assets"))
            {
                assets = root["assets"] as object[];
            }
            if (assets == null)
            {
                throw new Exception("该版本没有附件");
            }

            for (int pass = 0; pass < 2 && info.Url == null; pass++)
            {
                for (int i = 0; i < assets.Length; i++)
                {
                    System.Collections.Generic.Dictionary<string, object> asset =
                        assets[i] as System.Collections.Generic.Dictionary<string, object>;
                    if (asset == null || !asset.ContainsKey("name") || !asset.ContainsKey("browser_download_url"))
                    {
                        continue;
                    }
                    string name = Convert.ToString(asset["name"]);
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (pass == 0 && name.IndexOf("GitHub", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                    info.Url = Convert.ToString(asset["browser_download_url"]);
                    if (asset.ContainsKey("digest") && asset["digest"] != null)
                    {
                        string digest = Convert.ToString(asset["digest"]);
                        if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                        {
                            info.Sha256 = digest.Substring(7).ToLowerInvariant();
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(info.Url))
            {
                throw new Exception("该版本里没有 .exe 附件");
            }
            bool https = info.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            if (!https)
            {
                throw new Exception("下载地址必须是 https");
            }
            info.Notes = Convert.ToString(root.ContainsKey("name") ? root["name"] : repo);
            return info;
        }

        /// <summary>v1.9.0 / 1.9.0-beta / release-1.9.0 之类的 tag 归一成 1.9.0。</summary>
        private static string NormalizeVersion(string tag)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return null;
            }
            string text = tag.Trim();
            int start = -1;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] >= '0' && text[i] <= '9')
                {
                    start = i;
                    break;
                }
            }
            if (start < 0)
            {
                return null;
            }
            StringBuilder builder = new StringBuilder();
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= '0' && c <= '9') || c == '.')
                {
                    builder.Append(c);
                }
                else
                {
                    break;
                }
            }
            string value = builder.ToString().TrimEnd('.');
            Version parsed;
            if (!Version.TryParse(value, out parsed))
            {
                return null;
            }
            return value;
        }

        public static UpdateInfo Fetch(string manifestUrl)
        {
            string text = Encoding.UTF8.GetString(Download(manifestUrl, 8000, ManifestLimit));
            UpdateInfo info = new UpdateInfo();
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }
                int index = line.IndexOf('=');
                if (index <= 0)
                {
                    continue;
                }
                string key = line.Substring(0, index).Trim().ToLowerInvariant();
                string value = line.Substring(index + 1).Trim();
                if (key == "version")
                {
                    info.Version = value;
                }
                else if (key == "url")
                {
                    info.Url = value;
                }
                else if (key == "sha256")
                {
                    info.Sha256 = value.ToLowerInvariant();
                }
                else if (key == "notes")
                {
                    info.Notes = value;
                }
            }

            if (string.IsNullOrEmpty(info.Version) || string.IsNullOrEmpty(info.Url))
            {
                throw new Exception("清单缺少 version 或 url");
            }
            bool https = info.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            bool loopback = info.Url.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase)
                            || info.Url.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase);
            if (!https && !loopback)
            {
                throw new Exception("下载地址必须是 https");
            }
            Version parsed;
            if (!Version.TryParse(info.Version, out parsed))
            {
                throw new Exception("版本号格式不正确");
            }
            return info;
        }

        public static bool IsNewer(string remote, string local)
        {
            Version remoteVersion;
            Version localVersion;
            if (!Version.TryParse(remote, out remoteVersion))
            {
                return false;
            }
            if (!Version.TryParse(local, out localVersion))
            {
                return true;
            }
            return remoteVersion > localVersion;
        }

        /// <summary>下载安装包到临时目录并校验，成功返回路径，失败返回 null。</summary>
        public static string DownloadPackage(UpdateInfo info, out string error)
        {
            error = null;
            try
            {
                byte[] data = Download(info.Url, 60000, PackageLimit);
                if (data.Length < 4096)
                {
                    error = "文件异常";
                    Log.Write("更新：下载内容过小 " + data.Length + " 字节");
                    return null;
                }
                if (!string.IsNullOrEmpty(info.Sha256))
                {
                    string actual = Hash(data);
                    if (!string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "校验失败";
                        Log.Write("更新：SHA256 不一致 期望 " + info.Sha256 + " 实际 " + actual);
                        return null;
                    }
                }
                string path = Path.Combine(Path.GetTempPath(), TempName);
                File.WriteAllBytes(path, data);
                Log.Write("更新：已下载 " + data.Length + " 字节 -> " + path);
                return path;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        /// <summary>用改名的方式替换正在运行的 exe（Windows 允许重命名运行中的镜像）。</summary>
        public static void ApplyAndRestart(string packagePath)
        {
            string exe = Application.ExecutablePath;
            string backup = exe + ".old";

            if (File.Exists(backup))
            {
                try
                {
                    File.Delete(backup);
                }
                catch (Exception)
                {
                }
            }

            File.Move(exe, backup);
            try
            {
                File.Move(packagePath, exe);
            }
            catch (Exception)
            {
                try
                {
                    File.Move(backup, exe);
                }
                catch (Exception)
                {
                }
                throw;
            }

            ProcessStartInfo start = new ProcessStartInfo(exe, "--no-open");
            start.UseShellExecute = true;
            start.WorkingDirectory = Path.GetDirectoryName(exe);
            Process.Start(start);
        }

        /// <summary>启动时清理上次更新留下的 .old 文件。</summary>
        public static void CleanupOld()
        {
            try
            {
                string backup = Application.ExecutablePath + ".old";
                if (File.Exists(backup))
                {
                    File.Delete(backup);
                }
            }
            catch (Exception)
            {
            }
            try
            {
                string temp = Path.Combine(Path.GetTempPath(), TempName);
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch (Exception)
            {
            }
        }

        private static byte[] Download(string url, int timeoutMs, int maxBytes)
        {
            try
            {
                ServicePointManager.SecurityProtocol =
                    (SecurityProtocolType)((int)ServicePointManager.SecurityProtocol | 3072);
            }
            catch (Exception)
            {
            }

            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception("地址不合法");
            }

            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AllowAutoRedirect = true;
            request.UserAgent = "GitHubDirect/" + LocalVersion();
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(
                System.Net.Cache.RequestCacheLevel.NoCacheNoStore);

            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            {
                if (stream == null)
                {
                    throw new Exception("无响应数据");
                }
                using (MemoryStream buffer = new MemoryStream())
                {
                    byte[] chunk = new byte[8192];
                    int read;
                    while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        buffer.Write(chunk, 0, read);
                        if (buffer.Length > maxBytes)
                        {
                            throw new Exception("文件超过大小限制");
                        }
                    }
                    return buffer.ToArray();
                }
            }
        }

        private static string Hash(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte value in hash)
                {
                    builder.Append(value.ToString("x2"));
                }
                return builder.ToString();
            }
        }
    }
}