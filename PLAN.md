# DesktopSpark — Windows 屏幕叠层装饰框 · 完整规划

## 一、产品定位与总体思路

- **形态**：常驻桌面的「屏幕边框」——沿每个显示器四边绘制一圈装饰带（可发光、可流动、可挂装饰元素），不遮挡内容、不抢焦点、不挡鼠标。
- **两类运行模式**：
  - **装饰模式**：整窗点击穿透，鼠标键盘照常操作桌面；
  - **配置模式**：边框变为可交互（四角拖拽手柄实时调厚度/圆角）+ 独立设置面板。
- **核心体验**：开机自启、静默常驻、多显示器/分辨率/DPI 自适应、预设一键换肤。
- **项目名**：DesktopSpark（沿用现有仓库名）。

## 二、技术选型比较

### 2.1 窗口形态层：transparent topmost vs 桌面层绘制（WorkerW）

| 维度 | 透明置顶叠层（Topmost Overlay） | 桌面层绘制（WorkerW 壁纸层） |
|---|---|---|
| 原理 | `WS_EX_LAYERED` 无框窗口置顶于所有窗口/任务栏之上 | 挂到 Explorer 的 `WorkerW` 窗口之下，位于图标与壁纸之间（Wallpaper Engine 式） |
| 遮挡关系 | 盖住一切（含任务栏角落），边框「悬于桌面上方」 | 在图标/窗口之下，图标压边框 |
| 实现难度 | 低，Z 序与穿透控制成熟 | 中，需 `FindWindow("WorkerW")` + `SetWindowPos` 做 Z 序 hack，Explorer 重启需恢复 |
| 适合场景 | 边框应永远可见、覆盖任务栏角落也自然 | 「壁纸类」大面积特效 |
| 结论 | **一期采用**：装饰框语义上就该压在最上层 | **远期扩展**：作为「壁纸模式」，复用同一渲染核心 |

### 2.2 技术栈层：WPF / WinUI 3 / Win32+D2D / 其他

| 方案 | 透明与穿透 | 每显示器 DPI | 动画/华丽视觉 | 开发效率 | 结论 |
|---|---|---|---|---|---|
| **WPF（.NET 10 LTS）** | `AllowsTransparency=True` + `WindowStyle=None`，逐像素 Alpha 成熟；`WS_EX_TRANSPARENT` 整窗穿透、可运行时切换 | PerMonitorV2 manifest；.NET 9 起 WPF 跨屏缩放已大幅改善，混合 DPI 最稳策略仍是「每显示器独立窗口 + `WM_DPICHANGED` 重建」 | Storyboard / `CompositionTarget.Rendering` / **ShaderEffect(HLSL)** 粒子发光皆强 | ★★★★★（XAML 生产力最高，设置界面顺手） | **首选** |
| WinUI 3（Windows App SDK） | 可做透明顶层窗，但 layered/backdrop 组合限制多，初始化与打包链路较重 | 原生 PerMonitorV2，最好 | Fluent/Mica 漂亮，但边框级特效自由度低于自绘 | ★★★ | 备选：追求系统 Fluent 质感时；也可仅作设置面板皮肤（WPF↔WinUI 互操作岛） |
| Win32 + Direct2D / DirectComposition | 完全手动控制，最灵活 | 显式像素级计算，最可控 | D2D 性能最强，粒子/合成上限最高 | ★★（无 XAML，设置 UI 需另配） | **二期性能兜底**：渲染核心下沉 D2D 的预留口 |
| Avalonia UI | 透明/穿透可配 | PerMonitorV2 好 | 中上 | ★★★★ | 仅当要跨平台（macOS/Linux）时选 |
| Electron / Tauri（WebView2） | 透明窗成熟（`pointer-events:none`） | 好 | 强（CSS/JS 动画） | ★★★★ | 内存占用大，与「桌面常驻小工具」气质不符 |

### 2.3 选型结论

- **主框架：WPF + .NET 10（LTS，2027 年当前）**。理由：透明叠层/点击穿透方案最成熟、XAML 快速搭设置界面、HLSL 着色器足以支撑「华丽」视觉、插件用普通 .NET 程序集即可。
- **DPI 兜底预案**：若 WPF 混合 DPI 边角问题集中爆发，把「边框绘制」替换为 Win32 窗口 + Direct2D 自绘（像素级 DPI 计算），设置面板仍留 WPF——架构上把**渲染核心独立成库**（见 §八），届时可无痛替换。
- 配套库：MVVM 用 `CommunityToolkit.Mvvm`，日志 `Serilog`，托盘 `Hardcodet.NotifyIcon.Wpf`（或自绘），更新器 Velopack。

