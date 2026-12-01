using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;

namespace FolderSwitch
{
    internal static class AppUpdates
    {
        internal const string RepositoryUrl = "https://github.com/tanghululalala/FolderSwitch";
        internal const string LatestReleaseUrl = RepositoryUrl + "/releases/latest";
        private const string LatestReleaseApi = "https://api.github.com/repos/tanghululalala/FolderSwitch/releases/latest";

        // 从本次构建的程序集读取产品版本，不需要在 EXE 旁保留版本文件。
        internal static readonly string CurrentVersion = ReadCurrentVersion();

        // 一次异步请求读取公开的最新正式版信息，调用方负责从启动入口调度一次。
        internal static async Task<Version> CheckLatestAsync(string current, CancellationToken cancellation)
        {
            // 独立编译的 .NET Framework EXE 可能沿用旧 TLS 默认值，GitHub 查询使用 TLS 1.2。
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) })
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("FolderSwitch/" + current);
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                using (HttpResponseMessage response = await client.GetAsync(LatestReleaseApi, cancellation).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return null;

                    using (Stream body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        return ReadNewerVersion(body, current);
                }
            }
        }

        // 只接受有效的正式版本，并按数字而不是字符串顺序比较版本号。
        internal static Version ReadNewerVersion(Stream response, string current)
        {
            Version installed;
            if (!TryParseVersion(current, out installed))
                return null;

            try
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ReleaseResponse));
                ReleaseResponse release = (ReleaseResponse)serializer.ReadObject(response);
                Version available;
                if (release != null && !release.Draft && !release.Prerelease
                    && TryParseVersion(release.Tag, out available) && available.CompareTo(installed) > 0)
                    return available;
            }
            catch (SerializationException) { /* 无法识别响应时不显示更新提示。 */ }
            return null;
        }

        // GitHub 标签可带 v 前缀，当前应用只比较 major.minor.patch 格式的正式版本。
        private static bool TryParseVersion(string text, out Version version)
        {
            if (!String.IsNullOrEmpty(text) && (text[0] == 'v' || text[0] == 'V'))
                text = text.Substring(1);
            return Version.TryParse(text, out version) && version.Build >= 0 && version.Revision < 0;
        }

        // 构建脚本写入信息版本，程序集版本可用于其他构建方式的兼容读取。
        private static string ReadCurrentVersion()
        {
            Assembly assembly = typeof(AppUpdates).Assembly;
            AssemblyInformationalVersionAttribute version = (AssemblyInformationalVersionAttribute)
                Attribute.GetCustomAttribute(assembly, typeof(AssemblyInformationalVersionAttribute));
            return version == null ? assembly.GetName().Version.ToString(3) : version.InformationalVersion;
        }

        [DataContract]
        private sealed class ReleaseResponse
        {
            [DataMember(Name = "tag_name")]
            internal string Tag { get; set; }

            [DataMember(Name = "draft")]
            internal bool Draft { get; set; }

            [DataMember(Name = "prerelease")]
            internal bool Prerelease { get; set; }
        }
    }
}
