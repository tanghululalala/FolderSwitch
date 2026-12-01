# 目录速切（FolderSwitch）

这是一个主要供作者个人自用的 Windows 小工具，由 AI 辅助开发。目录快速切换的使用体验参考了 Listary 的 Quick Switch 功能。 [Listary 快速切换](https://help.listary.com/zh-Hans/quick-switch)

双击 `FolderSwitch.exe`，程序会在 Windows 通知区域显示图标。打开系统的「打开」或「另存为」对话框，切到资源管理器或 XYplorer，进入目标目录，再切回同一个对话框。工具会跳转到文件管理器当前的目录，保留文件名，由你确认打开或保存。

使用时只需要 `FolderSwitch.exe`。托盘图标已嵌入程序，运行时使用 Windows 自带的 .NET Framework。

- 单击切窗口或使用 `Alt+Tab` 都可以。工具通过前台窗口事件驱动，无需额外热键、文件索引或定时扫描。
- 右键托盘图标可以暂停、继续或退出。首次打开对话框时沿用该应用的默认目录。
- 托盘蓝底白箭头表示运行，橙底深色双竖线表示已暂停。
- 启动后向 GitHub 检查一次正式版本。有新版时，托盘图标右上角出现红点，右键点击「发现新版本」可打开下载页。点击菜单里的版本号可打开项目仓库。
- 右键勾选「开机自启动」，程序会在当前用户登录 Windows 后运行。取消勾选即可关闭。移动 EXE 后，在新位置重新开启以更新启动路径。
- 「打开」或「另存为」已经在目标目录时，会跳过导航和文件列表重载。
- 首版支持标准 Windows 文件对话框。自定义对话框、Shell 虚拟目录和高权限窗口可能无法切换。
- 如果 Listary 的自动快速切换也在运行，试用时可先从托盘退出 Listary，便于确认是哪一个工具触发了跳转。

## 本地构建

使用 Windows 自带的 .NET Framework C# 编译器。运行以下命令生成 `FolderSwitch.exe` 并执行窗口切换、路径和自启动检查。自启动检查使用临时注册表项。

构建时从 `VERSION` 读取版本号并嵌入 EXE。发布时使用对应的 `v` 前缀标签，例如 `v0.2.0`。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

## 许可证

[MIT](LICENSE)
