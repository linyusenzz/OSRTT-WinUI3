# OSRTT WinUI3 项目进度汇总

**最后更新：2026-05-06（首页回退双列工作台、分析页图标强化、结果与热力图中文收敛）**

---

## 当前开发方向

- 核心测试链路、结果保存、导入兼容和基础串口协议已经稳定。
- 现在的主要工作重心转向 GUI：页面壳层统一、视觉一致性、图表交互、空状态、加载状态、错误反馈和细节打磨。
- 后续新增功能如果不影响业务正确性，优先从页面体验和信息呈现上做，避免再把重心放回底层协议。

## 一、已完成功能

### 1. 应用框架
- [x] WinUI3 + .NET 10 项目结构搭建
- [x] MVVM 架构（CommunityToolkit.Mvvm）
- [x] 依赖注入（Microsoft.Extensions.DependencyInjection）
- [x] NavigationView 导航框架
- [x] 全局异常处理

### 2. 串口通信（SerialPortService.cs）
与原版 `connectToBoard()` 完全一致：
- [x] 打开串口后**立即**发 `"I1"` + `"VFalse"`，无额外延迟
- [x] Handshake 收到时发 `"N1"`（setCaptureTime 100ms）+ `"L049"`（setFPSLimit）
- [x] **不回 "Handshake"**（回了会触发固件 'H' 命令破坏后续命令）
- [x] FW 版本解析（"FW:2.1" 格式）
- [x] BoardType / UniqueID / Ready to test 解析
- [x] RGB Array 收到后更新 `_rgbLevels`
- [x] DTR 重置 + 设备发现（WMI + COM 端口回退）

### 3. 测试流程（TestRunnerService.cs）
与原版 `launchGameAndWaitForExit()` + `runTest()` 完全一致：
- [x] 预发命令顺序：`"L049"` → `"M{n-1}"` → `"V{bool}"`
- [x] 启动 UE4 游戏 → 等待进程出现
- [x] UE4 支持窗口模式启动（`-windowed -ResX -ResY -WinX -WinY`），由 `BuildGameArgs()` 根据设置生成
- [x] `"T"` 循环（`while(!testMode) port.Write("T")`）
- [x] `RunTest` 在独立线程（new Thread），主线程等游戏进程退出
- [x] 测试完成后 Kill 游戏进程（对应原版 checkWindowThread）
- [x] Gamma 等待：60 秒超时 + CTS 检查（超时后强制继续并显示警告，不再死锁）
- [x] 转换循环：逐行对应原版 runTest() 的双层 for + 10s 超时 + retry
- [x] 测试完成后保存结果到磁盘 + 触发 TestCompleted 事件

### 4. 消息解析
- [x] "Results: " 解析：`Remove(0, 9)` → 正确分离 StartRGB/EndRGB/TimeTaken/SampleCount/Samples
- [x] "Gamma: " 解析：`Remove(0, 7)` → LightLevel = ADC 采样平均值
- [x] "G Test" 嵌套检查（Starting / Complete），与原版逻辑一致
- [x] "NEXT" → `_triggerNextResult = true`
- [x] "TEST CANCELLED" → 取消 CTS，同时置 `_gammaTest = false`（避免 RunTest 线程死锁）
- [x] "ABL warning"（新固件）→ 置 `_gammaTest = false` + 显示错误提示，避免 gamma 阶段卡死

### 5. 测试设置（ResponseTimePage）
- [x] **轮次 NumberBox**（1-10，默认 2，保存到 SettingsService）
- [x] **VSync ToggleSwitch**（默认 Off，保存并传给板卡 `"V{bool}"`）
- [x] **采集时间 ComboBox**（50ms/100ms/150ms，选中后实时发 N0/N1/N2 给板卡）
- [x] 设置持久化（JSON，位于 `%LocalAppData%\OSRTT-WinUI3\settings.json`）
- [x] 开始测试时把轮次和 VSync 传给 `StartResponseTimeTestAsync()`