## 三、叠层与点击穿透实现

### 3.1 窗口属性组合（每显示器一个叠层窗口）

```text
WindowStyle = None
AllowsTransparency = True      // WPF 底层走 WS_EX_LAYERED / UpdateLayeredWindow，支持逐像素 Alpha
Background = null / Transparent
Topmost = True                 // SetWindowPos(HWND_TOPMOST)
ShowActivated = False          // 配合 WS_EX_NOACTIVATE，不抢焦点
WS_EX_TOOLWINDOW               // 不出现在任务栏与 Alt+Tab
```

Win11 细节：系统默认给窗口加 8px 圆角（`DwmSetWindowAttribute(DWMWA_WINDOW_CORNER_PREFERENCE)`）。用户自定义圆角半径时设为 `DWMWCP_DONOTROUND`，由程序自绘圆角，避免「双重圆角」。

### 3.2 穿透的三种粒度

1. **整窗穿透（装饰模式）**：`SetWindowLong(GWL_EXSTYLE)` 加 `WS_EX_TRANSPARENT`，鼠标事件整体穿过；由全局热键/托盘切换。
2. **区域级穿透（配置模式）**：撤掉 `WS_EX_TRANSPARENT`，根容器 `IsHitTestVisible="False"`，仅四角「拖拽手柄」与设置入口可命中——实现**角上拖拽实时调厚度/圆角**的华丽交互。
3. **兜底**：`WM_NCHITTEST` 返回 `HTTRANSPARENT`（应对个别合成路径不吃 `WS_EX_TRANSPARENT` 的情况）。

### 3.3 Z 序、任务栏与焦点

- `SetWindowPos` 置顶；Explorer 重启后需重新置顶（监听 `RegisterWindowMessage("TaskbarCreated")` + 定时校验）。
- 参数项「避让任务栏」：`SHAppBarMessage(APPBARDATA)` 探测任务栏矩形，边框在任务栏侧收缩（默认不避让，让框完整更华丽；提供开关）。
- 参数项「全屏时隐藏」：前台窗口 bounds == 显示器 bounds（游戏/视频全屏）时自动淡出边框。

### 3.4 热键与托盘

- 全局热键（`RegisterHotKey`）：`Ctrl+Alt+F` 打开/收起设置面板；`Ctrl+Alt+V` 显隐边框；`Ctrl+Alt+P` 循环预设。
- 托盘菜单：设置 / 预设子菜单 / 开机自启开关 / 退出。

## 四、每显示器与 DPI 处理

1. **每显示器一个叠层窗口**：`EnumDisplayMonitors`/`GetMonitorInfo` 取物理像素 `rcMonitor`（含负坐标），按各屏 bounds 逐个创建无框窗口——边框贴合各自显示器，而非一个跨屏大窗（避免屏间出现多余框线）。
2. **DPI 感知 manifest**（`app.manifest`）：

```xml
<application xmlns="urn:schemas-microsoft-com:asm.v3">
  <windowsSettings>
    <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true</dpiAware>
    <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2</dpiAwareness>
  </windowsSettings>
</application>
```

3. **坐标换算**：`GetMonitorInfo` 返回物理像素，WPF 尺寸为 DIP：`DIP = 物理px × 96 / dpiY`；窗口定位用物理像素（`SetWindowPos`）或换算后传 DIP。
4. **动态响应**：
   - `WM_DPICHANGED`：按建议矩形重建/缩放该屏叠层窗（混合 DPI 下「按监视器重建窗口」是最稳策略）；
   - `WM_DISPLAYCHANGE`：重新枚举，增删窗口；
   - 设置中记录「显示器标识 + 当前 DPI」，启动即按正确 DPI 建窗。
5. **渲染精度**：边框绘制一律在设备像素空间计算（厚度/圆角参数以 DIP 存、绘制时乘缩放），保证 100%/150%/200% 下视觉一致。
6. **性能注意**：全屏 4K layered window 逐帧 `UpdateLayeredWindow` 有 blit 成本——动画尽量走 GPU 合成（变换/缓动），静态边框矢量绘制；必要时二期换 DirectComposition 视觉承载。

## 五、参数与外观设置界面

### 5.1 参数面板（分组 + 实时预览）

| 分组 | 参数 |
|---|---|
| 几何 | 边框厚度（px，含拖拽手柄实时调）、圆角半径、内边距、四角装饰开关 |
| 颜色/材质 | 纯色 / 线性渐变（双色+角度）/ 多段渐变、透明度、发光强度、发光颜色、扫光动画 |
| 动效 | 动画开关、类型（呼吸/流光/彩虹循环/无）、速度、幅度 |
| 行为 | 置顶、避让任务栏、全屏隐藏、开机自启、显示器过滤（勾选哪些屏显示） |
| 预设 | 保存/加载/删除、导出导入 JSON、内置预设库 |

