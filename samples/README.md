# DesktopSpark 小组件（Widget）示例插件

本目录是两个可独立导入的 WPF 小组件插件示例。每个工程编译出一个松散 DLL，
在软件主页 **小组件** 区块点 **"导入组件…"** 选择该 DLL 即可使用；
宿主会把 DLL 复制到 `%APPDATA%\DesktopSpark\widgets\` 并加载，
每个摆放实例在边框带上创建一个按 `PreferredAspect` 缩放的视图。

| 示例 | 用途 | 类 |
|---|---|---|
| `Widgets.Clock` | 边框上显示当前时间，左键点击复制到剪贴板 | `Widgets.Clock.ClockWidget` |
| `Widgets.BasaltSpeed` | 轮询 Basalt 引擎 `/metrics`，实时显示解码速度（token/s） | `Widgets.BasaltSpeed.BasaltSpeedWidget` |

两个工程互不依赖，只共同引用契约库 `src/DesktopSpark.Widgets`（`Private=false`，
不会把契约 DLL 拷进插件输出目录）。

## 构建

```powershell
dotnet build samples\Widgets.Clock -c Release
dotnet build samples\Widgets.BasaltSpeed -c Release
```

产物（默认路径）：

- `samples\Widgets.Clock\bin\Release\net10.0-windows\Widgets.Clock.dll`
- `samples\Widgets.BasaltSpeed\bin\Release\net10.0-windows\Widgets.BasaltSpeed.dll`

## 导入与配置

软件内：主页 → 小组件区块 → **导入组件…** → 选中上面的 DLL。
放置后在设置里可调整下列参数（均为字符串存储，非法值按默认回退）：

### Clock

| 键 | 说明 | 默认 |
|---|---|---|
| `format` | .NET `DateTime` 格式串，如 `HH:mm:ss`、`HH:mm`、`yyyy-MM-dd HH:mm` | `HH:mm:ss` |
| `font` | 字体族名（如 `Segoe UI`、`Microsoft YaHei`、`Consolas`），空串回退默认 | `Segoe UI` |
| `weight` | 字重：`Light` / `Normal` / `SemiBold` / `Bold`，非法值回退 `SemiBold` | `SemiBold` |
| `sizePercent` | 字号缩放百分比，夹紧到 40..200；字号始终按边带厚度等比换算（100% = 带宽的 75%），>100 会溢出边带 | `100` |
| `transition` | 数码切换效果：`direct`（直接切换）/ `blur`（模糊渐显），非法值回退 `direct` | `direct` |

非法格式串自动回退 `HH:mm:ss`。左键点击显示区域即把当前时间文本复制到剪贴板
（剪贴板被占用时重试一次，仍失败则静默忽略）。

### Basalt Speed

| 键 | 说明 | 默认 |
|---|---|---|
| `baseUrl` | Basalt metrics 服务地址；也可填 tailnet 地址，如 `https://desktop-ptb0vd3.tail878a30.ts.net:8443` | `http://127.0.0.1:8080` |
| `pollSeconds` | 轮询间隔（秒），夹紧到 5..60 | `5` |
| `mode` | `current`（当前速度）或 `average`（近期均值） | `current` |
| `averageWindow` | 均值窗口：取最后 N 个非零样本，夹紧到 1..120 | `10` |
| `weight` | 数字与单位字重：`Light` / `Normal` / `SemiBold` / `Bold` | `SemiBold` |
| `transition` | 主行数值切换效果：`direct`（直接切换）/ `blur`（模糊渐显），非法值回退 `direct` | `direct` |

左键点击立即强制刷新一次（不等定时器）。ToolTip 显示当前 `baseUrl`。

布局按边带取向自适应（`WidgetContext.Edge`），单位统一简化为 `tok/s`：

- **横边框（上/下）**：高度紧约束 → 单行内联，单位在数字**右边**
  （`300 tok/s`），主行字号 = 厚度 ×0.65 上限 44，单位字号 = 主行 ×0.5；
- **竖边框（左/右）**：宽度紧约束 → 两行叠放，第一行数字（主行 = 厚度 ×0.38，
  宽度封顶），第二行单位 `tok/s`（= 主行 ×0.5）。

字号始终随边带厚度等比，不会像旧版固定 44px + Viewbox Uniform 那样在细边带上
把单位压没；旧版状态副行（`tok/s · now` / `offline · last` 等）已移除，状态信息
不再单独显示。

## 切换效果实现（两个组件共用同一 `TextTransition` 模式，逐字符生效）

文本按字符拆成横向单元格渲染，**只有发生变化的字符播放效果，不变的字符完全静止**
（时钟秒级跳动时，时/分单元格不动，只有秒模糊；Basalt `300→305` 只有末位模糊）。
切换效果只保留两种：`direct` 与 `blur`（旧 `scroll` 垂直滚动已移除，遗留配置值回退 `direct`）。

- **direct**：直接换文本，零开销。
- **blur**：双阶段慢切换——旧字符先模糊出（radius 0→8，260ms CubicEase-In），
  换字后新字符再模糊进（radius 8→0，260ms CubicEase-Out）；共享一个 effect 实例，
  一次动画驱动所有变化字符；generation 计数防止过期回调覆盖新状态。
  注意 .NET 10 起 `BlurEffect` 位于 `System.Windows.Media.Effects` 命名空间。