### 6. 测试结果展示
- [x] ResponseTimePage 测试完成后显示摘要（Avg CRT / IRT / Overshoot / Visual Response Rating）
- [x] ResponseTimePage 显示每条转换明细列表（IRT/PRT/CRT/OS/Visual Response Rating）
- [x] Results 页面支持从内存直接加载（`LoadDirectResults()`）
- [x] Results 页面从磁盘加载历史记录（JSON + CSV）

### 7. 结果保存（ResultsService）
按原版 `runComplete()` 格式双文件输出：
- [x] `001-RAW-OSRTT.csv`：原始 ADC 采样，格式 `startRGB,endRGB,timeTaken,sampleCount,s0,s1,...`
- [x] `001-FULL-OSRTT.csv`：处理后结果，按原版字段顺序输出，使用 `Visual Response Rating` 命名
- [x] `result.json`：完整序列化用于重新加载
- [x] 导入原版 `FULL-OSRTT.csv` 时直接沿用已处理数值，不再重复重算
- [x] 若选中 `RAW-OSRTT.csv`，同目录存在 `FULL-OSRTT.csv` 时优先读取 FULL

### 8. 热力图（HeatmapsPage）
参照原版 `Heatmaps.cs drawTable()` 逻辑：
- [x] N×N 表格（行=StartRGB，列=EndRGB）
- [x] 默认 RT 模式改为 Perceived，贴近原版默认视图
- [x] 支持切换指标：Perceived Response Time / Overshoot % / Visual Response Rating
- [x] 颜色编码（绿/橙/红，阈值与原版 colourKey 一致）
- [x] 测试完成后自动加载（ResultsViewModel.ResultsChanged 事件）

### 9. 文案统一
- [x] 全局用户可见文案中的简称已改为 `Visual Response Rating`
- [x] Results 页、ResponseTime 页、Heatmaps 页相关标题已同步

### 10. 官方文档对照
- [x] 已核对参考文档：`https://andymanic.github.io/OSRTTDocs/docs/osrtt-guide`
- [x] 术语确认：用户可见位置应使用 `Visual Response Rating`，不使用 `VRR Rating`
- [x] `Complete Response Time`：文档说明该值始终包含在输出 CSV 中，WinUI3 已保留该列
- [x] `Initial Response Time` / `Perceived Response Time`：文档说明两者都会输出，且 Perceived 会考虑 overshoot 后的视觉完成时间，WinUI3 已保留两列
- [x] `Overshoot`：文档推荐 gamma corrected RGB value overshoot，WinUI3 默认 `OsMethod` 为 `RGB Values` + `GammaCorrected=true`
- [x] `Visual Response Rating` 计算：官方网页仍描述早期简化公式 `100 - (Initial + Perceived)`，但原版 `ProcessData.cs` 实际代码使用加权评分公式，并将简化公式标注为 `Old style`，因此 WinUI3 保持原版加权评分逻辑
- [x] `Fixed RGB Tolerance`：文档推荐设置说明 RGB5，但原版 `Properties.Settings.Default.rtName` 默认值是 `RGB 10 Tolerance`；WinUI3 当前保持原版默认 RGB10，避免偏离原版程序行为