- 布局：左侧参数树 + 右侧**实时预览**（直接作用于真实叠层，所见即所得）+ 底部「重置 / 应用 / 随机灵感」按钮。
- 存储：`%AppData%\DesktopSpark\settings.json` + `presets\*.json`，`System.Text.Json` 序列化，带版本字段便于迁移。

### 5.2 交互细节

- 配置模式由托盘/热键进入；进入时撤穿透、四角浮现拖拽手柄（按住拖动即时改厚度），拖拽中边框实时重绘。
- 所有参数变更走 MVVM `ObservableProperty` + 防抖（约 30ms）应用到叠层，避免频繁重建窗口。

## 六、华丽视觉与动画

1. **边框本体**：圆角矩形路径（`PathGeometry`），多层叠加——
   - 底层宽幅柔光（`DropShadowEffect` 大 blur / 多层半透明描边叠加）→ 霓虹感；
   - 中层渐变描边（`LinearGradientBrush` 沿边框、角度可动画）；
   - 顶层 1px 高光线（内亮边），形成「玻璃切边」质感。
2. **HLSL ShaderEffect（华丽度核心武器）**：能量流动（沿边框的流动噪声）、呼吸发光/色相循环（HSV 旋转）、扫描线、星点闪烁、边缘波浪扭曲——一份 shader + 若干 uniform 参数即可派生大量主题。
3. **四角装饰元素**：`Path` 几何资源库（科技切角 / 卷草纹 / 符文 / 极简圆点），随主题切换；后续插件可叠加粒子（`WriteableBitmap` 或二期 D2D）。
4. **动画引擎**：`CompositionTarget.Rendering` 驱动统一时间轴（内置缓动函数），资源 `Freeze()`，全程走 GPU 合成；提供「低功耗模式」（降帧/关 shader）应对集显。
5. **内置预设（一期目标）**：赛博霓虹、极光、鎏金轻奢、星域呼吸、极简白、电竞 RGB 循环。

## 七、扩展点设计

1. **主题系统（JSON Schema）**：颜色 stop、发光、动画、装饰元素 ID 全部数据化——新预设 = 一份 JSON，无需改代码；扫描 `themes\*.json` 目录。
2. **插件体系**：
   - 契约程序集 `DesktopSpark.Plugins.Abstractions`：

