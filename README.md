# DesktopSpark

Windows 屏幕外围装饰框叠层（P0 原型，见 [PLAN.md](PLAN.md)）。

- 每显示器一个透明置顶叠层窗口（`WS_EX_TRANSPARENT|WS_EX_TOOLWINDOW|WS_EX_TOPMOST`，点击穿透），沿四边绘制黑色圆角窄边框。
- PerMonitorV2 DPI 感知，响应 `WM_DPICHANGED` / `WM_DISPLAYCHANGE`。
- 配置：`%AppData%\DesktopSpark\config.json`（厚度/圆角为物理像素；`thicknessTop/Right/Bottom/Left` 可按边覆盖 `thickness`；边框颜色/不透明度）；首次运行写入默认值，样例见 `config.sample.json`。
- 热键 `Ctrl+Alt+V` 显隐边框、`Ctrl+Alt+F` 打开设置 GUI；托盘图标退出。
- 设置 GUI：上/下/左/右边框厚度、圆角/颜色/不透明度/点击穿透，改后点「应用」即时生效。
- 角部外部填充无单独设置，跟随边框颜色/不透明度。
- 圆角半径 = 内孔圆角；外圆角自动 = 圆角半径 + 最大边厚度（随厚度移动，厚边框保圆角）；厚度可设 0。
- Nightly：`.github/workflows/nightly.yml` 每晚 00:00（UTC+8）自动编译 win-x64，滚动更新 GitHub Release `nightly`（prerelease），双产物：self-contained（~70 MB zip，免运行时）+ framework-dependent（~0.1 MB，需 .NET 10 Desktop Runtime）；也可 Actions 页手动 Run workflow。

## 构建与运行

```
dotnet build DesktopSpark.slnx
dotnet run --project src/DesktopSpark.App
```