### 11. Fluent 视觉优化
- [x] Window 层启用 Mica backdrop，作为整个应用的基础材质，并在不支持 Mica 时回退到 Desktop Acrylic
- [x] Light / Dark / System 主题已经接入根元素，保存 Settings 后立即应用到主窗口与页面内容
- [x] 全局 surface / card / control / metric 颜色改为 ThemeDictionary + ThemeResource，避免 Light 模式仍使用暗色硬编码
- [x] AccentButton / NavigationView selection 强制使用 Windows 蓝 `#0078D4`，避免被系统强调色重新染成绿色
- [x] NavigationView 补齐页面图标、品牌 header 和更接近 Fluent 的选中态
- [x] 页面背景改为透明，内容层使用半透明 surface card 形成层级感
- [x] 统一按钮圆角、输入框高度、标题字号与 Results / ResponseTime 指标卡片，让页面更接近 Fluent Design 的卡片式布局
- [x] 全局 ComboBox 弹出层切换为圆角亚克力面板，普通项透明、悬停/选中项使用圆角高亮，减少矩形块感
- [x] 补充共享 `PageContentStackStyle` / `PageHeaderStackStyle` / `MetricGridStyle` / `ChartPanelStyle`，统一 Dashboard、Results、Gamma、LiveView、InputLag、Settings 的页面节奏和图表容器
- [x] InfoBar、ListViewItem、表格文字、Heatmap 指标选择按钮统一圆角、间距、选中态与低对比描边
- [x] Settings 页 Processing 区的 ToggleSwitch 移到右侧控件列，修正与下拉框不对齐的问题
- [x] Dashboard 首页的三个大入口从大卡片改成统一列宽的纵向命令行列表，压低高度并加入图标徽章 / 轻量箭头，减少“空大框”感
- [x] Dashboard 测试入口改为常亮 Fluent 列表：未连接时保持可读并给出中文提示，连接后显示可进入状态；左侧导航和首页主要文案恢复中文
- [x] 继续加深内部 Acrylic 透感，统一卡片 / 输入框 / 弹层 / 菜单的圆角与描边，避免仍然像旧式矩形控件
- [x] 左侧 NavigationView pane 从半透明纯色改为轻量 Acrylic，并移除 `NavigationView` 模板在 pane/content 交界处叠出的硬竖线，让导航壳层更自然透出 Mica / Acrylic 材质
- [x] 进一步覆盖 `NavigationViewContentBackground`、`NavigationViewContentGridBorderThickness`、`NavigationViewContentGridCornerRadius` 等全局资源，消除右侧内容容器默认实心背景和左侧 1px 模板边框造成的暗色竖缝
- [x] 修正上一轮透明壳层导致右侧区域过黑、过空的问题：右侧内容层改为低透明 Acrylic 背景，同时首页 Dashboard 限制最大内容宽度、压缩测试入口高度并提升 Expander 圆角/描边，让宽屏下不再铺成巨大灰块
- [x] 修正 NavigationView pane/content 交界处不自然的抽屉圆角：全局将 WinUI 模板会读取的 `OverlayCornerRadius` 压为 0，并新增独立 `OSRTTOverlayCornerRadius` 继续保留 Flyout / MenuFlyout 的 12px 圆角
- [x] Results 分析图表的模式切换改成色块 + 文本的 Fluent 按钮样式，并让 ScottPlot 图表真正跟随实际深色主题渲染，避免暗色下轴线/刻度/图例发虚
- [x] Dashboard 从单列留白改为双列工作台：左侧保留主流程，右侧新增运行概览、当前配置、快速入口和操作建议，减少超宽屏下的空洞感
- [x] Dashboard 首页回退为单列主工作区，避免双列首页在宽屏下显得空且重心分散
- [x] Results / Heatmaps 的分析工具条补强图标对比度与圆角状态，减少深色模式下图标发虚和控件漂浮感
- [x] 结果页与热力图页文案继续中文化，保留技术术语但避免首页 / 分析页再次回到全英文
- [ ] 后续继续做窄窗口响应式布局，尤其是 Dashboard 测试入口、ResponseTime 指标卡片和 Results 工具栏换行

### 12. 依赖注入修复
- [x] `ResultsViewModel` 改为 `AddSingleton`（原来是 Transient，跨页面数据不共享）
- [x] `HeatmapViewModel` 改为 `AddSingleton`（同上）
- [x] `MainViewModel` 改为 `AddSingleton`