```csharp
public interface IDecorationPlugin {
    string Id { get; }  string Name { get; }
    void Initialize(PluginContext ctx);              // 事件总线、配置、资源
    void OnFrame(FrameInfo f, double t);             // 每帧/定时驱动
    IEnumerable<DecorationElement> Elements { get; } // 挂在边框带上的可绘制元素
    object? ConfigUi { get; }                        // 可选设置面板片段
}
```

   - `plugins\` 目录扫描 + 独立 `AssemblyLoadContext` 加载，开发期支持热重载；
   - `PluginContext` 暴露事件：`ThemeChanged`、`MonitorChanged`、`Tick(dt)`、`BorderGeometryChanged`。
3. **后续装饰方向**（按插件排期）：角落时钟/天气、音乐可视化（WASAPI 回环取频谱）、系统状态 HUD、跟随焦点窗口的颜色联动、截图分享模式。
4. **「壁纸模式」**：远期把渲染目标从 topmost 切到 WorkerW 桌面层（复用同一渲染核心）。

## 八、项目目录结构

```text
DesktopSpark/
├─ DesktopSpark.sln
├─ Directory.Build.props              # 统一 .NET 10、可空、版本号
├─ src/
│  ├─ DesktopSpark.App/               # WPF 宿主：托盘、热键、设置窗口、叠层窗口管理
│  │  ├─ Windows/                     # OverlayWindow(每显示器)、SettingsWindow
│  │  ├─ ViewModels/
│  │  ├─ Services/                    # MonitorService、HotkeyService、AutoStart、PresetStore
│  │  └─ Assets/                      # 图标、默认主题 JSON
│  ├─ DesktopSpark.Core/              # 模型与配置：FrameSettings、ThemeModel、Preset、JSON 迁移
│  ├─ DesktopSpark.Rendering/         # 渲染核心（可替换为 D2D）：边框绘制、ShaderEffect、动画时间轴、四角装饰几何
│  ├─ DesktopSpark.Interop/           # Win32：监视器枚举、WS_EX_* 穿透、Z 序、WM_DPICHANGED、AppBar
│  ├─ DesktopSpark.Plugins.Abstractions/  # 插件契约 + PluginContext/事件总线
│  └─ DesktopSpark.Plugins.Sample/    # 示例插件（流光虚线 + 角落时钟）
├─ plugins/                           # 运行时插件目录（随包分发 + 用户目录合并）
├─ tests/
│  ├─ DesktopSpark.Core.Tests/
│  └─ DesktopSpark.Rendering.Tests/
├─ docs/                              # 主题 schema、插件开发指南
└─ installer/                         # Inno Setup / MSIX 脚本、发布配置
```

依赖方向：`App → {Core, Rendering, Interop, Plugins.Abstractions}`；**渲染核心不依赖 WPF 类型**（用抽象绘制接口），为二期 D2D 替换留口。

## 九、里程碑分期

| 阶段 | 内容 | 验收标准 | 预估 |
|---|---|---|---|
| **P0 原型** | 单显示器 topmost 边框；厚度/圆角/颜色参数；`WS_EX_TRANSPARENT` 穿透；托盘退出；热键 | 框贴四边、不抢焦点、鼠标穿透、参数改即生效 | 1~2 天 |
| **P1 多显示器 + DPI + 设置 UI** | 每显示器窗口、PerMonitorV2、`WM_DPICHANGED`/`WM_DISPLAYCHANGE` 响应；设置窗口（实时预览、预设、JSON 持久化）；开机自启；全屏隐藏/任务栏避让参数 | 双屏不同 DPI（100%/150%）拖拽移动窗口后边框不错位；设置持久化可靠 | 2 天 |
| **P2 华丽视觉** | 多层发光/渐变/高光线、HLSL shader（呼吸/流光/色相循环）、四角装饰库、动画时间轴、6 套内置预设、低功耗模式 | 预设一键切换流畅（≥55fps），低端集显可降级 | 2~3 天 |
| **P3 扩展体系** | 主题 JSON schema 落地、插件契约/加载器、事件总线、示例插件（流光虚线/角落时钟）、插件文档 | 放一个 DLL 到 `plugins\` 即生效；新主题 JSON 不改代码可用 | 2 天 |
| **P4 打磨发布** | 边角 case（负坐标、远程桌面、Explorer 重启、DPI 突变）、单文件自包含发布 + 安装器、图标/README、自动更新（可选） | 冷启动 <1.5s、常驻内存 <120MB、安装包一键安装 | 1~2 天 |

## 十、主要风险与对策

| 风险 | 对策 |
|---|---|
| WPF 混合 DPI 跨屏缩放异常 | 每显示器独立窗口 + `WM_DPICHANGED` 按建议矩形重建；渲染核心保持 DPI 显式计算，必要时下沉 D2D |
| `WS_EX_TRANSPARENT` 与角部拖拽手柄冲突 | 双模式设计：配置模式整体撤穿透，手柄 `IsHitTestVisible=true` 局部命中 |
| 4K 全屏 layered window 逐帧 blit 掉帧 | 动画走 GPU 合成、静态矢量绘制；预留 DirectComposition 视觉承载 |
| 独占全屏游戏盖住边框 | 参数「全屏隐藏」自动淡出 |
| 低端 GPU shader 掉帧 | 低功耗模式：降帧率 / ShaderEffect 退化为纯描边 |
| Explorer 重启导致 Z 序失效 | 监听 `TaskbarCreated` 重新置顶（topmost 模式天然免疫大部分问题） |
| Win11 系统默认 8px 圆角与自绘圆角叠加 | `DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_DONOTROUND` |
| 未签名 exe 触发 SmartScreen | P4 考虑代码签名或 MSIX |

## 十一、关键 API 速查

`SetWindowLongPtr(GWL_EXSTYLE)` / `WS_EX_LAYERED|TRANSPARENT|NOACTIVATE|TOOLWINDOW` · `SetWindowPos(HWND_TOPMOST)` · `DwmSetWindowAttribute(DWMWA_WINDOW_CORNER_PREFERENCE)` · `EnumDisplayMonitors` / `GetMonitorInfo(MONITORINFOEX)` · `SHAppBarMessage(APPBARDATA)` · `RegisterWindowMessage("TaskbarCreated")` · `WM_DPICHANGED` / `WM_DISPLAYCHANGE` · `RegisterHotKey` · `SystemParameters.WorkArea`

---

**下一步**：若认可此规划，请切换到执行代理，从 P0 开工（建议先搭 `DesktopSpark.App` + `DesktopSpark.Interop` 跑通单屏穿透原型），并用本规划覆盖现有 `PLAN.md`；对技术栈（WPF vs WinUI3）、预设命名、热键方案有任何偏好也可先调整。