## Basalt 字段映射

数据源：`GET {baseUrl}/metrics`（无需鉴权，JSON）。

- `history.tok_s`：按秒采样的解码速度（token/s），`0` 表示那一秒没在生成。
  - **当前速度** = 数组最后一个非零值；
  - **近期均值** = 最后 `averageWindow` 个非零值的平均。
- `history.prefill_tok_s_mean`：预填充速度（prompt 处理吞吐），`null`/`0` 表示该窗口无预填充活动；
  解码无数据时作为回退显示（副行 `prefill tok/s`）。
- `models[0].status.value`：模型状态。`sleeping` 且无任何非零解码样本时显示 `idle`；
  有非零样本时照常显示最后速度（不再被 sleeping 覆盖）。

显示规则（无数据时逐级回退预填充）：

- 正常在线（`history.tok_s` 有非零样本）：主行数值（≥100 用 `0` 格式，否则 `0.0`，InvariantCulture），
  副行 `tok/s · now` 或 `tok/s · avg`（随 `mode`）。
- 无解码数据时回退链：① 最后一个非零 `prefill_tok_s_mean`（副行 `prefill tok/s`）→
  ② 组件本次会话记住的最后一次显示速度（副行 `tok/s · last`）→ ③ `idle`（主行 `0.0`）。
- 非 2xx / 超时（3 秒）/ 连接失败 / 非法 `baseUrl` / JSON 解析失败 → 副行 `offline`；
  若本次会话有过正常速度，主行预填充该速度并显示 `offline · last`，否则主行 `–`。
- 首次加载中 → `…`。

轮询间隔强制 ≥5 秒（服务方要求别每秒打接口）；请求带防重入保护，
视图卸载时停止定时器并取消在途请求。

## 设置弹窗与摆放语义

主页 **小组件** 区块每行无「组件」前置标签，位置列表头为「位置」；行尾「小组件设置」
按钮打开该摆放的弹窗编辑器：

- 标题行：大标题与组件名副标题同行垂直居中于右上角圆形关闭按钮（顶边距 = 右边距）；
- 字段全部为原生 outlined 浮动标签：位置（上/下/左/右边带）、随厚度、尺寸、
  组件声明参数（字重、切换效果等）；页脚顺序 **关闭**（丢弃）/ **同步同名** / **保存**；
- 改动实时应用到桌面，不必等保存；保存才写入配置。

**随厚度**（弹窗复选框）语义直观化：

- 勾选 = 尺寸跟随边框厚度，按 **尺寸系数** 缩放（显示「尺寸系数」输入框）；
- 未勾选 = 固定像素尺寸（显示「尺寸 px」输入框）。

主页厚度组头的裸复选框是另一族语义：勾选 = 本计划厚度跟随默认计划，
未勾选 = 本计划自有厚度值（仅非默认计划显示），与弹窗的随厚度无关。

**同步同名**：把当前实例的摆放字段与全部声明参数复制到所有计划（默认 / 桌面 /
各软件）里同名小组件的所有摆放，各自保留自己的边。

## 宿主模糊过渡

小组件显示/隐藏时宿主窗播放模糊过渡：400ms 同时动画模糊半径 0↔16（线性）与
不透明度 0↔1（缓动，幽灵停留更久再消隐/锐化落位），过渡中段可见模糊半透明幽灵；
完全稳定后半径回 0，不会常驻模糊。计划切换时若小组件位置（边）不变则原地换视图
不淡入淡出，仅位置变化或组件被丢弃时才走模糊过渡。切换计划导致小组件消失（如焦点应用计划无组件）或参数重建替换宿主时，
旧宿主同样模糊淡出后再销毁，不会瞬时弹出。弹窗与两个设置窗口另有整窗淡入淡出
（`WindowFade`）。

## 插件开发契约摘要

1. 工程形态：`net10.0-windows` 类库 + `UseWPF=true`，`ProjectReference` 引用
   `src/DesktopSpark.Widgets/DesktopSpark.Widgets.csproj` 并设 `Private=false`。
2. 实现 `DesktopSpark.Widgets.ISparkWidget`：`Id`（配置里存的稳定标识）、
   `DisplayName`、`PreferredAspect`（沿边尺寸 ÷ 带宽）、`Settings`（声明式参数）、
   `CreateView(WidgetContext)`。
3. 视图用纯 C# 代码构建（不要 XAML/BAML，松散 DLL 加载 BAML 资源不稳）；
   用 `Viewbox` 让内容随边框厚度等比缩放；颜色取 `ctx.Environment.ForegroundColor`
   并订阅 `ctx.EnvironmentChanged` 更新。
4. 参数经 `ctx.GetSetting(key, fallback)` 读取（空串回退 fallback），自行夹紧/校验。
5. 导入时只拷插件 DLL 一个文件进 widgets 目录，**不要**把 `DesktopSpark.Widgets.dll`
   一起拷进去（宿主自带契约程序集）。

> The two sample projects are independent class libraries; build each with
> `dotnet build`, then import the single output DLL via the app's widget importer.