### 13. ResultsPage 收敛
- [x] ResultsPage 图表区改用共享 `CompactExpanderContentStackStyle`，减少页面局部排版重复
- [x] ResultsPage 明细表头和行模板改用共享 `ResultsTableRowGridStyle`
- [x] CRT/PRT/IRT 三条 ScottPlot 曲线配置收敛为 `AddResponseSeries(...)`，保留原有配色、图例和高亮行为
- [x] 图表模式切换改为 `RadioButton.Tag` 驱动，移除硬编码控件名分支和未使用标题逻辑
- [x] 已对 ResultsPage / ResponseTimePage / HeatmapsPage 做快速重复扫描，确认 ResultsPage 重复密度明显下降；剩余重复主要集中在其他页面的 Expander 对齐属性和跨页壳层约定
- [x] Processed Transitions 表格改为圆角图表面板内的横向可滚动 ListView，固定最小列宽，长文本使用 ellipsis，避免窄窗口下互相挤压

---

## 二、待完成功能

### 高优先级

#### 1. GUI 收敛与页面体验
- [x] 第一轮统一页面壳层、标题层级、卡片间距和控件对齐规则
- [x] 第一轮统一按钮、下拉框、NumberBox、ToggleSwitch、Expander 的视觉细节
- [ ] 补齐空状态 / 加载状态 / 错误提示 / 禁用态 / 选中态
- [x] 让 Results / ResponseTime / Heatmaps / LiveView / Gamma / InputLag 的视觉语言更一致
- [ ] 继续减少页面间局部样式分叉，优先抽到共享 style / resource

#### 2. 结果图表与单条波形
- [x] Results 页 — 所有转换的 CRT/IRT/PRT 折线图（ScottPlot WinUIPlot，支持 Complete/Perceived/Initial 切换高亮）
- [ ] ResponseTimePage / Results 页 — 单条转换波形图（ADC 采样原始数据，需选中某条转换后显示）

#### 3. Dashboard 设置面板
- [x] Monitor 下拉：接 DisplayService，列出当前显示器，持久化选中
- [x] FPS Limit 下拉：1000/540/500/480/360/240/170/165/144/120/100/75/60 选项，选中后发 "L{key:000}" 命令（与原版 setFPSLimit() 完全一致）
- [x] Capture Time 下拉：50/100/150ms，选中后发 N0/N1/N2，持久化
- [x] VSync 下拉：Off/On，持久化
- [x] Test Runs NumberBox：1-10，持久化
- [x] **Game Window 下拉**：Fullscreen / Windowed 50% / Windowed 25% / Windowed 10%，选中后传 UE4 启动参数（避免 ABL），持久化
- [x] Test Settings Expander 改为**默认展开**（`IsExpanded="True"`，原来是 False 导致用户以为控件不可用）
- [x] 所有设置从 SettingsService 恢复，保存到同一个 settings.json

#### 4. Live View 页面
- [ ] 连接板卡后实时显示 ADC 波形（对应原版 LiveView 窗口）

### 中优先级

#### 5. Gamma 校准页面
- [ ] 显示 gamma 校准曲线（与已采集的 _gammaData 对接）

#### 6. 输入延迟测试
- [ ] IL: 消息解析与显示
- [ ] InputLagPage 功能接入

#### 7. 结果页增强
- [ ] 从磁盘加载后也能显示热力图（当前只支持刚测完的内存数据）
- [ ] 支持导出 Excel（对应原版 SaveToExcel.cs）
- [ ] 进一步校准 RAW 直导入路径，尽量贴近原版处理边界条件
- [ ] FULL CSV 表头目前按默认 RGB10 输出；后续如果 Settings 页接入 RGB5/RGB10 切换，需要按实际 `rtMethod.Tolerance` 动态输出 RGB5/RGB10，和原版 `ResultsView.cs` 一致
- [ ] 继续将页面内容改造成更强的 Fluent card 分层，减少页面间视觉差异

### 低优先级

#### 8. 固件更新 UI
#### 9. 亮度校准窗口

---

## 三、固件协议参考

