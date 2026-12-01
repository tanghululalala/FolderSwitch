using System;

namespace FolderSwitch
{
    internal static class FolderPathTests
    {
        internal static void Run()
        {
            Check(@"D:\工程资料\测试 一", @"D:\工程资料\测试 一");
            Check(@"C:\", @"C:\");
            Check(@"\\server\share\docs", @"\\server\share\docs");
            Check(@"\\server\share", @"\\server\share");
            Check(null, @"C:relative");
            Check(null, @"\\server");
            Check(null, @"\\?\GLOBALROOT\Device\Volume");
            Check(null, "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}");
            Check(null, "https://example.org/");
            Check(null, "D:\\file.txt:stream");
            Check(null, "D:\\folder\r\nfile");
            CheckCaption(@"C:\Windows", @"地址: C:\Windows");
            CheckCaption(@"D:\项目 文件", @"地址：D:\项目 文件");
            CheckCaption(@"\\server\share\docs", @"Address: \\server\share\docs");
            CheckCaption(@"C:\", @"C:\");
            CheckCaption(null, "地址: 此电脑");
            CheckCaption(null, "Address: https://example.org/");
            CheckSame(true, @"D:\Toolkit", @"d:\toolkit\");
            CheckSame(true, @"C:\", @"c:\");
            CheckSame(true, @"\\SERVER\Share\", @"\\server\share");
            CheckSame(false, @"D:\Toolkit", @"D:\Toolkit\src");
            CheckSame(false, null, @"D:\Toolkit");
            CheckSame(false, "C:", @"C:\");
            Console.WriteLine("23 folder path checks passed.");
        }

        private static void Check(string expected, string input)
        {
            if (FolderSource.FileSystemPath(input) != expected)
                throw new InvalidOperationException("Unexpected path result: " + input);
        }

        private static void CheckCaption(string expected, string caption)
        {
            if (DialogNavigator.FolderFromCaption(caption) != expected)
                throw new InvalidOperationException("Unexpected folder parsed from the address caption: " + caption);
        }

        private static void CheckSame(bool expected, string current, string target)
        {
            if (FolderSource.SameFolder(current, target) != expected)
                throw new InvalidOperationException("Wrong same-folder result: " + current + " / " + target);
        }
    }
}
