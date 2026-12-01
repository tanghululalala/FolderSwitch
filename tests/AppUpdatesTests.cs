using System;
using System.IO;
using System.Text;

namespace FolderSwitch
{
    internal static class AppUpdatesTests
    {
        internal static void Run()
        {
            const string current = "0.2.0";
            Check(current, "{\"tag_name\":\"v0.10.0\",\"draft\":false,\"prerelease\":false}", "0.10.0");
            Check(current, "{\"tag_name\":\"0.2.1\"}", "0.2.1");
            Check(current, "{\"tag_name\":\"v0.2.0\"}", null);
            Check(current, "{\"tag_name\":\"v0.1.0\"}", null);
            Check(current, "{\"tag_name\":\"v1.0.0\",\"prerelease\":true}", null);
            Check(current, "{\"tag_name\":\"v1.0.0\",\"draft\":true}", null);
            Check(current, "{\"tag_name\":\"v0.3.0-beta.1\"}", null);
            Check(current, "{\"tag_name\":\"v0.3\"}", null);
            Check(current, "{\"tag_name\":null}", null);
            Check(current, "not JSON", null);
            Check("unversioned", "{\"tag_name\":\"v1.0.0\"}", null);
            Console.WriteLine("11 GitHub version checks passed.");
        }

        private static void Check(string current, string json, string expected)
        {
            using (MemoryStream response = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                Version found = AppUpdates.ReadNewerVersion(response, current);
                if ((found == null ? null : found.ToString()) != expected)
                    throw new InvalidOperationException("Unexpected release comparison for " + current + " and " + json);
            }
        }
    }
}