### 板卡命令（PC → 板卡）
| 命令 | 含义 |
|------|------|
| `I1` | 初始化（轮次-1），触发完整响应链（Handshake 等） |
| `M{n-1}` | 静默设置轮次（不触发 Handshake 链） |
| `V{True/False}` | VSync 设置 |
| `N0/N1/N2` | 采集时间（50ms/100ms/150ms） |
| `L049` | FPS 限制按键（默认 49='1'） |
| `T` | 进入测试模式（循环发直到收到 "Ready to test"） |
| `{i}{k}` | 转换命令（从索引 i 到 k） |
| `X` | 取消/停止 |

### 板卡消息（板卡 → PC）
| 消息 | 含义 |
|------|------|
| `FW:2.1` | 固件版本 |
| `Runs:N`, `BoardType:1`, `FPS Key:49` | 初始化响应 |
| `RGB Array:0,51,...` | 灰阶数组 |
| `Handshake` | 握手完成（**不回复**，只发 N1+L049） |
| `Ready to test` | 已进入 T 模式，等待按钮 |
| `Test Started` | 按钮已按，测试开始 |
| `G Test Starting` | Gamma 开始 |
| `Gamma: r,r,t,n,s0,...` | Gamma 数据 |
| `G Test Complete` | Gamma 完成 |
| `Results: s,e,t,n,s0,...` | 转换结果 |
| `NEXT` | 准备下一条命令 |
| `TEST CANCELLED - LIGHT LEVEL:N` | 光线异常，取消（会置 `_gammaTest=false`） |
| `ABL warning ...` | 新固件：显示器 ABL 触发警告（会置 `_gammaTest=false`，建议改用窗口模式） |

### 固件默认 RGBArr（Pro 板）
```
int RGBArr[] = {0, 51, 102, 153, 204, 255};
char Keys[]  = {'q', 'z', 's', 'e', 'c', 'f'};
```
共 6 个灰度级，C(6,2)=15 对，每对双向 = **30 次转换/轮**。

---

## 四、编译状态

- 平台：.NET 10 + Windows App SDK 1.8
- 编译：✅ 0 错误（当前存在一批预存 nullable / MVVMTK0045 / ScottPlot obsolete 警告，不影响运行）
- 运行：✅ x64 Debug 输出已直接启动验证通过；仍建议用 Visual Studio 或下方指定命令启动（见"启动说明"）
- 设备连接：✅ 串口正常，握手正确
- 测试流程：✅ 完整跑通（gamma → 转换循环 → 结果处理）
- 结果展示：✅ ResponseTimePage 摘要 + 明细列表
- 热力图：✅ 测试完成后自动显示
- 磁盘保存：✅ RAW + FULL + JSON 三文件
- Results 图表：✅ CRT/IRT/PRT 折线图（ScottPlot WinUIPlot，三色分层，切换高亮）
- ResultsPage 收敛：✅ 图表曲线配置、图表区排版、明细表行样式已收敛到共享 helper / style
- Dashboard 设置：✅ Monitor/FPS/CaptureTime/VSync/Runs/GameWindow 全部接入，Test Settings 默认展开
- RawResults 传递：✅ TestRunnerService.LastResult 暴露原始 ADC 数据，ResultsViewModel.RawResults 存储供波形图用
- Gamma 死锁修复：✅ 60s 超时 + CTS 检查 + TEST CANCELLED / ABL warning 均会解锁 gamma 等待
- Game Window 模式：✅ 支持 Fullscreen / 50% / 25% / 10% 窗口启动，用 GetSystemMetrics 获取屏幕分辨率，居中显示

### 启动说明（重要）

