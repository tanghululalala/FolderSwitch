using System;
using Microsoft.Win32;

namespace FolderSwitch
{
    internal sealed class StartupRegistration
    {
        private const string CurrentUserRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal const string ValueName = "FolderSwitch.1B9A4B63";

        private readonly RegistryKey hive;
        private readonly string subkey;
        private readonly string command;

        internal StartupRegistration(string executable) : this(Registry.CurrentUser, CurrentUserRun, executable) { }

        internal StartupRegistration(RegistryKey hive, string subkey, string executable)
        {
            this.hive = hive;
            this.subkey = subkey;
            // 注册当前 EXE 的完整路径，带空格的安装位置也能可靠启动。
            command = "\"" + executable + "\"";
        }

        // 只有当前这份程序的路径已登记，菜单才显示为勾选。
        internal bool IsEnabled()
        {
            using (RegistryKey key = hive.OpenSubKey(subkey))
                return key != null && String.Equals(key.GetValue(ValueName) as string, command,
                    StringComparison.OrdinalIgnoreCase);
        }

        // 只在用户点击时写入当前用户的登录启动项，关闭时只删除本程序的值。
        internal void SetEnabled(bool enabled)
        {
            if (enabled)
            {
                if (command.Length > 260)
                    throw new InvalidOperationException("程序路径过长，请将 EXE 移到较短的目录后再开启。");

                using (RegistryKey key = hive.CreateSubKey(subkey))
                    key.SetValue(ValueName, command, RegistryValueKind.String);
            }
            else
            {
                using (RegistryKey key = hive.OpenSubKey(subkey, true))
                {
                    if (key != null)
                        key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
