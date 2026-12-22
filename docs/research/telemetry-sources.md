# 遥测源调查与实测边界

调查基线为 2026-12-22。核对了 Steam 安装清单、[公开 Build 27449094](https://steamdb.info/app/3058630/depots/)、游戏版本标记与 [Kunos 0.10.2 更新说明](https://steamcommunity.com/app/3058630/allnews)。本机检查涵盖 EVO、AC、DiRT 4。未提交任何本机路径、账号、日志片段或驾驶结果。

## 源码与许可

下表记录调查时分支顶端的提交前缀，逐项核对了最近的变更和相关实现。外部数据格式仅用于互操作，解码器独立编写。

| 项目与版本 | 实际核对 | 采用决定 |
| --- | --- | --- |
| [SimHub](https://github.com/SHWotever/SimHub/tree/46706b6) 46706b6 | 近期变更为问题模板，公开树未包含完整主程序。[Plugin SDK 说明](https://github.com/SHWotever/SimHub/wiki/Plugin-and-extensions-SDKs) 指向安装目录里的示例 | 未提供项目整体开放许可，不复制或打包 SDK |
| [acevo-sdk](https://github.com/glebulon/acevo-sdk/tree/bfbe965/src/acevo) bfbe965 | 0.2.3 的 capture、decoder、shared_session、logs 及标识目录。旧版图形截取只读前 4096 字节，0.8 样本中当前圈标记在 3121，计时归零和圈数递增可能错开 | MIT，核对偏移与判圈风险，避免强依赖 Python 和旧尺寸 |
| [acevo-shared-memory](https://github.com/dSyncro/acevo-shared-memory/tree/9d54c2f/src) 9d54c2f | 0.6.3 更新，检查 Rust mapper、graphics_view 和四字节对齐声明，含两个 64 位值组成的车辆句柄 | MIT，核对映射和轮序，旧版字段仍需上车验证 |
| [ac-teleport](https://github.com/t-hovestadt/ac-teleport/tree/2bbb235/src) 2bbb235 | 0.3 的 game、source、maps/windows 通过页序号探测存活，分开压缩发送，存在创建或清理目标映射的逻辑 | 未找到明确项目许可。本地只读，不转发内存或修改映射 |
| [live-telemetry-evo](https://github.com/albertowd/live-telemetry-evo/tree/0dd9992) 0dd9992 | 0.7.4，检查 ac_evo.py、pyproject 与 SHARED_MEMORY。不同代页面大小、轮胎磨损全零及接地点单位值得注意 | 未确认可再分发许可，不复制实现、文档或 PDF |
| [pitwall](https://github.com/ibenjelloun/pitwall/tree/2b56e4e/backend/pitwall/infrastructure) 2b56e4e | Windows 映射使用只读现有对象，AC1 与新一代页面分离。查看后端测试变动 | AGPL-3.0，仅研究接口差异，未链接或移植 |
| [idoracing](https://github.com/idoracing/idoracing/tree/1466636) 1466636 | Go 的 Kunos、DR2 适配层及 Python 结果导入。近期补偿停滞计数器，导入器面向 JSON | GPL-3.0，不引入代码，不用时间阈值推断有效圈 |
| [GridStack](https://github.com/gridstack/gridstack.js/blob/52aab1a/src/gridstack.ts) 52aab1a | 核对 makeWidget、save、load、拖动与缩放开关以及近期嵌套网格修复 | MIT，通过 npm 使用，布局保存数值和白名单配置，不接受 HTML |

## 采集协议

- 直接数据源优先。EVO 使用 Windows 会话的 `Local\acevo_pmf_physics`、`Local\acevo_pmf_graphics`、`Local\acevo_pmf_static`。原版 AC 使用 `Local\acpmf_` 前缀及自己的 UTF-16 和计时布局。参见 [AC 协议资料](https://assettocorsamods.net/threads/doc-shared-memory-reference.58/)。
- 物理页随仿真变化，图形页随渲染变化，静态页随会话变化。用 [OpenExisting](https://learn.microsoft.com/en-us/dotnet/api/system.io.memorymappedfiles.memorymappedfile.openexisting?view=net-10.0) 以读取权限打开，映射实际视图，不预先创建，不持有跨轮询句柄。每个动态页拷贝前后再次检查首部序号，任一撕裂便跳过。比较内容以容纳固定计数器。两个页不共享原子快照，时间戳是本机观测时间。
- 观测频率使用单调时钟限在 60 Hz 以内。诊断区分轮询频率、变化的物理页、图形页及接收样本。物理引擎可能高于观测频率，不能把序号跨度直接解释为网络丢包。
- 0.10.2 安装目录未发现独立遥测头文件。游戏关闭时只读探测三页均不存在。已有日志格式仍有完圈事件，未确认每圈都有可关联的独立有效性行。当前本地结果样本是二进制 .sessionresults，不能依赖社区版 JSON 导入器。保留缺失状态，严禁通过合理圈速或出界距离猜测。
- EVO 已知前缀的物理输入位于 4–28，图形状态 4，当前计时 188，进度 1244，已完成圈数 2384，上圈 2396，当圈有效 3121。静态赛道及布局在 136 与 169。图形坐标表 3124，车辆句柄表 3940。先匹配玩家句柄，再尝试四轮物理接地点中心。禁止直接取对手首项。
- [SimHub 9.13.12 变更](https://www.simhubdash.com/download-2/) 确认新增 EVO 动态地图。没有找到可授权提取和再分发地图几何的公共接口。地图以实测坐标缓存，不发送第三方轨迹。

## SimHub Bridge

没有在本机已注册应用、运行进程、常用安装位置和检查的本地磁盘找到可运行安装，故本机授权状态未知。没有读取许可证文件。使用 [9.13.14 官方发行包](https://github.com/SHWotever/SimHub/releases/tag/9.13.14) 独立调查，核对发行摘要及安装程序签名，仅在私有目录提取 PluginSdk 下 User.PluginSdkDemo 的 C# 项目及必要引用。没有运行安装程序。

官方示例目标为 .NET Framework 4.8，使用 IPlugin 与 IDataPlugin 的 DataUpdate 回调。GameReaderCommon 的公开类型包含 GameData.NewData、StatusDataBase 及泛型 StatusData 的 Raw 和 RawData。可观察属性有标准驾驶输入、速度、挡位、圈时、分段、IsLapValid、LapInvalidated、CarCoordinates、燃料及轮胎单位。原始对象只白名单复制车辆传感器值。属性存在不能证明某款游戏会填充它。

插件只向当前用户本地命名管道发送长度受限的消息。由接收端核对源时间、去除过期帧。直接页存在时，只在同游戏、车辆、赛道、布局、完成圈数及 350 ms 计时窗口内补充缺失字段，绝不用辅助信号改写主源有效性。独立桥接会话没有正式计圈资格。Bridge 编译已使用官方引用核对。插件实际载入和特定游戏填充情况待实机验收。

DiRT 采用自愿开启的回环 UDP 或桥接。对照 [DiRT 布局资料](https://github.com/mishan/telemetrist/blob/6322117c3c538515ed037773e2811ccb419f777d/telemetrist/sims/dr2.py) 核对 66 个浮点字段、轮序与单位。没有移植第三方实现。仅接受 264 字节扩展包，游戏名取配置，未知赛道不复用其他路线，轮胎压力留空。

## 验证等级

Windows 下用随机命名的测试映射验证打开、读出、重复过滤、两个不同步页面和发布端关闭。自动化仅使用新造字节。首次实车需逐项核对实际结构版本、车名与布局值、挡位、转角正负、坐标轴、每页更新率、过线前后有效性与游戏 HUD。安装清单、旧日志格式、公开源码和合成测试都不能替代当前驾驶测试。

## 构建取舍

以 .NET 10 LTS、ASP.NET Core、React、Vite、GridStack 和 uPlot 实现。项目内 SDK 隔离机器已有版本。GitHub 目标采用 SHA-256 对象，当前 SDK 的 SourceLink 不接受 64 位提交标识，因此在项目内禁用 SourceLink 和调试符号。发布代码不携带开发机源码路径。
