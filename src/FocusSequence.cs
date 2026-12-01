using System;

namespace FolderSwitch
{
    internal enum WindowKind { Other, Dialog, Explorer, Xyplorer, ShellSwitcher, DialogCandidate }

    internal sealed class WindowReference
    {
        internal readonly IntPtr Handle;
        internal readonly uint ProcessId;
        internal readonly WindowKind Kind;
        internal readonly IntPtr Owner;

        internal WindowReference(IntPtr handle, uint processId, WindowKind kind, IntPtr owner)
        {
            Handle = handle;
            ProcessId = processId;
            Kind = kind;
            Owner = owner;
        }

        // 窗口句柄可能被 Windows 复用，一并核对进程归属。
        internal bool SameWindow(WindowReference other)
        {
            return other != null && Handle == other.Handle && ProcessId == other.ProcessId;
        }
    }

    internal sealed class FocusSequence
    {
        private WindowReference dialog;
        private WindowReference manager;

        // 只有回到原对话框时才返回目录来源，初次显示和不同对话框只记录状态。
        internal WindowReference Observe(WindowReference window)
        {
            // 模态窗口还原时系统可能先激活它的所有者，再切到对话框本身。
            if (dialog != null && window.Handle != IntPtr.Zero && window.Handle == dialog.Owner
                && window.ProcessId == dialog.ProcessId)
                return null;

            if (window.Kind == WindowKind.Dialog || window.Kind == WindowKind.DialogCandidate)
            {
                // 初次激活时文件对话框的子控件可能还没创建，先记下句柄，导航前再核验。
                WindowReference source = window.SameWindow(dialog) ? manager : null;
                dialog = window;
                manager = null;
                return source;
            }

            if (window.Kind == WindowKind.Explorer || window.Kind == WindowKind.Xyplorer)
            {
                if (dialog != null)
                    manager = window;
            }
            else if (window.Kind != WindowKind.ShellSwitcher)
            {
                Reset();
            }
            return null;
        }

        // 暂停监听，或切到其他类型窗口时，结束当前这一轮切换。
        internal void Reset()
        {
            dialog = null;
            manager = null;
        }
    }
}
