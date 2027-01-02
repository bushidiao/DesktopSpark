# DesktopSpark

[English](README.md) | **中文**

环绕 Windows 桌面的透明置顶装饰边框。每个显示器都会画一圈可配置的圆角窄边框,盖在所有窗口和任务栏之上;整个窗口点击穿透,不挡内容、不抢焦点。

![DesktopSpark 边框截图](docs/screenshot.png)

![边框设置界面](docs/screenshot-settings.png)

## 功能

- **透明置顶叠层**:每显示器一个无边框窗口(`WS_EX_TRANSPARENT|WS_EX_TOOLWINDOW|WS_EX_TOPMOST`),完全点击穿透,沿四边绘制圆角窄边框并覆盖任务栏角落。
- **边框样式**:四边独立厚度(物理像素,可为 0)、内孔圆角半径、边框颜色(`#RRGGBB`/`#AARRGGBB`)与不透明度;外角填充跟随边框颜色。
- **圆角规则**:内孔 = 配置圆角半径;外圆角自动增长为半径 + 相邻边最大厚度(厚边框仍保持圆角)。
- **按应用方案**:每个方案捆绑边框厚度(统一或四边独立)、圆角、颜色、不透明度、点击穿透与壁纸取色;当前焦点窗口进程(或桌面)选中对应方案,切换时整套应用,厚度带 350ms MD3E 空间动画(BackEase 过冲)。
- **壁纸取色**:边框颜色跟随桌面壁纸采样平均色(cover 缩放 + 8px 步长平均);壁纸变化时自动重采样,无需按 Apply。
- **DPI 自适应**:PerMonitorV2,响应 `WM_DPICHANGED`(即时缩放)与 `WM_DISPLAYCHANGE`(重建叠层)。
- **快捷键**:`Ctrl+Alt+V` 开关边框,`Ctrl+Alt+F` 打开设置;托盘图标退出。
- **开机自启**:每次启动注册一个 HKCU `Run` 值指向 exe。
- **边框小组件**:绘制在边框带上的可点击小组件,以独立 C# DLL 插件形式导入(自带示例:时钟与 Basalt 解码速度);每个摆放实例按方案可编辑,并可跟随边框厚度。见[小组件](#小组件)。

## 配置

`%AppData%\DesktopSpark\config.json`(首次运行写入默认值;样例见 `config.sample.json`):

| 键 | 含义 |
|---|---|
| `default` | 默认方案:`uniformThickness`、`thickness`(+可选四边 `thicknessTop/Right/Bottom/Left`)、`cornerRadius`、`color`、`opacity`、`clickThrough`、`wallpaperColor`、`followWidgets`、`widgets` |
| `desktop` | 桌面聚焦时使用的方案(与 `default` 同形);null = 用 `default` |
| `apps` | 小写 exe 名 → 方案(与 `default` 同形)的映射,如 `{"chrome.exe": {...}}` |
| `language` | 界面语言,`en`(默认)或 `zh` |
| `allMonitors` | 是否在每个显示器都画边框 |

## 小组件

小组件是绘制在边框带上的独立 C# DLL 插件。每条边框(上/右/下/左)可放任意多个小组件,同一方案也可重复添加同一组件。

### 随附小组件(开源)

