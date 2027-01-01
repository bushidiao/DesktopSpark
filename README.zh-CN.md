# DesktopSpark

[English](README.md) | **中文**

环绕 Windows 桌面的透明置顶装饰边框。每个显示器都会画一圈可配置的圆角窄边框,盖在所有窗口和任务栏之上;整个窗口点击穿透,不挡内容、不抢焦点。

## 功能

- **透明置顶叠层**:每显示器一个无边框窗口(`WS_EX_TRANSPARENT|WS_EX_TOOLWINDOW|WS_EX_TOPMOST`),完全点击穿透,沿四边绘制圆角窄边框并覆盖任务栏角落。
- **边框样式**:四边独立厚度(物理像素,可为 0)、内孔圆角半径、边框颜色(`#RRGGBB`/`#AARRGGBB`)与不透明度;外角填充跟随边框颜色。
- **圆角规则**:内孔 = 配置圆角半径;外圆角自动增长为半径 + 相邻边最大厚度(厚边框仍保持圆角)。
- **按应用方案**:每个方案捆绑边框厚度(统一或四边独立)、圆角、颜色、不透明度、点击穿透与壁纸取色;当前焦点窗口进程(或桌面)选中对应方案,切换时整套应用,厚度带 350ms MD3E 空间动画(BackEase 过冲)。
- **壁纸取色**:边框颜色跟随桌面壁纸采样平均色(cover 缩放 + 8px 步长平均);壁纸变化时自动重采样,无需按 Apply。
- **DPI 自适应**:PerMonitorV2,响应 `WM_DPICHANGED`(即时缩放)与 `WM_DISPLAYCHANGE`(重建叠层)。
- **设置界面**(M3 Expressive,Material Design in XAML):方案选择器(默认 / 桌面 / 按应用,可增删)——四边厚度 / 统一厚度开关(默认开)、圆角、颜色(实时色块)、不透明度、点击穿透、壁纸取色均按方案编辑;Apply 立即生效。主题色(主色/次色/容器角色)由采样壁纸色推导并跟随桌面;GitHub 仓库图标按钮。
- **软件设置对话框**(齿轮按钮):界面语言切换(英文默认,支持中文,持久化到配置)、版本、配置路径,以及针对滚动 nightly release 的**更新检查**——下载匹配资产 zip、从分离脚本替换安装目录后重启。
- **快捷键**:`Ctrl+Alt+V` 开关边框,`Ctrl+Alt+F` 打开设置;托盘图标退出。
- **开机自启**:每次启动注册一个 HKCU `Run` 值指向 exe。

## 配置

`%AppData%\DesktopSpark\config.json`(首次运行写入默认值;样例见 `config.sample.json`):

| 键 | 含义 |
|---|---|
| `default` | 默认方案:`uniformThickness`、`thickness`(+可选四边 `thicknessTop/Right/Bottom/Left`)、`cornerRadius`、`color`、`opacity`、`clickThrough`、`wallpaperColor` |
| `desktop` | 桌面聚焦时使用的方案(与 `default` 同形);null = 用 `default` |
| `apps` | 小写 exe 名 → 方案(与 `default` 同形)的映射,如 `{"chrome.exe": {...}}` |
| `language` | 界面语言,`en`(默认)或 `zh` |
| `allMonitors` | 是否在每个显示器都画边框 |

## 构建与运行

```
dotnet build src/DesktopSpark.App
dotnet run --project src/DesktopSpark.App
```

输出:`src/DesktopSpark.App/bin/Release/net10.0-windows/DesktopSpark.App.exe`(需 .NET 10 Desktop Runtime;`DesktopSpark.Interop` 为内部项目引用)。

## Nightly

`.github/workflows/nightly.yml` 每天 00:00(UTC+8)构建 win-x64 并滚动更新 GitHub Release `nightly`(预发布),含三个资产;也可在 Actions 手动触发:

- **便携版**:自包含 zip(~70MB,免运行时)与框架依赖 zip(~0.1MB,需 .NET 10 Desktop Runtime)——解压即运行。
- **安装版**:Inno Setup exe(按用户安装、自包含负载、免运行时、开始菜单快捷方式,由 runner 上 `installer/DesktopSpark.iss` 构建)。

软件设置的更新检查会对比此 release 发布时间与本地 exe 写入时间,并从匹配的便携 zip 替换安装目录。

## 版本

当前 **v0.2.0**。