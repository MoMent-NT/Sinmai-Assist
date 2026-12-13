# Sinmai-Assist

Sinmai-Assist 是一款通过 MelonLoader 加载的 maimai DX（`Sinmai.exe`）模组，提供谱面控制、成绩预览、乐曲解锁和玩家数据管理等功能。

> [!WARNING]
> 请使用 **MelonLoader 0.6.4 或更早版本**，更高版本可能导致游戏崩溃。部分功能会修改成绩或存档，使用前请备份玩家数据，风险自负。

## 安装与配置

1. 从 [Releases](https://github.com/MoMent-NT/Sinmai-Assist/releases) 下载 `Sinmai-Assist.dll`。预编译文件适用于 **SDGB 1.60**，其他版本请使用对应版本的游戏引用[自行构建](#自行构建)。
2. 将 DLL 放入游戏目录下的 `Mods` 文件夹，启动游戏。首次加载时，模组会在 `Sinmai-Assist` 目录下生成 `Config.yml` 和 `KeyBindConfig.yml`。
3. 在 `Config.yml` 中启用需要的功能，重启游戏后生效。配置项可参考[中文注释示例](./Config%20-%20zh_CN.yml)。加载旧配置时，模组会忽略无法识别的字段。
4. 默认按 `Backspace` 显示或隐藏面板。面板、自动游玩和谱面控制的快捷键可在 `KeyBindConfig.yml` 中修改。

## 快速跳过（FastSkip）

在 `Config.yml` 的 `cheat` 下将 `fastSkip` 设为 `true`，然后在 `FastSkip` 标签页选择模式：

| 模式 | 功能 |
| --- | --- |
| `Default` | 直接跳过当前乐曲。 |
| `Custom` | 输入 0 到 101 的整数达成率，可选强制加入一次 Miss。 |
| `Advanced` | 在本地离线游玩时组合设置成绩目标，进入谱面后自动预览结果。 |

### 高级模式

四个目标可独立开关，默认只启用达成率。修改目标后，面板会重新计算预览。只有找到符合条件的结果后，`Skip` 按钮才可用。

| 选项 | 说明 |
| --- | --- |
| `Achievement` | 默认 `101.0000%`。输入框失去焦点或按回车后，自动补齐四位小数。预览显示实际达成率及其与目标的差值。 |
| `DX Score` | 按谱面计算满分和当前条件下的可用分数。`Fixed` 指定整数分数，`Range` 从指定区间内随机选取可达到的分数。 |
| `Combo` | 可选 `None`、`FC`、`FC+`、`AP`、`AP+`。启用并选择 `None` 时至少包含一次 Miss；关闭此项时，连击等级由判定结果决定。 |
| `Max Combo` | 指定整首乐曲中最长的一段连续命中数，上限为当前谱面的音符数。 |

支持普通谱面和宴会场（Utage）的单人谱、双人合作谱及强制单侧谱。1P 和 2P 共用一组目标，各自按所选谱面计算上限。启用 `DX Score` 时，分数必须双方都能达到。若两侧没有共同可用的分数，可关闭该项，让两侧分别计算 DX 分数。

## 玩家数据（UserData）

### 单曲与批量解锁

- **单曲解锁（Unlock Music）**：输入一个乐曲 ID，点击 `Add`。
- **批量解锁（Batch Unlock）**：在 `Range` 左右两栏输入起止 ID，点击 `Add`。范围包含两个端点，起止值填反时会自动交换。模组按 ID 从小到大处理曲库中存在的乐曲，并分别显示两侧成功解锁的曲目数。

两种方式均先解锁基础难度。已解锁基础难度但尚未解锁 Master 的乐曲，再次操作时会解锁 Master 和 Re:Master。批量解锁会跳过 `011879`，单曲解锁不受此限制。

### 收藏品与备份

- 查看 1P 和 2P 的玩家名称与 ID，按 ID 添加头像、姓名框、称号、伙伴和背景框，可标记为新获得。
- 添加 MaiMile，或在 `User Data Backup` 中分别导出 1P、2P 的玩家数据。
- 开启自动备份后，进入模式选择界面时自动导出玩家数据。

## 其他功能

### 游玩与谱面

- **自动游玩（AutoPlay）**：支持固定判定和随机判定，可选随机 AP、FC+ 或 FC。
- **谱面控制（ChartController）**：暂停、继续、快进、快退、重试，以及标记和返回指定时间点。
- **乐曲与活动**：解锁全部乐曲、Master 和 Re:Master 难度、活动、收藏品及宴会场双人曲目。可在 `Debug` 面板切换宴会场左右谱面。
- **成绩与进度**：将本次成绩设为最佳成绩、重置登录奖励记录、修改登录印章点数、锁定跑图剩余距离，或将旅行伙伴统一为队长并锁定。
- **游玩设置**：单人模式、隐藏副屏、无限计时器及其旧版实现、Freedom 模式快速重试、触摸区域转按键、禁用点数消耗。

### 显示与通用设置

- **画面（Graphic）**：切换全屏、调整分辨率和帧率上限。支持显示 FPS、自定义版本文字、隐藏遮罩和背景。
- **界面流程**：跳过警告画面和过场动画、切换过场样式、忽略游戏公告。快速启动（Quick Boot）目前未启用。
- **系统选项**：虚拟登录、自定义摄像头 ID、保存默认游玩选项，以及调整二维码识别、拍照和角色选择设置。
- **调试与日志**：显示触摸区域、版本及玩家信息，遮挡标题服务器地址，记录 Unity 和网络日志。安全模式下不加载补丁。

### 兼容性与修复

- 修复 `DebugInput` 和 `CheckAuth`，恢复证书验证，调整音频与音符判定时机。
- 禁用自动重启、INI 配置清理、加密和运行环境检查，或强制以服务器模式运行。
- 跳过版本检查、`Cake.dll` 哈希检查和特殊数字检查。

## 自行构建

1. 安装 [.NET Framework 4.7.2 开发人员工具包](https://dotnet.microsoft.com/download/dotnet-framework/net472) 和支持 C# 12 的构建工具。
2. 将目标游戏版本对应的引用库放入 `Libs` 目录，使用 `Sinmai-Assist.sln` 还原 NuGet 依赖。
3. 以 `Release` 配置构建解决方案，将 `Output` 目录中的 `Sinmai-Assist.dll` 放入游戏的 `Mods` 文件夹。

## 相关链接

- [MelonLoader 入门指南](https://melonwiki.xyz/#/modders/quickstart)
- [Harmony 文档](https://harmony.pardeike.net/articles/patching-prefix.html)