`dotnet build`（无 Platform 参数）输出到 `bin\Debug\...\win-x64\`，该路径下的 exe **无法直接启动**（退出码 0xC000003B，疑为 App Runtime bootstrapper 路径问题）。

**正确构建命令**（与 Visual Studio 输出路径一致）：
```powershell
cd "C:\Users\38933\Desktop\OSRTT\OSRTT-WinUI3\OSRTT-WinUI3"
dotnet msbuild -p:Configuration=Debug -p:Platform=x64 --nologo
```
输出到：`bin\x64\Debug\net10.0-windows10.0.26100.0\OSRTT-WinUI3.exe`

2026-05-05 验证：按上述 x64 命令构建后，直接启动 `OSRTT-WinUI3.exe` 成功，进程保持运行。

**推荐方式：直接用 Visual Studio 打开 `OSRTT-WinUI3.sln` 按 F5 调试运行。**

---

## 五、技术架构

```
OSRTT-WinUI3/
├── App.xaml.cs              # 入口 + DI 注册（ResultsVM/HeatmapVM 为 Singleton）
├── MainWindow.xaml          # NavigationView 主窗口
├── Models/
│   ├── DeviceInfo.cs
│   └── ProcessDataModels.cs # RawResultData, ProcessedResult, GammaResult, RunSettings
├── Services/
│   ├── SerialPortService.cs # 串口（与原版 connectToBoard + Read 完全一致）
│   ├── TestRunnerService.cs # 测试流程（与原版 launchGameAndWaitForExit + runTest 一致）
│   │                        # LastResult 属性：TestCompleted 前设置，含 ProcessedResults + RawResults
│   ├── ProcessDataService.cs
│   ├── ResultsService.cs    # 保存/加载（RAW + FULL CSV + JSON）
│   ├── SettingsService.cs   # JSON 持久化（%LocalAppData%\OSRTT-WinUI3\）
│   ├── ChartThemeService.cs # ScottPlot 主题（透明背景 + 灰色轴线）
│   └── DisplayService.cs / UpdateService.cs
├── ViewModels/
│   ├── MainViewModel.cs     # Singleton
│   ├── ResultsViewModel.cs  # Singleton（LoadDirectResults 可带 rawResults 参数）
│   │                        # RawResults 属性存储原始 ADC 数据供波形图使用
│   ├── HeatmapViewModel.cs  # Singleton（SetData + drawTable 逻辑）
│   └── ...
└── Pages/
    ├── DashboardPage.xaml   # Monitor/FPS/CaptureTime/VSync/Runs/GameWindow 设置面板（默认展开）
    ├── ResponseTimePage.xaml  # 轮次/VSync/采集时间设置 + 测试控制 + 结果列表
    ├── HeatmapsPage.xaml      # 动态构建 N×N 彩色表格
    ├── ResultsPage.xaml       # CRT/IRT/PRT 折线图（ScottPlot）+ 明细列表 + 磁盘加载
    └── ...
