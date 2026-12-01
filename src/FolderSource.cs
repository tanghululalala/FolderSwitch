using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FolderSwitch
{
    internal static class FolderSource
    {
        private const int XyResolveVariables = 0x00400002;

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
        private interface IComServiceProvider
        {
            [PreserveSig]
            int QueryService(ref Guid service, ref Guid interfaceId, out IShellBrowser browser);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214E2-0000-0000-C000-000000000046")]
        private interface IShellBrowser
        {
            // IOleWindow::GetWindow 是 IShellBrowser 继承的第一个方法。
            [PreserveSig]
            int GetWindow(out IntPtr window);
        }

        // Shell COM 需要 STA，且不能让文件管理器的响应时间阻塞托盘消息循环。
        internal static Task<string> ReadAsync(WindowReference manager)
        {
            TaskCompletionSource<string> completion = new TaskCompletionSource<string>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            Thread reader = new Thread(delegate()
            {
                try
                {
                    string path = null;
                    if (Native.MatchesWindow(manager, false))
                        path = manager.Kind == WindowKind.Explorer ? ReadExplorer(manager.Handle) : ReadXyplorer(manager);
                    completion.SetResult(FileSystemPath(path));
                }
                catch (Exception error)
                {
                    completion.SetException(error);
                }
            });
            reader.IsBackground = true;
            reader.SetApartmentState(ApartmentState.STA);
            reader.Start();
            return completion.Task;
        }

        // 仅接受盘符绝对路径或 UNC 共享路径，避免将 Shell 虚拟位置当成目录。
        internal static string FileSystemPath(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length < 3 || path.Length > 32766)
                return null;

            bool drive = ((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z'))
                && path[1] == ':' && path[2] == '\\';
            bool share = path.StartsWith(@"\\", StringComparison.Ordinal);
            if (!drive && !share)
                return null;

            if (share)
            {
                string[] parts = path.Substring(2).Split(new[] { '\\' }, 3);
                if (parts.Length < 2 || parts[0].Length == 0 || parts[1].Length == 0
                    || parts[0] == "." || parts[0] == "..")
                    return null;
            }

            for (int index = drive ? 3 : 2; index < path.Length; index++)
            {
                char character = path[index];
                if (Char.IsControl(character) || "<>:\"/|?*".IndexOf(character) >= 0)
                    return null;
            }
            return path;
        }

        // 同时校验两个路径，避免把未知位置或盘符相对路径误判成相同目录。
        internal static bool SameFolder(string current, string target)
        {
            return FileSystemPath(current) != null && FileSystemPath(target) != null
                && String.Equals(current.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        // Windows 11 同一窗口可能注册多个标签页，用标签句柄匹配对应的 COM 对象。
        private static string ReadExplorer(IntPtr window)
        {
            IntPtr tab = Native.FindWindowEx(window, IntPtr.Zero, "ShellTabWindowClass", null);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true));
            dynamic windows = shell.Windows();
            string singlePath = null;
            int matchingWindows = 0;
            int count = (int)windows.Count;
            for (int index = 0; index < count; index++)
            {
                try
                {
                    dynamic entry = windows.Item(index);
                    if (entry == null || new IntPtr((long)entry.HWND) != window)
                        continue;

                    matchingWindows++;
                    if (tab != IntPtr.Zero && !MatchesExplorerTab((object)entry, tab))
                        continue;

                    dynamic item = entry.Document.Folder.Self;
                    string path = (bool)item.IsFileSystem ? (string)item.Path : null;
                    if (tab != IntPtr.Zero)
                        return Native.FindWindowEx(window, IntPtr.Zero, "ShellTabWindowClass", null) == tab ? path : null;
                    singlePath = path;
                }
                catch (COMException)
                {
                    // 窗口或标签页可能在枚举途中被关闭，跳过失效的项目。
                }
            }
            return matchingWindows == 1 ? singlePath : null;
        }

        // 从外层窗口对象查询其 Shell 浏览器，取得对应标签页的 HWND。
        private static bool MatchesExplorerTab(object entry, IntPtr tab)
        {
            IComServiceProvider provider = entry as IComServiceProvider;
            if (provider == null)
                return false;

            Guid service = typeof(IShellBrowser).GUID;
            Guid interfaceId = service;
            IShellBrowser browser;
            IntPtr handle;
            return provider.QueryService(ref service, ref interfaceId, out browser) >= 0
                && browser != null && browser.GetWindow(out handle) >= 0 && handle == tab;
        }

        // 请求 XYplorer 解析 <curpath> 并直接回传，不运行脚本或使用剪贴板。
        private static string ReadXyplorer(WindowReference manager)
        {
            const string variable = "<curpath>";
            using (XyReplyWindow receiver = new XyReplyWindow(manager.ProcessId))
            {
                IntPtr data = Marshal.StringToHGlobalUni(variable);
                try
                {
                    Native.CopyDataPacket packet = new Native.CopyDataPacket
                    {
                        Code = new IntPtr(XyResolveVariables),
                        ByteCount = variable.Length * sizeof(char),
                        Data = data
                    };
                    UIntPtr result;
                    // 允许处理同步回包，所以此处不能加 SMTO_BLOCK。
                    Native.SendCopyData(manager.Handle, Native.CopyData, receiver.Handle, ref packet,
                        Native.AbortIfHungOrExited, 400, out result);
                    return receiver.Path;
                }
                finally
                {
                    Marshal.FreeHGlobal(data);
                }
            }
        }

        private sealed class XyReplyWindow : NativeWindow, IDisposable
        {
            private readonly uint expectedSender;
            internal string Path { get; private set; }

            // 为单次查询创建隐藏回包窗口，查询结束即销毁。
            internal XyReplyWindow(uint expectedSender)
            {
                this.expectedSender = expectedSender;
                CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
            }

            // 只接收目标 XYplorer 进程的有界 UTF-16 数据，并在消息返回前复制。
            protected override void WndProc(ref Message message)
            {
                uint process;
                if (message.Msg == Native.CopyData && message.LParam != IntPtr.Zero
                    && Native.GetWindowThreadProcessId(message.WParam, out process) != 0 && process == expectedSender)
                {
                    Native.CopyDataPacket packet = (Native.CopyDataPacket)Marshal.PtrToStructure(
                        message.LParam, typeof(Native.CopyDataPacket));
                    if (packet.Data != IntPtr.Zero && packet.ByteCount > 0 && packet.ByteCount <= 65534
                        && packet.ByteCount % sizeof(char) == 0)
                    {
                        Path = Marshal.PtrToStringUni(packet.Data, packet.ByteCount / sizeof(char)).TrimEnd('\0');
                        message.Result = new IntPtr(1);
                        return;
                    }
                }
                base.WndProc(ref message);
            }

            public void Dispose()
            {
                DestroyHandle();
            }
        }
    }
}
