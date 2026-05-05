# OSRTT WinUI3

OSRTT WinUI3 是对原版 OSRTT WinForms 启动器的现代化迁移版本，目标是在尽量保持原版硬件协议、测试流程、计算逻辑和文件格式兼容的前提下，逐步把桌面端体验迁移到 WinUI 3 + Fluent Design。

当前项目已经完成核心测试链路和结果处理链路，接下来的主要开发方向是 GUI：页面一致性、图表交互、设置体验、结果浏览、Live View/Gamma/Input Lag 等可视化页面。

## 当前状态

- WinUI 3 + .NET 10 项目结构已建立，使用 MVVM 和依赖注入组织页面、ViewModel 和服务。
- 串口连接、握手命令、测试启动、Gamma 等待、转换循环、取消/ABL 异常处理已按原版行为对齐。
- 结果保存支持 `RAW-OSRTT.csv`、`FULL-OSRTT.csv` 和 `result.json`，并兼容导入原版 FULL/RAW 结果。
- Dashboard 已接入 Monitor、FPS Limit、Capture Time、VSync、Test Runs、Game Window 等设置，并持久化到本地 JSON。
- Response Time 页面可显示测试摘要和转换明细。
- Results 页面已接入 ScottPlot WinUI 折线图，可查看 CRT/PRT/IRT，并支持从磁盘加载历史结果。
- Heatmaps 页面已按原版表格逻辑显示 Perceived Response Time、Overshoot 和 Visual Response Rating。
- 主窗口和页面已使用 Mica / Desktop Acrylic fallback、透明页面根、ThemeDictionary 主题资源、共享 surface card、共享控件样式等 Fluent 视觉基础。
- 最近一轮又进一步收敛了页面壳层、圆角面板、图表容器和 Results 表格的窄窗口体验，减少了默认 WinUI 控件的生硬感。

## 当前 GUI 优先级

1. 继续收敛页面布局和共享样式，优先改全局资源，减少页面局部样式重复。
2. 继续补齐 Light/Dark 下的页面细节，包括更完整的空状态、加载状态、错误提示、禁用态和键盘可达性。
3. 完善 Results/ResponseTime 的单条转换 ADC 波形图，点击转换后显示原始采样曲线并标注 IRT/PRT/CRT 端点。
4. 做实 Live View 页面，连接板卡后实时显示光传感器 ADC 波形。
5. 做实 Gamma 页面，显示已采集 gamma 曲线并对比参考曲线。
6. 做实 Input Lag 页面，接入 `IL:` 消息解析、展示和结果保存。
7. 推进页面级本地化；当前中文模式主要覆盖 shell/navigation 和 Settings，业务页面仍以英文为主。

## 技术栈

| 组件 | 当前版本/方案 |
|------|---------------|
| 框架 | .NET 10 |
| UI | WinUI 3 |
| Windows App SDK | 1.8.260416003 |
| 架构 | MVVM |
| MVVM 工具 | CommunityToolkit.Mvvm 8.4 |
| DI | Microsoft.Extensions.DependencyInjection 10 |
| 图表 | ScottPlot.WinUI 5.0.55 |
| 串口 | System.IO.Ports 9.0.4 |
| 数值计算 | MathNet.Numerics 5.0 |
| 设置存储 | `%LocalAppData%\OSRTT-WinUI3\settings.json` |
| 包模式 | Unpackaged (`WindowsPackageType=None`) |

## 编译和运行

推荐使用 Visual Studio 打开 `OSRTT-WinUI3.sln`，平台选择 `x64` 后 F5 运行。

命令行验证构建：

```powershell
cd "C:\Users\38933\Desktop\OSRTT\OSRTT-WinUI3\OSRTT-WinUI3"
dotnet msbuild -p:Configuration=Debug -p:Platform=x64 --nologo
```

可直接启动的输出位于：

```text
bin\x64\Debug\net10.0-windows10.0.26100.0\OSRTT-WinUI3.exe
```

注意：在当前机器上，未指定 `Platform=x64` 的 `dotnet build` 可用于编译检查，但其默认输出路径下的 exe 可能无法直接启动。

## 项目结构

```text
OSRTT-WinUI3/
├── OSRTT-WinUI3.sln
├── CURRENT_STATUS_AND_TODO.md
├── compatibility-notes.md
└── OSRTT-WinUI3/
    ├── App.xaml / App.xaml.cs
    ├── MainWindow.xaml / MainWindow.xaml.cs
    ├── Models/
    ├── Services/
    │   ├── SerialPortService.cs
    │   ├── TestRunnerService.cs
    │   ├── ProcessDataService.cs
    │   ├── ResultsService.cs
    │   ├── SettingsService.cs
    │   ├── ChartThemeService.cs
    │   └── DisplayService.cs / UpdateService.cs
    ├── ViewModels/
    ├── Pages/
    └── Styles/
```

## 维护规则

- 原版协议和计算逻辑优先保持兼容；UI 调整不要顺手改动硬件命令、测试线程或结果算法。
- 需要跨页面共享数据的 ViewModel 使用 Singleton，尤其是 `MainViewModel`、`ResultsViewModel` 和 `HeatmapViewModel`。
- WinUI 3 弹窗必须设置 `XamlRoot`；文件/文件夹选择器必须通过 Win32 句柄初始化。
- UI 更新和 ScottPlot `Refresh()` 需要通过 `DispatcherQueue` 回到 UI 线程。
- Fluent 视觉改动要小步验证；当前运行时下 in-app acrylic 曾导致启动崩溃，暂时优先使用 Mica 和稳定的 shared resources。

更完整的进度、协议说明和交接信息见 `CURRENT_STATUS_AND_TODO.md`。
