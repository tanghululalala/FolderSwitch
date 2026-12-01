using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace FolderSwitch
{
    internal static class DialogNavigator
    {
        // #32770 同样用于提示框，进一步确认 Shell 对话框和面包屑地址栏的结构。
        internal static bool IsFileDialog(IntPtr window)
        {
            return Native.ClassName(window) == "#32770"
                && Native.IsWindowVisible(window)
                && Native.IsWindowEnabled(window)
                && Native.FindDescendant(window, child => Native.ClassName(child) == "DirectUIHWND") != IntPtr.Zero
                && Native.FindDescendant(window, child => IsAddressContainer(Native.ClassName(child))) != IntPtr.Zero;
        }

        // 允许对话框在收到前台事件后再补齐子控件，结束等待时仍须是原来的前台窗口。
        internal static async Task<bool> WaitUntilReadyAsync(WindowReference dialog, Func<bool> isCurrent)
        {
            for (int attempt = 0; attempt < 15 && isCurrent(); attempt++)
            {
                if (IsFileDialog(dialog.Handle))
                    return true;
                await Task.Delay(40);
            }
            return false;
        }

        // 只读取面包屑本身的完整地址。搜索框和地址栏里尚未提交的编辑文本不代表当前目录。
        internal static string ReadCurrentFolder(IntPtr dialog)
        {
            IntPtr toolbar = Native.FindDescendant(dialog, child => Native.ClassName(child) == "ToolbarWindow32"
                && Native.ClassName(Native.GetParent(child)) == "Breadcrumb Parent");
            return toolbar == IntPtr.Zero ? null : FolderFromCaption(Native.ReadWindowText(toolbar));
        }

        // 不依赖“地址”一词的系统语言，只从说明前缀之后接受绝对文件系统路径。
        internal static string FolderFromCaption(string caption)
        {
            string path = FolderSource.FileSystemPath(caption);
            if (path != null || String.IsNullOrEmpty(caption))
                return path;

            int separator = caption.IndexOfAny(new[] { ':', '：' });
            return separator > 1 ? FolderSource.FileSystemPath(caption.Substring(separator + 1).TrimStart()) : null;
        }

        // 导航只写入已确认的地址栏，不接触文件名输入框和保存按钮。
        internal static async Task NavigateAsync(WindowReference dialog, string path, Func<bool> isCurrent)
        {
            if (!isCurrent() || FolderSource.SameFolder(ReadCurrentFolder(dialog.Handle), path))
                return;

            // 原生窗口收到激活通知后还会恢复焦点，等它完成再请求地址栏焦点。
            await Task.Delay(60);
            uint processId;
            uint thread = Native.GetWindowThreadProcessId(dialog.Handle, out processId);
            if (thread == 0 || processId != dialog.ProcessId || !isCurrent()
                || !IsFileDialog(dialog.Handle) || !await WaitForKeyboardAsync(dialog.Handle, thread, isCurrent))
                return;
            // 若路径刚完成加载或用户在等待期间手动换了目录，再按实际位置确认一次。
            if (FolderSource.SameFolder(ReadCurrentFolder(dialog.Handle), path) || !isCurrent())
                return;

            IntPtr address = FocusedAddress(dialog.Handle, thread);
            for (int activation = 0; address == IntPtr.Zero && activation < 3 && isCurrent(); activation++)
            {
                if (!await WaitForKeyboardAsync(dialog.Handle, thread, isCurrent) || !isCurrent())
                    return;

                // Alt+D 或 Ctrl+L 激活地址栏，每次都先验证焦点再发送目录。
                bool alternate = activation == 1;
                if (!Native.Press(alternate ? (ushort)0x4C : (ushort)0x44, alternate ? Native.Control : Native.Alt))
                    return;

                // 地址栏获得焦点后立即提交，减少编辑框和路径文本停留在屏幕上的时间。
                for (int attempt = 0; attempt < 16 && isCurrent(); attempt++)
                {
                    address = FocusedAddress(dialog.Handle, thread);
                    if (address != IntPtr.Zero)
                        break;
                    await Task.Delay(12);
                }
                if (address == IntPtr.Zero && isCurrent())
                    address = FocusedAddress(dialog.Handle, thread);
            }

            if (address == IntPtr.Zero || !isCurrent() || Native.ModifierIsDown()
                || FocusedAddress(dialog.Handle, thread) != address)
                return;

            UIntPtr result;
            IntPtr sent = Native.SendText(address, Native.SetText, IntPtr.Zero, path,
                Native.AbortIfHungOrExited, 150, out result);
            if (sent == IntPtr.Zero || result == UIntPtr.Zero || !isCurrent()
                || Native.ModifierIsDown() || FocusedAddress(dialog.Handle, thread) != address)
                return;

            Native.Press(Native.Enter);
        }

        // Alt+Tab 释放修饰键和关闭任务切换界面的时机不同，必须同时满足两个条件。
        private static async Task<bool> WaitForKeyboardAsync(IntPtr dialog, uint thread, Func<bool> isCurrent)
        {
            for (int attempt = 0; attempt < 36 && isCurrent(); attempt++)
            {
                IntPtr focus;
                if (!Native.ModifierIsDown() && TryGetFocus(dialog, thread, out focus))
                    return true;
                await Task.Delay(30);
            }
            return false;
        }

        // 焦点必须落在地址栏子树的 Edit 内，避免误把回车送给保存按钮或文件名框。
        private static IntPtr FocusedAddress(IntPtr dialog, uint thread)
        {
            IntPtr edit;
            if (!TryGetFocus(dialog, thread, out edit) || Native.ClassName(edit) != "Edit"
                || !Native.IsChild(dialog, edit) || !Native.IsWindowVisible(edit) || !Native.IsWindowEnabled(edit))
                return IntPtr.Zero;

            for (IntPtr parent = Native.GetParent(edit); parent != IntPtr.Zero && parent != dialog;
                parent = Native.GetParent(parent))
            {
                if (IsAddressContainer(Native.ClassName(parent)))
                    return edit;
            }
            return IntPtr.Zero;
        }

        // 从目标 GUI 线程读取焦点，避免前台切换过程中取得其他进程的控件句柄。
        private static bool TryGetFocus(IntPtr dialog, uint thread, out IntPtr focus)
        {
            Native.GuiThreadInfo info = new Native.GuiThreadInfo { Size = Marshal.SizeOf(typeof(Native.GuiThreadInfo)) };
            focus = IntPtr.Zero;
            if (!Native.GetGUIThreadInfo(thread, ref info) || info.Active != dialog || (info.Flags & 0x1E) != 0)
                return false;

            focus = info.Focus;
            return focus != IntPtr.Zero;
        }

        // 系统地址栏根据 Windows 版本可能由不同容器承载。
        private static bool IsAddressContainer(string className)
        {
            return className == "Breadcrumb Parent" || className == "Address Band Root";
        }
    }
}