```

---

## 六、给下一个 AI 的交接说明

> 本节帮助继续开发的 AI 快速定位上下文，避免重复推导已知信息。

### 6.1 开发环境与编译

- **编译（验证用）**：`dotnet build -c Debug --nologo`（在 `OSRTT-WinUI3/OSRTT-WinUI3/` 目录下执行，只验证 0 错误）
- **编译（可运行）**：`dotnet msbuild -p:Configuration=Debug -p:Platform=x64 --nologo`，输出到 `bin\x64\Debug\net10.0-windows10.0.26100.0\`
- **推荐运行方式**：用 Visual Studio 打开 `OSRTT-WinUI3.sln`，平台选 x64，F5 运行
- ⚠️ `dotnet build`（无 Platform=x64）输出的 exe 在该机器上无法直接启动（退出码 0xC000003B）
- **当前状态**：0 错误，约 223 个 nullable / MVVMTK0045 / ScottPlot obsolete 警告（已存在，不影响运行，勿修复）
- **平台**：.NET 10 + Windows App SDK 1.8.260416003 + ScottPlot.WinUI 5.0.55
- **原版参考代码**：`C:\Users\38933\Desktop\OSRTT\OSRTT Launcher\OSRTT Launcher\`（WinForms 原版，用于核对业务逻辑）

### 6.2 关键设计决策（勿改动）

| 决策 | 原因 |
|------|------|
| `ResultsViewModel` / `HeatmapViewModel` / `MainViewModel` 均为 `Singleton` | 跨页面共享数据，改成 Transient 会导致数据不同步 |
| `SerialPortService` 连接后**不回复 "Handshake"** | 回复会触发固件 'H' 命令，破坏后续握手链 |
| `TestRunnerService.RunTest()` 在独立 `Thread` 运行 | 原版设计，`Thread.Sleep` 阻塞循环依赖非 UI 线程 |
| FPS 命令格式：`"L" + int.Parse(key).ToString("000")` | 与原版 `setFPSLimit()` 完全一致；key 是键盘键的 ASCII 十进制值 |
| 采集时间命令：`N0` / `N1` / `N2` | 对应 50ms / 100ms / 150ms，握手时默认发 N1 |
| `_gammaTest` 在 `StartResponseTimeTestAsync` 中**预设为 true** | 与原版一致；RunTest 线程依赖此值等待 gamma 完成。`while (!_testStarted)` 和 `while (_gammaTest)` 均加了 CTS 检查，保证 Stop 按钮能退出 |
| Game Window 参数由 `BuildGameArgs()` 生成 | 使用 `user32.dll GetSystemMetrics` 获取主屏分辨率（非 UI 线程安全），UE4 接受 `-windowed -ResX -ResY -WinX -WinY` |

### 6.3 下一步优先工作（GUI 优先）

#### 🔴 高优先级

**① GUI 收敛与页面一致性**
- 目标：统一各页面的壳层、标题、间距、控件视觉和空状态，让整个应用看起来像一个产品，而不是几个页面拼起来的 demo。
- 优先动作：
  - 把可复用的 card、expander、表格行、按钮和输入控件样式继续往全局资源收。
  - 优先处理 Results / ResponseTime / Heatmaps / LiveView / Gamma / InputLag 的页面差异。
  - 补齐加载中、无数据、失败提示、禁用态和只读态。
  - 让图表标题、图例、表格头、按钮文案和边距规则统一。

**② 单条转换波形图（ADC 采样）**
- 目标：在 ResultsPage 或 ResponseTimePage 点击某条转换后，弹出或内嵌显示该条的 ADC 原始采样曲线，并标注 IRT / PRT / CRT 端点
- 数据来源：`ResultsViewModel.RawResults`（`List<RawResultData>`），每条包含 `Samples: List<int>`（ADC 采样值）、`SampleTime`（采样间隔 ms）、`StartingRGB`、`EndRGB`
- 实现建议：
  - 在 `ResultsPage` 的 ListView 中监听 `SelectionChanged`，取选中的 `ProcessedResult` 对应索引的 `RawResults[i]`
  - 用 `ScottPlot WinUIPlot` 绘制折线（X = 时间 ms，Y = ADC 值）
  - 用 `plot.Add.VerticalLine()` 标注 `InitStartIndex * SampleTime`（IRT 起点）、`InitEndIndex`（IRT 终点）、`CompEndIndex`（CRT 终点）
  - `ProcessedResult` 的 `InitStartIndex / InitEndIndex / PerStartIndex / PerEndIndex / CompStartIndex / CompEndIndex` 对应 ADC 数组的下标

**③ Live View 实时波形**
- 目标：设备连接后，实时显示光传感器 ADC 信号
- `SerialPortService.RawMessageReceived` 事件会收到所有原始消息；结果行格式为 `"Results: s,e,t,n,s0,s1,..."`，Gamma 行为 `"Gamma: r,r,t,n,s0,..."`
- 实时数据需要通过另一个事件或轮询 `_rgbLevels` 暴露（SerialPortService 目前无专门的 LiveView 数据事件，需新增）
- 建议在 `SerialPortService` 新增 `event EventHandler<List<int>> LiveSamplesReceived`，在 `OnRawMessage` 解析 `"Results:"` 时同时触发

#### 🟡 中优先级

**④ Gamma 校准页面**
- `TestRunnerService._gammaData`（`List<GammaResult>`）已收集 gamma 数据（RGB → LightLevel）
- `GammaViewModel.cs` 和 `GammaPage.xaml` 骨架已存在，但内容为空
- 需要：用 ScottPlot 画 gamma 曲线（X = RGB 值 0-255，Y = LightLevel），与理想 gamma 2.2 曲线对比
- gamma 数据目前**不从 TestRunnerService 传出**，需在 `TestCompleted` 前通过属性或事件暴露

**⑤ 磁盘结果加载后的热力图**
- 当前：从磁盘加载结果后，`ResultsViewModel.Results` 更新 → `ResultsChanged` 触发 → `HeatmapsPage.OnResultsChanged()` 调用 `_vm.SetData()`
- 问题：`HeatmapsPage` 只在页面已打开时监听事件；如果先加载结果再导航到热力图，热力图页面刚构造时会自动调用 `OnResultsChanged`，理论上已经 OK
- 若实测发现热力图不更新，检查 `HeatmapsPage` 构造函数里 `Loaded` 事件中的 `OnResultsChanged()` 调用是否正确触发

**⑥ 输入延迟测试（InputLag）**
- `InputLagPage.xaml` / `InputLagViewModel.cs` 骨架已存在
- 板卡协议中 `IL:` 消息格式尚未在 `SerialPortService.OnRawMessage` 中解析
- 原版代码参考：`OSRTT Launcher\InputLagProcRV.cs`

#### 🟢 低优先级

**⑦ 结果页导出 Excel**
- 原版 `SaveToExcel.cs` 使用 EPPlus，可引入 `EPPlus` NuGet 包实现
- `ResultsViewModel.BuildCsvContent()` 已有 CSV 数据，转 Excel 只需套壳

**⑧ 固件更新 UI**
- `UpdateService.cs` 已有版本检查逻辑，缺 UI 展示和下载流程

### 6.4 常见陷阱

1. **UI 线程切换**：所有 UI 操作必须通过 `DispatcherQueue.TryEnqueue()`，ScottPlot 的 `Refresh()` 也需在 UI 线程调用
2. **事件订阅泄漏**：`ResponseTimePage` 在测试开始时订阅 `_testRunner` 事件，测试完成/取消后必须通过 `UnsubscribeTestEvents()` 取消订阅，否则下次测试会收到多次回调
3. **ScottPlot 5.x API**：与 4.x 差异大。自定义 X 轴标签用 `ScottPlot.TickGenerators.NumericManual`；透明背景需同时设置 `FigureBackground` 和 `DataBackground`；画线用 `plot.Add.Scatter()` 或 `plot.Add.ScatterLine()`
4. **FPS key 格式**：`"L049"` 中的 `049` 是键盘键 ASCII 值（049='1'），不是 FPS 数值本身。49fps 对应的 key 是 `"49"`（即'1'），60fps 对应 `"48"`（即'0'）—— 这与直觉相反，勿混淆
5. **Singleton vs Transient**：新增 ViewModel 若需跨页面共享数据，必须在 `App.xaml.cs` 注册为 `AddSingleton`
6. **Gamma 死锁根因**：`_gammaTest` 预设为 true，若板卡因 ABL / 光感器异常不发 "G Test Complete"，RunTest 线程会永远阻塞。已修复：`TEST CANCELLED` 和 `ABL warning` 消息均会置 `_gammaTest = false`，同时有 60s 硬超时兜底
7. **Dashboard Expander 默认折叠**：Test Settings 之前是 `IsExpanded="False"`，导致用户以为设置控件不存在或不可用。已改为 `IsExpanded="True"`
8. **新固件 "ABL warning" 消息**：2026-05 新固件（commit "Added test delay for low latency monitors, and ABL warning"）会在亮度过高时发此消息。建议使用 Windowed 25% 模式避免触发 ABL
