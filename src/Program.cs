using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FolderSwitch
{
    internal static class Program
    {
        // 每个登录会话只跑一个实例，避免两份程序同时操作同一个对话框。
        [STAThread]
        private static void Main()
        {
            bool firstInstance;
            using (Mutex instance = new Mutex(true, @"Local\FolderSwitch-1B9A4B63", out firstInstance))
            {
                if (!firstInstance)
                    return;

                Application.EnableVisualStyles();
                try
                {
                    using (TrayContext tray = new TrayContext())
                        Application.Run(tray);
                }
                catch (Win32Exception error)
                {
                    MessageBox.Show("无法启动窗口监听。\r\n" + error.Message, "目录速切",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }

    internal sealed class TrayContext : ApplicationContext
    {
        private readonly FocusSequence sequence = new FocusSequence();
        private readonly Control dispatcher = new Control();
        private readonly Native.ForegroundCallback onForeground;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly ToolStripMenuItem startupItem = new ToolStripMenuItem("开机自启动");
        private readonly StartupRegistration startup = new StartupRegistration(Application.ExecutablePath);
        private Stream trayIconResource;
        private Icon trayIcon;
        private Stream pausedTrayIconResource;
        private Icon pausedTrayIcon;
        private IntPtr hook;
        private WindowReference lastWindow;
        private Task<string> activeRead;
        private int revision;
        private bool paused;
        private bool disposed;

        // 创建托盘菜单和进程外窗口事件监听，平时由 Windows 消息循环等待事件。
        internal TrayContext()
        {
            try
            {
                IntPtr dispatcherHandle = dispatcher.Handle;
                onForeground = QueueForeground;
                hook = Native.SetWinEventHook(Native.EventForeground, Native.EventForeground, IntPtr.Zero,
                    onForeground, 0, 0, Native.SkipOwnProcess);
                if (hook == IntPtr.Zero)
                    throw new Win32Exception();

                menu.Items.Add("暂停自动切换", null, TogglePause);
                startupItem.Click += ToggleStartup;
                menu.Items.Add(startupItem);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("退出", null, (sender, args) => ExitThread());
                menu.Opening += UpdateStartupMenu;
                // 在 EXE 内部读取随系统托盘大小选择的 ICO 帧，不需要外部资源文件。
                trayIconResource = typeof(TrayContext).Assembly.GetManifestResourceStream("FolderSwitch.TrayIcon.ico");
                trayIcon = new Icon(trayIconResource, SystemInformation.SmallIconSize);
                pausedTrayIconResource = typeof(TrayContext).Assembly.GetManifestResourceStream("FolderSwitch.PausedTrayIcon.ico");
                pausedTrayIcon = new Icon(pausedTrayIconResource, SystemInformation.SmallIconSize);
                UpdateTrayAppearance();
                tray.ContextMenuStrip = menu;
                tray.Visible = true;
                QueueForeground(hook, Native.EventForeground, Native.GetForegroundWindow(), 0, 0, 0, 0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // 在普通消息处理阶段识别窗口，保持系统事件回调简短并保留接收顺序。
        private void QueueForeground(IntPtr eventHook, uint eventType, IntPtr window,
            int objectId, int childId, uint threadId, uint timestamp)
        {
            if (!disposed && !paused && objectId == 0 && childId == 0)
                dispatcher.BeginInvoke((Action)(() => ObserveForeground(window)));
        }

        // 在匹配序列后读取路径，同时防止较早的异步操作作用到稍后激活的窗口。
        private async void ObserveForeground(IntPtr window)
        {
            if (disposed || paused)
                return;

            WindowReference current = Classify(window);
            // Alt+Tab 或任务栏预览的临时界面不参与窗口切换序列。
            if (current.Kind == WindowKind.ShellSwitcher)
                return;
            if (current.SameWindow(lastWindow) && current.Kind == lastWindow.Kind)
                return;

            lastWindow = current;
            int ticket = ++revision;
            WindowReference manager = sequence.Observe(current);
            if (manager == null || !Native.MatchesWindow(current, true))
                return;

            Func<bool> isCurrent = () => !disposed && !paused && ticket == revision
                && Native.MatchesWindow(current, true);
            try
            {
                if (!await DialogNavigator.WaitUntilReadyAsync(current, isCurrent))
                    return;

                string path = await ReadFolderAsync(manager, isCurrent);
                if (path != null && isCurrent() && Native.MatchesWindow(manager, false))
                    await DialogNavigator.NavigateAsync(current, path, isCurrent);
            }
            catch (Exception error)
            {
                Debug.WriteLine(error);
            }
        }

        // 快速重复切换时给上一轮查询短暂的收尾时间，仍只允许一个 COM/IPC 查询在途。
        private async Task<string> ReadFolderAsync(WindowReference manager, Func<bool> isCurrent)
        {
            if (activeRead != null && !activeRead.IsCompleted)
                await Task.WhenAny(activeRead, Task.Delay(600));

            for (int attempt = 0; attempt < 2 && isCurrent(); attempt++)
            {
                if ((activeRead != null && !activeRead.IsCompleted) || !Native.MatchesWindow(manager, false))
                    break;

                Task<string> read = FolderSource.ReadAsync(manager);
                activeRead = read;
                if (await Task.WhenAny(read, Task.Delay(1200)) != read)
                {
                    ObserveLateFailure(read);
                    break;
                }

                string path = await read;
                if (path != null)
                    return path;

                // Explorer 新开标签页时，Shell COM 中的视图可能稍晚才注册。
                if (attempt == 0)
                    await Task.Delay(150);
            }
            return null;
        }

        // 已超时的外部查询可能稍后结束，读取异常以免留下未观察的任务错误。
        private static void ObserveLateFailure(Task<string> read)
        {
            read.ContinueWith(failed => Debug.WriteLine(failed.Exception.ToString()), CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }

        // Windows 原生文件对话框优先识别，其余只接受实际的 Explorer 或 XYplorer 窗口。
        private static WindowReference Classify(IntPtr window)
        {
            uint processId;
            Native.GetWindowThreadProcessId(window, out processId);
            WindowKind kind = WindowKind.Other;
            string className = Native.ClassName(window);
            IntPtr owner = IntPtr.Zero;

            if (IsShellSwitcher(className))
                kind = WindowKind.ShellSwitcher;
            else if (className == "#32770" && processId != 0)
            {
                kind = DialogNavigator.IsFileDialog(window) ? WindowKind.Dialog : WindowKind.DialogCandidate;
                owner = Native.GetWindow(window, Native.OwnerWindow);
            }
            else if (processId != 0 && Native.IsWindowVisible(window) && Native.IsWindowEnabled(window))
            {
                try
                {
                    using (Process process = Process.GetProcessById((int)processId))
                    {
                        string name = process.ProcessName;
                        if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase)
                            && (className == "CabinetWClass" || className == "ExploreWClass"))
                            kind = WindowKind.Explorer;
                        else if ((name.Equals("XYplorer", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("XYplorer64", StringComparison.OrdinalIgnoreCase))
                            && IsXyplorerMainWindow(window, className))
                            kind = WindowKind.Xyplorer;
                    }
                }
                catch (ArgumentException) { /* 窗口所属进程已退出。 */ }
                catch (InvalidOperationException) { /* 进程在读取时退出。 */ }
                catch (Win32Exception) { /* 进程信息不可读。 */ }
            }

            return new WindowReference(window, processId, kind, owner);
        }

        // 这些短暂获得前台的系统窗口不会结束正在等待的往返切换。
        internal static bool IsShellSwitcher(string className)
        {
            return className == "MultitaskingViewFrame" || className == "TaskSwitcherWnd"
                || className == "Shell_TrayWnd" || className == "Shell_SecondaryTrayWnd"
                || className == "TaskListThumbnailWnd" || className == "ForegroundStaging"
                || className == "XamlExplorerHostIslandWindow";
        }

        // 传统 XYplorer 的可交互窗口归属于运行时辅助窗口，目录消息必须发给可交互窗口。
        private static bool IsXyplorerMainWindow(IntPtr window, string className)
        {
            IntPtr owner = Native.GetWindow(window, Native.OwnerWindow);
            if (className == "ThunderRT6FormDC")
                return Native.ClassName(owner) == "ThunderRT6Main";
            return className != "ThunderRT6Main" && className != "#32770" && owner == IntPtr.Zero;
        }

        // 暂停和继续都会清空上一次序列，避免把暂停前后的窗口拼接起来。
        private void TogglePause(object sender, EventArgs args)
        {
            paused = !paused;
            revision++;
            lastWindow = null;
            sequence.Reset();
            ((ToolStripItem)sender).Text = paused ? "继续自动切换" : "暂停自动切换";
            UpdateTrayAppearance();
        }

        // 图标和悬停提示跟随同一个暂停状态，切换菜单后立即刷新托盘。
        private void UpdateTrayAppearance()
        {
            tray.Icon = paused ? pausedTrayIcon : trayIcon;
            tray.Text = paused ? "目录速切（已暂停）" : "目录速切";
        }

        // 打开菜单时重新读取登记状态，能反映在程序外部移除启动项的变动。
        private void UpdateStartupMenu(object sender, CancelEventArgs args)
        {
            try
            {
                startupItem.Checked = startup.IsEnabled();
                startupItem.Enabled = true;
            }
            catch (Exception error)
            {
                Debug.WriteLine(error);
                startupItem.Enabled = false;
            }
        }

        // 写入成功后才更新勾选状态，出错时向发起操作的用户反馈原因。
        private void ToggleStartup(object sender, EventArgs args)
        {
            try
            {
                bool enable = !startup.IsEnabled();
                startup.SetEnabled(enable);
                startupItem.Checked = enable;
            }
            catch (Exception error)
            {
                MessageBox.Show("无法修改开机自启动。\r\n" + error.Message, "目录速切",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // 退出时先停止监听，随后释放托盘图标和窗口资源。
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                if (hook != IntPtr.Zero)
                    Native.UnhookWinEvent(hook);
                tray.Visible = false;
                tray.Dispose();
                if (trayIcon != null)
                    trayIcon.Dispose();
                if (trayIconResource != null)
                    trayIconResource.Dispose();
                if (pausedTrayIcon != null)
                    pausedTrayIcon.Dispose();
                if (pausedTrayIconResource != null)
                    pausedTrayIconResource.Dispose();
                menu.Dispose();
                dispatcher.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
