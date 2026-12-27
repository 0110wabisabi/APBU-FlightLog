# 航班日志 FlightLog

为 **ALL PASSENGERS BUCKLE UP Demo** 制作的非官方 Windows 房主工具。支持多份经营进度存档、预约读档和复制当前 Steam 房间的加入链接。好友使用相同版本的原版 Demo 即可。

**[下载 v1.1.0 完整版](https://github.com/0110wabisabi/APBU-FlightLog/releases/download/v1.1.0/FlightLog-v1.1.0-win-x64-full.zip)** · [使用说明](./使用说明.md) · [版本记录](./CHANGELOG.md)

| 支持项 | 范围 |
| --- | --- |
| 游戏版本 | Windows x64，Steam Demo 5734740，Build 27472029 |
| 运行环境 | Windows 10 或 11，.NET Framework 4.8 |
| 存档内容 | 天数、现金、升级标记、救援绳、周期、配额与剩余航班 |
| 存档位置 | 工具目录下的 `Saves`，每个存档独立保存 |

## 安装

1. 从 [Releases](https://github.com/0110wabisabi/APBU-FlightLog/releases) 下载文件名以 `-win-x64-full.zip` 结尾的压缩包。GitHub 自动生成的 Source code 包用于自行编译。
2. 在 Steam 中打开 Demo 的本地文件夹，将压缩包里的整个 `FlightLog` 文件夹解压进去。确认目录结构如下。升级工具前请关闭旧版并备份 `Saves`。

```text
ALL PASSENGERS BUCKLE UP Demo/
├── TrashJet.exe
├── TrashJet/
└── FlightLog/
    ├── FlightLog.exe
    ├── 使用说明.md
    └── Saves/             首次运行自动创建
```

3. 双击 `FlightLog.exe`，通过工具或 Steam 启动游戏。使用原有的单人模式或私人好友房。

## 保存和继续

| 操作 | 方法 |
| --- | --- |
| 保存进度 | 在游戏前台按 **Ctrl + Alt + S**，或点击「保存进度」 |
| 自动保存 | 回到机场尚未选航班时等待约 3 秒。会保存发生变化的经营进度 |
| 读取进度 | 选中存档，点击「读取选中存档」，核对后确认。可提前预约 15 分钟 |
| 中途加入 | 房主按 **Ctrl + Alt + J** 复制房间链接，私发给好友。好友在游戏主菜单用 Win + R 打开链接 |

**读档时请先独自开新局**。在机组大厅点击 START FLIGHT，进入第 1 天机场后先不要购物或选择航班。核对读档结果后再邀请好友。

途中存档会从机场重新选航班，飞机、乘客、物品位置和当前任务现场不会恢复。当班已入账的收益可能重复，建议优先使用机场存档。中途加入仍由 Steam 和游戏决定，受空位、版本、权限和游戏阶段限制，未完成第二名玩家实际加入的端到端验证。

## 兼容性和隐私

本工具读取本机游戏进程。用户确认立即读档或预约读档后，工具只在符合条件的新局中写入 28 字节经营数据并回读校验。启动时按游戏可执行文件的 SHA-256 校验版本，版本不匹配会停用读写。没有修改 Steam 客户端、游戏文件或联机协议。非官方工具可能导致不同步或崩溃，请自行备份并在私人房间使用。

存档留在本机。加入链接含房间号和房主 Steam ID，请勿公开发布。关闭工具即可停止监测，卸载前请先备份存档再移走工具目录。发布包不含游戏本体、Steam 组件或个人存档。

## 从源码编译

在 Windows x64 上把仓库克隆为游戏目录中的 `FlightLog` 文件夹。关闭运行中的工具，双击 `Build.cmd`。脚本调用 .NET Framework 自带的 64 位 C# 编译器，先执行本地测试，再生成 `FlightLog.exe`。默认测试只用模拟数据，测试记录位于 `TestProfile`。打包时在 PowerShell 中运行 `./Package.ps1`，独立构建目录和完整 ZIP 会生成在 `dist`。

| 文件 | 用途 |
| --- | --- |
| `Career.cs` | 存档校验、版本与房主状态检查、进度恢复、房间链接 |
| `Panel.cs` | 中文界面、快捷键、自动保存和预约读档 |
| `Tests.cs` | 存档格式、读档限制和链接格式测试 |
| `Build.cmd` / `Package.ps1` | 本地编译与完整包构建 |
