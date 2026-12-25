# Forma · 随形的实现与测试

构建在 Windows x64 上本地完成。使用 64 位 PowerShell 7 内置的 Roslyn 和系统 .NET Framework 4.8 引用程序集。应用入口在 `Program.cs`。运行时需要 WPF、WinForms 和 Windows 窗口管理 API。默认构建不引用任何测试文件或 WebView2。

## 数据流

1. `Windows.cs` 以窗口句柄、进程和进程启动时间区分多个同名窗口。`Desktops.cs` 仅读取桌面状态。前排可见度只作提示，完全被遮挡的普通窗口也可以参与。
2. `QuickLayout.cs` 从当前桌面生成名单。受保护窗口显示原因，最小化窗口默认折叠。选择和预览保留同一组身份。确认时重新核对屏幕、用途和窗口状态。
3. `TrackingLimits.cs` 在排版前限时查询窗口尺寸约束。参见微软的 [WM_GETMINMAXINFO](https://learn.microsoft.com/en-us/windows/win32/winmsg/wm-getminmaxinfo) 和 [SendMessageTimeoutW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendmessagetimeoutw)。应用可能忽略消息或在之后修改尺寸，最终以系统边界回读为准。
4. `WindowUse.cs` 把进程和窗口标题映射到用途。浏览器中的分析页、卡片页、普通网页彼此分开。手调尺寸以逻辑像素保存，用本地上下文摘要区分页面。一个页面同名副本过多且无明确对应时，放弃猜测。
5. `AdaptiveTiling.cs` 分别搜索横向与纵向的分组。先满足最小尺寸，再给手调尺寸和不同用途分配可读空间，最后按权重分配剩余面积。多窗口使用有界搜索，允许留白。`Packing.cs` 处理固定窗口、保留区域和复杂空隙。`QuickLayout.cs` 在必要时尝试同一桌面的其他物理屏幕。算法是启发式搜索，未找到可行解时会提示调整名单。
6. `Session.cs` 在应用前写入恢复快照，批量移动后检查实际位置。对延迟改变位置的应用，快捷分屏在没有新输入时额外尝试一次。失败则回滚，未能还原时保留中断记录。屏幕、身份、尺寸约束、用途和已确认位置一致时复用上次结果。
7. `Activity.cs`、`Focus.cs` 与 `FocusController.cs` 依据前台窗口、鼠标事件和系统活动时间估计意图。只使用活动类别，不保存输入文本。QSim 可从主位展开到工作区，Muxboard 屏蔽自动放大。`Motion.cs` 负责平滑移动和慢窗口降级。`WindowWatch.cs` 区分手调边框与临时动画。

## 调试与验证

在仓库根目录执行下列命令。每一组都重新构建测试程序，日志留在本机。

```powershell
pwsh -NoProfile -File .\test.ps1
pwsh -NoProfile -File .\test.ps1 -Suite Desktop
pwsh -NoProfile -File .\test.ps1 -Suite Browser
```

- **Unit** 测试排版、权重、混合缩放、负坐标、恢复、聚焦策略、配置迁移和动画路径。默认用例不移动应用窗口。
- **Desktop** 是针对横屏 2560 × 1440 加右侧竖屏 1440 × 2560、缩放 100% 的交互回归。要求 Windows 桌面会话可用，当前桌面至少有两个可排版普通窗口，且没有进行中的恢复操作。脚本会显示测试界面，临时使用四个测试热键。实窗变更在子进程内进行，仅对当前工作窗口做只读预览。输出在 `验证/`，动态环境不满足条件时可单独运行 Unit。
- **Browser** 用 WebView2 加载内存中的示例 HTML，测量页面重排和五张卡片是否可见。需要本机安装 WebView2 运行时，并将同版本的 .NET Framework 版 `Microsoft.Web.WebView2.Core.dll`、`Microsoft.Web.WebView2.WinForms.dll` 和 x64 `WebView2Loader.dll` 放入仓库根目录的 `测试环境/`。测试使用的 SDK 版本为 1.0.4402.50。普通构建和其他测试无需这些文件。

测试程序集的入口是 `Tests.cs`。桌面运行器可单独传入 `live stack`、`live purpose`、`live e2e geometry long`、`live motion long`、`ui`、`host`、`quick`、`split` 和 `preflight`。桌面实测应串行执行，避免共用同一份日志。README 里的示例来自 `live purpose` 的隔离窗口。

本地日志、窗口记录、测试浏览器配置与可执行文件不纳入版本管理。
