# DesktopSpark

Windows 屏幕外围装饰框叠层。每个显示器四边绘制一圈可配置的圆角边框,置于一切窗口与任务栏之上;透明整窗点击穿透,不挡内容、不抢焦点。完整规划见 [PLAN.md](PLAN.md)。

## 功能

- **透明置顶叠层**:每显示器一个无框窗口(`WS_EX_TRANSPARENT|WS_EX_TOOLWINDOW|WS_EX_TOPMOST`),整窗点击穿透,沿四边绘制圆角窄边框,盖住任务栏角落。
- **边框样式**:每边厚度独立可调(物理像素,可设 0)、内孔圆角半径、边框颜色(`#RRGGBB`/`#AARRGGBB`)与不透明度;角部外部填充无单独设置,跟随边框颜色。
- **圆角规则**:内孔圆角 = 配置圆角半径;外圆角自动 = 圆角半径 + 该角相邻两边最大厚度(厚边框保圆角,半径随厚度向内移动)。
- **壁纸取色**:边框颜色跟随壁纸均色(cover-fit 缩放到屏幕尺寸 + 8px 步长采样平均),壁纸变化自动重采样,无需 Apply。
- **DPI 自适应**:PerMonitorV2 感知,响应 `WM_DPICHANGED`(即时缩放)与 `WM_DISPLAYCHANGE`(重建叠层)。
- **设置 GUI**(M3 Expressive,Material Design in XAML):四边厚度/统一厚度开关、圆角半径、颜色(实时色板)、不透明度、点击穿透、壁纸取色开关,「应用」即时生效;主题色(主色/次色/容器色)由壁纸取色动态派生,跟随桌面;GitHub 仓库图标按钮。
- **热键**:`Ctrl+Alt+V` 显隐边框、`Ctrl+Alt+F` 打开设置;托盘图标退出。

## 配置

`%AppData%\DesktopSpark\config.json`(首次运行写入默认值;样例见 `config.sample.json`):

| 键 | 含义 |
|---|---|
| `thickness` | 边框厚度(物理像素,四边默认值) |
| `thicknessTop/Right/Bottom/Left` | 按边覆盖厚度 |
| `cornerRadius` | 内孔圆角半径(物理像素) |
| `color` | 边框颜色 `#RRGGBB` / `#AARRGGBB` |
| `opacity` | 边框不透明度 0..1 |
| `clickThrough` | 点击穿透 |
| `allMonitors` | 每显示器绘制边框 |
| `uniformThickness` | 统一厚度模式(单值驱动四边) |
| `wallpaperColor` | 边框颜色跟随壁纸均色 |

## 构建与运行

```
dotnet build src/DesktopSpark.App
dotnet run --project src/DesktopSpark.App
```

输出:`src/DesktopSpark.App/bin/Release/net10.0-windows/DesktopSpark.App.exe`(需 .NET 10 Desktop Runtime;`DesktopSpark.Interop` 为内部项目引用)。

## Nightly

`.github/workflows/nightly.yml` 每晚 00:00(UTC+8)自动编译 win-x64,滚动更新 GitHub Release `nightly`(prerelease),双产物:self-contained(~70 MB zip,免运行时)+ framework-dependent(~0.1 MB,需 .NET 10 Desktop Runtime);也可 Actions 页手动 Run workflow。

## 版本

当前 **v0.1.0**(初版发布)。