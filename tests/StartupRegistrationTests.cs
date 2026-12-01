using System;
using Microsoft.Win32;

namespace FolderSwitch
{
    internal static class StartupRegistrationTests
    {
        internal static void Run()
        {
            string fixture = @"Software\FolderSwitch.Test." + Guid.NewGuid().ToString("N");
            const string installed = @"C:\My Tools\FolderSwitch.exe";
            StartupRegistration registration = new StartupRegistration(Registry.CurrentUser, fixture, installed);
            try
            {
                Check(!registration.IsEnabled(), "A new installation should be disabled.");
                using (RegistryKey existing = Registry.CurrentUser.CreateSubKey(fixture,
                    RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile))
                    existing.SetValue("OtherApplication", "keep");

                registration.SetEnabled(true);
                Check(registration.IsEnabled(), "Enabling should register the executable.");
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(fixture))
                {
                    Check((string)key.GetValue(StartupRegistration.ValueName) == "\"" + installed + "\"",
                        "The command must quote a path with spaces.");
                    Check(key.GetValueKind(StartupRegistration.ValueName) == RegistryValueKind.String,
                        "Run should contain a string value.");
                }

                StartupRegistration moved = new StartupRegistration(Registry.CurrentUser, fixture,
                    @"D:\Other Tools\FolderSwitch.exe");
                Check(!moved.IsEnabled(), "A copied executable should not display another copy's registration as enabled.");
                moved.SetEnabled(true);
                Check(moved.IsEnabled() && !registration.IsEnabled(), "Enabling the moved executable should update the path.");

                moved.SetEnabled(false);
                moved.SetEnabled(false);
                Check(!moved.IsEnabled(), "Disabling should remove the startup registration.");
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(fixture))
                    Check((string)key.GetValue("OtherApplication") == "keep", "Other applications' values must be preserved.");

                Console.WriteLine("8 startup registration checks passed using a temporary registry key.");
            }
            finally
            {
                Registry.CurrentUser.DeleteSubKey(fixture, false);
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
