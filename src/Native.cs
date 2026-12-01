using System;
using System.Runtime.InteropServices;
using System.Text;

namespace FolderSwitch
{
    internal static class Native
    {
        internal const uint EventForeground = 3;
        internal const uint SkipOwnProcess = 2; // WINEVENT_OUTOFCONTEXT 的值是 0。
        internal const uint OwnerWindow = 4;
        internal const int CopyData = 0x004A;
        internal const int SetText = 0x000C;
        private const int GetText = 0x000D;
        internal const uint AbortIfHungOrExited = 0x0022;
        internal const ushort Alt = 0x12;
        internal const ushort Control = 0x11;
        internal const ushort Enter = 0x0D;

        internal delegate void ForegroundCallback(IntPtr hook, uint eventType, IntPtr window,
            int objectId, int childId, uint threadId, uint timestamp);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr SetWinEventHook(uint minimum, uint maximum, IntPtr module,
            ForegroundCallback callback, uint process, uint thread, uint flags);

        [DllImport("user32.dll")]
        internal static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string windowClass, string title);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetParent(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetWindow(IntPtr window, uint command);

        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern bool IsWindowEnabled(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern bool IsChild(IntPtr parent, IntPtr child);

        private delegate bool ChildCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, ChildCallback callback, IntPtr parameter);

        [StructLayout(LayoutKind.Sequential)]
        internal struct GuiThreadInfo
        {
            internal int Size;
            internal uint Flags;
            internal IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            internal int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        internal static extern bool GetGUIThreadInfo(uint threadId, ref GuiThreadInfo info);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        [StructLayout(LayoutKind.Sequential)]
        internal struct CopyDataPacket
        {
            internal IntPtr Code;
            internal int ByteCount;
            internal IntPtr Data;
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", SetLastError = true)]
        internal static extern IntPtr SendCopyData(IntPtr window, int message, IntPtr sender,
            ref CopyDataPacket packet, uint flags, uint timeout, out UIntPtr result);

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr SendText(IntPtr window, int message, IntPtr parameter,
            string text, uint flags, uint timeout, out UIntPtr result);

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
        private static extern IntPtr ReceiveText(IntPtr window, int message, IntPtr capacity,
            StringBuilder text, uint flags, uint timeout, out UIntPtr result);

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            internal uint Type;
            internal InputData Data;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputData
        {
            [FieldOffset(0)] internal KeyboardInput Keyboard;
            [FieldOffset(0)] internal MouseInput Mouse; // 确保 INPUT 联合体在 32/64 位上的大小均正确。
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            internal ushort Key, Scan;
            internal uint Flags, Time;
            internal UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            internal int X, Y;
            internal uint MouseData, Flags, Time;
            internal UIntPtr ExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] inputs, int size);

        // 读取系统类名作为窗口结构判断依据，避免依赖界面显示语言。
        internal static string ClassName(IntPtr window)
        {
            StringBuilder name = new StringBuilder(128);
            return GetClassName(window, name, name.Capacity) == 0 ? String.Empty : name.ToString();
        }

        // WM_GETTEXT 由系统跨进程封送，只读取指定控件，无需切换焦点。
        internal static string ReadWindowText(IntPtr window)
        {
            StringBuilder text = new StringBuilder(32768);
            UIntPtr length;
            IntPtr status = ReceiveText(window, GetText, new IntPtr(text.Capacity), text,
                AbortIfHungOrExited, 100, out length);
            return status == IntPtr.Zero || length == UIntPtr.Zero || length.ToUInt64() >= (ulong)(text.Capacity - 1)
                ? null : text.ToString();
        }

        // 在窗口自己的控件树内查找匹配节点，找到后停止枚举。
        internal static IntPtr FindDescendant(IntPtr parent, Predicate<IntPtr> matches)
        {
            IntPtr found = IntPtr.Zero;
            EnumChildWindows(parent, delegate(IntPtr child, IntPtr parameter)
            {
                if (!matches(child))
                    return true;
                found = child;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        // 检查目标是否仍是原进程的有效窗口，可同时要求它在前台。
        internal static bool MatchesWindow(WindowReference window, bool foreground)
        {
            uint process;
            return (!foreground || GetForegroundWindow() == window.Handle)
                && GetWindowThreadProcessId(window.Handle, out process) != 0
                && process == window.ProcessId;
        }

        // 等用户松开 Alt+Tab 使用的修饰键后，再发地址栏快捷键。
        internal static bool ModifierIsDown()
        {
            return GetAsyncKeyState(0x10) < 0 || GetAsyncKeyState(Control) < 0 || GetAsyncKeyState(Alt) < 0
                || GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0;
        }

        // 发送完整的按下与松开序列，路径本身由控件消息传递。
        internal static bool Press(ushort key, ushort modifier = 0)
        {
            Input[] inputs = modifier == 0
                ? new[] { KeyInput(key, false), KeyInput(key, true) }
                : new[] { KeyInput(modifier, false), KeyInput(key, false), KeyInput(key, true), KeyInput(modifier, true) };
            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input)));
            if (modifier != 0 && sent > 0 && sent < inputs.Length)
            {
                // 异常的部分发送也要释放模拟按下的按键。
                Input[] release = { KeyInput(key, true), KeyInput(modifier, true) };
                SendInput((uint)release.Length, release, Marshal.SizeOf(typeof(Input)));
            }
            return sent == inputs.Length;
        }

        // 构造一个虚拟键输入，按下和松开分别描述。
        private static Input KeyInput(ushort key, bool release)
        {
            return new Input
            {
                Type = 1,
                Data = new InputData { Keyboard = new KeyboardInput { Key = key, Flags = release ? 2u : 0u } }
            };
        }
    }
}