| 小组件 | 仓库 | 发布 |
|---|---|---|
| 时钟 — 边框上的数字时钟 | [DesktopSpark-Widget-Clock](https://github.com/bushidiao/DesktopSpark-Widget-Clock) | [v1.0.0](https://github.com/bushidiao/DesktopSpark-Widget-Clock/releases/tag/v1.0.0) |
| Basalt Speed — 从 llama.cpp 风格 /metrics 端点实时解码 tok/s | [DesktopSpark-Widget-BasaltSpeed](https://github.com/bushidiao/DesktopSpark-Widget-BasaltSpeed) | [v1.0.0](https://github.com/bushidiao/DesktopSpark-Widget-BasaltSpeed/releases/tag/v1.0.0) |

从 Release 下载 DLL 放入 `%APPDATA%\DesktopSpark\widgets\`,或在设置弹窗中导入。两个仓库均附宿主契约包与完整插件源码(GPL-3.0)。

### 导入与编辑

主页设置窗底部有**小组件**区块:

- **添加小组件 / Add widget**:往当前方案追加一个已注册组件(尚未导入任何组件时底部 snackbar 提示先点"导入组件…")。
- **导入组件… / Import widget…**:选择 `.dll`,校验通过后复制到 `%APPDATA%\DesktopSpark\widgets\`;重启时自动扫描该目录。成功弹 snackbar"已导入组件 / Widget imported",失败显示原因。
- 每个摆放实例一个编辑块:组件下拉(已导入组件,按显示名排序)、边下拉(上/右/下/左 ↔ top/right/bottom/left)、删除圆按钮、位置 %(0–100,沿边归一化 offset)、"随厚度 / Follow thickness"复选框、尺寸输入框,以及组件声明的参数编辑框(Text/Integer 文本框、Boolean 复选框、Choice 下拉)。

**跟随默认**:非默认方案(桌面/按应用)的小组件组头行有裸复选框,语义与已有各项跟随开关一致:勾选 = 使用本方案自己的组件列表(可编辑);不勾选 = 跟随默认方案(显示默认方案的列表,只读灰显)。默认方案不显示复选框。

### 布局与尺寸

- `offset`(0..1)映射到避开两端圆角半径后的直线段并夹紧在边内;组件在边框带厚度方向居中。
- 带厚方向尺寸(DIP)= `followThickness ? thicknessDip * sizeFactor : size / scale`(`sizeFactor` 夹紧 0.1–8;`size` 为物理像素,仅不随厚度时使用);沿边尺寸 = 带厚尺寸 × 组件的 `PreferredAspect`。勾选"随厚度"时,组件随边框厚度变化以 350ms 同款空间曲线缩放。
- 组件**可点击**:每个组件是独立的透明顶层宿主小窗,不激活、不抢前台焦点(因此点击不会触发按焦点切方案);即使方案勾选"点击穿透",组件仍可点击。`Ctrl+Alt+V` 隐藏边框时组件一起隐藏。未注册/缺失的组件 Id 跳过不渲染、不崩溃。

### 配置 schema

Profile 新增字段(旧配置自动兼容,无字段 = 无组件):

```json
{
  "default": {
    "followWidgets": false,
    "widgets": [
      {
        "widgetId": "clock",
        "edge": "top",
        "offset": 0.5,
        "followThickness": true,
        "sizeFactor": 1.0,
        "size": 32,
        "settings": { "format": "HH:mm:ss" }
      }
    ]
  }
}
```

- `followWidgets`:仅非默认方案;`true` = 跟随默认方案的组件列表。
- `widgets`:摆放列表。`size` 仅 `followThickness: false` 时使用(物理像素);`settings` 为字符串字典,空/缺省用组件默认值。新方案从默认方案克隆时也会深拷贝组件列表。

### 示例组件

两个现成插件见 [`samples/`](samples/README.md):

| 组件 | Id | 显示内容 |
|---|---|---|
| `samples/Widgets.Clock` | `clock` | 当前时间(`HH:mm:ss`,参数 `format` 可改,非法格式回退)。左键点击复制当前时间到剪贴板。 |
| `samples/Widgets.BasaltSpeed` | `basalt-speed` | Basalt 引擎实时解码速度。 |

`basalt-speed` 轮询 `GET {baseUrl}/metrics`(无需鉴权):`history.tok_s` 为按秒采样的 token/s,`0` 表示该秒没在生成;`mode=current` 取最后一个非零值,`mode=average` 取最后 `averageWindow` 个非零值的均值。`models[0].status.value == "sleeping"` 或无任何非零样本时显示 `idle`;请求失败/超时/非 2xx/非法 JSON 显示 `offline`。轮询间隔 `pollSeconds` 夹紧 5–60 秒(服务方要求 5–15 秒一次、别每秒打);左键点击立即强制刷新。参数:`baseUrl`(默认 `http://127.0.0.1:8080`,跨设备可填 tailnet 地址如 `https://desktop-ptb0vd3.tail878a30.ts.net:8443`)、`pollSeconds`(默认 5)、`mode`(默认 current)、`averageWindow`(默认 10)。

构建与导入:

```
dotnet build samples\Widgets.Clock -c Release
dotnet build samples\Widgets.BasaltSpeed -c Release
```

然后在主页"小组件"区块点"导入组件…",选择输出 DLL(如 `samples\Widgets.Clock\bin\Release\net10.0-windows\Widgets.Clock.dll`)。

### 编写自己的组件

新建 `net10.0-windows` + `UseWPF` 类库,以 `<Private>false</Private>` 引用 `src/DesktopSpark.Widgets/DesktopSpark.Widgets.csproj`(不要把 `DesktopSpark.Widgets.dll` 一并拷进 widgets 目录),实现 `public sealed class X : ISparkWidget`:`Id`(稳定唯一)、`DisplayName`、`PreferredAspect`(沿边尺寸 ÷ 带厚尺寸)、声明式 `Settings` 参数列表、`CreateView(WidgetContext)` 返回 `FrameworkElement`。建议用纯代码构建视觉(不用 XAML/BAML),用 `Viewbox` 让内容随宿主矩形缩放,用 `ctx.Environment.ForegroundColor` 适配边框颜色并订阅 `ctx.EnvironmentChanged` 更新,在 `Loaded`/`Unloaded` 启停计时器/轮询。一个 DLL 可含多个组件类;Id 冲突时先加载者生效。导入的插件在应用进程内运行——只导入信任的 DLL。

## 构建与运行

```
dotnet build src/DesktopSpark.App
dotnet run --project src/DesktopSpark.App
```

输出:`src/DesktopSpark.App/bin/Release/net10.0-windows/DesktopSpark.App.exe`(需 .NET 10 Desktop Runtime;`DesktopSpark.Interop` 为内部项目引用)。